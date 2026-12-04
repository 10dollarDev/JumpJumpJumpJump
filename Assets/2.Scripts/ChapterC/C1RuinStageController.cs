using System.Collections.Generic;
using UnityEngine;
using JumpJumpJumpJump.Networking;

namespace JumpJumpJumpJump.ChapterC
{
    /// <summary>Runtime blockout and deterministic cue/hazard sequence for C-1.</summary>
    public sealed class C1RuinStageController : MonoBehaviour
    {
        private const float FloorY = -1.5f;
        private static readonly Color Stone = new(.24f, .23f, .25f);
        private static readonly Color Trim = new(.55f, .36f, .18f);
        private static readonly Color Danger = new(.9f, .2f, .12f);
        private readonly List<Transform> risingSpikes = new();
        private readonly List<Vector3> spikeRestPositions = new();
        private readonly List<Transform> spikeTips = new();
        private readonly List<Vector3> spikeTipRestPositions = new();
        private readonly List<Transform> movingRocks = new();
        private readonly List<Vector3> rockStarts = new();
        private readonly List<bool> rockPassed = new();
        private readonly List<Transform> movingCeilings = new();
        private readonly List<Vector3> ceilingRestPositions = new();
        private Transform finalMovingFloor;
        private Vector3 finalFloorRestPosition;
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
            if (!actorBound && guide && actor) { guide.SetNpcActor(actor); actorBound = true; }
            bool playing = player ? player.Phase == SharedGamePhase.Playing : soloPlayer && soloPlayer.IsPlaying;
            if (!playing) return;
            float x = player ? player.transform.position.x : soloPlayer.transform.position.x;
            if (!started && x > -.2f)
            {
                started = true;
                Say("스핑크스", "이곳에 들어오려는 자는 시험을 통과해야 한다.", 4.2f);
            }

            CueAt(x, 6.1f, "네 발밑을 조심해라. 유적은 침입자를 환영하지 않는다. 박자에 맞춰 뛰어라.");
            CueAt(x, 13.2f, "돌이 굴러온다! 가까워지는 순간을 보고 뛰어넘어라.");
            CueAt(x, 23.1f, "앞에 무너진 바닥이 있다. 틈을 넘고, 낮아지는 천장 아래에서는 짧게 뛰어라.");
            CueAt(x, 36.2f, "두 번째 가시 구간이다. 앞선 박자를 기억해라.");
            CueAt(x, 43.4f, "바닥과 천장이 움직인다. 빈틈을 확인하고 낮게 통과해라.");
            CueAt(x, 49.8f, "마지막 관문이다! 가시, 무너지는 바닥, 날아오는 돌을 차례로 피하라.");

            for (int i = 0; i < risingSpikes.Count; i++)
            {
                float spikeX = spikeRestPositions[i].x;
                float progress = Mathf.InverseLerp(spikeX - 1.8f, spikeX - .65f, x);
                Vector3 target = spikeRestPositions[i] + Vector3.up * .36f;
                risingSpikes[i].position = Vector3.Lerp(spikeRestPositions[i], target, Mathf.SmoothStep(0, 1, progress));
            }
            for (int i = 0; i < spikeTips.Count; i++)
            {
                float spikeX = spikeTipRestPositions[i].x;
                float progress = Mathf.InverseLerp(spikeX - 1.8f, spikeX - .65f, x);
                spikeTips[i].position = spikeTipRestPositions[i] + Vector3.up * (.58f * Mathf.SmoothStep(0, 1, progress));
            }

            for (int i = 0; i < movingCeilings.Count; i++)
            {
                float distance = Mathf.Abs(x - ceilingRestPositions[i].x);
                float lower = 1f - Mathf.SmoothStep(.7f, 2.6f, distance);
                movingCeilings[i].position = ceilingRestPositions[i] + Vector3.down * (.42f * lower);
            }
            if (finalMovingFloor)
            {
                float nearPit = Mathf.InverseLerp(56.8f, 58.3f, x);
                finalMovingFloor.position = finalFloorRestPosition + Vector3.down * (.3f * Mathf.SmoothStep(0, 1, nearPit));
            }

            for (int i = 0; i < movingRocks.Count; i++)
            {
                Transform rock = movingRocks[i];
                float startX = rockStarts[i].x;
                if (x < startX - 4.2f || rockPassed[i]) { rock.gameObject.SetActive(false); continue; }
                rock.gameObject.SetActive(true);
                float elapsed = Mathf.Max(0, x - (startX - 4.2f));
                float rockX = startX - elapsed * 1.7f;
                if (rockX < x - 1.3f) { rockPassed[i] = true; rock.gameObject.SetActive(false); continue; }
                rock.position = new Vector3(rockX, rockStarts[i].y + Mathf.Sin(Time.time * 8f + i) * .06f, 0);
                rock.Rotate(0, 0, -230f * Time.deltaTime);
            }
        }

