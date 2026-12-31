import com.jpexs.decompiler.flash.SWF;
import com.jpexs.decompiler.flash.exporters.commonshape.Matrix;
import com.jpexs.decompiler.flash.tags.DefineSpriteTag;
import com.jpexs.decompiler.flash.tags.SymbolClassTag;
import com.jpexs.decompiler.flash.tags.Tag;
import com.jpexs.decompiler.flash.tags.base.CharacterTag;
import com.jpexs.decompiler.flash.tags.base.DrawableTag;
import com.jpexs.decompiler.flash.tags.base.ImageTag;
import com.jpexs.decompiler.flash.tags.base.PlaceObjectTypeTag;
import com.jpexs.decompiler.flash.timeline.DepthState;
import com.jpexs.decompiler.flash.timeline.Frame;
import com.jpexs.decompiler.flash.timeline.Timeline;
import com.jpexs.decompiler.flash.types.ColorTransform;
import com.jpexs.decompiler.flash.types.MATRIX;
import com.jpexs.decompiler.flash.types.RECT;
import com.jpexs.helpers.SerializableImage;

import javax.imageio.ImageIO;
import java.awt.Rectangle;
import java.awt.image.BufferedImage;
import java.io.BufferedReader;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.InputStreamReader;
import java.io.OutputStreamWriter;
import java.io.Writer;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.TreeMap;
import java.util.logging.Level;
import java.util.logging.Logger;

/**
 * In-memory SWF inspector and renderer built on JPEXS FFDec Java API.
 * Strips debug boxes (bdmn, *atm, *chkm, AImain, watermarks, line_*, floor)
 * directly on DefineSpriteTag / Timeline objects in memory to avoid XML
 * roundtrip crashes on protected SWFs.
 */
public class RenderSwfBatch {

    private static final double TWIPS_PER_PX = 20.0;

    static void silenceLogging() {
        Logger root = Logger.getLogger("com.jpexs");
        root.setLevel(Level.OFF);
        Logger.getLogger("").setLevel(Level.WARNING);
    }

