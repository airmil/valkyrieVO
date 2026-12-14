using UnityEditor;
using System.IO;
using System.Collections;
using UnityEngine;
using System.Collections.Generic;

class PerformBuild
{
    private static string BUILD_LOCATION = "+buildlocation";

    static string GetBuildLocation(BuildTarget buildTarget)
    {
        string[] args = System.Environment.GetCommandLineArgs();
        int indexOfBuildLocation = System.Array.IndexOf(args, BUILD_LOCATION);
        if (indexOfBuildLocation >= 0)
        {
            indexOfBuildLocation++;
            Debug.Log(string.Format("Build Location for {0} set to {1}", buildTarget.ToString(), args[indexOfBuildLocation]));
            return args[indexOfBuildLocation];
        }
        else
        {
            Debug.Log(string.Format("Build Location for {0} not set. Defaulting to {1}", buildTarget.ToString(),
                                    EditorUserBuildSettings.GetBuildLocation(buildTarget)));
            return EditorUserBuildSettings.GetBuildLocation(buildTarget);
        }
    }

    static string[] GetBuildScenes()
    {
        List<string> names = new List<string>();

        foreach (EditorBuildSettingsScene e in EditorBuildSettings.scenes)
        {
            if (e == null)
                continue;

            if (e.enabled)
                names.Add(e.path);
        }
        return names.ToArray();
    }

    static void CommandLineBuildIOS()
    {
        string[] scenes = GetBuildScenes();
        string path = GetBuildLocation(BuildTarget.iOS);
        if (scenes.Length == 0 || string.IsNullOrEmpty(path))
            throw new System.InvalidOperationException("iOS requires enabled scenes and an Xcode output path.");

        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.iOS, "com.airmil.valkyrievo");
        string originalVersion = PlayerSettings.bundleVersion;
        string originalProductName = PlayerSettings.productName;
        var version = System.Text.RegularExpressions.Regex.Match(originalVersion,
            @"^([0-9]+(?:\.[0-9]+)*)(?:-(?:beta|major))?\z");
        if (!version.Success || version.Groups[1].Length > 18)
            throw new System.InvalidOperationException("Invalid iOS bundle version: " + originalVersion);

        try
        {
            PlayerSettings.bundleVersion = version.Groups[1].Value;
            PlayerSettings.productName = "valkyrievo";
            var report = BuildPipeline.BuildPlayer(scenes, path, BuildTarget.iOS, BuildOptions.None);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new System.InvalidOperationException("The iOS Xcode project export failed.");
        }
        finally
        {
            PlayerSettings.bundleVersion = originalVersion;
            PlayerSettings.productName = originalProductName;
        }
    }

    [UnityEditor.MenuItem("Perform Build/Android Command Line Build")]
    static void CommandLineBuildAndroid()
    {
        Debug.Log("Command line build android version\n------------------\n------------------");

        string[] scenes = GetBuildScenes();
        string path = GetBuildLocation(BuildTarget.Android);
        if (scenes == null || scenes.Length == 0 || path == null)
            return;

        Debug.Log(string.Format("Path: \"{0}\"", path));
        for (int i = 0; i < scenes.Length; ++i)
        {
            Debug.Log(string.Format("Scene[{0}]: \"{1}\"", i, scenes[i]));
        }

        Debug.Log(string.Format("Creating Directory \"{0}\" if it does not exist", path));
        (new FileInfo(path)).Directory.Create();

        Debug.Log(string.Format("Switching Build Target to {0}", "Android"));
        if (!Application.isBatchMode)
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

        // automatically set build system to internal, as gradle is not working (see #882)
        //EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Internal;

        Debug.Log("Starting Android Build!");
        UnityEditor.Build.Reporting.BuildReport report;
        string originalProductName = PlayerSettings.productName;
        try
        {
            PlayerSettings.productName = "ValkyrieVO";
            report = BuildPipeline.BuildPlayer(scenes, path, BuildTarget.Android, BuildOptions.None);
        }
        finally
        {
            PlayerSettings.productName = originalProductName;
        }
        UnityEditor.Build.Reporting.BuildSummary summary = report.summary;

        if (summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
        {
            Debug.Log("Build succeeded: " + summary.totalSize + " bytes");
        }

        if (summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
        {
            Debug.Log("Build failed");
            EditorApplication.Exit(1);
        }
    }
}