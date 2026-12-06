using System.Collections.Generic;
using UnityEngine;
using JumpJumpJumpJump.Networking;

namespace JumpJumpJumpJump.ChapterC
{
    /// <summary>Sketch-driven C-1 dungeon layout and Sphinx timing cues.</summary>
    public sealed class C1RuinStageController : MonoBehaviour
    {
        private const float FloorY = -1.5f;
        private static readonly Color Stone = new(.24f, .23f, .28f);
        private static readonly Color Trim = new(.58f, .39f, .2f);
        private static readonly Color Danger = new(.96f, .31f, .12f);
        private static readonly Color Rune = new(1f, .82f, .18f);
        [SerializeField] private Sprite blockoutSprite;

        private readonly List<Transform> risingSpikes = new();
        private readonly List<Vector3> spikeRestPositions = new();
        private readonly List<Transform> spikeTips = new();
        private readonly List<Vector3> spikeTipRestPositions = new();
        private readonly List<Transform> movingRocks = new();
        private readonly List<Vector3> rockStarts = new();
        private readonly List<float> rockEndXs = new();
        private readonly List<bool> rockPassed = new();
        private readonly List<bool> rockFalling = new();
        private readonly List<bool> rockRolling = new();
        private readonly List<Transform> movingCeilings = new();
        private readonly List<Vector3> ceilingRestPositions = new();
        private readonly List<Transform> movingWalls = new();
        private readonly List<Vector3> wallRestPositions = new();
        private readonly List<Transform> movingFloors = new();
        private readonly List<Vector3> movingFloorRestPositions = new();
        private readonly List<Transform> movingPlatforms = new();
        private readonly List<Vector3> platformRestPositions = new();
        private readonly List<C1JumpRefillPickup> refillPickups = new();

        private bool actorBound;
        private SharedCharacterNetworkController player;
        private CChapterSoloTestPlayer soloPlayer;
        private DungeonNpcGuide guide;
        private Transform actor;
        private float lastCue = -1f;
        private bool started;

        private void Awake()
        {
            DisableFarmBlockout();
            player = FindFirstObjectByType<SharedCharacterNetworkController>();
            soloPlayer = FindFirstObjectByType<CChapterSoloTestPlayer>();
            guide = DungeonNpcGuide.Active;
            Transform savedRoot = GameObject.Find("C1_Ruin_Blockout")?.transform;
            if (savedRoot) BindSavedStage(savedRoot);
            else BuildStage();
            if (player) player.StageStateChanged += OnStageStateChanged;
            if (soloPlayer) soloPlayer.Retrying += ResetHazards;
        }

