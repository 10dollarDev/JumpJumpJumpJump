using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace JumpJumpJumpJump.Parcel.Editor
{
    internal static class ParcelTestMenu
    {
        private const string TestRoom = "Assets/1.Scenes/Network/Parcel/CA_Parcel_TestRoom.unity";

        [MenuItem("Tools/JJJJ/Parcel/Open Test Room")]
        private static void OpenTestRoom()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(TestRoom);
        }

        [MenuItem("Tools/JJJJ/Parcel/Build Windows Direct-IP Test")]
        private static void BuildTestPlayer()
        {
            string destination = EditorUtility.SaveFilePanel(
                "Save Parcel Test Player", ProjectDirectory(), "ParcelTest", "exe");
            if (string.IsNullOrEmpty(destination)) return;

            BuildReport result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[]
                {
                    TestRoom, "Assets/1.Scenes/Network/02_StageSelect.unity",
                    "Assets/1.Scenes/Network/Parcel/CA_S01_Parcel.unity"
                },
                locationPathName = destination,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
                extraScriptingDefines = new[] { "JJJJ_DIRECT_TEST" }
            });
            if (result.summary.result == BuildResult.Succeeded)
                EditorUtility.RevealInFinder(result.summary.outputPath);
            else
                Debug.LogError($"Parcel test player build ended with {result.summary.result}.");
        }

        private static string ProjectDirectory() => Path.GetDirectoryName(Application.dataPath);
    }
}

