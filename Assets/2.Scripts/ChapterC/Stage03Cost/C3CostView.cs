using System;
using JumpJumpJumpJump.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace JumpJumpJumpJump.ChapterC
{
    // 호스트가 보낸 상태를 읽어 맵, 보스와 안내를 그립니다. 판정은 하지 않습니다.
    public sealed class C3CostView : MonoBehaviour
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
        public SpriteRenderer boss, aura;
        [Tooltip("한 층에서 함께 쏘는 화살 줄의 조준선")] public SpriteRenderer[] aimLines;
        [Tooltip("보스 체력 막대. 왼쪽 끝을 기준으로 줄어듦")] public Transform bossBar, bossBarFill;
        public SpriteRenderer[] arrows;
        [Tooltip("검, 활, 지팡이, 주먹 순서")] public Transform[] strikes;
        public Sprite[] chickRun, fireWolf, iceWolf;
        public Sprite chickJump;

        [Header("화면")]
        public Text health;
        [Tooltip("보스 체력 막대 옆에 보이는 남은 턴")] public Text turns;
        public GameObject costPanel;
        public Text cost;
        public Card[] cards;
        public Text banner;
        public GameObject cardRow;
        public Image fade;

        private const int Staff = 2;
        private const float WolfHeight = .69f;
        internal const float ButtonUp = .13f, ButtonDown = .07f;
        private static readonly string[] Names = { "검", "활", "지팡이", "주먹" };
        private static readonly Color TurnTint = new(1, .95f, .77f), LastTurnTint = new(1, .45f, .5f);
        private static readonly Color Fire = new(1f, .48f, .24f), Ice = new(.47f, .83f, 1f);

        private C3CostStageController stage;
        private Transform player;
        private SpriteRenderer chick;
        private Sprite idle;
        private StageCameraFollow.Tracking tracking;
        private readonly Vector2[] tips = new Vector2[16];
        private float shown, shownClock;
        private C3CostMode shownMode;
        private int shownAttempt = -1;
        private Vector3 bossScale, cardScale;

        internal void Bind(C3CostStageController owner, Transform body)
        {
            stage = owner;
            player = body;
            chick = body.Find("Chick Art").GetComponent<SpriteRenderer>();
            idle = chick.sprite;
            bossScale = boss.transform.localScale;
            cardScale = cards[0].root.localScale;
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Noto Sans CJK KR", "Arial" }, 34);
            if (!font) return;
            health.font = turns.font = cost.font = banner.font = font;
            foreach (var card in cards) card.title.font = card.note.font = font;
        }

        private static float Glide(float value, int target, bool snap, bool running)
            => snap || Mathf.Abs(value - target) > 12 ? target
                : value + (running ? Time.deltaTime / C3CostLayout.Tick : 0) + (target - value) * Mathf.Min(1, Time.deltaTime * 4);

        // 상태를 받는 사이의 움직임은 각 PC에서 이어서 계산합니다.
        private bool Advance(in C3CostFrame frame)
        {
            bool cut = frame.attempt != shownAttempt, changed = cut || frame.mode != shownMode;
            shown = Glide(shown, frame.tick, changed, true);
            shownClock = Glide(shownClock, frame.clock, cut, frame.mode == C3CostMode.Map);
            shownMode = frame.mode;
            shownAttempt = frame.attempt;
            return cut;
        }

        internal void Present(in C3CostFrame frame, SharedGamePhase phase)
        {
            bool cut = Advance(frame);
            bool arenaScene = frame.opening;
            var map = stage.maps[frame.map];
            for (int i = 0; i < stage.maps.Length; i++)
            {
                bool visible = !arenaScene && i == frame.map;
                if (stage.maps[i].gameObject.activeSelf != visible) stage.maps[i].gameObject.SetActive(visible);
            }
            if (!stage.IsServer) map.ApplyShapes(frame);
            if (!arenaScene) DrawMap(map, frame);
            if (!arenaScene) DrawWolves(map, frame, cut);
            DrawArrows(map, frame);
            DrawBoss(map, frame, arenaScene);
            DrawStrike(arenaScene ? arenaBoss : map.bossSpot, frame);
            DrawChick(frame, phase);
            DrawScreen(frame, phase);
            Follow(map, frame, arenaScene, cut);
            // 카메라가 자리를 잡은 뒤 보스 체력 막대 바로 위에 놓습니다.
            if (turns.enabled) turns.rectTransform.position = (Vector2)stageCamera.WorldToScreenPoint(bossBar.position + Vector3.up * .45f);
        }

        private void DrawMap(C3CostLayout map, in C3CostFrame frame)
        {
            float time = shownClock * C3CostLayout.Tick;
            for (int i = 0; i < map.coins.Length; i++) DrawCoin(map.coins[i], i, frame, time);
            for (int i = 0; i < map.levers.Length; i++)
            {
                var button = map.levers[i].button;
                float height = Mathf.MoveTowards(button.localPosition.y, frame.LeverClock(i) > 0 ? ButtonDown : ButtonUp, Time.deltaTime * 2);
                button.localPosition = new Vector3(0, height, 0);
            }
            foreach (var ball in map.balls) ball.body.localPosition = ball.At(time);
            for (int i = 0; i < map.refills.Length; i++)
            {
                var body = map.refills[i].body;
                body.gameObject.SetActive((frame.spentRefills & 1 << i) == 0);
                body.localScale = Vector3.one * (1 + .06f * Mathf.Sin(Time.time * 4 + i));
            }
            for (int i = 0; i < map.shutters.Length; i++)
            {
                // 양쪽 벽에서 문짝이 자라나 가운데에서 만나며 닫힙니다. 열려 있을 때는 보이지 않습니다.
                Transform left = map.shutters[i].shape.transform.GetChild(0), right = map.shutters[i].shape.transform.GetChild(1);
                float half = map.shutters[i].shape.size.x * .5f;
                float shut = Mathf.MoveTowards(right.localScale.x, (frame.shut & 1 << i) != 0 ? 1 : 0, Time.deltaTime * 5);
                left.localScale = right.localScale = new Vector3(shut, 1, 1);
                right.localPosition = new Vector3(half * (1 - shut * .5f), 0, 0);
                left.localPosition = -right.localPosition;
            }
            for (int i = 0; i < map.footholds.Length; i++)
            {
                var item = map.footholds[i];
                int started = i == 0 ? frame.firstFoothold : frame.secondFoothold;
                float flown = time - started * C3CostLayout.Tick - C3CostLayout.ArrowDelay;
                var art = item.shape.transform.GetChild(0);
                art.gameObject.SetActive(started > 0 && flown >= 0);
                art.localPosition = new Vector3(Mathf.Max(0, item.fromX - item.speed * flown - C3CostLayout.FootholdLeft(item)), 0, 0);
            }
        }

        // 매달린 코스트는 철창에 든 채로 있다가, 스위치를 밟으면 철창이 사라지고 사슬에 달려 움직입니다.
        private static void DrawCoin(C3CostLayout.Coin coin, int index, in C3CostFrame frame, float time)
        {
            Vector2 rest = coin.body.localPosition;
            int pressedAt = coin.lever < 0 ? 0 : frame.LeverClock(coin.lever);
            bool ready = C3CostLayout.CoinAt(coin, rest, pressedAt, time, out Vector2 at);
            bool held = coin.lever >= 0 && (pressedAt == 0 || time < pressedAt * C3CostLayout.Tick + coin.delay);
            bool visible = (frame.coins & 1 << index) == 0 && (ready || held);
            coin.body.gameObject.SetActive(visible);
            var art = coin.body.GetChild(0);
            if (coin.lever < 0)
            {
                art.localPosition = new Vector3(0, .07f * Mathf.Sin(Time.time * 2.6f + index), 0);
                return;
            }
            art.localPosition = at - rest;
            art.localScale = Vector3.one * (coin.Swings ? 1 : Mathf.Clamp01((at.y - coin.endHeight) * 2.5f));

            Color tint = coin.cage.color;
            tint.a = held ? 1 : Mathf.MoveTowards(tint.a, 0, Time.deltaTime * 5);
            coin.cage.color = tint;
            coin.rope.enabled = visible;
            Vector2 line = coin.hook - at;
            coin.rope.size = new Vector2(coin.rope.size.x, line.magnitude);
            coin.rope.transform.localPosition = at + line * .5f;
            coin.rope.transform.localRotation = Quaternion.Euler(0, 0, -Mathf.Atan2(line.x, line.y) * Mathf.Rad2Deg);
        }

        // C-3의 늑대와 같은 모습입니다. 기절한 늑대는 뒤집혀 흐려진 채 그 자리에 남습니다.
        private void DrawWolves(C3CostLayout map, in C3CostFrame frame, bool cut)
        {
            for (int i = 0; i < map.wolves.Length && i < frame.wolves.Length; i++)
            {
                var wolf = map.wolves[i];
                int bit = 1 << i;
                bool awake = (frame.wolvesAwake & bit) != 0, stunned = (frame.wolvesOut & bit) != 0;
                Transform moving = wolf.body.GetChild(0);
                moving.gameObject.SetActive((frame.wolvesGone & bit) == 0);
                Vector2 goal = frame.wolves[i] - (Vector2)wolf.body.localPosition;
                moving.localPosition = cut ? goal : Vector2.Lerp(moving.localPosition, goal, 1 - Mathf.Exp(-35 * Time.deltaTime));

                Sprite[] frames = wolf.element == 1 ? fireWolf : iceWolf;
                wolf.art.sprite = frames[awake && !stunned ? frame.clock / 7 % frames.Length : 0];
                wolf.art.flipX = (frame.wolvesLeft & bit) != 0;
                wolf.art.flipY = stunned;
                Color tint = wolf.art.color;
                tint.a = stunned ? .55f : 1;
                wolf.art.color = tint;
                Bounds shape = wolf.art.sprite.bounds;
                float scale = WolfHeight / shape.size.y;
                wolf.art.transform.localScale = new Vector3(scale, scale, 1);
                wolf.art.transform.localPosition = new Vector3(0, (stunned ? shape.max.y : -shape.min.y) * scale, 0);
                wolf.mark.enabled = !stunned;
                wolf.stars.gameObject.SetActive(stunned);
                if (stunned) wolf.stars.localRotation = Quaternion.Euler(0, 0, Time.time * 200);
            }
        }

        private void DrawArrows(C3CostLayout map, in C3CostFrame frame)
        {
            int lines = 0, used = 0;
            bool active = frame.mode == C3CostMode.Map && frame.zone >= 0 && frame.zone < map.lanes.Length;
            for (int l = 0; active && l < map.lanes.Length && lines < aimLines.Length; l++)
            {
                var lane = map.lanes[l];
                if (lane.zone != map.lanes[frame.zone].zone) continue;
                float elapsed = (shownClock - frame.zoneClock) * C3CostLayout.Tick;
                var line = aimLines[lines++];
                line.transform.position = map.transform.position + new Vector3((lane.startX + lane.endX) * .5f, lane.height, 0);
                line.size = new Vector2(lane.startX - lane.endX, .05f);
                line.color = new Color(1, .31f, .48f, elapsed < C3CostLayout.ArrowDelay ? .45f + .4f * Mathf.PingPong(elapsed * 5, 1) : .28f);
                int count = C3CostLayout.Arrows(lane, elapsed, tips);
                for (int i = 0; i < count && used < arrows.Length; i++, used++)
                    arrows[used].transform.position = map.transform.position + (Vector3)tips[i] + Vector3.right * (C3CostLayout.ArrowLength * .5f);
            }
            for (int i = 0; i < aimLines.Length; i++) aimLines[i].enabled = i < lines;
            for (int i = 0; i < arrows.Length; i++) arrows[i].enabled = i < used;
        }

        private void DrawBoss(C3CostLayout map, in C3CostFrame frame, bool arenaScene)
        {
            Vector3 home = arenaScene ? arenaBoss.position : map.bossSpot.position, at = home;
            float tilt = 0, squash = 1, run = -1;
            Color tint = Color.white;
            if (frame.mode == C3CostMode.Strike && shown >= C3CostStageController.HitTick)
            {
                float hit = (shown - C3CostStageController.HitTick) * C3CostLayout.Tick;
                at += Vector3.right * (Mathf.Sin(hit * 55) * .22f * Mathf.Exp(-hit * 4));
                tint = Color.Lerp(new Color(1, .35f, .35f), Color.white, hit * 2);
                run = shown - C3CostStageController.FleeTick;
            }
            else if (frame.mode is C3CostMode.Victory or C3CostMode.Done)
            {
                float fall = frame.mode == C3CostMode.Done ? 1 : Mathf.Clamp01(shown / 80f);
                tilt = -78 * fall * fall;
                at += new Vector3(-2.2f * fall, 1.8f * Mathf.Sin(-tilt * Mathf.Deg2Rad), 0);
                tint = Color.Lerp(Color.white, new Color(.5f, .45f, .5f), fall);
            }
            else squash = 1 + .015f * Mathf.Sin(Time.time * 2.4f);
            if (run > 0)
            {
                run /= 45;
                at += new Vector3(run * run * 16, Mathf.Abs(Mathf.Sin(shown * .3f)) * .3f, 0);
                tilt = -8 * Mathf.Min(1, run * 3);
            }
            boss.transform.SetPositionAndRotation(at, Quaternion.Euler(0, 0, tilt));
            boss.transform.localScale = new Vector3(bossScale.x, bossScale.y * squash, 1);
            boss.color = tint;

            bool bar = frame.mode is C3CostMode.Choose or C3CostMode.Strike && run <= 0;
            bossBar.gameObject.SetActive(bar);
            turns.enabled = bar && !frame.opening;
            if (!bar) return;
            bossBar.position = home + Vector3.up * 4.5f;
            turns.text = $"남은 턴 {frame.turnsLeft}";
            turns.color = frame.turnsLeft > 1 ? TurnTint : LastTurnTint;
            float left = frame.bossHealth / (float)C3CostStageController.BossHealth, before = bossBarFill.localScale.x;
            bossBarFill.localScale = new Vector3(frame.mode == C3CostMode.Choose ? left : Mathf.MoveTowards(before, left, Time.deltaTime * 1.5f), 1, 1);
        }

        private void DrawStrike(Transform target, in C3CostFrame frame)
        {
            for (int i = 0; i < strikes.Length; i++)
            {
                bool active = frame.mode == C3CostMode.Strike && frame.weapon == i && shown >= 25 && shown < C3CostStageController.HitTick;
                strikes[i].gameObject.SetActive(active);
                if (!active) continue;
                Vector3 from = player.position + new Vector3(.8f, .5f, 0), to = target.position + new Vector3(-1, 2.2f, 0);
                float t = Mathf.Clamp01((shown - 25) / (C3CostStageController.HitTick - 25));
                strikes[i].position = Vector3.Lerp(from, to, t * t);
                strikes[i].localScale = Vector3.one * Mathf.Lerp(.8f, 1.5f, t);
            }
        }

        private void DrawChick(in C3CostFrame frame, SharedGamePhase phase)
        {
            bool running = frame.mode == C3CostMode.Map && !frame.airborne;
            ChickAnimation.ShowSynced(chick, running, frame.airborne || frame.mode == C3CostMode.Hurt, (int)shown, idle, chickRun, chickJump);
            chick.flipX = frame.left;
            bool blink = Mathf.Repeat(Time.time, .16f) < .08f;
            Color tint = Color.white;
            if (blink && (frame.mode == C3CostMode.Hurt || phase == SharedGamePhase.Retrying)) tint = new Color(1, .45f, .45f);
            else if (blink && frame.mode == C3CostMode.Map && frame.clock < frame.guardUntil) tint.a = .4f;
            chick.color = tint;
            aura.enabled = frame.attribute != 0 && frame.mode == C3CostMode.Map;
            aura.transform.position = player.position + Vector3.up * .03f;
            Color glow = frame.attribute == 1 ? Fire : Ice;
            glow.a = .85f;
            aura.color = glow;
        }

        private void DrawScreen(in C3CostFrame frame, SharedGamePhase phase)
        {
            health.text = "<color=#ff5a6e>" + new string('♥', frame.health) + "</color><color=#3b3447>"
                + new string('♥', C3CostStageController.MaxHealth - frame.health) + "</color>";
            costPanel.SetActive(frame.mode is C3CostMode.Map or C3CostMode.Hurt or C3CostMode.Choose or C3CostMode.Strike);
            cost.text = frame.Cost.ToString();

            bool choosing = frame.mode == C3CostMode.Choose || frame.mode == C3CostMode.Strike && shown < 25;
            cardRow.SetActive(choosing);
            for (int i = 0; i < cards.Length && choosing; i++)
            {
                bool allowed = frame.Allows(i), picked = frame.mode == C3CostMode.Strike && frame.weapon == i;
                bool wrong = frame.wrongSlot == i && frame.wrongUntil > frame.tick;
                int price = C3CostStageController.Price[i];
                cards[i].title.text = Names[i];
                cards[i].note.text = (price > 0 ? $"코스트 {price}" : "코스트 없음") + (i == Staff ? "\n한 방" : $"\n데미지 {C3CostStageController.Damage[i]}");
                cards[i].group.alpha = frame.mode == C3CostMode.Strike ? picked ? 1 : .25f : allowed ? 1 : .4f;
                cards[i].root.localScale = cardScale * (picked ? 1.12f : 1);
                cards[i].root.localRotation = Quaternion.Euler(0, 0, wrong ? Mathf.Sin(Time.time * 60) * 3 : 0);
            }

            banner.text = phase == SharedGamePhase.Retrying ? frame.health == 0 ? "체력이 모두 사라졌다! 처음부터 다시"
                    : frame.turnsLeft == 0 ? $"{C3CostStageController.TurnLimit}턴 안에 쓰러뜨려야 한다! 처음부터 다시" : "처음부터 다시"
                : frame.mode switch
                {
                    C3CostMode.Survey when shown < C3CostStageController.SurveyTicks - C3CostStageController.ZoomTicks => $"코스트를 모아 보스를 공격하자! 남은 턴 {frame.turnsLeft}",
                    C3CostMode.Hurt => frame.dropped > 0 ? $"체력 -1, 코스트 절반({frame.dropped}개)을 잃었다!" : "체력 -1",
                    C3CostMode.Choose => frame.wrongUntil > frame.tick ? "코스트가 부족하다!"
                        : frame.opening ? "코스트가 없다! 초록 점프로 주먹부터 날려 보자" : "자기 색 점프로 공격을 고르자!",
                    C3CostMode.Strike when frame.opening && shown >= C3CostStageController.FleeTick => "보스가 도망간다! 쫓아가자",
                    C3CostMode.Strike when frame.turnsLeft == 0 && frame.bossHealth > 0 && shown >= C3CostStageController.FleeTick => "보스를 놓쳤다!",
                    C3CostMode.Victory or C3CostMode.Done => "보스를 쓰러뜨렸다!",
                    _ => ""
                };
            float dark = frame.mode switch
            {
                C3CostMode.Hurt => Mathf.InverseLerp(C3CostStageController.HurtTicks - 12, C3CostStageController.HurtTicks - 2, shown),
                C3CostMode.Strike when frame.bossHealth > 0 => Mathf.InverseLerp(C3CostStageController.StrikeTicks - 14, C3CostStageController.StrikeTicks - 2, shown),
                C3CostMode.Survey => 1 - Mathf.Clamp01(shown / 14f),
                C3CostMode.Map => frame.guardUntil > 0 ? 1 - Mathf.Clamp01(shown / 10f) : 0,
                _ => 0
            };
            fade.color = new Color(.06f, .04f, .09f, dark);
        }

        // 맵을 시작할 때 전체를 한 번 보여준 뒤 병아리에게 다가갑니다.
        private void Follow(C3CostLayout map, in C3CostFrame frame, bool arenaScene, bool cut)
        {
            if (cut) tracking.Reset();
            stageCamera.orthographicSize = 5;
            if (arenaScene)
            {
                tracking.Follow(stageCamera, arena.position);
                return;
            }
            Vector2 origin = map.transform.position;
            bool facingBoss = frame.mode is C3CostMode.Choose or C3CostMode.Strike or C3CostMode.Victory or C3CostMode.Done;
            float high = stageCamera.orthographicSize, wide = high * stageCamera.aspect;
            Vector3 focus = facingBoss ? map.attackPoint.position + new Vector3(4.9f, 1.75f, 0) : player.position + new Vector3(0, .1f, 0);
            focus.x = Clamp(focus.x, origin.x + map.view.xMin, origin.x + map.view.xMax, wide);
            if (!facingBoss) focus.y = Clamp(focus.y, origin.y + map.view.yMin, origin.y + map.view.yMax, high);
            if (frame.mode == C3CostMode.Survey)
            {
                float whole = Mathf.Max(map.view.height * .5f, map.view.width * .5f / stageCamera.aspect) + .3f;
                float t = Mathf.SmoothStep(0, 1, (shown - C3CostStageController.SurveyTicks + C3CostStageController.ZoomTicks) / C3CostStageController.ZoomTicks);
                focus = Vector3.Lerp(origin + map.view.center, focus, t);
                focus.z = stageCamera.transform.position.z;
                stageCamera.orthographicSize = Mathf.Lerp(whole, high, t);
                stageCamera.transform.position = focus;
                return;
            }
            tracking.Follow(stageCamera, focus, 12);
        }

        private static float Clamp(float value, float low, float high, float half)
            => high - low <= half * 2 ? (low + high) * .5f : Mathf.Clamp(value, low + half, high - half);
    }
}
