using System;
using System.Collections.Generic;

namespace Bvn.Core
{
    public interface ITimelineHost
    {
        void Stop();
        void Play();
        void GotoAndPlay(string frameOrLabel);
        void GotoAndStop(string frameOrLabel);
        object ResolveMember(string name);
        object CallMethod(string methodName, List<object> args);
    }

    internal sealed class VmControlSignal
    {
        public string Kind; // "return", "break", "continue"
        public object ReturnValue;
    }

    /// <summary>
    /// Interprets JSON-parsed ActionScript 3 frame script ASTs deterministically inside Pure C# Core.
    /// Zero reflection, zero dynamic code generation (IL2CPP WebGL/Android AOT safe).
    /// </summary>
    public sealed class TimelineAstVm
    {
        private readonly Dictionary<string, object> _locals = new Dictionary<string, object>(StringComparer.Ordinal);
        private int _loopBudget;

        public void Execute(List<object> statements, ITimelineHost host)
        {
            if (statements == null || statements.Count == 0 || host == null) return;
            _locals.Clear();
            _loopBudget = 128;
            ExecBlock(statements, host);
        }

        private object ExecBlock(List<object> statements, ITimelineHost host)
        {
            foreach (var obj in statements)
            {
                if (!(obj is Dictionary<string, object> node)) continue;
                var res = ExecNode(node, host);
                if (res is VmControlSignal) return res;
            }
            return null;
        }

        private object ExecNode(Dictionary<string, object> node, ITimelineHost host)
        {
            string type = JsonMini.GetString(node, "type");
            switch (type)
            {
                case "block":
                    return ExecBlock(JsonMini.GetList(node, "body"), host);
                case "literal":
                    return node.TryGetValue("value", out var lit) ? lit : null;
                case "ident":
                {
                    string name = JsonMini.GetString(node, "name");
                    if (_locals.TryGetValue(name, out var lv)) return lv;
                    if (name == "Math") return "Math";
                    return host.ResolveMember(name);
                }
                case "var":
                {
                    string vname = JsonMini.GetString(node, "name");
                    object val = EvalChild(node, "value", host);
                    _locals[vname] = val;
                    return val;
                }
                case "assign":
                    return ExecAssign(node, host);
                case "if":
                {
                    bool cond = IsTruthy(EvalChild(node, "cond", host));
                    var branch = JsonMini.GetList(node, cond ? "then" : "else");
                    if (branch != null) return ExecBlock(branch, host);
                    return null;
                }
                case "while":
                {
                    while (_loopBudget-- > 0 && IsTruthy(EvalChild(node, "cond", host)))
                    {
                        var r = ExecBlock(JsonMini.GetList(node, "body"), host);
                        if (r is VmControlSignal sig)
                        {
                            if (sig.Kind == "break") break;
                            if (sig.Kind == "return") return sig;
                        }
                    }
                    return null;
                }
                case "for":
                {
                    EvalChild(node, "init", host);
                    while (_loopBudget-- > 0)
                    {
                        if (node.ContainsKey("cond") && node["cond"] != null && !IsTruthy(EvalChild(node, "cond", host)))
                            break;
                        var r = ExecBlock(JsonMini.GetList(node, "body"), host);
                        if (r is VmControlSignal sig)
                        {
                            if (sig.Kind == "break") break;
                            if (sig.Kind == "return") return sig;
                        }
                        EvalChild(node, "step", host);
                    }
                    return null;
                }
                case "switch":
                {
                    object target = EvalChild(node, "expr", host);
                    var cases = JsonMini.GetList(node, "cases");
                    bool matched = false;
                    if (cases != null)
                    {
                        foreach (var co in cases)
                        {
                            if (!(co is Dictionary<string, object> cd)) continue;
                            object cv = EvalChild(cd, "value", host);
                            if (matched || LooseEquals(target, cv))
                            {
                                matched = true;
                                var r = ExecBlock(JsonMini.GetList(cd, "body"), host);
                                if (r is VmControlSignal sig)
                                {
                                    if (sig.Kind == "break") return null;
                                    if (sig.Kind == "return") return sig;
                                }
                            }
                        }
                    }
                    if (!matched)
                    {
                        var defBody = JsonMini.GetList(node, "default");
                        if (defBody != null) ExecBlock(defBody, host);
                    }
                    return null;
                }
                case "return":
                    return new VmControlSignal { Kind = "return", ReturnValue = EvalChild(node, "value", host) };
                case "break":
                    return new VmControlSignal { Kind = "break" };
                case "continue":
                    return new VmControlSignal { Kind = "continue" };
                case "unop":
                    return EvalUnop(node, host);
                case "binop":
                    return EvalBinop(node, host);
                case "ternary":
                {
                    bool c = IsTruthy(EvalChild(node, "cond", host));
                    return EvalChild(node, c ? "then" : "else", host);
                }
                case "postop":
                    return EvalPostop(node, host);
                case "object":
                {
                    var res = new Dictionary<string, object>(StringComparer.Ordinal);
                    var entries = JsonMini.GetList(node, "entries");
                    if (entries != null)
                    {
                        foreach (var eo in entries)
                        {
                            if (eo is List<object> pair && pair.Count >= 2)
                            {
                                string k = Convert.ToString(pair[0]) ?? "";
                                object v = pair[1] is Dictionary<string, object> vn ? ExecNode(vn, host) : pair[1];
                                res[k] = v;
                            }
                        }
                    }
                    return res;
                }
                case "array":
                {
                    var res = new List<object>();
                    var items = JsonMini.GetList(node, "items");
                    if (items != null)
                    {
                        foreach (var it in items)
                            res.Add(it is Dictionary<string, object> id ? ExecNode(id, host) : it);
                    }
                    return res;
                }
                case "member":
                {
                    object obj = EvalChild(node, "object", host);
                    string prop = JsonMini.GetString(node, "property");
                    if (obj is ITimelineHost th) return th.ResolveMember(prop);
                    if (obj is Dictionary<string, object> dict) return dict.TryGetValue(prop, out var v) ? v : null;
                    if (obj is string s && s == "Math") return "Math." + prop;
                    return null;
                }
                case "index":
                {
                    object obj = EvalChild(node, "object", host);
                    object key = EvalChild(node, "index", host);
                    if (obj is List<object> list)
                    {
                        int i = JsonMini.ToInt(key, -1);
                        return i >= 0 && i < list.Count ? list[i] : null;
                    }
                    if (obj is Dictionary<string, object> dict && key != null)
                        return dict.TryGetValue(Convert.ToString(key) ?? "", out var v) ? v : null;
                    return null;
                }
                case "call":
                    return EvalCall(node, host);
                case "func":
                    return null;
                default:
                    return null;
            }
        }

