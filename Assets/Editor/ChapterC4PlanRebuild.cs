#if UNITY_EDITOR
using System.IO;
using JumpJumpJumpJump.ChapterC;
using JumpJumpJumpJump.Networking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ChapterC4PlanRebuild
{
    private const string Formal = "Assets/1.Scenes/Network/ChapterC/CC_S04_BossChase.unity";
    private const string Test = "Assets/1.Scenes/Tests/ChapterC/CTest_4.unity";
    private const float FloorY = -1.5f;

    [MenuItem("Chapter C/Rebuild C-4 From Planning Document")]
    public static void RebuildBoth()
    {
        Rebuild(Formal, false);
        Rebuild(Test, true);
        AssetDatabase.SaveAssets();
        Debug.Log("C-4 formal and solo scenes rebuilt as a 160-unit, four-phase boss chase.");
    }

    private static void Rebuild(string path, bool solo)
    {
        if (!File.Exists(path)) return;
        Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        RemoveOldLayout();
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/4.Resources/Stage01_01/BlockoutSquare.png");
        Transform root = new GameObject("C4 Four Phase Boss Chase Layout").transform;
        Box(root, "C4 Arena Backdrop", 80f, 1.5f, 166f, 19f, new Color(.10f, .07f, .12f), -10, sprite, false);
        for (int x = 0; x <= 160; x += 10)
            Box(root, "C4 Arena Rib", x, 2f, .28f, 8f, new Color(.27f, .17f, .20f), -4, sprite, false);

        // P1: straight shots and one two-unit collapse.
        Floor(root, 0f, 24f, sprite); Floor(root, 26f, 14f, sprite);
        Warning(root, "P1 Crack Warning", 25f, sprite);
        // P2: a three-unit pit followed by a second two-unit pit for the fan volley rhythm.
        Floor(root, 40f, 14f, sprite); Floor(root, 57f, 8f, sprite); Floor(root, 67f, 13f, sprite);
        Warning(root, "P2 Crack Warning 1", 55.5f, sprite); Warning(root, "P2 Crack Warning 2", 65.5f, sprite);
        // P3: laser lane stays level; high laser markers and a diagonal sweep read as red warning geometry.
        Floor(root, 80f, 40f, sprite);
        // P4: three successive two-unit collapses with clear landing pads.
        Floor(root, 120f, 6f, sprite); Floor(root, 128f, 4f, sprite); Floor(root, 134f, 4f, sprite);
        Floor(root, 140f, 4f, sprite); Floor(root, 146f, 14f, sprite);
        Warning(root, "P4 Triple Crack 1", 127f, sprite); Warning(root, "P4 Triple Crack 2", 133f, sprite);
        Warning(root, "P4 Triple Crack 3", 139f, sprite);

        GameObject boss = GameObject.Find("C4 Retreating Boss");
        if (boss)
        {
            boss.transform.position = new Vector3(16f, .2f, 0f);
            BossChaseController controller = boss.GetComponent<BossChaseController>();
            if (controller)
            {
                SerializedObject d = new(controller);
                d.FindProperty("retreatSpeed").floatValue = 4f;
                d.FindProperty("leftLimitX").floatValue = -1000f;
                d.FindProperty("rightLimitX").floatValue = 1000f;
                d.FindProperty("cannonHitsToDefeat").intValue = 4;
                d.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        GameObject[] pads = new GameObject[4];
        for (int i = 0; i < pads.Length; i++)
        {
            pads[i] = Box(root, "C4 Weakpoint Hit Pad " + (i + 1), 36f + i * 40f, FloorY + .55f,
                1.2f, .18f, new Color(.98f, .77f, .2f), 8, sprite, true);
            pads[i].transform.position = new Vector3(pads[i].transform.position.x, FloorY + 1.3f, 0f);
            pads[i].GetComponent<BoxCollider2D>().isTrigger = true;
            pads[i].AddComponent<BossCannonPad>();
            SerializedObject pd = new(pads[i].GetComponent<BossCannonPad>());
            pd.FindProperty("maximumShotDistance").floatValue = 200f;
            pd.ApplyModifiedPropertiesWithoutUndo();
        }

        GameObject flow = GameObject.Find("C4 Boss Attack Director");
        if (!flow) flow = new GameObject("C4 Boss Attack Director");
        BossAttackDirector director = flow.GetComponent<BossAttackDirector>() ?? flow.AddComponent<BossAttackDirector>();
        SerializedObject attack = new(director);
        GameObject projectileWarning = Box(root, "C4 Projectile Warning", 0f, 1.4f, 3f, .12f, new Color(1f, .18f, .1f), 9, sprite, false);
        GameObject projectile = Box(root, "C4 Projectile Volley", 0f, 1.4f, 2.5f, .45f, new Color(.86f, .28f, .18f), 10, sprite, false);
        GameObject laserWarning = Box(root, "C4 Laser Warning", 0f, .5f, 16f, .1f, new Color(1f, .15f, .12f, .65f), 8, sprite, false);
        GameObject laser = Box(root, "C4 Laser Sweep", 0f, .5f, 16f, .32f, new Color(1f, .05f, .08f), 9, sprite, false);
        AddDamageTrigger(projectile);
        AddDamageTrigger(laser);
        GameObject floorWarning = Box(root, "C4 Floor Break Warning", 0f, FloorY + .4f, 3f, .1f, Color.red, 9, sprite, false);
        GameObject breakable = Box(root, "C4 Timed Breakaway", 27f, FloorY, 2f, .35f, new Color(.7f, .18f, .12f), 5, sprite, true);
        MakeOneWayPlatform(breakable);
        projectileWarning.SetActive(false); projectile.SetActive(false); laserWarning.SetActive(false); laser.SetActive(false);
        floorWarning.SetActive(false);
        attack.FindProperty("projectileWarning").objectReferenceValue = projectileWarning;
        attack.FindProperty("projectileHazard").objectReferenceValue = projectile;
        attack.FindProperty("laserWarning").objectReferenceValue = laserWarning;
        attack.FindProperty("laserHazard").objectReferenceValue = laser;
        attack.FindProperty("floorBreakWarning").objectReferenceValue = floorWarning;
        attack.FindProperty("breakableFloor").objectReferenceValue = breakable;
        attack.FindProperty("recoveryBeat").floatValue = .7f;
        attack.FindProperty("warningBeat").floatValue = 1f;
        attack.FindProperty("attackBeat").floatValue = .6f;
        Transform runnerTransform;
        if (solo)
        {
            CChapterSoloTestPlayer player = Object.FindFirstObjectByType<CChapterSoloTestPlayer>();
            runnerTransform = player ? player.transform : null;
            if (runnerTransform) runnerTransform.position = new Vector3(2f, -.95f, 0f);
            GameObject goal = GameObject.Find("Solo Test Goal");
            SetGoal(goal, new Vector3(157f, -.55f, 0f));
            FollowCamera(runnerTransform, boss ? boss.transform : null, true);
        }
        else
        {
            SharedCharacterNetworkController player = Object.FindFirstObjectByType<SharedCharacterNetworkController>();
            runnerTransform = player ? player.transform : null;
            if (runnerTransform) runnerTransform.position = new Vector3(2f, -.95f, 0f);
            GameObject goal = GameObject.Find("Goal_Clear");
            if (!goal) { goal = new GameObject("Goal_Clear"); SceneManager.MoveGameObjectToScene(goal, scene); }
            SetGoal(goal, new Vector3(157f, -.55f, 0f));
            FollowCamera(runnerTransform, boss ? boss.transform : null, false);
        }
        attack.FindProperty("phaseProgress").objectReferenceValue = runnerTransform;
        GameObject weakpoint = Box(boss ? boss.transform : root, "C4 Boss Weakpoint", 0f, 3.2f, 1.2f, 1.2f,
            new Color(1f, .82f, .12f), 12, sprite, false);
        if (boss) weakpoint.transform.localPosition = new Vector3(0f, 3.2f, 0f);
        attack.FindProperty("weakPoint").objectReferenceValue = weakpoint;
        attack.ApplyModifiedPropertiesWithoutUndo();
        weakpoint.SetActive(false);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void RemoveOldLayout()
    {
        string[] roots = { "C4 Start Runway", "C4 Breakable Floor Section", "C4 Runway After Break", "C4 Cannon Pad 01",
            "C4 Cannon Pad 02", "C4 Cannon Pad 03", "C4 Projectile Warning", "C4 Projectile Volley", "C4 Laser Warning",
            "C4 Laser Sweep", "C4 Floor Break Warning", "C4 Four Phase Boss Chase Layout", "C4 Boss Weakpoint" };
        foreach (string n in roots) { GameObject go = GameObject.Find(n); if (go) Object.DestroyImmediate(go); }
    }

    private static void Floor(Transform root, float start, float width, Sprite sprite)
    {
        GameObject floor = Box(root, "C4 Route Floor", start + width * .5f, FloorY, width, .35f, new Color(.31f, .27f, .31f), 2, sprite, true);
        MakeOneWayPlatform(floor);
        Box(root, "C4 Ember Edge", start + width * .5f, FloorY + .18f, width, .07f, new Color(.96f, .36f, .18f), 3, sprite, false);
    }
    private static void MakeOneWayPlatform(GameObject platform)
    {
        BoxCollider2D collider = platform.GetComponent<BoxCollider2D>();
        PlatformEffector2D effector = platform.GetComponent<PlatformEffector2D>() ?? platform.AddComponent<PlatformEffector2D>();
        if (!collider || !effector) return;
        collider.usedByEffector = true;
        effector.useOneWay = true;
    }
    private static void Warning(Transform root, string name, float x, Sprite sprite)
    {
        Box(root, name, x, FloorY + .38f, 2.7f, .12f, new Color(1f, .15f, .1f), 8, sprite, false);
    }
    private static GameObject Box(Transform root, string name, float x, float y, float w, float h, Color c, int order, Sprite sprite, bool collider)
    {
        GameObject g = new(name); g.transform.SetParent(root, false); g.transform.position = new Vector3(x, y, 0f);
        g.transform.localScale = new Vector3(w, h, 1f); SpriteRenderer r = g.AddComponent<SpriteRenderer>();
        r.sprite = sprite; r.color = c; r.sortingOrder = order; if (collider) g.AddComponent<BoxCollider2D>(); return g;
    }
    private static void AddDamageTrigger(GameObject hazard)
    {
        BoxCollider2D c = hazard.AddComponent<BoxCollider2D>(); c.isTrigger = true;
        hazard.AddComponent<StageOutcomeTrigger>();
    }
    private static void SetGoal(GameObject goal, Vector3 pos)
    {
        if (!goal) return; goal.transform.position = pos;
        BoxCollider2D c = goal.GetComponent<BoxCollider2D>() ?? goal.AddComponent<BoxCollider2D>(); c.size = new Vector2(2f, 2f); c.isTrigger = true;
        StageOutcomeTrigger outcome = goal.GetComponent<StageOutcomeTrigger>() ?? goal.AddComponent<StageOutcomeTrigger>();
        SerializedObject d = new(outcome); d.FindProperty("outcome").enumValueIndex = 1; d.ApplyModifiedPropertiesWithoutUndo();
    }
    private static void FollowCamera(Transform target, Transform boss, bool solo)
    {
        if (!target || !boss) return;
        Camera cam = Camera.main; if (!cam) cam = Object.FindFirstObjectByType<Camera>(); if (!cam) return;
        cam.orthographic = true;
        cam.orthographicSize = 7f;
        StageCameraFollow formalFollow = cam.GetComponent<StageCameraFollow>();
        if (formalFollow) formalFollow.enabled = false;
        CChapterSoloCamera soloFollow = cam.GetComponent<CChapterSoloCamera>();
        if (soloFollow) soloFollow.enabled = false;
        CChapterSoloCamera follow = cam.GetComponent<CChapterSoloCamera>() ?? cam.gameObject.AddComponent<CChapterSoloCamera>();
        follow.enabled = true;
        SerializedObject data = new(follow);
        data.FindProperty("target").objectReferenceValue = target;
        data.FindProperty("secondaryTarget").objectReferenceValue = boss;
        data.FindProperty("offset").vector2Value = new Vector2(0f, 0.8f);
        data.FindProperty("keepTargetsInFrame").boolValue = true;
        data.FindProperty("horizontalPadding").floatValue = 2f;
        data.FindProperty("verticalPadding").floatValue = 1.5f;
        data.FindProperty("minimumOrthographicSize").floatValue = 7f;
        data.FindProperty("followVertical").boolValue = true;
        data.ApplyModifiedPropertiesWithoutUndo();
    }
}
#endif
