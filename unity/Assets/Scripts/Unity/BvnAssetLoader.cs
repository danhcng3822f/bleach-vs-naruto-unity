using System;
using System.Collections.Generic;
using UnityEngine;
using Bvn.Core;

namespace Bvn.UnityLayer
{
    /// <summary>
    /// Loads catalog metadata, atlases (sliced at PPU = 1 with Flash registration pivots),
    /// portraits, map layers, and SWF-extracted AudioClips from Resources/BVN.
    /// </summary>
    public sealed class BvnAssetLoader
    {
        private readonly Dictionary<string, FighterBundleData> _fighters = new Dictionary<string, FighterBundleData>(StringComparer.Ordinal);
        private readonly Dictionary<string, AssistBundleData> _assists = new Dictionary<string, AssistBundleData>(StringComparer.Ordinal);
        private readonly Dictionary<string, MapBundleData> _maps = new Dictionary<string, MapBundleData>(StringComparer.Ordinal);
        private readonly Dictionary<string, Sprite[]> _slicedAtlases = new Dictionary<string, Sprite[]>(StringComparer.Ordinal);
        private readonly Dictionary<string, Sprite> _portraitSprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private readonly Dictionary<string, AudioClip> _audioCache = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<MusouMissionData>> _musouCache = new Dictionary<string, List<MusouMissionData>>(StringComparer.Ordinal);
        private EffectCatalogData _effects;
        private BvnBitmapFont _bitmapFont;
        private MissionCatalogData _missions;

        public CatalogData LoadCatalog()
        {
            var ta = Resources.Load<TextAsset>("BVN/Data/catalog");
            return ta != null ? CatalogData.FromJson(ta.text) : new CatalogData();
        }

        public MissionCatalogData LoadMissions()
        {
            if (_missions != null) return _missions;
            var ta = Resources.Load<TextAsset>("BVN/Data/config/mission");
            _missions = ta != null ? MissionCatalogData.FromJson(ta.text) : new MissionCatalogData();
            return _missions;
        }

        public List<MusouMissionData> LoadMusouMissions(string areaId = "p1")
        {
            if (string.IsNullOrEmpty(areaId)) areaId = "p1";
            if (_musouCache.TryGetValue(areaId, out var cached)) return cached;
            var ta = Resources.Load<TextAsset>($"BVN/Data/config/musou/{areaId}");
            var list = ta != null ? MusouMissionData.ParseAreaJson(ta.text) : new List<MusouMissionData>();
            _musouCache[areaId] = list;
            return list;
        }

        public EffectCatalogData LoadEffects()
        {
            if (_effects != null) return _effects;
            var ta = Resources.Load<TextAsset>("BVN/Effects/data");
            _effects = ta != null ? EffectCatalogData.FromJson(ta.text) : new EffectCatalogData();
            SliceSpritesToKey(_effects.Atlases, _effects.Sprites, "BVN/Effects", "BVN/Effects");
            return _effects;
        }

        public Sprite GetEffectSprite(int spriteIndex) => GetTimelineFrameSprite("BVN/Effects", spriteIndex);

        public BvnBitmapFont LoadBitmapFont()
        {
            if (_bitmapFont != null) return _bitmapFont;
            var tex = Resources.Load<Texture2D>("BVN/Font/font1");
            var xml = Resources.Load<TextAsset>("BVN/Font/font1");
            if (tex != null && xml != null)
                _bitmapFont = new BvnBitmapFont(tex, xml.text);
            return _bitmapFont;
        }

        public Dictionary<string, string> LoadUiLocale(string locale = "zh-CN")
        {
            var res = new Dictionary<string, string>(StringComparer.Ordinal);
            var ta = Resources.Load<TextAsset>($"BVN/Data/config/language_{locale}");
            if (ta == null) ta = Resources.Load<TextAsset>("BVN/Data/config/language_zh-CN");
            if (ta == null) return res;
            var root = JsonMini.ParseDict(ta.text);
            FlattenDict("", root, res);
            return res;
        }