        private object EvalChild(Dictionary<string, object> parent, string key, ITimelineHost host)
        {
            if (parent == null || !parent.TryGetValue(key, out var v) || v == null) return null;
            if (v is Dictionary<string, object> d) return ExecNode(d, host);
            return v;
        }

        private object EvalCall(Dictionary<string, object> node, ITimelineHost host)
        {
            var argsList = new List<object>();
            var rawArgs = JsonMini.GetList(node, "args");
            if (rawArgs != null)
            {
                foreach (var a in rawArgs)
                {
                    if (a is Dictionary<string, object> ad) argsList.Add(ExecNode(ad, host));
                    else argsList.Add(a);
                }
            }

            if (!(node.TryGetValue("callee", out var calleeObj) && calleeObj is Dictionary<string, object> callee))
                return null;

            string ctype = JsonMini.GetString(callee, "type");
            if (ctype == "ident")
            {
                string fn = JsonMini.GetString(callee, "name");
                if (fn == "stop") { host.Stop(); return null; }
                if (fn == "play") { host.Play(); return null; }
                if (fn == "gotoAndPlay" && argsList.Count > 0) { host.GotoAndPlay(Convert.ToString(argsList[0])); return null; }
                if (fn == "gotoAndStop" && argsList.Count > 0) { host.GotoAndStop(Convert.ToString(argsList[0])); return null; }
                if (fn == "Boolean" && argsList.Count > 0) return IsTruthy(argsList[0]);
                if (fn == "int" && argsList.Count > 0) return JsonMini.ToInt(argsList[0]);
                if (fn == "Number" && argsList.Count > 0) return (double)JsonMini.ToFloat(argsList[0]);
                if (fn == "String" && argsList.Count > 0) return Convert.ToString(argsList[0]) ?? "";
                return host.CallMethod(fn, argsList);
            }

