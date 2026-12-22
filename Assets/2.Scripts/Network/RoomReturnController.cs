using System;
using System.Threading.Tasks;
using JumpJumpJumpJump.Audio;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JumpJumpJumpJump.Networking
{
    // 게임에서 종료된 로컬 세션을 정리하고 새 타이틀에 종료 사유를 전달합니다.
    [DefaultExecutionOrder(-1000)]
    public sealed class RoomReturnController : MonoBehaviour
    {
        [SerializeField, Tooltip("같은 NetworkSystem의 직접 연결 또는 Steam 방 연결 컴포넌트")]
        private RoomConnection connection;
        [SerializeField, Tooltip("Build Profiles에 등록된 타이틀 씬 이름 또는 경로")]
        private string titleSceneName = "01_Room";

        private static string pendingNotice;
        private static bool pendingFailure;
        private bool leftLobby;
        private bool autoReturnAttempted;
        private bool returning;
        private bool destroyed;
        private bool quitting;
        private string status;

        public static RoomReturnController Instance { get; private set; }
        public RoomConnection Connection => connection;
        public bool IsReturningToTitle => returning;
        public bool CanLeaveGame => !destroyed && !quitting && !returning && connection && !connection.IsBusy;
        public string Status => status ?? (connection ? connection.Status : "Assign a room connection component.");
        public event Action Changed;

        // Domain Reload를 끈 에디터에서도 이전 실행의 인스턴스와 사유가 남지 않게 합니다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRuntimeState()
        {
            Instance = null;
            pendingNotice = null;
            pendingFailure = false;
        }

        // NetworkSystem을 유지하고 타이틀 UI가 활성화되기 전에 종료 사유를 복원합니다.
        private void Awake()
        {
            if (Instance && Instance != this)
            {
                gameObject.SetActive(false);
                Destroy(gameObject);
                return;
            }
            Instance = this;
            if (!connection) connection = GetComponent<RoomConnection>();
            DontDestroyOnLoad(gameObject);
            var menu = Resources.Load<GameObject>("UI/GameMenuCanvas");
            if (menu && Instantiate(menu, transform).TryGetComponent(out GameMenuCanvas view))
                view.Initialize(this, titleSceneName);
            if (connection && pendingNotice != null)
            {
                string notice = pendingNotice;
                bool failed = pendingFailure;
                pendingNotice = null;
                pendingFailure = false;
                connection.RestoreTitleNotice(notice, failed);
            }
        }

        // 방 상태를 구독하고 현재 로비 밖의 세션인지부터 반영합니다.
        private void OnEnable()
        {
            if (Instance && Instance != this) return;
            Instance = this;
            if (connection) connection.Changed += OnConnectionChanged;
            OnConnectionChanged();
        }

        // 재활성화 시 같은 이벤트가 중복 등록되지 않도록 구독을 해제합니다.
        private void OnDisable()
        {
            if (connection) connection.Changed -= OnConnectionChanged;
        }

        // 종료 알림 뒤 NGO의 종료 완료가 늦게 반영되는 경우에도 복귀를 이어갑니다.
        private void Update() => TryAutoReturn();

        // 참가자 명단 변경은 복귀 조건으로 사용하지 않고 본인 세션의 종료만 처리합니다.
        private void OnConnectionChanged()
        {
            if (connection)
            {
                if (connection.IsInSessionScene)
                {
                    if (!leftLobby) autoReturnAttempted = false;
                    leftLobby = true;
                }
                else if (connection.State == RoomState.Hosting || connection.State == RoomState.Joined)
                {
                    leftLobby = false;
                    autoReturnAttempted = false;
                }
            }
            if (!returning) status = null;
            Changed?.Invoke();
            TryAutoReturn();
        }

        // 일시적인 통신 대기와 다른 참가자의 이탈에는 반응하지 않습니다.
        private void TryAutoReturn()
        {
            if (destroyed || quitting || returning || autoReturnAttempted || !leftLobby || !connection
                || !connection.IsNetworkStopped
                || (connection.State != RoomState.Idle && connection.State != RoomState.Failed)) return;
            autoReturnAttempted = true;
            _ = ReturnToTitleAsync();
        }

        // 정상 나가기와 최종 연결 종료가 모두 같은 정리·씬 복귀 흐름을 사용합니다.
        public async Task ReturnToTitleAsync()
        {
            if (destroyed || quitting || returning) return;
            returning = true;
            autoReturnAttempted = true;
            SetStatus("Returning to title...");
            AsyncOperation loading = null;
            try
            {
                if (!connection) throw new InvalidOperationException("방 연결 컴포넌트가 없습니다.");
                string sceneName = titleSceneName?.Trim();
                if (string.IsNullOrWhiteSpace(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
                {
                    SetStatus("Add the title scene to the Scene List and check Title Scene Name.", true);
                    return;
                }
                if (connection.IsBusy)
                {
                    SetStatus("Please wait for the current room request to finish.", true);
                    return;
                }

                bool failed = connection.State == RoomState.Failed;
                string failureNotice = failed ? connection.Status : null;
                if (connection.IsInRoom || !connection.IsNetworkStopped)
                    await connection.LeaveRoomAsync();
                if (destroyed || quitting) return;
                if (!connection.IsNetworkStopped)
                {
                    SetStatus("Network shutdown has not finished. Please try leaving again shortly.", true);
                    return;
                }
                failed |= connection.State == RoomState.Failed;
                string notice = failureNotice ?? connection.Status;
                Scene current = SceneManager.GetActiveScene();
                // 로비를 떠나는 로딩을 시작했다면 이전 씬이 보여도 대기 중인 로딩 뒤에 복귀를 예약합니다.
                if (!leftLobby && (current.name == sceneName || current.path == sceneName))
                {
                    connection.RestoreTitleNotice(notice, failed);
                    SetStatus(notice);
                    return;
                }

                // 새 타이틀을 준비하되 기존 NetworkSystem이 사라지기 전에는 활성화하지 않습니다.
                loading = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
                if (loading == null) throw new InvalidOperationException("타이틀 씬 로딩을 시작하지 못했습니다.");
                loading.allowSceneActivation = false;
                while (!loading.isDone && loading.progress < 0.9f)
                {
                    if (destroyed || quitting) return;
                    await Task.Yield();
                }
                if (destroyed || quitting) return;
                pendingNotice = notice;
                pendingFailure = failed;
                GameObject previousSystem = gameObject;
                Destroy(previousSystem);
                // OnDestroy와 NGO Singleton 정리가 끝난 다음 새 타이틀의 Awake를 허용합니다.
                while (previousSystem) await Task.Yield();
                loading.allowSceneActivation = true;
                while (!loading.isDone) await Task.Yield();
            }
            catch (Exception exception)
            {
                if (!destroyed) SetStatus("Unable to return to the title. Check the Scene List and try again.", true);
                _ = exception;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.LogException(exception);
#endif
            }
            finally
            {
                // 종료·예외 경로에서도 준비된 씬의 활성화가 영구히 잠기지 않게 합니다.
                if (loading != null) loading.allowSceneActivation = true;
                returning = false;
                if (!destroyed) Changed?.Invoke();
            }
        }

        // 직접 만든 게임 UI에 진행 중 상태나 재시도 안내를 알립니다.
        private void SetStatus(string message, bool error = false)
        {
            if (error && status != message) UISoundEmitter.PlayLocal(SoundIds.UiError);
            status = message;
            Changed?.Invoke();
        }

        // 앱 종료에 따른 NGO 종료 알림으로 타이틀 로딩을 새로 시작하지 않습니다.
        private void OnApplicationQuit()
        {
            quitting = true;
        }

        // 종료된 인스턴스가 다음 타이틀의 인스턴스를 지우지 않도록 검사합니다.
        private void OnDestroy()
        {
            destroyed = true;
            if (connection) connection.Changed -= OnConnectionChanged;
            if (Instance == this) Instance = null;
        }
    }
}
