using Unity.Netcode;
using Unity.Netcode.Components;
using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.ChapterB;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(NetworkTransform))]
[RequireComponent(typeof(NetworkRigidbody2D))]
public class PlayerMove : NetworkBehaviour
{
    [SerializeField, Min(0f)]
    private float moveSpeed = 4f;

    [SerializeField]
    private bool startMovingRight = true;

    private Rigidbody2D body;
    private float moveDirection;
    private bool gameplayEnabled = true;
    private bool originalSimulated;
    private Vector2 pausedVelocity;
    private float pausedAngularVelocity;
    private bool soloTestMode;
    private float courseSpeedMultiplier = 1f;
    internal bool CourseControlsDirection { get; set; }
    private Collider2D firstTurnWall, secondTurnWall;
    private bool useTurnWalls;

    public bool IsMovingRight => moveDirection > 0f;
    internal float MoveSpeed => moveSpeed;

    // 캐릭터의 물리 컴포넌트와 원래 시뮬레이션 설정을 확보합니다.
    private void Awake()
    {
        EnsureBody();
    }

    // 호스트에서 최초 이동 방향을 정하고 플레이 허용 시 자동 이동을 시작합니다.
    public override void OnNetworkSpawn()
    {
        if (!IsServer)
            return;

        moveDirection = startMovingRight ? 1f : -1f;
        if (gameplayEnabled) SetHorizontalVelocity();
    }

    // 플레이 중 호스트에서 기존 자동 이동 속도를 유지합니다.
    private void FixedUpdate()
    {
        if (!gameplayEnabled) return;
        if (!soloTestMode && (!IsSpawned || !IsServer)) return;

        SetHorizontalVelocity();
    }

    // 진행 방향의 벽 옆면에 부딪히면 기존 규칙대로 방향을 뒤집습니다.
    private void OnCollisionEnter2D(Collision2D collision) => TurnAtWall(collision);

    private void OnCollisionStay2D(Collision2D collision)
    {
        // C-3 can still be touching an outer wall when a turn becomes possible.
        if (useTurnWalls) TurnAtWall(collision);
    }

    private void TurnAtWall(Collision2D collision)
    {
        if (CourseControlsDirection) return;
        if (!gameplayEnabled || (!soloTestMode && (!IsSpawned || !IsServer))) return;
        if (useTurnWalls && collision.collider != firstTurnWall && collision.collider != secondTurnWall) return;

        foreach (ContactPoint2D contact in collision.contacts)
        {
            bool hitSide = Mathf.Abs(contact.normal.x) > Mathf.Abs(contact.normal.y);
            bool hitInFront = contact.normal.x * moveDirection < 0f;

            if (hitSide && hitInFront)
            {
                moveDirection *= -1f;
                SetHorizontalVelocity();
                if (TryGetComponent<LabJumpPermissionManager>(out var lab))
                    lab.PlayApprovedEffect(SoundIds.Collision);
                else if (TryGetComponent<JumpPermissionManager>(out var permissions))
                    permissions.PlayApprovedEffect(SoundIds.Collision);
                break;
            }
        }
    }

    internal void RestrictWallTurns(Collider2D first, Collider2D second)
    {
        firstTurnWall = first;
        secondTurnWall = second;
        useTurnWalls = true;
    }

    // 점프의 세로 속도는 유지하며 가로 속도만 현재 이동 방향에 맞춥니다.
    private void SetHorizontalVelocity()
    {
        Vector2 velocity = body.linearVelocity;
        velocity.x = moveDirection * moveSpeed * courseSpeedMultiplier;
        body.linearVelocity = velocity;
    }

    internal void SetCourseTravel(bool right, float multiplier = 1f)
    {
        if (!IsSpawned || !IsServer) return;
        moveDirection = right ? 1f : -1f;
        courseSpeedMultiplier = multiplier;
        if (gameplayEnabled) SetHorizontalVelocity();
    }

    // 온라인 로딩·통신 대기 중에는 물리를 멈추고 회복하면 기존 속도로 재개합니다.
    public void SetGameplayEnabled(bool enabled)
    {
        EnsureBody();
        if (gameplayEnabled == enabled) return;
        gameplayEnabled = enabled;
        if (!enabled)
        {
            pausedVelocity = body.linearVelocity;
            pausedAngularVelocity = body.angularVelocity;
            body.simulated = false;
        }
        else
        {
            body.simulated = originalSimulated;
            if (soloTestMode || (IsSpawned && IsServer))
            {
                body.linearVelocity = pausedVelocity;
                body.angularVelocity = pausedAngularVelocity;
                SetHorizontalVelocity();
            }
        }
    }

    // 스테이지를 처음부터 다시 시작할 때 이동 방향과 저장된 속도를 초기화합니다.
    public void ResetMovement(bool? movingRight = null)
    {
        if (!soloTestMode && (!IsSpawned || !IsServer)) return;
        EnsureBody();
        moveDirection = (movingRight ?? startMovingRight) ? 1f : -1f;
        courseSpeedMultiplier = 1f;
        pausedVelocity = Vector2.zero;
        pausedAngularVelocity = 0f;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        if (gameplayEnabled) SetHorizontalVelocity();
    }

    /// <summary>Enables the existing serialized movement settings for an offline C chapter test scene.</summary>
    public void SetSoloTestMode(bool enabled)
    {
        EnsureBody();
        soloTestMode = enabled;
        if (!enabled) return;
        gameplayEnabled = true;
        body.simulated = originalSimulated;
        moveDirection = startMovingRight ? 1f : -1f;
        SetHorizontalVelocity();
    }

    // 다른 컴포넌트의 Awake에서 호출해도 원래 물리 설정을 한 번만 보관합니다.
    private void EnsureBody()
    {
        if (body != null) return;
        body = GetComponent<Rigidbody2D>();
        originalSimulated = body.simulated;
    }
}
