using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Terraforge.Editor
{
    /// <summary>
    /// T2.2: builds a development macOS/Windows Standalone player of Scenes/Terraforge.unity into Builds/Bench/ (git-ignored).
    /// PlayerSettings are not modified. Run: Tools/bench.sh
    /// </summary>
    public static class BenchmarkBuild
    {
        public const string OutDir = "Builds/Bench";

        public static string PlayerPath(BuildTarget t) => t == BuildTarget.StandaloneWindows64
            ? Path.Combine(OutDir, "Terraforge.exe")
            : Path.Combine(OutDir, "Terraforge.app");

        [MenuItem("TERRAFORGE/Build Benchmark Player")]
        public static void BuildMenu() => Build();

        public static void BuildFromCommandLine()
        {
            int code;
            try { code = Build() ? 0 : 1; }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        static bool Build()
        {
            BuildTarget target = Application.platform == RuntimePlatform.WindowsEditor ? BuildTarget.StandaloneWindows64 : BuildTarget.StandaloneOSX;
            Directory.CreateDirectory(OutDir);
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { SceneBuilder.ScenePath },
                locationPathName = PlayerPath(target),
                target = target,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.Development,
            };
            BuildReport r = BuildPipeline.BuildPlayer(opts);
            Debug.Log($"TERRAFORGE bench build: {r.summary.result}, {r.summary.totalErrors} errors, {r.summary.totalSize / 1048576.0:F1} MB, {r.summary.totalTime.TotalSeconds:F0} s → {opts.locationPathName}");
            return r.summary.result == BuildResult.Succeeded;
        }
    }
}
