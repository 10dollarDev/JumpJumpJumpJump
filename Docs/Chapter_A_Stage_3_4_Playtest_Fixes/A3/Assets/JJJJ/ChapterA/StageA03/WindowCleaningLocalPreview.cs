using System;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace JJJJ.ChapterA.StageA03
{
    // Standalone preview. The released stage uses the project's shared mover instead.
    public sealed class WindowCleaningLocalPreview : MonoBehaviour
    {
        const float Step = 1f / 120f;
        const float Half = .22f;
        const float Body = .52f;
        const float Speed = 2.30f;
        const float Epsilon = .00001f;

        [Serializable] public sealed class GuidePane { public GuideJump[] jumps; }
        [Serializable] public sealed class GuideJump { public int frame, holdFrames, preferredPlayerSlot; }

        public WindowCleaningStage stage;
        public Transform chick;
        [Range(2, 4)] public int players = 4;
        public GuidePane[] guides;
        int firstWindow, frame, nextGuideJump, guideRelease;
        bool guide;

        readonly int[] rights = new int[4];
        readonly int[] caps = new int[4];
        Vector2 feet;
        Collider2D support;
        SpriteRenderer characterBody;
        float vertical, carry;
        int holdTicks;
        int facing = 1, pendingInput = -1, heldInput = -1;
        bool airborneJump, activeHold;

        void OnEnable()
        {
            stage.AttemptStarted += ResetAttempt;
            stage.TryRestorePlayerJump = Restore;
        }

        void OnDisable()
        {
            stage.AttemptStarted -= ResetAttempt;
            stage.TryRestorePlayerJump = null;
        }

        void Start()
        {
            characterBody = chick.Find("Body").GetComponent<SpriteRenderer>();
            Restart();
        }

        void Restart()
        {
            Array.Clear(caps, 0, caps.Length);
            for (int i = 0; i < 4; i++) caps[i % players]++;
            stage.StartRun(players, firstWindow);
        }

        void ResetAttempt(int window)
        {
            feet = stage.transform.InverseTransformPoint(stage.Spawn.position);
            frame = nextGuideJump = guideRelease = 0;
            support = null;
            facing = 1;
            vertical = 0;
            pendingInput = heldInput = -1;
            airborneJump = activeHold = false;
            Array.Copy(caps, rights, caps.Length);
            PositionChick();
        }

        bool Restore(int slot)
        {
            if (rights[slot] >= caps[slot]) return false;
            rights[slot]++;
            return true;
        }

        void Update()
        {
            ReadInput();
            carry += Mathf.Min(Time.deltaTime, .1f);
            while (carry >= Step)
            {
                Advance();
                carry -= Step;
            }
            PositionChick();
        }

        void ReadInput()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.rKey.wasPressedThisFrame) Restart();
            if (guide) return;
            if (keyboard.spaceKey.wasPressedThisFrame) Queue(4);
            if (keyboard.digit1Key.wasPressedThisFrame) Queue(0);
            if (keyboard.digit2Key.wasPressedThisFrame) Queue(1);
            if (keyboard.digit3Key.wasPressedThisFrame) Queue(2);
            if (keyboard.digit4Key.wasPressedThisFrame) Queue(3);
            bool held = heldInput switch
            {
                4 => keyboard.spaceKey.isPressed, 0 => keyboard.digit1Key.isPressed,
                1 => keyboard.digit2Key.isPressed, 2 => keyboard.digit3Key.isPressed,
                3 => keyboard.digit4Key.isPressed, _ => false,
            };
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.R)) Restart();
            if (guide) return;
            if (Input.GetKeyDown(KeyCode.Space)) Queue(4);
            for (int i = 0; i < 4; i++)
                if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i))) Queue(i);
            bool held = heldInput == 4 ? Input.GetKey(KeyCode.Space)
                : heldInput >= 0 && Input.GetKey((KeyCode)((int)KeyCode.Alpha1 + heldInput));
#else
            if (guide) return;
            bool held = false;
