using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    [RequireComponent(typeof(Collider2D))]
    public sealed class CChapterTestJumpRecoveryPickup : MonoBehaviour
    {
        [SerializeField, Min(.1f)] private float respawnSeconds = 3f;

        private Collider2D pickupCollider;
        private Renderer[] visuals;
        private CChapterSoloTestPlayer player;
        private bool collected;
        private float respawnAt;

        private void Awake()
        {
            pickupCollider = GetComponent<Collider2D>();
            pickupCollider.isTrigger = true;
            visuals = GetComponentsInChildren<Renderer>(true);
        }

        private void Start()
        {
            player = FindFirstObjectByType<CChapterSoloTestPlayer>();
            if (player) player.Retrying += ResetForAttempt;
        }

        private void OnTriggerEnter2D(Collider2D other) => TryCollect(other);
        private void OnTriggerStay2D(Collider2D other) => TryCollect(other);

        private void Update()
        {
            if (collected && Time.time >= respawnAt) ResetForAttempt();
        }

        private void TryCollect(Collider2D other)
        {
            if (collected) return;
            Rigidbody2D body = other.attachedRigidbody;
            PlayerTestJump jump = body ? body.GetComponent<PlayerTestJump>() : null;
            if (!jump || !jump.RestoreJumpPermissions()) return;

            collected = true;
            respawnAt = Time.time + Mathf.Max(.1f, respawnSeconds);
            pickupCollider.enabled = false;
            foreach (Renderer visual in visuals) visual.enabled = false;
        }

        private void ResetForAttempt()
        {
            collected = false;
            if (pickupCollider) pickupCollider.enabled = true;
            if (visuals == null) return;
            foreach (Renderer visual in visuals)
                if (visual) visual.enabled = true;
        }

        private void OnDestroy()
        {
            if (player) player.Retrying -= ResetForAttempt;
        }
    }
}
