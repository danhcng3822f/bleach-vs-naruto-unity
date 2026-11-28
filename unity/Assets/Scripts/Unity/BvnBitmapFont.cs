using System;
using System.Collections.Generic;
using System.Xml;
using UnityEngine;
using UnityEngine.UI;

namespace Bvn.UnityLayer
{
    /// <summary>
    /// Bitmap font parser and UGUI sprite renderer for official BVN font1.xml + font1.png.
    /// </summary>
    public sealed class BvnBitmapFont
    {
        public struct GlyphInfo
        {
            public Sprite Sprite;
            public int Width;
            public int Height;
            public int XOffset;
            public int YOffset;
            public int XAdvance;
        }

        private readonly Dictionary<char, GlyphInfo> _glyphs = new Dictionary<char, GlyphInfo>();
        public int LineHeight { get; }

        public BvnBitmapFont(Texture2D texture, string fntXml)
        {
            LineHeight = 35;
            if (texture == null || string.IsNullOrEmpty(fntXml)) return;

            var doc = new XmlDocument();
            doc.LoadXml(fntXml);

            var common = doc.SelectSingleNode("//common");
            if (common?.Attributes?["lineHeight"] != null &&
                int.TryParse(common.Attributes["lineHeight"].Value, out int lh))
            {
                LineHeight = lh;
            }

            var nodes = doc.SelectNodes("//chars/char");
            if (nodes == null) return;

            foreach (XmlNode node in nodes)
            {
                var attrs = node.Attributes;
                if (attrs == null) continue;
                int id = ParseAttr(attrs, "id");
                int x = ParseAttr(attrs, "x");
                int y = ParseAttr(attrs, "y");
                int w = ParseAttr(attrs, "width");
                int h = ParseAttr(attrs, "height");
                int xoff = ParseAttr(attrs, "xoffset");
                int yoff = ParseAttr(attrs, "yoffset");
                int xadv = ParseAttr(attrs, "xadvance");

                Sprite sp = null;
                if (w > 0 && h > 0 && x >= 0 && y >= 0 && x + w <= texture.width && y + h <= texture.height)
                {
                    float unityY = texture.height - y - h;
                    sp = Sprite.Create(texture, new Rect(x, unityY, w, h), new Vector2(0f, 1f), 1f, 0, SpriteMeshType.FullRect);
                }

                _glyphs[(char)id] = new GlyphInfo
                {
                    Sprite = sp,
                    Width = w,
                    Height = h,
                    XOffset = xoff,
                    YOffset = yoff,
                    XAdvance = xadv > 0 ? xadv : Math.Max(12, w)
                };
            }
        }

        private static int ParseAttr(XmlAttributeCollection attrs, string name)
        {
            var a = attrs[name];
            return a != null && int.TryParse(a.Value, out int val) ? val : 0;
        }

        public bool TryGetGlyph(char c, out GlyphInfo info) => _glyphs.TryGetValue(c, out info);

        public Sprite GetGlyph(char c) => _glyphs.TryGetValue(c, out var info) ? info.Sprite : null;

        public void RenderString(Transform container, string text, float scale, Color tint)
        {
            if (container == null) return;
            string s = text ?? "";
            float totalWidth = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                if (_glyphs.TryGetValue(s[i], out var gi))
                    totalWidth += gi.XAdvance * scale;
                else
                    totalWidth += 18f * scale;
            }

            float cursorX = -totalWidth * 0.5f;
            int childIdx = 0;

            for (int i = 0; i < s.Length; i++)
            {
                if (!_glyphs.TryGetValue(s[i], out var gi))
                {
                    cursorX += 18f * scale;
                    continue;
                }

                if (gi.Sprite != null)
                {
                    Image img;
                    if (childIdx < container.childCount)
                    {
                        var ch = container.GetChild(childIdx).gameObject;
                        ch.SetActive(true);
                        img = ch.GetComponent<Image>() ?? ch.AddComponent<Image>();
                    }
                    else
                    {
                        var go = new GameObject($"Glyph_{childIdx}");
                        go.transform.SetParent(container, false);
                        img = go.AddComponent<Image>();
                    }
                    var rt = img.rectTransform;
                    rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.pivot = new Vector2(0f, 1f);
                    rt.sizeDelta = new Vector2(gi.Width * scale, gi.Height * scale);
                    rt.anchoredPosition = new Vector2(cursorX + gi.XOffset * scale, (LineHeight * 0.5f - gi.YOffset) * scale);
                    img.sprite = gi.Sprite;
                    img.color = tint;
                    img.preserveAspect = true;
                    childIdx++;
                }

                cursorX += gi.XAdvance * scale;
            }

            for (int i = childIdx; i < container.childCount; i++)
                container.GetChild(i).gameObject.SetActive(false);
        }
    }
}
