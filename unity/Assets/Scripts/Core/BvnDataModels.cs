using System;
using System.Collections.Generic;

namespace Bvn.Core
{
    public struct FloatRect
    {
        public float X;
        public float Y;
        public float Width;
        public float Height;

        public FloatRect(float x, float y, float w, float h)
        {
            X = x; Y = y; Width = w; Height = h;
        }

        public bool IsEmpty => Width <= 0f || Height <= 0f;
        public float Right => X + Width;
        public float Bottom => Y + Height;
        public float CenterX => X + Width * 0.5f;
        public float CenterY => Y + Height * 0.5f;

        /// <summary>Transform local Flash rectangle to world Flash rectangle using facing direction.</summary>
        public FloatRect Transform(float originX, float originY, int direct)
        {
            float wx = X * direct + originX - (direct < 0 ? Width : 0f);
            float wy = Y + originY;
            return new FloatRect(wx, wy, Width, Height);
        }

        public bool Overlaps(FloatRect other)
        {
            if (IsEmpty || other.IsEmpty) return false;
            return X < other.Right && Right > other.X && Y < other.Bottom && Bottom > other.Y;
        }

        public FloatRect Intersection(FloatRect other)
        {
            if (!Overlaps(other)) return default;
            float x1 = Math.Max(X, other.X);
            float y1 = Math.Max(Y, other.Y);
            float x2 = Math.Min(Right, other.Right);
            float y2 = Math.Min(Bottom, other.Bottom);
            return new FloatRect(x1, y1, Math.Max(0f, x2 - x1), Math.Max(0f, y2 - y1));
        }

        public static FloatRect FromJsonList(List<object> list)
        {
            if (list == null || list.Count < 4) return default;
            return new FloatRect(
                JsonMini.ToFloat(list[0]),
                JsonMini.ToFloat(list[1]),
                JsonMini.ToFloat(list[2]),
                JsonMini.ToFloat(list[3]));
        }
    }

    public sealed class AtlasPageInfo
    {
        public string File;
        public int Width;
        public int Height;
    }

    public sealed class SpriteUvInfo
    {
        public int Page;
        public int X;
        public int Y;
        public int W;
        public int H;
        public int Ox;
        public int Oy;
    }

    public sealed class ChildSpawnInfo
    {
        public int Cid;
        public float X;
        public float Y;
        public FloatRect Rect;
    }

    public sealed class TimelineFrameData
    {
        public int FrameNumber; // 1-based
        public int SpriteIndex = -1;
        public int W;
        public int H;
        public int Ox;
        public int Oy;
        public List<string> Labels = new List<string>();
        public List<int> Sounds = new List<int>();
        public FloatRect? Bdmn;
        public Dictionary<string, FloatRect> Hits = new Dictionary<string, FloatRect>(StringComparer.Ordinal);
        public Dictionary<string, FloatRect> Checks = new Dictionary<string, FloatRect>(StringComparer.Ordinal);
        public Dictionary<string, ChildSpawnInfo> Spawns = new Dictionary<string, ChildSpawnInfo>(StringComparer.Ordinal);
    }

    public sealed class SpriteTimelineData
    {
        public int SpriteId;
        public int FrameCount;
        public List<AtlasPageInfo> Atlases = new List<AtlasPageInfo>();
        public List<SpriteUvInfo> Sprites = new List<SpriteUvInfo>();
        public Dictionary<string, FloatRect> AiRanges = new Dictionary<string, FloatRect>(StringComparer.Ordinal);
        public Dictionary<string, int> DiscoveredChildren = new Dictionary<string, int>(StringComparer.Ordinal);
        public List<TimelineFrameData> Frames = new List<TimelineFrameData>();
        public Dictionary<string, int> LabelToFrame = new Dictionary<string, int>(StringComparer.Ordinal);
        public Dictionary<int, List<object>> FrameScripts = new Dictionary<int, List<object>>();

        public int GetLabelFrame(string label)
        {
            if (string.IsNullOrEmpty(label)) return -1;
            return LabelToFrame.TryGetValue(label, out int f) ? f : -1;
        }