        private void Update()
        {
            if (!guide) guide = DungeonNpcGuide.Active;
            if (!actorBound && guide && actor)
            {
                guide.SetNpcActor(actor);
                actorBound = true;
            }

            bool playing = player ? player.Phase == SharedGamePhase.Playing : soloPlayer && soloPlayer.IsPlaying;
            if (!playing) return;
            float x = player ? player.transform.position.x : soloPlayer.transform.position.x;

            if (!started && x > -.2f)
            {
                started = true;
                Say("스핑크스", "여기에 들어오려는 자는 시험을 통과해야 한다. 내 말을 듣고, 때를 맞춰 뛰어라.", 4.5f);
            }

            CueAt(x, 10.8f, "첫 시험이다. 바닥의 가시가 솟는다! 박자를 맞춰 두 번 뛰어라!");
            CueAt(x, 22.5f, "다시 가시다! 두 번 이어서 뛰어!");
            CueAt(x, 31.5f, "위에서 바위가 떨어진다! 착지한 뒤 굴러가는 박자를 보고 뛰어!");
            CueAt(x, 64.5f, "움직이는 벽과 바닥이다! 낭떠러지를 넘고, 천장 높이를 살펴라!");
            CueAt(x, 82f, "마지막 복합 관문이다! 가시와 바위, 움직이는 벽을 차례로 넘어라!");

            for (int i = 0; i < risingSpikes.Count; i++)
            {
                float progress = Mathf.InverseLerp(spikeRestPositions[i].x - 1.7f,
                    spikeRestPositions[i].x - .55f, x);
                float rise = Mathf.SmoothStep(0f, 1f, progress);
                risingSpikes[i].position = spikeRestPositions[i] + Vector3.up * (.42f * rise);
            }
            for (int i = 0; i < spikeTips.Count; i++)
            {
                float progress = Mathf.InverseLerp(spikeTipRestPositions[i].x - 1.7f,
                    spikeTipRestPositions[i].x - .55f, x);
                spikeTips[i].position = spikeTipRestPositions[i] + Vector3.up * (.62f * Mathf.SmoothStep(0f, 1f, progress));
            }
            for (int i = 0; i < movingCeilings.Count; i++)
            {
                float distance = Mathf.Abs(x - ceilingRestPositions[i].x);
                float lower = 1f - Mathf.SmoothStep(.7f, 2.6f, distance);
                movingCeilings[i].position = ceilingRestPositions[i] + Vector3.down * (.38f * lower);
            }
            for (int i = 0; i < movingWalls.Count; i++)
            {
                float open = Mathf.PingPong(Time.time * 1.25f + i * .7f, 1f);
                movingWalls[i].position = wallRestPositions[i] + Vector3.up * Mathf.SmoothStep(0f, 1f, open) * 2.35f;
            }
            for (int i = 0; i < movingFloors.Count; i++)
            {
                float offset = Mathf.PingPong(Time.time * 1.5f, .8f) - .4f;
                movingFloors[i].position = movingFloorRestPositions[i] + Vector3.up * offset;
            }
            for (int i = 0; i < movingPlatforms.Count; i++)
            {
                float offset = Mathf.PingPong(Time.time * 3f, 8f) - 4f;
                movingPlatforms[i].position = platformRestPositions[i] + Vector3.right * offset;
            }
            for (int i = 0; i < movingRocks.Count; i++)
            {
                Transform rock = movingRocks[i];
                Vector3 landingPoint = rockStarts[i];
                if (rockPassed[i])
                {
                    rock.gameObject.SetActive(false);
                    continue;
                }

                if (!rock.gameObject.activeSelf)
                {
                    if (x < landingPoint.x - 6f) continue;
                    rock.gameObject.SetActive(true);
                    rock.position = new Vector3(landingPoint.x, landingPoint.y + 6.5f, landingPoint.z);
                    rockFalling[i] = true;
                    rockRolling[i] = false;
                }

                if (rockFalling[i])
                {
                    rock.position = Vector3.MoveTowards(rock.position, landingPoint, 5f * Time.deltaTime);
                    if (rock.position.y <= landingPoint.y + .02f)
                    {
                        rock.position = landingPoint;
                        rockFalling[i] = false;
                        rockRolling[i] = true;
                    }
                }
                else if (rockRolling[i])
                {
                    rock.position += Vector3.right * (2f * Time.deltaTime);
                    if (rock.position.x >= rockEndXs[i])
                    {
                        rockPassed[i] = true;
                        rockRolling[i] = false;
                        rock.gameObject.SetActive(false);
                    }
                }
                rock.Rotate(0f, 0f, -210f * Time.deltaTime);
            }
        }

        private void CueAt(float x, float threshold, string line)
        {
            if (lastCue >= threshold || x < threshold) return;
            lastCue = threshold;
            Say("스핑크스", line, 3.6f);
        }

        private void Say(string speaker, string line, float seconds)
        {
            if (!guide) guide = DungeonNpcGuide.Active;
            if (guide) guide.ShowDialogue(speaker, line, seconds);
        }

        private void BindSavedStage(Transform root)
        {
            foreach (Transform item in root.GetComponentsInChildren<Transform>(true))
            {
                switch (item.name)
                {
                    case "Sphinx Guide (Blockout)": actor = item; break;
                    case "Rising Spike Hazard": risingSpikes.Add(item); spikeRestPositions.Add(item.position); break;
                    case "Stone Spike Tip": spikeTips.Add(item); spikeTipRestPositions.Add(item.position); break;
                    case "Low Moving Ceiling": movingCeilings.Add(item); ceilingRestPositions.Add(item.position); break;
                    case "C1 Moving Wall": movingWalls.Add(item); wallRestPositions.Add(item.position); break;
                    case "C1 Moving Floor": movingFloors.Add(item); movingFloorRestPositions.Add(item.position); break;
                    case "C1 Moving Platform": movingPlatforms.Add(item); platformRestPositions.Add(item.position); break;
                    case "Rolling Boulder Hazard":
                        movingRocks.Add(item);
                        rockStarts.Add(item.position);
                        rockEndXs.Add(item.position.x < 90f ? 60f : 102f);
                        rockPassed.Add(false);
                        rockFalling.Add(false);
                        rockRolling.Add(false);
                        item.gameObject.SetActive(false);
                        break;
                }
                C1JumpRefillPickup pickup = item.GetComponent<C1JumpRefillPickup>();
                if (pickup) refillPickups.Add(pickup);
            }
        }

