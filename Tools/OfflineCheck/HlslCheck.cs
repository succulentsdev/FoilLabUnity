// HlslCheck: inlines #include "..." recursively, then compiles with D3DCompiler_47 (P/Invoke via function pointers).
// Usage: HlslCheck <file> -entry main -target cs_5_0 -root <projectRoot> -d3d <D3DCompiler_47.dll> [-D A=1 ...] [-prelude f] [-stubs dir] [-O0]
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Linq;
using System.Text.RegularExpressions;

static partial class P
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int D3DCompileFn(IntPtr src, UIntPtr size, string name, IntPtr defs, IntPtr inc, string entry, string target, uint f1, uint f2, out IntPtr code, out IntPtr err);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr GetPtrFn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate UIntPtr GetSizeFn(IntPtr self);

    // ---- native mode: Unity runs its own preprocessor (mcpp) before fxc, and fxc rejects `#define F()` and evaluates includes
    // inside #if blindly, which HDRP headers rely on. So native mode runs a small C preprocessor (class Pp) and hands fxc the expanded text. ----
    static string nativeDir, pkgRoot; static bool native;
    internal static string ResolveNative(string inc, string from)
    {
        inc = inc.Replace('\\', '/');
        if (inc.StartsWith("Packages/"))
        {
            string rest = inc.Substring("Packages/".Length); int sl = rest.IndexOf('/');
            string pkg = rest.Substring(0, sl), sub = rest.Substring(sl + 1);
            string emb = Path.Combine(pkgRoot ?? root, "Packages", pkg, sub);
            if (File.Exists(emb)) return emb;
            string cache = Path.Combine(pkgRoot ?? root, "Library", "PackageCache");
            if (Directory.Exists(cache))
                foreach (var d in Directory.GetDirectories(cache, pkg + "@*")) { string c = Path.Combine(d, sub); if (File.Exists(c)) return c; }
            return null;
        }
        return Resolve(inc, from);
    }

    static string root, stubs;
    static List<string> searchDirs = new List<string>();
    static int depth;

    static string BlobText(IntPtr b)
    {
        IntPtr vt = Marshal.ReadIntPtr(b);
        var gp = Marshal.GetDelegateForFunctionPointer<GetPtrFn>(Marshal.ReadIntPtr(vt, 3 * IntPtr.Size));
        var gs = Marshal.GetDelegateForFunctionPointer<GetSizeFn>(Marshal.ReadIntPtr(vt, 4 * IntPtr.Size));
        return Marshal.PtrToStringAnsi(gp(b), (int)gs(b).ToUInt32());
    }
    static uint BlobSize(IntPtr b)
    {
        IntPtr vt = Marshal.ReadIntPtr(b);
        return Marshal.GetDelegateForFunctionPointer<GetSizeFn>(Marshal.ReadIntPtr(vt, 4 * IntPtr.Size))(b).ToUInt32();
    }

    internal static string Resolve(string inc, string fromDir)
    {
        string c = Path.Combine(fromDir, inc);
        if (File.Exists(c)) return c;
        c = Path.Combine(root, inc); if (File.Exists(c)) return c;
        foreach (var d in searchDirs) { c = Path.Combine(d, inc); if (File.Exists(c)) return c; }
        return null;
    }

    static readonly Regex IncRe = new Regex("^\\s*#\\s*include\\s+\"([^\"]+)\"", RegexOptions.Compiled);
    static readonly Regex PragmaRe = new Regex("^\\s*#\\s*pragma\\s+(kernel|vertex|fragment|target|multi_compile|shader_feature|require|enable_d3d11_debug_symbols|only_renderers|exclude_renderers)\\b", RegexOptions.Compiled);

    static void Inline(string file, StringBuilder sb)
    {
        if (++depth > 40) throw new Exception("include depth > 40 at " + file);
        string full = Path.GetFullPath(file);
        string dir = Path.GetDirectoryName(full);
        string[] lines = File.ReadAllText(full, Encoding.UTF8).Replace("\r\n", "\n").Split('\n');
        sb.Append("#line 1 \"" + full.Replace("\\", "/") + "\"\n");
        for (int i = 0; i < lines.Length; i++)
        {
            string l = lines[i];
            var m = IncRe.Match(l);
            if (m.Success)
            {
                string inc = m.Groups[1].Value;
                string r = null;
                if (inc.StartsWith("Packages/") || inc.StartsWith("Packages\\"))
                {
                    string stub = Path.Combine(stubs, Path.GetFileName(inc));
                    if (File.Exists(stub)) r = stub; // else: skipped
                }
                else
                {
                    r = Resolve(inc, dir);
                    if (r == null) { Console.Error.WriteLine(full + "(" + (i + 1) + "): error OFFLINE: include not found: " + inc); Environment.ExitCode = 1; }
                }
                if (r != null) { Inline(r, sb); sb.Append("#line " + (i + 2) + " \"" + full.Replace("\\", "/") + "\"\n"); }
                else sb.Append("\n");
                continue;
            }
            sb.Append(PragmaRe.IsMatch(l) ? "" : l).Append('\n');
        }
        depth--;
    }

    static int Main(string[] a)
    {
        string file = null, entry = "main", target = "ps_5_0", d3d = null, prelude = null; bool o0 = false;
        var defs = new List<string>();
        for (int i = 0; i < a.Length; i++)
        {
            switch (a[i])
            {
                case "-entry": entry = a[++i]; break;
                case "-target": target = a[++i]; break;
                case "-root": root = a[++i]; break;
                case "-d3d": d3d = a[++i]; break;
                case "-D": defs.Add(a[++i]); break;
                case "-prelude": prelude = a[++i]; break;
                case "-stubs": stubs = a[++i]; break;
                case "-O0": o0 = true; break;
                case "-native": native = true; break;
                case "-pkgroot": pkgRoot = a[++i]; break;
                case "-I": searchDirs.Add(a[++i]); break;
                default: file = a[i]; break;
            }
        }
        if (file == null || d3d == null || root == null) { Console.Error.WriteLine("usage: HlslCheck <file> -root R -d3d DLL ..."); return 2; }
        if (stubs == null) stubs = Path.Combine(AppContext.BaseDirectory, "stubs");
        foreach (var d in new[] { "Assets/FoilLab/Shaders/Include", "Assets/FoilLab/Shaders", "Assets/FoilLab/Resources" })
            searchDirs.Add(Path.Combine(root, d));

        var sb = new StringBuilder();
        string src;
        if (native)
        {
            nativeDir = Path.GetDirectoryName(Path.GetFullPath(file));
            var pp = new Pp(ResolveNative);
            foreach (var dd in defs) { int eq = dd.IndexOf('='); pp.Define(eq < 0 ? dd : dd.Substring(0, eq), eq < 0 ? "1" : dd.Substring(eq + 1)); }
            defs.Clear();
            src = pp.Run(file);
            if (pp.Errors > 0) return 1;
        }
        else
        {
            if (prelude != null) Inline(prelude, sb);
            Inline(file, sb);
            if (Environment.ExitCode != 0) return 1;
            src = sb.ToString();
        }
        if (Environment.GetEnvironmentVariable("HLSLCHECK_DUMP") is string dump) File.WriteAllText(dump, src);

        IntPtr lib = NativeLibrary.Load(d3d);
        var compile = Marshal.GetDelegateForFunctionPointer<D3DCompileFn>(NativeLibrary.GetExport(lib, "D3DCompile"));
        // D3D_SHADER_MACRO array, null terminated
        IntPtr arr = Marshal.AllocHGlobal((defs.Count + 1) * 2 * IntPtr.Size);
        for (int i = 0; i < defs.Count; i++)
        {
            string n = defs[i], v = "1"; int eq = n.IndexOf('=');
            if (eq >= 0) { v = n.Substring(eq + 1); n = n.Substring(0, eq); }
            Marshal.WriteIntPtr(arr, i * 2 * IntPtr.Size, Marshal.StringToHGlobalAnsi(n));
            Marshal.WriteIntPtr(arr, (i * 2 + 1) * IntPtr.Size, Marshal.StringToHGlobalAnsi(v));
        }
        Marshal.WriteIntPtr(arr, defs.Count * 2 * IntPtr.Size, IntPtr.Zero);
        Marshal.WriteIntPtr(arr, (defs.Count * 2 + 1) * IntPtr.Size, IntPtr.Zero);
        byte[] bytes = Encoding.UTF8.GetBytes(src);
        IntPtr sp = Marshal.AllocHGlobal(bytes.Length); Marshal.Copy(bytes, 0, sp, bytes.Length);
        uint flags = (o0 ? 0x4u : 0u) | (native ? 0x1000u : 0u);   // native: backwards compat, so half (Unity treats it as float) is allowed at global scope
        int hr = compile(sp, (UIntPtr)(uint)bytes.Length, file, arr, IntPtr.Zero, entry, target, flags, 0, out IntPtr code, out IntPtr err);
        string msg = err != IntPtr.Zero ? BlobText(err) : "";
        int warns = 0;
        foreach (var l in msg.Split('\n'))
        {
            if (l.Trim().Length == 0) continue;
            if (l.Contains(": warning ")) { warns++; continue; }
            Console.WriteLine(l.TrimEnd());
        }
        if (hr < 0) { Console.WriteLine("FAIL " + Path.GetFileName(file) + " entry=" + entry + " target=" + target + " (hr=0x" + hr.ToString("X8") + ", " + warns + " warnings)"); return 1; }
        Console.WriteLine("OK   " + Path.GetFileName(file) + " entry=" + entry + " target=" + target + " (" + BlobSize(code) + " bytes, " + warns + " warnings)");
        return 0;
    }
}