        public static SpriteTimelineData FromDict(Dictionary<string, object> d)
        {
            var res = new SpriteTimelineData
            {
                SpriteId = JsonMini.GetInt(d, "spriteId"),
                FrameCount = JsonMini.GetInt(d, "frameCount")
            };
            var atlases = JsonMini.GetList(d, "atlases");
            if (atlases != null)
            {
                foreach (var obj in atlases)
                {
                    if (obj is Dictionary<string, object> ad)
                        res.Atlases.Add(new AtlasPageInfo
                        {
                            File = JsonMini.GetString(ad, "file"),
                            Width = JsonMini.GetInt(ad, "w"),
                            Height = JsonMini.GetInt(ad, "h")
                        });
                }
            }
            var sprites = JsonMini.GetList(d, "sprites");
            if (sprites != null)
            {
                foreach (var obj in sprites)
                {
                    if (obj is Dictionary<string, object> sd)
                        res.Sprites.Add(new SpriteUvInfo
                        {
                            Page = JsonMini.GetInt(sd, "p"),
                            X = JsonMini.GetInt(sd, "x"),
                            Y = JsonMini.GetInt(sd, "y"),
                            W = JsonMini.GetInt(sd, "w"),
                            H = JsonMini.GetInt(sd, "h"),
                            Ox = JsonMini.GetInt(sd, "ox"),
                            Oy = JsonMini.GetInt(sd, "oy")
                        });
                }
            }
            var ai = JsonMini.GetDict(d, "aiRanges");
            if (ai != null)
            {
                foreach (var kv in ai)
                    if (kv.Value is List<object> l) res.AiRanges[kv.Key] = FloatRect.FromJsonList(l);
            }
            var disc = JsonMini.GetDict(d, "discoveredChildren");
            if (disc != null)
            {
                foreach (var kv in disc)
                    res.DiscoveredChildren[kv.Key] = JsonMini.ToInt(kv.Value);
            }
            var frames = JsonMini.GetList(d, "frames");
            if (frames != null)
            {
                foreach (var fobj in frames)
                {
                    if (!(fobj is Dictionary<string, object> fd)) continue;
                    var fr = new TimelineFrameData
                    {
                        FrameNumber = JsonMini.GetInt(fd, "i"),
                        SpriteIndex = JsonMini.GetInt(fd, "s", -1),
                        W = JsonMini.GetInt(fd, "w"),
                        H = JsonMini.GetInt(fd, "h"),
                        Ox = JsonMini.GetInt(fd, "ox"),
                        Oy = JsonMini.GetInt(fd, "oy")
                    };
                    var lbls = JsonMini.GetList(fd, "labels");
                    if (lbls != null)
                    {
                        foreach (var l in lbls)
                        {
                            string s = Convert.ToString(l) ?? "";
                            if (!string.IsNullOrEmpty(s))
                            {
                                fr.Labels.Add(s);
                                if (!res.LabelToFrame.ContainsKey(s))
                                    res.LabelToFrame[s] = fr.FrameNumber;
                            }
                        }
                    }
                    var snds = JsonMini.GetList(fd, "sounds");
                    if (snds != null)
                    {
                        foreach (var s in snds) fr.Sounds.Add(JsonMini.ToInt(s));
                    }
                    var bd = JsonMini.GetList(fd, "bdmn");
                    if (bd != null) fr.Bdmn = FloatRect.FromJsonList(bd);
                    var hits = JsonMini.GetDict(fd, "hits");
                    if (hits != null)
                    {
                        foreach (var kv in hits)
                            if (kv.Value is List<object> hl) fr.Hits[kv.Key] = FloatRect.FromJsonList(hl);
                    }
                    var chks = JsonMini.GetDict(fd, "checks");
                    if (chks != null)
                    {
                        foreach (var kv in chks)
                            if (kv.Value is List<object> cl) fr.Checks[kv.Key] = FloatRect.FromJsonList(cl);
                    }
                    var spawns = JsonMini.GetDict(fd, "spawns");
                    if (spawns != null)
                    {
                        foreach (var kv in spawns)
                        {
                            if (kv.Value is Dictionary<string, object> sd)
                            {
                                fr.Spawns[kv.Key] = new ChildSpawnInfo
                                {
                                    Cid = JsonMini.GetInt(sd, "cid"),
                                    X = JsonMini.GetFloat(sd, "x"),
                                    Y = JsonMini.GetFloat(sd, "y"),
                                    Rect = FloatRect.FromJsonList(JsonMini.GetList(sd, "rect"))
                                };
                            }
                        }
                    }
                    res.Frames.Add(fr);
                }
            }
            var scripts = JsonMini.GetDict(d, "scripts");
            if (scripts != null)
            {
                foreach (var kv in scripts)
                {
                    if (int.TryParse(kv.Key, out int fn) && kv.Value is List<object> ast)
                        res.FrameScripts[fn] = ast;
                }
            }
            return res;
        }
    }

    public sealed class FighterVariantData
    {
        public string Id;
        public int StartFrame;
        public int McId;
        public int ComicType;
        public float Speed = 6f;
        public float JumpPower = 15f;
        public float Heavy = 2f;
        public FighterDefenseType DefenseType = FighterDefenseType.Hand;
        public Dictionary<string, HitVo> Hits = new Dictionary<string, HitVo>(StringComparer.Ordinal);
        public Dictionary<string, string> BishaFaces = new Dictionary<string, string>(StringComparer.Ordinal);
        public List<string> HurtSounds = new List<string>();
        public List<string> HurtFlySounds = new List<string>();
        public List<string> DieSounds = new List<string>();
        public List<object> ExtraStmts = new List<object>();
    }