        private void BuildStage()
        {
            Transform root = new GameObject("C1_Ruin_Blockout").transform;
            MakeBox(root, "Ruin Back Wall", 58f, 1.6f, 124f, 12f, new Color(.12f, .105f, .15f), -8, false);
            for (int x = 0; x <= 120; x += 4)
            {
                MakeBox(root, "Distant Arch", x, 1.2f, 6f, 5.8f, new Color(.18f, .14f, .21f), -7, false);
                MakeBox(root, "Ruin Pillar", x, 1.55f, .34f, 6.1f, new Color(.22f, .19f, .27f), -6, false);
                MakeBox(root, "Pillar Cap", x, 4.55f, .72f, .18f, Trim, -5, false);
                MakeBox(root, "Wall Torch", x + 1.8f, 2.1f, .16f, .55f, new Color(.95f, .35f, .08f), -4, false);
            }

            // Four connected sections follow the C-1 brief across approximately 120 units.
            Floor(root, -3f, 63f, FloorY);
            Floor(root, 63f, 14f, FloorY);
            Floor(root, 81f, 21f, FloorY);
            Floor(root, 110f, 10f, FloorY);
            BuildSphinx(root);

            // 1) Two three-spike groups, each taught as a two-jump rhythm.
            BuildSpike(root, 14.2f, .82f);
            BuildSpike(root, 15.35f, .82f);
            BuildSpike(root, 16.5f, .82f);
            BuildSpike(root, 26.5f, .9f);
            BuildSpike(root, 27.65f, .9f);
            BuildSpike(root, 28.8f, .9f);

            // 2) Rocks fall from their chutes, roll forward, and drop into the cliff.
            BuildRefill(root, 32f);
            BuildBoulder(root, 40f);
            BuildBoulder(root, 46f);
            BuildBoulder(root, 52f);
            BuildBoulder(root, 56f);

            // 3) Moving floor and ceiling create a low jump window and a short pit.
            BuildRefill(root, 64f);
            BuildMovingWall(root, 69f);
            BuildCeiling(root, 74f, 3.4f, .15f);
            BuildMovingFloor(root, 79f, 3.4f);
            BuildRefill(root, 78f);

            // 4) Composite gate: spikes, moving terrain, and another rock wave.
            BuildSpike(root, 88f, .9f);
            BuildSpike(root, 89.2f, .9f);
            BuildSpike(root, 90.4f, .9f);
            BuildMovingWall(root, 94f);
            BuildBoulder(root, 97f, 102f);
            BuildBoulder(root, 100f, 102f);
            BuildCeiling(root, 98.5f, 2.8f, .15f);
            BuildMovingPlatform(root, 106f);
            BuildRefill(root, 107f);
            MakeBox(root, "C1 Goal Marker", 117f, -.15f, .18f, 3.2f, new Color(.25f, .95f, .65f), 5, false);
        }

        private void BuildSphinx(Transform root)
        {
            actor = new GameObject("Sphinx Guide (Blockout)").transform;
            actor.SetParent(root, true);
            MakeBox(actor, "Sphinx Body", 3f, -.35f, 1.55f, .85f, new Color(.57f, .38f, .2f), 2, false);
            MakeBox(actor, "Sphinx Head", 3f, .42f, .68f, .8f, new Color(.75f, .55f, .3f), 3, false);
            MakeBox(actor, "Sphinx Headdress", 3f, .9f, 1.05f, .22f, Trim, 4, false);
            MakeBox(actor, "Sphinx Eye", 3.22f, .5f, .09f, .09f, new Color(1f, .72f, .2f), 5, false);
        }

