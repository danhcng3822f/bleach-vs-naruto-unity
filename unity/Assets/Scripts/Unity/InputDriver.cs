using System.Collections.Generic;
using UnityEngine;
using Bvn.Core;

namespace Bvn.UnityLayer
{
    /// <summary>
    /// Reads PC keyboard (P1 WASD+JKLUIO, P2 Arrows+Numpad/Home-End fallback, F1/F2/F5 training hotkeys)
    /// plus Android multi-touch virtual pad inputs into deterministic Bvn.Core.InputSnapshot structs.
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

        private InputSnapshot _held1, _held2, _pending1, _pending2;
        public InputSnapshot Player1 { get; private set; }
        public InputSnapshot Player2 { get; private set; }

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
                Up = Input.GetKey(KeyCode.W) || TouchUp,
                Down = Input.GetKey(KeyCode.S) || TouchDown,
                Left = Input.GetKey(KeyCode.A) || TouchLeft,
                Right = Input.GetKey(KeyCode.D) || TouchRight,
                Attack = Input.GetKey(KeyCode.J) || TouchAttack,
                Jump = Input.GetKey(KeyCode.K) || TouchJump,
                Dash = Input.GetKey(KeyCode.L) || TouchDash,
                Skill = Input.GetKey(KeyCode.U) || TouchSkill,
                SuperSkill = Input.GetKey(KeyCode.I) || TouchSuper,
                Special = Input.GetKey(KeyCode.O) || TouchAssist,
                Wankai = Input.GetKey(KeyCode.P) || Input.GetKey(KeyCode.T) || TouchWankai
            };
            return s;
        }

        public InputSnapshot SampleP2()
        {
            var s = new InputSnapshot
            {
                Up = Input.GetKey(KeyCode.UpArrow),
                Down = Input.GetKey(KeyCode.DownArrow),
                Left = Input.GetKey(KeyCode.LeftArrow),
                Right = Input.GetKey(KeyCode.RightArrow),
                Attack = Input.GetKey(KeyCode.Keypad1) || Input.GetKey(KeyCode.Delete),
                Jump = Input.GetKey(KeyCode.Keypad2) || Input.GetKey(KeyCode.End),
                Dash = Input.GetKey(KeyCode.Keypad3) || Input.GetKey(KeyCode.PageDown),
                Skill = Input.GetKey(KeyCode.Keypad4) || Input.GetKey(KeyCode.Insert),
                SuperSkill = Input.GetKey(KeyCode.Keypad5) || Input.GetKey(KeyCode.Home),
                Special = Input.GetKey(KeyCode.Keypad6) || Input.GetKey(KeyCode.PageUp),
                Wankai = Input.GetKey(KeyCode.Keypad9) || Input.GetKey(KeyCode.Backslash)
            };
            return s;
        }
    }
}
