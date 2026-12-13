using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildScript
{
    private const string OutputDirectory = "D:/programming/RussoBaltTheRoad/Builds";
    private const string ExecutableName = "RussoBaltTheRoad.exe";

    [MenuItem("RussoBalt/Build Windows Release")]
    public static void BuildWindows()
    {
        string outputPath = Path.Combine(OutputDirectory, ExecutableName);
        Directory.CreateDirectory(OutputDirectory);
        // Keep the cockpit layout fix in every shipped build, even if the prefab is rebuilt.
        VehicleCockpitFixup.FixCockpitLayout();

        string[] scenes = EditorBuildSettings.scenes
            .Where(scene => scene.enabled)
            .Select(scene => scene.path)
            .ToArray();
        if (scenes.Length == 0)
        {
            Debug.LogError("BuildScript: no enabled scenes in EditorBuildSettings.");
            EditorApplication.Exit(1);
            return;
        }

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = outputPath,
            target = BuildTarget.StandaloneWindows64,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;
        Debug.Log($"BuildScript: {summary.result} -> {outputPath} " +
                  $"({summary.totalSize / (1024f * 1024f):F1} MB, {summary.totalErrors} errors, {summary.totalWarnings} warnings)");
        EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