        private void Floor(Transform root, float start, float width, float y)
        {
            float center = start + width * .5f;
            MakeBox(root, "Ruin Floor", center, y, width, .3f, Stone, 1, true);
            MakeBox(root, "Floor Inlay", center, y + .16f, width, .07f, Trim, 2, false);
        }

        private void BuildSpike(Transform root, float x, float width)
        {
            Transform hazard = MakeBox(root, "Rising Spike Hazard", x, FloorY - .02f, width, .24f, Danger, 4, true);
            hazard.GetComponent<Collider2D>().isTrigger = true;
            hazard.gameObject.AddComponent<StageOutcomeTrigger>();
            risingSpikes.Add(hazard);
            spikeRestPositions.Add(hazard.position);
            for (float px = x - width * .32f; px <= x + width * .32f + .01f; px += width * .32f)
            {
                Transform tip = MakeBox(root, "Stone Spike Tip", px, FloorY - .25f, .16f, .5f,
                    new Color(.92f, .74f, .68f), 5, false);
                tip.rotation = Quaternion.Euler(0f, 0f, 45f);
                spikeTips.Add(tip);
                spikeTipRestPositions.Add(tip.position);
            }
        }

        private void BuildMovingWall(Transform root, float x)
        {
            Transform wall = MakeBox(root, "C1 Moving Wall", x, FloorY + 1.12f, .55f, 2.25f,
                new Color(.55f, .31f, .68f), 4, true);
            movingWalls.Add(wall);
            wallRestPositions.Add(wall.position);
            MakeBox(root, "Moving Wall Rune", x, FloorY + 2.35f, .9f, .14f, Rune, 5, false);
        }

        private void BuildRefill(Transform root, float x)
        {
            Transform item = MakeBox(root, "C1 Jump Refill", x, FloorY + .82f, .48f, .48f, Rune, 7, false);
            item.rotation = Quaternion.Euler(0f, 0f, 45f);
            CircleCollider2D trigger = item.gameObject.AddComponent<CircleCollider2D>();
            trigger.isTrigger = true;
            item.gameObject.AddComponent<C1JumpRefillPickup>();
            refillPickups.Add(item.GetComponent<C1JumpRefillPickup>());
        }

        private void BuildBoulder(Transform root, float x, float fallOffX = 60f)
        {
            GameObject go = new("Rolling Boulder Hazard");
            go.transform.SetParent(root, true);
            go.transform.position = new Vector3(x, FloorY + .95f, 0f);
            go.transform.localScale = new Vector3(1.6f, 1.6f, 1f);
            SpriteRenderer sprite = go.AddComponent<SpriteRenderer>();
            sprite.sprite = WhiteSprite();
            sprite.color = new Color(.48f, .45f, .42f);
            sprite.sortingOrder = 6;
            CircleCollider2D collider = go.AddComponent<CircleCollider2D>();
            collider.isTrigger = true;
            collider.radius = .5f;
            go.AddComponent<StageOutcomeTrigger>();
            MakeBox(root, "Boulder Drop Chute", x, 4.9f, 1.05f, .16f, Trim, 5, false);
            MakeBox(root, "Boulder Chute Rail", x - .48f, 3.9f, .12f, 1.9f, Stone, 4, false);
            MakeBox(root, "Boulder Chute Rail", x + .48f, 3.9f, .12f, 1.9f, Stone, 4, false);
            MakeBox(root, "Boulder Rune", x, FloorY + .48f, .18f, .18f, Trim, 7, false);
            movingRocks.Add(go.transform);
            rockStarts.Add(go.transform.position);
            rockEndXs.Add(fallOffX);
            rockPassed.Add(false);
            rockFalling.Add(false);
            rockRolling.Add(false);
            go.SetActive(false);
        }

        private void BuildCeiling(Transform root, float x, float width, float undersideY)
        {
            Transform roof = MakeBox(root, "Low Moving Ceiling", x, undersideY + 1.05f, width, 2.1f,
                new Color(.33f, .27f, .38f), 3, true);
            MakeBox(root, "Ceiling Gold Edge", x, undersideY, width, .14f, Trim, 4, false);
            movingCeilings.Add(roof);
            ceilingRestPositions.Add(roof.position);
        }

