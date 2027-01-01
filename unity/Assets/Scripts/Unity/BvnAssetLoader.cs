using System;
using System.Collections.Generic;
using UnityEngine;
using Bvn.Core;

namespace Bvn.UnityLayer
{
    /// <summary>
    /// Loads catalog metadata, atlases (lazily sliced per atlas page at PPU = 1 with Flash registration pivots),
    /// portraits, map layers, and SWF-extracted AudioClips from Resources/BVN.
    /// Supports per-match unloading via UnloadMatchAssets() to keep runtime RAM/VRAM minimal.
    /// </summary>
    public sealed class BvnAssetLoader
    {
        private sealed class LazyTimelineEntry
        {
            public string ResDir;
            public List<AtlasPageInfo> Atlases;
            public List<SpriteUvInfo> Sprites;
            public Texture2D[] Pages;
            public bool[] PageLoaded;
            public Sprite[] Sliced;
            public bool Persistent;
        }

        private readonly Dictionary<string, FighterBundleData> _fighters = new Dictionary<string, FighterBundleData>(StringComparer.Ordinal);
        private readonly Dictionary<string, AssistBundleData> _assists = new Dictionary<string, AssistBundleData>(StringComparer.Ordinal);
        private readonly Dictionary<string, MapBundleData> _maps = new Dictionary<string, MapBundleData>(StringComparer.Ordinal);
        private readonly Dictionary<string, LazyTimelineEntry> _lazyTimelines = new Dictionary<string, LazyTimelineEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, Sprite> _persistentSprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private readonly Dictionary<string, Sprite> _battleSprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private readonly Dictionary<string, AudioClip> _persistentAudioCache = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        private readonly Dictionary<string, AudioClip> _battleAudioCache = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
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
            RegisterTimeline(_effects.Atlases, _effects.Sprites, "BVN/Effects", "BVN/Effects", persistent: true);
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

            // Register timelines lazily; atlas textures are loaded per-page only when actually rendered.
            foreach (var kv in bundle.Mcs)
                RegisterTimeline(kv.Value, $"BVN/Fighters/{packId}/mc_{kv.Key}", persistent: false);
            foreach (var kv in bundle.Children)
                RegisterTimeline(kv.Value, $"BVN/Fighters/{packId}/child_{kv.Key}", persistent: false);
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
                RegisterTimeline(bundle.Main, $"BVN/Assists/{packId}/main", persistent: false);
            foreach (var kv in bundle.Children)
                RegisterTimeline(kv.Value, $"BVN/Assists/{packId}/child_{kv.Key}", persistent: false);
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

        /// <summary>
        /// Releases all per-match fighter/assist/map bundles, lazily sliced battle sprites,
        /// and battle-specific audio clips, then triggers Unity to reclaim unused GPU textures.
        /// Keeps UI, portraits, bitmap font, BGM, and shared effect atlases cached.
        /// </summary>
        public void UnloadMatchAssets()
        {
            var keysToRemove = new List<string>();
            foreach (var kv in _lazyTimelines)
            {
                if (kv.Value.Persistent) continue;
                keysToRemove.Add(kv.Key);
                var sliced = kv.Value.Sliced;
                if (sliced != null)
                {
                    for (int i = 0; i < sliced.Length; i++)
                    {
                        if (sliced[i] != null)
                            UnityEngine.Object.Destroy(sliced[i]);
                    }
                }
            }
            for (int i = 0; i < keysToRemove.Count; i++)
                _lazyTimelines.Remove(keysToRemove[i]);

            foreach (var kv in _battleSprites)
            {
                if (kv.Value != null)
                    UnityEngine.Object.Destroy(kv.Value);
            }
            _battleSprites.Clear();
            _fighters.Clear();
            _assists.Clear();
            _maps.Clear();
            _battleAudioCache.Clear();
            Resources.UnloadUnusedAssets();
        }

        private void RegisterTimeline(SpriteTimelineData tl, string resDir, bool persistent)
        {
            if (tl == null) return;
            RegisterTimeline(tl.Atlases, tl.Sprites, resDir, resDir, persistent);
        }

        private void RegisterTimeline(List<AtlasPageInfo> atlases, List<SpriteUvInfo> sprites, string resDir, string cacheKey, bool persistent)
        {
            if (_lazyTimelines.ContainsKey(cacheKey)) return;
            int atlasCount = atlases != null ? atlases.Count : 0;
            int spriteCount = sprites != null ? sprites.Count : 0;
            _lazyTimelines[cacheKey] = new LazyTimelineEntry
            {
                ResDir = resDir,
                Atlases = atlases,
                Sprites = sprites,
                Pages = new Texture2D[atlasCount],
                PageLoaded = new bool[atlasCount],
                Sliced = new Sprite[spriteCount],
                Persistent = persistent
            };
        }