    public sealed class FighterBundleData
    {
        public string Pack;
        public List<FighterVariantData> Variants = new List<FighterVariantData>();
        public Dictionary<int, FighterVariantData> FrameForms = new Dictionary<int, FighterVariantData>();
        public Dictionary<int, SpriteTimelineData> Mcs = new Dictionary<int, SpriteTimelineData>();
        public Dictionary<int, SpriteTimelineData> Children = new Dictionary<int, SpriteTimelineData>();
        public Dictionary<int, string> SoundCids = new Dictionary<int, string>();
        public Dictionary<string, string> SoundSymbols = new Dictionary<string, string>(StringComparer.Ordinal);
        public List<string> BsFaces = new List<string>();

        public FighterVariantData GetVariant(string variantId)
        {
            foreach (var v in Variants)
                if (v.Id == variantId) return v;
            return Variants.Count > 0 ? Variants[0] : null;
        }

        public static FighterBundleData FromJson(string json)
        {
            var d = JsonMini.ParseDict(json);
            var b = new FighterBundleData { Pack = JsonMini.GetString(d, "pack") };
            var vlist = JsonMini.GetList(d, "variants");
            if (vlist != null)
            {
                foreach (var vo in vlist)
                {
                    if (!(vo is Dictionary<string, object> vd)) continue;
                    var v = new FighterVariantData
                    {
                        Id = JsonMini.GetString(vd, "id"),
                        StartFrame = JsonMini.GetInt(vd, "startFrame", 1),
                        McId = JsonMini.GetInt(vd, "mcId"),
                        ComicType = JsonMini.GetInt(vd, "comicType")
                    };
                    var props = JsonMini.GetDict(vd, "props");
                    if (props != null)
                    {
                        v.Speed = JsonMini.GetFloat(props, "speed", 6f);
                        v.JumpPower = JsonMini.GetFloat(props, "jumpPower", 15f);
                        v.Heavy = JsonMini.GetFloat(props, "heavy", 2f);
                        v.DefenseType = (FighterDefenseType)JsonMini.GetInt(props, "defenseType", 1);
                    }
                    var hits = JsonMini.GetDict(vd, "hits");
                    if (hits != null)
                    {
                        foreach (var kv in hits)
                        {
                            if (kv.Value is Dictionary<string, object> hd)
                                v.Hits[kv.Key] = HitVo.FromDict(kv.Key, hd);
                        }
                    }
                    var bfs = JsonMini.GetDict(vd, "bishaFaces");
                    if (bfs != null)
                    {
                        foreach (var kv in bfs)
                            v.BishaFaces[kv.Key] = Convert.ToString(kv.Value) ?? "";
                    }
                    var snds = JsonMini.GetDict(vd, "sounds");
                    if (snds != null)
                    {
                        AddSoundList(snds, "defineHurtSound", v.HurtSounds);
                        AddSoundList(snds, "defineHurtFlySound", v.HurtFlySounds);
                        AddSoundList(snds, "defineDieSound", v.DieSounds);
                    }
                    var extra = JsonMini.GetList(vd, "extraStmts");
                    if (extra != null) v.ExtraStmts = extra;
                    b.Variants.Add(v);
                }
            }
            var fforms = JsonMini.GetDict(d, "frameForms");
            if (fforms != null)
            {
                foreach (var kv in fforms)
                {
                    if (!int.TryParse(kv.Key, out int fn) || !(kv.Value is Dictionary<string, object> fd)) continue;
                    var fv = new FighterVariantData
                    {
                        Id = $"{b.Pack}_f{fn}",
                        StartFrame = fn - 1,
                        McId = JsonMini.GetInt(fd, "mcId")
                    };
                    var props = JsonMini.GetDict(fd, "props");
                    if (props != null)
                    {
                        fv.Speed = JsonMini.GetFloat(props, "speed", 6f);
                        fv.JumpPower = JsonMini.GetFloat(props, "jumpPower", 15f);
                        fv.Heavy = JsonMini.GetFloat(props, "heavy", 2f);
                        fv.DefenseType = (FighterDefenseType)JsonMini.GetInt(props, "defenseType", 1);
                    }
                    var hits = JsonMini.GetDict(fd, "hits");
                    if (hits != null)
                        foreach (var hkv in hits)
                            if (hkv.Value is Dictionary<string, object> hd)
                                fv.Hits[hkv.Key] = HitVo.FromDict(hkv.Key, hd);
                    var bfs = JsonMini.GetDict(fd, "bishaFaces");
                    if (bfs != null)
                        foreach (var bkv in bfs)
                            fv.BishaFaces[bkv.Key] = Convert.ToString(bkv.Value) ?? "";
                    var snds = JsonMini.GetDict(fd, "sounds");
                    if (snds != null)
                    {
                        AddSoundList(snds, "defineHurtSound", fv.HurtSounds);
                        AddSoundList(snds, "defineHurtFlySound", fv.HurtFlySounds);
                        AddSoundList(snds, "defineDieSound", fv.DieSounds);
                    }
                    var extra = JsonMini.GetList(fd, "extraStmts");
                    if (extra != null) fv.ExtraStmts = extra;
                    b.FrameForms[fn] = fv;
                }
            }
            var mcs = JsonMini.GetDict(d, "mcs");
            if (mcs != null)
            {
                foreach (var kv in mcs)
                    if (int.TryParse(kv.Key, out int cid) && kv.Value is Dictionary<string, object> md)
                        b.Mcs[cid] = SpriteTimelineData.FromDict(md);
            }
            var ch = JsonMini.GetDict(d, "children");
            if (ch != null)
            {
                foreach (var kv in ch)
                    if (int.TryParse(kv.Key, out int cid) && kv.Value is Dictionary<string, object> cd)
                        b.Children[cid] = SpriteTimelineData.FromDict(cd);
            }
            var sc = JsonMini.GetDict(d, "soundCids");
            if (sc != null)
            {
                foreach (var kv in sc)
                    if (int.TryParse(kv.Key, out int cid))
                        b.SoundCids[cid] = Convert.ToString(kv.Value) ?? "";
            }
            var ss = JsonMini.GetDict(d, "soundSymbols");
            if (ss != null)
            {
                foreach (var kv in ss)
                    b.SoundSymbols[kv.Key] = Convert.ToString(kv.Value) ?? "";
            }
            var bfl = JsonMini.GetList(d, "bsfaces");
            if (bfl != null)
            {
                foreach (var item in bfl)
                    b.BsFaces.Add(Convert.ToString(item) ?? "");
            }
            return b;
        }