        private void BuildMovingPlatform(Transform root, float x)
        {
            Transform platform = MakeBox(root, "C1 Moving Platform", x, FloorY + .32f, 4f, .24f,
                new Color(.48f, .45f, .62f), 3, true);
            movingPlatforms.Add(platform);
            platformRestPositions.Add(platform.position);
        }

        private void BuildMovingFloor(Transform root, float x, float width)
        {
            Transform platform = MakeBox(root, "C1 Moving Floor", x, FloorY + .32f, width, .24f,
                new Color(.48f, .45f, .62f), 3, true);
            movingFloors.Add(platform);
            movingFloorRestPositions.Add(platform.position);
        }

        private Transform MakeBox(Transform parent, string name, float x, float y, float width, float height,
            Color color, int order, bool solid)
        {
            GameObject go = new(name);
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(x, y, 0f);
            go.transform.localScale = new Vector3(width, height, 1f);
            SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = WhiteSprite();
            renderer.color = color;
            renderer.sortingOrder = order;
            if (solid) go.AddComponent<BoxCollider2D>();
            return go.transform;
        }

        private Sprite WhiteSprite()
        {
            if (blockoutSprite) return blockoutSprite;
            Texture2D texture = Texture2D.whiteTexture;
            blockoutSprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                new Vector2(.5f, .5f), 1f);
            return blockoutSprite;
        }

        private void OnStageStateChanged()
        {
            if (player && player.Phase == SharedGamePhase.Retrying) ResetHazards();
        }

        private void ResetHazards()
        {
            started = false;
            lastCue = -1f;
            for (int i = 0; i < risingSpikes.Count; i++) risingSpikes[i].position = spikeRestPositions[i];
            for (int i = 0; i < spikeTips.Count; i++) spikeTips[i].position = spikeTipRestPositions[i];
            for (int i = 0; i < movingCeilings.Count; i++) movingCeilings[i].position = ceilingRestPositions[i];
            for (int i = 0; i < movingWalls.Count; i++) movingWalls[i].position = wallRestPositions[i];
            for (int i = 0; i < movingFloors.Count; i++) movingFloors[i].position = movingFloorRestPositions[i];
            for (int i = 0; i < movingPlatforms.Count; i++) movingPlatforms[i].position = platformRestPositions[i];
            for (int i = 0; i < movingRocks.Count; i++)
            {
                rockPassed[i] = false;
                rockFalling[i] = false;
                rockRolling[i] = false;
                movingRocks[i].position = rockStarts[i];
                movingRocks[i].rotation = Quaternion.identity;
                movingRocks[i].gameObject.SetActive(false);
            }
            for (int i = 0; i < refillPickups.Count; i++) refillPickups[i].ResetForAttempt();
        }

        private void OnDestroy()
        {
            if (player) player.StageStateChanged -= OnStageStateChanged;
            if (soloPlayer) soloPlayer.Retrying -= ResetHazards;
        }

        private static void DisableFarmBlockout()
        {
            string[] oldRoots = { "Terrain_01", "Obstacles_01", "Farm Art", "Farm Sky", "Yellow_Pickup",
                "Green_Pickup", "Blue_Pickup", "Red_Pickup" };
            foreach (string rootName in oldRoots)
            {
                GameObject old = GameObject.Find(rootName);
                if (old) old.SetActive(false);
            }
        }

#if UNITY_EDITOR
        /// <summary>Rebuilds the saved editor blockout from the current C-1 sketch layout.</summary>
        public void RebuildStageForEditor()
        {
            Transform oldRoot = GameObject.Find("C1_Ruin_Blockout")?.transform;
            if (oldRoot) DestroyImmediate(oldRoot.gameObject);
            risingSpikes.Clear(); spikeRestPositions.Clear(); spikeTips.Clear(); spikeTipRestPositions.Clear();
            movingRocks.Clear(); rockStarts.Clear(); rockEndXs.Clear(); rockPassed.Clear(); rockFalling.Clear(); rockRolling.Clear();
            movingCeilings.Clear(); ceilingRestPositions.Clear();
            movingWalls.Clear(); wallRestPositions.Clear(); movingFloors.Clear(); movingFloorRestPositions.Clear();
            movingPlatforms.Clear(); platformRestPositions.Clear(); refillPickups.Clear();
            BuildStage();
            UnityEditor.EditorUtility.SetDirty(this);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }
#endif
    }
}
