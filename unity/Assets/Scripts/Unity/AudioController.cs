using System;
using System.Collections.Generic;
using UnityEngine;
using Bvn.Core;

namespace Bvn.UnityLayer
{
    /// <summary>
    /// Plays BGMs, extracted SWF combat/voice AudioClips, and clean procedural PCM synthesis
    /// fallbacks for UI clicks and generic hit/defense/dash impacts.
    /// </summary>
    public sealed class AudioController
    {
        private readonly AudioSource _bgmSource;
        private readonly AudioSource _sfxSource;
        private readonly BvnAssetLoader _loader;
        private readonly Dictionary<string, AudioClip> _synthCache = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        private string _currentBgm;
        private string _pendingLoopBgm;

        public float BgmVolume { get; set; } = 0.7f;
        public float SfxVolume { get; set; } = 0.85f;

        public AudioController(Transform host, BvnAssetLoader loader)
        {
            _loader = loader;
            var bgmGo = new GameObject("BgmAudio");
            bgmGo.transform.SetParent(host, false);
            _bgmSource = bgmGo.AddComponent<AudioSource>();
            _bgmSource.loop = true;
            _bgmSource.playOnAwake = false;

            var sfxGo = new GameObject("SfxAudio");
            sfxGo.transform.SetParent(host, false);
            _sfxSource = sfxGo.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
        }

        public void ApplyVolumes(float bgmVol, float sfxVol)
        {
            BgmVolume = Mathf.Clamp01(bgmVol);
            SfxVolume = Mathf.Clamp01(sfxVol);
            _bgmSource.volume = BgmVolume;
        }

        public void PlayBgm(string bgmUrl, bool loop = true)
        {
            _pendingLoopBgm = null;
            if (string.IsNullOrEmpty(bgmUrl) || (_currentBgm == bgmUrl && _bgmSource.isPlaying && _bgmSource.loop == loop)) return;
            var clip = _loader.LoadBgm(bgmUrl);
            if (clip == null) return;
            _currentBgm = bgmUrl;
            _bgmSource.clip = clip;
            _bgmSource.loop = loop;
            _bgmSource.volume = BgmVolume;
            _bgmSource.Play();
        }

        public void PlayBgmOnceThenLoop(string introBgm, string loopBgm)
        {
            var clip = _loader.LoadBgm(introBgm);
            if (clip == null)
            {
                PlayBgm(loopBgm, true);
                return;
            }
            _currentBgm = introBgm;
            _pendingLoopBgm = loopBgm;
            _bgmSource.clip = clip;
            _bgmSource.loop = false;
            _bgmSource.volume = BgmVolume;
            _bgmSource.Play();
        }

        public void StopBgm()
        {
            _pendingLoopBgm = null;
            _currentBgm = null;
            _bgmSource.Stop();
        }

        public void Tick()
        {
            if (!string.IsNullOrEmpty(_pendingLoopBgm) && !_bgmSource.isPlaying)
            {
                string next = _pendingLoopBgm;
                _pendingLoopBgm = null;
                PlayBgm(next, true);
            }
        }

        public void PlaySmartMatchBgm(MapBundleData map, CatalogVariantEntry p1, CatalogVariantEntry p2)
        {
            // Port of Flash SoundCtrl.smartPlayGameBGM: roll fighter BGM rate first, then fall back to stage BGM.
            int roll = UnityEngine.Random.Range(0, 100);
            if (p1 != null && !string.IsNullOrEmpty(p1.BgmUrl) && roll < (p1.BgmRate > 0 ? p1.BgmRate : 45))
            {
                if (_loader.LoadBgm(p1.BgmUrl) != null) { PlayBgm(p1.BgmUrl); return; }
            }
            if (p2 != null && !string.IsNullOrEmpty(p2.BgmUrl) && UnityEngine.Random.Range(0, 100) < (p2.BgmRate > 0 ? p2.BgmRate : 45))
            {
                if (_loader.LoadBgm(p2.BgmUrl) != null) { PlayBgm(p2.BgmUrl); return; }
            }
            string stageBgm = !string.IsNullOrEmpty(map?.Bgm) ? map.Bgm : "bleach.mp3";
            PlayBgm(stageBgm);
        }

        public void PlayUiMove() => PlayUiClipOrSynth("snd_menu1", "ui_move", 520f, 340f, 0.045f, 0.25f, false);
        public void PlayUiConfirm() => PlayUiClipOrSynth("snd_menu2", "ui_confirm", 660f, 990f, 0.08f, 0.35f, false);
        public void PlayUiBack() => PlayUiClipOrSynth("snd_menu5", "ui_back", 420f, 240f, 0.07f, 0.30f, false);

