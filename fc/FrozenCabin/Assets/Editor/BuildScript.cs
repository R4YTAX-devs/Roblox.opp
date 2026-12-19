using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class BuildScript
{
    public static void BuildAndroid()
    {
        Directory.CreateDirectory("Assets/Scenes");
        Directory.CreateDirectory("build/Android");

        // empty scene: the Game script builds the whole world at runtime
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/Main.unity");
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/Main.unity", true) };

        SetupGraphics();

        PlayerSettings.companyName = "Rays";
        PlayerSettings.productName = "Frozen Cabin";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.rays.frozencabin");
        PlayerSettings.bundleVersion = "0.1";
        PlayerSettings.Android.bundleVersionCode = 1;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.colorSpace = ColorSpace.Gamma;
        EditorUserBuildSettings.buildAppBundle = false;
        EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;

        var opts = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/Main.unity" },
            locationPathName = "build/Android/FrozenCabin.apk",
            target = BuildTarget.Android,
            options = BuildOptions.None
        };
        var report = BuildPipeline.BuildPlayer(opts);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            EditorApplication.Exit(1);
    }

    static void SetupGraphics()
    {
        var gs = AssetDatabase.LoadAssetAtPath<GraphicsSettings>("ProjectSettings/GraphicsSettings.asset");
        if (gs == null) return;
        var so = new SerializedObject(gs);

        var arr = so.FindProperty("m_AlwaysIncludedShaders");
        string[] names = { "Standard", "Legacy Shaders/Particles/Additive", "Sprites/Default" };
        foreach (var n in names)
        {
            var sh = Shader.Find(n);
            if (sh == null) continue;
            arr.arraySize++;
            arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = sh;
        }

        var fogStrip = so.FindProperty("m_FogStripping");
        if (fogStrip != null) fogStrip.intValue = 1;
        foreach (var k in new[] { "m_FogKeepLinear", "m_FogKeepExp", "m_FogKeepExp2" })
        {
            var p = so.FindProperty(k);
            if (p != null) p.boolValue = true;
        }
        var inst = so.FindProperty("m_InstancingStripping");
        if (inst != null) inst.intValue = 2;

        so.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
    }
}