            if (ctype == "member")
            {
                string prop = JsonMini.GetString(callee, "property");
                // The parent clip, movement and effects controllers share a fighter
                // host, but the same method name can refer to different actions.
                var receiver = JsonMini.GetDict(callee, "object");
                if (host is FighterEntity)
                {
                    if (prop == "dash" && JsonMini.GetString(receiver, "property") == "$effect_ctrler") prop = "dash_sfx";
                    if (prop == "gotoAndStop" && JsonMini.GetString(receiver, "name") == "parent") prop = "parent.gotoAndStop";
                }
                object target = EvalChild(callee, "object", host);
                if (target is ITimelineHost th)
                    return th.CallMethod(prop, argsList);
                if (target is string s && s == "Math")
                    return EvalMath(prop, argsList);
                // Top-level stop/goto calls invoked on timeline/this
                if (target == null)
                {
                    if (prop == "stop") { host.Stop(); return null; }
                    if (prop == "play") { host.Play(); return null; }
                    if (prop == "gotoAndPlay" && argsList.Count > 0) { host.GotoAndPlay(Convert.ToString(argsList[0])); return null; }
                    if (prop == "gotoAndStop" && argsList.Count > 0) { host.GotoAndStop(Convert.ToString(argsList[0])); return null; }
                }
            }
            return null;
        }

        private static object EvalMath(string fn, List<object> args)
        {
            double a = args.Count > 0 ? JsonMini.ToFloat(args[0]) : 0.0;
            double b = args.Count > 1 ? JsonMini.ToFloat(args[1]) : 0.0;
            switch (fn)
            {
                case "abs": return Math.Abs(a);
                case "floor": return Math.Floor(a);
                case "ceil": return Math.Ceiling(a);
                case "round": return Math.Round(a);
                case "sqrt": return Math.Sqrt(Math.Max(0, a));
                case "max": return Math.Max(a, b);
                case "min": return Math.Min(a, b);
                default: return 0.0;
            }
        }

        private object ExecAssign(Dictionary<string, object> node, ITimelineHost host)
        {
            string op = JsonMini.GetString(node, "op", "=");
            object val = EvalChild(node, "value", host);
            if (!(node.TryGetValue("target", out var tObj) && tObj is Dictionary<string, object> target)) return val;
            string tt = JsonMini.GetString(target, "type");
            if (tt == "ident")
            {
                string name = JsonMini.GetString(target, "name");
                if (op != "=" && _locals.TryGetValue(name, out var prev))
                    val = ApplyCompound(op, prev, val);
                _locals[name] = val;
            }
            else if (tt == "member")
            {
                object obj = EvalChild(target, "object", host);
                string prop = JsonMini.GetString(target, "property");
                if (obj is FighterEntity fe)
                    fe.SetTimelineProperty(prop, val);
                else if (obj is Dictionary<string, object> dict)
                    dict[prop] = val;
            }
            return val;
        }

        private object EvalPostop(Dictionary<string, object> node, ITimelineHost host)
        {
            string op = JsonMini.GetString(node, "op");
            if (!(node.TryGetValue("arg", out var aObj) && aObj is Dictionary<string, object> arg)) return 0;
            if (JsonMini.GetString(arg, "type") == "ident")
            {
                string name = JsonMini.GetString(arg, "name");
                int cur = _locals.TryGetValue(name, out var v) ? JsonMini.ToInt(v) : 0;
                _locals[name] = op == "++" ? cur + 1 : cur - 1;
                return cur;
            }
            return 0;
        }

