using JumpJumpJumpJump.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace JumpJumpJumpJump.ChapterC
{
    // 호스트가 보낸 상태를 읽어 문지기, 던전과 카메라를 그립니다. 판정은 하지 않습니다.
    public sealed class C1SwordView : MonoBehaviour
    {
        [Header("월드")]
        public Camera stageCamera;
        public Sprite[] chickRun;
        public Sprite chickJump;
        [Tooltip("얻은 뒤 병아리가 들고 다니는 검")] public SpriteRenderer heldSword;
        [Tooltip("철창 밖에 놓인 팀 회복 그림. 배치의 순서와 같음")] public SpriteRenderer[] refillArts;
        [Tooltip("던전에서만 보이는 배경. 카메라를 따라가며 조금씩 밀림")] public Transform cave;

        [Header("화면")]
        public GameObject bubble;
        public Text line, banner;
        public Image fade;
        [TextArea] public string blocked = "무기도 없이 들어가려고?\n검부터 구해 와라!";
        [TextArea] public string welcome = "오… 검을 구해 왔군.\n지나가라!";

        private const float GateSize = 4, DungeonSize = 5, ButtonDown = .07f, ButtonUp = .13f;

        private C1SwordStageController stage;
        private C1SwordLayout layout;
        private Transform player;
        private SpriteRenderer chick;
        private Sprite idle;
        private StageCameraFollow.Tracking tracking;
        private Vector3 barsClosed, guardHome;
        private float shown, shownClock;
        private C1SwordMode shownMode;
        private int shownAttempt = -1;

        internal void Bind(C1SwordStageController owner, Transform body)
        {
            stage = owner;
            layout = owner.Layout;
            player = body;
            chick = body.Find("Chick Art").GetComponent<SpriteRenderer>();
            idle = chick.sprite;
            barsClosed = layout.bars.position;
            guardHome = layout.guard.position;
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Noto Sans CJK KR", "Arial" }, 34);
            if (font) line.font = banner.font = font;
        }

        // 상태를 받는 사이의 움직임은 각 PC에서 이어서 계산합니다.
        private static float Glide(float value, int target, bool snap, bool running)
            => snap || Mathf.Abs(value - target) > 12 ? target
                : value + (running ? Time.deltaTime / C1SwordLayout.Tick : 0) + (target - value) * Mathf.Min(1, Time.deltaTime * 4);

        internal void Present(in C1SwordFrame frame, SharedGamePhase phase)
        {
            bool cut = frame.attempt != shownAttempt, playing = phase == SharedGamePhase.Playing;
            shown = Glide(shown, frame.tick, cut || frame.mode != shownMode, playing);
            shownClock = Glide(shownClock, frame.clock, cut, playing && frame.mode == C1SwordMode.Dungeon);
            shownMode = frame.mode;
            shownAttempt = frame.attempt;

            DrawGate(frame);
            DrawCage(layout.refillCage, frame.refillPressed, (frame.refills & 1) != 0);
            DrawCage(layout.swordCage, frame.swordPressed, frame.sword);
            for (int i = 0; i < refillArts.Length; i++) refillArts[i].enabled = (frame.refills & 2ul << i) == 0;
            foreach (var hammer in layout.hammers) hammer.body.localPosition = hammer.At(shownClock * C1SwordLayout.Tick);
            DrawChick(frame, phase);
            DrawScreen(frame);
            Follow(frame, cut);
        }

        private void DrawGate(in C1SwordFrame frame)
        {
            float open = frame.mode == C1SwordMode.Drop ? Mathf.Clamp01(shown / 8) : 0;
            layout.leftLeaf.localRotation = Quaternion.Euler(0, 0, -82 * open);
            layout.rightLeaf.localRotation = Quaternion.Euler(0, 0, 82 * open);
            layout.pitCover.SetActive(frame.mode != C1SwordMode.Drop);
            float lift = frame.mode is C1SwordMode.Enter or C1SwordMode.Done ? 1
                : frame.mode == C1SwordMode.Return ? Mathf.SmoothStep(0, 1, (shown - C1SwordStageController.OpenTick) / 45) : 0;
            layout.bars.position = barsClosed + Vector3.up * (2.6f * lift);
            Color inside = layout.opening.color;
            inside.a = lift;
            layout.opening.color = inside;
            layout.guard.position = Vector3.Lerp(guardHome, layout.aside.position, lift);
        }

        private void DrawCage(C1SwordLayout.Cage item, int pressedAt, bool taken)
        {
            float height = item.Height(pressedAt, shownClock);
            bool falling = item.Falling(pressedAt, shownClock);
            var art = item.item.transform.GetChild(0);
            art.gameObject.SetActive(!taken);
            art.localPosition = new Vector3(0, height - item.item.transform.localPosition.y + FloorOf(item), 0);
            Color tint = item.cage.color;
            tint.a = falling ? .35f : 1;
            item.cage.color = tint;
            Vector3 button = item.button.localPosition;
            button.y = Mathf.MoveTowards(button.y, pressedAt > 0 ? ButtonDown : ButtonUp, Time.deltaTime * 2);
            item.button.localPosition = button;
        }

        // 스위치 받침과 물건은 같은 바닥에 놓입니다.
        private static float FloorOf(C1SwordLayout.Cage item) => item.button.parent.localPosition.y;

        private void DrawChick(in C1SwordFrame frame, SharedGamePhase phase)
        {
            bool running = frame.mode is C1SwordMode.Arrive or C1SwordMode.Dungeon or C1SwordMode.Enter;
            ChickAnimation.ShowSynced(chick, running, frame.airborne && frame.mode != C1SwordMode.Arrive, (int)shown, idle, chickRun, chickJump);
            chick.enabled = frame.mode != C1SwordMode.Done;
            chick.flipX = frame.left;
            chick.color = phase == SharedGamePhase.Retrying && Mathf.Repeat(Time.time, .16f) < .08f ? new Color(1, .45f, .45f) : Color.white;
            heldSword.enabled = frame.sword && chick.enabled;
            float side = frame.left ? -1 : 1;
            heldSword.transform.SetPositionAndRotation(player.position + new Vector3(.42f * side, .12f, 0), Quaternion.Euler(0, 0, 180 - 38 * side));
        }

        private void DrawScreen(in C1SwordFrame frame)
        {
            bool talking = frame.mode == C1SwordMode.Talk || frame.mode == C1SwordMode.Drop && shown < 14;
            bubble.SetActive(talking || frame.mode is C1SwordMode.Return or C1SwordMode.Enter);
            line.text = talking ? blocked : welcome;
            float held = (shownClock - frame.swordTaken) * C1SwordLayout.Tick;
            banner.text = frame.mode != C1SwordMode.Dungeon ? ""
                : frame.swordTaken > 0 && held < 1.6f ? "검을 얻었다!" : shownClock < 90 ? "던전에서 검을 찾자!" : "";
            float dark = frame.mode switch
            {
                C1SwordMode.Drop => Mathf.InverseLerp(14, 26, shown),
                C1SwordMode.Dungeon => 1 - Mathf.Clamp01(shown / 10),
                C1SwordMode.Return => 1 - Mathf.Clamp01(shown / 14),
                _ => 0
            };
            fade.color = new Color(.06f, .04f, .09f, dark);
        }

        private void Follow(in C1SwordFrame frame, bool cut)
        {
            if (cut) tracking.Reset();
            bool dungeon = frame.mode == C1SwordMode.Dungeon;
            stageCamera.orthographicSize = dungeon ? DungeonSize : GateSize;
            Vector3 focus = layout.post.position;
            if (dungeon)
            {
                focus = tracking.Focus(player.position, frame.left);
                Vector2 origin = layout.entrance.parent.position;
                float high = DungeonSize, wide = high * stageCamera.aspect;
                focus.x = Mathf.Clamp(focus.x, origin.x + layout.view.xMin + wide, origin.x + layout.view.xMax - wide);
                focus.y = Mathf.Clamp(focus.y, origin.y + layout.view.yMin + high, origin.y + layout.view.yMax - high);
            }
            tracking.Follow(stageCamera, focus, 12);
            cave.gameObject.SetActive(dungeon);
            Vector3 moved = stageCamera.transform.position - layout.entrance.position;
            cave.localPosition = new Vector3(2.6f - moved.x * .045f, .8f - moved.y * .09f, cave.localPosition.z);
        }
    }
}
