using System;
using System.Collections.Generic;
using UnityEngine;
using Bvn.Core;

namespace Bvn.UnityLayer
{
    internal sealed class ActiveVfxInstance
    {
        public GameObject Go;
        public SpriteRenderer Sr;
        public int RemainingFrames;
        public int TotalFrames;
        public Vector3 BaseScale;
        public Color BaseColor;
        public SpriteTimelineData Clip;
        public int FrameIndex;
        public int StepCounter;
        public bool Loop;
        public int FollowEntityId;
        public bool UseAnimatedClip;
    }

    internal sealed class ShadowGhostInstance
    {
        public GameObject Go;
        public SpriteRenderer Sr;
        public int RemainingFrames;
        public int TotalFrames;
        public Color Color;
    }

    /// <summary>
    /// Renders Map layers (bg/map/front/front_fix), Fighters, Assisters, Projectiles,
    /// afterimage shadows, screen shine, bisha dark cut-ins, animated Flash VFX, elemental tints,
    /// buff auras, and F2 hitboxes. Converts Flash Y-down space to Unity Y-up space via (flashX, -flashY).
    /// </summary>
    public sealed class StageRenderer
    {
        private readonly Transform _root;
        private readonly Camera _cam;
        private readonly BvnAssetLoader _loader;
        private readonly AudioController _audio;

        private GameObject _stageRoot;
        private SpriteRenderer _bgSr;
        private SpriteRenderer _mapSr;
        private SpriteRenderer _frontSr;
        private SpriteRenderer _frontFixSr;
        private MapLayerPlacement _bgMeta;
        private MapLayerPlacement _mapMeta;
        private MapLayerPlacement _frontMeta;

        private SpriteRenderer _p1Sr;
        private SpriteRenderer _p2Sr;
        private readonly Dictionary<int, SpriteRenderer> _mobSrs = new Dictionary<int, SpriteRenderer>();
        private readonly Dictionary<int, SpriteRenderer> _projSrs = new Dictionary<int, SpriteRenderer>();
        private readonly Dictionary<int, SpriteRenderer> _assistSrs = new Dictionary<int, SpriteRenderer>();

        private SpriteRenderer _darkBackdropSr;
        private SpriteRenderer _shineSr;
        private SpriteRenderer _cutInFrameSr;
        private SpriteRenderer _cutInSr;
        private SpriteTimelineData _cutInFrameClip;
        private int _cutInTimer;
        private int _shineTimer;
        private Color _shineColor;
        private bool _blackBackPaused;

        private readonly Dictionary<int, (Color color, int framesLeft)> _entityShadows = new Dictionary<int, (Color, int)>();
        private readonly Dictionary<int, ActiveVfxInstance> _entitySpecialVfx = new Dictionary<int, ActiveVfxInstance>();
        private readonly Dictionary<int, Dictionary<string, ActiveVfxInstance>> _entityBuffAuras = new Dictionary<int, Dictionary<string, ActiveVfxInstance>>();
        private readonly Dictionary<int, Color> _entityTint = new Dictionary<int, Color>();
        private readonly Dictionary<int, Color> _entityGlow = new Dictionary<int, Color>();
        private readonly Dictionary<int, Vector3> _entityPositions = new Dictionary<int, Vector3>();
        private bool _mirrorFighter;
        private bool _mirrorAssister;
        private readonly List<ShadowGhostInstance> _shadowPool = new List<ShadowGhostInstance>();
        private readonly List<ActiveVfxInstance> _vfxPool = new List<ActiveVfxInstance>();
        private readonly List<GameObject> _debugBoxes = new List<GameObject>();

        private Sprite _whiteQuadSprite;
        private Sprite _sparkSprite;
        private Sprite _ringSprite;
        private Sprite _slashSprite;
        private Material _addMaterial;
        private int _frameParity;
        private int _lastPlayerId;
        private readonly HashSet<int> _liveIds = new HashSet<int>();
        private readonly List<int> _expired = new List<int>();

        public StageRenderer(Transform parent, Camera cam, BvnAssetLoader loader, AudioController audio)
        {
            _root = new GameObject("StageWorld").transform;
            _root.SetParent(parent, false);
            _cam = cam;
            _loader = loader;
            _audio = audio;

            BuildProceduralSprites();
        }

        private void BuildProceduralSprites()
        {
            // 4x4 white quad for screen overlays & F2 hitbox overlays
            var wt = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var wcols = new Color[16];
            for (int i = 0; i < 16; i++) wcols[i] = Color.white;
            wt.SetPixels(wcols);
            wt.Apply();
            _whiteQuadSprite = Sprite.Create(wt, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);

            // Radial glow/hit burst texture (64x64)
            _sparkSprite = CreateRadialSprite(64, false);
            _ringSprite = CreateRadialSprite(64, true);
            _slashSprite = CreateSlashSprite(96);

            var shader = Resources.Load<Shader>("BVN/Shaders/BvnSpriteAdditive")
                ?? Shader.Find("BVN/SpriteAdditive")
                ?? Shader.Find("Sprites/Default");
            if (shader != null) _addMaterial = new Material(shader);
        }

