using JumpJumpJumpJump.Audio;
using UnityEngine;

namespace JumpJumpJumpJump.Networking
{
    [RequireComponent(typeof(Collider2D))]
    public sealed class StageOutcomeTrigger : MonoBehaviour
    {
        public enum Outcome
        {
            Failure,
            Clear
        }

        [SerializeField] private Outcome outcome;
        private enum FailureAudio { None, Hit, Fall }
        [SerializeField] private FailureAudio failureAudio;

        private void OnTriggerEnter2D(Collider2D other) => Resolve(other);

        // 대기 중 겹친 채 재개한 경우에도 호스트가 판정을 다시 확인합니다.
        private void OnTriggerStay2D(Collider2D other) => Resolve(other);

        private void Resolve(Collider2D other)
        {
            Rigidbody2D body = other.attachedRigidbody;
            if (!body) return;

            if (!body.TryGetComponent(out SharedCharacterNetworkController character) ||
                !character.AcceptsStageTrigger(other)) return;

            if (outcome == Outcome.Failure)
                character.TryFailStage(failureAudio switch
                {
                    FailureAudio.Hit => SoundIds.Hit,
                    FailureAudio.Fall => SoundIds.Fall,
                    _ => null
                });
            else
                character.TryClearStage();
        }
    }
}