        private void PlayUiClipOrSynth(string sym, string synthKey, float fStart, float fEnd, float duration, float amp, bool noisy)
        {
            if (SfxVolume <= 0.01f) return;
            var clip = _loader.LoadUiSfx(sym);
            if (clip != null)
                _sfxSource.PlayOneShot(clip, SfxVolume);
            else
                PlaySynth(synthKey, fStart, fEnd, duration, amp, noisy);
        }

        public void ConsumeAudioEvents(List<AudioEvent> events)
        {
            if (events == null || events.Count == 0) return;
            for (int i = 0; i < events.Count; i++)
            {
                var ev = events[i];
                if (ev.IsBgm)
                {
                    PlayBgm(ev.ClipName);
                    continue;
                }
                var clip = _loader.LoadSound(ev.PackKind, ev.PackId, ev.ClipName);
                if (clip != null && SfxVolume > 0.01f)
                    _sfxSource.PlayOneShot(clip, SfxVolume);
            }
            events.Clear();
        }

        public void PlayEffectSound(VisualEvent ev)
        {
            if (SfxVolume <= 0.01f) return;

            var effects = _loader.LoadEffects()?.Effects;
            if (!string.IsNullOrEmpty(ev.Id) && effects != null &&
                effects.TryGetValue(ev.Id, out var def) && !string.IsNullOrEmpty(def.Sound))
            {
                var fxClip = _loader.LoadEffectSfx(def.Sound);
                if (fxClip != null)
                {
                    _sfxSource.PlayOneShot(fxClip, SfxVolume);
                    return;
                }
            }

            if (ev.Kind == VisualEventKind.SteelHit)
            {
                var steelClip = _loader.LoadEffectSfx("snd_hit11");
                if (steelClip != null) { _sfxSource.PlayOneShot(steelClip, SfxVolume); return; }
            }
            else if (ev.Kind == VisualEventKind.BishaCutIn)
            {
                var bsClip = _loader.LoadEffectSfx(ev.IsSuper ? "snd_cbs" : "snd_bs");
                if (bsClip != null) { _sfxSource.PlayOneShot(bsClip, SfxVolume); return; }
            }

            switch (ev.Kind)
            {
                case VisualEventKind.Effect:
                    if (ev.Id != null && ev.Id.StartsWith("defense_", StringComparison.Ordinal))
                        PlaySynth("def", 780f, 1180f, 0.09f, 0.4f, false);
                    else if (ev.Id == "break_def")
                        PlaySynth("break_def", 180f, 60f, 0.22f, 0.7f, true);
                    else if (ev.Id == "dash" || ev.Id == "dash_air" || ev.Id == "ghost_step")
                        PlaySynth("dash", 420f, 160f, 0.09f, 0.35f, true);
                    else if (ev.Id == "jump" || ev.Id == "jump_air")
                        PlaySynth("jump", 280f, 520f, 0.07f, 0.25f, false);
                    else if (ev.Id != null && ev.Id.StartsWith("hit_", StringComparison.Ordinal))
                    {
                        bool heavy = GameModeUtil.IsHeavyHit(ev.HitType);
                        PlaySynth(heavy ? "hit_heavy" : "hit_light", heavy ? 220f : 320f, 70f, heavy ? 0.14f : 0.08f, heavy ? 0.65f : 0.45f, true);
                    }
                    break;
                case VisualEventKind.SteelHit:
                    PlaySynth("steel", 1200f, 880f, 0.1f, 0.45f, false);
                    break;
                case VisualEventKind.BishaCutIn:
                    PlaySynth("bisha", 440f, 880f, 0.28f, 0.55f, false);
                    break;
            }
        }

        private void PlaySynth(string key, float fStart, float fEnd, float duration, float amp, bool noisy)
        {
            if (!_synthCache.TryGetValue(key, out var clip))
            {
                int sr = 22050;
                int len = Mathf.Max(64, (int)(sr * duration));
                var data = new float[len];
                uint seed = (uint)key.GetHashCode() | 1u;
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)len;
                    float freq = Mathf.Lerp(fStart, fEnd, t);
                    float env = Mathf.Pow(1f - t, 1.5f) * amp;
                    float wave = Mathf.Sin(2f * Mathf.PI * freq * (i / (float)sr));
                    if (noisy)
                    {
                        seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                        float rnd = ((seed & 0xffff) / 32768f) - 1f;
                        wave = wave * 0.45f + rnd * 0.55f;
                    }
                    data[i] = wave * env;
                }
                clip = AudioClip.Create($"synth_{key}", len, 1, sr, false);
                clip.SetData(data, 0);
                _synthCache[key] = clip;
            }
            _sfxSource.PlayOneShot(clip, SfxVolume);
        }
    }
}
