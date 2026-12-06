#if UNITY_EDITOR
using System.IO;
using JumpJumpJumpJump.ChapterC;
using JumpJumpJumpJump.Networking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ChapterC3PlanRebuild
{
    private const string FormalScene = "Assets/1.Scenes/Network/ChapterC/CC_S03_RisingLava.unity";
    private const string TestScene = "Assets/1.Scenes/Tests/ChapterC/CTest_3.unity";
    private const float Left = 0f;
    private const float Right = 30f;

    [MenuItem("Chapter C/Rebuild C-3 From Lava Layout")]
    public static void RebuildBothScenes()
    {
        RebuildScene(FormalScene, false);
        RebuildScene(TestScene, true);
        AssetDatabase.SaveAssets();
        Debug.Log("C-3 formal and solo test scenes rebuilt as a five-tier rising-lava switchback.");
    }

    private static void RebuildScene(string path, bool solo)
    {
        if (!File.Exists(path)) return;
        Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        RemoveOldLayout();
        Sprite block = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/4.Resources/Stage01_01/BlockoutSquare.png");
        Transform root = new GameObject("C3 Lava Switchback Layout").transform;

        // The sketch uses the same unit scale on both axes: about 30 units wide by 40 high.
        Box(root, "C3 Dungeon Shaft Backdrop", 15f, 20f, 34f, 44f, new Color(.09f, .07f, .15f), -10, block, false);
        Box(root, "C3 West Reversal Wall", Left - .35f, 20f, .7f, 42f, new Color(.30f, .26f, .40f), 3, block, true);
        Box(root, "C3 East Reversal Wall", Right + .35f, 20f, .7f, 42f, new Color(.30f, .26f, .40f), 3, block, true);
        for (int y = 5; y < 41; y += 5)
            Box(root, "C3 Dungeon Height Band", 15f, y, 29.4f, .045f, new Color(.27f, .24f, .35f), -3, block, false);

        // T1 | y=8 start floor is deliberately split at x=10..11.2; the box sits on the left run.
        Platform(root, "T1 Start Ledge", 7f, 8f, 14f, .55f, block);
        Platform(root, "T1 Landing Ledge", 20.2f, 8f, 6.1f, .55f, block);
        HazardBox(root, "T1 Jump Box", 6.7f, 8.95f, 1.05f, 1.45f, block);
        Platform(root, "T1 Right Stair", 25.5f, 10.8f, 2.6f, .45f, block);
        Platform(root, "T1 Wall Stair", 28.7f, 12.8f, 2.6f, .45f, block);
        Refill(root, "T1 Stair Refill", 25.5f, 11.45f, block);

        // T2 | long y=15 run, box first, then three spikes; the right edge stays open for the reversal route.
        Platform(root, "T2 Main Route", 11.6f, 15f, 23.2f, .55f, block);
        HazardBox(root, "T2 Box", 6.5f, 16f, 1.05f, 1.5f, block);
        SpikeGroup(root, "T2 Three Spikes", 13.8f, 15.47f, block);
        Platform(root, "T2 Right Step", 28.7f, 13f, 2.6f, .45f, block);
        Platform(root, "T2 West Step 1", 4.8f, 17.8f, 2.5f, .45f, block);
        Platform(root, "T2 West Step 2", 1.5f, 19.8f, 3f, .45f, block);
        Refill(root, "T2 Stair Refill", 4.8f, 18.45f, block);

        // T3 | the left stair opens into an eight-unit pit crossed by the length-four shuttle.
        Platform(root, "T3 West Approach", 10.1f, 22f, 6.1f, .55f, block);
        GameObject shuttle = Box(root, "T3 Moving Relay Platform", 17.1f, 22f, 4f, .38f,
            new Color(.83f, .87f, .96f), 6, block, true);
        Rigidbody2D shuttleBody = shuttle.GetComponent<Rigidbody2D>();
        if (!shuttleBody) shuttleBody = shuttle.AddComponent<Rigidbody2D>();
        shuttleBody.bodyType = RigidbodyType2D.Kinematic;
        shuttleBody.gravityScale = 0f;
        C3MovingPlatform moving = shuttle.AddComponent<C3MovingPlatform>();
        SerializedObject moveData = new(moving);
        moveData.FindProperty("travelDistance").floatValue = 2f;
        moveData.ApplyModifiedPropertiesWithoutUndo();
        Platform(root, "T3 East Landing", 25.7f, 22f, 9.2f, .55f, block);
        Platform(root, "T3 East Step 1", 25.5f, 24.8f, 2.6f, .45f, block);
        Platform(root, "T3 Wall Step 2", 28.7f, 27f, 2.6f, .45f, block);
        Refill(root, "T3 Stair Refill", 25.5f, 25.45f, block);

        // T4 | fixed approaches with three broken pads spanning the 14-unit crossing.
        Platform(root, "T4 West Route", 2.5f, 29f, 5f, .55f, block);
        Crumble(root, "T4 Crumble Pad 1", 8.1f, 29f, 2f, block);
        Crumble(root, "T4 Crumble Pad 2", 12.1f, 29f, 2f, block);
        Crumble(root, "T4 Crumble Pad 3", 16.1f, 29f, 2f, block);
        Platform(root, "T4 East Route", 21.2f, 29f, 4f, .55f, block);
        Refill(root, "T4 Route Refill", 21.2f, 29.7f, block);

        // T5 | final y=36 runway, the left stair pair, three spikes, a box and the exit.
        Platform(root, "T5 West Step", 1.5f, 33.8f, 3f, .45f, block);
        Platform(root, "T5 Mid Step", 4.8f, 32.2f, 2.5f, .45f, block);
        Platform(root, "T5 Exit Route", 18.7f, 36f, 23.2f, .55f, block);
        SpikeGroup(root, "T5 Final Three Spikes", 15.6f, 36.47f, block);
        HazardBox(root, "T5 Final Box", 24.7f, 36.95f, 1.05f, 1.5f, block);
        ExitMarker(root, 29f, 37.05f, block);

        GameObject lava = GameObject.Find("C3 Rising Lava");
        if (lava)
        {
            lava.transform.position = new Vector3(15f, -.75f, 0f);
            lava.transform.localScale = new Vector3(32f, 1.5f, 1f);
            RisingLavaController controller = lava.GetComponent<RisingLavaController>();
            if (controller)
            {
                SerializedObject data = new(controller);
                data.FindProperty("riseSpeed").floatValue = .6f;
                data.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        GameObject flow = GameObject.Find("C3_Stage_Flow");
        if (flow && !flow.GetComponent<C3JumpRefillReset>()) flow.AddComponent<C3JumpRefillReset>();

        if (solo)
        {
            CChapterSoloTestPlayer player = Object.FindFirstObjectByType<CChapterSoloTestPlayer>();
            if (player) player.transform.position = new Vector3(2f, 8.8f, 0f);
            GameObject goal = GameObject.Find("Solo Test Goal");
            ConfigureGoal(goal, new Vector3(29f, 37.05f, 0f));
            ConfigureCamera(player ? player.transform : null);
        }
        else
        {
            SharedCharacterNetworkController player = Object.FindFirstObjectByType<SharedCharacterNetworkController>();
            if (player) player.transform.position = new Vector3(2f, 8.8f, 0f);
            GameObject goal = GameObject.Find("Goal_Clear");
            if (!goal)
            {
                goal = new GameObject("Goal_Clear");
                SceneManager.MoveGameObjectToScene(goal, scene);
                goal.AddComponent<BoxCollider2D>();
                goal.AddComponent<StageOutcomeTrigger>();
            }
            ConfigureGoal(goal, new Vector3(29f, 37.05f, 0f));
            StageCameraFollow follow = Object.FindFirstObjectByType<StageCameraFollow>();
            if (follow && player)
            {
                SerializedObject cameraData = new(follow);
                SerializedProperty target = cameraData.FindProperty("target");
                if (target != null) target.objectReferenceValue = player.transform;
                cameraData.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void RemoveOldLayout()
    {
        string[] names = { "C3 Start Ledge", "C3 Climb Ledge 01", "C3 Climb Ledge 02", "C3 Climb Ledge 03",
            "C3 Climb Ledge 04", "C3 Exit Ledge", "C3 West Boundary", "C3 East Boundary", "C3 Backdrop Blockout" };
        foreach (string name in names)
        {
            GameObject old = GameObject.Find(name);
            if (old) Object.DestroyImmediate(old);
        }
        GameObject built = GameObject.Find("C3 Lava Switchback Layout");
        if (built) Object.DestroyImmediate(built);
    }

    private static GameObject Box(Transform root, string name, float x, float y, float width, float height,
        Color color, int order, Sprite sprite, bool collider)
    {
        GameObject item = new(name);
        item.transform.SetParent(root, false);
        item.transform.position = new Vector3(x, y, 0f);
        item.transform.localScale = new Vector3(width, height, 1f);
        SpriteRenderer renderer = item.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = color;
        renderer.sortingOrder = order;
        if (collider) item.AddComponent<BoxCollider2D>();
        return item;
    }

    private static void Platform(Transform root, string name, float x, float y, float width, float height, Sprite sprite)
    {
        Box(root, name, x, y, width, height, new Color(.32f, .31f, .42f), 2, sprite, true);
        Box(root, name + " Ember Edge", x, y + height * .5f, width, .07f,
            new Color(.96f, .52f, .22f), 3, sprite, false);
    }

    private static void HazardBox(Transform root, string name, float x, float y, float width, float height, Sprite sprite)
    {
        GameObject hazard = Box(root, name, x, y, width, height, new Color(.45f, .44f, .53f), 5, sprite, false);
        BoxCollider2D trigger = hazard.AddComponent<BoxCollider2D>();
        trigger.isTrigger = true;
        hazard.AddComponent<StageOutcomeTrigger>();
    }

    private static void SpikeGroup(Transform root, string name, float x, float y, Sprite sprite)
    {
        GameObject triggerObject = new(name + " Damage Trigger");
        triggerObject.transform.SetParent(root, false);
        triggerObject.transform.position = new Vector3(x, y, 0f);
        BoxCollider2D trigger = triggerObject.AddComponent<BoxCollider2D>();
        trigger.size = new Vector2(3.2f, .55f);
        trigger.isTrigger = true;
        triggerObject.AddComponent<StageOutcomeTrigger>();
        for (int i = 0; i < 3; i++)
        {
            GameObject spike = Box(root, name + " Spike " + (i + 1), x - 1.05f + i * 1.05f, y + .3f,
                .72f, .68f, new Color(1f, .43f, .19f), 5, sprite, false);
            spike.transform.rotation = Quaternion.Euler(0f, 0f, 45f);
        }
    }

    private static void Crumble(Transform root, string name, float x, float y, float width, Sprite sprite)
    {
        GameObject pad = Box(root, name, x, y, width, .55f, new Color(.49f, .45f, .54f), 3, sprite, true);
        pad.AddComponent<C3CrumblyPlatform>();
        Box(root, name + " Warning Stripe", x, y + .25f, width, .06f, new Color(1f, .57f, .2f), 4, sprite, false);
    }

    private static void Refill(Transform root, string name, float x, float y, Sprite sprite)
    {
        GameObject pickup = Box(root, name, x, y, .46f, .62f, new Color(1f, .82f, .2f), 8, sprite, false);
        BoxCollider2D trigger = pickup.AddComponent<BoxCollider2D>();
        trigger.isTrigger = true;
        pickup.AddComponent<C1JumpRefillPickup>();
    }

    private static void ExitMarker(Transform root, float x, float y, Sprite sprite)
    {
        Box(root, "C3 Exit Marker", x, y, .22f, 2.3f, new Color(1f, .77f, .2f), 7, sprite, false);
    }

    private static void ConfigureGoal(GameObject goal, Vector3 position)
    {
        if (!goal) return;
        goal.transform.position = position;
        BoxCollider2D collider = goal.GetComponent<BoxCollider2D>() ?? goal.AddComponent<BoxCollider2D>();
        collider.size = new Vector2(1.8f, 2.5f);
        collider.isTrigger = true;
        StageOutcomeTrigger outcome = goal.GetComponent<StageOutcomeTrigger>() ?? goal.AddComponent<StageOutcomeTrigger>();
        SerializedObject data = new(outcome);
        data.FindProperty("outcome").enumValueIndex = 1;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureCamera(Transform target)
    {
        if (!target) return;
        Camera camera = Camera.main;
        if (!camera) camera = Object.FindFirstObjectByType<Camera>();
        if (!camera) return;
        camera.orthographic = true;
        camera.orthographicSize = 13f;
        CChapterSoloCamera follow = camera.GetComponent<CChapterSoloCamera>() ?? camera.gameObject.AddComponent<CChapterSoloCamera>();
        SerializedObject data = new(follow);
        data.FindProperty("target").objectReferenceValue = target;
        data.FindProperty("followVertical").boolValue = true;
        data.FindProperty("offset").vector2Value = new Vector2(13f, 8f);
        data.ApplyModifiedPropertiesWithoutUndo();
    }
}
#endif
