using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(NetworkObject))]
public class PlayerJump : NetworkBehaviour
{
    [SerializeField, Min(0f)]
    private float jumpVelocity = 8f;

    [SerializeField, Min(0f)]
    private float jumpHoldAcceleration = 12f;

    [SerializeField, Min(0.01f)]
    private float maxJumpHoldTime = 0.3f;

    [SerializeField, Min(1f)]
    private float fallGravityMultiplier = 1.6f;

    [SerializeField, Range(0f, 1f)]
    private float jumpReleaseVelocityMultiplier = 0.55f;

    [SerializeField]
    private LayerMask groundLayers = ~0;

    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private readonly ContactPoint2D[] groundContacts = new ContactPoint2D[16];
    private float baseGravityScale;
    private float jumpHoldTime;
    private bool airborneFromJump;
    private bool jumpButtonHeld;
    private int jumpButtonOwner = -1;
    private bool gameplayEnabled = true;
    private bool soloTestMode;

    // 공유 캐릭터의 물리와 충돌 컴포넌트를 확보합니다.
    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        baseGravityScale = body.gravityScale;
    }

    // 실제 착지는 공중 연속 점프 상태만 끝냅니다. 보유량은 그대로 둡니다.
    private void FixedUpdate()
    {
        if (!gameplayEnabled || (!soloTestMode && (!IsSpawned || !IsServer)))
            return;

        if (airborneFromJump && IsGrounded()) airborneFromJump = false;
        UpdateJumpHold();
        UpdateGravity();
    }

    // HUD 표시와 실제 점프 판정에 같은 접지·체공 조건을 사용합니다.
    public bool CanJumpFromCurrentState() => gameplayEnabled && (airborneFromJump || IsGrounded());

    // 승인된 참가자의 점프를 실행하고 해당 참가자를 누르기 유지의 소유자로 기록합니다.
    public bool TryJumpFromPermission(int playerIndex)
    {
        // 발판에서 걸어 떨어졌다면 새로 뛰지 못합니다. 실제 점프로 시작한 체공 중에는 허용합니다.
        if ((!soloTestMode && (!IsSpawned || !IsServer)) || !CanJumpFromCurrentState()) return false;

        Vector2 velocity = body.linearVelocity;
        velocity.y = jumpVelocity;
        body.linearVelocity = velocity;

        jumpButtonOwner = playerIndex;
        jumpButtonHeld = true;
        jumpHoldTime = 0f;
        airborneFromJump = true;
        return true;
    }

    // 현재 점프를 시작한 참가자가 키를 떼었을 때만 상승 유지와 상승 속도를 종료합니다.
    public void ReleaseJumpForPlayer(int playerIndex)
    {
        if ((!soloTestMode && (!IsSpawned || !IsServer)) || !jumpButtonHeld || jumpButtonOwner != playerIndex)
            return;

        StopJumpHold(true);
    }

    // 아래에 발판이 보이는 것 대신 실제 발 접촉을 사용합니다. 벽·천장과 Trigger는 제외합니다.
    public bool IsGrounded()
    {
        if (bodyCollider == null || body.linearVelocity.y > 0.01f)
            return false;

        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(groundLayers);
        int count = bodyCollider.GetContacts(filter, groundContacts);
        for (int i = 0; i < count; i++)
            if (groundContacts[i].normal.y > 0.5f) return true;

        // Solo test scenes may have no cached contacts on their first physics frame.
        // Probe just below the feet as a fallback without changing jump physics.
        if (soloTestMode)
        {
            Bounds bounds = bodyCollider.bounds;
            float probeDistance = Mathf.Max(0.08f, bounds.extents.y * 0.16f);
            float footY = bounds.min.y + 0.025f;
            float sideOffset = bounds.extents.x * 0.55f;
            Vector2 leftFoot = new(bounds.center.x - sideOffset, footY);
            Vector2 rightFoot = new(bounds.center.x + sideOffset, footY);
            RaycastHit2D leftHit = Physics2D.Raycast(leftFoot, Vector2.down, probeDistance, groundLayers);
            RaycastHit2D rightHit = Physics2D.Raycast(rightFoot, Vector2.down, probeDistance, groundLayers);
            if (leftHit.collider && !leftHit.collider.isTrigger || rightHit.collider && !rightHit.collider.isTrigger)
                return true;
        }

        return false;
    }

    // 재시작 시 누르기 소유자와 체공 상태, 세로 속도와 중력을 초기화합니다.
    public void ResetForStageRestart()
    {
        if (!soloTestMode && !IsServer)
            return;

        jumpButtonHeld = false;
        jumpButtonOwner = -1;
        jumpHoldTime = 0f;
        Vector2 velocity = body.linearVelocity;
        velocity.y = 0f;
        body.linearVelocity = velocity;
        airborneFromJump = false;
        body.gravityScale = baseGravityScale;
    }

    // 통신 대기 중 처리를 멈추고, 회복 후 이전 누르기가 계속되지 않도록 해제합니다.
    public void SetGameplayEnabled(bool enabled)
    {
        gameplayEnabled = enabled;
        if (!enabled) StopJumpHold(false);
    }

    /// <summary>Enables the existing serialized jump settings for an offline C chapter test scene.</summary>
    public void SetSoloTestMode(bool enabled)
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        baseGravityScale = body.gravityScale;
        soloTestMode = enabled;
        gameplayEnabled = enabled;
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
        velocity.y *= jumpReleaseVelocityMultiplier;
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