        private static void AddSoundList(Dictionary<string, object> dict, string key, List<string> target)
        {
            var l = JsonMini.GetList(dict, key);
            if (l == null) return;
            foreach (var o in l)
            {
                string s = Convert.ToString(o) ?? "";
                if (!string.IsNullOrEmpty(s)) target.Add(s);
            }
        }
    }

    public sealed class AssistBundleData
    {
        public string Pack;
        public string Id;
        public Dictionary<string, HitVo> Actions = new Dictionary<string, HitVo>(StringComparer.Ordinal);
        public SpriteTimelineData Main;
        public Dictionary<int, SpriteTimelineData> Children = new Dictionary<int, SpriteTimelineData>();
        public Dictionary<int, string> SoundCids = new Dictionary<int, string>();
        public Dictionary<string, string> SoundSymbols = new Dictionary<string, string>(StringComparer.Ordinal);

        public static AssistBundleData FromJson(string json)
        {
            var d = JsonMini.ParseDict(json);
            var b = new AssistBundleData
            {
                Pack = JsonMini.GetString(d, "pack"),
                Id = JsonMini.GetString(d, "id")
            };
            var acts = JsonMini.GetDict(d, "actions");
            if (acts != null)
            {
                foreach (var kv in acts)
                    if (kv.Value is Dictionary<string, object> hd)
                        b.Actions[kv.Key] = HitVo.FromDict(kv.Key, hd);
            }
            var main = JsonMini.GetDict(d, "main");
            if (main != null) b.Main = SpriteTimelineData.FromDict(main);
            var ch = JsonMini.GetDict(d, "children");
            if (ch != null)
            {
                foreach (var kv in ch)
                    if (int.TryParse(kv.Key, out int cid) && kv.Value is Dictionary<string, object> cd)
                        b.Children[cid] = SpriteTimelineData.FromDict(cd);
            }
            var asc = JsonMini.GetDict(d, "soundCids");
            if (asc != null)
            {
                foreach (var kv in asc)
                    if (int.TryParse(kv.Key, out int cid))
                        b.SoundCids[cid] = Convert.ToString(kv.Value) ?? "";
            }
            var ass = JsonMini.GetDict(d, "soundSymbols");
            if (ass != null)
            {
                foreach (var kv in ass)
                    b.SoundSymbols[kv.Key] = Convert.ToString(kv.Value) ?? "";
            }
            return b;
        }
    }

    public sealed class MapFloor
    {
        public float XFrom;
        public float XTo;
        public float Y;

        public bool HitTest(float x, float prevY, float nextY)
        {
            if (x < XFrom || x > XTo) return false;
            return prevY <= Y + 2f && nextY >= Y;
        }
    }

    public sealed class MapLayerPlacement
    {
        public string Name;
        public int X;
        public int Y;
        public int W;
        public int H;
    }

    public sealed class MapBundleData
    {
        public string Id;
        public string Bgm;
        public float Left;
        public float Right = 960f;
        public float Bottom = 600f;
        public float PlayerBottom = 540f;
        public float P1X = 350f;
        public float P1Y = 500f;
        public float P2X = 630f;
        public float P2Y = 500f;
        public List<MapFloor> Floors = new List<MapFloor>();
        public Dictionary<string, MapLayerPlacement> Layers = new Dictionary<string, MapLayerPlacement>(StringComparer.Ordinal);

