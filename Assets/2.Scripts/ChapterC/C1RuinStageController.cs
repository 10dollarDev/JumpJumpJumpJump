using System.Collections.Generic;
using JumpJumpJumpJump.Networking;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    [DefaultExecutionOrder(100)]
    public sealed class C1RuinStageController : MonoBehaviour
    {
        [SerializeField] private Transform course;
        [SerializeField] private DungeonNpcGuide guide;
        [SerializeField] private Camera stageCamera;
        [SerializeField] private SpriteRenderer vista;

        private readonly List<(Transform Actor, Vector3 Origin)> spikes = new();
        private readonly List<(Transform Actor, Vector3 Origin)> spikeTips = new();
        private readonly List<(Transform Actor, Vector3 Origin)> ceilings = new();
        private readonly List<(Transform Actor, Vector3 Origin)> walls = new();
        private readonly List<(Transform Actor, Vector3 Origin)> lifts = new();
        private readonly List<(Transform Actor, Vector3 Origin)> bridges = new();
        private readonly List<Boulder> boulders = new();
        private SharedCharacterNetworkController player;
        private float lastCue = float.NegativeInfinity;

        private sealed class Boulder
        {
            public Transform Actor;
            public Collider2D Collider;
            public Vector3 Rest;
            public bool StartsOnGround;
            public bool Started;
            public bool Passed;
            public bool Falling;
            public bool GuideDodged;
        }

        private void Awake()
        {
            player = FindFirstObjectByType<SharedCharacterNetworkController>();
            if (player) player.StageStateChanged += OnStageStateChanged;
            if (!course) return;

            foreach (Transform item in course.GetComponentsInChildren<Transform>(true))
            {
                var placement = (item, item.position);
                switch (item.name)
                {
                    case "Rising Spike Hazard": spikes.Add(placement); break;
                    case "Stone Spike Tip": spikeTips.Add(placement); break;
                    case "Low Moving Ceiling": ceilings.Add(placement); break;
                    case "C1 Moving Wall": walls.Add(placement); break;
                    case "C1 Moving Floor": lifts.Add(placement); break;
                    case "C1 Moving Platform": bridges.Add(placement); break;
                    case "Tutorial Rolling Boulder":
                    case "Rolling Boulder Hazard":
                        var boulder = new Boulder
                        {
                            Actor = item,
                            Collider = item.GetComponent<Collider2D>(),
                            Rest = item.position,
                            StartsOnGround = item.name == "Tutorial Rolling Boulder"
                        };
                        boulders.Add(boulder);
                        ResetBoulder(boulder);
                        break;
                }
            }

            boulders.Sort((first, second) => first.Rest.x.CompareTo(second.Rest.x));
        }

        private void Update()
        {
            if (!player || player.Phase != SharedGamePhase.Playing) return;
            float x = player.transform.position.x;

            CueAt(x, -.2f, "따라와! 스페이스바로 뛰면 내 말도 넘어가.", false);
            CueAt(x, 18.2f, "바닥 잘 봐. 가시가 올라온다!");
            CueAt(x, 24.2f, "또 가시네. 방금처럼 뛰어!");
            CueAt(x, 64f, "벽이 올라갈 때 지나가. 난 먼저 간다!");
            CueAt(x, 84.6f, "가시부터 피하고, 오른쪽에서 오는 돌도 봐!");
            CueAt(x, 111.4f, "저 노란 깃발 보이지? 계단을 뛰어 올라 신전 문까지 와!", false);

            foreach (var (actor, rest) in spikes)
                actor.position = rest + Vector3.up * (.42f * SpikeProgress(rest.x, x));
            foreach (var (actor, rest) in spikeTips)
                actor.position = rest + Vector3.up * (.62f * SpikeProgress(rest.x, x));
            foreach (var (actor, rest) in ceilings)
            {
                float proximity = 1f - Mathf.InverseLerp(.7f, 2.6f, Mathf.Abs(x - rest.x));
                actor.position = rest + Vector3.down * (.38f * Mathf.SmoothStep(0f, 1f, proximity));
            }
            for (int i = 0; i < walls.Count; i++)
            {
                var (actor, rest) = walls[i];
                float open = Mathf.PingPong(Time.time * 1.25f + i * .7f, 1f);
                actor.position = rest + Vector3.up * (Mathf.SmoothStep(0f, 1f, open) * 2.35f);
            }
            foreach (var (actor, rest) in lifts)
                actor.position = rest + Vector3.up * (Mathf.PingPong(Time.time * 1.5f, .8f) - .4f);
            foreach (var (actor, rest) in bridges)
                actor.position = rest + Vector3.right * (Mathf.PingPong(Time.time * 3f, 8f) - 4f);
            foreach (Boulder rock in boulders)
                UpdateBoulder(rock, x);
        }

        private static float SpikeProgress(float spikeX, float playerX)
            => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(spikeX - 1.7f, spikeX - .55f, playerX));

        private void UpdateBoulder(Boulder rock, float playerX)
        {
            if (rock.Passed) return;
            Transform actor = rock.Actor;
            if (!rock.Started)
            {
                float warningDistance = rock.StartsOnGround ? 6.5f : 9.5f;
                if (playerX < rock.Rest.x - warningDistance) return;

                rock.Started = true;
                rock.Falling = !rock.StartsOnGround;
                actor.position = rock.Falling ? rock.Rest + Vector3.up * 5.5f : rock.Rest;
                actor.gameObject.SetActive(true);
                if (rock.Collider) rock.Collider.enabled = true;
                if (guide)
                    guide.ShowDialogue("고블린", rock.StartsOnGround
                        ? "돌이 굴러온다! 지금부터 잘 봐. 가까워지면 뛰어!"
                        : "위에서 돌이 떨어진다! 굴러오면 뛰어!", 3.6f);
            }

            if (rock.Falling)
            {
                actor.position = Vector3.MoveTowards(actor.position, rock.Rest, 6.5f * Time.deltaTime);
                if ((actor.position - rock.Rest).sqrMagnitude < .0001f) rock.Falling = false;
                return;
            }

            const float rollingSpeed = 2.3f;
            actor.position += Vector3.left * (rollingSpeed * Time.deltaTime);
            actor.Rotate(0f, 0f, 185f * Time.deltaTime);
            if (!rock.GuideDodged && actor.position.x - playerX <= 4.6f)
            {
                rock.GuideDodged = true;
                if (guide) guide.DodgeHazard();
            }

            if (actor.position.x > rock.Rest.x - 13f) return;
            rock.Passed = true;
            actor.gameObject.SetActive(false);
        }

        private void CueAt(float x, float threshold, string line, bool dodge = true)
        {
            if (x < threshold || lastCue >= threshold) return;
            lastCue = threshold;
            if (!guide) return;
            if (dodge) guide.DodgeHazard();
            guide.ShowDialogue("고블린", line, 3.6f);
        }

        private void LateUpdate()
        {
            if (!stageCamera || !vista || !vista.sprite) return;
            float viewHeight = stageCamera.orthographicSize * 2f;
            float viewWidth = viewHeight * stageCamera.aspect;
            float width = Mathf.Max(viewWidth * 1.7f, viewHeight * 2.35f);
            Vector2 spriteSize = vista.sprite.bounds.size;
            Vector3 center = stageCamera.transform.position;
            float progress = Mathf.InverseLerp(3.1f, 120f, center.x);
            vista.transform.position = new Vector3(center.x + Mathf.Lerp(.46f, -.46f, progress) * (width - viewWidth), center.y + 1.05f, 5f);
            vista.transform.localScale = new Vector3(width / spriteSize.x, (viewHeight + 2.35f) / spriteSize.y, 1f);
        }

        private void OnStageStateChanged()
        {
            if (player.Phase != SharedGamePhase.Retrying) return;
            lastCue = float.NegativeInfinity;
            foreach (var (actor, rest) in spikes) actor.position = rest;
            foreach (var (actor, rest) in spikeTips) actor.position = rest;
            foreach (var (actor, rest) in ceilings) actor.position = rest;
            foreach (var (actor, rest) in walls) actor.position = rest;
            foreach (var (actor, rest) in lifts) actor.position = rest;
            foreach (var (actor, rest) in bridges) actor.position = rest;
            foreach (Boulder rock in boulders) ResetBoulder(rock);
            if (course)
            {
                foreach (C1JumpRefillPickup pickup in course.GetComponentsInChildren<C1JumpRefillPickup>(true))
                    pickup.ResetForAttempt();
            }
        }

        private static void ResetBoulder(Boulder rock)
        {
            rock.Started = false;
            rock.Passed = false;
            rock.Falling = false;
            rock.GuideDodged = false;
            rock.Actor.SetPositionAndRotation(rock.Rest, Quaternion.identity);
            if (rock.Collider) rock.Collider.enabled = false;
            rock.Actor.gameObject.SetActive(rock.StartsOnGround);
        }

        private void OnDestroy()
        {
            if (player) player.StageStateChanged -= OnStageStateChanged;
        }
    }
}
