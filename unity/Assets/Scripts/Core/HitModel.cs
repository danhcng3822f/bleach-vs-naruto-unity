using System;
using System.Collections.Generic;

namespace Bvn.Core
{
    /// <summary>Hit properties bound via defineAction(...) in main_mc.as and hit at runtime.</summary>
    public sealed class HitVo
    {
        public string Id;
        public string OwnerTag;
        public int OwnerEntityId;
        public int OwnerDirect = 1;
        public float Power;
        public float PowerRate = 1f;
        public HitType HitType = HitType.None;
        public float HitX;
        public float HitY;
        public int HurtTime;
        public FighterHurtType HurtType = FighterHurtType.Hurt;
        public bool IsBreakDef;
        public bool CheckDirect = true;
        public bool IsSteelHit;
        public bool IsBisha;
        public FloatRect CurrentRect;
        public FloatRect HitArea;

        public HitVo Clone() => new HitVo
        {
            Id = Id,
            OwnerTag = OwnerTag,
            OwnerEntityId = OwnerEntityId,
            OwnerDirect = OwnerDirect,
            Power = Power,
            PowerRate = PowerRate,
            HitType = HitType,
            HitX = HitX,
            HitY = HitY,
            HurtTime = HurtTime,
            HurtType = HurtType,
            IsBreakDef = IsBreakDef,
            CheckDirect = CheckDirect,
            IsSteelHit = IsSteelHit,
            IsBisha = IsBisha,
            CurrentRect = CurrentRect,
            HitArea = HitArea
        };

        public int GetDamage(float attackRate = 1f)
        {
            return (int)Math.Round(Power * PowerRate * attackRate);
        }

        public bool IsHeavy() => GameModeUtil.IsHeavyHit(HitType);

        public static HitVo FromDict(string id, Dictionary<string, object> d)
        {
            return new HitVo
            {
                Id = id,
                Power = JsonMini.GetFloat(d, "power"),
                PowerRate = JsonMini.GetFloat(d, "powerRate", 1f),
                HitType = (HitType)JsonMini.GetInt(d, "hitType"),
                HitX = JsonMini.GetFloat(d, "hitx"),
                HitY = JsonMini.GetFloat(d, "hity"),
                HurtTime = JsonMini.GetInt(d, "hurtTime"),
                HurtType = (FighterHurtType)JsonMini.GetInt(d, "hurtType"),
                IsBreakDef = JsonMini.GetBool(d, "isBreakDef"),
                CheckDirect = JsonMini.GetBool(d, "checkDirect", true)
            };
        }
    }

    /// <summary>Reproduces FighterHitModel.getHitVOByDisplayName lookup semantics.</summary>
    public sealed class HitModel
    {
        private readonly Dictionary<string, HitVo> _map = new Dictionary<string, HitVo>(StringComparer.Ordinal);

        public HitModel(Dictionary<string, HitVo> source)
        {
            if (source == null) return;
            foreach (var kv in source) _map[kv.Key] = kv.Value;
        }

        public void AddHitVo(string id, HitVo vo)
        {
            if (!string.IsNullOrEmpty(id) && vo != null) _map[id] = vo;
        }

        public HitVo GetHitVo(string id) => _map.TryGetValue(id, out var v) ? v : null;

        public HitVo GetHitVoByDisplayName(string displayName)
        {
            if (string.IsNullOrEmpty(displayName)) return null;
            if (_map.TryGetValue(displayName, out var exact)) return exact;
            string stripped = displayName.EndsWith("atm", StringComparison.Ordinal)
                ? displayName.Substring(0, displayName.Length - 3)
                : displayName.Replace("atm", "");
            if (_map.TryGetValue(stripped, out var byBase)) return byBase;
            // Fallback strip trailing digits (e.g. zh20 -> zh2)
            for (int i = stripped.Length; i >= 1; i--)
            {
                string prefix = stripped.Substring(0, i);
                if (_map.TryGetValue(prefix, out var fallback)) return fallback;
            }
            return null;
        }
    }
}