        private static Sprite CreateRadialSprite(int size, bool ringOnly)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = size * 0.5f;
            var cols = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = 0f;
                    if (r <= 1f)
                    {
                        a = ringOnly
                            ? Mathf.Clamp01(1f - Mathf.Abs(r - 0.72f) * 5f)
                            : Mathf.Pow(1f - r, 1.8f);
                    }
                    cols[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(cols);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 1f);
        }

        private static Sprite CreateSlashSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = size * 0.5f;
            var cols = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d1 = Mathf.Abs(dy - dx * 0.85f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = r < 0.95f ? Mathf.Clamp01(1f - d1 * 6.5f) * (1f - r * 0.5f) : 0f;
                    cols[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(cols);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 1f);
        }

        public void BuildStage(MatchEngine engine)
        {
            ClearStage();
            _stageRoot = new GameObject("Arena");
            _stageRoot.transform.SetParent(_root, false);

            _lastPlayerId = engine.P1?.EntityId ?? 0;
            var map = engine.Map;
            _bgMeta = map.Layers.TryGetValue("bg", out var bm) ? bm : null;
            _mapMeta = map.Layers.TryGetValue("map", out var mm) ? mm : null;
            _frontMeta = map.Layers.TryGetValue("front", out var fm) ? fm : null;

            _bgSr = CreateLayerSr("Bg", map.Id, "bg", -100, _bgMeta);
            _mapSr = CreateLayerSr("Map", map.Id, "map", -50, _mapMeta);
            _frontSr = CreateLayerSr("Front", map.Id, "front", 50, _frontMeta);
            if (map.Layers.TryGetValue("front_fix", out var ffm))
                _frontFixSr = CreateLayerSr("FrontFix", map.Id, "front_fix", 55, ffm);

            _p1Sr = CreateEntitySr("P1", 10);
            _p2Sr = CreateEntitySr("P2", 9);

            _darkBackdropSr = CreateOverlaySr("BishaDarkBackdrop", 4, new Color(0f, 0f, 0f, 0f));
            _cutInFrameSr = CreateEntitySr("BishaFaceFrame", 5);
            _cutInFrameSr.gameObject.SetActive(false);
            _cutInSr = CreateEntitySr("BishaCutIn", 6);
            _cutInSr.gameObject.SetActive(false);
            _shineSr = CreateOverlaySr("ScreenShine", 80, new Color(1f, 1f, 1f, 0f));
        }

        public void ClearStage()
        {
            if (_stageRoot != null) UnityEngine.Object.Destroy(_stageRoot);
            _stageRoot = null;
            _cutInTimer = _shineTimer = _frameParity = 0;
            _cutInFrameSr = null;
            _cutInFrameClip = null;
            _blackBackPaused = false;
            _mobSrs.Clear();
            _projSrs.Clear();
            _assistSrs.Clear();
            _entityShadows.Clear();
            _entitySpecialVfx.Clear();
            _entityBuffAuras.Clear();
            _entityTint.Clear();
            _entityGlow.Clear();
            _entityPositions.Clear();
            _shadowPool.Clear();
            _vfxPool.Clear();
            _debugBoxes.Clear();
        }