        private void CueAt(float x, float threshold, string line)
        {
            if (lastCue >= threshold || x < threshold) return;
            lastCue = threshold;
            Say("스핑크스", line, 4f);
        }

        private void Say(string speaker, string line, float seconds)
        {
            if (!guide) guide = DungeonNpcGuide.Active;
            if (guide) guide.ShowDialogue(speaker, line, seconds);
        }

        private void BindSavedStage(Transform root)
        {
            Transform[] children = root.GetComponentsInChildren<Transform>(true);
            foreach (Transform item in children)
            {
                switch (item.name)
                {
                    case "Sphinx Guide (Blockout)": actor = item; break;
                    case "Rising Spike Hazard": risingSpikes.Add(item); spikeRestPositions.Add(item.position); break;
                    case "Stone Spike Tip": spikeTips.Add(item); spikeTipRestPositions.Add(item.position); break;
                    case "Low Moving Ceiling": movingCeilings.Add(item); ceilingRestPositions.Add(item.position); break;
                    case "Final Moving Floor": finalMovingFloor = item; finalFloorRestPosition = item.position; break;
                    case "Rolling Boulder Hazard":
                        movingRocks.Add(item); rockStarts.Add(item.position); rockPassed.Add(false); item.gameObject.SetActive(false); break;
                }
            }
        }

        private void BuildStage()
        {
            var root = new GameObject("C1_Ruin_Blockout").transform;
            MakeBox(root, "Ruin Back Wall", 32f, 1.6f, 72f, 12f, new Color(.12f,.105f,.12f), -8, false);
            MakeBox(root, "Distant Arch", 7f, 1.2f, 6f, 5.8f, new Color(.18f,.14f,.15f), -7, false);
            MakeBox(root, "Distant Arch 2", 35f, 1.2f, 7f, 6.8f, new Color(.17f,.13f,.14f), -7, false);
            MakeBox(root, "Distant Arch 3", 57f, 1.2f, 7f, 5.8f, new Color(.18f,.14f,.15f), -7, false);
            for (int x = 0; x <= 68; x += 4)
            {
                MakeBox(root, "Wall Pillar", x, 1.55f, .34f, 6.1f, new Color(.22f,.19f,.2f), -6, false);
                MakeBox(root, "Pillar Cap", x, 4.55f, .72f, .18f, Trim, -5, false);
                MakeBox(root, "Wall Sconce", x + 1.8f, 2.1f, .16f, .55f, new Color(.8f,.35f,.08f), -5, false);
            }

            // Stone runway with readable, jumpable gaps and small raised landings.
            Floor(root, 0, 13.5f, FloorY);
            Floor(root, 13.5f, 12.4f, FloorY);
            Floor(root, 28.1f, 7.3f, FloorY);
            Floor(root, 35.4f, 9.1f, FloorY);
            Floor(root, 47.2f, 5.2f, FloorY);
            Floor(root, 52.4f, 5.6f, FloorY);
            Floor(root, 59.3f, 8.1f, FloorY);
            Floor(root, 25.0f, 1.5f, FloorY + .35f);
            Floor(root, 46.1f, 1.1f, FloorY + .24f);
            finalMovingFloor = MakeBox(root, "Final Moving Floor", 58.65f, FloorY + .35f, 1.3f, .28f, new Color(.42f,.38f,.34f), 2, true);
            finalFloorRestPosition = finalMovingFloor.position;

            BuildSphinx(root);
            BuildSpike(root, 8.5f, 1.15f);
            BuildSpike(root, 10.2f, 1.15f);
            BuildBoulder(root, 17.4f, .12f);
            BuildCeiling(root, 29.3f, 3.2f, .35f);
            BuildSpike(root, 38.8f, 1.1f);
            BuildSpike(root, 40.4f, 1.1f);
            BuildSpike(root, 42.0f, 1.1f);
            BuildCeiling(root, 44.8f, 3.3f, .3f);
            BuildCeiling(root, 58.65f, 3.2f, .3f);
            BuildBoulder(root, 53.0f, .28f);
            BuildBoulder(root, 54.4f, .72f);
            BuildSpike(root, 56.3f, .95f);
            BuildSpike(root, 57.5f, .95f);
            BuildBoulder(root, 61.3f, .35f);
            MakeBox(root, "Exit Glow", 63.3f, -.3f, .18f, 3.8f, new Color(.95f,.62f,.22f), -2, false);
        }

        private void BuildSphinx(Transform root)
        {
            actor = new GameObject("Sphinx Guide (Blockout)").transform;
            actor.SetParent(root, true);
            MakeBox(actor, "Sphinx Body", -1.3f, -.35f, 1.55f, .85f, new Color(.57f,.38f,.2f), 2, false);
            MakeBox(actor, "Sphinx Head", -1.3f, .42f, .68f, .8f, new Color(.75f,.55f,.3f), 3, false);
            MakeBox(actor, "Sphinx Headdress", -1.3f, .9f, 1.05f, .22f, Trim, 4, false);
            MakeBox(actor, "Sphinx Eye", -1.08f, .5f, .09f, .09f, new Color(1f,.72f,.2f), 5, false);
        }