    static String jsonEscape(String s) {
        if (s == null) return "null";
        StringBuilder sb = new StringBuilder(s.length() + 4);
        sb.append('"');
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            switch (c) {
                case '"': sb.append("\\\""); break;
                case '\\': sb.append("\\\\"); break;
                case '\b': sb.append("\\b"); break;
                case '\f': sb.append("\\f"); break;
                case '\n': sb.append("\\n"); break;
                case '\r': sb.append("\\r"); break;
                case '\t': sb.append("\\t"); break;
                default:
                    if (c < 0x20) {
                        sb.append(String.format(Locale.ROOT, "\\u%04x", (int) c));
                    } else {
                        sb.append(c);
                    }
            }
        }
        sb.append('"');
        return sb.toString();
    }

    static String fmtNum(double v) {
        if (Math.abs(v - Math.rint(v)) < 1e-6) {
            return Long.toString(Math.round(v));
        }
        return String.format(Locale.ROOT, "%.3f", v);
    }

    static boolean isHitboxName(String name) {
        if (name == null || name.isEmpty()) return false;
        if (name.startsWith("atm")) return true;
        if (name.endsWith("atm")) return true;
        return false;
    }

    static boolean isCheckName(String name) {
        if (name == null || name.isEmpty()) return false;
        return name.endsWith("chkm") || name.equals("hit");
    }

    static boolean isDebugStripName(String name, Set<String> extraHide) {
        if (name == null || name.isEmpty()) return false;
        if (name.equals("bdmn") || name.equals("AImain")) return true;
        if (isHitboxName(name) || isCheckName(name)) return true;
        if (extraHide != null && extraHide.contains(name)) return true;
        return false;
    }

    static double[] getMatrixValues(MATRIX m) {
        double sx = 1.0, sy = 1.0, r0 = 0.0, r1 = 0.0, tx = 0.0, ty = 0.0;
        if (m != null) {
            if (m.hasScale) {
                sx = m.getScaleXFloat();
                sy = m.getScaleYFloat();
            }
            if (m.hasRotate) {
                r0 = m.getRotateSkew0Float();
                r1 = m.getRotateSkew1Float();
            }
            tx = m.translateX / TWIPS_PER_PX;
            ty = m.translateY / TWIPS_PER_PX;
        }
        return new double[]{sx, sy, r0, r1, tx, ty};
    }

    static double[] rectFromPlacement(SWF swf, int charId, MATRIX m) {
        CharacterTag ct = swf.getCharacter(charId);
        double xmin = 0, xmax = 0, ymin = 0, ymax = 0;
        if (ct instanceof DrawableTag) {
            RECT r = ((DrawableTag) ct).getRect();
            if (r != null) {
                xmin = r.Xmin / TWIPS_PER_PX;
                xmax = r.Xmax / TWIPS_PER_PX;
                ymin = r.Ymin / TWIPS_PER_PX;
                ymax = r.Ymax / TWIPS_PER_PX;
            }
        }
        double[] mv = getMatrixValues(m);
        double sx = mv[0], sy = mv[1], r0 = mv[2], r1 = mv[3], tx = mv[4], ty = mv[5];
        double[] xs = new double[4];
        double[] ys = new double[4];
        double[][] pts = {{xmin, ymin}, {xmax, ymin}, {xmax, ymax}, {xmin, ymax}};
        for (int i = 0; i < 4; i++) {
            double px = pts[i][0];
            double py = pts[i][1];
            xs[i] = px * sx + py * r1 + tx;
            ys[i] = px * r0 + py * sy + ty;
        }
        double minX = Arrays.stream(xs).min().orElse(0);
        double maxX = Arrays.stream(xs).max().orElse(0);
        double minY = Arrays.stream(ys).min().orElse(0);
        double maxY = Arrays.stream(ys).max().orElse(0);
        return new double[]{minX, minY, Math.max(0.0, maxX - minX), Math.max(0.0, maxY - minY)};
    }

    static RECT computeSpriteRenderRect(SWF swf, DefineSpriteTag sp, Set<String> hideNames, boolean stripDebug) {
        int xmin = Integer.MAX_VALUE;
        int ymin = Integer.MAX_VALUE;
        int xmax = Integer.MIN_VALUE;
        int ymax = Integer.MIN_VALUE;
        Timeline tl = sp.getTimeline();
        int count = tl.getFrameCount();
        for (int fi = 0; fi < count; fi++) {
            Frame f = tl.getFrame(fi);
            for (DepthState ds : f.layers.values()) {
                if (stripDebug) {
                    if (hideNames != null && hideNames.contains(ds.instanceName)) {
                        continue;
                    }
                    if (isDebugStripName(ds.instanceName, hideNames)) {
                        continue;
                    }
                }
                CharacterTag ct = swf.getCharacter(ds.characterId);
                if (!(ct instanceof DrawableTag)) continue;
                RECT cr = ((DrawableTag) ct).getRect();
                if (cr == null) continue;
                double[] rr = rectFromPlacement(swf, ds.characterId, ds.matrix);
                int rxmin = (int) Math.floor(rr[0] * TWIPS_PER_PX) - 40;
                int rymin = (int) Math.floor(rr[1] * TWIPS_PER_PX) - 40;
                int rxmax = (int) Math.ceil((rr[0] + rr[2]) * TWIPS_PER_PX) + 40;
                int rymax = (int) Math.ceil((rr[1] + rr[3]) * TWIPS_PER_PX) + 40;
                if (rxmin < xmin) xmin = rxmin;
                if (rymin < ymin) ymin = rymin;
                if (rxmax > xmax) xmax = rxmax;
                if (rymax > ymax) ymax = rymax;
            }
        }
        if (xmin == Integer.MAX_VALUE || xmax <= xmin || ymax <= ymin) {
            RECT r = sp.getRect();
            return r != null ? r : new RECT(-2000, 2000, -2000, 2000);
        }
        // Pad slightly for filters/strokes
        return new RECT(xmin - 400, xmax + 400, ymin - 400, ymax + 400);
    }

    static Map<String, Integer> findSymbolClasses(SWF swf) {
        Map<String, Integer> map = new LinkedHashMap<>();
        for (Tag t : swf.getTags()) {
            if (t instanceof SymbolClassTag) {
                SymbolClassTag sc = (SymbolClassTag) t;
                for (int i = 0; i < sc.tags.size() && i < sc.names.size(); i++) {
                    String name = sc.names.get(i);
                    int cid = sc.tags.get(i);
                    if (name != null && !name.contains("{invalid_utf8=")) {
                        map.put(name, cid);
                    }
                }
            }
        }
        return map;
    }

    static class FrameData {
        int spriteIdx = -1;
        int w = 0;
        int h = 0;
        int ox = 0;
        int oy = 0;
        List<String> labels = new ArrayList<>();
        List<Integer> sounds = new ArrayList<>();
        double[] bdmn = null;
        Map<String, double[]> hits = new LinkedHashMap<>();
        Map<String, double[]> checks = new LinkedHashMap<>();
        Map<String, Map<String, Object>> children = new LinkedHashMap<>();
    }

    static String trimAndSaveImage(SerializableImage simg, RECT renderRect, File outFile, MessageDigest md) throws Exception {
        BufferedImage img = simg.getBufferedImage();
        int width = img.getWidth();
        int height = img.getHeight();
        int[] pixels = new int[width * height];
        img.getRGB(0, 0, width, height, pixels, 0, width);

        int minX = width, minY = height, maxX = -1, maxY = -1;
        for (int y = 0; y < height; y++) {
            int row = y * width;
            for (int x = 0; x < width; x++) {
                int argb = pixels[row + x];
                if (((argb >>> 24) & 0xFF) > 0) {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }
        if (maxX < minX || maxY < minY) {
            return null;
        }
        int tw = maxX - minX + 1;
        int th = maxY - minY + 1;

        md.reset();
        md.update((byte) (tw >> 8));
        md.update((byte) tw);
        md.update((byte) (th >> 8));
        md.update((byte) th);
        byte[] hashBuf = new byte[tw * 4];
        for (int y = 0; y < th; y++) {
            int row = (minY + y) * width + minX;
            int idx = 0;
            for (int x = 0; x < tw; x++) {
                int argb = pixels[row + x];
                hashBuf[idx++] = (byte) ((argb >>> 24) & 0xFF);
                hashBuf[idx++] = (byte) ((argb >>> 16) & 0xFF);
                hashBuf[idx++] = (byte) ((argb >>> 8) & 0xFF);
                hashBuf[idx++] = (byte) (argb & 0xFF);
            }
            md.update(hashBuf);
        }
        byte[] digest = md.digest();
        StringBuilder hex = new StringBuilder(digest.length * 2 + 24);
        int ox = (int) Math.round(renderRect.Xmin / TWIPS_PER_PX) + minX;
        int oy = (int) Math.round(renderRect.Ymin / TWIPS_PER_PX) + minY;
        hex.append(ox).append(':').append(oy).append(':').append(tw).append(':').append(th).append(':');
        for (byte b : digest) {
            hex.append(String.format(Locale.ROOT, "%02x", b));
        }

        if (outFile != null) {
            BufferedImage cropped = img.getSubimage(minX, minY, tw, th);
            ImageIO.write(cropped, "PNG", outFile);
        }
        return hex.toString();
    }

    static boolean saveTrimmedFromImage(SerializableImage simg, RECT renderRect, File outFile, int[] outBounds) throws Exception {
        BufferedImage img = simg.getBufferedImage();
        int width = img.getWidth();
        int height = img.getHeight();
        int[] pixels = new int[width * height];
        img.getRGB(0, 0, width, height, pixels, 0, width);

        int minX = width, minY = height, maxX = -1, maxY = -1;
        for (int y = 0; y < height; y++) {
            int row = y * width;
            for (int x = 0; x < width; x++) {
                if (((pixels[row + x] >>> 24) & 0xFF) > 0) {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }
        if (maxX < minX || maxY < minY) {
            return false;
        }
        int tw = maxX - minX + 1;
        int th = maxY - minY + 1;
        outBounds[0] = (int) Math.round(renderRect.Xmin / TWIPS_PER_PX) + minX;
        outBounds[1] = (int) Math.round(renderRect.Ymin / TWIPS_PER_PX) + minY;
        outBounds[2] = tw;
        outBounds[3] = th;
        BufferedImage cropped = img.getSubimage(minX, minY, tw, th);
        ImageIO.write(cropped, "PNG", outFile);
        return true;
    }

    static void stripDebugTagsRecursive(SWF swf, DefineSpriteTag sp, Set<String> extraHide, Set<Integer> visitedSprites) {
        if (sp == null || visitedSprites.contains(sp.spriteId)) return;
        visitedSprites.add(sp.spriteId);

        List<Tag> toRemove = new ArrayList<>();
        Set<Integer> childSprites = new HashSet<>();
        for (Tag t : sp.getTags()) {
            if (t instanceof PlaceObjectTypeTag) {
                PlaceObjectTypeTag pt = (PlaceObjectTypeTag) t;
                String inst = pt.getInstanceName();
                if (isDebugStripName(inst, extraHide)) {
                    toRemove.add(t);
                } else {
                    int cid = pt.getCharacterId();
                    if (cid > 0) {
                        CharacterTag ct = swf.getCharacter(cid);
                        if (ct instanceof DefineSpriteTag) {
                            childSprites.add(cid);
                        }
                    }
                }
            }
        }
        for (Tag rt : toRemove) {
            sp.removeTag(rt);
        }
        if (!toRemove.isEmpty()) {
            sp.resetTimeline();
        }
        for (int cid : childSprites) {
            CharacterTag ct = swf.getCharacter(cid);
            if (ct instanceof DefineSpriteTag) {
                stripDebugTagsRecursive(swf, (DefineSpriteTag) ct, extraHide, visitedSprites);
            }
        }
    }

    static void stripNamedTagsRecursive(SWF swf, DefineSpriteTag sp, Set<String> hideNames, Set<Integer> visitedSprites) {
        if (sp == null || hideNames == null || hideNames.isEmpty() || visitedSprites.contains(sp.spriteId)) return;
        visitedSprites.add(sp.spriteId);

        List<Tag> toRemove = new ArrayList<>();
        Set<Integer> childSprites = new HashSet<>();
        for (Tag t : sp.getTags()) {
            if (t instanceof PlaceObjectTypeTag) {
                PlaceObjectTypeTag pt = (PlaceObjectTypeTag) t;
                String inst = pt.getInstanceName();
                if (inst != null && hideNames.contains(inst)) {
                    toRemove.add(t);
                } else {
                    int cid = pt.getCharacterId();
                    if (cid > 0) {
                        CharacterTag ct = swf.getCharacter(cid);
                        if (ct instanceof DefineSpriteTag) {
                            childSprites.add(cid);
                        }
                    }
                }
            }
        }
        for (Tag rt : toRemove) {
            sp.removeTag(rt);
        }
        if (!toRemove.isEmpty()) {
            sp.resetTimeline();
        }
        for (int cid : childSprites) {
            CharacterTag ct = swf.getCharacter(cid);
            if (ct instanceof DefineSpriteTag) {
                stripNamedTagsRecursive(swf, (DefineSpriteTag) ct, hideNames, visitedSprites);
            }
        }
    }

    static Map<String, Object> extractSpriteTimeline(
            SWF swf,
            DefineSpriteTag sp,
            File framesDir,
            Set<String> extraHide,
            Set<String> trackChildNames,
            boolean checkSelfBounds,
            boolean stripDebug
    ) throws Exception {
        framesDir.mkdirs();
        Timeline rawTl = sp.getTimeline();
        int frameCount = rawTl.getFrameCount();

        // 1. Collect labels, sounds, bdmn, hitboxes, check boxes, tracked children BEFORE stripping
        List<FrameData> frameList = new ArrayList<>(frameCount);
        Map<String, Integer> discoveredChildren = new LinkedHashMap<>();

        for (int fi = 0; fi < frameCount; fi++) {
            Frame f = rawTl.getFrame(fi);
            FrameData fd = new FrameData();
            if (f.labels != null) {
                for (String lbl : f.labels) {
                    if (lbl != null && !lbl.isEmpty()) fd.labels.add(lbl);
                }
            }
            if (f.sounds != null) {
                for (Integer sid : f.sounds) {
                    if (sid != null && sid > 0) fd.sounds.add(sid);
                }
            }
            for (DepthState ds : f.layers.values()) {
                String name = ds.instanceName;
                if (name != null && !name.isEmpty()) {
                    if (name.equals("AImain")) {
                        discoveredChildren.putIfAbsent("AImain", ds.characterId);
                    }
                    double[] rect = rectFromPlacement(swf, ds.characterId, ds.matrix);
                    if (name.equals("bdmn")) {
                        fd.bdmn = rect;
                    } else if (isHitboxName(name)) {
                        // A hitbox name like "zh1atm" might ALSO be a bullet/projectile child sprite
                        fd.hits.put(name, rect);
                    } else if (isCheckName(name)) {
                        fd.checks.put(name, rect);
                    }
                    if (trackChildNames != null && trackChildNames.contains(name)) {
                        double[] mv = getMatrixValues(ds.matrix);
                        Map<String, Object> info = new LinkedHashMap<>();
                        info.put("charId", ds.characterId);
                        info.put("x", mv[4]);
                        info.put("y", mv[5]);
                        info.put("rect", rect);
                        fd.children.put(name, info);
                        discoveredChildren.putIfAbsent(name, ds.characterId);
                    }
                }
            }
            frameList.add(fd);
        }

        // 2. Compute clean render rect (excluding stripped debug objects when requested)
        RECT renderRect = computeSpriteRenderRect(swf, sp, extraHide, stripDebug);

        // 3. Strip debug boxes in-memory cleanly before rendering
        if (stripDebug) {
            stripDebugTagsRecursive(swf, sp, extraHide, new HashSet<>());
        }
        Timeline cleanTl = sp.getTimeline();

        MessageDigest md = MessageDigest.getInstance("SHA-256");
        Map<String, Integer> hashToSpriteIdx = new LinkedHashMap<>();
        List<int[]> uniqueBounds = new ArrayList<>();

        for (int fi = 0; fi < frameCount; fi++) {
            FrameData fd = frameList.get(fi);
            File tmpOut = new File(framesDir, String.format(Locale.ROOT, "tmp_%04d.png", fi));
            SerializableImage simg = SWF.frameToImageGet(
                    cleanTl, fi, fi, null, 0, renderRect,
                    new Matrix(), new ColorTransform(), null, 1.0, false, 1
            );
            String sig = null;
            if (simg != null) {
                sig = trimAndSaveImage(simg, renderRect, tmpOut, md);
            }
            if (sig == null) {
                if (tmpOut.exists()) tmpOut.delete();
                fd.spriteIdx = -1;
                continue;
            }
            Integer existing = hashToSpriteIdx.get(sig);
            if (existing != null) {
                if (tmpOut.exists()) tmpOut.delete();
                int[] b = uniqueBounds.get(existing);
                fd.spriteIdx = existing;
                fd.ox = b[0];
                fd.oy = b[1];
                fd.w = b[2];
                fd.h = b[3];
            } else {
                int newIdx = uniqueBounds.size();
                File finalOut = new File(framesDir, String.format(Locale.ROOT, "frame_%04d.png", newIdx));
                if (finalOut.exists()) finalOut.delete();
                if (!tmpOut.renameTo(finalOut)) {
                    throw new IllegalStateException("Failed rename " + tmpOut + " -> " + finalOut);
                }
                String[] parts = sig.split(":");
                int ox = Integer.parseInt(parts[0]);
                int oy = Integer.parseInt(parts[1]);
                int w = Integer.parseInt(parts[2]);
                int h = Integer.parseInt(parts[3]);
                hashToSpriteIdx.put(sig, newIdx);
                uniqueBounds.add(new int[]{ox, oy, w, h});
                fd.spriteIdx = newIdx;
                fd.ox = ox;
                fd.oy = oy;
                fd.w = w;
                fd.h = h;
                if (checkSelfBounds && fd.hits.isEmpty()) {
                    fd.hits.put("atm", new double[]{ox, oy, w, h});
                }
            }
        }

        // Write sprite metadata.json
        Map<String, Object> result = new LinkedHashMap<>();
        result.put("spriteId", sp.spriteId);
        result.put("frameCount", frameCount);
        result.put("uniqueCount", uniqueBounds.size());
        result.put("discoveredChildren", discoveredChildren);
        result.put("frames", frameList);
        return result;
    }

    static Map<String, double[]> extractAiRanges(SWF swf, int aiMainCharId) {
        Map<String, double[]> ranges = new LinkedHashMap<>();
        CharacterTag ct = swf.getCharacter(aiMainCharId);
        if (!(ct instanceof DefineSpriteTag)) return ranges;
        DefineSpriteTag sp = (DefineSpriteTag) ct;
        Timeline tl = sp.getTimeline();
        for (int fi = 0; fi < tl.getFrameCount(); fi++) {
            Frame f = tl.getFrame(fi);
            for (DepthState ds : f.layers.values()) {
                if (ds.instanceName != null && ds.instanceName.endsWith("mian")) {
                    double[] r = rectFromPlacement(swf, ds.characterId, ds.matrix);
                    double[] cur = ranges.get(ds.instanceName);
                    if (cur == null) {
                        ranges.put(ds.instanceName, r);
                    } else {
                        double minX = Math.min(cur[0], r[0]);
                        double minY = Math.min(cur[1], r[1]);
                        double maxX = Math.max(cur[0] + cur[2], r[0] + r[2]);
                        double maxY = Math.max(cur[1] + cur[3], r[1] + r[3]);
                        ranges.put(ds.instanceName, new double[]{minX, minY, maxX - minX, maxY - minY});
                    }
                }
            }
        }
        return ranges;
    }

    static String serializeSpriteJson(Map<String, Object> meta, Map<String, double[]> aiRanges) {
        StringBuilder sb = new StringBuilder();
        sb.append("{\n");
        sb.append("  \"spriteId\": ").append(meta.get("spriteId")).append(",\n");
        sb.append("  \"frameCount\": ").append(meta.get("frameCount")).append(",\n");
        sb.append("  \"uniqueCount\": ").append(meta.get("uniqueCount")).append(",\n");

        @SuppressWarnings("unchecked")
        Map<String, Integer> disc = (Map<String, Integer>) meta.get("discoveredChildren");
        sb.append("  \"discoveredChildren\": {");
        int dc = 0;
        for (Map.Entry<String, Integer> e : disc.entrySet()) {
            if (dc++ > 0) sb.append(", ");
            sb.append(jsonEscape(e.getKey())).append(": ").append(e.getValue());
        }
        sb.append("},\n");

        sb.append("  \"aiRanges\": {");
        if (aiRanges != null && !aiRanges.isEmpty()) {
            int ac = 0;
            for (Map.Entry<String, double[]> e : aiRanges.entrySet()) {
                if (ac++ > 0) sb.append(", ");
                double[] r = e.getValue();
                sb.append(jsonEscape(e.getKey())).append(": [")
                  .append(fmtNum(r[0])).append(", ").append(fmtNum(r[1])).append(", ")
                  .append(fmtNum(r[2])).append(", ").append(fmtNum(r[3])).append("]");
            }
        }
        sb.append("},\n");

        @SuppressWarnings("unchecked")
        List<FrameData> frames = (List<FrameData>) meta.get("frames");
        sb.append("  \"frames\": [\n");
        for (int i = 0; i < frames.size(); i++) {
            FrameData fd = frames.get(i);
            sb.append("    {\"i\": ").append(i + 1)
              .append(", \"s\": ").append(fd.spriteIdx)
              .append(", \"w\": ").append(fd.w)
              .append(", \"h\": ").append(fd.h)
              .append(", \"ox\": ").append(fd.ox)
              .append(", \"oy\": ").append(fd.oy);
            if (!fd.labels.isEmpty()) {
                sb.append(", \"labels\": [");
                for (int li = 0; li < fd.labels.size(); li++) {
                    if (li > 0) sb.append(", ");
                    sb.append(jsonEscape(fd.labels.get(li)));
                }
                sb.append("]");
            }
            if (!fd.sounds.isEmpty()) {
                sb.append(", \"sounds\": [");
                for (int si = 0; si < fd.sounds.size(); si++) {
                    if (si > 0) sb.append(", ");
                    sb.append(fd.sounds.get(si));
                }
                sb.append("]");
            }
            if (fd.bdmn != null) {
                sb.append(", \"bdmn\": [")
                  .append(fmtNum(fd.bdmn[0])).append(", ").append(fmtNum(fd.bdmn[1])).append(", ")
                  .append(fmtNum(fd.bdmn[2])).append(", ").append(fmtNum(fd.bdmn[3])).append("]");
            }
            if (!fd.hits.isEmpty()) {
                sb.append(", \"hits\": {");
                int hc = 0;
                for (Map.Entry<String, double[]> e : fd.hits.entrySet()) {
                    if (hc++ > 0) sb.append(", ");
                    double[] r = e.getValue();
                    sb.append(jsonEscape(e.getKey())).append(": [")
                      .append(fmtNum(r[0])).append(", ").append(fmtNum(r[1])).append(", ")
                      .append(fmtNum(r[2])).append(", ").append(fmtNum(r[3])).append("]");
                }
                sb.append("}");
            }
            if (!fd.checks.isEmpty()) {
                sb.append(", \"checks\": {");
                int cc = 0;
                for (Map.Entry<String, double[]> e : fd.checks.entrySet()) {
                    if (cc++ > 0) sb.append(", ");
                    double[] r = e.getValue();
                    sb.append(jsonEscape(e.getKey())).append(": [")
                      .append(fmtNum(r[0])).append(", ").append(fmtNum(r[1])).append(", ")
                      .append(fmtNum(r[2])).append(", ").append(fmtNum(r[3])).append("]");
                }
                sb.append("}");
            }
            if (!fd.children.isEmpty()) {
                sb.append(", \"spawns\": {");
                int sc = 0;
                for (Map.Entry<String, Map<String, Object>> e : fd.children.entrySet()) {
                    if (sc++ > 0) sb.append(", ");
                    Map<String, Object> info = e.getValue();
                    double[] rr = (double[]) info.get("rect");
                    sb.append(jsonEscape(e.getKey())).append(": {\"cid\": ").append(info.get("charId"))
                      .append(", \"x\": ").append(fmtNum((Double) info.get("x")))
                      .append(", \"y\": ").append(fmtNum((Double) info.get("y")))
                      .append(", \"rect\": [").append(fmtNum(rr[0])).append(", ").append(fmtNum(rr[1]))
                      .append(", ").append(fmtNum(rr[2])).append(", ").append(fmtNum(rr[3])).append("]}");
                }
                sb.append("}");
            }
            sb.append("}").append(i + 1 < frames.size() ? "," : "").append("\n");
        }
        sb.append("  ]\n");
        sb.append("}\n");
        return sb.toString();
    }

    static void inspectSwf(String swfPath, File outFile) throws Exception {
        try (FileInputStream fis = new FileInputStream(swfPath)) {
            SWF swf = new SWF(fis, false);
            Map<String, Integer> symbols = findSymbolClasses(swf);
            Integer mainId = symbols.get("main_mc");

            StringBuilder sb = new StringBuilder();
            sb.append("{\n");
            sb.append("  \"swf\": ").append(jsonEscape(swfPath)).append(",\n");
            sb.append("  \"displayRect\": [")
              .append(fmtNum(swf.displayRect.Xmin / TWIPS_PER_PX)).append(", ")
              .append(fmtNum(swf.displayRect.Ymin / TWIPS_PER_PX)).append(", ")
              .append(fmtNum((swf.displayRect.Xmax - swf.displayRect.Xmin) / TWIPS_PER_PX)).append(", ")
              .append(fmtNum((swf.displayRect.Ymax - swf.displayRect.Ymin) / TWIPS_PER_PX)).append("],\n");
            sb.append("  \"frameRate\": ").append(fmtNum(swf.frameRate)).append(",\n");
            sb.append("  \"mainMcId\": ").append(mainId != null ? mainId : -1).append(",\n");
            sb.append("  \"symbols\": {");
            int si = 0;
            for (Map.Entry<String, Integer> e : symbols.entrySet()) {
                if (si++ > 0) sb.append(", ");
                sb.append(jsonEscape(e.getKey())).append(": ").append(e.getValue());
            }
            sb.append("},\n");

            sb.append("  \"mainMcFrames\": [");
            if (mainId != null) {
                CharacterTag ct = swf.getCharacter(mainId);
                if (ct instanceof DefineSpriteTag) {
                    DefineSpriteTag msp = (DefineSpriteTag) ct;
                    Map<Integer, Integer> rawFrameMc = new HashMap<>();
                    int rawFi = 0;
                    for (Tag mt : msp.getTags()) {
                        if (mt instanceof com.jpexs.decompiler.flash.tags.ShowFrameTag) {
                            rawFi++;
                        } else if (mt instanceof PlaceObjectTypeTag) {
                            PlaceObjectTypeTag pt = (PlaceObjectTypeTag) mt;
                            int pcid = pt.getCharacterId();
                            if ("mc".equals(pt.getInstanceName()) && pcid > 0 && pcid != mainId
                                    && swf.getCharacter(pcid) instanceof DefineSpriteTag) {
                                rawFrameMc.putIfAbsent(rawFi, pcid);
                            }
                        }
                    }
                    Timeline tl = msp.getTimeline();
                    for (int fi = 0; fi < tl.getFrameCount(); fi++) {
                        Frame f = tl.getFrame(fi);
                        int mcCid = -1;
                        Map<String, Integer> other = new LinkedHashMap<>();
                        for (DepthState ds : f.layers.values()) {
                            if ("mc".equals(ds.instanceName)) {
                                mcCid = ds.characterId;
                            } else if (ds.instanceName != null && !ds.instanceName.isEmpty()) {
                                other.put(ds.instanceName, ds.characterId);
                            }
                        }
                        if (mcCid <= 0 || mcCid == mainId || !(swf.getCharacter(mcCid) instanceof DefineSpriteTag)) {
                            mcCid = rawFrameMc.getOrDefault(fi, mcCid);
                        }
                        if (fi > 0) sb.append(", ");
                        sb.append("{\"frame\": ").append(fi + 1).append(", \"mc\": ").append(mcCid).append(", \"children\": {");
                        int oi = 0;
                        for (Map.Entry<String, Integer> oe : other.entrySet()) {
                            if (oi++ > 0) sb.append(", ");
                            sb.append(jsonEscape(oe.getKey())).append(": ").append(oe.getValue());
                        }
                        sb.append("}}");
                    }
                }
            }
            sb.append("]\n");
            sb.append("}\n");
            if (outFile.getParentFile() != null) outFile.getParentFile().mkdirs();
            try (Writer w = new OutputStreamWriter(new FileOutputStream(outFile), StandardCharsets.UTF_8)) {
                w.write(sb.toString());
            }
        }
    }

    static void extractMap(String swfPath, File outDir) throws Exception {
        outDir.mkdirs();
        try (FileInputStream fis = new FileInputStream(swfPath)) {
            SWF swf = new SWF(fis, false);
            Timeline rootTl = swf.getTimeline();
            if (rootTl.getFrameCount() == 0) {
                throw new IllegalStateException("Map SWF has 0 frames: " + swfPath);
            }
            Frame f = rootTl.getFrame(0);
            Map<String, DepthState> named = new LinkedHashMap<>();
            for (DepthState ds : f.layers.values()) {
                if (ds.instanceName != null && !ds.instanceName.isEmpty()) {
                    named.put(ds.instanceName, ds);
                }
            }

            double left = 0, right = 800, bottom = 600, playerBottom = 600;
            if (named.containsKey("line_left")) {
                double[] r = rectFromPlacement(swf, named.get("line_left").characterId, named.get("line_left").matrix);
                left = r[0] + r[2] * 0.5;
            }
            if (named.containsKey("line_right")) {
                double[] r = rectFromPlacement(swf, named.get("line_right").characterId, named.get("line_right").matrix);
                right = r[0] + r[2] * 0.5;
            }
            if (named.containsKey("line_bottom")) {
                double[] r = rectFromPlacement(swf, named.get("line_bottom").characterId, named.get("line_bottom").matrix);
                bottom = r[1];
            }
            if (named.containsKey("line_player_bottom")) {
                double[] r = rectFromPlacement(swf, named.get("line_player_bottom").characterId, named.get("line_player_bottom").matrix);
                playerBottom = r[1];
            }

            double offsetY = 600.0 - bottom;
            double[] p1 = {left + 150.0, (playerBottom + offsetY) - 50.0};
            double[] p2 = {right - 150.0, (playerBottom + offsetY) - 50.0};
            if (named.containsKey("p1")) {
                double[] mv = getMatrixValues(named.get("p1").matrix);
                p1[0] = mv[4];
                p1[1] = mv[5] + offsetY;
            }
            if (named.containsKey("p2")) {
                double[] mv = getMatrixValues(named.get("p2").matrix);
                p2[0] = mv[4];
                p2[1] = mv[5] + offsetY;
            }

            // Floors inside 'floor' sprite
            List<double[]> floors = new ArrayList<>();
            if (named.containsKey("floor")) {
                DepthState fds = named.get("floor");
                double[] fmv = getMatrixValues(fds.matrix);
                CharacterTag fct = swf.getCharacter(fds.characterId);
                if (fct instanceof DefineSpriteTag) {
                    Timeline ftl = ((DefineSpriteTag) fct).getTimeline();
                    if (ftl.getFrameCount() > 0) {
                        for (DepthState cds : ftl.getFrame(0).layers.values()) {
                            double[] cr = rectFromPlacement(swf, cds.characterId, cds.matrix);
                            floors.add(new double[]{
                                    fmv[4] + cr[0],
                                    fmv[5] + cr[1] + offsetY,
                                    cr[2]
                            });
                        }
                    }
                }
            }

            // Strip watermark logos from 'map' sprite if present
            Set<String> mapHide = new HashSet<>(Arrays.asList("logo4399", "logo_main", "logo_mine"));
            List<String> layerNames = Arrays.asList("bg", "map", "front", "front_fix");
            Map<String, int[]> renderedLayers = new LinkedHashMap<>();

            for (String lname : layerNames) {
                DepthState lds = named.get(lname);
                if (lds == null) continue;
                CharacterTag lct = swf.getCharacter(lds.characterId);
                double[] lmv = getMatrixValues(lds.matrix);
                double layerYOffset = ("bg".equals(lname)) ? 0.0 : offsetY;
                boolean hasScaleOrRotate = Math.abs(lmv[0] - 1.0) > 1e-4
                        || Math.abs(lmv[1] - 1.0) > 1e-4
                        || Math.abs(lmv[2]) > 1e-4
                        || Math.abs(lmv[3]) > 1e-4;

                File pngFile = new File(outDir, lname + ".png");
                if (lct instanceof DefineSpriteTag && !hasScaleOrRotate) {
                    DefineSpriteTag lsp = (DefineSpriteTag) lct;
                    stripDebugTagsRecursive(swf, lsp, mapHide, new HashSet<>());
                    Timeline layerTl = lsp.getTimeline();
                    RECT layerRect = computeSpriteRenderRect(swf, lsp, mapHide, true);

                    SerializableImage simg = SWF.frameToImageGet(
                            layerTl, 0, 0, null, 0, layerRect,
                            new Matrix(), new ColorTransform(), null, 1.0, false, 1
                    );
                    if (simg != null) {
                        int[] bounds = new int[4];
                        if (saveTrimmedFromImage(simg, layerRect, pngFile, bounds)) {
                            int worldX = (int) Math.round(lmv[4]) + bounds[0];
                            int worldY = (int) Math.round(lmv[5] + layerYOffset) + bounds[1];
                            renderedLayers.put(lname, new int[]{worldX, worldY, bounds[2], bounds[3]});
                        }
                    }
                } else if (lct instanceof DrawableTag) {
                    // Render directly placed DrawableTag (or scaled/rotated sprite) in root stage coordinates
                    try (FileInputStream copyFis = new FileInputStream(swfPath)) {
                        SWF copySwf = new SWF(copyFis, false);
                        List<Tag> rootRemove = new ArrayList<>();
                        boolean beforeFirstShow = true;
                        for (Tag t : copySwf.getTags()) {
                            if (t instanceof com.jpexs.decompiler.flash.tags.ShowFrameTag) {
                                beforeFirstShow = false;
                            } else if (beforeFirstShow && t instanceof PlaceObjectTypeTag) {
                                PlaceObjectTypeTag pt = (PlaceObjectTypeTag) t;
                                String iname = pt.getInstanceName();
                                if (!lname.equals(iname)) {
                                    rootRemove.add(t);
                                }
                            }
                        }
                        for (Tag rt : rootRemove) {
                            copySwf.removeTag(rt);
                        }
                        CharacterTag copyChar = copySwf.getCharacter(lds.characterId);
                        if (copyChar instanceof DefineSpriteTag) {
                            stripDebugTagsRecursive(copySwf, (DefineSpriteTag) copyChar, mapHide, new HashSet<>());
                        }
                        copySwf.resetTimeline();
                        double[] rr = rectFromPlacement(swf, lds.characterId, lds.matrix);
                        RECT worldRect = new RECT(
                                (int) Math.floor(rr[0] * TWIPS_PER_PX) - 400,
                                (int) Math.ceil((rr[0] + rr[2]) * TWIPS_PER_PX) + 400,
                                (int) Math.floor(rr[1] * TWIPS_PER_PX) - 400,
                                (int) Math.ceil((rr[1] + rr[3]) * TWIPS_PER_PX) + 400
                        );
                        SerializableImage simg = SWF.frameToImageGet(
                                copySwf.getTimeline(), 0, 0, null, 0, worldRect,
                                new Matrix(), new ColorTransform(), null, 1.0, false, 1
                        );
                        if (simg != null) {
                            int[] bounds = new int[4];
                            if (saveTrimmedFromImage(simg, worldRect, pngFile, bounds)) {
                                int worldX = bounds[0];
                                int worldY = (int) Math.round(layerYOffset) + bounds[1];
                                renderedLayers.put(lname, new int[]{worldX, worldY, bounds[2], bounds[3]});
                            }
                        }
                    }
                }
            }

            // Fallback: if bg wasn't a sprite, check root bg bounds via root render with only bg visible? Most maps have sprite bg.
            StringBuilder sb = new StringBuilder();
            sb.append("{\n");
            sb.append("  \"left\": ").append(fmtNum(left)).append(",\n");
            sb.append("  \"right\": ").append(fmtNum(right)).append(",\n");
            sb.append("  \"bottom\": ").append(fmtNum(bottom + offsetY)).append(",\n");
            sb.append("  \"rawBottom\": ").append(fmtNum(bottom)).append(",\n");
            sb.append("  \"playerBottom\": ").append(fmtNum(playerBottom + offsetY)).append(",\n");
            sb.append("  \"offsetY\": ").append(fmtNum(offsetY)).append(",\n");
            sb.append("  \"p1\": [").append(fmtNum(p1[0])).append(", ").append(fmtNum(p1[1])).append("],\n");
            sb.append("  \"p2\": [").append(fmtNum(p2[0])).append(", ").append(fmtNum(p2[1])).append("],\n");
            sb.append("  \"floors\": [");
            for (int i = 0; i < floors.size(); i++) {
                double[] fl = floors.get(i);
                if (i > 0) sb.append(", ");
                sb.append("{\"xFrom\": ").append(fmtNum(fl[0]))
                  .append(", \"xTo\": ").append(fmtNum(fl[0] + fl[2]))
                  .append(", \"y\": ").append(fmtNum(fl[1])).append("}");
            }
            sb.append("],\n");
            sb.append("  \"layers\": {\n");
            int li = 0;
            for (Map.Entry<String, int[]> e : renderedLayers.entrySet()) {
                int[] b = e.getValue();
                sb.append("    ").append(jsonEscape(e.getKey())).append(": {\"x\": ").append(b[0])
                  .append(", \"y\": ").append(b[1])
                  .append(", \"w\": ").append(b[2])
                  .append(", \"h\": ").append(b[3]).append("}");
                sb.append(++li < renderedLayers.size() ? ",\n" : "\n");
            }
            sb.append("  }\n");
            sb.append("}\n");

            try (Writer w = new OutputStreamWriter(new FileOutputStream(new File(outDir, "map.json")), StandardCharsets.UTF_8)) {
                w.write(sb.toString());
            }
        }
    }

    static void extractSprites(String swfPath, String specPath) throws Exception {
        // spec file lines:
        // HIDE:<comma-separated names>
        // SPRITE:<spriteId>:<outDir>:<trackChildrenCsv>:<checkSelfBounds 0|1>
        Set<String> extraHide = new HashSet<>();
        List<String[]> jobs = new ArrayList<>();
        try (BufferedReader br = new BufferedReader(new InputStreamReader(new FileInputStream(specPath), StandardCharsets.UTF_8))) {
            String line;
            while ((line = br.readLine()) != null) {
                line = line.trim();
                if (line.isEmpty() || line.startsWith("#")) continue;
                if (line.startsWith("HIDE:")) {
                    String rest = line.substring(5).trim();
                    if (!rest.isEmpty()) {
                        for (String n : rest.split(",")) {
                            if (!n.trim().isEmpty()) extraHide.add(n.trim());
                        }
                    }
                } else if (line.startsWith("SPRITE:")) {
                    jobs.add(line.substring(7).split(":", -1));
                }
            }
        }

        try (FileInputStream fis = new FileInputStream(swfPath)) {
            SWF swf = new SWF(fis, false);
            for (String[] job : jobs) {
                int cid = Integer.parseInt(job[0]);
                File outDir = new File(job[1]);
                Set<String> track = new LinkedHashSet<>();
                if (job.length > 2 && !job[2].isEmpty()) {
                    for (String n : job[2].split(",")) {
                        if (!n.trim().isEmpty()) track.add(n.trim());
                    }
                }
                boolean checkSelfBounds = job.length > 3 && "1".equals(job[3]);
                CharacterTag ct = swf.getCharacter(cid);
                if (!(ct instanceof DefineSpriteTag)) {
                    throw new IllegalStateException("Character " + cid + " is not DefineSpriteTag in " + swfPath);
                }
                DefineSpriteTag sp = (DefineSpriteTag) ct;
                Map<String, Object> meta = extractSpriteTimeline(swf, sp, new File(outDir, "frames"), extraHide, track, checkSelfBounds, true);

                @SuppressWarnings("unchecked")
                Map<String, Integer> disc = (Map<String, Integer>) meta.get("discoveredChildren");
                Map<String, double[]> aiRanges = null;
                if (disc.containsKey("AImain")) {
                    aiRanges = extractAiRanges(swf, disc.get("AImain"));
                }
                outDir.mkdirs();
                try (Writer w = new OutputStreamWriter(new FileOutputStream(new File(outDir, "metadata.json")), StandardCharsets.UTF_8)) {
                    w.write(serializeSpriteJson(meta, aiRanges));
                }
            }
        }
    }

    static void exportSymbolImages(String swfPath, File outDir) throws Exception {
        outDir.mkdirs();
        try (FileInputStream fis = new FileInputStream(swfPath)) {
            SWF swf = new SWF(fis, false);
            Map<String, Integer> symbols = findSymbolClasses(swf);
            List<String> exported = new ArrayList<>();
            for (Map.Entry<String, Integer> e : symbols.entrySet()) {
                String name = e.getKey();
                if (!name.startsWith("bsface")) continue;
                CharacterTag ct = swf.getCharacter(e.getValue());
                BufferedImage bi = null;
                if (ct instanceof ImageTag) {
                    SerializableImage si = ((ImageTag) ct).getImageCached();
                    if (si != null) bi = si.getBufferedImage();
                } else if (ct instanceof DefineSpriteTag) {
                    DefineSpriteTag sp = (DefineSpriteTag) ct;
                    RECT r = sp.getRect();
                    SerializableImage si = SWF.frameToImageGet(
                            sp.getTimeline(), 0, 0, null, 0, r,
                            new Matrix(), new ColorTransform(), null, 1.0, false, 1
                    );
                    if (si != null) bi = si.getBufferedImage();
                }
                if (bi != null) {
                    ImageIO.write(bi, "PNG", new File(outDir, name + ".png"));
                    exported.add(name);
                }
            }
            StringBuilder sb = new StringBuilder();
            sb.append("[");
            for (int i = 0; i < exported.size(); i++) {
                if (i > 0) sb.append(", ");
                sb.append(jsonEscape(exported.get(i)));
            }
            sb.append("]\n");
            try (Writer w = new OutputStreamWriter(new FileOutputStream(new File(outDir, "bsfaces.json")), StandardCharsets.UTF_8)) {
                w.write(sb.toString());
            }
        }
    }

    static void extractSymbolSpritesRaw(String swfPath, String specPath) throws Exception {
        // spec lines: SYM:<symbolName>:<outDir> OR CID:<cid>:<outDir>
        List<String[]> jobs = new ArrayList<>();
        try (BufferedReader br = new BufferedReader(new InputStreamReader(new FileInputStream(specPath), StandardCharsets.UTF_8))) {
            String line;
            while ((line = br.readLine()) != null) {
                line = line.trim();
                if (line.isEmpty() || line.startsWith("#")) continue;
                jobs.add(line.split(":", -1));
            }
        }
        try (FileInputStream fis = new FileInputStream(swfPath)) {
            SWF swf = new SWF(fis, false);
            Map<String, Integer> symbols = findSymbolClasses(swf);
            for (String[] job : jobs) {
                if (job.length < 3) continue;
                String kind = job[0];
                int cid = "SYM".equals(kind) ? symbols.getOrDefault(job[1], -1) : Integer.parseInt(job[1]);
                if (cid <= 0) continue;
                CharacterTag ct = swf.getCharacter(cid);
                if (!(ct instanceof DefineSpriteTag)) continue;
                File outDir = new File(job[2]);
                Map<String, Object> meta = extractSpriteTimeline(swf, (DefineSpriteTag) ct, new File(outDir, "frames"), null, null, false, false);
                outDir.mkdirs();
                try (Writer w = new OutputStreamWriter(new FileOutputStream(new File(outDir, "metadata.json")), StandardCharsets.UTF_8)) {
                    w.write(serializeSpriteJson(meta, null));
                }
            }
        }
    }

    static int resolveFrameExpr(Timeline tl, String expr) {
        if (expr.matches("\\d+")) {
            return Math.max(0, Integer.parseInt(expr) - 1);
        }
        String lbl = expr;
        int offset = 0;
        int plus = expr.indexOf('+');
        if (plus > 0) {
            lbl = expr.substring(0, plus);
            offset = Integer.parseInt(expr.substring(plus + 1));
        }
        int base = tl.getFrameWithLabel(lbl);
        if (base < 0) base = 0;
        return Math.min(Math.max(0, tl.getFrameCount() - 1), base + offset);
    }

    static void renderFramesSpec(String swfPath, String specPath) throws Exception {
        // spec lines: SYM|CID:<target>:<frameExpr>:<outPng>:<TRIM|STAGE>[:<hideCsv>]
        List<String[]> jobs = new ArrayList<>();
        try (BufferedReader br = new BufferedReader(new InputStreamReader(new FileInputStream(specPath), StandardCharsets.UTF_8))) {
            String line;
            while ((line = br.readLine()) != null) {
                line = line.trim();
                if (line.isEmpty() || line.startsWith("#")) continue;
                jobs.add(line.split(":", -1));
            }
        }
        try (FileInputStream fis = new FileInputStream(swfPath)) {
            SWF swf = new SWF(fis, false);
            Map<String, Integer> symbols = findSymbolClasses(swf);
            for (String[] job : jobs) {
                if (job.length < 5) continue;
                String kind = job[0];
                int cid = "SYM".equals(kind) ? symbols.getOrDefault(job[1], -1) : Integer.parseInt(job[1]);
                if (cid <= 0) continue;
                File outPng = new File(job[3]);
                if (outPng.getParentFile() != null) outPng.getParentFile().mkdirs();
                boolean trim = "TRIM".equals(job[4]);

                Set<String> hideSet = new HashSet<>();
                if (job.length > 5 && !job[5].trim().isEmpty()) {
                    for (String hn : job[5].split(",")) {
                        if (!hn.trim().isEmpty()) hideSet.add(hn.trim());
                    }
                }

                SWF targetSwf = swf;
                FileInputStream extraFis = null;
                try {
                    if (!hideSet.isEmpty()) {
                        extraFis = new FileInputStream(swfPath);
                        targetSwf = new SWF(extraFis, false);
                    }
                    CharacterTag ct = targetSwf.getCharacter(cid);
                    if (ct instanceof ImageTag) {
                        SerializableImage si = ((ImageTag) ct).getImageCached();
                        if (si != null) ImageIO.write(si.getBufferedImage(), "PNG", outPng);
                        continue;
                    }
                    if (!(ct instanceof DefineSpriteTag)) continue;
                    DefineSpriteTag sp = (DefineSpriteTag) ct;
                    if (!hideSet.isEmpty()) {
                        stripNamedTagsRecursive(targetSwf, sp, hideSet, new HashSet<>());
                    }
                    Timeline tl = sp.getTimeline();
                    int fi = resolveFrameExpr(tl, job[2]);
                    RECT r = trim ? computeSpriteRenderRect(targetSwf, sp, null, false) : targetSwf.displayRect;
                    SerializableImage simg = SWF.frameToImageGet(
                            tl, fi, fi, null, 0, r,
                            new Matrix(), new ColorTransform(), null, 1.0, false, 1
                    );
                    if (simg == null) continue;
                    if (trim) {
                        int[] dummy = new int[4];
                        saveTrimmedFromImage(simg, r, outPng, dummy);
                    } else {
                        ImageIO.write(simg.getBufferedImage(), "PNG", outPng);
                    }
                } finally {
                    if (extraFis != null) extraFis.close();
                }
            }
        }
    }

    public static void main(String[] args) throws Exception {
        silenceLogging();
        if (args.length < 3) {
            System.err.println("Usage:");
            System.err.println("  RenderSwfBatch --inspect <swf> <out.json>");
            System.err.println("  RenderSwfBatch --extract-sprites <swf> <spec.txt>");
            System.err.println("  RenderSwfBatch --extract-raw-sprites <swf> <spec.txt>");
            System.err.println("  RenderSwfBatch --render-frames <swf> <spec.txt>");
            System.err.println("  RenderSwfBatch --extract-map <swf> <out_dir>");
            System.err.println("  RenderSwfBatch --export-bsfaces <swf> <out_dir>");
            System.exit(2);
        }
        String mode = args[0];
        if ("--inspect".equals(mode)) {
            inspectSwf(args[1], new File(args[2]));
        } else if ("--extract-sprites".equals(mode)) {
            extractSprites(args[1], args[2]);
        } else if ("--extract-raw-sprites".equals(mode)) {
            extractSymbolSpritesRaw(args[1], args[2]);
        } else if ("--render-frames".equals(mode)) {
            renderFramesSpec(args[1], args[2]);
        } else if ("--extract-map".equals(mode)) {
            extractMap(args[1], new File(args[2]));
        } else if ("--export-bsfaces".equals(mode)) {
            exportSymbolImages(args[1], new File(args[2]));
        } else {
            throw new IllegalArgumentException("Unknown mode: " + mode);
        }
    }
}
