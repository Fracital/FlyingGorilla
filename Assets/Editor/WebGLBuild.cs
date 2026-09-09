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

    const string TemplateName = "FlyingGorillaPWA";

    // Drives the page <title> and the PWA manifest name/short_name via the template's PRODUCT_NAME macro.
    const string ProductName = "Flying Gorilla";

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

        // A stale/corrupt webGLTemplate makes Unity silently fall back to its stock template,
        // which ships the default index.html and Unity-logo manifest instead of the PWA one.
        if (!Directory.Exists(Path.Combine("Assets", "WebGLTemplates", TemplateName)))
        {
            Fail($"WebGL template folder Assets/WebGLTemplates/{TemplateName} is missing.");
            return;
        }

        PlayerSettings.WebGL.template = "PROJECT:" + TemplateName;
        if (PlayerSettings.WebGL.template != "PROJECT:" + TemplateName)
        {
            Fail($"Could not select WebGL template '{TemplateName}'; got '{PlayerSettings.WebGL.template}'.");
            return;
        }

        Debug.Log($"WebGL template: {PlayerSettings.WebGL.template}");

        // A build profile can override this, which is how the title regressed to "FlyingGorilla".
        PlayerSettings.productName = ProductName;
        if (PlayerSettings.productName != ProductName)
        {
            Fail($"Could not set product name to '{ProductName}'; got '{PlayerSettings.productName}'.");
            return;
        }

        Debug.Log($"WebGL product name: {PlayerSettings.productName}");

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
