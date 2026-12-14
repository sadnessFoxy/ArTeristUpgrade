using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class DemoAndroidBuild
{
    [MenuItem("AR Tetris/Build Demo APK")]
    public static void Build()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new BuildFailedException("Switch the active build target to Android first.");

        VerifyRiskModel();
        string output = Path.GetFullPath("Builds/Android/ARTetris-Demo.apk");
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        bool wasBundle = EditorUserBuildSettings.buildAppBundle;
        string originalId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
        string originalName = PlayerSettings.productName;
        try
        {
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.artetris.game.demo");
            PlayerSettings.productName = "ARTetris Demo";
            EditorUserBuildSettings.buildAppBundle = false;
            string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            BuildReport result = BuildPipeline.BuildPlayer(scenes, output, BuildTarget.Android, BuildOptions.None);
            if (result.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Demo APK build failed: " + result.summary.result);
            Debug.Log("Demo APK: " + output);
        }
        finally
        {
            EditorUserBuildSettings.buildAppBundle = wasBundle;
            PlayerSettings.productName = originalName;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, originalId);
        }
    }

    [MenuItem("AR Tetris/Verify Board Risk Model")]
    public static void VerifyRiskModel()
    {
        BoardRiskModel model = BoardRiskModel.Load();
        if (model == null)
            throw new BuildFailedException("The demo's trained model could not be loaded.");

        var board = Enumerable.Range(0, 10).Select(_ => new Column()).ToArray();
        float lowRisk = model.Predict(board);
        var cell = new GameObject("Board risk check cell") { hideFlags = HideFlags.HideAndDontSave };
        float highRisk;
        try
        {
            // A tower of 12 rows under the place where shapes spawn: nearly lost in the game.
            for (int x = 3; x <= 6; x++)
                for (int y = 0; y < 12; y++)
                    board[x].row[y] = cell.transform;
            highRisk = model.Predict(board);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(cell);
        }

        if (!(lowRisk >= 0f && lowRisk < .1f && highRisk > .5f && highRisk <= 1f))
            throw new BuildFailedException($"Unexpected model output: empty={lowRisk:F4}, stacked={highRisk:F4}.");
        Debug.Log($"Board risk model validated in Unity: empty={lowRisk:P1}, stacked={highRisk:P1}.");
    }
}
