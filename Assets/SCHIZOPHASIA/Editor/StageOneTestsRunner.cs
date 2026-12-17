using System;
using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Schizophasia.Editor
{
    internal sealed class StageOneTestsRunner : ICallbacks
    {
        private const string Report = "Library/SCHIZOPHASIA-Stage1-EditMode.xml";
        private static TestRunnerApi runner;
        private static StageOneTestsRunner callback;

        [MenuItem("SCHIZOPHASIA/Автотесты (Edit Mode)")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || runner != null)
                throw new InvalidOperationException("Останови Play Mode и дождись завершения текущего запуска.");
            runner = ScriptableObject.CreateInstance<TestRunnerApi>();
            callback = new StageOneTestsRunner();
            runner.RegisterCallbacks(callback);
            runner.Execute(new ExecutionSettings(new Filter
            {
                testMode = TestMode.EditMode,
                assemblyNames = new[] { "SCHIZOPHASIA.EditMode.Tests" }
            }) { runSynchronously = true });
        }

        public void RunStarted(ITestAdaptor testsToRun) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }

        public void RunFinished(ITestResultAdaptor result)
        {
            File.WriteAllText(Report, result.ToXml().OuterXml);
            runner.UnregisterCallbacks(callback);
            UnityEngine.Object.DestroyImmediate(runner);
            runner = null;
            callback = null;
        }
    }
}
