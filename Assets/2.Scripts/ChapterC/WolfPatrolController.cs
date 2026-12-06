using UnityEngine;
using JumpJumpJumpJump.Networking;

namespace JumpJumpJumpJump.ChapterC
{
    /// <summary>Predictable horizontal patrol: reverse on solid walls and fail on player contact.</summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public sealed class WolfPatrolController : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float moveSpeed = 3.5f;
        [SerializeField] private bool startMovingRight = true;
        [SerializeField] private bool usePatrolBounds = true;
        [SerializeField] private float leftBoundaryX = 22f;
        [SerializeField] private float rightBoundaryX = 31f;
        [SerializeField] private SharedCharacterNetworkController character;
        [SerializeField] private SpriteRenderer visual;

        private Rigidbody2D body;
        private SharedCharacterNetworkController observedCharacter;
        private CChapterSoloTestPlayer soloPlayer;
        private BoxCollider2D bodyCollider;
        private Vector2 startPosition;
        private int direction = 1;
        private bool routeEnabled = true;
        private bool stunned;

        private void Awake()
        {
            EnsureReady();
            body.gravityScale = 0f;
            body.constraints |= RigidbodyConstraints2D.FreezeRotation;
            startPosition = body.position;
            direction = startMovingRight ? 1 : -1;
            if (!visual) visual = GetComponentInChildren<SpriteRenderer>();
            BindCharacter();
            soloPlayer = FindFirstObjectByType<CChapterSoloTestPlayer>();
            if (soloPlayer) soloPlayer.Retrying += ResetSolo;
            UpdateFacing();
        }

        private void FixedUpdate()
        {
            BindCharacter();
            bool playing = character ? character.Phase == SharedGamePhase.Playing : soloPlayer && soloPlayer.IsPlaying;
            if (!playing || !routeEnabled || stunned)
            {
                body.linearVelocity = Vector2.zero;
                return;
            }

            if (usePatrolBounds && ((direction < 0 && body.position.x <= leftBoundaryX)
                || (direction > 0 && body.position.x >= rightBoundaryX)))
                ReverseDirection();

            body.linearVelocity = new Vector2(direction * moveSpeed, 0f);
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (!routeEnabled || stunned) return;
            Rigidbody2D otherBody = collision.collider.attachedRigidbody;
            SharedCharacterNetworkController touchedCharacter = otherBody
                ? otherBody.GetComponent<SharedCharacterNetworkController>()
                : collision.collider.GetComponentInParent<SharedCharacterNetworkController>();
            if (touchedCharacter)
            {
                touchedCharacter.TryFailStage();
                return;
            }

            CChapterSoloTestPlayer solo = otherBody
                ? otherBody.GetComponent<CChapterSoloTestPlayer>()
                : collision.collider.GetComponentInParent<CChapterSoloTestPlayer>();
            if (solo) { solo.Fail(); return; }

            foreach (ContactPoint2D contact in collision.contacts)
            {
                bool hitSide = Mathf.Abs(contact.normal.x) > Mathf.Abs(contact.normal.y);
                bool hitAhead = contact.normal.x * direction < 0f;
                if (!hitSide || !hitAhead) continue;
                ReverseDirection();
                break;
            }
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
            if (!character) return;
            if (character.Phase == SharedGamePhase.Retrying)
            {
                body.position = startPosition;
                body.linearVelocity = Vector2.zero;
                direction = startMovingRight ? 1 : -1;
                UpdateFacing();
            }
        }

        private void ReverseDirection()
        {
            direction *= -1;
            body.linearVelocity = new Vector2(direction * moveSpeed, body.linearVelocity.y);
            UpdateFacing();
        }

        public Vector2 Position => body ? body.position : (Vector2)transform.position;

        public void ConfigureRoute(float speed, bool movingRight, bool useBounds = false,
            float leftBound = 0f, float rightBound = 0f)
        {
            EnsureReady();
            moveSpeed = speed;
            direction = movingRight ? 1 : -1;
            usePatrolBounds = useBounds;
            leftBoundaryX = leftBound;
            rightBoundaryX = rightBound;
            routeEnabled = true;
            stunned = false;
            if (bodyCollider) bodyCollider.enabled = true;
            if (visual)
            {
                visual.enabled = true;
                visual.transform.localRotation = Quaternion.identity;
            }
            UpdateFacing();
        }

        public void PlaceAndRun(Vector2 position, float speed, bool movingRight)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            EnsureReady();
            body.position = position;
            transform.rotation = Quaternion.identity;
            ConfigureRoute(speed, movingRight);
            body.linearVelocity = Vector2.zero;
        }

        public void EnterTunnel(Vector2 position, float speed, bool movingRight)
        {
            EnsureReady();
            body.position = position;
            moveSpeed = speed;
            direction = movingRight ? 1 : -1;
            usePatrolBounds = false;
            routeEnabled = true;
            stunned = false;
            if (bodyCollider) bodyCollider.enabled = false;
            if (visual) visual.enabled = false;
            body.linearVelocity = Vector2.zero;
            UpdateFacing();
        }

        public void EmergeFromTunnel(Vector2 position, float speed, bool movingRight)
        {
            EnsureReady();
            body.position = position;
            if (bodyCollider) bodyCollider.enabled = true;
            if (visual) visual.enabled = true;
            ConfigureRoute(speed, movingRight);
            body.linearVelocity = Vector2.zero;
        }

        public void HideOnRoute()
        {
            EnsureReady();
            routeEnabled = false;
            body.linearVelocity = Vector2.zero;
            if (bodyCollider) bodyCollider.enabled = false;
            if (visual) visual.enabled = false;
        }

        public void Stun()
        {
            EnsureReady();
            stunned = true;
            routeEnabled = false;
            body.linearVelocity = Vector2.zero;
            if (bodyCollider) bodyCollider.enabled = false;
            if (visual)
            {
                visual.enabled = true;
                visual.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
        }

        private void UpdateFacing()
        {
            if (visual) visual.flipX = direction < 0;
        }

        private void EnsureReady()
        {
            if (!body) body = GetComponent<Rigidbody2D>();
            if (!bodyCollider) bodyCollider = GetComponent<BoxCollider2D>();
            if (!visual) visual = GetComponentInChildren<SpriteRenderer>(true);
        }

        private void OnDestroy()
        {
            if (observedCharacter) observedCharacter.StageStateChanged -= OnStageStateChanged;
            if (soloPlayer) soloPlayer.Retrying -= ResetSolo;
        }

        private void ResetSolo()
        {
            body.position = startPosition;
            body.linearVelocity = Vector2.zero;
            direction = startMovingRight ? 1 : -1;
            UpdateFacing();
        }
    }
}
