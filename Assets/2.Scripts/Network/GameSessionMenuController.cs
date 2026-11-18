using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace JumpJumpJumpJump.Networking
{
    // 직접 만든 게임 Canvas의 나가기 버튼과 선택적인 종료 안내 Text를 연결합니다.
    public sealed class GameSessionMenuController : MonoBehaviour
    {
        [SerializeField] private Button leaveGameButton;
        [SerializeField, Tooltip("공유 캐릭터 진행 Text와 별도로 사용할 선택적인 종료 안내 Text")]
        private TMP_Text statusText;
        private RoomReturnController session;

        // Inspector의 버튼 참조를 사용하되 클릭 함수는 코드로 연결합니다.
        private void OnEnable()
        {
            BindLeaveButton();
            ResolveSession();
            Refresh();
        }

        // 비활성화 시 자신이 등록한 이벤트만 해제합니다.
        private void OnDisable()
        {
            if (leaveGameButton) leaveGameButton.onClick.RemoveListener(OnLeaveGameClicked);
            if (session) session.Changed -= Refresh;
            session = null;
        }

        // 다른 씬의 오브젝트를 Inspector로 직접 참조하지 않고 현재 세션을 찾습니다.
        private void Update()
        {
            if (session == RoomReturnController.Instance) return;
            ResolveSession();
            Refresh();
        }

        // 재활성화와 기존 Inspector 클릭 연결로 인한 중복 호출을 막습니다.
        private void BindLeaveButton()
        {
            if (!leaveGameButton) return;
            leaveGameButton.onClick.RemoveListener(OnLeaveGameClicked);
            for (int i = 0; i < leaveGameButton.onClick.GetPersistentEventCount(); i++)
            {
                if (leaveGameButton.onClick.GetPersistentTarget(i) == this
                    && leaveGameButton.onClick.GetPersistentMethodName(i) == nameof(OnLeaveGameClicked)
                    && leaveGameButton.onClick.GetPersistentListenerState(i) != UnityEventCallState.Off) return;
            }
            leaveGameButton.onClick.AddListener(OnLeaveGameClicked);
        }

        // 새 세션으로 바뀌면 이전 이벤트 참조를 정리한 뒤 현재 세션을 구독합니다.
        private void ResolveSession()
        {
            if (session) session.Changed -= Refresh;
            session = RoomReturnController.Instance;
            if (session) session.Changed += Refresh;
        }

        // 참가자 또는 호스트의 자발적 나가기를 공통 복귀 함수로 전달합니다.
        public async void OnLeaveGameClicked()
        {
            if (!session || !session.CanLeaveGame) return;
            await session.ReturnToTitleAsync();
        }

        // 복귀 중 중복 클릭을 막고 네트워크가 없는 단독 씬 실행도 안내합니다.
        private void Refresh()
        {
            if (leaveGameButton) leaveGameButton.interactable = session && session.CanLeaveGame;
            if (statusText) statusText.text = session ? session.Status : "Start from the title scene to connect.";
        }
    }
}
