// WaterShaderCompileTests.cs — WaterRealistic.shader and CrestFoam.shader compile (vertex + fragment, every pass, D3D11) with
// no errors. ShaderHasError alone only sees the import parse; CompileVariant runs the real compiler, so an HLSL mistake in
// the fragment stage fails here in batch mode instead of turning the ocean magenta at runtime.
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

namespace FoilLab.Tests
{
    public class WaterShaderCompileTests
    {
        [TestCase("Assets/FoilLab/Shaders/WaterRealistic.shader")]
        [TestCase("Assets/FoilLab/Shaders/CrestFoam.shader")]
        public void Compiles(string path)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            Assert.NotNull(shader, path);
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader),
                string.Join("\n", ShaderUtil.GetShaderMessages(shader).Select(m => m.message + " @" + m.line)));
            var data = ShaderUtil.GetShaderData(shader);
            int compiled = 0;
            for (int s = 0; s < data.SubshaderCount; s++)
            {
                var sub = data.GetSubshader(s);
                for (int p = 0; p < sub.PassCount; p++)
                {
                    var pass = sub.GetPass(p);
                    foreach (var stage in new[] { ShaderType.Vertex, ShaderType.Fragment })
                    {
                        if (stage == ShaderType.Vertex && !pass.HasShaderStage(ShaderType.Vertex)) continue;
                        if (stage == ShaderType.Fragment && !pass.HasShaderStage(ShaderType.Fragment)) continue;
                        var r = pass.CompileVariant(stage, new string[0], ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64);
                        var errs = r.Messages.Where(m => m.severity == ShaderCompilerMessageSeverity.Error).ToArray();
                        Assert.IsTrue(r.Success && errs.Length == 0, $"{path} pass {pass.Name} {stage}:\n" +
                            string.Join("\n", errs.Select(m => m.message + " @" + m.file + ":" + m.line)));
                        compiled++;
                    }
                }
            }
            Assert.That(compiled, Is.GreaterThan(0), "no stage compiled");
        }
    }
}
