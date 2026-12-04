using UnityEngine;
using JumpJumpJumpJump.Networking;

namespace JumpJumpJumpJump.ChapterC
{
    /// <summary>Place on an is-trigger collider to show a line when the runner reaches it.</summary>
    [RequireComponent(typeof(Collider2D))]
    public sealed class NpcDialogueCue : MonoBehaviour
    {
        [SerializeField] private string speaker = "돌의 수호자";
        [SerializeField, TextArea(1, 3)] private string message;
        [SerializeField, Min(0f)] private float duration;
        [SerializeField] private bool triggerOnce = true;

        private bool fired;

        private void Awake()
        {
            Collider2D trigger = GetComponent<Collider2D>();
            trigger.isTrigger = true;
        }

        private void OnTriggerEnter2D(Collider2D other) => TryShow(other);
        private void OnTriggerStay2D(Collider2D other) => TryShow(other);

        private void TryShow(Collider2D other)
        {
            if (!isActiveAndEnabled || (triggerOnce && fired)) return;
            Rigidbody2D body = other.attachedRigidbody;
            SharedCharacterNetworkController target = body
                ? body.GetComponent<SharedCharacterNetworkController>()
                : other.GetComponentInParent<SharedCharacterNetworkController>();
            CChapterSoloTestPlayer solo = body
                ? body.GetComponent<CChapterSoloTestPlayer>()
                : other.GetComponentInParent<CChapterSoloTestPlayer>();
            if (!(target && target.Phase == SharedGamePhase.Playing) && !(solo && solo.IsPlaying)) return;

            DungeonNpcGuide guide = DungeonNpcGuide.Active;
            if (!guide || !guide.ShowDialogue(speaker, message, duration)) return;
            fired = triggerOnce;
        }

        internal void ResetForAttempt() => fired = false;
    }
}
