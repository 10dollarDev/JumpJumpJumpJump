using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace JumpJumpJumpJump.Networking
{
    // 기존 씬의 재시작 대상과 선택적인 상태 안내를 유지합니다.
    public sealed class GameSessionMenuController : MonoBehaviour
    {
        // 기존 씬에 저장된 프리팹 참조를 유지합니다. 새 씬에는 따로 연결할 필요가 없습니다.
        [SerializeField, HideInInspector] private Button retryStageButton;
        [SerializeField, HideInInspector] private SharedCharacterNetworkController stageController;
        [SerializeField, Tooltip("공유 캐릭터 진행 Text와 별도로 사용할 선택적인 종료 안내 Text")]
        private TMP_Text statusText;
        private RoomReturnController session;
        internal SharedCharacterNetworkController RestartTarget => stageController;

        // 기존에 숨겨 둔 Retry 버튼은 계속 비활성 상태로 유지합니다.
        private void OnEnable()
        {
            if (retryStageButton) retryStageButton.gameObject.SetActive(false);
            ResolveSession();
            Refresh();
        }

        // 비활성화 시 자신이 등록한 이벤트만 해제합니다.
        private void OnDisable()
        {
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

        // 새 세션으로 바뀌면 이전 이벤트 참조를 정리한 뒤 현재 세션을 구독합니다.
        private void ResolveSession()
        {
            if (session) session.Changed -= Refresh;
            session = RoomReturnController.Instance;
            if (session) session.Changed += Refresh;
        }

        // 네트워크가 없는 단독 씬 실행도 안내합니다.
        private void Refresh()
        {
            if (statusText) statusText.text = session ? session.Status : "Start from the title scene to connect.";
        }
    }
}
