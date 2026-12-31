using System;
using System.Collections.Generic;
using UnityEngine;
using Bvn.Core;

namespace Bvn.UnityLayer
{
    /// <summary>
    /// Reads PC keyboard (customizable P1/P2 bindings from SaveProfile with WASD+JKLUIO / Arrows+Numpad defaults,
    /// F1/F2/F5 training hotkeys) plus Android multi-touch virtual pad inputs into deterministic Bvn.Core.InputSnapshot structs.
    /// </summary>
    public sealed class InputDriver
    {
        public bool TouchUp;
        public bool TouchDown;
        public bool TouchLeft;
        public bool TouchRight;
        public bool TouchAttack;
        public bool TouchJump;
        public bool TouchDash;
        public bool TouchSkill;
        public bool TouchSuper;
        public bool TouchAssist;
        public bool TouchWankai;

        private readonly Dictionary<string, KeyCode> _p1Keys = new Dictionary<string, KeyCode>(StringComparer.Ordinal);
        private readonly Dictionary<string, KeyCode> _p2Keys = new Dictionary<string, KeyCode>(StringComparer.Ordinal);

        private InputSnapshot _held1, _held2, _pending1, _pending2;
        public InputSnapshot Player1 { get; private set; }
        public InputSnapshot Player2 { get; private set; }

        public InputDriver()
        {
            ApplyBindings(null);
        }

        public void ApplyBindings(SaveProfile profile)
        {
            _p1Keys["up"] = ParseKey(profile?.P1Keys, "up", KeyCode.W);
            _p1Keys["down"] = ParseKey(profile?.P1Keys, "down", KeyCode.S);
            _p1Keys["left"] = ParseKey(profile?.P1Keys, "left", KeyCode.A);
            _p1Keys["right"] = ParseKey(profile?.P1Keys, "right", KeyCode.D);
            _p1Keys["attack"] = ParseKey(profile?.P1Keys, "attack", KeyCode.J);
            _p1Keys["jump"] = ParseKey(profile?.P1Keys, "jump", KeyCode.K);
            _p1Keys["dash"] = ParseKey(profile?.P1Keys, "dash", KeyCode.L);
            _p1Keys["skill"] = ParseKey(profile?.P1Keys, "skill", KeyCode.U);
            _p1Keys["super"] = ParseKey(profile?.P1Keys, "super", KeyCode.I);
            _p1Keys["special"] = ParseKey(profile?.P1Keys, "special", KeyCode.O);

            _p2Keys["up"] = ParseKey(profile?.P2Keys, "up", KeyCode.UpArrow);
            _p2Keys["down"] = ParseKey(profile?.P2Keys, "down", KeyCode.DownArrow);
            _p2Keys["left"] = ParseKey(profile?.P2Keys, "left", KeyCode.LeftArrow);
            _p2Keys["right"] = ParseKey(profile?.P2Keys, "right", KeyCode.RightArrow);
            _p2Keys["attack"] = ParseKey(profile?.P2Keys, "attack", KeyCode.Keypad1);
            _p2Keys["jump"] = ParseKey(profile?.P2Keys, "jump", KeyCode.Keypad2);
            _p2Keys["dash"] = ParseKey(profile?.P2Keys, "dash", KeyCode.Keypad3);
            _p2Keys["skill"] = ParseKey(profile?.P2Keys, "skill", KeyCode.Keypad4);
            _p2Keys["super"] = ParseKey(profile?.P2Keys, "super", KeyCode.Keypad5);
            _p2Keys["special"] = ParseKey(profile?.P2Keys, "special", KeyCode.Keypad6);
        }

        private static KeyCode ParseKey(Dictionary<string, string> map, string action, KeyCode fallback)
        {
            if (map != null && map.TryGetValue(action, out var name) && !string.IsNullOrEmpty(name) &&
                Enum.TryParse<KeyCode>(name, true, out var kc))
                return kc;
            return fallback;
        }

        public void Capture()
        {
            _held1 = SampleP1();
            _held2 = SampleP2();
            Player1 = _pending1 = _pending1.WithPendingButtons(_held1);
            Player2 = _pending2 = _pending2.WithPendingButtons(_held2);
        }

        public void Consume()
        {
            _pending1 = _pending2 = default;
            Player1 = _held1;
            Player2 = _held2;
        }

        public void ClearTouch()
        {
            Player1 = Player2 = _held1 = _held2 = _pending1 = _pending2 = default;
            TouchUp = TouchDown = TouchLeft = TouchRight = false;
            TouchAttack = TouchJump = TouchDash = TouchSkill = TouchSuper = TouchAssist = TouchWankai = false;
        }

        public InputSnapshot SampleP1()
        {
            var s = new InputSnapshot
            {
                Up = Input.GetKey(_p1Keys["up"]) || TouchUp,
                Down = Input.GetKey(_p1Keys["down"]) || TouchDown,
                Left = Input.GetKey(_p1Keys["left"]) || TouchLeft,
                Right = Input.GetKey(_p1Keys["right"]) || TouchRight,
                Attack = Input.GetKey(_p1Keys["attack"]) || TouchAttack,
                Jump = Input.GetKey(_p1Keys["jump"]) || TouchJump,
                Dash = Input.GetKey(_p1Keys["dash"]) || TouchDash,
                Skill = Input.GetKey(_p1Keys["skill"]) || TouchSkill,
                SuperSkill = Input.GetKey(_p1Keys["super"]) || TouchSuper,
                Special = Input.GetKey(_p1Keys["special"]) || TouchAssist,
                Wankai = Input.GetKey(KeyCode.P) || Input.GetKey(KeyCode.T) || TouchWankai
            };
            return s;
        }

        public InputSnapshot SampleP2()
        {
            var s = new InputSnapshot
            {
                Up = Input.GetKey(_p2Keys["up"]),
                Down = Input.GetKey(_p2Keys["down"]),
                Left = Input.GetKey(_p2Keys["left"]),
                Right = Input.GetKey(_p2Keys["right"]),
                Attack = Input.GetKey(_p2Keys["attack"]) || Input.GetKey(KeyCode.Delete),
                Jump = Input.GetKey(_p2Keys["jump"]) || Input.GetKey(KeyCode.End),
                Dash = Input.GetKey(_p2Keys["dash"]) || Input.GetKey(KeyCode.PageDown),
                Skill = Input.GetKey(_p2Keys["skill"]) || Input.GetKey(KeyCode.Insert),
                SuperSkill = Input.GetKey(_p2Keys["super"]) || Input.GetKey(KeyCode.Home),
                Special = Input.GetKey(_p2Keys["special"]) || Input.GetKey(KeyCode.PageUp),
                Wankai = Input.GetKey(KeyCode.Keypad9) || Input.GetKey(KeyCode.Backslash)
            };
            return s;
        }
    }
}