        public static MapBundleData FromJson(string json)
        {
            var d = JsonMini.ParseDict(json);
            var m = new MapBundleData
            {
                Id = JsonMini.GetString(d, "id"),
                Bgm = JsonMini.GetString(d, "bgm"),
                Left = JsonMini.GetFloat(d, "left", 0f),
                Right = JsonMini.GetFloat(d, "right", 960f),
                Bottom = JsonMini.GetFloat(d, "bottom", 600f),
                PlayerBottom = JsonMini.GetFloat(d, "playerBottom", 540f)
            };
            var p1 = JsonMini.GetList(d, "p1");
            if (p1 != null && p1.Count >= 2) { m.P1X = JsonMini.ToFloat(p1[0]); m.P1Y = JsonMini.ToFloat(p1[1]); }
            var p2 = JsonMini.GetList(d, "p2");
            if (p2 != null && p2.Count >= 2) { m.P2X = JsonMini.ToFloat(p2[0]); m.P2Y = JsonMini.ToFloat(p2[1]); }

            var fl = JsonMini.GetList(d, "floors");
            if (fl != null)
            {
                foreach (var fo in fl)
                {
                    if (fo is Dictionary<string, object> fd)
                        m.Floors.Add(new MapFloor
                        {
                            XFrom = JsonMini.GetFloat(fd, "xFrom"),
                            XTo = JsonMini.GetFloat(fd, "xTo"),
                            Y = JsonMini.GetFloat(fd, "y")
                        });
                }
            }
            var ly = JsonMini.GetDict(d, "layers");
            if (ly != null)
            {
                foreach (var kv in ly)
                {
                    if (kv.Value is Dictionary<string, object> ld)
                        m.Layers[kv.Key] = new MapLayerPlacement
                        {
                            Name = kv.Key,
                            X = JsonMini.GetInt(ld, "x"),
                            Y = JsonMini.GetInt(ld, "y"),
                            W = JsonMini.GetInt(ld, "w"),
                            H = JsonMini.GetInt(ld, "h")
                        };
                }
            }
            return m;
        }
    }

    public sealed class CatalogVariantEntry
    {
        public string Id;
        public string Pack;
        public string Name;
        public string NameEn;
        public List<string> Says = new List<string>();
        public List<string> SaysEn = new List<string>();
        public int ComicType;
        public int StartFrame;
        public Dictionary<string, string> Faces = new Dictionary<string, string>(StringComparer.Ordinal);
        public string BgmUrl;
        public int BgmRate;
        public bool HasSwf = true;
        public bool Extracted;

        public string GetDisplayName(string language)
        {
            if (string.Equals(language, "zh-CN", StringComparison.OrdinalIgnoreCase))
                return !string.IsNullOrEmpty(Name) ? Name : (!string.IsNullOrEmpty(NameEn) ? NameEn : Id);
            return !string.IsNullOrEmpty(NameEn) ? NameEn : (!string.IsNullOrEmpty(Name) ? Name : Id);
        }

        public List<string> GetSays(string language)
        {
            if (string.Equals(language, "zh-CN", StringComparison.OrdinalIgnoreCase))
                return Says.Count > 0 ? Says : SaysEn;
            return SaysEn.Count > 0 ? SaysEn : Says;
        }
    }

    public sealed class CatalogMapEntry
    {
        public string Pack;
        public string Id;
        public string Name;
        public string NameEn;
        public string Bgm;
        public bool HasSwf = true;
        public bool Extracted;

        public string GetDisplayName(string language)
        {
            if (string.Equals(language, "zh-CN", StringComparison.OrdinalIgnoreCase))
                return !string.IsNullOrEmpty(Name) ? Name : (!string.IsNullOrEmpty(NameEn) ? NameEn : Id);
            return !string.IsNullOrEmpty(NameEn) ? NameEn : (!string.IsNullOrEmpty(Name) ? Name : Id);
        }
    }

    public sealed class CatalogData
    {
        public List<CatalogVariantEntry> Fighters = new List<CatalogVariantEntry>();
        public List<CatalogVariantEntry> Assists = new List<CatalogVariantEntry>();
        public List<CatalogMapEntry> Maps = new List<CatalogMapEntry>();
        public Dictionary<string, CatalogVariantEntry> FighterById = new Dictionary<string, CatalogVariantEntry>(StringComparer.Ordinal);
        public Dictionary<string, CatalogVariantEntry> AssistById = new Dictionary<string, CatalogVariantEntry>(StringComparer.Ordinal);
        public Dictionary<string, CatalogMapEntry> MapById = new Dictionary<string, CatalogMapEntry>(StringComparer.Ordinal);

