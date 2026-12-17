// TEMPORARY (sun unification check, delete after): runs the weather / sky EditMode fixtures in the open editor.
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace FoilLab.Tests
{
    public static class TmpSkyTests
    {
        [MenuItem("FoilLab/Tmp/Run sky EditMode tests")]
        public static void Run()
        {
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(new Cb());
            api.Execute(new ExecutionSettings(new Filter { testMode = TestMode.EditMode, groupNames = new[] { "SimWeatherTests", "SkyWeatherControllerTests" } }));
        }
        sealed class Cb : ICallbacks
        {
            public void RunStarted(ITestAdaptor t) { }
            public void RunFinished(ITestResultAdaptor r) => Debug.Log($"TmpSkyTests: {r.TestStatus} pass {r.PassCount} fail {r.FailCount}");
            public void TestStarted(ITestAdaptor t) { }
            public void TestFinished(ITestResultAdaptor r) { if (!r.HasChildren && r.TestStatus == TestStatus.Failed) Debug.Log("TmpSkyTests FAIL " + r.Name + ": " + r.Message.Replace("\n", " | ")); }
        }
    }
}
