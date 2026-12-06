#if UNITY_EDITOR
using System.IO;
using System.Linq;
using JumpJumpJumpJump.ChapterC;
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class ChapterCTestSceneBuilder
{
    private const string Folder = "Assets/1.Scenes/Tests/ChapterC";
    private static readonly string[] SourceScenes =
    {
        "Assets/1.Scenes/Network/ChapterC/CC_S01_RiddleDungeon.unity",
        "Assets/1.Scenes/Network/ChapterC/CC_S02_WolfPatrol.unity",
        "Assets/1.Scenes/Network/ChapterC/CC_S03_RisingLava.unity",
        "Assets/1.Scenes/Network/ChapterC/CC_S04_BossChase.unity"
    };

    static ChapterCTestSceneBuilder()
    {
        EditorApplication.delayCall += BuildMissingScenes;
    }

    [MenuItem("Chapter C/Build Solo Test Scenes")]
    public static void BuildMissingScenes()
    {
        string[] targets = { "CTest_1", "CTest_2", "CTest_3", "CTest_4" };
        if (targets.All(target => File.Exists($"{Folder}/{target}.unity"))) return;
        if (!AssetDatabase.IsValidFolder("Assets/1.Scenes/Tests"))
            AssetDatabase.CreateFolder("Assets/1.Scenes", "Tests");
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets/1.Scenes/Tests", "ChapterC");

        for (int i = 0; i < targets.Length; i++)
        {
            string destination = $"{Folder}/{targets[i]}.unity";
            if (File.Exists(destination)) continue;
            Scene scene = EditorSceneManager.OpenScene(SourceScenes[i], OpenSceneMode.Single);
            SetupSoloScene(scene, i + 1);
            EditorSceneManager.SaveScene(scene, destination);
        }

        var settings = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        foreach (string target in targets)
        {
            string path = $"{Folder}/{target}.unity";
            if (!settings.Exists(item => item.path == path)) settings.Add(new EditorBuildSettingsScene(path, true));
        }
        EditorBuildSettings.scenes = settings.ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("Chapter C solo test scenes created: CTest_1 through CTest_4.");
    }

    [MenuItem("Chapter C/Repair Solo Test Scenes")]
    public static void RepairSoloTestScenes()
    {
        for (int i = 1; i <= 4; i++)
        {
            string path = $"{Folder}/CTest_{i}.unity";
            if (!File.Exists(path)) continue;
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            RemoveNetworkPlayerAndCameraFollow();
            GameObject player = SetupSoloRunner(scene, i, GetSpawn(i));
            SetupSoloCamera(scene, player.transform, i);
            SetupSoloPlayerVisual(player);
            if (i == 1 && !Object.FindFirstObjectByType<DungeonNpcGuide>())
                GameObject.Find("C1_Stage_Flow")?.AddComponent<DungeonNpcGuide>();
            EditorSceneManager.SaveScene(scene);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Solo test scenes now use local PlayerTestMove and PlayerTestJump controllers with four jump permissions.");
    }

    [MenuItem("Chapter C/Rebuild C-1 Layout From Sketch")]
    public static void RebuildC1LayoutFromSketch()
    {
        string[] paths =
        {
            "Assets/1.Scenes/Network/ChapterC/CC_S01_RiddleDungeon.unity",
            "Assets/1.Scenes/Tests/ChapterC/CTest_1.unity"
        };
        Sprite blockout = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/4.Resources/Stage01_01/BlockoutSquare.png");
        for (int i = 0; i < paths.Length; i++)
        {
            string path = paths[i];
            if (!File.Exists(path)) continue;
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            GameObject flow = GameObject.Find("C1_Stage_Flow");
            if (!flow) flow = new GameObject("C1_Stage_Flow");
            C1RuinStageController controller = flow.GetComponent<C1RuinStageController>();
            if (!controller) controller = flow.AddComponent<C1RuinStageController>();
            SerializedObject serialized = new SerializedObject(controller);
            serialized.FindProperty("blockoutSprite").objectReferenceValue = blockout;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            controller.RebuildStageForEditor();

            if (i == 0)
            {
                var player = Object.FindFirstObjectByType<JumpJumpJumpJump.Networking.SharedCharacterNetworkController>();
                if (player) player.transform.position = GetSpawn(1);
                EnsureFormalGoal(scene, "Goal_Clear", new Vector3(117f, -.6f, 0f));
            }
            else
            {
                CChapterSoloTestPlayer player = Object.FindFirstObjectByType<CChapterSoloTestPlayer>();
                if (player) player.transform.position = GetSpawn(1);
                GameObject goal = GameObject.Find("Solo Test Goal");
                if (goal) goal.transform.position = new Vector3(117f, -.6f, 0f);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("C-1 formal and solo test scenes rebuilt from the updated sketch layout.");
    }

    private static GameObject EnsureFormalGoal(Scene scene, string name, Vector3 position)
    {
        GameObject goal = GameObject.Find(name);
        if (!goal)
        {
            goal = new GameObject(name);
            SceneManager.MoveGameObjectToScene(goal, scene);
        }
        goal.transform.position = position;
        BoxCollider2D collider = goal.GetComponent<BoxCollider2D>() ?? goal.AddComponent<BoxCollider2D>();
        collider.size = new Vector2(2f, 1.2f);
        collider.isTrigger = true;
        JumpJumpJumpJump.Networking.StageOutcomeTrigger outcome = goal.GetComponent<JumpJumpJumpJump.Networking.StageOutcomeTrigger>()
            ?? goal.AddComponent<JumpJumpJumpJump.Networking.StageOutcomeTrigger>();
        SerializedObject data = new(outcome);
        data.FindProperty("outcome").enumValueIndex = 1;
        data.ApplyModifiedPropertiesWithoutUndo();
        return goal;
    }

    private static void RemoveNetworkPlayerAndCameraFollow()
    {
        foreach (var character in Object.FindObjectsByType<JumpJumpJumpJump.Networking.SharedCharacterNetworkController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Object.DestroyImmediate(character.gameObject);
        foreach (var cameraFollow in Object.FindObjectsByType<StageCameraFollow>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Object.DestroyImmediate(cameraFollow);
    }

    private static void SetupSoloScene(Scene scene, int stage)
    {
        string stageName = $"CTest_{stage}";
        RemoveNetworkPlayerAndCameraFollow();
        GameObject root = new GameObject("Solo Test Setup");
        SceneManager.MoveGameObjectToScene(root, scene);

        GameObject playerObject = SetupSoloRunner(scene, stage, GetSpawn(stage));

        if (stage == 1 || stage == 2 || stage == 3)
        {
            Vector2 goalPosition = stage switch
            {
                1 => new Vector2(117f, -.6f),
                2 => new Vector2(116f, -.6f),
                _ => new Vector2(0f, 11.7f)
            };
            Vector2 goalSize = stage == 2 ? new Vector2(3f, .9f) : new Vector2(2f, 1.2f);
            var goal = new GameObject("Solo Test Goal");
            SceneManager.MoveGameObjectToScene(goal, scene);
            goal.transform.position = goalPosition;
            var goalCollider = goal.AddComponent<BoxCollider2D>();
            goalCollider.size = goalSize;
            goalCollider.isTrigger = true;
            var outcome = goal.AddComponent<JumpJumpJumpJump.Networking.StageOutcomeTrigger>();
            var outcomeData = new SerializedObject(outcome);
            outcomeData.FindProperty("outcome").enumValueIndex = 1;
            outcomeData.ApplyModifiedPropertiesWithoutUndo();
        }

        if (stage == 1 && !Object.FindFirstObjectByType<DungeonNpcGuide>())
            root.AddComponent<DungeonNpcGuide>();

        SetupSoloCamera(scene, playerObject.transform, stage);

        root.name = stageName + " Controls";
        EditorSceneManager.MarkSceneDirty(scene);
    }

    private static Vector2 GetSpawn(int stage) => stage switch
    {
        1 => new Vector2(.5f, -.97f),
        2 => new Vector2(.5f, -.97f),
        3 => new Vector2(-6f, .78f),
        _ => new Vector2(-8f, .83f)
    };

    private static GameObject SetupSoloRunner(Scene scene, int stage, Vector2 spawn)
    {
        const string sharedCharacterPath = "Assets/3.Prefabs/Chapter01/Common/SharedCharacter.prefab";
        GameObject sharedCharacterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(sharedCharacterPath);
        GameObject player = GameObject.Find("Solo Test Runner");
        if (player && PrefabUtility.GetCorrespondingObjectFromSource(player) != sharedCharacterPrefab)
        {
            Object.DestroyImmediate(player);
            player = null;
        }

        if (!player)
            player = (GameObject)PrefabUtility.InstantiatePrefab(sharedCharacterPrefab, scene);

        StripNetworkCharacterComponents(player);
        if (!player.GetComponent<PlayerTestMove>()) player.AddComponent<PlayerTestMove>();
        if (!player.GetComponent<PlayerTestJump>()) player.AddComponent<PlayerTestJump>();
        if (!player.GetComponent<CChapterSoloTestPlayer>())
        {
            player.AddComponent<CChapterSoloTestPlayer>();
        }

        player.name = "Solo Test Runner";
        player.transform.position = spawn;
        Rigidbody2D body = player.GetComponent<Rigidbody2D>();
        body.simulated = true;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        return player;
    }

    private static void StripNetworkCharacterComponents(GameObject player)
    {
        RemoveComponent<PlayerMove>(player);
        RemoveComponent<PlayerJump>(player);
        RemoveComponent<JumpPermissionManager>(player);
        RemoveComponent<JumpJumpJumpJump.Networking.SharedCharacterNetworkController>(player);
        RemoveComponent<NetworkRigidbody2D>(player);
        RemoveComponent<NetworkTransform>(player);
        RemoveComponent<NetworkObject>(player);
    }

    private static void RemoveComponent<T>(GameObject target) where T : Component
    {
        T component = target.GetComponent<T>();
        if (component) Object.DestroyImmediate(component);
    }

    private static void SetupSoloCamera(Scene scene, Transform target, int stage)
    {
        Camera camera = Object.FindFirstObjectByType<Camera>();
        if (!camera)
        {
            var cameraObject = new GameObject("Main Camera");
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            cameraObject.tag = "MainCamera";
            camera = cameraObject.AddComponent<Camera>();
            cameraObject.AddComponent<AudioListener>();
        }

        camera.transform.SetParent(null, true);
        camera.gameObject.tag = "MainCamera";

        camera.orthographic = true;
        camera.orthographicSize = stage == 2 ? 11f : stage == 3 ? 8.5f : 5.5f;
        if (stage == 2)
        {
            camera.transform.position = new Vector3(target.position.x + 2.5f, 1f, -10f);
            var horizontalFollow = camera.GetComponent<CChapterSoloCamera>()
                ?? camera.gameObject.AddComponent<CChapterSoloCamera>();
            SerializedObject horizontalData = new(horizontalFollow);
            horizontalData.FindProperty("target").objectReferenceValue = target;
            horizontalData.FindProperty("followVertical").boolValue = false;
            horizontalData.ApplyModifiedPropertiesWithoutUndo();
            return;
        }

        camera.transform.position = new Vector3(target.position.x + 2.5f, target.position.y + 1.5f, -10f);
        var follow = camera.GetComponent<CChapterSoloCamera>() ?? camera.gameObject.AddComponent<CChapterSoloCamera>();
        SerializedObject so = new SerializedObject(follow);
        so.FindProperty("target").objectReferenceValue = target;
        so.FindProperty("followVertical").boolValue = stage == 3;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetupSoloPlayerVisual(GameObject player)
    {
        foreach (SpriteRenderer renderer in player.GetComponentsInChildren<SpriteRenderer>(true))
            if (renderer.enabled) renderer.sortingOrder = 30;
    }
}
#endif


