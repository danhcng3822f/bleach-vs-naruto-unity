using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Bvn.Core
{
    /// <summary>
    /// Minimal, allocation-conscious, IL2CPP-AOT-safe recursive-descent JSON reader & writer.
    /// Zero reflection, zero dynamic keyword.
    /// </summary>
    public static class JsonMini
    {
        public static object Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            int idx = 0;
            return ParseValue(json, ref idx);
        }

        public static Dictionary<string, object> ParseDict(string json) =>
            Parse(json) as Dictionary<string, object> ?? new Dictionary<string, object>();

        public static List<object> ParseList(string json) =>
            Parse(json) as List<object> ?? new List<object>();

        private static void SkipWs(string s, ref int idx)
        {
            while (idx < s.Length)
            {
                char c = s[idx];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') idx++;
                else break;
            }
        }

        private static object ParseValue(string s, ref int idx)
        {
            SkipWs(s, ref idx);
            if (idx >= s.Length) return null;
            char c = s[idx];
            if (c == '{') return ParseObject(s, ref idx);
            if (c == '[') return ParseArray(s, ref idx);
            if (c == '"') return ParseString(s, ref idx);
            if (c == 't' && idx + 4 <= s.Length && s.Substring(idx, 4) == "true") { idx += 4; return true; }
            if (c == 'f' && idx + 5 <= s.Length && s.Substring(idx, 5) == "false") { idx += 5; return false; }
            if (c == 'n' && idx + 4 <= s.Length && s.Substring(idx, 4) == "null") { idx += 4; return null; }
            return ParseNumber(s, ref idx);
        }

        private static Dictionary<string, object> ParseObject(string s, ref int idx)
        {
            var dict = new Dictionary<string, object>(StringComparer.Ordinal);
            idx++; // '{'
            while (idx < s.Length)
            {
                SkipWs(s, ref idx);
                if (idx < s.Length && s[idx] == '}') { idx++; return dict; }
                string key = ParseString(s, ref idx);
                SkipWs(s, ref idx);
                if (idx < s.Length && s[idx] == ':') idx++;
                object val = ParseValue(s, ref idx);
                dict[key] = val;
                SkipWs(s, ref idx);
                if (idx < s.Length && s[idx] == ',') idx++;
            }
            return dict;
        }

        private static List<object> ParseArray(string s, ref int idx)
        {
            var list = new List<object>();
            idx++; // '['
            while (idx < s.Length)
            {
                SkipWs(s, ref idx);
                if (idx < s.Length && s[idx] == ']') { idx++; return list; }
                list.Add(ParseValue(s, ref idx));
                SkipWs(s, ref idx);
                if (idx < s.Length && s[idx] == ',') idx++;
            }
            return list;
        }

        private static string ParseString(string s, ref int idx)
        {
            if (idx >= s.Length || s[idx] != '"') return string.Empty;
            idx++; // '"'
            var sb = new StringBuilder();
            while (idx < s.Length)
            {
                char c = s[idx++];
                if (c == '"') return sb.ToString();
                if (c == '\\' && idx < s.Length)
                {
                    char esc = s[idx++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (idx + 4 <= s.Length &&
                                int.TryParse(s.Substring(idx, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                            {
                                sb.Append((char)code);
                                idx += 4;
                            }
                            break;
                        default: sb.Append(esc); break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static object ParseNumber(string s, ref int idx)
        {
            int start = idx;
            bool isFloat = false;
            while (idx < s.Length)
            {
                char c = s[idx];
                if ((c >= '0' && c <= '9') || c == '-' || c == '+') { idx++; continue; }
                if (c == '.' || c == 'e' || c == 'E') { isFloat = true; idx++; continue; }
                break;
            }
            string raw = s.Substring(start, idx - start);
            if (!isFloat && long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lval))
                return lval;
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double dval))
                return dval;
            throw new FormatException($"Invalid JSON value at position {start}.");
        }

        public static string GetString(Dictionary<string, object> d, string key, string def = "")
        {
            if (d == null || !d.TryGetValue(key, out var v) || v == null) return def;
            return v as string ?? Convert.ToString(v, CultureInfo.InvariantCulture) ?? def;
        }

        public static float GetFloat(Dictionary<string, object> d, string key, float def = 0f)
        {
            if (d == null || !d.TryGetValue(key, out var v) || v == null) return def;
            return ToFloat(v, def);
        }

        public static int GetInt(Dictionary<string, object> d, string key, int def = 0)
        {
            if (d == null || !d.TryGetValue(key, out var v) || v == null) return def;
            return ToInt(v, def);
        }

        public static bool GetBool(Dictionary<string, object> d, string key, bool def = false)
        {
            if (d == null || !d.TryGetValue(key, out var v) || v == null) return def;
            return ToBool(v, def);
        }

        public static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key) =>
            d != null && d.TryGetValue(key, out var v) ? v as Dictionary<string, object> : null;

        public static List<object> GetList(Dictionary<string, object> d, string key) =>
            d != null && d.TryGetValue(key, out var v) ? v as List<object> : null;

        public static float ToFloat(object v, float def = 0f)
        {
            if (v is double d) return (float)d;
            if (v is long l) return l;
            if (v is int i) return i;
            if (v is float f) return f;
            if (v is bool b) return b ? 1f : 0f;
            if (v is string s && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float p)) return p;
            return def;
        }

        public static int ToInt(object v, int def = 0)
        {
            if (v is long l) return (int)l;
            if (v is int i) return i;
            if (v is double d) return (int)d;
            if (v is float f) return (int)f;
            if (v is bool b) return b ? 1 : 0;
            if (v is string s && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int p)) return p;
            return def;
        }

        public static bool ToBool(object v, bool def = false)
        {
            if (v is bool b) return b;
            if (v is long l) return l != 0;
            if (v is int i) return i != 0;
            if (v is double d) return Math.Abs(d) > 1e-6;
            if (v is string s) return !string.IsNullOrEmpty(s) && s != "0" && !string.Equals(s, "false", StringComparison.OrdinalIgnoreCase);
            return def;
        }

        public static string Serialize(object obj)
        {
            var sb = new StringBuilder();
            WriteValue(sb, obj);
            return sb.ToString();
        }

        private static void WriteValue(StringBuilder sb, object v)
        {
            if (v == null) { sb.Append("null"); return; }
            if (v is bool b) { sb.Append(b ? "true" : "false"); return; }
            if (v is int i) { sb.Append(i.ToString(CultureInfo.InvariantCulture)); return; }
            if (v is long l) { sb.Append(l.ToString(CultureInfo.InvariantCulture)); return; }
            if (v is float f) { sb.Append(f.ToString(CultureInfo.InvariantCulture)); return; }
            if (v is double d) { sb.Append(d.ToString(CultureInfo.InvariantCulture)); return; }
            if (v is string s)
            {
                sb.Append('"');
                foreach (char c in s)
                {
                    if (c == '"') sb.Append("\\\"");
                    else if (c == '\\') sb.Append("\\\\");
                    else if (c == '\n') sb.Append("\\n");
                    else if (c == '\r') sb.Append("\\r");
                    else if (c == '\t') sb.Append("\\t");
                    else sb.Append(c);
                }
                sb.Append('"');
                return;
            }
            if (v is Dictionary<string, object> dict)
            {
                sb.Append('{');
                bool first = true;
                foreach (var kv in dict)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    WriteValue(sb, kv.Key);
                    sb.Append(':');
                    WriteValue(sb, kv.Value);
                }
                sb.Append('}');
                return;
            }
            if (v is List<object> list)
            {
                sb.Append('[');
                for (int k = 0; k < list.Count; k++)
                {
                    if (k > 0) sb.Append(',');
                    WriteValue(sb, list[k]);
                }
                sb.Append(']');
                return;
            }
            WriteValue(sb, Convert.ToString(v, CultureInfo.InvariantCulture));
        }
    }
}
