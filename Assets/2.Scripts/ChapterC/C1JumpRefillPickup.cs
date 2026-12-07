using UnityEngine;
using JumpJumpJumpJump.Networking;

namespace JumpJumpJumpJump.ChapterC
{
    /// <summary>Refills the four-use jump pool in the C-1 sketch, both online and in local tests.</summary>
    [RequireComponent(typeof(Collider2D))]
    public sealed class C1JumpRefillPickup : MonoBehaviour
    {
        [SerializeField, Min(.1f)] private float respawnSeconds = 3f;

        private Collider2D trigger;
        private Renderer[] visuals;
        private bool collected;
        private float respawnAt;

        private void Awake()
        {
            trigger = GetComponent<Collider2D>();
            trigger.isTrigger = true;
            visuals = GetComponentsInChildren<Renderer>(true);
        }

        private void OnTriggerEnter2D(Collider2D other) => TryCollect(other);
        private void OnTriggerStay2D(Collider2D other) => TryCollect(other);

        private void Update()
        {
            if (collected && Time.time >= respawnAt) SetCollected(false);
        }

        private void TryCollect(Collider2D other)
        {
            if (collected) return;
            Rigidbody2D body = other.attachedRigidbody;
            if (!body) return;

            PlayerTestJump localJump = body.GetComponent<PlayerTestJump>();
            if (localJump)
            {
                if (localJump.RestoreJumpPermissions()) SetCollected(true);
                return;
            }

            JumpPermissionManager manager = body.GetComponent<JumpPermissionManager>();
            if (!manager || !manager.IsSpawned || !manager.IsServer) return;

            bool hasSpentPermission = false;
            for (int i = 0; i < manager.PlayerCount; i++)
                hasSpentPermission |= manager.GetRemainingCount(i) < manager.GetCapacity(i);
            if (hasSpentPermission && manager.TryRecover(true, JumpPlayerColor.Red)) SetCollected(true);
        }

        private void SetCollected(bool value)
        {
            collected = value;
            if (value) respawnAt = Time.time + Mathf.Max(.1f, respawnSeconds);
            trigger.enabled = !value;
            foreach (Renderer visual in visuals) visual.enabled = !value;
        }

        public void ResetForAttempt() => SetCollected(false);
    }
}