#endif
            if (!held) activeHold = false;
        }

        void Queue(int key)
        {
            pendingInput = heldInput = key;
            activeHold = true;
        }

        void PositionChick()
        {
            chick.position = stage.transform.TransformPoint(feet);
            Vector3 s = chick.localScale;
            s.x = facing * Mathf.Abs(s.x);
            chick.localScale = s;
        }

        void Advance()
        {
            if (stage.Phase != CleaningPhase.Playing)
            {
                pendingInput = -1;
                Vector2 world = stage.transform.TransformPoint(feet);
                stage.HostStep(Step, world, new Bounds(world, Vector3.zero), false, false);
                return;
            }

            if (guide)
            {
                if (frame >= guideRelease) activeHold = false;
                GuideJump[] route = guides[stage.WindowIndex].jumps;
                if (nextGuideJump < route.Length && route[nextGuideJump].frame == frame)
                {
                    GuideJump jump = route[nextGuideJump++];
                    Queue((jump.preferredPlayerSlot - 1) % players);
                    guideRelease = frame + Mathf.Max(1, jump.holdFrames);
                }
            }
            frame++;
            float floor = stage.transform.InverseTransformPoint(stage.Spawn.position).y;
            float left = stage.transform.InverseTransformPoint(stage.LeftReturn.position).x;
            float right = stage.transform.InverseTransformPoint(stage.RightTurn.position).x;
            Collider2D[] solids = stage.ActivePane.solids;
            if (support != null && !Overlaps(LocalBounds(support))) support = null;

            if (pendingInput >= 0)
            {
                int slot = pendingInput < 4 ? pendingInput : Array.FindIndex(rights, n => n > 0);
                pendingInput = -1;
                bool canJump = support != null || feet.y <= floor + Epsilon || (airborneJump && vertical > Epsilon);
                if (canJump && slot >= 0 && rights[slot] > 0)
                {
                    rights[slot]--;
                    support = null;
                    vertical = 3.75f;
                    holdTicks = 0;
                    airborneJump = true;
                }
            }

            if (support == null)
            {
                float next = Mathf.Max(floor, feet.y + vertical * Step);
                float ceiling = float.PositiveInfinity;
                Collider2D landing = null;
                foreach (Collider2D solid in solids)
                {
                    Bounds bounds = LocalBounds(solid);
                    if (!Overlaps(bounds)) continue;
                    if (vertical > 0 && feet.y + Body <= bounds.min.y + Epsilon && next + Body > bounds.min.y)
                        ceiling = Mathf.Min(ceiling, bounds.min.y);
                    if (vertical <= 0 && next <= bounds.max.y && feet.y + Epsilon >= bounds.max.y &&
                        (landing == null || bounds.max.y > LocalBounds(landing).max.y))
                        landing = solid;
                }
                if (landing != null)
                {
                    feet.y = LocalBounds(landing).max.y;
                    support = landing;
                    vertical = 0;
                    airborneJump = false;
                }
                else if (!float.IsPositiveInfinity(ceiling))
                {
                    feet.y = ceiling - Body;
                    vertical = 0;
                }
                else
                {
                    feet.y = next;
                    if (next <= floor)
                    {
                        vertical = 0;
                        airborneJump = false;
                    }
                    else
                        vertical -= (activeHold && holdTicks < 21 && vertical > 0 ? 4.7f : 10) * Step;
                }
            }
            holdTicks++;

            float nextX = Mathf.Clamp(feet.x + facing * Speed * Step, left, right);
            bool hitSide = false;
            foreach (Collider2D solid in solids)
            {
                Bounds bounds = LocalBounds(solid);
                if (feet.y >= bounds.max.y - Epsilon || feet.y + Body <= bounds.min.y + Epsilon) continue;
                if (facing > 0 && feet.x + Half <= bounds.min.x + Epsilon && nextX + Half >= bounds.min.x)
                {
                    nextX = Mathf.Min(nextX, bounds.min.x - Half);
                    hitSide = true;
                }
                if (facing < 0 && feet.x - Half >= bounds.max.x - Epsilon && nextX - Half <= bounds.max.x)
                {
                    nextX = Mathf.Max(nextX, bounds.max.x + Half);
                    hitSide = true;
                }
            }

            feet.x = nextX;
            bool returned = facing < 0 && nextX <= left + Epsilon && !hitSide;
            bool grounded = feet.y <= floor + Epsilon;

            if (hitSide || (facing > 0 && nextX >= right - Epsilon))
                facing = -facing;
            PositionChick();
            stage.HostStep(Step, stage.transform.TransformPoint(feet), characterBody.bounds, returned, grounded);
        }

        // The wide preview follows the reference course in stage space. Only the
        // scene's scale affects positions sent to the world-space stage rules.
        Bounds LocalBounds(Collider2D collider)
        {
            Bounds world = collider.bounds;
            Bounds local = new Bounds();
            local.SetMinMax(stage.transform.InverseTransformPoint(world.min),
                stage.transform.InverseTransformPoint(world.max));
            return local;
        }

        bool Overlaps(Bounds bounds) =>
            feet.x + Half > bounds.min.x + Epsilon && feet.x - Half < bounds.max.x - Epsilon;

        void OnGUI()
        {
            Rect hud = new Rect(12, 12, Mathf.Min(560, Screen.width - 24), 195);
            GUILayout.BeginArea(hud, GUI.skin.box);
            GUILayout.Label($"유리 {stage.WindowIndex + 1}/{stage.WindowCount}   얼룩 {stage.CleanedCount}/{stage.ActivePane.stains.Length}   남은 시간 {Mathf.CeilToInt(stage.Remaining)}초");
            GUILayout.Label($"점프권   1: {rights[0]}   2: {rights[1]}   3: {rights[2]}   4: {rights[3]}");
            GUILayout.Label("Space · 사용 가능한 권한으로 점프   /   1–4 · 개인 점프   /   R · 재시작");
            GUILayout.BeginHorizontal();
            for (int i = 2; i <= 4; i++)
                if (GUILayout.Button($"{i}인 테스트")) { players = i; Restart(); }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            for (int i = 0; i < stage.WindowCount; i++)
                if (GUILayout.Button($"{i + 1}번부터")) { firstWindow = i; Restart(); }
            if (GUILayout.Button(guide ? "직접 플레이" : "공략 보기")) { guide = !guide; Restart(); }
            GUILayout.EndHorizontal();
            if (stage.Phase == CleaningPhase.Cleared) GUILayout.Label("청소 완료");
            if (stage.Phase == CleaningPhase.TimedOut) GUILayout.Label("시간 초과");
            GUILayout.EndArea();
        }
    }
}
