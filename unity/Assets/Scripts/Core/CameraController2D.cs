using System;

namespace Bvn.Core
{
    /// <summary>
    /// Exact port of GameCamera.as (auto zoom/focus/stage clamp + tween + shake) in Flash pixels.
    /// </summary>
    public sealed class CameraController2D
    {
        public float ScreenW = BvnConfig.GameWidth;
        public float ScreenH = BvnConfig.GameHeight;
        public float StageLeft;
        public float StageRight = 960f;
        public float StageBottom = 600f;

        public float MinZoom = 1.0f;
        public float MaxZoom = 2.0f;
        public float TweenSpeed = 6.0f;
        public float ViewportAspect = 4f / 3f;

        public float CenterX = 400f;
        public float CenterY = 300f;
        public float Zoom = 1.0f;

        private float _targetCenterX = 400f;
        private float _targetCenterY = 300f;
        private float _targetZoom = 1.0f;

        private FighterEntity _focusOne;
        private FighterEntity _focusA;
        private FighterEntity _focusB;

        private int _shakeFrames;
        private float _shakePowX;
        private float _shakePowY;
        private readonly Random _rng = new Random(1337);

        public float ShakeOffsetX { get; private set; }
        public float ShakeOffsetY { get; private set; }

        public float GetEffectiveMinZoom()
        {
            float stageW = Math.Max(1f, StageRight - StageLeft);
            float aspect = Math.Max(1.0f, ViewportAspect);
            float visibleWAtZoom1 = ScreenH * aspect;
            return Math.Max(1.0f, visibleWAtZoom1 / stageW);
        }

        public void SetStageBounds(MapBundleData map)
        {
            if (map == null) return;
            StageLeft = map.Left;
            StageRight = map.Right;
            StageBottom = map.Bottom;
            if (map.Layers.TryGetValue("map", out var ml) && ml.W > 0)
            {
                // Clamp camera viewport strictly to rendered map layer so no black borders show
                StageLeft = ml.X;
                StageRight = ml.X + ml.W;
            }
            MinZoom = GetEffectiveMinZoom();
            Zoom = MinZoom;
            _targetZoom = Zoom;
            CenterX = (StageLeft + StageRight) * 0.5f;
            CenterY = StageBottom - (ScreenH * 0.5f) / Zoom;
            _targetCenterX = CenterX;
            _targetCenterY = CenterY;
        }

        public void FocusTwo(FighterEntity a, FighterEntity b)
        {
            _focusOne = null;
            _focusA = a;
            _focusB = b;
        }

        public void FocusOne(FighterEntity a)
        {
            _focusOne = a;
        }

        public void ClearShake()
        {
            _shakeFrames = 0;
            ShakeOffsetX = ShakeOffsetY = 0f;
        }

        public void Shake(float powX, float powY, int frames = 12)
        {
            _shakePowX = powX;
            _shakePowY = powY;
            _shakeFrames = Math.Max(_shakeFrames, frames);
        }

        public void Update(bool immediate = false)
        {
            ComputeTarget();
            if (immediate)
            {
                CenterX = _targetCenterX;
                CenterY = _targetCenterY;
                Zoom = _targetZoom;
            }
            else
            {
                float alpha = 1f / Math.Max(1f, TweenSpeed);
                CenterX += (_targetCenterX - CenterX) * alpha;
                CenterY += (_targetCenterY - CenterY) * alpha;
                Zoom += (_targetZoom - Zoom) * alpha;
            }
            Zoom = Math.Max(Zoom, GetEffectiveMinZoom());
            ClampCenterToStage(ref CenterX, ref CenterY, Zoom);

            if (_shakeFrames > 0)
            {
                _shakeFrames--;
                ShakeOffsetX = (float)(_rng.NextDouble() * 2.0 - 1.0) * _shakePowX;
                ShakeOffsetY = (float)(_rng.NextDouble() * 2.0 - 1.0) * _shakePowY;
            }
            else
            {
                ShakeOffsetX = 0f;
                ShakeOffsetY = 0f;
            }
        }

        private void ClampCenterToStage(ref float cx, ref float cy, float zoom)
        {
            float aspect = Math.Max(1.0f, ViewportAspect);
            float halfW = (ScreenH * 0.5f * aspect) / zoom;
            float halfH = (ScreenH * 0.5f) / zoom;
            if (StageRight - StageLeft <= halfW * 2f)
                cx = (StageLeft + StageRight) * 0.5f;
            else
                cx = BvnConfig.ClampF(cx, StageLeft + halfW, StageRight - halfW);

            float minCY = StageBottom - ScreenH + halfH;
            float maxCY = StageBottom - halfH;
            if (maxCY < minCY)
                cy = (minCY + maxCY) * 0.5f;
            else
                cy = BvnConfig.ClampF(cy, minCY, maxCY);
        }

        private void ComputeTarget()
        {
            float effMinZoom = GetEffectiveMinZoom();
            MinZoom = effMinZoom;
            float effMaxZoom = Math.Max(effMinZoom, 2.0f);

            if (_focusOne != null && _focusOne.IsActive)
            {
                _targetZoom = BvnConfig.ClampF(Math.Max(effMinZoom, 1.35f), effMinZoom, Math.Max(effMinZoom, 2.35f));
                _targetCenterX = _focusOne.X;
                _targetCenterY = _focusOne.Y - 40f;
            }
            else if (_focusA != null && _focusB != null)
            {
                float minX = Math.Min(_focusA.X, _focusB.X);
                float maxX = Math.Max(_focusA.X, _focusB.X);
                float spanX = Math.Abs(maxX - minX) + 260f;
                float minY = Math.Min(_focusA.Y, _focusB.Y) - 90f;
                float maxY = Math.Max(_focusA.Y, _focusB.Y) + 40f;
                float spanY = Math.Abs(maxY - minY) + 170f;

                float aspect = Math.Max(1.0f, ViewportAspect);
                float viewWAt1 = ScreenH * aspect;
                float zx = viewWAt1 / Math.Max(1f, spanX);
                float zy = ScreenH / Math.Max(1f, spanY);
                float z = BvnConfig.ClampF(Math.Min(zx, zy), effMinZoom, effMaxZoom);
                _targetZoom = z;
                _targetCenterX = (minX + maxX) * 0.5f;
                _targetCenterY = (minY + maxY) * 0.5f;
            }

            ClampCenterToStage(ref _targetCenterX, ref _targetCenterY, _targetZoom);
        }
    }
}
