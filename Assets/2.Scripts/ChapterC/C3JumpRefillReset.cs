using UnityEngine;
using JumpJumpJumpJump.Networking;

namespace JumpJumpJumpJump.ChapterC
{
    /// <summary>Restores C-3 jump crystals whenever either game mode retries the stage.</summary>
    public sealed class C3JumpRefillReset : MonoBehaviour
    {
        private SharedCharacterNetworkController character;
        private CChapterSoloTestPlayer soloPlayer;
        private C1JumpRefillPickup[] pickups;

        private void Awake()
        {
            pickups = FindObjectsByType<C1JumpRefillPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            BindCharacter();
            soloPlayer = FindFirstObjectByType<CChapterSoloTestPlayer>();
            if (soloPlayer) soloPlayer.Retrying += ResetPickups;
        }

        private void Update() => BindCharacter();

        private void BindCharacter()
        {
            SharedCharacterNetworkController found = FindFirstObjectByType<SharedCharacterNetworkController>();
            if (found == character) return;
            if (character) character.StageStateChanged -= OnStageStateChanged;
            character = found;
            if (character) character.StageStateChanged += OnStageStateChanged;
        }

        private void OnStageStateChanged()
        {
            if (character && character.Phase == SharedGamePhase.Retrying) ResetPickups();
        }

        private void ResetPickups()
        {
            foreach (C1JumpRefillPickup pickup in pickups)
                if (pickup) pickup.ResetForAttempt();
        }

        private void OnDestroy()
        {
            if (character) character.StageStateChanged -= OnStageStateChanged;
            if (soloPlayer) soloPlayer.Retrying -= ResetPickups;
        }
    }
}