        private static void FlattenDict(string prefix, Dictionary<string, object> src, Dictionary<string, string> dst)
        {
            if (src == null) return;
            foreach (var kv in src)
            {
                string key = string.IsNullOrEmpty(prefix) ? kv.Key : $"{prefix}.{kv.Key}";
                if (kv.Value is Dictionary<string, object> child)
                    FlattenDict(key, child, dst);
                else if (kv.Value != null)
                    dst[key] = Convert.ToString(kv.Value) ?? "";
            }
        }

        public FighterBundleData LoadFighter(string packId)
        {
            if (string.IsNullOrEmpty(packId)) return null;
            if (_fighters.TryGetValue(packId, out var cached)) return cached;
            var ta = Resources.Load<TextAsset>($"BVN/Fighters/{packId}/data");
            if (ta == null) return null;
            var bundle = FighterBundleData.FromJson(ta.text);
            _fighters[packId] = bundle;

            foreach (var kv in bundle.Mcs)
                PreSliceTimeline(kv.Value, $"BVN/Fighters/{packId}/mc_{kv.Key}");
            foreach (var kv in bundle.Children)
                PreSliceTimeline(kv.Value, $"BVN/Fighters/{packId}/child_{kv.Key}");
            return bundle;
        }

        public AssistBundleData LoadAssist(string packId)
        {
            if (string.IsNullOrEmpty(packId)) return null;
            if (_assists.TryGetValue(packId, out var cached)) return cached;
            var ta = Resources.Load<TextAsset>($"BVN/Assists/{packId}/data");
            if (ta == null) return null;
            var bundle = AssistBundleData.FromJson(ta.text);
            _assists[packId] = bundle;

            if (bundle.Main != null)
                PreSliceTimeline(bundle.Main, $"BVN/Assists/{packId}/main");
            foreach (var kv in bundle.Children)
                PreSliceTimeline(kv.Value, $"BVN/Assists/{packId}/child_{kv.Key}");
            return bundle;
        }

        public MapBundleData LoadMap(string packId)
        {
            if (string.IsNullOrEmpty(packId)) return null;
            if (_maps.TryGetValue(packId, out var cached)) return cached;
            var ta = Resources.Load<TextAsset>($"BVN/Maps/{packId}/data");
            if (ta == null) return null;
            var bundle = MapBundleData.FromJson(ta.text);
            _maps[packId] = bundle;
            return bundle;
        }

        private void PreSliceTimeline(SpriteTimelineData tl, string resDir)
        {
            if (tl == null) return;
            SliceSpritesToKey(tl.Atlases, tl.Sprites, resDir, resDir);
        }

        private void SliceSpritesToKey(List<AtlasPageInfo> atlases, List<SpriteUvInfo> sprites, string resDir, string cacheKey)
        {
            if (_slicedAtlases.ContainsKey(cacheKey)) return;
            var pages = new List<Texture2D>();
            foreach (var pg in atlases)
            {
                string noExt = StripExt(pg.File);
                var tex = Resources.Load<Texture2D>($"{resDir}/{noExt}");
                pages.Add(tex);
            }
            var arr = new Sprite[sprites.Count];
            for (int i = 0; i < sprites.Count; i++)
            {
                var uv = sprites[i];
                if (uv.Page < 0 || uv.Page >= pages.Count || pages[uv.Page] == null || uv.W <= 0 || uv.H <= 0)
                    continue;
                var tex = pages[uv.Page];
                float unityY = tex.height - uv.Y - uv.H;
                if (unityY < 0 || uv.X < 0 || uv.X + uv.W > tex.width || unityY + uv.H > tex.height)
                    continue;
                var rect = new Rect(uv.X, unityY, uv.W, uv.H);
                var pivot = new Vector2(-uv.Ox / (float)uv.W, (uv.Oy + uv.H) / (float)uv.H);
                arr[i] = Sprite.Create(tex, rect, pivot, 1f, 0, SpriteMeshType.FullRect);
            }
            _slicedAtlases[cacheKey] = arr;
        }