// Pp: a small C preprocessor (object/function-like/variadic macros, # and ##, #if expressions, #include) for native mode.
// Output keeps line numbers via #line so fxc errors point at the real file and line. Unknown directives (#pragma, #version...) are dropped.
sealed class Pp
{
    sealed class Macro { public string[] Params; public bool Variadic; public List<string> Body; public bool Func => Params != null; }
    readonly Dictionary<string, Macro> macros = new Dictionary<string, Macro>();
    readonly Func<string, string, string> resolve;
    readonly StringBuilder o = new StringBuilder();
    readonly HashSet<string> once = new HashSet<string>();
    public int Errors;
    int depth;
    public Pp(Func<string, string, string> resolve) { this.resolve = resolve; }
    public void Define(string name, string body) { macros[name] = new Macro { Body = Tokenize(body) }; }

    static bool IsIdStart(char c) => char.IsLetter(c) || c == '_';
    static bool IsId(char c) => char.IsLetterOrDigit(c) || c == '_';
    static List<string> Tokenize(string s)
    {
        var t = new List<string>(); int i = 0;
        while (i < s.Length)
        {
            char c = s[i]; int st = i;
            if (c == ' ' || c == '\t') { while (i < s.Length && (s[i] == ' ' || s[i] == '\t')) i++; t.Add(" "); continue; }
            if (IsIdStart(c)) { while (i < s.Length && IsId(s[i])) i++; }
            else if (char.IsDigit(c) || (c == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1])))
            {
                i++;
                while (i < s.Length && (IsId(s[i]) || s[i] == '.' || ((s[i] == '+' || s[i] == '-') && (s[i - 1] == 'e' || s[i - 1] == 'E') && !(s.Length > st + 1 && (s[st + 1] == 'x' || s[st + 1] == 'X'))))) i++;
            }
            else if (c == '"') { i++; while (i < s.Length && s[i] != '"') { if (s[i] == '\\') i++; i++; } i++; }
            else if (c == '#' && i + 1 < s.Length && s[i + 1] == '#') i += 2;
            else i++;
            if (i > s.Length) i = s.Length;
            t.Add(s.Substring(st, i - st));
        }
        return t;
    }
    static string Join(List<string> t) { var sb = new StringBuilder(); foreach (var x in t) sb.Append(x); return sb.ToString(); }

    void Err(string file, int line, string msg) { Console.Error.WriteLine(file + "(" + line + "): error OFFLINE-PP: " + msg); Errors++; }

    public string Run(string file) { Process(Path.GetFullPath(file)); return o.ToString(); }

    // strip comments, splice lines; returns logical lines with their starting physical line and the physical line count they span
    static List<(string text, int line, int span)> Lines(string src)
    {
        src = src.Replace("\r\n", "\n").Replace('\r', '\n');
        var res = new List<(string, int, int)>(); var sb = new StringBuilder();
        int line = 1, start = 1, span = 0; bool inBlock = false;
        for (int i = 0; i < src.Length; i++)
        {
            char c = src[i];
            if (inBlock)
            {
                if (c == '*' && i + 1 < src.Length && src[i + 1] == '/') { inBlock = false; i++; sb.Append(' '); }
                else if (c == '\n') { line++; span++; }
                continue;
            }
            if (c == '/' && i + 1 < src.Length && src[i + 1] == '*') { inBlock = true; i++; continue; }
            if (c == '/' && i + 1 < src.Length && src[i + 1] == '/') { while (i + 1 < src.Length && src[i + 1] != '\n') i++; continue; }
            if (c == '"') { int j = i + 1; while (j < src.Length && src[j] != '"' && src[j] != '\n') j++; if (j < src.Length && src[j] == '"') { sb.Append(src, i, j - i + 1); i = j; continue; } }
            if (c == '\\' && i + 1 < src.Length && src[i + 1] == '\n') { i++; line++; span++; continue; }
            if (c == '\n') { res.Add((sb.ToString(), start, span + 1)); sb.Clear(); line++; start = line; span = 0; continue; }
            sb.Append(c);
        }
        if (sb.Length > 0) res.Add((sb.ToString(), start, span + 1));
        return res;
    }

    void Process(string full)
    {
        if (++depth > 60) { Err(full, 0, "include depth"); depth--; return; }
        string dir = Path.GetDirectoryName(full), fwd = full.Replace('\\', '/');
        var lines = Lines(File.ReadAllText(full, Encoding.UTF8));
        o.Append("#line 1 \"" + fwd + "\"\n");
        var stack = new Stack<(bool active, bool taken, bool parent)>();
        bool active = true;
        int emitted = 1;   // physical line fxc believes comes next
        int off = 0; string curName = fwd;   // a '#line N "f"' in the source (check-shader.ps1 uses it to point back into the .shader) shifts both
        for (int li = 0; li < lines.Count; li++)
        {
            var (text, ln, span) = lines[li];
            string tr = text.TrimStart();
            if (tr.StartsWith("#"))
            {
                string d = tr.Substring(1).TrimStart(); int e = 0; while (e < d.Length && IsId(d[e])) e++;
                string cmd = d.Substring(0, e), rest = d.Substring(e).Trim();
                switch (cmd)
                {
                    case "if": case "ifdef": case "ifndef":
                    {
                        bool v = false;
                        if (active) v = cmd == "if" ? Eval(rest, full, ln) : (cmd == "ifdef") == macros.ContainsKey(FirstId(rest));
                        stack.Push((active, v, active)); active = active && v; break;
                    }
                    case "elif":
                    {
                        if (stack.Count == 0) { Err(full, ln, "#elif without #if"); break; }
                        var top = stack.Pop();
                        bool v = false;
                        if (top.parent && !top.taken) v = Eval(rest, full, ln);
                        stack.Push((top.active, top.taken || v, top.parent)); active = top.parent && !top.taken && v; break;
                    }
                    case "else":
                    {
                        if (stack.Count == 0) { Err(full, ln, "#else without #if"); break; }
                        var top = stack.Pop(); stack.Push((top.active, true, top.parent)); active = top.parent && !top.taken; break;
                    }
                    case "endif":
                        if (stack.Count == 0) { Err(full, ln, "#endif without #if"); break; }
                        active = stack.Pop().parent; break;
                    case "define": if (active) DoDefine(rest, full, ln); break;
                    case "undef": if (active) macros.Remove(FirstId(rest)); break;
                    case "include":
                        if (active)
                        {
                            string name = null;
                            if (rest.StartsWith("\"") || rest.StartsWith("<")) { char q = rest[0] == '<' ? '>' : '"'; int k = rest.IndexOf(q, 1); if (k > 0) name = rest.Substring(1, k - 1); }
                            else { var ex = Join(Expand(Tokenize(rest), new HashSet<string>())).Trim(); if (ex.Length > 2) name = ex.Substring(1, ex.Length - 2); }
                            string r = name == null ? null : resolve(name, dir);
                            if (r == null) { Err(full, ln, "include not found: " + name); break; }
                            string rf = Path.GetFullPath(r);
                            Process(rf);
                            o.Append("#line " + (ln + span + off) + " \"" + curName + "\"\n"); emitted = ln + span;
                            continue;
                        }
                        break;
                    case "error": if (active) Err(full, ln, "#error " + rest); break;
                    case "line":
                        if (active)
                        {
                            var lm = Regex.Match(rest, "^(\\d+)\\s*(?:\"([^\"]*)\")?");
                            if (lm.Success) { off = int.Parse(lm.Groups[1].Value) - (ln + span); if (lm.Groups[2].Success) curName = lm.Groups[2].Value; o.Append("#line " + lm.Groups[1].Value + " \"" + curName + "\"\n"); emitted = ln + span; continue; }
                        }
                        break;
                    default: break; // pragma, line, version, extension, warning: dropped
                }
                // keep fxc's line counter in step
                for (int k = 0; k < span; k++) o.Append('\n'); emitted = ln + span;
                continue;
            }
            if (!active) { for (int k = 0; k < span; k++) o.Append('\n'); emitted = ln + span; continue; }
            // a macro call may span following lines: pull them in while parentheses are unbalanced inside a possible call
            var toks = Tokenize(text); int extra = 0;
            while (NeedsMore(toks) && li + 1 + extra < lines.Count && !lines[li + 1 + extra].text.TrimStart().StartsWith("#"))
            { extra++; toks.Add(" "); toks.AddRange(Tokenize(lines[li + 1 + extra - 1].text)); span += lines[li + extra].span; }
            li += extra;
            string outText = Join(Expand(toks, new HashSet<string>()));
            o.Append(outText.Replace("\n", " ")).Append('\n');
            for (int k = 1; k < span; k++) o.Append('\n');
            emitted = ln + span;
        }
        if (stack.Count != 0) Err(full, lines.Count, "unterminated #if");
        depth--;
    }

    static string FirstId(string s) { int i = 0; while (i < s.Length && IsId(s[i])) i++; return s.Substring(0, i); }

    // true when the token list ends inside an unclosed '(' that follows a function-like macro name
    bool NeedsMore(List<string> t)
    {
        int depthP = 0; bool pending = false;
        for (int i = 0; i < t.Count; i++)
        {
            string x = t[i];
            if (depthP == 0 && x.Length > 0 && IsIdStart(x[0]) && macros.TryGetValue(x, out var m) && m.Func)
            {
                int j = i + 1; while (j < t.Count && t[j] == " ") j++;
                if (j < t.Count && t[j] == "(") { depthP = 0; int k = j; int dd = 0; for (; k < t.Count; k++) { if (t[k] == "(") dd++; else if (t[k] == ")") { dd--; if (dd == 0) break; } } if (k >= t.Count) return true; i = k; }
            }
        }
        return pending;
    }

    void DoDefine(string rest, string file, int line)
    {
        int i = 0; while (i < rest.Length && IsId(rest[i])) i++;
        string name = rest.Substring(0, i);
        if (name.Length == 0) { Err(file, line, "bad #define"); return; }
        var m = new Macro();
        if (i < rest.Length && rest[i] == '(')
        {
            int close = rest.IndexOf(')', i);
            var ps = rest.Substring(i + 1, close - i - 1).Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            if (ps.Count > 0 && ps[ps.Count - 1] == "...") { m.Variadic = true; ps[ps.Count - 1] = "__VA_ARGS__"; }
            else if (ps.Count > 0 && ps[ps.Count - 1].EndsWith("...")) { m.Variadic = true; ps[ps.Count - 1] = ps[ps.Count - 1].Substring(0, ps[ps.Count - 1].Length - 3); }
            m.Params = ps.ToArray(); i = close + 1;
        }
        m.Body = Tokenize(rest.Substring(i).Trim());
        macros[name] = m;
    }

    List<string> Expand(List<string> t, HashSet<string> hide)
    {
        var r = new List<string>();
        for (int i = 0; i < t.Count; i++)
        {
            string x = t[i];
            if (x.Length == 0 || !IsIdStart(x[0]) || hide.Contains(x) || !macros.TryGetValue(x, out var m)) { r.Add(x); continue; }
            if (!m.Func)
            {
                var h = new HashSet<string>(hide) { x };
                var exp = Subst(m, null, h);
                int le = exp.Count - 1; while (le >= 0 && exp[le] == " ") le--;
                if (le >= 0 && IsIdStart(exp[le][0]) && !h.Contains(exp[le]) && macros.TryGetValue(exp[le], out var lm) && lm.Func)
                {   // the expansion ends in a function-like macro name: its '(' comes from the text after this macro (e.g. #define TEXTURE2D_X TEXTURE2D_ARRAY)
                    int j2 = i + 1; while (j2 < t.Count && t[j2] == " ") j2++;
                    if (j2 < t.Count && t[j2] == "(")
                    {
                        int k2 = j2, d2 = 0; for (; k2 < t.Count; k2++) { if (t[k2] == "(") d2++; else if (t[k2] == ")") { d2--; if (d2 == 0) break; } }
                        if (k2 < t.Count) { var call = new List<string>(exp); call.AddRange(t.Skip(i + 1).Take(k2 - i)); r.AddRange(Expand(call, h)); i = k2; continue; }
                    }
                }
                r.AddRange(Expand(exp, h)); continue;
            }
            int j = i + 1; while (j < t.Count && t[j] == " ") j++;
            if (j >= t.Count || t[j] != "(") { r.Add(x); continue; }
            var args = new List<List<string>>(); var cur = new List<string>(); int dd = 0; int k = j + 1;
            for (; k < t.Count; k++)
            {
                string y = t[k];
                if (y == "(") { dd++; cur.Add(y); }
                else if (y == ")") { if (dd == 0) break; dd--; cur.Add(y); }
                else if (y == "," && dd == 0 && !(m.Variadic && args.Count >= m.Params.Length - 1)) { args.Add(cur); cur = new List<string>(); }
                else cur.Add(y);
            }
            args.Add(cur);
            if (m.Params.Length == 0 && args.Count == 1 && Join(args[0]).Trim().Length == 0) args.Clear();
            while (m.Variadic && args.Count < m.Params.Length) args.Add(new List<string>());
            if (args.Count != m.Params.Length) { Errors++; Console.Error.WriteLine("error OFFLINE-PP: macro " + x + " expects " + m.Params.Length + " args, got " + args.Count); r.Add(x); continue; }
            var h2 = new HashSet<string>(hide) { x };
            r.AddRange(Expand(Subst(m, args, h2), h2));
            i = k;
        }
        return r;
    }

    List<string> Subst(Macro m, List<List<string>> args, HashSet<string> hide)
    {
        var body = m.Body; var r = new List<string>();
        int PIdx(string n) { if (m.Params == null) return -1; for (int q = 0; q < m.Params.Length; q++) if (m.Params[q] == n) return q; return -1; }
        for (int i = 0; i < body.Count; i++)
        {
            string x = body[i];
            if (x == "#" && m.Func)
            {
                int j = i + 1; while (j < body.Count && body[j] == " ") j++;
                int p = j < body.Count ? PIdx(body[j]) : -1;
                if (p >= 0) { r.Add("\"" + Join(args[p]).Trim().Replace("\"", "\\\"") + "\""); i = j; continue; }
            }
            if (x == "##")
            {
                while (r.Count > 0 && r[r.Count - 1] == " ") r.RemoveAt(r.Count - 1);
                int j = i + 1; while (j < body.Count && body[j] == " ") j++;
                if (j >= body.Count) continue;
                string right = body[j]; int p = PIdx(right);
                List<string> rt = p >= 0 ? args[p].Where(z => z != " ").ToList() : new List<string> { right };
                if (rt.Count > 0)
                {
                    if (r.Count > 0) { r[r.Count - 1] = r[r.Count - 1] + rt[0]; r.AddRange(rt.Skip(1)); } else r.AddRange(rt);
                }
                i = j; continue;
            }
            int pi = PIdx(x);
            if (pi >= 0)
            {
                // an argument next to ## is used unexpanded
                int nx = i + 1; while (nx < body.Count && body[nx] == " ") nx++;
                bool paste = nx < body.Count && body[nx] == "##";
                r.AddRange(paste ? args[pi] : Expand(args[pi], hide));
                continue;
            }
            r.Add(x);
        }
        return r;
    }

    // ---- #if expressions ----
    bool Eval(string expr, string file, int line)
    {
        // replace defined(X) / defined X first, then expand macros, then evaluate (unknown identifiers are 0)
        var sb = new StringBuilder(); int i = 0;
        while (i < expr.Length)
        {
            if (IsIdStart(expr[i]))
            {
                int s = i; while (i < expr.Length && IsId(expr[i])) i++;
                string id = expr.Substring(s, i - s);
                if (id == "defined")
                {
                    while (i < expr.Length && expr[i] == ' ') i++;
                    bool par = i < expr.Length && expr[i] == '('; if (par) i++;
                    while (i < expr.Length && expr[i] == ' ') i++;
                    int s2 = i; while (i < expr.Length && IsId(expr[i])) i++;
                    string nm = expr.Substring(s2, i - s2);
                    if (par) { while (i < expr.Length && expr[i] != ')') i++; i++; }
                    sb.Append(macros.ContainsKey(nm) ? " 1 " : " 0 ");
                }
                else sb.Append(id);
            }
            else sb.Append(expr[i++]);
        }
        var ex = Expand(Tokenize(sb.ToString()), new HashSet<string>());
        var p = new ExprParser(ex.Where(z => z != " ").ToList());
        try { return p.Parse() != 0; } catch (Exception e) { Err(file, line, "#if expression '" + expr + "': " + e.Message); return false; }
    }

    sealed class ExprParser
    {
        readonly List<string> t; int p;
        public ExprParser(List<string> t) { this.t = t; }
        string Peek => p < t.Count ? t[p] : "";
        public long Parse() { long v = Ternary(); if (p < t.Count) throw new Exception("unexpected '" + Peek + "'"); return v; }
        long Ternary() { long c = Bin(0); if (Peek == "?") { p++; long a = Ternary(); if (Peek != ":") throw new Exception("expected ':'"); p++; long b = Ternary(); return c != 0 ? a : b; } return c; }
        static readonly string[][] Levels = { new[] { "||" }, new[] { "&&" }, new[] { "|" }, new[] { "^" }, new[] { "&" }, new[] { "==", "!=" }, new[] { "<", ">", "<=", ">=" }, new[] { "<<", ">>" }, new[] { "+", "-" }, new[] { "*", "/", "%" } };
        long Bin(int lv)
        {
            if (lv == Levels.Length) return Unary();
            long l = Bin(lv + 1);
            while (true)
            {
                string op = Op(lv); if (op == null) return l;
                long r = Bin(lv + 1);
                switch (op)
                {
                    case "||": l = (l != 0 || r != 0) ? 1 : 0; break; case "&&": l = (l != 0 && r != 0) ? 1 : 0; break;
                    case "|": l |= r; break; case "^": l ^= r; break; case "&": l &= r; break;
                    case "==": l = l == r ? 1 : 0; break; case "!=": l = l != r ? 1 : 0; break;
                    case "<": l = l < r ? 1 : 0; break; case ">": l = l > r ? 1 : 0; break; case "<=": l = l <= r ? 1 : 0; break; case ">=": l = l >= r ? 1 : 0; break;
                    case "<<": l <<= (int)r; break; case ">>": l >>= (int)r; break;
                    case "+": l += r; break; case "-": l -= r; break; case "*": l *= r; break;
                    case "/": l = r == 0 ? 0 : l / r; break; case "%": l = r == 0 ? 0 : l % r; break;
                }
            }
        }
        string Op(int lv)
        {
            // tokens are single chars for operators; glue neighbouring punctuation into two-char operators
            string a = Peek, two = p + 1 < t.Count ? a + t[p + 1] : a;
            foreach (var o in Levels[lv])
            {
                if (o.Length == 2 && two == o) { p += 2; return o; }
                if (o.Length == 1 && a == o)
                {
                    // don't take '|' of '||', '&' of '&&', '<' of '<=' / '<<', '>' of '>=' / '>>'
                    string nxt = p + 1 < t.Count ? t[p + 1] : "";
                    if ((o == "|" && nxt == "|") || (o == "&" && nxt == "&") || ((o == "<" || o == ">") && (nxt == "=" || nxt == o))) continue;
                    p++; return o;
                }
            }
            return null;
        }
        long Unary()
        {
            string a = Peek;
            if (a == "!") { p++; return Unary() == 0 ? 1 : 0; }
            if (a == "-") { p++; return -Unary(); }
            if (a == "+") { p++; return Unary(); }
            if (a == "~") { p++; return ~Unary(); }
            if (a == "(") { p++; long v = Ternary(); if (Peek != ")") throw new Exception("expected ')'"); p++; return v; }
            if (a.Length == 0) throw new Exception("unexpected end");
            p++;
            if (char.IsDigit(a[0]))
            {
                string n = a.TrimEnd('u', 'U', 'l', 'L');
                if (n.StartsWith("0x") || n.StartsWith("0X")) return Convert.ToInt64(n.Substring(2), 16);
                if (n.Contains(".") || n.Contains("e") || n.Contains("E")) return (long)double.Parse(n.TrimEnd('f', 'F'), System.Globalization.CultureInfo.InvariantCulture);
                return long.Parse(n);
            }
            if (IsIdStart(a[0]))
            {
                if (Peek == "(") { int d = 0; do { if (Peek == "(") d++; else if (Peek == ")") d--; p++; } while (d > 0 && p < t.Count); }
                return 0;
            }
            throw new Exception("unexpected '" + a + "'");
        }
        static bool IsIdStart(char c) => char.IsLetter(c) || c == '_';
    }
}
