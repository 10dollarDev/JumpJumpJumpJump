using UnityEngine;
using UnityEngine.UI;

namespace JumpJumpJumpJump.ChapterB
{
    // Chapter B의 재시도 버튼만 연결합니다. 나가기와 스테이지 선택은 공용 메뉴를 사용합니다.
    [RequireComponent(typeof(Button))]
    public sealed class LabRetryButton : MonoBehaviour
    {
        [SerializeField] private LabCharacterNetworkController character;
        private Button button;

        private void Awake() => button = GetComponent<Button>();

        private void OnEnable()
        {
            button.onClick.AddListener(RequestRetry);
            Update();
        }

        private void OnDisable() => button.onClick.RemoveListener(RequestRetry);

        private void Update() => button.interactable = character && character.CanRetryStage;

        private void RequestRetry()
        {
            if (character) character.RequestRetry();
        }
    }
}
