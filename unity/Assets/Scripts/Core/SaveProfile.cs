using System.Collections.Generic;

namespace Bvn.Core
{
    /// <summary>Game settings & progression profile persisted via JSON.</summary>
    public sealed class SaveProfile
    {
        public int AiLevel = 3;          // 1..6 (Very Easy..Hell)
        public bool ClassicMode = false;
        public int RoundTimeSec = 60;    // 30, 60, 90, -1 (unlimited)
        public float HpRate = 1.0f;      // 1.0, 2.0, 3.0
        public float BgmVolume = 0.7f;
        public float SfxVolume = 0.85f;
        public string Language = "en";
        public bool TouchControlsEnabled = false;
        public int ArcadeHighScore = 0;
        public int MusouBestWave = 0;
        public Dictionary<string, string> P1Keys = CreateDefaultP1Keys();
        public Dictionary<string, string> P2Keys = CreateDefaultP2Keys();

        public static Dictionary<string, string> CreateDefaultP1Keys() => new Dictionary<string, string>
        {
            ["up"] = "W",
            ["down"] = "S",
            ["left"] = "A",
            ["right"] = "D",
            ["attack"] = "J",
            ["jump"] = "K",
            ["dash"] = "L",
            ["skill"] = "U",
            ["super"] = "I",
            ["special"] = "O"
        };

        public static Dictionary<string, string> CreateDefaultP2Keys() => new Dictionary<string, string>
        {
            ["up"] = "UpArrow",
            ["down"] = "DownArrow",
            ["left"] = "LeftArrow",
            ["right"] = "RightArrow",
            ["attack"] = "Keypad1",
            ["jump"] = "Keypad2",
            ["dash"] = "Keypad3",
            ["skill"] = "Keypad4",
            ["super"] = "Keypad5",
            ["special"] = "Keypad6"
        };

        public string ToJson()
        {
            var p1d = new Dictionary<string, object>();
            if (P1Keys != null) foreach (var kv in P1Keys) p1d[kv.Key] = kv.Value;
            var p2d = new Dictionary<string, object>();
            if (P2Keys != null) foreach (var kv in P2Keys) p2d[kv.Key] = kv.Value;

            var d = new Dictionary<string, object>
            {
                ["aiLevel"] = AiLevel,
                ["classicMode"] = ClassicMode,
                ["roundTimeSec"] = RoundTimeSec,
                ["hpRate"] = HpRate,
                ["bgmVolume"] = BgmVolume,
                ["sfxVolume"] = SfxVolume,
                ["language"] = Language,
                ["touchControlsEnabled"] = TouchControlsEnabled,
                ["arcadeHighScore"] = ArcadeHighScore,
                ["musouBestWave"] = MusouBestWave,
                ["p1Keys"] = p1d,
                ["p2Keys"] = p2d
            };
            return JsonMini.Serialize(d);
        }

        public static SaveProfile FromJson(string json)
        {
            var p = new SaveProfile();
            if (string.IsNullOrEmpty(json)) return p;
            var d = JsonMini.ParseDict(json);
            p.AiLevel = JsonMini.GetInt(d, "aiLevel", 3);
            p.ClassicMode = JsonMini.GetBool(d, "classicMode", false);
            p.RoundTimeSec = JsonMini.GetInt(d, "roundTimeSec", 60);
            p.HpRate = JsonMini.GetFloat(d, "hpRate", 1.0f);
            p.BgmVolume = JsonMini.GetFloat(d, "bgmVolume", 0.7f);
            p.SfxVolume = JsonMini.GetFloat(d, "sfxVolume", 0.85f);
            p.Language = JsonMini.GetString(d, "language", "en");
            p.TouchControlsEnabled = JsonMini.GetBool(d, "touchControlsEnabled", false);
            p.ArcadeHighScore = JsonMini.GetInt(d, "arcadeHighScore", 0);
            p.MusouBestWave = JsonMini.GetInt(d, "musouBestWave", 0);
            MergeKeys(JsonMini.GetDict(d, "p1Keys"), p.P1Keys);
            MergeKeys(JsonMini.GetDict(d, "p2Keys"), p.P2Keys);
            if (p.AiLevel < 1 || p.AiLevel > 6) p.AiLevel = 3;
            if (p.RoundTimeSec != 30 && p.RoundTimeSec != 60 && p.RoundTimeSec != 90 && p.RoundTimeSec != -1) p.RoundTimeSec = 60;
            if (p.HpRate != 1f && p.HpRate != 2f && p.HpRate != 3f) p.HpRate = 1f;
            if (!(p.BgmVolume >= 0f && p.BgmVolume <= 1f)) p.BgmVolume = 0.7f;
            if (!(p.SfxVolume >= 0f && p.SfxVolume <= 1f)) p.SfxVolume = 0.85f;
            if (p.Language != "en" && p.Language != "zh-CN") p.Language = "en";
            return p;
        }

        private static void MergeKeys(Dictionary<string, object> src, Dictionary<string, string> dst)
        {
            if (src == null || dst == null) return;
            foreach (var kv in src)
            {
                string v = kv.Value as string;
                if (!string.IsNullOrEmpty(v)) dst[kv.Key] = v;
            }
        }
    }
}
