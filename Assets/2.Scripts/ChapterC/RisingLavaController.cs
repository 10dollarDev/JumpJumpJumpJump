using UnityEngine;
using JumpJumpJumpJump.Networking;

namespace JumpJumpJumpJump.ChapterC
{
    /// <summary>Raises the lava during play and returns it to its start height on retry.</summary>
    [RequireComponent(typeof(BoxCollider2D), typeof(Rigidbody2D))]
    public sealed class RisingLavaController : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float riseSpeed = 0.7f;
        [SerializeField] private SharedCharacterNetworkController character;

        private Rigidbody2D body;
        private SharedCharacterNetworkController observedCharacter;
        private CChapterSoloTestPlayer soloPlayer;
        private Vector2 startPosition;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;
            body.constraints |= RigidbodyConstraints2D.FreezeRotation;
            startPosition = body.position;
            BindCharacter();
            soloPlayer = FindFirstObjectByType<CChapterSoloTestPlayer>();
            if (soloPlayer) soloPlayer.Retrying += ResetForSoloRetry;
        }

        private void FixedUpdate()
        {
            BindCharacter();
            bool playing = character ? character.Phase == SharedGamePhase.Playing : soloPlayer && soloPlayer.IsPlaying;
            if (!playing) return;
            body.MovePosition(body.position + Vector2.up * (riseSpeed * Time.fixedDeltaTime));
        }

        private void BindCharacter()
        {
            if (!character) character = FindFirstObjectByType<SharedCharacterNetworkController>();
            if (observedCharacter == character) return;
            if (observedCharacter) observedCharacter.StageStateChanged -= OnStageStateChanged;
            observedCharacter = character;
            if (observedCharacter) observedCharacter.StageStateChanged += OnStageStateChanged;
        }

        private void OnStageStateChanged()
        {
            if (character && character.Phase == SharedGamePhase.Retrying)
            {
                body.position = startPosition;
                body.linearVelocity = Vector2.zero;
            }
        }

        private void OnDestroy()
        {
            if (observedCharacter) observedCharacter.StageStateChanged -= OnStageStateChanged;
            if (soloPlayer) soloPlayer.Retrying -= ResetForSoloRetry;
        }

        private void ResetForSoloRetry()
        {
            body.position = startPosition;
            body.linearVelocity = Vector2.zero;
        }
    }
}
