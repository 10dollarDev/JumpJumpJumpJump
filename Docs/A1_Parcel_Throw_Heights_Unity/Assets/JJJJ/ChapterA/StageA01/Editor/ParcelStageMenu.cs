using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JJJJ.ChapterA.StageA01
{
    internal static class ParcelStageMenu
    {
        private const string Directory = "Assets/JJJJ/ChapterA/StageA01";
        private const string ScenePath = Directory + "/CA_S01_ParcelPreview.unity";
        private const string SpritePath = Directory + "/ParcelPreviewPixel.asset";

        [MenuItem("Tools/JJJJ/Chapter A/Open Stage 1 Preview")]
        private static void Open()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                return;
            }

            Sprite sprite = GetOrCreatePixel();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camera = new GameObject("Stage camera").AddComponent<Camera>();
            camera.transform.position = new Vector3(4.6f, 1.46f, -10);
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.orthographicSize = 2.75f;
            camera.backgroundColor = new Color32(239, 232, 210, 255);

            var layout = new GameObject("Workshop");
            Tile("Ground", layout.transform, sprite, 4.6f, -0.38f, 9.2f, 0.76f, 0x7F8D74);
            Tile("Refill", layout.transform, sprite, 0.71f, 0.01f, 0.33f, 0.05f, 0x307D59, 1);
            Tile("Launcher", layout.transform, sprite, 0.26f, 0.98f, 0.31f, 0.46f, 0x78674D);
            Tile("Left wall", layout.transform, sprite, 0.48f, 0.24f, 0.04f, 0.48f, 0x685D4B);
            var barrier = Tile("Return barrier", layout.transform, sprite, 7.68f, 0.21f, 0.04f, 0.42f, 0x685D4B);
            var goal = Tile("Finish", layout.transform, sprite, 8.61f, 0.36f, 0.25f, 0.72f, 0x3A8A68);

            var truck = new GameObject("Truck");
            Tile("Cargo bed", truck.transform, sprite, 7.18f, 0.695f, 0.70f, 0.09f, 0x845E44);
            Tile("Cargo lip", truck.transform, sprite, 6.81f, 0.78f, 0.04f, 0.16f, 0x845E44);
            Tile("Cab", truck.transform, sprite, 7.99f, 0.74f, 0.46f, 0.65f, 0xCA7738);
            Tile("Window", truck.transform, sprite, 8.05f, 0.90f, 0.21f, 0.22f, 0xB6CFCA, 1);
            Tile("Chassis", truck.transform, sprite, 7.63f, 0.34f, 1.19f, 0.16f, 0x795848);
            Tile("Rear wheel", truck.transform, sprite, 7.14f, 0.19f, 0.20f, 0.20f, 0x43544A);
            Tile("Front wheel", truck.transform, sprite, 8.00f, 0.19f, 0.20f, 0.20f, 0x43544A);

            var runner = new GameObject("Runner");
            runner.transform.position = new Vector3(0.60f, 0, 0);
            Tile("Body", runner.transform, sprite, 0, 0.16f, 0.24f, 0.32f, 0xEAB846, 2);
            Tile("Eye", runner.transform, sprite, 0.07f, 0.23f, 0.026f, 0.032f, 0x443625, 3);
            Tile("Beak", runner.transform, sprite, 0.13f, 0.19f, 0.07f, 0.044f, 0xD5792E, 3);

            var box = new GameObject("Parcel");
            box.transform.position = new Vector3(0.33f, 1.06f, 0);
            Tile("Box", box.transform, sprite, 0, 0, 0.30f, 0.30f, 0xBC8050, 4);
            Tile("Tape", box.transform, sprite, 0, 0, 0.055f, 0.30f, 0xEBD099, 5);

            var stage = new GameObject("Stage A-1").AddComponent<ParcelStagePreview>();
            stage.Configure(runner.transform, box.transform, truck.transform, goal, barrier);
            goal.SetActive(false);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save " + ScenePath);
            Selection.activeObject = stage.gameObject;
        }

        private static Sprite GetOrCreatePixel()
        {
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(SpritePath))
                if (asset is Sprite existing) return existing;

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Preview solid pixel" };
            texture.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2);
            sprite.name = "Preview rectangle";
            AssetDatabase.CreateAsset(texture, SpritePath);
            AssetDatabase.AddObjectToAsset(sprite, texture);
            AssetDatabase.SaveAssets();
            return sprite;
        }

        private static GameObject Tile(string name, Transform parent, Sprite sprite, float x, float y,
            float width, float height, int rgb, int layer = 0)
        {
            var tile = new GameObject(name);
            tile.transform.SetParent(parent, false);
            tile.transform.localPosition = new Vector3(x, y, 0);
            tile.transform.localScale = new Vector3(width, height, 1);
            var visual = tile.AddComponent<SpriteRenderer>();
            visual.sprite = sprite;
            visual.color = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            visual.sortingOrder = layer;
            return tile;
        }

        [MenuItem("Tools/JJJJ/Chapter A/Verify Stage 1 Preview")]
        private static void Verify()
        {
            var heights = ParcelStagePreview.AllHeights();
            foreach (var first in heights)
            foreach (var second in heights)
            foreach (var third in heights)
            {
                if (first == second || second == third || first == third) continue;
                VerifyOrder(new[] {first, second, third});
            }

            var retry = new ParcelStageSimulation(new[] {ParcelThrowHeight.High});
            for (int frame = 0; frame < 1100; frame++)
            {
                retry.Tick(false);
                if (retry.LastEvent == ParcelEvent.Dropped) break;
            }
            if (retry.LastEvent != ParcelEvent.Dropped)
                throw new InvalidOperationException("The idle high parcel did not drop.");
            for (int frame = 0; frame < 1100 && !retry.HasBox; frame++) retry.Tick(false);
            if (!retry.HasBox || retry.BoxFrame != 0 || retry.CurrentHeight != ParcelThrowHeight.High ||
                retry.Loaded != 0 || retry.JumpsLeft != ParcelStageSimulation.JumpLimit)
                throw new InvalidOperationException("A dropped parcel did not retry at the same height.");

            Debug.Log("Chapter A / Stage 1 preview: all six height orders and same-height retry passed.");
        }

        private static void VerifyOrder(ParcelThrowHeight[] order)
        {
            var simulation = new ParcelStageSimulation(order);
            bool firstHeader = true;
            for (int frame = 0; frame < 3200 && !simulation.Cleared; frame++)
            {
                int previousLoads = simulation.Loaded;
                simulation.Tick(ParcelStagePreview.ReplayJump(simulation));
                if (simulation.LastEvent == ParcelEvent.Dropped)
                    throw new InvalidOperationException("A parcel dropped in the replay.");
                if (firstHeader && (simulation.LastEvent == ParcelEvent.Center ||
                    simulation.LastEvent == ParcelEvent.Front || simulation.LastEvent == ParcelEvent.Back ||
                    simulation.LastEvent == ParcelEvent.Far))
                {
                    int expected = simulation.CurrentHeight == ParcelThrowHeight.High ? 2 : 1;
                    if (ParcelStageSimulation.JumpLimit - simulation.JumpsLeft != expected)
                        throw new InvalidOperationException("Unexpected first header timing.");
                    firstHeader = false;
                }
                if (simulation.Loaded == previousLoads) continue;
                if (firstHeader || simulation.JumpsLeft != 0)
                    throw new InvalidOperationException("Expected a header and exactly four jumps.");
                firstHeader = true;
            }
            if (!simulation.Cleared || simulation.Loaded != ParcelStageSimulation.LoadTarget)
                throw new InvalidOperationException("The replay did not clear Stage A-1.");
        }
    }
}
