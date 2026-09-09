using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class WebGLBuild
{
    // WebGL output files are named after the build folder, so this must stay "meal" to match the published asset names.
    const string OutputLeaf = "meal";

    [MenuItem("Flying Gorilla/Build WebGL")]
    public static void BuildFromMenu()
    {
        Build(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Builds", "WebGL", OutputLeaf));
    }

    // Invoked headlessly: -executeMethod WebGLBuild.BuildFromCommandLine -buildOutput <dir>
    public static void BuildFromCommandLine()
    {
        var args = Environment.GetCommandLineArgs();
        var index = Array.IndexOf(args, "-buildOutput");
        if (index < 0 || index + 1 >= args.Length)
        {
            Fail("Missing -buildOutput <dir>");
            return;
        }

        Build(args[index + 1]);
    }

    static void Build(string output)
    {
        if (Path.GetFileName(output.TrimEnd(Path.DirectorySeparatorChar)) != OutputLeaf)
        {
            Fail($"Build output must end in a folder named '{OutputLeaf}' so asset filenames stay stable; got '{output}'.");
            return;
        }

        var scenes = EditorBuildSettings.scenes
            .Where(scene => scene.enabled)
            .Select(scene => scene.path)
            .ToArray();

        if (scenes.Length == 0)
        {
            Fail("No enabled scenes in Build Settings.");
            return;
        }

        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = false;

        Directory.CreateDirectory(output);

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = output,
            target = BuildTarget.WebGL,
            targetGroup = BuildTargetGroup.WebGL,
            options = BuildOptions.None,
        });

        var summary = report.summary;
        if (summary.result != BuildResult.Succeeded)
        {
            Fail($"WebGL build {summary.result}: {summary.totalErrors} error(s).");
            return;
        }

        Debug.Log($"WebGL build succeeded in {summary.totalTime}: {output}");
        if (Application.isBatchMode)
        {
            EditorApplication.Exit(0);
        }
    }

    static void Fail(string message)
    {
        Debug.LogError(message);
        if (Application.isBatchMode)
        {
            EditorApplication.Exit(1);
        }
    }
}