        private void Floor(Transform root, float center, float width, float y)
        {
            MakeBox(root, "Ruin Floor", center + width * .5f, y, width, .3f, Stone, 1, true);
            MakeBox(root, "Floor Inlay", center + width * .5f, y + .16f, width, .07f, Trim, 2, false);
        }

        private void BuildSpike(Transform root, float x, float width)
        {
            var hazard = MakeBox(root, "Rising Spike Hazard", x, FloorY - .02f, width, .24f, Danger, 4, true);
            hazard.GetComponent<Collider2D>().isTrigger = true;
            hazard.gameObject.AddComponent<StageOutcomeTrigger>();
            risingSpikes.Add(hazard);
            spikeRestPositions.Add(hazard.position);
            for (float px = x - width * .35f; px <= x + width * .35f; px += width * .35f)
            {
                Transform tip = MakeBox(root, "Stone Spike Tip", px, FloorY - .25f, .16f, .5f, new Color(.84f,.67f,.55f), 5, false);
                tip.rotation = Quaternion.Euler(0,0,45);
                spikeTips.Add(tip); spikeTipRestPositions.Add(tip.position);
            }
        }

        private void BuildBoulder(Transform root, float x, float yOffset)
        {
            var go = new GameObject("Rolling Boulder Hazard");
            go.transform.SetParent(root, true);
            go.transform.position = new Vector3(x, FloorY + .45f + yOffset, 0);
            go.transform.localScale = new Vector3(.82f,.82f,1);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = WhiteSprite(); sr.color = new Color(.42f,.4f,.39f); sr.sortingOrder = 6;
            var collider = go.AddComponent<CircleCollider2D>(); collider.isTrigger = true; collider.radius = .46f;
            go.AddComponent<StageOutcomeTrigger>();
            MakeBox(root, "Boulder Rune", x, FloorY + .48f + yOffset, .18f, .18f, Trim, 7, false);
            movingRocks.Add(go.transform); rockStarts.Add(go.transform.position);
            rockPassed.Add(false);
            go.SetActive(false);
        }

        private void BuildCeiling(Transform root, float x, float width, float undersideY)
        {
            Transform roof = MakeBox(root, "Low Moving Ceiling", x, undersideY + 1.05f, width, 2.1f, new Color(.33f,.27f,.25f), 3, true);
            MakeBox(root, "Ceiling Gold Edge", x, undersideY, width, .14f, Trim, 4, false);
            movingCeilings.Add(roof); ceilingRestPositions.Add(roof.position);
        }

        private Transform MakeBox(Transform parent, string name, float x, float y, float width, float height, Color color, int order, bool solid)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(x, y, 0);
            go.transform.localScale = new Vector3(width, height, 1);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = WhiteSprite(); renderer.color = color; renderer.sortingOrder = order;
            if (solid) go.AddComponent<BoxCollider2D>();
            return go.transform;
        }

        private static Sprite whiteSprite;
        private static Sprite WhiteSprite()
        {
            if (whiteSprite) return whiteSprite;
            var texture = Texture2D.whiteTexture;
            whiteSprite = Sprite.Create(texture, new Rect(0,0,texture.width,texture.height), new Vector2(.5f,.5f), 1f);
            return whiteSprite;
        }

        private void OnStageStateChanged()
        {
            if (!player || player.Phase != SharedGamePhase.Retrying) return;
            ResetHazards();
        }

        private void ResetHazards()
        {
            started = false; lastCue = -1f;
            for (int i = 0; i < risingSpikes.Count; i++) risingSpikes[i].position = spikeRestPositions[i];
            for (int i = 0; i < spikeTips.Count; i++) spikeTips[i].position = spikeTipRestPositions[i];
            if (finalMovingFloor) finalMovingFloor.position = finalFloorRestPosition;
            for (int i = 0; i < movingCeilings.Count; i++) movingCeilings[i].position = ceilingRestPositions[i];
            for (int i = 0; i < movingRocks.Count; i++)
            {
                rockPassed[i] = false;
                movingRocks[i].position = rockStarts[i]; movingRocks[i].gameObject.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (player) player.StageStateChanged -= OnStageStateChanged;
            if (soloPlayer) soloPlayer.Retrying -= ResetHazards;
        }

        private static void DisableFarmBlockout()
        {
            string[] oldRoots = { "Terrain_01", "Obstacles_01", "Farm Art", "Farm Sky", "Yellow_Pickup", "Green_Pickup", "Blue_Pickup", "Red_Pickup" };
            foreach (string rootName in oldRoots)
            {
                GameObject old = GameObject.Find(rootName);
                if (old) old.SetActive(false);
            }
        }
    }
}
