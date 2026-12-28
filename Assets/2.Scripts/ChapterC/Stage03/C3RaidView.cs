using System;
using JumpJumpJumpJump.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace JumpJumpJumpJump.ChapterC
{
    // 호스트가 보낸 상태를 읽어 맵, 보스와 안내를 그립니다. 판정은 하지 않습니다.
    public sealed class C3RaidView : MonoBehaviour
    {
        [Serializable]
        public sealed class Card
        {
            public RectTransform root;
            public CanvasGroup group;
            public Text title, note;
        }

        [Header("월드")]
        public Camera stageCamera;
        public Transform arena, arenaBoss;
        public SpriteRenderer boss, aura, aimLine;
        public SpriteRenderer[] arrows;
        [Tooltip("참격, 화살, 파이어볼, 회복 순서")] public Transform[] strikes;
        public Sprite[] chickRun, patrolRun;
        public Sprite chickJump;

        [Header("화면")]
        public Text health;
        public Card[] cards;
        public Text objective, threat, banner;
        public GameObject cardRow;
        public Image fade;

        private static readonly string[] Names = { "검", "활", "마법", "회복" };
        private static readonly string[] Effects = { "참격", "화살", "파이어볼", "회복" };
        private static readonly string[] Goals = { "부하 처치", "과녁 명중", "속성벽 돌파", "물방울 수집" };
        private static readonly Color Fire = new(1f, .48f, .24f), Ice = new(.47f, .83f, 1f);

        private C3RaidStageController stage;
        private Transform player;
        private SpriteRenderer chick;
        private Sprite idle;
        private StageCameraFollow.Tracking tracking;
        private readonly Vector2[] tips = new Vector2[16];
        private float shown;
        private C3Mode shownMode;
        private int shownAttempt = -1;
        private Vector3 bossScale, cardScale;

        internal void Bind(C3RaidStageController owner, Transform body)
        {
            stage = owner;
            player = body;
            chick = body.Find("Chick Art").GetComponent<SpriteRenderer>();
            idle = chick.sprite;
            bossScale = boss.transform.localScale;
            cardScale = cards[0].root.localScale;
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Noto Sans CJK KR", "Arial" }, 34);
            if (!font) return;
            health.font = objective.font = threat.font = banner.font = font;
            foreach (var card in cards) card.title.font = card.note.font = font;
        }

        // 상태를 받는 사이의 움직임은 각 PC에서 이어서 계산합니다.
        private bool Advance(in C3Frame frame)
        {
            bool changed = frame.mode != shownMode || frame.attempt != shownAttempt;
            shown = changed || Mathf.Abs(shown - frame.tick) > 12
                ? frame.tick : shown + Time.deltaTime / C3RaidLayout.Tick + (frame.tick - shown) * Mathf.Min(1, Time.deltaTime * 4);
            bool cut = frame.attempt != shownAttempt;
            shownMode = frame.mode;
            shownAttempt = frame.attempt;
            return cut;
        }

        internal void Present(in C3Frame frame, SharedGamePhase phase)
        {
            bool cut = Advance(frame);
            bool arenaScene = frame.mode is C3Mode.Choose or C3Mode.Depart;
            var map = stage.maps[frame.map];
            if (!stage.IsServer) map.ApplyShapes(frame, frame.Level);
            for (int i = 0; i < stage.maps.Length; i++)
            {
                bool visible = !arenaScene && i == frame.map;
                if (stage.maps[i].gameObject.activeSelf != visible && !(stage.IsServer && visible)) stage.maps[i].gameObject.SetActive(visible);
                else if (visible && !stage.maps[i].gameObject.activeSelf) stage.maps[i].gameObject.SetActive(true);
            }
            if (!arenaScene) DrawMap(map, frame);
            DrawArrows(map, frame, arenaScene);
            DrawBoss(map, frame, arenaScene);
            DrawStrike(map, frame);
            DrawChick(frame, phase);
            DrawScreen(map, frame, phase, arenaScene);
            Follow(map, frame, arenaScene, cut);
        }

        private void DrawMap(C3RaidLayout map, in C3Frame frame)
        {
            int level = frame.Level;
            float time = (frame.mode == C3Mode.Map ? shown : 0) * C3RaidLayout.Tick;
            bool moving = frame.mode == C3Mode.Map;
            for (int i = 0; i < map.patrols.Length; i++)
            {
                var item = map.patrols[i];
                item.body.gameObject.SetActive((frame.cleared & 1 << i) == 0);
                if (!moving) continue;
                float speed = C3RaidLayout.PatrolSpeed(level);
                Vector2 at = item.At(time, speed);
                item.body.localPosition = at;
                var art = item.body.GetChild(0).GetComponent<SpriteRenderer>();
                art.sprite = patrolRun[(int)(time * 8 + i) % patrolRun.Length];
                art.flipX = item.At(time + .05f, speed).x < at.x;
                if (item.helmet) item.helmet.SetActive(item.Armored(time, level));
            }
            foreach (var ball in map.balls)
            {
                ball.body.gameObject.SetActive(level >= ball.level);
                if (moving) ball.body.localPosition = ball.At(time);
            }
            for (int i = 0; i < map.targets.Length; i++)
                map.targets[i].body.gameObject.SetActive((frame.cleared & 1 << (map.patrols.Length + i)) == 0);
            for (int i = 0; i < map.refills.Length; i++)
            {
                var body = map.refills[i].body;
                body.gameObject.SetActive((frame.spentRefills & 1 << i) == 0);
                body.localScale = Vector3.one * (1 + .06f * Mathf.Sin(Time.time * 4 + i));
            }
            foreach (var gate in map.gates)
                gate.shape.transform.GetChild(0).gameObject.SetActive(gate.shape.enabled);
            for (int i = 0; i < map.walls.Length; i++)
            {
                var art = map.walls[i].shape.GetComponentsInChildren<SpriteRenderer>(true);
                bool open = (frame.opening & 1 << i) != 0, passed = (frame.cleared & 1 << i) != 0;
                for (int k = 0; k < art.Length; k++)
                {
                    // 첫 그림은 벽의 색, 나머지는 무늬입니다. 지나온 벽은 회색으로 닫힙니다.
                    Color tint = passed ? Color.gray : k > 0 ? Color.white : map.walls[i].element == 1 ? Ice : Fire;
                    tint.a = open ? .1f : k > 0 ? passed ? 0 : .8f : passed ? .45f : .6f;
                    art[k].color = tint;
                }
            }
            for (int i = 0; i < map.footholds.Length; i++)
            {
                var item = map.footholds[i];
                int started = i == 0 ? frame.firstFoothold : frame.secondFoothold;
                float flown = time - started * C3RaidLayout.Tick - C3RaidLayout.ArrowDelay;
                float left = map.FootholdLeft(item);
                bool ready = item.shape.enabled || started > 0 && !moving;
                item.shape.transform.GetChild(0).gameObject.SetActive(ready || started > 0 && flown >= 0);
                item.shape.transform.GetChild(0).localPosition =
                    new Vector3(ready ? 0 : Mathf.Max(0, item.fromX - item.speed * flown - left), 0, 0);
            }
            if (map.fog && moving) map.fog.localPosition = new Vector3(map.FogFront(time), map.fog.localPosition.y, 0);
        }

        private void DrawArrows(C3RaidLayout map, in C3Frame frame, bool hidden)
        {
            int count = 0;
            bool active = !hidden && frame.mode == C3Mode.Map && frame.zone >= 0 && frame.zone < map.lanes.Length;
            aimLine.enabled = active;
            if (active)
            {
                var lane = map.lanes[frame.zone];
                float elapsed = (shown - frame.zoneTick) * C3RaidLayout.Tick;
                count = C3RaidLayout.Arrows(lane, frame.Level, elapsed, tips);
                aimLine.transform.position = map.transform.position + new Vector3((lane.startX + lane.endX) * .5f, lane.height, 0);
                aimLine.size = new Vector2(lane.startX - lane.endX, .05f);
                aimLine.color = new Color(1, .31f, .48f, elapsed < C3RaidLayout.ArrowDelay ? .45f + .4f * Mathf.PingPong(elapsed * 5, 1) : .28f);
            }
            for (int i = 0; i < arrows.Length; i++)
            {
                arrows[i].enabled = i < count;
                if (i < count) arrows[i].transform.position = map.transform.position + (Vector3)tips[i] + Vector3.right * (C3RaidLayout.ArrowLength * .5f);
            }
        }

        private void DrawBoss(C3RaidLayout map, in C3Frame frame, bool arenaScene)
        {
            Vector3 at = arenaScene ? arenaBoss.position : map.bossSpot.position;
            float tilt = 0, squash = 1;
            Color tint = Color.white;
            if (frame.mode == C3Mode.Depart)
            {
                float run = Mathf.Max(0, shown - 14) / 45f;
                at += new Vector3(run * run * 16, Mathf.Abs(Mathf.Sin(shown * .3f)) * .3f, 0);
                tilt = -8 * Mathf.Min(1, run * 3);
            }
            else if (frame.mode == C3Mode.Strike && frame.map != C3RaidStageController.Heal && shown >= C3RaidStageController.HitTick)
            {
                float hit = (shown - C3RaidStageController.HitTick) * C3RaidLayout.Tick;
                at += Vector3.right * (Mathf.Sin(hit * 55) * .22f * Mathf.Exp(-hit * 4));
                tint = Color.Lerp(new Color(1, .35f, .35f), Color.white, hit * 2);
            }
            else if (frame.mode is C3Mode.Victory or C3Mode.Done)
            {
                float fall = frame.mode == C3Mode.Done ? 1 : Mathf.Clamp01(shown / 80f);
                tilt = -78 * fall * fall;
                at += new Vector3(-2.2f * fall, 1.8f * Mathf.Sin(-tilt * Mathf.Deg2Rad), 0);
                tint = Color.Lerp(Color.white, new Color(.5f, .45f, .5f), fall);
            }
            else squash = 1 + .015f * Mathf.Sin(Time.time * 2.4f);
            boss.transform.SetPositionAndRotation(at, Quaternion.Euler(0, 0, tilt));
            boss.transform.localScale = new Vector3(bossScale.x, bossScale.y * squash, 1);
            boss.color = tint;
        }

        private void DrawStrike(C3RaidLayout map, in C3Frame frame)
        {
            for (int i = 0; i < strikes.Length; i++)
            {
                bool heal = i == C3RaidStageController.Heal;
                bool active = frame.mode == C3Mode.Strike && frame.map == i && shown >= 25 && (heal ? shown < 115 : shown < C3RaidStageController.HitTick);
                strikes[i].gameObject.SetActive(active);
                if (!active) continue;
                Vector3 from = player.position + new Vector3(.8f, .5f, 0), to = map.bossSpot.position + new Vector3(-1, 2.2f, 0);
                float t = Mathf.Clamp01((shown - 25) / (C3RaidStageController.HitTick - 25));
                strikes[i].position = heal ? player.position + Vector3.up * (.7f + (shown - 25) * .012f) : Vector3.Lerp(from, to, t * t);
                if (!heal) strikes[i].localScale = Vector3.one * Mathf.Lerp(.8f, 1.5f, t);
            }
        }

        private void DrawChick(in C3Frame frame, SharedGamePhase phase)
        {
            bool running = frame.mode is C3Mode.Map && !frame.airborne;
            ChickAnimation.ShowSynced(chick, running, frame.airborne || frame.mode == C3Mode.Hurt, (int)shown, idle, chickRun, chickJump);
            chick.flipX = frame.left;
            bool hurt = frame.mode == C3Mode.Hurt || phase == SharedGamePhase.Retrying;
            chick.color = hurt && Mathf.Repeat(Time.time, .16f) < .08f ? new Color(1, .45f, .45f) : Color.white;
            aura.enabled = frame.attribute != 0 && frame.mode == C3Mode.Map;
            aura.transform.position = player.position + Vector3.up * .03f;
            Color glow = frame.attribute == 1 ? Fire : Ice;
            glow.a = .5f;
            aura.color = glow;
        }

        private static int Bits(int value)
        {
            int count = 0;
            for (; value != 0; value &= value - 1) count++;
            return count;
        }

        private void DrawScreen(C3RaidLayout map, in C3Frame frame, SharedGamePhase phase, bool arenaScene)
        {
            health.text = "<color=#ff5a6e>" + new string('♥', frame.health) + "</color><color=#3b3447>"
                + new string('♥', C3RaidStageController.MaxHealth - frame.health) + "</color>";
            int level = frame.Level;
            threat.text = $"공격 성공 {level}/3" + (level is 1 or 2 ? $"   보스의 방해 {level}단계" : "");

            cardRow.SetActive(arenaScene);
            for (int i = 0; i < cards.Length && arenaScene; i++)
            {
                bool allowed = frame.Allows(i), picked = frame.mode == C3Mode.Depart && frame.map == i;
                bool wrong = frame.wrongSlot == i && frame.wrongUntil > frame.tick;
                cards[i].title.text = Names[i];
                cards[i].note.text = i < 3 ? allowed ? "공격" : "성공" : frame.healed ? "사용함" : allowed ? "체력 +1" : "체력 가득";
                cards[i].group.alpha = frame.mode == C3Mode.Depart ? picked ? 1 : .25f : allowed ? 1 : .4f;
                cards[i].root.localScale = cardScale * (picked ? 1.12f : 1);
                cards[i].root.localRotation = Quaternion.Euler(0, 0, wrong ? Mathf.Sin(Time.time * 60) * 3 : 0);
            }

            int total = map.GoalCount, done = Bits(frame.cleared);
            objective.text = frame.mode is not (C3Mode.Map or C3Mode.Hurt) ? "" : done < total ? $"{Goals[frame.map]}  {done}/{total}" : "오른쪽 끝 공격 지점으로!";
            if (objective.text != "" && frame.map == C3RaidStageController.Heal && done == total) objective.text = "회복 지점으로!";
            banner.text = phase == SharedGamePhase.Retrying ? frame.health == 0 ? "체력이 모두 사라졌다! 처음부터 다시" : "처음부터 다시"
                : frame.mode switch
                {
                    C3Mode.Choose => frame.wrongUntil > frame.tick ? "지금은 고를 수 없다!" : "행동을 고르자! 자기 색의 점프로 선택",
                    C3Mode.Depart => $"{Names[frame.map]}! 도망가는 보스를 쫓아가자",
                    C3Mode.Hurt => "실수! 체력 -1",
                    C3Mode.Strike when shown >= 20 => $"{Effects[frame.map]}!",
                    C3Mode.Victory or C3Mode.Done => "보스를 쓰러뜨렸다!",
                    _ => ""
                };
            float dark = frame.mode switch
            {
                C3Mode.Depart => Mathf.InverseLerp(C3RaidStageController.DepartTicks - 14, C3RaidStageController.DepartTicks - 2, shown),
                C3Mode.Hurt => Mathf.InverseLerp(C3RaidStageController.HurtTicks - 12, C3RaidStageController.HurtTicks - 2, shown),
                C3Mode.Strike when frame.won != 7 => Mathf.InverseLerp(C3RaidStageController.StrikeTicks - 14, C3RaidStageController.StrikeTicks - 2, shown),
                C3Mode.Choose or C3Mode.Map => 1 - Mathf.Clamp01(shown / 14f),
                _ => 0
            };
            fade.color = new Color(.06f, .04f, .09f, dark);
        }

        private void Follow(C3RaidLayout map, in C3Frame frame, bool arenaScene, bool cut)
        {
            if (cut) tracking.Reset();
            stageCamera.orthographicSize = 5;
            if (arenaScene)
            {
                tracking.Follow(stageCamera, arena.position);
                return;
            }
            Vector2 origin = map.transform.position;
            Vector3 focus = player.position + new Vector3(frame.mode == C3Mode.Map ? 0 : 6, .1f, 0);
            float high = stageCamera.orthographicSize, wide = high * stageCamera.aspect;
            focus.x = Clamp(focus.x, origin.x + map.view.xMin, origin.x + map.view.xMax, wide);
            focus.y = Clamp(focus.y, origin.y + map.view.yMin, origin.y + map.view.yMax, high);
            tracking.Follow(stageCamera, focus, 12);
        }

        private static float Clamp(float value, float low, float high, float half)
            => high - low <= half * 2 ? (low + high) * .5f : Mathf.Clamp(value, low + half, high - half);
    }
}
