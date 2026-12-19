using JumpJumpJumpJump.Networking;
using UnityEngine;

// 함정·낙사 구역과 골은 같은 공유 캐릭터의 호스트 판정으로 연결합니다.
[RequireComponent(typeof(Collider2D))]
public sealed class StageTrigger : MonoBehaviour
{
    [SerializeField, Tooltip("켜면 골, 끄면 사망하여 재시도하는 구역")]
    private bool reachedGoal;

    private void Awake() => GetComponent<Collider2D>().isTrigger = true;

    private void OnTriggerEnter2D(Collider2D other)
    {
        var sharedCharacter = other.GetComponentInParent<SharedCharacterNetworkController>();
        if (sharedCharacter && sharedCharacter.gameObject.scene == gameObject.scene &&
            sharedCharacter.AcceptsStageTrigger(other))
            sharedCharacter.ResolveStageTrigger(reachedGoal);
    }
}
