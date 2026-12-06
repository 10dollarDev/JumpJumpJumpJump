using UnityEngine;
using UnityEngine.InputSystem;

namespace JumpJumpJumpJump.ChapterC
{
    /// <summary>Local test-only jump controller mirroring PlayerJump values without Netcode dependencies.</summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
    public sealed class PlayerTestJump : MonoBehaviour
    {
        public const int JumpCapacity = 4;

        [SerializeField, Min(0f)] private float jumpVelocity = 7f;
        [SerializeField, Min(0f)] private float jumpHoldAcceleration = 18f;
        [SerializeField, Min(0.01f)] private float maxJumpHoldTime = 0.35f;
        [SerializeField, Min(1f)] private float fallGravityMultiplier = 1.4f;
        [SerializeField, Range(0f, 1f)] private float jumpReleaseVelocityMultiplier = 0.55f;
        [SerializeField] private LayerMask groundLayers = ~0;

        private readonly ContactPoint2D[] groundContacts = new ContactPoint2D[16];
        private readonly RaycastHit2D[] groundRayHits = new RaycastHit2D[8];
        private Rigidbody2D body;
        private Collider2D bodyCollider;
        private float baseGravityScale;
        private float jumpHoldTime;
        private float inputExpiresAt;
        private float screenButtonHeldUntil;
        private int remainingJumps = JumpCapacity;
        private bool airborneFromJump;
        private bool jumpButtonHeld;
        private bool inputQueued;
        private bool gameplayEnabled = true;

        public int RemainingJumps => remainingJumps;

        public bool RestoreJumpPermissions()
        {
            if (remainingJumps >= JumpCapacity) return false;
            remainingJumps = JumpCapacity;
            return true;
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            bodyCollider = GetComponent<Collider2D>();
            baseGravityScale = body.gravityScale;
        }

        private void Update()
        {
            if (!gameplayEnabled) return;

            Keyboard keyboard = Keyboard.current;
            bool pressed = keyboard != null && (keyboard.spaceKey.wasPressedThisFrame
                || keyboard.wKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame);
            bool held = Time.time < screenButtonHeldUntil || keyboard != null
                && (keyboard.spaceKey.isPressed || keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed);
            bool released = keyboard != null && (keyboard.spaceKey.wasReleasedThisFrame
                || keyboard.wKey.wasReleasedThisFrame || keyboard.upArrowKey.wasReleasedThisFrame);

            if (pressed) QueueJumpInput();
            if (inputQueued)
            {
                if (Time.time > inputExpiresAt)
                    inputQueued = false;
                else if (TryJump())
                {
                    inputQueued = false;
                    jumpButtonHeld = held;
                    if (!jumpButtonHeld) ReleaseJump();
                }
            }

            if (jumpButtonHeld && (!held || released)) ReleaseJump();
        }

        private void FixedUpdate()
        {
            if (!gameplayEnabled) return;
            if (airborneFromJump && IsGrounded()) airborneFromJump = false;
            UpdateJumpHold();
            UpdateGravity();
        }

        private void QueueJumpInput()
        {
            if (remainingJumps <= 0) return;
            inputQueued = true;
            inputExpiresAt = Time.time + 0.2f;
        }

        private bool TryJump()
        {
            if (remainingJumps <= 0 || !airborneFromJump && !IsGrounded()) return false;

            Vector2 velocity = body.linearVelocity;
            velocity.y = jumpVelocity;
            body.linearVelocity = velocity;

            jumpButtonHeld = true;
            jumpHoldTime = 0f;
            airborneFromJump = true;
            remainingJumps--;
            return true;
        }

        private void ReleaseJump()
        {
            jumpButtonHeld = false;
            if (body.linearVelocity.y <= 0f) return;
            Vector2 velocity = body.linearVelocity;
            velocity.y *= jumpReleaseVelocityMultiplier;
            body.linearVelocity = velocity;
        }

        private void UpdateJumpHold()
        {
            if (!jumpButtonHeld) return;
            jumpHoldTime += Time.fixedDeltaTime;
            if (jumpHoldTime >= maxJumpHoldTime || body.linearVelocity.y <= 0f)
            {
                jumpButtonHeld = false;
                return;
            }

            Vector2 velocity = body.linearVelocity;
            velocity.y += jumpHoldAcceleration * Time.fixedDeltaTime;
            body.linearVelocity = velocity;
        }

        private void UpdateGravity()
        {
            body.gravityScale = body.linearVelocity.y < 0f
                ? baseGravityScale * fallGravityMultiplier
                : baseGravityScale;
        }

        private bool IsGrounded()
        {
            if (!bodyCollider || body.linearVelocity.y > 0.01f) return false;

            var filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(groundLayers);
            int contactCount = bodyCollider.GetContacts(filter, groundContacts);
            for (int i = 0; i < contactCount; i++)
                if (groundContacts[i].normal.y > 0.5f) return true;

            Bounds bounds = bodyCollider.bounds;
            float probeDistance = Mathf.Max(0.08f, bounds.extents.y * 0.16f);
            float footY = bounds.min.y + 0.025f;
            float sideOffset = bounds.extents.x * 0.55f;
            return HasGroundBelow(new Vector2(bounds.center.x - sideOffset, footY), probeDistance)
                || HasGroundBelow(new Vector2(bounds.center.x + sideOffset, footY), probeDistance);
        }

        private bool HasGroundBelow(Vector2 origin, float distance)
        {
            int count = Physics2D.RaycastNonAlloc(origin, Vector2.down, groundRayHits, distance, groundLayers);
            for (int i = 0; i < count; i++)
            {
                Collider2D hit = groundRayHits[i].collider;
                if (hit && !hit.isTrigger && hit.attachedRigidbody != body && groundRayHits[i].normal.y > 0.5f)
                    return true;
            }
            return false;
        }

        public void SetGameplayEnabled(bool enabled)
        {
            gameplayEnabled = enabled;
            inputQueued = false;
            if (!enabled) jumpButtonHeld = false;
        }

        public void ResetForStageRestart()
        {
            remainingJumps = JumpCapacity;
            airborneFromJump = false;
            jumpButtonHeld = false;
            inputQueued = false;
            jumpHoldTime = 0f;
            body.gravityScale = baseGravityScale;
            Vector2 velocity = body.linearVelocity;
            velocity.y = 0f;
            body.linearVelocity = velocity;
        }

        private void OnGUI()
        {
            if (!gameplayEnabled) return;
            const float buttonWidth = 150f;
            const float buttonHeight = 58f;
            Rect jumpButton = new(Screen.width - buttonWidth - 24f, Screen.height - buttonHeight - 52f,
                buttonWidth, buttonHeight);
            if (GUI.Button(jumpButton, "JUMP\nSpace / W / ↑"))
            {
                QueueJumpInput();
                screenButtonHeldUntil = Time.time + 0.12f;
            }

            GUI.Label(new Rect(18f, 18f, 220f, 30f), $"Jumps: {remainingJumps}/{JumpCapacity}",
                new GUIStyle(GUI.skin.label)
                {
                    fontSize = 22,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = Color.white }
                });
        }
    }
}