        private SpriteRenderer CreateLayerSr(string objName, string mapPack, string layerName, int order, MapLayerPlacement meta)
        {
            var sp = _loader.LoadMapLayerSprite(mapPack, layerName);
            if (sp == null || meta == null) return null;
            var go = new GameObject(objName);
            go.transform.SetParent(_stageRoot.transform, false);
            go.transform.position = new Vector3(meta.X, -meta.Y, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingOrder = order;
            return sr;
        }

        private SpriteRenderer CreateEntitySr(string name, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_stageRoot.transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingOrder = order;
            return sr;
        }

        private SpriteRenderer CreateOverlaySr(string name, int order, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_stageRoot.transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = _whiteQuadSprite;
            sr.color = c;
            sr.sortingOrder = order;
            return sr;
        }

        public void RenderFrame(MatchEngine engine)
        {
            if (_stageRoot == null || engine == null) return;
            if (_lastPlayerId != (engine.P1?.EntityId ?? 0)) BuildStage(engine);
            _frameParity++;

            // Sync camera aspect into Core camera so 16:9+ viewports never show stage borders
            var camCtrl = engine.Camera;
            if (_cam != null && _cam.aspect > 0.2f && Mathf.Abs(camCtrl.ViewportAspect - _cam.aspect) > 0.005f)
            {
                camCtrl.ViewportAspect = _cam.aspect;
                camCtrl.Update(true);
            }

            // Update camera orthographic size and position
            float zoom = Mathf.Max(camCtrl.GetEffectiveMinZoom(), camCtrl.Zoom);
            _cam.orthographic = true;
            _cam.orthographicSize = 300f / zoom;
            _cam.backgroundColor = Color.black;
            float camX = camCtrl.CenterX + camCtrl.ShakeOffsetX;
            float camY = -(camCtrl.CenterY + camCtrl.ShakeOffsetY);
            _cam.transform.position = new Vector3(camX, camY, -10f);

            float camHalfH = _cam.orthographicSize;
            float camHalfW = camHalfH * Mathf.Max(1f, _cam.aspect);

            // Background overscan + subtle parallax so sky/background always fills 100% of viewport edge-to-edge
            if (_bgSr != null && _bgSr.sprite != null)
            {
                float bgW = _bgMeta != null && _bgMeta.W > 0 ? _bgMeta.W : _bgSr.sprite.rect.width;
                float bgH = _bgMeta != null && _bgMeta.H > 0 ? _bgMeta.H : _bgSr.sprite.rect.height;
                const float overscan = 1.08f;
                float scale = Mathf.Max(camHalfW * 2f / bgW, camHalfH * 2f / bgH) * overscan;
                float targetW = bgW * scale;
                float targetH = bgH * scale;
                float maxParallaxX = (targetW - camHalfW * 2f) * 0.45f;
                float stageMidX = (camCtrl.StageLeft + camCtrl.StageRight) * 0.5f;
                float parallaxX = Mathf.Clamp((camX - stageMidX) * 0.12f, -maxParallaxX, maxParallaxX);
                _bgSr.transform.position = new Vector3(camX - targetW * 0.5f + parallaxX, camY + targetH * 0.5f, 0f);
                _bgSr.transform.localScale = new Vector3(targetW / Mathf.Max(1f, bgW), targetH / Mathf.Max(1f, bgH), 1f);
            }
            if (_frontSr != null && _frontMeta != null)
            {
                float stageMidX = (camCtrl.StageLeft + camCtrl.StageRight) * 0.5f;
                float fx = _frontMeta.X - (camX - stageMidX) * 0.06f;
                _frontSr.transform.position = new Vector3(fx, -_frontMeta.Y, 0f);
                var fRect = new FloatRect(fx, _frontMeta.Y, _frontMeta.W, _frontMeta.H);
                bool overlap = (engine.P1 != null && engine.P1.GetBodyRect().Overlaps(fRect)) ||
                               (engine.P2 != null && engine.P2.GetBodyRect().Overlaps(fRect));
                float targetAlpha = overlap ? 0.5f : 1.0f;
                var fc = _frontSr.color;
                fc.a = Mathf.Lerp(fc.a, targetAlpha, 0.18f);
                _frontSr.color = fc;
            }

            _mirrorFighter = engine.IsSameFighter;
            _mirrorAssister = engine.IsSameAssister;

            // Fighters
            _liveIds.Clear();
            RenderFighter(_p1Sr, engine.P1);
            RenderFighter(_p2Sr, engine.P2);
            foreach (var mob in engine.ExtraEnemies)
            {
                if (!mob.IsAlive) continue;
                _liveIds.Add(mob.EntityId);
                if (!_mobSrs.TryGetValue(mob.EntityId, out var msr))
                {
                    msr = CreateEntitySr($"Mob_{mob.EntityId}", 8);
                    _mobSrs[mob.EntityId] = msr;
                }
                RenderFighter(msr, mob);
            }

            CleanupStale(_mobSrs, _liveIds);
            if (engine.P1 != null) _liveIds.Add(engine.P1.EntityId);
            if (engine.P2 != null) _liveIds.Add(engine.P2.EntityId);
            ClearDepartedFighters();

            // Projectiles / Attackers
            _liveIds.Clear();
            foreach (var p in engine.Projectiles)
            {
                _liveIds.Add(p.EntityId);
                if (!_projSrs.TryGetValue(p.EntityId, out var sr))
                {
                    sr = CreateEntitySr($"Proj_{p.EntityId}", 15);
                    _projSrs[p.EntityId] = sr;
                }
                var fd = p.GetCurrentFrameData();
                string dir = p.PackKind == "Assist"
                    ? $"BVN/Assists/{p.PackId}/child_{p.SpriteCid}"
                    : $"BVN/Fighters/{p.PackId}/child_{p.SpriteCid}";
                sr.sprite = fd != null ? _loader.GetTimelineFrameSprite(dir, fd.SpriteIndex) : null;
                sr.transform.position = new Vector3(p.X, -p.Y, 0f);
                sr.transform.localScale = new Vector3(p.Direct, 1f, 1f);
            }
            CleanupStale(_projSrs, _liveIds);

            // Assisters
            _liveIds.Clear();
            foreach (var a in engine.Assisters)
            {
                _liveIds.Add(a.EntityId);
                if (!_assistSrs.TryGetValue(a.EntityId, out var sr))
                {
                    sr = CreateEntitySr($"Assist_{a.EntityId}", 14);
                    _assistSrs[a.EntityId] = sr;
                }
                var fd = a.GetCurrentFrameData();
                sr.sprite = fd != null ? _loader.GetTimelineFrameSprite($"BVN/Assists/{a.PackId}/main", fd.SpriteIndex) : null;
                sr.transform.position = new Vector3(a.X, -a.Y, 0f);
                sr.transform.localScale = new Vector3(a.Direct, 1f, 1f);
                sr.color = (_mirrorAssister && a.TeamId == 2) ? new Color(1f, 0.67f, 1f, 1f) : Color.white;
            }
            CleanupStale(_assistSrs, _liveIds);

            // Visual event consumption
            ConsumeVisualEvents(engine, camX, camY, zoom, camHalfW, camHalfH);
            UpdateShadowsAndVfx(engine);
            UpdateHitboxOverlay(engine);
        }

        private void RenderFighter(SpriteRenderer sr, FighterEntity f)
        {
            if (sr == null || f == null) return;
            sr.gameObject.SetActive(f.Visible);
            Vector3 worldPos = new Vector3(f.X, -f.Y, 0f);
            _entityPositions[f.EntityId] = worldPos;
            if (!f.Visible) return;
            var fd = f.GetCurrentFrameData();
            string resDir = $"BVN/Fighters/{f.PackId}/mc_{f.ActiveMc?.SpriteId ?? 0}";
            sr.sprite = fd != null ? _loader.GetTimelineFrameSprite(resDir, fd.SpriteIndex) : null;
            sr.transform.position = worldPos;
            sr.transform.localScale = new Vector3(f.Direct, 1f, 1f);
            Color baseCol = (_mirrorFighter && f.TeamId == 2) ? new Color(1f, 0.67f, 1f, 1f) : Color.white;
            if (_entityTint.TryGetValue(f.EntityId, out var tintCol))
                baseCol *= tintCol;
            if (_entityGlow.TryGetValue(f.EntityId, out var glowCol))
            {
                float pulse = 0.25f + 0.20f * Mathf.Sin(_frameParity * 0.45f);
                baseCol = Color.Lerp(baseCol, glowCol, pulse);
            }
            sr.color = baseCol;

            if (_entityShadows.ContainsKey(f.EntityId) && _frameParity % 3 == 0 && sr.sprite != null)
            {
                SpawnShadowGhost(sr.sprite, sr.transform.position, f.Direct, _entityShadows[f.EntityId].color);
            }
        }

        private void ConsumeVisualEvents(MatchEngine engine, float camX, float camY, float zoom, float camHalfW, float camHalfH)
        {
            Vector3 overlayScale = new Vector3(camHalfW * 2.2f, camHalfH * 2.2f, 1f);
            for (int i = 0; i < engine.VisualEvents.Count; i++)
            {
                var ev = engine.VisualEvents[i];
                _audio?.PlayEffectSound(ev);

                switch (ev.Kind)
                {
                    case VisualEventKind.Effect:
                        SpawnFlashOrProceduralEffect(ev, camX, camY, zoom);
                        break;
                    case VisualEventKind.SteelHit:
                    {
                        string steelKey = string.IsNullOrEmpty(ev.Id) ? "steel_hit_qdj" : ev.Id;
                        if (!TrySpawnFlashClip(steelKey, new Vector3(ev.X, -ev.Y, 0f), ev.Direct, 25, false, 0, out _))
                            SpawnVfxSprite(_sparkSprite, new Vector3(ev.X, -ev.Y, 0f), 0.7f, new Color(1f, 0.9f, 0.4f, 0.9f), 10);
                        break;
                    }
                    case VisualEventKind.SpecialStatusStart:
                    {
                        Color col = ev.TintR < 0
                            ? new Color(0.28f, 0.22f, 0.22f, 1f)
                            : (ev.TintR == 0 && ev.TintB > 0 ? new Color(0.45f, 0.72f, 1f, 1f) : new Color(0.75f, 0.50f, 1f, 1f));
                        _entityTint[ev.EntityId] = col;
                        if (_entitySpecialVfx.TryGetValue(ev.EntityId, out var prevSpecial) && prevSpecial?.Go != null)
                            UnityEngine.Object.Destroy(prevSpecial.Go);
                        if (!string.IsNullOrEmpty(ev.Id) &&
                            TrySpawnFlashClip(ev.Id, new Vector3(ev.X, -ev.Y, 0f), ev.Direct, 24, true, ev.EntityId, out var spInst))
                        {
                            _entitySpecialVfx[ev.EntityId] = spInst;
                        }
                        break;
                    }
                    case VisualEventKind.SpecialStatusEnd:
                    {
                        _entityTint.Remove(ev.EntityId);
                        if (_entitySpecialVfx.TryGetValue(ev.EntityId, out var prevSpecial))
                        {
                            if (prevSpecial?.Go != null) UnityEngine.Object.Destroy(prevSpecial.Go);
                            _entitySpecialVfx.Remove(ev.EntityId);
                        }
                        break;
                    }
                    case VisualEventKind.BuffAuraStart:
                    {
                        if (!string.IsNullOrEmpty(ev.Id))
                        {
                            if (!_entityBuffAuras.TryGetValue(ev.EntityId, out var dict))
                            {
                                dict = new Dictionary<string, ActiveVfxInstance>(StringComparer.Ordinal);
                                _entityBuffAuras[ev.EntityId] = dict;
                            }
                            if (dict.TryGetValue(ev.Id, out var oldAura) && oldAura?.Go != null)
                                UnityEngine.Object.Destroy(oldAura.Go);
                            if (TrySpawnFlashClip(ev.Id, new Vector3(ev.X, -ev.Y, 0f), ev.Direct, 9, true, ev.EntityId, out var auraInst))
                                dict[ev.Id] = auraInst;
                        }
                        break;
                    }
                    case VisualEventKind.BuffAuraEnd:
                    {
                        if (!string.IsNullOrEmpty(ev.Id) &&
                            _entityBuffAuras.TryGetValue(ev.EntityId, out var dict) &&
                            dict.TryGetValue(ev.Id, out var oldAura))
                        {
                            if (oldAura?.Go != null) UnityEngine.Object.Destroy(oldAura.Go);
                            dict.Remove(ev.Id);
                        }
                        break;
                    }
                    case VisualEventKind.BlackBackPause:
                        _blackBackPaused = true;
                        _darkBackdropSr.color = new Color(0f, 0f, 0f, 0.70f);
                        _darkBackdropSr.transform.position = new Vector3(camX, camY, 0f);
                        _darkBackdropSr.transform.localScale = overlayScale;
                        break;
                    case VisualEventKind.BlackBackResume:
                        _blackBackPaused = false;
                        if (_cutInTimer == 0) _darkBackdropSr.color = new Color(0f, 0f, 0f, 0f);
                        break;
                    case VisualEventKind.ShadowStart:
                        Color sc = new Color(((ev.ColorRgb >> 16) & 0xff) / 255f, ((ev.ColorRgb >> 8) & 0xff) / 255f, (ev.ColorRgb & 0xff) / 255f, 0.55f);
                        _entityShadows[ev.EntityId] = (sc, 120);
                        break;
                    case VisualEventKind.ShadowEnd:
                        _entityShadows.Remove(ev.EntityId);
                        break;
                    case VisualEventKind.GlowStart:
                    {
                        Color gc = new Color(((ev.ColorRgb >> 16) & 0xff) / 255f, ((ev.ColorRgb >> 8) & 0xff) / 255f, (ev.ColorRgb & 0xff) / 255f, 1f);
                        _entityGlow[ev.EntityId] = gc;
                        break;
                    }
                    case VisualEventKind.GlowEnd:
                        _entityGlow.Remove(ev.EntityId);
                        break;
                    case VisualEventKind.Shine:
                        _shineColor = new Color(((ev.ColorRgb >> 16) & 0xff) / 255f, ((ev.ColorRgb >> 8) & 0xff) / 255f, (ev.ColorRgb & 0xff) / 255f, ev.Alpha > 0 ? ev.Alpha : 0.28f);
                        _shineTimer = 8;
                        break;
                    case VisualEventKind.BishaCutIn:
                        _cutInTimer = 45;
                        _darkBackdropSr.color = new Color(0f, 0f, 0f, 0.65f);
                        _darkBackdropSr.transform.position = new Vector3(camX, camY, 0f);
                        _darkBackdropSr.transform.localScale = overlayScale;
                        if (_cutInFrameSr != null)
                        {
                            var effCat = _loader.LoadEffects();
                            if (effCat.Effects.TryGetValue("bisha_face", out var bfDef) &&
                                !string.IsNullOrEmpty(bfDef.ClassName) &&
                                effCat.Clips.TryGetValue(bfDef.ClassName, out var bfClip) &&
                                bfClip.Frames.Count > 0)
                            {
                                _cutInFrameClip = bfClip;
                                _cutInFrameSr.sprite = _loader.GetEffectSprite(bfClip.Frames[0].SpriteIndex);
                                _cutInFrameSr.gameObject.SetActive(_cutInFrameSr.sprite != null);
                                _cutInFrameSr.transform.position = new Vector3(camX, camY, 0f);
                                _cutInFrameSr.transform.localScale = Vector3.one * (1f / zoom);
                            }
                        }
                        var bsp = _loader.LoadBsFaceSprite(ev.FighterPack, ev.FaceName);
                        if (bsp != null)
                        {
                            _cutInSr.sprite = bsp;
                            _cutInSr.gameObject.SetActive(true);
                            _cutInSr.transform.position = new Vector3(camX - 380f / zoom, camY + 30f / zoom, 0f);
                            _cutInSr.transform.localScale = Vector3.one * (1f / zoom);
                        }
                        break;
                    case VisualEventKind.BishaEnd:
                        _cutInTimer = 0;
                        _cutInFrameClip = null;
                        if (!_blackBackPaused) _darkBackdropSr.color = new Color(0f, 0f, 0f, 0f);
                        _cutInSr.gameObject.SetActive(false);
                        if (_cutInFrameSr != null) _cutInFrameSr.gameObject.SetActive(false);
                        break;
                }
            }
            engine.VisualEvents.Clear();

            if (_blackBackPaused || _cutInTimer > 0)
            {
                _darkBackdropSr.transform.position = new Vector3(camX, camY, 0f);
                _darkBackdropSr.transform.localScale = overlayScale;
            }

            if (_cutInTimer > 0)
            {
                _cutInTimer--;
                int elapsed = 45 - _cutInTimer;
                if (_cutInFrameSr != null && _cutInFrameSr.gameObject.activeSelf)
                {
                    _cutInFrameSr.transform.position = new Vector3(camX, camY, 0f);
                    if (_cutInFrameClip != null && _cutInFrameClip.Frames.Count > 0)
                    {
                        int fi = Mathf.Min(_cutInFrameClip.Frames.Count - 1, elapsed / 2);
                        var fsp = _loader.GetEffectSprite(_cutInFrameClip.Frames[fi].SpriteIndex);
                        if (fsp != null) _cutInFrameSr.sprite = fsp;
                    }
                }
                if (_cutInSr.gameObject.activeSelf)
                {
                    float tIn = Mathf.Clamp01(elapsed / 10f);
                    float ease = 1f - (1f - tIn) * (1f - tIn) * (1f - tIn);
                    float slideOut = elapsed > 36 ? Mathf.Clamp01((elapsed - 36) / 9f) : 0f;
                    float xOff = Mathf.Lerp(-380f, -70f, ease) + slideOut * 460f;
                    _cutInSr.transform.position = new Vector3(camX + xOff / zoom, camY + 30f / zoom, 0f);
                    _cutInSr.transform.localScale = Vector3.one * (1f / zoom);
                }
                if (_cutInTimer == 0)
                {
                    _cutInFrameClip = null;
                    if (!_blackBackPaused) _darkBackdropSr.color = new Color(0f, 0f, 0f, 0f);
                    _cutInSr.gameObject.SetActive(false);
                    if (_cutInFrameSr != null) _cutInFrameSr.gameObject.SetActive(false);
                }
            }

            if (_shineTimer > 0)
            {
                _shineTimer--;
                _shineSr.transform.position = new Vector3(camX, camY, 0f);
                _shineSr.transform.localScale = overlayScale;
                _shineSr.color = new Color(_shineColor.r, _shineColor.g, _shineColor.b, _shineColor.a * (_shineTimer / 8f));
            }
            else if (_shineSr != null)
            {
                _shineSr.color = Color.clear;
            }
        }

        private void SpawnFlashOrProceduralEffect(VisualEvent ev, float camX, float camY, float zoom)
        {
            if (ev.Id == "kobg")
            {
                float koScale = Mathf.Max(1f, (BvnConfig.GameHeight * 1.15f) / 600f) / Mathf.Max(0.25f, zoom);
                if (!TrySpawnFlashClip("kobg", new Vector3(camX, camY, 0f), 1, 70, false, 0, out _, uniformScale: koScale))
                    SpawnVfxSprite(_sparkSprite, new Vector3(camX, camY, 0f), 18f / zoom, new Color(1f, 0.2f, 0.1f, 0.45f), 16);
                return;
            }
            if (!string.IsNullOrEmpty(ev.Id) &&
                TrySpawnFlashClip(ev.Id, new Vector3(ev.X, -ev.Y, 0f), ev.Direct, 25, false, 0, out _))
            {
                return;
            }
            SpawnProceduralEffect(ev);
        }

        private bool TrySpawnFlashClip(string effectId, Vector3 pos, int direct, int sortingOrder, bool loop, int followEntityId, out ActiveVfxInstance inst, float uniformScale = 1f)
        {
            inst = null;
            if (string.IsNullOrEmpty(effectId)) return false;
            var effCat = _loader.LoadEffects();
            if (effCat == null) return false;

            effCat.Effects.TryGetValue(effectId, out var effDef);
            string clipKey = (effDef != null && !string.IsNullOrEmpty(effDef.ClassName)) ? effDef.ClassName : effectId;
            if (!effCat.Clips.TryGetValue(clipKey, out var tl) || tl == null || tl.Frames.Count == 0)
                return false;

            if (effDef != null && effDef.ShineAlpha > 0f)
            {
                _shineColor = new Color(
                    ((effDef.ShineColor >> 16) & 0xff) / 255f,
                    ((effDef.ShineColor >> 8) & 0xff) / 255f,
                    (effDef.ShineColor & 0xff) / 255f,
                    effDef.ShineAlpha);
                _shineTimer = 8;
            }

            var go = new GameObject($"Vfx_{effectId}");
            go.transform.SetParent(_stageRoot.transform, false);
            go.transform.position = pos;
            float scaleX = (effDef != null && effDef.FollowDirect && direct < 0 ? -1f : 1f) * uniformScale;
            go.transform.localScale = new Vector3(scaleX, uniformScale, 1f);
            if (effDef != null && effDef.RandRotate)
                go.transform.rotation = Quaternion.Euler(0, 0, UnityEngine.Random.Range(0f, 360f));

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = _loader.GetEffectSprite(tl.Frames[0].SpriteIndex);
            sr.sortingOrder = sortingOrder;
            if (effDef != null && effDef.BlendMode == "add" && _addMaterial != null)
                sr.material = _addMaterial;

            inst = new ActiveVfxInstance
            {
                Go = go,
                Sr = sr,
                BaseScale = go.transform.localScale,
                BaseColor = Color.white,
                Clip = tl,
                FrameIndex = 0,
                StepCounter = 0,
                Loop = loop,
                FollowEntityId = followEntityId,
                UseAnimatedClip = true,
                TotalFrames = tl.Frames.Count * 2,
                RemainingFrames = tl.Frames.Count * 2
            };
            if (!loop) _vfxPool.Add(inst);
            return true;
        }

        private void SpawnProceduralEffect(VisualEvent ev)
        {
            Vector3 pos = new Vector3(ev.X, -ev.Y, 0f);
            bool isHeavy = GameModeUtil.IsHeavyHit(ev.HitType);
            if (ev.Id != null && ev.Id.StartsWith("defense_", StringComparison.Ordinal))
            {
                SpawnVfxSprite(_ringSprite, pos, 1.1f, new Color(0.55f, 0.85f, 1f, 0.9f), 10);
                return;
            }
            if (ev.Id == "break_def")
            {
                SpawnVfxSprite(_ringSprite, pos, 2.2f, new Color(1f, 0.25f, 0.2f, 0.95f), 16);
                SpawnVfxSprite(_sparkSprite, pos, 1.6f, new Color(1f, 0.8f, 0.2f, 0.9f), 14);
                return;
            }
            if (ev.Id == "dash" || ev.Id == "dash_air" || ev.Id == "jump" || ev.Id == "jump_air" || ev.Id == "touch_floor" || ev.Id == "hit_floor")
            {
                SpawnVfxSprite(_ringSprite, pos, 0.85f, new Color(0.85f, 0.9f, 1f, 0.55f), 9);
                return;
            }

            // Element / hit sparks mapped cleanly from EffectModel.as colors
            Color c = new Color(1f, 0.92f, 0.65f, 0.95f);
            if (ev.HitType == HitType.Fire) c = new Color(1f, 0.45f, 0.1f, 0.95f);
            else if (ev.HitType == HitType.Ice) c = new Color(0.55f, 0.9f, 1f, 0.95f);
            else if (ev.HitType == HitType.Electric) c = new Color(0.55f, 0.6f, 1f, 0.95f);

            bool isSlash = ev.HitType == HitType.Kan || ev.HitType == HitType.KanHeavy;
            SpawnVfxSprite(isSlash ? _slashSprite : _sparkSprite, pos, isHeavy ? 1.5f : 0.9f, c, isHeavy ? 12 : 8);
            if (isHeavy)
                SpawnVfxSprite(_ringSprite, pos, 1.6f, new Color(c.r, c.g, c.b, 0.7f), 12);
        }

        private void SpawnVfxSprite(Sprite sp, Vector3 pos, float scale, Color c, int frames)
        {
            var go = new GameObject("Vfx");
            go.transform.SetParent(_stageRoot.transform, false);
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * scale;
            go.transform.rotation = Quaternion.Euler(0, 0, UnityEngine.Random.Range(0f, 360f));
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.color = c;
            sr.sortingOrder = 25;
            if (_addMaterial != null) sr.material = _addMaterial;
            _vfxPool.Add(new ActiveVfxInstance
            {
                Go = go, Sr = sr, RemainingFrames = frames, TotalFrames = frames,
                BaseScale = Vector3.one * scale, BaseColor = c
            });
        }

        private void SpawnShadowGhost(Sprite sp, Vector3 pos, int direct, Color c)
        {
            var go = new GameObject("ShadowGhost");
            go.transform.SetParent(_stageRoot.transform, false);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(direct, 1f, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.color = c;
            sr.sortingOrder = 7;
            _shadowPool.Add(new ShadowGhostInstance { Go = go, Sr = sr, RemainingFrames = 14, TotalFrames = 14, Color = c });
        }

        private void UpdateShadowsAndVfx(MatchEngine engine)
        {
            for (int i = _vfxPool.Count - 1; i >= 0; i--)
            {
                var v = _vfxPool[i];
                if (v.UseAnimatedClip && v.Clip != null && v.Clip.Frames.Count > 0)
                {
                    if (++v.StepCounter % 2 == 0)
                    {
                        v.FrameIndex++;
                        if (v.FrameIndex >= v.Clip.Frames.Count)
                        {
                            UnityEngine.Object.Destroy(v.Go);
                            _vfxPool.RemoveAt(i);
                            continue;
                        }
                        v.Sr.sprite = _loader.GetEffectSprite(v.Clip.Frames[v.FrameIndex].SpriteIndex);
                    }
                    continue;
                }

                v.RemainingFrames--;
                if (v.RemainingFrames <= 0)
                {
                    UnityEngine.Object.Destroy(v.Go);
                    _vfxPool.RemoveAt(i);
                }
                else
                {
                    float t = 1f - (v.RemainingFrames / (float)v.TotalFrames);
                    v.Sr.color = new Color(v.BaseColor.r, v.BaseColor.g, v.BaseColor.b, v.BaseColor.a * (1f - t));
                    v.Go.transform.localScale = v.BaseScale * (1f + t * 0.45f);
                }
            }

            foreach (var kv in _entitySpecialVfx)
                UpdatePersistentClip(kv.Value);
            foreach (var dict in _entityBuffAuras.Values)
                foreach (var inst in dict.Values)
                    UpdatePersistentClip(inst);

            for (int i = _shadowPool.Count - 1; i >= 0; i--)
            {
                var sh = _shadowPool[i];
                sh.RemainingFrames--;
                if (sh.RemainingFrames <= 0)
                {
                    UnityEngine.Object.Destroy(sh.Go);
                    _shadowPool.RemoveAt(i);
                }
                else
                {
                    float a = sh.Color.a * (sh.RemainingFrames / (float)sh.TotalFrames);
                    sh.Sr.color = new Color(sh.Color.r, sh.Color.g, sh.Color.b, a);
                }
            }
        }

        private void UpdatePersistentClip(ActiveVfxInstance inst)
        {
            if (inst == null || inst.Go == null || inst.Clip == null || inst.Clip.Frames.Count == 0) return;
            if (_entityPositions.TryGetValue(inst.FollowEntityId, out var pos))
                inst.Go.transform.position = pos;
            if (++inst.StepCounter % 2 == 0)
            {
                inst.FrameIndex = (inst.FrameIndex + 1) % inst.Clip.Frames.Count;
                inst.Sr.sprite = _loader.GetEffectSprite(inst.Clip.Frames[inst.FrameIndex].SpriteIndex);
            }
        }

        private void UpdateHitboxOverlay(MatchEngine engine)
        {
            foreach (var g in _debugBoxes) UnityEngine.Object.Destroy(g);
            _debugBoxes.Clear();
            if (!engine.ShowHitboxesOverlay) return;

            DrawFighterBoxes(engine.P1);
            DrawFighterBoxes(engine.P2);
            var tmp = new List<HitVo>();
            foreach (var p in engine.Projectiles)
            {
                tmp.Clear();
                p.CollectActiveHits(tmp);
                foreach (var h in tmp) DrawRect(h.CurrentRect, new Color(1f, 0.2f, 0.2f, 0.4f));
            }
        }

        private void DrawFighterBoxes(FighterEntity f)
        {
            if (f == null) return;
            DrawRect(f.GetBodyRect(), new Color(0.2f, 0.9f, 0.3f, 0.35f));
            var hits = new List<HitVo>();
            f.CollectActiveHits(hits);
            foreach (var h in hits) DrawRect(h.CurrentRect, new Color(1f, 0.2f, 0.2f, 0.45f));
        }

        private void DrawRect(FloatRect r, Color c)
        {
            if (r.IsEmpty) return;
            var go = new GameObject("DebugBox");
            go.transform.SetParent(_stageRoot.transform, false);
            go.transform.position = new Vector3(r.CenterX, -r.CenterY, 0f);
            go.transform.localScale = new Vector3(r.Width, r.Height, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = _whiteQuadSprite;
            sr.color = c;
            sr.sortingOrder = 60;
            _debugBoxes.Add(go);
        }

        private void ClearDepartedFighters()
        {
            _expired.Clear();
            foreach (int id in _entityPositions.Keys)
                if (!_liveIds.Contains(id)) _expired.Add(id);
            foreach (int id in _expired)
            {
                if (_entitySpecialVfx.TryGetValue(id, out var effect)) UnityEngine.Object.Destroy(effect.Go);
                if (_entityBuffAuras.TryGetValue(id, out var auras))
                    foreach (var aura in auras.Values) UnityEngine.Object.Destroy(aura.Go);
                _entityPositions.Remove(id);
                _entityTint.Remove(id);
                _entityGlow.Remove(id);
                _entityShadows.Remove(id);
                _entitySpecialVfx.Remove(id);
                _entityBuffAuras.Remove(id);
            }
        }

        private void CleanupStale(Dictionary<int, SpriteRenderer> map, HashSet<int> alive)
        {
            _expired.Clear();
            foreach (int id in map.Keys)
                if (!alive.Contains(id)) _expired.Add(id);
            foreach (int id in _expired)
            {
                UnityEngine.Object.Destroy(map[id].gameObject);
                map.Remove(id);
            }
        }
    }
}
