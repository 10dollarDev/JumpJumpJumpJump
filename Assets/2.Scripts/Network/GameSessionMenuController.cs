using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace JumpJumpJumpJump.Networking
{
    // 게임 Canvas의 나가기, 스테이지 선택, 재시도 버튼을 연결합니다.
    public sealed class GameSessionMenuController : MonoBehaviour
    {
        [SerializeField] private Button leaveGameButton;
        [SerializeField] private Button stageSelectButton;
        [SerializeField] private Button retryStageButton;
        [SerializeField] private SharedCharacterNetworkController stageController;
        [SerializeField, Tooltip("공유 캐릭터 진행 Text와 별도로 사용할 선택적인 종료 안내 Text")]
        private TMP_Text statusText;
        private RoomReturnController session;

        // Inspector의 버튼 참조를 사용하되 클릭 함수는 코드로 연결합니다.
        private void OnEnable()
        {
            BindButton(leaveGameButton, OnLeaveGameClicked);
            BindButton(stageSelectButton, OnStageSelectClicked);
            BindButton(retryStageButton, OnRetryStageClicked);
            // 메뉴 프리팹을 배치하면 같은 씬의 공유 캐릭터를 찾아 재시도 버튼에 연결합니다.
            if (retryStageButton && !stageController)
            {
                foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                {
                    stageController = root.GetComponentInChildren<SharedCharacterNetworkController>(true);
                    if (stageController) break;
                }
            }
            if (stageController) stageController.StageStateChanged += Refresh;
            ResolveSession();
            Refresh();
        }

        // 비활성화 시 자신이 등록한 이벤트만 해제합니다.
        private void OnDisable()
        {
            if (leaveGameButton) leaveGameButton.onClick.RemoveListener(OnLeaveGameClicked);
            if (stageSelectButton) stageSelectButton.onClick.RemoveListener(OnStageSelectClicked);
            if (retryStageButton) retryStageButton.onClick.RemoveListener(OnRetryStageClicked);
            if (stageController) stageController.StageStateChanged -= Refresh;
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
        private void BindButton(Button button, UnityAction action)
        {
            if (!button) return;
            button.onClick.RemoveListener(action);
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            {
                if (button.onClick.GetPersistentTarget(i) == this
                    && button.onClick.GetPersistentMethodName(i) == action.Method.Name
                    && button.onClick.GetPersistentListenerState(i) != UnityEventCallState.Off) return;
            }
            button.onClick.AddListener(action);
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

        // 직접 연결한 Retry 버튼이 호스트에 팀 전체의 재시도를 요청합니다.
        public void OnRetryStageClicked()
        {
            if (stageController) stageController.RequestRetry();
        }

        // 호스트가 방을 유지한 채 모든 참가자를 스테이지 선택 화면으로 이동시킵니다.
        public async void OnStageSelectClicked()
        {
            var connection = session ? session.Connection : null;
            if (connection && connection.CanReturnToStageSelection)
                await connection.OpenStageSelectionAsync();
        }

        // 복귀 중 중복 클릭을 막고 네트워크가 없는 단독 씬 실행도 안내합니다.
        private void Refresh()
        {
            if (leaveGameButton) leaveGameButton.interactable = session && session.CanLeaveGame;
            if (stageSelectButton)
            {
                var connection = session ? session.Connection : null;
                stageSelectButton.gameObject.SetActive(connection && connection.IsLocalHost);
                stageSelectButton.interactable = connection && connection.CanReturnToStageSelection;
            }
            if (retryStageButton) retryStageButton.interactable = stageController && stageController.CanRetryStage;
            if (statusText) statusText.text = session ? session.Status : "Start from the title scene to connect.";
        }
    }
}
