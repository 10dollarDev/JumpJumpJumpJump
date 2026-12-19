using JumpJumpJumpJump.Networking;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JumpJumpJumpJump.ChapterC
{
    [DefaultExecutionOrder(500)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed class ChapterCLocalPlaytest : MonoBehaviour
    {
        [SerializeField, Range(2, 4)] private int simulatedPlayers = 2;

        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private int nextSlot;
        private int heldSlot = -1;
        private float retryAt;
        private Vector3? checkpoint;
        private bool checkpointDirection;

        internal SharedGamePhase Phase { get; private set; } = SharedGamePhase.Loading;
        internal bool HasCheckpoint => checkpoint.HasValue;

        private void Start()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            character.InitializeLocalPlaytest(simulatedPlayers);
            Restart(false);
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard?.rKey.wasPressedThisFrame == true)
            {
                Restart(false);
                return;
            }
            if (Phase == SharedGamePhase.Retrying && Time.unscaledTime >= retryAt)
            {
                Restart(true);
                return;
            }
            if (Phase != SharedGamePhase.Playing || keyboard == null) return;
            if (keyboard.spaceKey.wasPressedThisFrame) PressJump();
            if (keyboard.spaceKey.wasReleasedThisFrame) ReleaseJump();
        }

        private void PressJump()
        {
            int slot = nextSlot;
            for (int offset = 0; offset < simulatedPlayers; offset++)
            {
                int candidate = (nextSlot + offset) % simulatedPlayers;
                if (permissions.GetRemainingCount(candidate) == 0) continue;
                slot = candidate;
                break;
            }
            if (!character.SendLocalPlaytestJump(slot, true)) return;
            heldSlot = slot;
            nextSlot = (slot + 1) % simulatedPlayers;
        }

        private void ReleaseJump()
        {
            if (heldSlot < 0) return;
            character.SendLocalPlaytestJump(heldSlot, false);
            heldSlot = -1;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && character) ReleaseJump();
        }

        internal bool Resolve(bool cleared, float delay)
        {
            if (Phase != SharedGamePhase.Playing) return false;
            retryAt = Time.unscaledTime + delay;
            SetPhase(cleared ? SharedGamePhase.Cleared : SharedGamePhase.Retrying);
            return true;
        }

        internal bool SaveCheckpoint(Vector3 position, bool movingRight)
        {
            if (Phase != SharedGamePhase.Playing) return false;
            checkpoint = position;
            checkpointDirection = movingRight;
            return true;
        }

        private void Restart(bool useCheckpoint)
        {
            if (!useCheckpoint) checkpoint = null;
            nextSlot = 0;
            SetPhase(SharedGamePhase.Loading);
            character.ResetLocalPlaytest(checkpoint, checkpointDirection);
            SetPhase(SharedGamePhase.Playing);
        }

        private void SetPhase(SharedGamePhase phase)
        {
            if (phase != SharedGamePhase.Playing) ReleaseJump();
            Phase = phase;
            character.RefreshLocalPlaytest();
        }
    }
}