        public static CatalogData FromJson(string json)
        {
            var d = JsonMini.ParseDict(json);
            var cat = new CatalogData();
            ParsePackGroup(JsonMini.GetList(d, "fighters"), cat.Fighters, cat.FighterById);
            ParsePackGroup(JsonMini.GetList(d, "assists"), cat.Assists, cat.AssistById);
            var mlist = JsonMini.GetList(d, "maps");
            if (mlist != null)
            {
                foreach (var mo in mlist)
                {
                    if (!(mo is Dictionary<string, object> md)) continue;
                    var me = new CatalogMapEntry
                    {
                        Pack = JsonMini.GetString(md, "pack"),
                        Id = JsonMini.GetString(md, "id"),
                        Name = JsonMini.GetString(md, "name"),
                        NameEn = JsonMini.GetString(md, "nameEn"),
                        Bgm = JsonMini.GetString(md, "bgm"),
                        HasSwf = JsonMini.GetBool(md, "hasSwf", true),
                        Extracted = JsonMini.GetBool(md, "extracted")
                    };
                    cat.Maps.Add(me);
                    cat.MapById[me.Id] = me;
                    cat.MapById[me.Pack] = me;
                }
            }
            return cat;
        }

        private static void ParsePackGroup(
            List<object> packs,
            List<CatalogVariantEntry> destList,
            Dictionary<string, CatalogVariantEntry> destMap)
        {
            if (packs == null) return;
            foreach (var po in packs)
            {
                if (!(po is Dictionary<string, object> pd)) continue;
                bool extracted = JsonMini.GetBool(pd, "extracted");
                bool hasSwf = JsonMini.GetBool(pd, "hasSwf", true);
                string pack = JsonMini.GetString(pd, "pack");
                var vars = JsonMini.GetList(pd, "variants");
                if (vars == null) continue;
                foreach (var vo in vars)
                {
                    if (!(vo is Dictionary<string, object> vd)) continue;
                    var ve = new CatalogVariantEntry
                    {
                        Id = JsonMini.GetString(vd, "id"),
                        Pack = pack,
                        Name = JsonMini.GetString(vd, "name"),
                        NameEn = JsonMini.GetString(vd, "nameEn"),
                        ComicType = JsonMini.GetInt(vd, "comicType"),
                        StartFrame = JsonMini.GetInt(vd, "startFrame"),
                        HasSwf = hasSwf,
                        Extracted = extracted
                    };
                    var says = JsonMini.GetList(vd, "says");
                    if (says != null)
                        foreach (var s in says) ve.Says.Add(Convert.ToString(s) ?? "");
                    var saysEn = JsonMini.GetList(vd, "saysEn");
                    if (saysEn != null)
                        foreach (var s in saysEn) ve.SaysEn.Add(Convert.ToString(s) ?? "");
                    var faces = JsonMini.GetDict(vd, "faces");
                    if (faces != null)
                        foreach (var kv in faces) ve.Faces[kv.Key] = Convert.ToString(kv.Value) ?? "";
                    var bgm = JsonMini.GetDict(vd, "bgm");
                    if (bgm != null)
                    {
                        ve.BgmUrl = JsonMini.GetString(bgm, "url");
                        ve.BgmRate = JsonMini.GetInt(bgm, "rate", 70);
                    }
                    destList.Add(ve);
                    if (!string.IsNullOrEmpty(ve.Id)) destMap[ve.Id] = ve;
                }
            }
        }
    }

    public enum VisualEventKind
    {
        Effect,
        Shine,
        BishaCutIn,
        BishaEnd,
        ShadowStart,
        ShadowEnd,
        ShadowTrailSample,
        Shake,
        SlowDown,
        SteelHit,
        SpecialStatusStart,
        SpecialStatusEnd,
        BuffAuraStart,
        BuffAuraEnd,
        BlackBackPause,
        BlackBackResume,
        GlowStart,
        GlowEnd
    }

    public struct VisualEvent
    {
        public VisualEventKind Kind;
        public string Id;
        public float X;
        public float Y;
        public int Direct;
        public HitType HitType;
        public FighterDefenseType DefenseType;
        public int ColorRgb;
        public float Alpha;
        public int DurationMs;
        public float PowX;
        public float PowY;
        public string FighterPack;
        public string FaceName;
        public bool IsSuper;
        public int EntityId;
        public int TintR;
        public int TintG;
        public int TintB;
    }

    public sealed class EffectDefData
    {
        public string Id;
        public string ClassName;
        public string Sound;
        public string BlendMode = "normal";
        public int FreezeMs;
        public bool RandRotate;
        public bool FollowDirect;
        public bool IsSpecial;
        public bool IsBuff;
        public bool IsSteelHit;
        public string SpecialEffectId;
        public int ShineColor = 0xFFFFFF;
        public float ShineAlpha;
        public float ShakePowX;
        public float ShakePowY;
        public int ShakeTimeMs;
        public float SlowRate;
        public int SlowTimeMs;
        public int TintR;
        public int TintG;
        public int TintB;
        public bool HasTintOffset;
    }

    public sealed class EffectCatalogData
    {
        public Dictionary<string, EffectDefData> Effects = new Dictionary<string, EffectDefData>(StringComparer.Ordinal);
        public Dictionary<string, string> Sounds = new Dictionary<string, string>(StringComparer.Ordinal);
        public List<AtlasPageInfo> Atlases = new List<AtlasPageInfo>();
        public List<SpriteUvInfo> Sprites = new List<SpriteUvInfo>();
        public Dictionary<string, SpriteTimelineData> Clips = new Dictionary<string, SpriteTimelineData>(StringComparer.Ordinal);

