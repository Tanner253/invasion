using UnityEditor;
using UnityEngine;

namespace Horde.EditorTools
{
    // The bench player (Bench.cs): a Windows build run headless with -bench or -auto.
    //   Unity.exe -batchmode -nographics -quit -projectPath . -executeMethod Horde.EditorTools.BenchBuild.Build
    // writes Builds/Bench/HORDE.exe.
    public static class BenchBuild
    {
        [MenuItem("Horde/Build Bench Player")]
        public static void Build()
        {
            var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Main.unity" },
                locationPathName = "Builds/Bench/HORDE.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            Debug.Log("[Bench build] " + r.summary.result + " " + r.summary.totalTime);
            if (Application.isBatchMode) EditorApplication.Exit(r.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
        }
    }
}
