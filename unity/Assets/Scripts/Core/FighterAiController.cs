using System;

namespace Bvn.Core
{
    /// <summary>
    /// Port of FighterAICtrl.as + FighterAILogic.as using extracted AImain *mian hit-range rectangles
    /// across 6 difficulty levels (1 = Very Easy .. 6 = Hell).
    /// </summary>
    public sealed class FighterAiController
    {
        public int Level = 3; // 1..6
        public TrainingDummyMode? TrainingMode;

        private readonly FighterEntity _self;
        private readonly Random _rng;
        private int _decisionTimer;
        private int _holdActionTimer;
        private bool _holdingGuard;
        private InputSnapshot _buffered;

        public FighterAiController(FighterEntity self, int level, int seed = 2026)
        {
            _self = self;
            Level = BvnConfig.ClampI(level, 1, 6);
            _rng = new Random(seed + self.EntityId * 97);
        }

        public InputSnapshot Decide(FighterEntity target)
        {
            var inp = new InputSnapshot();
            if (target == null || !_self.IsAlive || !target.IsAlive) return inp;

            // Training dummy overrides
            if (TrainingMode.HasValue && TrainingMode.Value != TrainingDummyMode.CpuCombat)
            {
                switch (TrainingMode.Value)
                {
                    case TrainingDummyMode.Stand:
                        return inp;
                    case TrainingDummyMode.AlwaysGuard:
                        inp.Down = true;
                        return inp;
                    case TrainingDummyMode.RandomGuard:
                        if ((target.ActionState == FighterActionState.AttackIng ||
                             target.ActionState == FighterActionState.SkillIng) &&
                            _rng.NextDouble() < 0.55)
                            inp.Down = true;
                        return inp;
                }
            }

            if (_holdActionTimer > 0)
            {
                _holdActionTimer--;
                return _buffered;
            }

            // Reaction frequency scales cleanly with AI level 1..6
            int reactDelay = Math.Max(2, 16 - Level * 2);
            if (_decisionTimer > 0)
            {
                _decisionTimer--;
                if (_holdingGuard) inp.Down = true;
                return inp;
            }
            _decisionTimer = reactDelay;
            _holdingGuard = false;

            // Escape stun via hurt-break (O: EnergyExplode / ReplaceSkill) on higher AI levels
            if ((_self.Action.IsHurting || _self.Action.IsHurtFlying) &&
                _self.ActionState != FighterActionState.HurtDown &&
                !_self.EnergyOverLoad && _self.Energy >= 50f &&
                _self.CurrentHurtDamage <= 210 && _self.Qi >= 100f &&
                Level >= 3 && _rng.NextDouble() < 0.15 * Level)
            {
                inp.Special = true;
                return inp;
            }

            // Defensive reaction if enemy is attacking nearby
            float dx = target.X - _self.X;
            float dist = Math.Abs(dx);
            float dy = Math.Abs(target.Y - _self.Y);
            bool enemyThreat = target.ActionState == FighterActionState.AttackIng ||
                               target.ActionState == FighterActionState.SkillIng ||
                               target.ActionState == FighterActionState.BishaIng ||
                               target.ActionState == FighterActionState.BishaSuperIng;
            if (enemyThreat && dist < 170f && dy < 90f && _rng.NextDouble() < (0.12 * Level))
            {
                _holdingGuard = true;
                inp.Down = true;
                return inp;
            }

            // Drop to a lower opponent instead of waiting at the edge of a platform.
            if (!_self.IsInAir && target.Y > _self.Y + 60f && dist < 175f &&
                _self.ActionState == FighterActionState.Normal)
            {
                inp.Down = inp.Jump = true;
                return inp;
            }

            // Assist call
            if (_self.FzQi >= BvnConfig.FzQiMax && _self.AssistCatalog != null &&
                dist < 280f && _rng.NextDouble() < 0.08 * Level)
            {
                inp.Special = true;
                return inp;
            }

            // Face target before attacking
            if (Math.Abs(dx) > 12f)
                _self.Direct = dx > 0 ? 1 : -1;

            // Check extracted AImain hit ranges
            if (_self.Qi >= 300 && target.IsInRange(_self, "cbsmian", 160f) && _rng.NextDouble() < 0.12 * Level)
            {
                inp.Down = true;
                inp.SuperSkill = true;
                return inp;
            }
            if (_self.Qi >= 100 && target.IsInRange(_self, "bsmian", 150f) && _rng.NextDouble() < 0.14 * Level)
            {
                inp.SuperSkill = true;
                return inp;
            }
            if (_self.Qi >= 100 && target.IsInRange(_self, "sbsmian", 120f) && _rng.NextDouble() < 0.12 * Level)
            {
                inp.Up = true;
                inp.SuperSkill = true;
                return inp;
            }

            if (_self.IsInAir)
            {
                if (target.IsInRange(_self, "tzmian", 100f)) { inp.Skill = true; return inp; }
                if (target.IsInRange(_self, "tkanmian", 85f)) { inp.Attack = true; return inp; }
                if (dist > 60f) { if (dx > 0) inp.Right = true; else inp.Left = true; }
                return inp;
            }

            if (target.IsInRange(_self, "zh3mian", 110f) && _rng.NextDouble() < 0.25)
            { inp.Up = true; inp.Skill = true; return inp; }
            if (target.IsInRange(_self, "zh2mian", 120f) && _rng.NextDouble() < 0.25)
            { inp.Down = true; inp.Skill = true; return inp; }
            if (target.IsInRange(_self, "zh1mian", 140f) && _rng.NextDouble() < 0.30)
            { inp.Skill = true; return inp; }
            if (target.IsInRange(_self, "kj2mian", 85f) && _rng.NextDouble() < 0.25)
            { inp.Up = true; inp.Attack = true; return inp; }
            if (target.IsInRange(_self, "kj1mian", 85f) && _rng.NextDouble() < 0.25)
            { inp.Down = true; inp.Attack = true; return inp; }
            if (target.IsInRange(_self, "kanmian", 70f))
            {
                inp.Attack = true;
                return inp;
            }

            // Approach / platform navigation
            if (target.Y + 60f < _self.Y && _rng.NextDouble() < 0.25)
            {
                inp.Jump = true;
                if (dx > 10f) inp.Right = true; else if (dx < -10f) inp.Left = true;
                return inp;
            }

            _buffered = default;
            if (dist > 55f)
            {
                if (dx > 0) _buffered.Right = true; else _buffered.Left = true;
                if (dist > 260f && _self.Energy > 40f && _rng.NextDouble() < 0.08 * Level)
                    _buffered.Dash = true;
            }
            _holdActionTimer = Math.Max(3, 10 - Level);
            return _buffered;
        }
    }

    internal static class AiRangeExtensions
    {
        public static bool IsInRange(this FighterEntity target, FighterEntity attacker, string rangeName, float fallbackRangeX)
        {
            var body = target.GetBodyRect();
            var aiRanges = attacker.ActiveMc?.AiRanges;
            if (aiRanges != null && aiRanges.TryGetValue(rangeName, out var r) && !r.IsEmpty)
            {
                var worldR = r.Transform(attacker.X, attacker.Y, attacker.Direct);
                return worldR.Overlaps(body);
            }
            return Math.Abs(target.X - attacker.X) <= fallbackRangeX && Math.Abs(target.Y - attacker.Y) <= 80f;
        }
    }
}
