using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Batch-mode entry points: create the scene, build for Windows and WebGL.
public static class Build
{
    const string Scene = "Assets/RecallLab/Scenes/Main.unity";

    [MenuItem("Recall Lab/Set up scene")]
    public static void Setup()
    {
        Directory.CreateDirectory("Assets/RecallLab/Scenes");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" }.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.05f, 0.03f, 0.09f);
        EditorSceneManager.SaveScene(scene, Scene);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
        PlayerSettings.companyName = "Yusuf Bektas";
        PlayerSettings.productName = "Recall Lab";
        PlayerSettings.defaultScreenWidth = 1920;
        PlayerSettings.defaultScreenHeight = 1080;
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.runInBackground = true;
        AssetDatabase.SaveAssets();
        Debug.Log("[Build] scene ready");
    }

    static string Arg(string name, string fallback)
    {
        var a = System.Environment.GetCommandLineArgs();
        int i = System.Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
    }

    public static void Windows()
    {
        if (!File.Exists(Scene)) Setup();
        var r = BuildPipeline.BuildPlayer(new[] { Scene }, Arg("-buildOut", "Builds/Win/RecallLab.exe"), BuildTarget.StandaloneWindows64, BuildOptions.None);
        Debug.Log($"[Build] Windows {r.summary.result} errors={r.summary.totalErrors}");
        if (Application.isBatchMode) EditorApplication.Exit(r.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
    }

    public static void WebGL()
    {
        if (!File.Exists(Scene)) Setup();
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.FullWithoutStacktrace;
        PlayerSettings.WebGL.nameFilesAsHashes = false;
        PlayerSettings.WebGL.template = "PROJECT:RecallLab";   // full-window page, 16:9 letterbox, loading bar
        PlayerSettings.WebGL.dataCaching = true;
        var r = BuildPipeline.BuildPlayer(new[] { Scene }, Arg("-buildOut", "Builds/Web"), BuildTarget.WebGL, BuildOptions.None);
        Debug.Log($"[Build] WebGL {r.summary.result} errors={r.summary.totalErrors} size={r.summary.totalSize / (1024 * 1024)}MB");
        if (Application.isBatchMode) EditorApplication.Exit(r.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
    }
}
