#if UNITY_EDITOR
using System.IO;
using System.Linq;
using JumpJumpJumpJump.ChapterC;
using JumpJumpJumpJump.Networking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ChapterC2VerticalMazeRebuild
{
    private const string FormalScene = "Assets/1.Scenes/Network/ChapterC/CC_S02_WolfPatrol.unity";
    private const string TestScene = "Assets/1.Scenes/Tests/ChapterC/CTest_2.unity";

    [MenuItem("Chapter C/Rebuild C-2 as Top-to-Bottom Maze")]
    public static void RebuildBothScenes()
    {
        RebuildScene(FormalScene, false);
        RebuildScene(TestScene, true);
        AssetDatabase.SaveAssets();
        Debug.Log("C-2 rebuilt as a five-floor top-to-bottom wolf maze.");
    }

    private static void RebuildScene(string path, bool solo)
    {
        if (!File.Exists(path)) return;
        Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        DisableOldMazeArt();
        GameObject previous = GameObject.Find("Maze_Floors_And_Hazards");
        if (previous) Object.DestroyImmediate(previous);
        previous = GameObject.Find("C2 Vertical Wolf Maze");
        if (previous) Object.DestroyImmediate(previous);

        Sprite block = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/4.Resources/Stage01_01/BlockoutSquare.png");
        Transform root = new GameObject("C2 Vertical Wolf Maze").transform;
        Box(root, "C2 Violet Maze Backdrop", 15f, 20f, 34f, 45f,
            new Color(.13f, .09f, .25f), -10, block, false);
        Box(root, "C2 West Maze Wall", -.35f, 20f, .7f, 42f,
            new Color(.27f, .21f, .41f), 3, block, true);
        Box(root, "C2 East Maze Wall", 30.35f, 20f, .7f, 42f,
            new Color(.27f, .21f, .41f), 3, block, true);
        for (int y = 4; y <= 36; y += 4)
            Box(root, "C2 Rune Band", 15f, y, 29.4f, .045f,
                new Color(.29f, .23f, .44f), -3, block, false);

        // The alternating platform openings form the primary downwards route.
        Floor(root, "C2 Top Start Floor", 0f, 26f, 36f, block);
        Floor(root, "C2 Second Floor", 4f, 26f, 28f, block);
        Floor(root, "C2 Third Floor", 0f, 26f, 20f, block);
        Floor(root, "C2 Fourth Floor", 4f, 26f, 12f, block);
        Floor(root, "C2 Goal Floor", 0f, 30f, 4f, block);

        // Short shelves catch the player at each turn and make the maze descent legible.
        Platform(root, "C2 Right Turn Shelf 1", 24.5f, 32f, 5f, .42f, block);
        Platform(root, "C2 Left Turn Shelf 2", 2.5f, 24f, 5f, .42f, block);
        Platform(root, "C2 Right Turn Shelf 3", 24.5f, 16f, 5f, .42f, block);
        Platform(root, "C2 Left Turn Shelf 4", 2.5f, 8f, 5f, .42f, block);

        // Obstacles are kept on the traversed side of each corridor, leaving the drop slot clear.
        HazardBox(root, "C2 Top Stone Crate", 20f, 36.95f, 1.15f, 1.45f, block);
        SpikeRun(root, "C2 Top Spike Row", 23.3f, 36.47f, block);
        HazardBox(root, "C2 Second Stone Crate", 18.5f, 28.95f, 1.15f, 1.45f, block);
        SpikeRun(root, "C2 Second Spike Row", 11.5f, 28.47f, block);
        HazardBox(root, "C2 Third Stone Crate", 9f, 20.95f, 1.15f, 1.45f, block);
        SpikeRun(root, "C2 Third Spike Row", 18f, 20.47f, block);
        HazardBox(root, "C2 Fourth Stone Crate", 19f, 12.95f, 1.15f, 1.45f, block);
        SpikeRun(root, "C2 Fourth Spike Row", 12f, 12.47f, block);

        Refill(root, "C2 Jump Refill 1", 24.5f, 36.9f, block);
        Refill(root, "C2 Jump Refill 2", 5.2f, 28.9f, block);
        Refill(root, "C2 Jump Refill 3", 24.5f, 20.9f, block);
        Refill(root, "C2 Jump Refill 4", 5.2f, 12.9f, block);
        Box(root, "C2 Tunnel Route Marker", 15f, 7.2f, 8f, .12f,
            new Color(.66f, .49f, .96f), 1, block, false).SetActive(false);
        GameObject exitCover = Box(root, "Wolf B Exit Cover", 15f, 10.7f, 1.5f, 1.2f,
            new Color(.42f, .32f, .62f, .35f), 1, block, false);
        GameObject goalMarker = Box(root, "C2 Goal Marker", 15f, 5.7f, .2f, 3f,
            new Color(.3f, .96f, .68f), 8, block, false);

        GameObject wolfC = GameObject.Find("Wolf Patrol C");
        GameObject wolfD = GameObject.Find("Wolf Patrol D");
        if (wolfC) Object.DestroyImmediate(wolfC);
        if (wolfD) Object.DestroyImmediate(wolfD);
        Sprite wolfSprite = block;
        WolfPatrolController wolfA = PrepareWolf(GameObject.Find("Wolf Patrol A"), new Vector2(3f, 36.49f), true, wolfSprite);
        WolfPatrolController wolfB = PrepareWolf(GameObject.Find("Wolf Patrol B"), new Vector2(28.5f, 28.49f), false, wolfSprite);
        GameObject flow = GameObject.Find("C2_Stage_Flow") ?? new GameObject("C2_Stage_Flow");
        C2WolfChaseDirector director = flow.GetComponent<C2WolfChaseDirector>()
            ?? flow.AddComponent<C2WolfChaseDirector>();
        SerializedObject directorData = new(director);
        directorData.FindProperty("wolfA").objectReferenceValue = wolfA;
        directorData.FindProperty("wolfB").objectReferenceValue = wolfB;
        directorData.FindProperty("trapDoor").objectReferenceValue = null;
        directorData.FindProperty("trapDoorCollider").objectReferenceValue = null;
        directorData.FindProperty("wolfBTunnel").objectReferenceValue = GameObject.Find("C2 Tunnel Route Marker");
        directorData.FindProperty("wolfBExitCover").objectReferenceValue = exitCover;
        directorData.ApplyModifiedPropertiesWithoutUndo();

        if (solo)
        {
            CChapterSoloTestPlayer runner = Object.FindFirstObjectByType<CChapterSoloTestPlayer>();
            if (runner)
            {
                runner.transform.position = new Vector3(14.5f, 36.9f, 0f);
                ConfigureCamera(runner.transform, true);
            }
            ConfigureGoal(GameObject.Find("Solo Test Goal"), new Vector3(15f, 2.7f, 0f));
        }
        else
        {
            SharedCharacterNetworkController runner = Object.FindFirstObjectByType<SharedCharacterNetworkController>();
            if (runner)
            {
                runner.transform.position = new Vector3(14.5f, 36.9f, 0f);
                ConfigureCamera(runner.transform, false);
            }
            GameObject goal = GameObject.Find("Goal_Clear");
            if (!goal)
            {
                goal = new GameObject("Goal_Clear");
                SceneManager.MoveGameObjectToScene(goal, scene);
                goal.AddComponent<BoxCollider2D>();
                goal.AddComponent<StageOutcomeTrigger>();
            }
            ConfigureGoal(goal, new Vector3(15f, 2.7f, 0f));
        }

        goalMarker.transform.SetAsLastSibling();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void DisableOldMazeArt()
    {
        string[] names = { "Maze_Architecture", "Maze_Background", "Purple Ruin Maze Backdrop", "West Maze Wall", "East Maze Wall" };
        foreach (string name in names)
        {
            GameObject item = GameObject.Find(name);
            if (item) item.SetActive(false);
        }
    }

    private static WolfPatrolController PrepareWolf(GameObject wolf, Vector2 position, bool movingRight, Sprite sprite)
    {
        if (!wolf) return null;
        wolf.SetActive(true);
        wolf.transform.position = position;
        Rigidbody2D body = wolf.GetComponent<Rigidbody2D>();
        if (!body) body = wolf.AddComponent<Rigidbody2D>();
        body.gravityScale = 0f;
        body.constraints |= RigidbodyConstraints2D.FreezeRotation;
        BoxCollider2D collider = wolf.GetComponent<BoxCollider2D>();
        if (!collider) collider = wolf.AddComponent<BoxCollider2D>();
        collider.isTrigger = false;
        WolfPatrolController patrol = wolf.GetComponent<WolfPatrolController>();
        if (!patrol) patrol = wolf.AddComponent<WolfPatrolController>();
        if (!wolf.GetComponentInChildren<SpriteRenderer>())
            Box(wolf.transform, "Wolf Blockout Visual", 0f, 0f, .9f, .7f, new Color(.08f, .055f, .12f), 12, sprite, false);
        SerializedObject data = new(patrol);
        data.FindProperty("moveSpeed").floatValue = movingRight ? 5.2f : 3.5f;
        data.FindProperty("startMovingRight").boolValue = movingRight;
        data.FindProperty("usePatrolBounds").boolValue = false;
        data.FindProperty("leftBoundaryX").floatValue = .5f;
        data.FindProperty("rightBoundaryX").floatValue = 29.5f;
        data.ApplyModifiedPropertiesWithoutUndo();
        return patrol;
    }

    private static void Floor(Transform root, string name, float start, float width, float y, Sprite sprite)
    {
        Box(root, name, start + width * .5f, y, width, .32f, new Color(.24f, .22f, .34f), 2, sprite, true);
        Box(root, name + " Violet Edge", start + width * .5f, y + .18f, width, .07f,
            new Color(.63f, .48f, .88f), 3, sprite, false);
    }

    private static void Platform(Transform root, string name, float x, float y, float width, float height, Sprite sprite)
    {
        Box(root, name, x, y, width, height, new Color(.34f, .29f, .46f), 3, sprite, true);
        Box(root, name + " Edge", x, y + height * .5f, width, .07f, new Color(.72f, .56f, .94f), 4, sprite, false);
    }

    private static void HazardBox(Transform root, string name, float x, float y, float width, float height, Sprite sprite)
    {
        GameObject hazard = Box(root, name, x, y, width, height, new Color(.42f, .38f, .51f), 6, sprite, false);
        BoxCollider2D trigger = hazard.AddComponent<BoxCollider2D>();
        trigger.isTrigger = true;
        hazard.AddComponent<StageOutcomeTrigger>();
    }

    private static void SpikeRun(Transform root, string name, float x, float y, Sprite sprite)
    {
        GameObject triggerObject = new(name + " Damage Trigger");
        triggerObject.transform.SetParent(root, false);
        triggerObject.transform.position = new Vector3(x, y, 0f);
        BoxCollider2D trigger = triggerObject.AddComponent<BoxCollider2D>();
        trigger.size = new Vector2(3f, .6f);
        trigger.isTrigger = true;
        triggerObject.AddComponent<StageOutcomeTrigger>();
        for (int i = 0; i < 4; i++)
        {
            GameObject tip = Box(root, name + " Spike " + i, x - 1.1f + i * .72f, y + .3f,
                .22f, .55f, new Color(.91f, .72f, 1f), 7, sprite, false);
            tip.transform.rotation = Quaternion.Euler(0f, 0f, 45f);
        }
    }

    private static void Refill(Transform root, string name, float x, float y, Sprite sprite)
    {
        GameObject pickup = Box(root, name, x, y, .48f, .62f, new Color(.38f, .79f, 1f), 8, sprite, false);
        BoxCollider2D trigger = pickup.AddComponent<BoxCollider2D>();
        trigger.isTrigger = true;
        pickup.AddComponent<C1JumpRefillPickup>();
    }

    private static GameObject Box(Transform root, string name, float x, float y, float width, float height,
        Color color, int order, Sprite sprite, bool solid)
    {
        GameObject item = new(name);
        item.transform.SetParent(root, false);
        item.transform.position = new Vector3(x, y, 0f);
        item.transform.localScale = new Vector3(width, height, 1f);
        SpriteRenderer renderer = item.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = color;
        renderer.sortingOrder = order;
        if (solid) item.AddComponent<BoxCollider2D>();
        return item;
    }

    private static void ConfigureGoal(GameObject goal, Vector3 position)
    {
        if (!goal) return;
        goal.transform.position = position;
        BoxCollider2D collider = goal.GetComponent<BoxCollider2D>() ?? goal.AddComponent<BoxCollider2D>();
        collider.size = new Vector2(2.4f, 1.5f);
        collider.isTrigger = true;
        StageOutcomeTrigger outcome = goal.GetComponent<StageOutcomeTrigger>() ?? goal.AddComponent<StageOutcomeTrigger>();
        SerializedObject data = new(outcome);
        data.FindProperty("outcome").enumValueIndex = 1;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureCamera(Transform target, bool solo)
    {
        Camera camera = Object.FindFirstObjectByType<Camera>();
        if (!camera) return;
        camera.orthographic = true;
        camera.orthographicSize = 11f;
        if (solo)
        {
            CChapterSoloCamera follow = camera.GetComponent<CChapterSoloCamera>()
                ?? camera.gameObject.AddComponent<CChapterSoloCamera>();
            SerializedObject data = new(follow);
            data.FindProperty("target").objectReferenceValue = target;
            data.FindProperty("followVertical").boolValue = true;
            data.FindProperty("offset").vector2Value = new Vector2(0f, 1.5f);
            data.ApplyModifiedPropertiesWithoutUndo();
        }
        else
        {
            StageCameraFollow follow = camera.GetComponent<StageCameraFollow>()
                ?? camera.gameObject.AddComponent<StageCameraFollow>();
            SerializedObject data = new(follow);
            data.FindProperty("target").objectReferenceValue = target;
            data.FindProperty("followHorizontal").boolValue = true;
            data.FindProperty("followVertical").boolValue = true;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif
