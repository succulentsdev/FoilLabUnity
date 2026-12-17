// NUnitLite.cs — runs [Test] / [TestCase] methods of pure-C# test classes without Unity (run-tests.ps1 builds it together with
// the test files against Unity's nunit.framework.dll). No fixtures, SetUp or async: enough for math tests that touch no UnityEngine.
using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

static class NUnitLite
{
    static int Main(string[] args)
    {
        int pass = 0, fail = 0;
        string filter = args.Length > 0 ? args[0] : null;
        foreach (var type in Assembly.GetExecutingAssembly().GetTypes().Where(t => t.IsClass && !t.IsAbstract && t != typeof(NUnitLite)))
        {
            var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => m.GetCustomAttributes(typeof(TestAttribute), false).Length > 0 || m.GetCustomAttributes(typeof(TestCaseAttribute), false).Length > 0).ToArray();
            if (methods.Length == 0) continue;
            object fixture = Activator.CreateInstance(type);
            foreach (var m in methods)
            {
                if (filter != null && !(type.Name + "." + m.Name).Contains(filter)) continue;
                var cases = m.GetCustomAttributes(typeof(TestCaseAttribute), false).Cast<TestCaseAttribute>().Select(c => c.Arguments).ToList();
                if (cases.Count == 0) cases.Add(new object[0]);
                foreach (var c in cases)
                {
                    string name = type.Name + "." + m.Name + (c.Length > 0 ? "(" + string.Join(", ", c) + ")" : "");
                    var sw = Stopwatch.StartNew();
                    try
                    {
                        var ps = m.GetParameters();
                        var a = c.Select((v, i) => Convert.ChangeType(v, ps[i].ParameterType)).ToArray();
                        m.Invoke(fixture, a);
                        Console.WriteLine("PASS  " + name + "  (" + sw.Elapsed.TotalSeconds.ToString("0.0") + " s)"); pass++;
                    }
                    catch (TargetInvocationException e)
                    {
                        Console.WriteLine("FAIL  " + name + ": " + e.InnerException.Message.Trim()); fail++;
                    }
                }
            }
        }
        Console.WriteLine(pass + " passed, " + fail + " failed");
        return fail == 0 ? 0 : 1;
    }
}
