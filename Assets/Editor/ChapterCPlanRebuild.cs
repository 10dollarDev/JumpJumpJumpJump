#if UNITY_EDITOR
using System.IO;
using JumpJumpJumpJump.ChapterC;
using JumpJumpJumpJump.Networking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ChapterCPlanRebuild
{
    private const string FormalC2 = "Assets/1.Scenes/Network/ChapterC/CC_S02_WolfPatrol.unity";
    private const string TestC2 = "Assets/1.Scenes/Tests/ChapterC/CTest_2.unity";
    private const float FloorY = -1.5f;

    [MenuItem("Chapter C/Rebuild C-1 and C-2 From Planning Document")]
    public static void RebuildC1AndC2FromPlanningDocument()
    {
        ChapterCTestSceneBuilder.RebuildC1LayoutFromSketch();
        RebuildC2FromPlanningDocument();
    }

    [MenuItem("Chapter C/Rebuild C-2 From Planning Document")]
    public static void RebuildC2FromPlanningDocument()
    {
        Rebuild(FormalC2, false);
        Rebuild(TestC2, true);
        AssetDatabase.SaveAssets();
        Debug.Log("C-2 formal and solo test scenes rebuilt for the planned 0–120 wolf chase.");
    }

    private static void Rebuild(string path, bool solo)
    {
        if (!File.Exists(path)) return;
        Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        DisableOldMazeArt();

        GameObject oldLayout = GameObject.Find("Maze_Floors_And_Hazards");
        if (oldLayout) Object.DestroyImmediate(oldLayout);
        Transform stageRoot = GameObject.Find("C2_Wolf_Maze")?.transform;
        GameObject layout = new("Maze_Floors_And_Hazards");
        if (stageRoot) layout.transform.SetParent(stageRoot, false);
        Sprite block = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/4.Resources/Stage01_01/BlockoutSquare.png");

        BuildBox(layout.transform, "C2 Purple Dungeon Backdrop", 58f, 2.2f, 126f, 18f,
            new Color(.12f, .08f, .23f), -10, block, false);
        for (int x = 0; x <= 120; x += 8)
        {
            BuildBox(layout.transform, "Violet Ruin Pillar", x, 2f, .6f, 8f,
                new Color(.22f, .16f, .36f), -8, block, false);
            BuildBox(layout.transform, "Ruin Arch Cap", x, 6.1f, 2.4f, .22f,
                new Color(.39f, .25f, .56f), -7, block, false);
        }

        // P1: 0–40. Two boxes and a two-unit pit teach the 0.7 second jump windows.
        Floor(layout.transform, -3f, 33f, block);        // to x=30
        Floor(layout.transform, 32f, 8f, block);        // to x=40
        LethalBox(layout.transform, "P1 Box Hazard 1", 12f, -.88f, 1.1f, 1.15f, block);
        LethalBox(layout.transform, "P1 Box Hazard 2", 21f, -.88f, 1.1f, 1.15f, block);

        // P2: 40–62. The player crosses the wolf-only hatch while B enters its tunnel below.
        Floor(layout.transform, 40f, 7.5f, block);       // to x=47.5
        Floor(layout.transform, 49.5f, 14.5f, block);    // to x=64
        LethalBox(layout.transform, "P2 Box Hazard", 44f, -.88f, 1.1f, 1.15f, block);
        GameObject entryCover = BuildBox(layout.transform, "Wolf B Entry Cover", 48.5f, -1.12f,
            1.2f, .18f, new Color(.47f, .31f, .69f), 5, block, false);

        // P3: 62–90. A returns six units behind; spikes and a box preserve the rhythm.
        Floor(layout.transform, 64f, 56f, block);        // continuous through the pincer corridor
        SpikeRun(layout.transform, "P3 Spike", 74f, block);
        LethalBox(layout.transform, "P3 Box Hazard", 85f, -.88f, 1.1f, 1.15f, block);

        // P4: 90–120. The B-only exit hatch and goal remain on the same forward route.
        BuildBox(layout.transform, "P4 Narrow Gorge Ceiling", 100f, 3f, 20f, .35f,
            new Color(.28f, .2f, .42f), -1, block, false);
        GameObject exitCover = BuildBox(layout.transform, "Wolf B Exit Cover", 110f, -1.12f,
            1.2f, .18f, new Color(.47f, .31f, .69f), 5, block, false);

        GameObject trap = BuildBox(layout.transform, "Wolf Trap Door", 40.5f, .15f,
            .55f, 3.3f, new Color(.57f, .35f, .64f), 8, block, true);
        trap.SetActive(false);
        trap.GetComponent<BoxCollider2D>().enabled = false;

        GameObject tunnel = new("Wolf B Tunnel Route");
        tunnel.transform.SetParent(layout.transform, false);
        for (float x = 49f; x <= 110f; x += 2f)
            BuildBox(tunnel.transform, "Tunnel Rune", x, -5.7f, .9f, .12f,
                new Color(.62f, .43f, .95f), 2, block, false);
        tunnel.SetActive(false);

        // A's reverse route is marked below the main corridor to make the detour legible.
        for (float x = 40f; x <= 61f; x += 2f)
            BuildBox(layout.transform, "Wolf A Detour Rune", x, -4.3f, .8f, .1f,
                new Color(.77f, .35f, .28f), 1, block, false);
        BuildBox(layout.transform, "P2 Wolf Trap Door Marker", 40.5f, 2.2f, .8f, .14f,
            new Color(.9f, .58f, .9f), 9, block, false);
        GoalMarker(layout.transform, 116f, block);

        GameObject wolfAObject = GameObject.Find("Wolf Patrol A");
        GameObject wolfBObject = GameObject.Find("Wolf Patrol B");
        GameObject wolfCObject = GameObject.Find("Wolf Patrol C");
        GameObject wolfDObject = GameObject.Find("Wolf Patrol D");
        if (wolfCObject) Object.DestroyImmediate(wolfCObject);
        if (wolfDObject) Object.DestroyImmediate(wolfDObject);

        WolfPatrolController wolfA = PrepareWolf(wolfAObject, new Vector2(-8f, FloorY + .49f), true, block);
        WolfPatrolController wolfB = PrepareWolf(wolfBObject, new Vector2(62f, FloorY + .49f), false, block);
        GameObject flow = GameObject.Find("C2_Stage_Flow");
        if (!flow) flow = new GameObject("C2_Stage_Flow");
        C2WolfChaseDirector director = flow.GetComponent<C2WolfChaseDirector>()
            ?? flow.AddComponent<C2WolfChaseDirector>();
        SerializedObject directorData = new(director);
        directorData.FindProperty("wolfA").objectReferenceValue = wolfA;
        directorData.FindProperty("wolfB").objectReferenceValue = wolfB;
        directorData.FindProperty("trapDoor").objectReferenceValue = trap;
        directorData.FindProperty("trapDoorCollider").objectReferenceValue = trap.GetComponent<BoxCollider2D>();
        directorData.FindProperty("wolfBTunnel").objectReferenceValue = tunnel;
        directorData.FindProperty("wolfBExitCover").objectReferenceValue = exitCover;
        directorData.ApplyModifiedPropertiesWithoutUndo();

        if (solo)
        {
            CChapterSoloTestPlayer runner = Object.FindFirstObjectByType<CChapterSoloTestPlayer>();
            if (runner)
            {
                runner.transform.position = new Vector3(.5f, -.97f, 0f);
                ConfigureCamera(runner.transform, true);
            }
            GameObject testGoal = GameObject.Find("Solo Test Goal");
            if (testGoal) testGoal.transform.position = new Vector3(116f, -.6f, 0f);
        }
        else
        {
            SharedCharacterNetworkController runner = Object.FindFirstObjectByType<SharedCharacterNetworkController>();
            if (runner)
            {
                runner.transform.position = new Vector3(.5f, -.97f, 0f);
                ConfigureCamera(runner.transform, false);
            }
            EnsureFormalGoal(scene, new Vector3(116f, -.6f, 0f));
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static WolfPatrolController PrepareWolf(GameObject wolf, Vector2 position, bool movingRight, Sprite block)
    {
        if (!wolf) return null;
        wolf.SetActive(true);
        wolf.transform.position = position;
        Rigidbody2D body = wolf.GetComponent<Rigidbody2D>() ?? wolf.AddComponent<Rigidbody2D>();
        body.gravityScale = 0f;
        body.constraints |= RigidbodyConstraints2D.FreezeRotation;
        BoxCollider2D collider = wolf.GetComponent<BoxCollider2D>() ?? wolf.AddComponent<BoxCollider2D>();
        collider.isTrigger = false;
        WolfPatrolController controller = wolf.GetComponent<WolfPatrolController>() ?? wolf.AddComponent<WolfPatrolController>();
        if (!wolf.GetComponentInChildren<SpriteRenderer>())
        {
            GameObject visual = BuildBox(wolf.transform, "Wolf Blockout Visual", 0f, 0f, .9f, .7f,
                new Color(.08f, .055f, .12f), 12, block, false);
            visual.transform.localPosition = Vector3.zero;
        }
        SerializedObject data = new(controller);
        data.FindProperty("moveSpeed").floatValue = movingRight ? 4.6f : 3.5f;
        data.FindProperty("startMovingRight").boolValue = movingRight;
        data.FindProperty("usePatrolBounds").boolValue = false;
        data.FindProperty("leftBoundaryX").floatValue = -20f;
        data.FindProperty("rightBoundaryX").floatValue = 125f;
        data.ApplyModifiedPropertiesWithoutUndo();
        return controller;
    }

    private static void DisableOldMazeArt()
    {
        string[] oldRoots = { "Maze_Architecture", "Maze_Background", "Purple Ruin Maze Backdrop", "West Maze Wall", "East Maze Wall" };
        foreach (string name in oldRoots)
        {
            GameObject old = GameObject.Find(name);
            if (old) old.SetActive(false);
        }
    }

    private static void Floor(Transform root, float start, float width, Sprite sprite)
    {
        BuildBox(root, "C2 Route Floor", start + width * .5f, FloorY, width, .3f,
            new Color(.25f, .22f, .34f), 1, sprite, true);
        BuildBox(root, "C2 Floor Edge", start + width * .5f, FloorY + .17f, width, .08f,
            new Color(.62f, .45f, .81f), 2, sprite, false);
    }

    private static void SpikeRun(Transform root, string name, float x, Sprite sprite)
    {
        GameObject hazard = BuildBox(root, name, x, FloorY + .16f, 3f, .3f,
            new Color(.95f, .28f, .4f), 7, sprite, false);
        BoxCollider2D collider = hazard.AddComponent<BoxCollider2D>();
        collider.isTrigger = true;
        hazard.AddComponent<StageOutcomeTrigger>();
        for (int i = 0; i < 4; i++)
            BuildBox(root, name + " Tip", x - 1.1f + i * .73f, FloorY + .48f, .22f, .52f,
                new Color(.95f, .75f, .9f), 8, sprite, false).transform.rotation = Quaternion.Euler(0f, 0f, 45f);
    }

    private static void LethalBox(Transform root, string name, float x, float y, float width, float height, Sprite sprite)
    {
        GameObject hazard = BuildBox(root, name, x, y, width, height,
            new Color(.43f, .35f, .51f), 6, sprite, false);
        BoxCollider2D collider = hazard.AddComponent<BoxCollider2D>();
        collider.isTrigger = true;
        hazard.AddComponent<StageOutcomeTrigger>();
    }

    private static void GoalMarker(Transform root, float x, Sprite sprite)
    {
        BuildBox(root, "C2 Goal Marker", x, -.1f, .18f, 3f, new Color(.25f, .95f, .65f), 9, sprite, false);
    }

    private static GameObject EnsureFormalGoal(Scene scene, Vector3 position)
    {
        GameObject goal = GameObject.Find("Goal_Clear");
        if (!goal)
        {
            goal = new GameObject("Goal_Clear");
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

    private static void ConfigureCamera(Transform target, bool solo)
    {
        Camera camera = Object.FindFirstObjectByType<Camera>();
        if (!camera) return;
        camera.orthographic = true;
        camera.orthographicSize = 5.5f;
        camera.transform.position = new Vector3(target.position.x + 2.5f, 1f, -10f);
        if (solo)
        {
            CChapterSoloCamera follow = camera.GetComponent<CChapterSoloCamera>()
                ?? camera.gameObject.AddComponent<CChapterSoloCamera>();
            SerializedObject data = new(follow);
            data.FindProperty("target").objectReferenceValue = target;
            data.FindProperty("followVertical").boolValue = false;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
        else
        {
            StageCameraFollow follow = camera.GetComponent<StageCameraFollow>()
                ?? camera.gameObject.AddComponent<StageCameraFollow>();
            SerializedObject data = new(follow);
            data.FindProperty("target").objectReferenceValue = target;
            data.FindProperty("followHorizontal").boolValue = true;
            data.FindProperty("followVertical").boolValue = false;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static GameObject BuildBox(Transform parent, string name, float x, float y, float width, float height,
        Color color, int order, Sprite sprite, bool solid)
    {
        GameObject go = new(name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(x, y, 0f);
        go.transform.localScale = new Vector3(width, height, 1f);
        SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = color;
        renderer.sortingOrder = order;
        if (solid) go.AddComponent<BoxCollider2D>();
        return go;
    }
}
#endif
