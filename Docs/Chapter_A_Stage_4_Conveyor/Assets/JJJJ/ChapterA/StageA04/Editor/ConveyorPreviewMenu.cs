using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JJJJ.ChapterA.StageA04
{
    internal static class ConveyorPreviewMenu
    {
        private const string ScenePath = "Assets/JJJJ/ChapterA/StageA04/CA_S04_ConveyorPreview.unity";

        [MenuItem("Tools/JJJJ/Chapter A/Open A-4 Conveyor Preview")]
        private static void Open()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                return;
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Camera camera = new GameObject("Preview Camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(31,49,46,255);
            var root = new GameObject("A-4 Conveyor Preview");
            root.AddComponent<ConveyorStagePreview>();
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save " + ScenePath);
            Selection.activeGameObject = root;
        }
    }
}