        public static EffectCatalogData FromJson(string json)
        {
            var cat = new EffectCatalogData();
            if (string.IsNullOrEmpty(json)) return cat;
            var d = JsonMini.ParseDict(json);

            var effs = JsonMini.GetDict(d, "effects");
            if (effs != null)
            {
                foreach (var kv in effs)
                {
                    if (!(kv.Value is Dictionary<string, object> ed)) continue;
                    var item = new EffectDefData
                    {
                        Id = kv.Key,
                        ClassName = JsonMini.GetString(ed, "className"),
                        Sound = JsonMini.GetString(ed, "sound"),
                        BlendMode = JsonMini.GetString(ed, "blendMode", "normal"),
                        FreezeMs = JsonMini.GetInt(ed, "freeze"),
                        RandRotate = JsonMini.GetBool(ed, "randRotate"),
                        FollowDirect = JsonMini.GetBool(ed, "followDirect"),
                        IsSpecial = JsonMini.GetBool(ed, "isSpecial"),
                        IsBuff = JsonMini.GetBool(ed, "isBuff"),
                        IsSteelHit = JsonMini.GetBool(ed, "isSteelHit"),
                        SpecialEffectId = JsonMini.GetString(ed, "specialEffectId")
                    };
                    var shine = JsonMini.GetDict(ed, "shine");
                    if (shine != null)
                    {
                        item.ShineColor = JsonMini.GetInt(shine, "color", 0xFFFFFF);
                        item.ShineAlpha = JsonMini.GetFloat(shine, "alpha", 0.2f);
                    }
                    var shake = JsonMini.GetDict(ed, "shake");
                    if (shake != null)
                    {
                        float pow = JsonMini.GetFloat(shake, "pow");
                        item.ShakePowX = pow > 0f ? pow : JsonMini.GetFloat(shake, "x");
                        item.ShakePowY = pow > 0f ? pow : JsonMini.GetFloat(shake, "y");
                        item.ShakeTimeMs = JsonMini.GetInt(shake, "time", 300);
                    }
                    var slow = JsonMini.GetDict(ed, "slowDown");
                    if (slow != null)
                    {
                        item.SlowRate = JsonMini.GetFloat(slow, "rate");
                        item.SlowTimeMs = JsonMini.GetInt(slow, "time");
                    }
                    var tco = JsonMini.GetList(ed, "targetColorOffset");
                    if (tco != null && tco.Count >= 3)
                    {
                        item.HasTintOffset = true;
                        item.TintR = JsonMini.ToInt(tco[0]);
                        item.TintG = JsonMini.ToInt(tco[1]);
                        item.TintB = JsonMini.ToInt(tco[2]);
                    }
                    cat.Effects[kv.Key] = item;
                }
            }

            var snds = JsonMini.GetDict(d, "sounds");
            if (snds != null)
                foreach (var kv in snds) cat.Sounds[kv.Key] = Convert.ToString(kv.Value) ?? "";

            var atlases = JsonMini.GetList(d, "atlases");
            if (atlases != null)
            {
                foreach (var ao in atlases)
                {
                    if (ao is Dictionary<string, object> ad)
                        cat.Atlases.Add(new AtlasPageInfo
                        {
                            File = JsonMini.GetString(ad, "file"),
                            Width = JsonMini.GetInt(ad, "w"),
                            Height = JsonMini.GetInt(ad, "h")
                        });
                }
            }
            var sprites = JsonMini.GetList(d, "sprites");
            if (sprites != null)
            {
                foreach (var so in sprites)
                {
                    if (so is Dictionary<string, object> sd)
                        cat.Sprites.Add(new SpriteUvInfo
                        {
                            Page = JsonMini.GetInt(sd, "p"),
                            X = JsonMini.GetInt(sd, "x"),
                            Y = JsonMini.GetInt(sd, "y"),
                            W = JsonMini.GetInt(sd, "w"),
                            H = JsonMini.GetInt(sd, "h"),
                            Ox = JsonMini.GetInt(sd, "ox"),
                            Oy = JsonMini.GetInt(sd, "oy")
                        });
                }
            }
            var clips = JsonMini.GetDict(d, "clips");
            if (clips != null)
            {
                foreach (var kv in clips)
                {
                    if (kv.Value is Dictionary<string, object> cd)
                    {
                        var tl = SpriteTimelineData.FromDict(cd);
                        tl.Atlases = cat.Atlases;
                        tl.Sprites = cat.Sprites;
                        cat.Clips[kv.Key] = tl;
                    }
                }
            }
            return cat;
        }
    }

    public sealed class MissionStageData
    {
        public List<string> Fighters = new List<string>();
        public string Assister;
        public string Map;
        public float AttackRate = 1f;
        public float HpRate = 1f;
    }

