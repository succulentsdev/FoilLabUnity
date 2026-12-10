using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace FoilLab.Tests
{
    /// <summary>Every Data/Baked/boat/class-*.bytes must be in the scene's ClassBoatView.bakes; a class without its bake is "Bare" and
    /// BoatDebugView draws its flat yellow stand-in sails instead of the class's real rig.</summary>
    public class ClassBoatBakesWiredTests
    {
        [Test]
        public void AllClassBakesAreInTheScene()
        {
            string dir = Path.Combine(Application.dataPath, "FoilLab/Data/Baked/boat");
            string scene = File.ReadAllText(Path.Combine(Application.dataPath, "FoilLab/Scenes/FoilLab.unity"));
            int n = 0;
            foreach (var meta in Directory.GetFiles(dir, "class-*.bytes.meta"))
            {
                var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(meta), "guid: ([0-9a-f]{32})");
                Assert.IsTrue(m.Success, meta);
                StringAssert.Contains("guid: " + m.Groups[1].Value, scene, Path.GetFileName(meta) + " is missing from ClassBoatView.bakes in FoilLab.unity");
                n++;
            }
            Assert.GreaterOrEqual(n, 15);
        }
    }
}
