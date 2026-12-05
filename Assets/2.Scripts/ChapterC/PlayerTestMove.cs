using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    /// <summary>Network-free copy of the shared runner's automatic horizontal movement for C test scenes.</summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class PlayerTestMove : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float moveSpeed = 4f;
        [SerializeField] private bool startMovingRight = true;

        private Rigidbody2D body;
        private float direction;
        private bool gameplayEnabled = true;
        private bool originalSimulated;
        private Vector2 pausedVelocity;
        private float pausedAngularVelocity;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            originalSimulated = body.simulated;
            direction = startMovingRight ? 1f : -1f;
        }

        private void FixedUpdate()
        {
            if (!gameplayEnabled) return;
            Vector2 velocity = body.linearVelocity;
            velocity.x = direction * moveSpeed;
            body.linearVelocity = velocity;
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (!gameplayEnabled) return;
            foreach (ContactPoint2D contact in collision.contacts)
            {
                bool hitSide = Mathf.Abs(contact.normal.x) > Mathf.Abs(contact.normal.y);
                bool hitInFront = contact.normal.x * direction < 0f;
                if (!hitSide || !hitInFront) continue;
                direction *= -1f;
                Vector2 velocity = body.linearVelocity;
                velocity.x = direction * moveSpeed;
                body.linearVelocity = velocity;
                break;
            }
        }

        public void SetGameplayEnabled(bool enabled)
        {
            if (gameplayEnabled == enabled) return;
            gameplayEnabled = enabled;
            if (!enabled)
            {
                pausedVelocity = body.linearVelocity;
                pausedAngularVelocity = body.angularVelocity;
                body.simulated = false;
                return;
            }

            body.simulated = originalSimulated;
            body.linearVelocity = pausedVelocity;
            body.angularVelocity = pausedAngularVelocity;
            ApplyHorizontalVelocity();
        }

        public void ResetMovement()
        {
            direction = startMovingRight ? 1f : -1f;
            pausedVelocity = Vector2.zero;
            pausedAngularVelocity = 0f;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
            if (gameplayEnabled) ApplyHorizontalVelocity();
        }

        private void ApplyHorizontalVelocity()
        {
            Vector2 velocity = body.linearVelocity;
            velocity.x = direction * moveSpeed;
            body.linearVelocity = velocity;
        }
    }
}