    public sealed class MissionLadderData
    {
        public int ComicType; // 0 = Bleach, 1 = Naruto
        public int GameMode;  // 0 = Team, 1 = Single
        public List<MissionStageData> Stages = new List<MissionStageData>();
    }

    public sealed class MissionCatalogData
    {
        public List<MissionLadderData> Ladders = new List<MissionLadderData>();

        public MissionLadderData GetLadder(int comicType, bool isTeamMode)
        {
            int gm = isTeamMode ? 0 : 1;
            foreach (var l in Ladders)
                if (l.ComicType == comicType && l.GameMode == gm) return l;
            return Ladders.Count > 0 ? Ladders[0] : null;
        }

        public static MissionCatalogData FromJson(string json)
        {
            var cat = new MissionCatalogData();
            if (string.IsNullOrEmpty(json)) return cat;
            var d = JsonMini.ParseDict(json);
            var levels = JsonMini.GetList(d, "level");
            if (levels == null) return cat;
            foreach (var lo in levels)
            {
                if (!(lo is Dictionary<string, object> ld)) continue;
                var ladder = new MissionLadderData
                {
                    ComicType = JsonMini.GetInt(ld, "comic_type"),
                    GameMode = JsonMini.GetInt(ld, "game_mode")
                };
                var stages = JsonMini.GetList(ld, "stage");
                if (stages != null)
                {
                    foreach (var so in stages)
                    {
                        if (!(so is Dictionary<string, object> sd)) continue;
                        var st = new MissionStageData
                        {
                            Assister = JsonMini.GetString(sd, "assistant"),
                            Map = JsonMini.GetString(sd, "map")
                        };
                        var fs = JsonMini.GetList(sd, "fighter");
                        if (fs != null)
                            foreach (var f in fs)
                            {
                                string s = Convert.ToString(f) ?? "";
                                if (!string.IsNullOrEmpty(s)) st.Fighters.Add(s);
                            }
                        var props = JsonMini.GetDict(sd, "properties");
                        if (props != null)
                        {
                            float ar = JsonMini.GetFloat(props, "attack_rate", 1f);
                            float hr = JsonMini.GetFloat(props, "hp_rate", 1f);
                            st.AttackRate = ar > 0f ? ar : 1f;
                            st.HpRate = hr > 0f ? hr : 1f;
                        }
                        ladder.Stages.Add(st);
                    }
                }
                cat.Ladders.Add(ladder);
            }
            return cat;
        }
    }

    public sealed class MusouEnemySpawn
    {
        public string Id;
        public int Amount = 1;
        public float Hp = 300f;
        public bool IsBoss;
    }

    public sealed class MusouWaveData
    {
        public int HoldSec;
        public List<MusouEnemySpawn> Enemies = new List<MusouEnemySpawn>();
    }

    public sealed class MusouMissionData
    {
        public string Id;
        public string Name;
        public string Map;
        public int TimeSec = 180;
        public int EnemyLevel = 1;
        public List<MusouWaveData> Waves = new List<MusouWaveData>();

        public static List<MusouMissionData> ParseAreaJson(string json)
        {
            var res = new List<MusouMissionData>();
            if (string.IsNullOrEmpty(json)) return res;
            var d = JsonMini.ParseDict(json);
            var missions = JsonMini.GetList(d, "missions");
            if (missions == null) return res;
            foreach (var mo in missions)
            {
                if (!(mo is Dictionary<string, object> md)) continue;
                var m = new MusouMissionData
                {
                    Id = JsonMini.GetString(md, "id"),
                    Name = JsonMini.GetString(md, "name"),
                    Map = JsonMini.GetString(md, "map"),
                    TimeSec = JsonMini.GetInt(md, "time", 180),
                    EnemyLevel = Math.Max(1, JsonMini.GetInt(md, "enemyLevel", 1))
                };
                var waves = JsonMini.GetList(md, "waves");
                if (waves != null)
                {
                    foreach (var wo in waves)
                    {
                        if (!(wo is Dictionary<string, object> wd)) continue;
                        var w = new MusouWaveData { HoldSec = JsonMini.GetInt(wd, "hold", 10) };
                        var en = JsonMini.GetList(wd, "enemies");
                        if (en != null)
                        {
                            foreach (var eo in en)
                            {
                                if (!(eo is Dictionary<string, object> ed)) continue;
                                w.Enemies.Add(new MusouEnemySpawn
                                {
                                    Id = JsonMini.GetString(ed, "id"),
                                    Amount = Math.Max(1, JsonMini.GetInt(ed, "amount", 1)),
                                    Hp = JsonMini.GetFloat(ed, "hp", 350f),
                                    IsBoss = JsonMini.GetBool(ed, "isBoss")
                                });
                            }
                        }
                        m.Waves.Add(w);
                    }
                }
                res.Add(m);
            }
            return res;
        }
    }

    public struct AudioEvent
    {
        public string PackKind; // "Fighter", "Assist", "Shared", "Bgm"
        public string PackId;
        public string ClipName;
        public bool IsBgm;
    }
}
