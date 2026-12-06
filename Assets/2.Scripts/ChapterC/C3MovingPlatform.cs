using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    /// <summary>Moves the C-3 relay platform horizontally across its marked gap.</summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class C3MovingPlatform : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float travelDistance = 4f;
        [SerializeField, Min(0f)] private float speed = 2.4f;

        private Rigidbody2D body;
        private Vector2 startPosition;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;
            startPosition = body.position;
        }

        private void FixedUpdate()
        {
            float offset = Mathf.PingPong(Time.time * speed, travelDistance * 2f) - travelDistance;
            body.MovePosition(startPosition + Vector2.right * offset);
        }
    }
}
