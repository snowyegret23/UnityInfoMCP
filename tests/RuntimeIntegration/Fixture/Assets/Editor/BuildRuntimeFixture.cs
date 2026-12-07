using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;

public static class BuildRuntimeFixture
{
    public static void Mono() => Build(ScriptingImplementation.Mono2x);
    public static void Il2Cpp() => Build(ScriptingImplementation.IL2CPP);

    private static void Build(ScriptingImplementation backend)
    {
        const string scene = "Assets/RuntimeFixture.unity";
        var output = Environment.GetEnvironmentVariable("UNITY_INFO_FIXTURE_EXE");
        if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output) ||
            !output.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw new BuildFailedException("Set UNITY_INFO_FIXTURE_EXE to an absolute Windows .exe path.");

        var newScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        if (!EditorSceneManager.SaveScene(newScene, scene))
            throw new BuildFailedException("Could not save the fixture scene.");
        PlayerSettings.productName = "UnityInfoRuntimeFixture";
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, backend);
        PlayerSettings.runInBackground = true;
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { scene }, locationPathName = output,
            target = BuildTarget.StandaloneWindows64, options = BuildOptions.None,
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new BuildFailedException(report.summary.result.ToString());
    }
}