        public Sprite GetTimelineFrameSprite(string resDir, int spriteIndex)
        {
            if (spriteIndex < 0 || string.IsNullOrEmpty(resDir)) return null;
            if (!_lazyTimelines.TryGetValue(resDir, out var entry)) return null;
            if (entry.Sprites == null || spriteIndex >= entry.Sliced.Length) return null;

            var existing = entry.Sliced[spriteIndex];
            if (existing != null) return existing;

            var uv = entry.Sprites[spriteIndex];
            if (uv.Page < 0 || entry.Atlases == null || uv.Page >= entry.Pages.Length || uv.W <= 0 || uv.H <= 0)
                return null;

            if (!entry.PageLoaded[uv.Page])
            {
                entry.PageLoaded[uv.Page] = true;
                string noExt = StripExt(entry.Atlases[uv.Page].File);
                entry.Pages[uv.Page] = Resources.Load<Texture2D>($"{entry.ResDir}/{noExt}");
            }

            var tex = entry.Pages[uv.Page];
            if (tex == null) return null;

            float unityY = tex.height - uv.Y - uv.H;
            if (unityY < 0 || uv.X < 0 || uv.X + uv.W > tex.width || unityY + uv.H > tex.height)
                return null;

            var rect = new Rect(uv.X, unityY, uv.W, uv.H);
            var pivot = new Vector2(-uv.Ox / (float)uv.W, (uv.Oy + uv.H) / (float)uv.H);
            var sp = Sprite.Create(tex, rect, pivot, 1f, 0, SpriteMeshType.FullRect);
            entry.Sliced[spriteIndex] = sp;
            return sp;
        }

        public Sprite LoadUiSprite(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return null;
            string clean = StripExt(relativePath.Replace('\\', '/'));
            string key = $"BVN/UI/{clean}";
            if (_persistentSprites.TryGetValue(key, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>(key);
            if (tex == null) return null;
            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 1f, 0, SpriteMeshType.FullRect);
            _persistentSprites[key] = sp;
            return sp;
        }

        public Sprite LoadMapLayerSprite(string mapPack, string layerName)
        {
            string key = $"BVN/Maps/{mapPack}/{layerName}";
            if (_battleSprites.TryGetValue(key, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>(key);
            if (tex == null) return null;
            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0f, 1f), 1f, 0, SpriteMeshType.FullRect);
            _battleSprites[key] = sp;
            return sp;
        }

        public Sprite LoadFaceSprite(string kindDir, string packId, string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            string noExt = StripExt(fileName);
            string key = $"BVN/Faces/{kindDir}/{packId}/{noExt}";
            if (_persistentSprites.TryGetValue(key, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>(key);
            if (tex == null) return null;
            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 1f);
            _persistentSprites[key] = sp;
            return sp;
        }

        public Sprite LoadBsFaceSprite(string packId, string bsfaceName)
        {
            if (string.IsNullOrEmpty(packId) || string.IsNullOrEmpty(bsfaceName)) return null;
            string key = $"BVN/Fighters/{packId}/BsFaces/{StripExt(bsfaceName)}";
            if (_battleSprites.TryGetValue(key, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>(key);
            if (tex == null) return null;
            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 1f);
            _battleSprites[key] = sp;
            return sp;
        }

        public Sprite LoadMapPreviewSprite(string packId)
        {
            string key = $"BVN/Maps/Previews/{packId}";
            if (_persistentSprites.TryGetValue(key, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>(key);
            if (tex == null) return null;
            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 1f);
            _persistentSprites[key] = sp;
            return sp;
        }

        public AudioClip LoadBgm(string bgmUrl)
        {
            if (string.IsNullOrEmpty(bgmUrl)) return null;
            string clean = StripExt(bgmUrl.Replace('\\', '/'));
            string key = $"BVN/Audio/bgm/{clean}";
            return LoadAudioCached(_persistentAudioCache, key);
        }

        public AudioClip LoadEffectSfx(string sym)
        {
            if (string.IsNullOrEmpty(sym)) return null;
            return LoadAudioCached(_persistentAudioCache, $"BVN/Audio/effects/{StripExt(sym)}");
        }

        public AudioClip LoadUiSfx(string sym)
        {
            if (string.IsNullOrEmpty(sym)) return null;
            return LoadAudioCached(_persistentAudioCache, $"BVN/Audio/ui/{StripExt(sym)}");
        }

        public AudioClip LoadSound(string packKind, string packId, string clipName)
        {
            if (string.IsNullOrEmpty(clipName)) return null;
            string noExt = StripExt(clipName);
            if (packKind == "Ui") return LoadUiSfx(noExt);
            if (packKind == "Effect") return LoadEffectSfx(noExt);
            if (packKind == "Shared")
                return LoadAudioCached(_persistentAudioCache, $"BVN/Audio/sounds/{noExt}");
            return LoadAudioCached(_battleAudioCache, $"BVN/{packKind}s/{packId}/Audio/{noExt}");
        }

        private static AudioClip LoadAudioCached(Dictionary<string, AudioClip> cache, string key)
        {
            if (cache.TryGetValue(key, out var clip)) return clip;
            clip = Resources.Load<AudioClip>(key);
            cache[key] = clip;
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
