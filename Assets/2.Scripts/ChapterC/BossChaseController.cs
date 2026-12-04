using UnityEngine;
using JumpJumpJumpJump.Networking;

namespace JumpJumpJumpJump.ChapterC
{
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
    public sealed class BossChaseController : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float retreatSpeed = 1.2f;
        [SerializeField] private float leftLimitX = 12f;
        [SerializeField] private float rightLimitX = 28f;
        [SerializeField, Min(1)] private int cannonHitsToDefeat = 3;
        [SerializeField] private SharedCharacterNetworkController character;
        [SerializeField] private SpriteRenderer visual;

        private Rigidbody2D body;
        private Vector2 startPosition;
        private SharedCharacterNetworkController observedCharacter;
        private CChapterSoloTestPlayer soloPlayer;
        private int direction = 1;
        private int remainingHits;
        private bool defeated;

        public int RemainingHits => remainingHits;
        public bool IsDefeated => defeated;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;
            body.constraints |= RigidbodyConstraints2D.FreezeRotation;
            startPosition = body.position;
            remainingHits = cannonHitsToDefeat;
            BindCharacter();
            soloPlayer = FindFirstObjectByType<CChapterSoloTestPlayer>();
            if (soloPlayer) soloPlayer.Retrying += ResetForRetry;
            if (!visual) visual = GetComponentInChildren<SpriteRenderer>();
        }

        private void FixedUpdate()
        {
            BindCharacter();
            bool playing = character ? character.Phase == SharedGamePhase.Playing : soloPlayer && soloPlayer.IsPlaying;
            if (defeated || !playing) return;

            if ((direction > 0 && body.position.x >= rightLimitX)
                || (direction < 0 && body.position.x <= leftLimitX))
                direction *= -1;
            body.MovePosition(body.position + Vector2.right * (direction * retreatSpeed * Time.fixedDeltaTime));
        }

        public void ReceiveCannonHit()
        {
            bool playing = character ? character.Phase == SharedGamePhase.Playing : soloPlayer && soloPlayer.IsPlaying;
            if (defeated || !playing) return;
            remainingHits--;
            if (visual) visual.color = remainingHits % 2 == 0
                ? new Color(1f, 0.45f, 0.25f, 1f)
                : Color.white;
            if (remainingHits > 0) return;

            defeated = true;
            body.linearVelocity = Vector2.zero;
            if (TryGetComponent(out Collider2D hitbox)) hitbox.enabled = false;
            if (character) character.TryClearStage();
            else if (soloPlayer) soloPlayer.Clear();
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
            if (character && character.Phase == SharedGamePhase.Retrying) ResetForRetry();
        }

        public void ResetForRetry()
        {
            body.position = startPosition;
            body.linearVelocity = Vector2.zero;
            direction = 1;
            remainingHits = cannonHitsToDefeat;
            defeated = false;
            if (visual) visual.color = Color.white;
        }

        private void OnDestroy()
        {
            if (observedCharacter) observedCharacter.StageStateChanged -= OnStageStateChanged;
            if (soloPlayer) soloPlayer.Retrying -= ResetForRetry;
        }
    }
}