        public Sprite GetTimelineFrameSprite(string resDir, int spriteIndex)
        {
            if (spriteIndex < 0 || string.IsNullOrEmpty(resDir)) return null;
            if (!_slicedAtlases.TryGetValue(resDir, out var arr)) return null;
            return spriteIndex < arr.Length ? arr[spriteIndex] : null;
        }

        public Sprite LoadUiSprite(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return null;
            string clean = StripExt(relativePath.Replace('\\', '/'));
            string key = $"BVN/UI/{clean}";
            if (_portraitSprites.TryGetValue(key, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>(key);
            if (tex == null) return null;
            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 1f, 0, SpriteMeshType.FullRect);
            _portraitSprites[key] = sp;
            return sp;
        }

        public Sprite LoadMapLayerSprite(string mapPack, string layerName)
        {
            string key = $"BVN/Maps/{mapPack}/{layerName}";
            if (_portraitSprites.TryGetValue(key, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>(key);
            if (tex == null) return null;
            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0f, 1f), 1f, 0, SpriteMeshType.FullRect);
            _portraitSprites[key] = sp;
            return sp;
        }

        public Sprite LoadFaceSprite(string kindDir, string packId, string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            string noExt = StripExt(fileName);
            string key = $"BVN/Faces/{kindDir}/{packId}/{noExt}";
            if (_portraitSprites.TryGetValue(key, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>(key);
            if (tex == null) return null;
            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 1f);
            _portraitSprites[key] = sp;
            return sp;
        }

        public Sprite LoadBsFaceSprite(string packId, string bsfaceName)
        {
            if (string.IsNullOrEmpty(packId) || string.IsNullOrEmpty(bsfaceName)) return null;
            string key = $"BVN/Fighters/{packId}/BsFaces/{StripExt(bsfaceName)}";
            if (_portraitSprites.TryGetValue(key, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>(key);
            if (tex == null) return null;
            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 1f);
            _portraitSprites[key] = sp;
            return sp;
        }

        public Sprite LoadMapPreviewSprite(string packId)
        {
            string key = $"BVN/Maps/Previews/{packId}";
            if (_portraitSprites.TryGetValue(key, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>(key);
            if (tex == null) return null;
            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 1f);
            _portraitSprites[key] = sp;
            return sp;
        }

        public AudioClip LoadBgm(string bgmUrl)
        {
            if (string.IsNullOrEmpty(bgmUrl)) return null;
            string clean = StripExt(bgmUrl.Replace('\\', '/'));
            string key = $"BVN/Audio/bgm/{clean}";
            return LoadAudioCached(key);
        }

        public AudioClip LoadEffectSfx(string sym)
        {
            if (string.IsNullOrEmpty(sym)) return null;
            return LoadAudioCached($"BVN/Audio/effects/{StripExt(sym)}");
        }

        public AudioClip LoadUiSfx(string sym)
        {
            if (string.IsNullOrEmpty(sym)) return null;
            return LoadAudioCached($"BVN/Audio/ui/{StripExt(sym)}");
        }

        public AudioClip LoadSound(string packKind, string packId, string clipName)
        {
            if (string.IsNullOrEmpty(clipName)) return null;
            string noExt = StripExt(clipName);
            if (packKind == "Ui") return LoadUiSfx(noExt);
            if (packKind == "Effect") return LoadEffectSfx(noExt);
            string key = packKind == "Shared"
                ? $"BVN/Audio/sounds/{noExt}"
                : $"BVN/{packKind}s/{packId}/Audio/{noExt}";
            return LoadAudioCached(key);
        }

        private AudioClip LoadAudioCached(string key)
        {
            if (_audioCache.TryGetValue(key, out var clip)) return clip;
            clip = Resources.Load<AudioClip>(key);
            _audioCache[key] = clip;
            return clip;
        }

        private static string StripExt(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            int dot = path.LastIndexOf('.');
            int slash = path.LastIndexOf('/');
            return dot > slash ? path.Substring(0, dot) : path;
        }
    }
}
