// HlslCheck: inlines #include "..." recursively, then compiles with D3DCompiler_47 (P/Invoke via function pointers).
// Usage: HlslCheck <file> -entry main -target cs_5_0 -root <projectRoot> -d3d <D3DCompiler_47.dll> [-D A=1 ...] [-prelude f] [-stubs dir] [-O0]
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

static class P
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int D3DCompileFn(IntPtr src, UIntPtr size, string name, IntPtr defs, IntPtr inc, string entry, string target, uint f1, uint f2, out IntPtr code, out IntPtr err);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr GetPtrFn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate UIntPtr GetSizeFn(IntPtr self);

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

    static string Resolve(string inc, string fromDir)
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
                default: file = a[i]; break;
            }
        }
        if (file == null || d3d == null || root == null) { Console.Error.WriteLine("usage: HlslCheck <file> -root R -d3d DLL ..."); return 2; }
        if (stubs == null) stubs = Path.Combine(AppContext.BaseDirectory, "stubs");
        foreach (var d in new[] { "Assets/FoilLab/Shaders/Include", "Assets/FoilLab/Shaders", "Assets/FoilLab/Resources" })
            searchDirs.Add(Path.Combine(root, d));

        var sb = new StringBuilder();
        if (prelude != null) Inline(prelude, sb);
        Inline(file, sb);
        if (Environment.ExitCode != 0) return 1;
        string src = sb.ToString();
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
        uint flags = o0 ? 0x4u : 0u;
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
