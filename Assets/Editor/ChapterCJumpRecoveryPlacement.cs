#if UNITY_EDITOR
using System.IO;
using JumpJumpJumpJump.ChapterC;
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ChapterCJumpRecoveryPlacement
{
    private const string TeamPickupPrefab = "Assets/3.Prefabs/Chapter01/Recovery/TeamJumpRecovery.prefab";

    private static readonly string[] NetworkScenes =
    {
        "Assets/1.Scenes/Network/ChapterC/CC_S01_RiddleDungeon.unity",
        "Assets/1.Scenes/Network/ChapterC/CC_S02_WolfPatrol.unity",
        "Assets/1.Scenes/Network/ChapterC/CC_S03_RisingLava.unity",
        "Assets/1.Scenes/Network/ChapterC/CC_S04_BossChase.unity"
    };

    private static readonly string[] TestScenes =
    {
        "Assets/1.Scenes/Tests/ChapterC/CTest_1.unity",
        "Assets/1.Scenes/Tests/ChapterC/CTest_2.unity",
        "Assets/1.Scenes/Tests/ChapterC/CTest_3.unity",
        "Assets/1.Scenes/Tests/ChapterC/CTest_4.unity"
    };

    private static readonly Vector2[][] Positions =
    {
        new[] { new Vector2(32f, -.68f), new Vector2(64f, -.68f), new Vector2(78f, -.68f), new Vector2(107f, -.68f) },
        new[] { new Vector2(5.2f, 12.9f), new Vector2(5.2f, 28.9f), new Vector2(24.5f, 20.9f), new Vector2(24.5f, 36.9f) },
        new[] { new Vector2(25.5f, 11.45f), new Vector2(4.8f, 18.45f), new Vector2(25.5f, 25.45f), new Vector2(21.2f, 29.7f) },
        new[] { new Vector2(33f, -.68f), new Vector2(50f, -.68f), new Vector2(100f, -.68f), new Vector2(151f, -.68f) }
    };

    [MenuItem("Chapter C/Place Jump Recovery Pickups in C-1 to C-4")]
    public static void PlaceAll()
    {
        string originalScenePath = SceneManager.GetActiveScene().path;
        GameObject teamPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TeamPickupPrefab);
        if (!teamPrefab)
        {
            Debug.LogError($"Missing team recovery prefab: {TeamPickupPrefab}");
            return;
        }

        for (int stage = 0; stage < 4; stage++)
        {
            if (File.Exists(NetworkScenes[stage])) PlaceNetworkPickups(NetworkScenes[stage], stage, teamPrefab);
            if (File.Exists(TestScenes[stage])) PlaceTestPickups(TestScenes[stage], stage, teamPrefab);
        }

        if (!string.IsNullOrEmpty(originalScenePath) && File.Exists(originalScenePath))
            EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);
        AssetDatabase.SaveAssets();
        Debug.Log("Placed functional team recovery pickups in C-1 to C-4 network scenes and local-only recovery pickups in their test scenes.");
    }

    private static void PlaceNetworkPickups(string path, int stage, GameObject prefab)
    {
        Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        RemoveNamedPickups(scene, $"C{stage + 1} Team Jump Recovery ");
        foreach (GameObject pickupObject in GetSceneObjects(scene))
            if (pickupObject && pickupObject.GetComponent<C1JumpRefillPickup>()) Object.DestroyImmediate(pickupObject);

        for (int i = 0; i < Positions[stage].Length; i++)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            instance.name = $"C{stage + 1} Team Jump Recovery {i + 1}";
            instance.transform.position = Positions[stage][i];
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void PlaceTestPickups(string path, int stage, GameObject prefab)
    {
        Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        RemoveNamedPickups(scene, $"C{stage + 1} Team Jump Recovery ");

        int pickupIndex = 0;
        foreach (GameObject pickupObject in GetSceneObjects(scene))
        {
            if (!pickupObject) continue;
            C1JumpRefillPickup legacyPickup = pickupObject.GetComponent<C1JumpRefillPickup>();
            bool isTestPickup = pickupObject.name.StartsWith($"C{stage + 1} Test Jump Recovery");
            if (!legacyPickup && !isTestPickup) continue;

            CChapterTestJumpRecoveryPickup[] localPickups = pickupObject.GetComponents<CChapterTestJumpRecoveryPickup>();
            if (localPickups.Length == 0) pickupObject.AddComponent<CChapterTestJumpRecoveryPickup>();
            else for (int i = 1; i < localPickups.Length; i++) Object.DestroyImmediate(localPickups[i]);
            if (legacyPickup) Object.DestroyImmediate(legacyPickup);
            if (stage < 3) pickupObject.name = $"C{stage + 1} Test Jump Recovery {++pickupIndex}";
        }

        if (stage == 3)
        {
            RemoveNamedPickups(scene, "C4 Test Jump Recovery ");

            for (int i = 0; i < Positions[stage].Length; i++)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                instance.name = $"C4 Test Jump Recovery {i + 1}";
                instance.transform.position = Positions[stage][i];
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                Object.DestroyImmediate(instance.GetComponent<JumpPermissionPickup>());
                Object.DestroyImmediate(instance.GetComponent<NetworkObject>());
                instance.AddComponent<CChapterTestJumpRecoveryPickup>();
            }
        }

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                int missingCount = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(child.gameObject);
                if (missingCount > 0) GameObjectUtility.RemoveMonoBehavioursWithMissingScript(child.gameObject);
            }
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static GameObject[] GetSceneObjects(Scene scene)
    {
        var objects = new System.Collections.Generic.List<GameObject>();
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true)) objects.Add(child.gameObject);
        return objects.ToArray();
    }

    private static void RemoveNamedPickups(Scene scene, string namePrefix)
    {
        foreach (GameObject gameObject in GetSceneObjects(scene))
            if (gameObject && gameObject.name.StartsWith(namePrefix)) Object.DestroyImmediate(gameObject);
    }
}
#endif
