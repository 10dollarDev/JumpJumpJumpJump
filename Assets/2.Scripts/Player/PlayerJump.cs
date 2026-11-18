using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(NetworkObject))]
public class PlayerJump : NetworkBehaviour
{
    [SerializeField, Min(0f)]
    private float jumpVelocity = 7f;

    [SerializeField, Min(0f)]
    private float jumpHoldAcceleration = 18f;

    [SerializeField, Min(0.01f)]
    private float maxJumpHoldTime = 0.35f;

    [SerializeField, Min(1f)]
    private float fallGravityMultiplier = 1.4f;

    [SerializeField, Min(0f)]
    private float coyoteTime = 0.08f;

    [SerializeField, Min(0.01f)]
    private float groundCheckDistance = 0.12f;

    [SerializeField]
    private LayerMask groundLayers = ~0;

    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private JumpPermissionManager permissionManager;
    private float baseGravityScale;
    private float timeSinceLeftGround = float.PositiveInfinity;
    private float jumpHoldTime;
    private bool wasGrounded;
    private bool jumpButtonHeld;
    private int jumpButtonOwner = -1;
    private bool gameplayEnabled = true;

    public float CoyoteTime => coyoteTime;

    // 같은 캐릭터의 물리·충돌·권한 컴포넌트와 원래 중력을 확보합니다.
    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        permissionManager = GetComponent<JumpPermissionManager>();
        baseGravityScale = body.gravityScale;
    }

    // 호스트의 최초 접지 상태와 코요테 타임을 준비합니다.
    public override void OnNetworkSpawn()
    {
        if (!IsServer)
            return;

        wasGrounded = IsGrounded();
        timeSinceLeftGround = wasGrounded ? 0f : float.PositiveInfinity;
    }

    // 플레이 중 호스트에서 접지·가변 점프·낙하 중력을 갱신합니다.
    private void FixedUpdate()
    {
        if (!gameplayEnabled || !IsSpawned || !IsServer)
            return;

        UpdateGroundState();
        UpdateJumpHold();
        UpdateGravity();
    }

    // 지면 위이거나 지면을 떠난 직후의 허용 시간 안인지 확인합니다.
    public bool CanStartInitialJump()
    {
        return IsGrounded() || timeSinceLeftGround <= coyoteTime;
    }

    // 승인된 참가자의 점프를 실행하고 해당 참가자를 누르기 유지의 소유자로 기록합니다.
    public bool TryJumpFromPermission(int playerIndex)
    {
        if (!gameplayEnabled || !IsSpawned || !IsServer)
            return false;

        Vector2 velocity = body.linearVelocity;
        velocity.y = jumpVelocity;
        body.linearVelocity = velocity;

        jumpButtonOwner = playerIndex;
        jumpButtonHeld = true;
        jumpHoldTime = 0f;
        wasGrounded = false;
        return true;
    }

    // 현재 점프를 시작한 참가자가 키를 떼었을 때만 상승 유지와 상승 속도를 종료합니다.
    public void ReleaseJumpForPlayer(int playerIndex)
    {
        if (!IsSpawned || !IsServer || !jumpButtonHeld || jumpButtonOwner != playerIndex)
            return;

        StopJumpHold(true);
    }

    // 상승 중에는 접지로 보지 않고 자기 몸과 Trigger를 제외한 아래쪽 지면을 검사합니다.
    public bool IsGrounded()
    {
        if (bodyCollider == null || body.linearVelocity.y > 0.01f)
            return false;

        Vector2 origin = new(body.position.x, bodyCollider.bounds.min.y + 0.02f);
        RaycastHit2D[] hits = Physics2D.RaycastAll(origin, Vector2.down, groundCheckDistance, groundLayers);
        foreach (RaycastHit2D hit in hits)
        {
            // 복원된 점프 아이템을 바닥으로 오인해 기본 권한이 보충되지 않게 합니다.
            if (hit.collider != null && !hit.collider.isTrigger && hit.collider.attachedRigidbody != body)
                return true;
        }

        return false;
    }

    // 재시작 시 누르기 소유자·세로 속도·접지 시간·중력을 초기화합니다.
    public void ResetForStageRestart()
    {
        if (!IsServer)
            return;

        jumpButtonHeld = false;
        jumpButtonOwner = -1;
        jumpHoldTime = 0f;
        Vector2 velocity = body.linearVelocity;
        velocity.y = 0f;
        body.linearVelocity = velocity;
        wasGrounded = IsGrounded();
        timeSinceLeftGround = wasGrounded ? 0f : float.PositiveInfinity;
        body.gravityScale = baseGravityScale;
    }

    // 통신 대기 중 처리를 멈추고, 회복 후 이전 누르기가 계속되지 않도록 해제합니다.
    public void SetGameplayEnabled(bool enabled)
    {
        gameplayEnabled = enabled;
        if (!enabled) StopJumpHold(false);
    }

    // 접지 전환을 감지해 착지를 알리고 지면 이탈 후의 시간을 기록합니다.
    private void UpdateGroundState()
    {
        bool grounded = IsGrounded();
        if (grounded)
        {
            timeSinceLeftGround = 0f;
            if (!wasGrounded)
                permissionManager?.OnPlayerLanded();
        }
        else if (wasGrounded)
        {
            timeSinceLeftGround = 0f;
        }
        else
        {
            timeSinceLeftGround += Time.fixedDeltaTime;
        }

        wasGrounded = grounded;
    }

    // 최대 유지 시간과 상승 조건 안에서만 팀원의 추가 상승 가속을 적용합니다.
    private void UpdateJumpHold()
    {
        if (!jumpButtonHeld)
            return;

        jumpHoldTime += Time.fixedDeltaTime;
        if (jumpHoldTime >= maxJumpHoldTime || body.linearVelocity.y <= 0f)
        {
            StopJumpHold(jumpHoldTime >= maxJumpHoldTime);
            return;
        }

        Vector2 velocity = body.linearVelocity;
        velocity.y += jumpHoldAcceleration * Time.fixedDeltaTime;
        body.linearVelocity = velocity;
    }

    // 누르기 소유자를 정리하고 필요하면 현재 상승 속도도 제거합니다.
    private void StopJumpHold(bool cutUpwardMotion)
    {
        jumpButtonHeld = false;
        jumpButtonOwner = -1;

        if (!cutUpwardMotion || body.linearVelocity.y <= 0f)
            return;

        Vector2 velocity = body.linearVelocity;
        velocity.y = 0f;
        body.linearVelocity = velocity;
    }

    // 낙하 중에만 팀원이 지정한 중력 배수를 적용합니다.
    private void UpdateGravity()
    {
        body.gravityScale = body.linearVelocity.y < 0f
            ? baseGravityScale * fallGravityMultiplier
            : baseGravityScale;
    }
}
