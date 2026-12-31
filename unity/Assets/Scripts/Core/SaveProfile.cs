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
        public string Language = "zh-CN";
        public bool TouchControlsEnabled = false;
        public int ArcadeHighScore = 0;
        public int MusouBestWave = 0;

        public string ToJson()
        {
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
                ["musouBestWave"] = MusouBestWave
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
            p.Language = JsonMini.GetString(d, "language", "zh-CN");
            p.TouchControlsEnabled = JsonMini.GetBool(d, "touchControlsEnabled", false);
            p.ArcadeHighScore = JsonMini.GetInt(d, "arcadeHighScore", 0);
            p.MusouBestWave = JsonMini.GetInt(d, "musouBestWave", 0);
            if (p.AiLevel < 1 || p.AiLevel > 6) p.AiLevel = 3;
            if (p.RoundTimeSec != 30 && p.RoundTimeSec != 60 && p.RoundTimeSec != 90 && p.RoundTimeSec != -1) p.RoundTimeSec = 60;
            if (p.HpRate != 1f && p.HpRate != 2f && p.HpRate != 3f) p.HpRate = 1f;
            if (!(p.BgmVolume >= 0f && p.BgmVolume <= 1f)) p.BgmVolume = 0.7f;
            if (!(p.SfxVolume >= 0f && p.SfxVolume <= 1f)) p.SfxVolume = 0.85f;
            return p;
        }
    }
}
