using UnityEngine;
using JumpJumpJumpJump.Networking;

namespace JumpJumpJumpJump.ChapterC
{
    [RequireComponent(typeof(Collider2D))]
    public sealed class BossCannonPad : MonoBehaviour
    {
        [SerializeField] private BossChaseController boss;
        [SerializeField] private SpriteRenderer visual;
        [SerializeField, Min(0f)] private float maximumShotDistance = 16f;
        private bool spent;
        private SharedCharacterNetworkController observedCharacter;
        private CChapterSoloTestPlayer soloPlayer;

        private void Awake()
        {
            if (!boss) boss = FindFirstObjectByType<BossChaseController>();
            if (!visual) visual = GetComponent<SpriteRenderer>();
            BindCharacter();
            soloPlayer = FindFirstObjectByType<CChapterSoloTestPlayer>();
            if (soloPlayer) soloPlayer.Retrying += ResetForSoloRetry;
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            SharedCharacterNetworkController touched = collision.collider.GetComponentInParent<SharedCharacterNetworkController>();
            Rigidbody2D playerBody = collision.collider.attachedRigidbody;
            bool soloTouched = playerBody && playerBody.GetComponent<CChapterSoloTestPlayer>();
            if (!CanHit(playerBody, touched, soloTouched)) return;
            bool landed = false;
            foreach (ContactPoint2D contact in collision.contacts)
                if (Mathf.Abs(contact.normal.y) > Mathf.Abs(contact.normal.x)) { landed = true; break; }
            if (landed) Spend();
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            SharedCharacterNetworkController touched = other.GetComponentInParent<SharedCharacterNetworkController>();
            Rigidbody2D playerBody = other.attachedRigidbody;
            bool soloTouched = playerBody && playerBody.GetComponent<CChapterSoloTestPlayer>();
            if (CanHit(playerBody, touched, soloTouched) && playerBody.position.y > transform.position.y + 0.2f)
                Spend();
        }

        private bool CanHit(Rigidbody2D playerBody, SharedCharacterNetworkController touched, bool soloTouched)
        {
            bool playing = touched ? touched.Phase == SharedGamePhase.Playing : soloPlayer && soloPlayer.IsPlaying;
            return !spent && boss && (touched || soloTouched) && playing && playerBody
                && playerBody.linearVelocity.y <= 0.15f
                && Vector2.Distance(transform.position, boss.transform.position) <= maximumShotDistance;
        }

        private void Spend()
        {
            if (spent || !boss) return;
            spent = true;
            boss.ReceiveCannonHit();
            if (visual) visual.color = new Color(0.35f, 0.9f, 1f, 1f);
        }

        private void BindCharacter()
        {
            if (!observedCharacter) observedCharacter = FindFirstObjectByType<SharedCharacterNetworkController>();
            if (observedCharacter) observedCharacter.StageStateChanged += ResetOnRetry;
        }

        private void ResetOnRetry()
        {
            if (!observedCharacter || observedCharacter.Phase != SharedGamePhase.Retrying) return;
            spent = false;
            if (visual) visual.color = Color.white;
        }

        private void OnDestroy()
        {
            if (observedCharacter) observedCharacter.StageStateChanged -= ResetOnRetry;
            if (soloPlayer) soloPlayer.Retrying -= ResetForSoloRetry;
        }

        private void ResetForSoloRetry()
        {
            spent = false;
            if (visual) visual.color = Color.white;
        }
    }
}
