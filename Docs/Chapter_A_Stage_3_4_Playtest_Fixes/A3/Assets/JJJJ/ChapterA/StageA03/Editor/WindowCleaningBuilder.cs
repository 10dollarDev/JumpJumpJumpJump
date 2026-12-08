using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JJJJ.ChapterA.StageA03
{
    public static class WindowCleaningBuilder
    {
        const string Source = "Assets/JJJJ/ChapterA/StageA03";
        const string Generated = Source + "/Generated";
        const float Scale = .01f;
        const float WidthScale = 1.34f;
        const float HeightScale = 1.25f;
        const float ChickDisplayScale = .82f;
        static readonly Color Platform = new Color(.37f, .24f, .17f);
        static readonly Color Glass = new Color(.66f, .84f, .79f);
        static readonly Color[] Colors =
        {
            new Color(.69f, .23f, .22f), new Color(.18f, .46f, .67f),
            new Color(.81f, .59f, .13f), new Color(.20f, .51f, .29f),
        };

        [Serializable] sealed class Layout
        {
            public Reference referenceCoordinates;
            public float timeLimitSeconds;
            public Data[] windows;
        }

        [Serializable] sealed class Reference { public float leftReturnX, rightTurnX, platformThickness; }
        [Serializable] sealed class Data
        {
            public string id;
            public bool returnAtFloor;
            public Segment[] platforms, walls;
            public Stain[] stains;
            public Badge[] refills;
            public WindowCleaningLocalPreview.GuideJump[] guide;
        }
        [Serializable] sealed class Segment { public float leftX, rightX, bottomY, topY; }
        [Serializable] sealed class Stain { public float x, y; public int requiredContacts; }
        [Serializable] sealed class Badge { public float x, y; public int preferredPlayerSlot; }

        [MenuItem("Tools/JJJJ/A-3/Create Wide Stage Prefab")]
        static void CreatePrefab()
        {
            PrepareAssets();
            WindowCleaningStage stage = BuildStage();
            try
            {
                string path = AssetDatabase.GenerateUniqueAssetPath(Generated + "/A03_WindowCleaning_Wide.prefab");
                Selection.activeObject = PrefabUtility.SaveAsPrefabAsset(stage.gameObject, path);
            }
            finally { UnityEngine.Object.DestroyImmediate(stage.gameObject); }
        }

        [MenuItem("Tools/JJJJ/A-3/Create Wide Local Playtest Scene")]
        static void CreatePreview()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            PrepareAssets();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            WindowCleaningStage stage = BuildStage();
            float width = stage.RightTurn.position.x - stage.LeftReturn.position.x;

            GameObject cameraObject = new GameObject("Fixed camera");
            Camera camera = cameraObject.AddComponent<Camera>();
            cameraObject.tag = "MainCamera";
            cameraObject.transform.position = new Vector3(width / 2, 1.89f * HeightScale, -10);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.94f, .91f, .83f);
            camera.orthographic = true;
            // Fit the full frame with some breathing room at a 16:9 Game view.
            float frameWidth = width + .62f * WidthScale;
            camera.orthographicSize = frameWidth / (2f * (16f / 9f) * .92f);

            Transform chick = Child(new GameObject("Preview movement").transform, "Preview chick", Vector2.zero);
            chick.localScale = Vector3.one * ChickDisplayScale;
            Sprite circle = AssetDatabase.LoadAssetAtPath<Sprite>(Source + "/Round.png");
            Mark(chick, "Body", new Vector2(0, .27f), new Vector2(.46f, .51f), new Color(1, .79f, .23f), circle, 8);
            Mark(chick, "Bib", new Vector2(-.04f, .15f), new Vector2(.32f, .19f), Colors[1], circle, 9);
            Mark(chick, "Eye", new Vector2(.10f, .35f), new Vector2(.055f, .055f), Platform, circle, 9);
            Mark(chick, "Squeegee", new Vector2(.17f * WidthScale, .29f * HeightScale) / ChickDisplayScale, new Vector2(.15f, .045f), Color.white, null, 9);

            WindowCleaningLocalPreview preview = chick.parent.gameObject.AddComponent<WindowCleaningLocalPreview>();
            preview.stage = stage;
            preview.chick = chick;
            Data[] windows = ReadLayout().windows;
            preview.guides = Array.ConvertAll(windows, w => new WindowCleaningLocalPreview.GuidePane { jumps = w.guide });
            string path = AssetDatabase.GenerateUniqueAssetPath(Generated + "/A03_WindowCleaning_WidePreview.unity");
            EditorSceneManager.SaveScene(scene, path);
            Selection.activeGameObject = stage.gameObject;
        }

        static void PrepareAssets()
        {
            if (!AssetDatabase.IsValidFolder(Generated))
                AssetDatabase.CreateFolder(Source, "Generated");

            foreach (string name in new[] { "Round", "Square" })
            {
                string path = Source + "/" + name + ".png";
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                if (importer.textureType == TextureImporterType.Sprite && importer.spritePixelsPerUnit == 32
                    && importer.spriteImportMode == SpriteImportMode.Single) continue;
                importer.textureType = TextureImporterType.Sprite;
                importer.spritePixelsPerUnit = 32;
                importer.spriteImportMode = SpriteImportMode.Single;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }
        }

        static Layout ReadLayout()
        {
            TextAsset source = AssetDatabase.LoadAssetAtPath<TextAsset>(Source + "/A3_Window_Layout.json");
            return JsonUtility.FromJson<Layout>(source.text);
        }

        static WindowCleaningStage BuildStage()
        {
            Layout layout = ReadLayout();
            if (layout.windows.Length != 5)
                throw new InvalidOperationException("A-3 requires five windows.");

            float origin = layout.referenceCoordinates.leftReturnX;
            float width = (layout.referenceCoordinates.rightTurnX - origin) * Scale;
            GameObject root = new GameObject("A03 Window Cleaning Wide");
            root.transform.localScale = new Vector3(WidthScale, HeightScale, 1f);
            WindowCleaningStage stage = root.AddComponent<WindowCleaningStage>();
            Transform common = Child(root.transform, "Common geometry", Vector2.zero);
            Transform spawn = Child(common, "Spawn feet", Vector2.zero);
            Transform left = Child(common, "Left return feet", Vector2.zero);
            Transform right = Child(common, "Right turn feet", new Vector2(width, 0));
            Mark(common, "Window glass", new Vector2(width / 2, 1.63f), new Vector2(width + .49f, 3.26f), Glass, null, -8);
            Mark(common, "Window frame top", new Vector2(width / 2, 3.30f), new Vector2(width + .62f, .10f), Platform, null, -1);
            Solid(common, "Floor", new Vector2(width / 2, -.23f), new Vector2(width + .62f, .46f));
            Solid(common, "Left wall", new Vector2(-.27f, 1.63f), new Vector2(.10f, 3.26f));
            Solid(common, "Right wall", new Vector2(width + .27f, 1.63f), new Vector2(.10f, 3.26f));

            Sprite circle = AssetDatabase.LoadAssetAtPath<Sprite>(Source + "/Round.png");
            var panes = new WindowCleaningStage.Pane[layout.windows.Length];
            for (int i = 0; i < panes.Length; i++)
            {
                Data data = layout.windows[i];
                Transform pane = Child(root.transform, "Window " + data.id, Vector2.zero);
                var solids = new Collider2D[data.platforms.Length + data.walls.Length];
                int count = 0;
                foreach (Segment p in data.platforms)
                {
                    solids[count] = SegmentBox(pane, "Platform " + (count + 1), p, p.topY - layout.referenceCoordinates.platformThickness, origin);
                    count++;
                }
                int wallIndex = 0;
                foreach (Segment wall in data.walls)
                    solids[count++] = SegmentBox(pane, "Inner wall " + (++wallIndex), wall, wall.bottomY, origin);

                var stains = new WindowCleaningStage.Target[data.stains.Length];
                for (int j = 0; j < stains.Length; j++)
                {
                    Stain s = data.stains[j];
                    Transform point = Child(pane, "Stain " + (char)('A' + j), Point(s.x, s.y, origin) + Vector2.up * .29f);
                    SpriteRenderer sprite = Mark(point, "Visual", Vector2.zero,
                        new Vector2(.28f, .20f), s.requiredContacts == 1 ? Colors[2] : new Color(.55f, .32f, .15f), circle, 3);
                    stains[j] = new WindowCleaningStage.Target
                    {
                        point = point, visual = sprite, requiredContacts = s.requiredContacts,
                        radii = new Vector2(.14f, .10f),
                    };
                }

                var refills = new WindowCleaningStage.Refill[data.refills.Length];
                for (int j = 0; j < refills.Length; j++)
                {
                    Badge badge = data.refills[j];
                    int slot = badge.preferredPlayerSlot - 1;
                    Transform point = Child(pane, "Refill player " + (slot + 1), Point(badge.x, badge.y, origin));
                    Mark(point, "Badge", new Vector2(0, .29f), new Vector2(.26f, .26f), Colors[slot], null, 4);
                    Mark(point, "Vertical cross", new Vector2(0, .29f), new Vector2(.04f, .13f), Color.white, null, 5);
                    Mark(point, "Horizontal cross", new Vector2(0, .29f), new Vector2(.13f, .04f), Color.white, null, 5);
                    refills[j] = new WindowCleaningStage.Refill
                    {
                        point = point, playerSlot = slot, halfSize = new Vector2(.19f, .14f),
                    };
                }
                panes[i] = new WindowCleaningStage.Pane
                {
                    root = pane.gameObject, returnAtFloor = data.returnAtFloor, solids = solids,
                    stains = stains, refills = refills,
                };
                pane.gameObject.SetActive(i == 0);
            }
            stage.Configure(layout.timeLimitSeconds, spawn, left, right, panes);
            return stage;
        }

        static Vector2 Point(float x, float y, float origin) => new Vector2((x - origin) * Scale, y * Scale);

        static Collider2D SegmentBox(Transform parent, string name, Segment s, float bottom, float origin) =>
            Solid(parent, name, Point((s.leftX + s.rightX) / 2, (bottom + s.topY) / 2, origin),
                new Vector2(s.rightX - s.leftX, s.topY - bottom) * Scale);

        static Transform Child(Transform parent, string name, Vector2 position)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = position;
            return t;
        }

        static Collider2D Solid(Transform parent, string name, Vector2 position, Vector2 size)
        {
            Transform t = Child(parent, name, position);
            BoxCollider2D box = t.gameObject.AddComponent<BoxCollider2D>();
            box.size = size;
            Mark(t, "Visual", Vector2.zero, size, Platform, null, 0);
            return box;
        }

        static SpriteRenderer Mark(Transform parent, string name, Vector2 pos, Vector2 size, Color tint, Sprite sprite, int order)
        {
            Transform t = Child(parent, name, pos);
            t.localScale = new Vector3(size.x, size.y, 1);
            SpriteRenderer r = t.gameObject.AddComponent<SpriteRenderer>();
            r.sprite = sprite != null ? sprite : AssetDatabase.LoadAssetAtPath<Sprite>(Source + "/Square.png");
            r.color = tint;
            r.sortingOrder = order;
            return r;
        }
    }
}
