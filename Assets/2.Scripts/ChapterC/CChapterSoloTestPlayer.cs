using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JumpJumpJumpJump.ChapterC
{
    /// <summary>Offline stage lifecycle/input adapter that uses the real PlayerMove and PlayerJump components.</summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(PlayerMove), typeof(PlayerJump))]
    public sealed class CChapterSoloTestPlayer : MonoBehaviour
    {
        private const int SoloJumpCapacity = 4;

        public static CChapterSoloTestPlayer Active { get; private set; }

        private Rigidbody2D body;
        private PlayerMove movement;
        private PlayerJump jump;
        private Vector2 startPosition;
        private bool terminal;
        private float terminalUntil;
        private bool jumpButtonHeld;
        private bool jumpInputQueued;
        private float jumpInputExpiresAt;
        private float screenJumpHeldUntil;
        private const float JumpInputBufferSeconds = .2f;
        private int remainingJumpPermissions;

        public bool IsPlaying => !terminal || Time.time >= terminalUntil;
        public bool IsTerminal => terminal && Time.time >= terminalUntil;
        public event System.Action Retrying;

        private void Awake()
        {
            Active = this;
            body = GetComponent<Rigidbody2D>();
            movement = GetComponent<PlayerMove>();
            jump = GetComponent<PlayerJump>();
            startPosition = body.position;
            remainingJumpPermissions = SoloJumpCapacity;
            movement.SetSoloTestMode(true);
            jump.SetSoloTestMode(true);
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (IsTerminal && keyboard != null && keyboard.rKey.wasPressedThisFrame)
                Restart();
            if (terminal && Time.time >= terminalUntil) Restart();
            if (terminal) return;

            bool jumpPressed = keyboard != null && (
                keyboard.spaceKey.wasPressedThisFrame ||
                keyboard.upArrowKey.wasPressedThisFrame ||
                keyboard.wKey.wasPressedThisFrame);
            bool jumpHeld = Time.time < screenJumpHeldUntil || keyboard != null && (
                keyboard.spaceKey.isPressed || keyboard.upArrowKey.isPressed || keyboard.wKey.isPressed);
            bool jumpReleased = jumpButtonHeld && !jumpHeld || keyboard != null &&
                (keyboard.spaceKey.wasReleasedThisFrame || keyboard.upArrowKey.wasReleasedThisFrame ||
                 keyboard.wKey.wasReleasedThisFrame);

            if (jumpPressed || jumpHeld && !jumpButtonHeld && !jumpInputQueued)
                QueueJumpInput();

            if (jumpInputQueued)
            {
                if (remainingJumpPermissions <= 0)
                    jumpInputQueued = false;
                else
                {
                    if (jumpHeld) jumpInputExpiresAt = Time.time + JumpInputBufferSeconds;
                    if (Time.time > jumpInputExpiresAt)
                        jumpInputQueued = false;
                    else if (jump.TryJumpFromPermission(0))
                    {
                        jumpInputQueued = false;
                        remainingJumpPermissions--;
                        jumpButtonHeld = jumpHeld;
                        if (!jumpButtonHeld) jump.ReleaseJumpForPlayer(0);
                    }
                }
            }

            if (jumpButtonHeld && jumpReleased)
            {
                jump.ReleaseJumpForPlayer(0);
                jumpButtonHeld = false;
            }
        }

        private void QueueJumpInput()
        {
            jumpInputQueued = true;
            jumpInputExpiresAt = Time.time + JumpInputBufferSeconds;
        }

        public void Fail()
        {
            if (terminal) return;
            terminal = true;
            terminalUntil = Time.time + .65f;
            StopRunner();
            StartCoroutine(RestartAfterBeat());
        }

        public void Clear()
        {
            if (terminal) return;
            terminal = true;
            terminalUntil = Time.time + 999999f;
            StopRunner();
        }

        public void Restart()
        {
            terminal = false;
            jumpButtonHeld = false;
            remainingJumpPermissions = SoloJumpCapacity;
            jumpInputQueued = false;
            movement.SetGameplayEnabled(true);
            jump.SetGameplayEnabled(true);
            body.position = startPosition;
            body.linearVelocity = Vector2.zero;
            movement.ResetMovement();
            jump.ResetForStageRestart();
            Retrying?.Invoke();
        }

        private void StopRunner()
        {
            jumpButtonHeld = false;
            jumpInputQueued = false;
            movement.SetGameplayEnabled(false);
            jump.SetGameplayEnabled(false);
        }

        private IEnumerator RestartAfterBeat()
        {
            yield return new WaitForSeconds(.65f);
            if (terminal && Time.time < terminalUntil + .1f) Restart();
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
        }

        private void OnGUI()
        {
            const float buttonWidth = 150f;
            const float buttonHeight = 58f;
            Rect jumpButton = new Rect(Screen.width - buttonWidth - 24f,
                Screen.height - buttonHeight - 52f, buttonWidth, buttonHeight);
            if (!terminal && GUI.Button(jumpButton, "JUMP\nSpace / W / ↑"))
            {
                QueueJumpInput();
                screenJumpHeldUntil = Time.time + .18f;
            }

            GUI.Label(new Rect(18, Screen.height - 38, 520, 24),
                IsTerminal ? "Stage cleared  |  R: retry" : "SPACE / W / UP or on-screen JUMP  |  Auto retry  |  R: retry",
                new GUIStyle(GUI.skin.label) { fontSize = 18, normal = { textColor = Color.white } });
            GUI.Label(new Rect(18, 18, 220, 30),
                $"Jumps: {remainingJumpPermissions}/{SoloJumpCapacity}",
                new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } });
        }
    }
}