        private object EvalUnop(Dictionary<string, object> node, ITimelineHost host)
        {
            string op = JsonMini.GetString(node, "op");
            object v = EvalChild(node, "arg", host);
            switch (op)
            {
                case "!": return !IsTruthy(v);
                case "-": return -(double)JsonMini.ToFloat(v);
                case "+": return (double)JsonMini.ToFloat(v);
                case "~": return ~JsonMini.ToInt(v);
                default: return v;
            }
        }

        private object EvalBinop(Dictionary<string, object> node, ITimelineHost host)
        {
            string op = JsonMini.GetString(node, "op");
            if (op == "&&")
            {
                object l = EvalChild(node, "left", host);
                return IsTruthy(l) ? EvalChild(node, "right", host) : l;
            }
            if (op == "||")
            {
                object l = EvalChild(node, "left", host);
                return IsTruthy(l) ? l : EvalChild(node, "right", host);
            }

            object lv = EvalChild(node, "left", host);
            object rv = EvalChild(node, "right", host);
            switch (op)
            {
                case "==":
                case "===": return LooseEquals(lv, rv);
                case "!=":
                case "!==": return !LooseEquals(lv, rv);
                case "<": return JsonMini.ToFloat(lv) < JsonMini.ToFloat(rv);
                case "<=": return JsonMini.ToFloat(lv) <= JsonMini.ToFloat(rv);
                case ">": return JsonMini.ToFloat(lv) > JsonMini.ToFloat(rv);
                case ">=": return JsonMini.ToFloat(lv) >= JsonMini.ToFloat(rv);
                case "+":
                    if (lv is string || rv is string)
                        return (lv == null ? "" : Convert.ToString(lv)) + (rv == null ? "" : Convert.ToString(rv));
                    return (double)(JsonMini.ToFloat(lv) + JsonMini.ToFloat(rv));
                case "-": return (double)(JsonMini.ToFloat(lv) - JsonMini.ToFloat(rv));
                case "*": return (double)(JsonMini.ToFloat(lv) * JsonMini.ToFloat(rv));
                case "/":
                {
                    float d = JsonMini.ToFloat(rv);
                    return Math.Abs(d) < 1e-6f ? 0.0 : (double)(JsonMini.ToFloat(lv) / d);
                }
                case "%":
                {
                    int b = JsonMini.ToInt(rv);
                    return b == 0 ? 0 : JsonMini.ToInt(lv) % b;
                }
                case "&": return JsonMini.ToInt(lv) & JsonMini.ToInt(rv);
                case "|": return JsonMini.ToInt(lv) | JsonMini.ToInt(rv);
                case "^": return JsonMini.ToInt(lv) ^ JsonMini.ToInt(rv);
                case "<<": return JsonMini.ToInt(lv) << JsonMini.ToInt(rv);
                case ">>": return JsonMini.ToInt(lv) >> JsonMini.ToInt(rv);
                case ">>>": return (int)((uint)JsonMini.ToInt(lv) >> JsonMini.ToInt(rv));
                default: return null;
            }
        }

        private static object ApplyCompound(string op, object a, object b)
        {
            double x = JsonMini.ToFloat(a);
            double y = JsonMini.ToFloat(b);
            switch (op)
            {
                case "+=": return x + y;
                case "-=": return x - y;
                case "*=": return x * y;
                case "/=": return Math.Abs(y) < 1e-6 ? 0.0 : x / y;
                default: return b;
            }
        }

        public static bool IsTruthy(object v)
        {
            if (v == null) return false;
            if (v is bool b) return b;
            if (v is long l) return l != 0;
            if (v is int i) return i != 0;
            if (v is double d) return Math.Abs(d) > 1e-6 && !double.IsNaN(d);
            if (v is float f) return Math.Abs(f) > 1e-6f && !float.IsNaN(f);
            if (v is string s) return !string.IsNullOrEmpty(s);
            return true;
        }

        public static bool LooseEquals(object a, object b)
        {
            if (a == null && b == null) return true;
            if (a == null || b == null) return false;
            if (a is string sa && b is string sb) return sa == sb;
            if (a is bool || b is bool) return IsTruthy(a) == IsTruthy(b);
            return Math.Abs(JsonMini.ToFloat(a) - JsonMini.ToFloat(b)) < 1e-4f;
        }
    }
}
