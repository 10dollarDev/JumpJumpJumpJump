using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(NetworkObject))]
public class PlayerJump : NetworkBehaviour
{
    [SerializeField, Min(0f)]
    private float jumpVelocity = 7f;

    [SerializeField, Min(0.01f)]
    private float groundCheckDistance = 0.12f;

    [SerializeField]
    private LayerMask groundLayers = ~0;

    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private JumpPermissionManager permissionManager;
    private bool hasJumpedSinceLanding;
    private bool gameplayEnabled = true;

    // 같은 캐릭터의 물리·충돌·점프 권한 컴포넌트를 확보합니다.
    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        permissionManager = GetComponent<JumpPermissionManager>();
    }

    // 호스트가 점프 후 착지를 확인하면 기존 권한 보충을 요청합니다.
    private void FixedUpdate()
    {
        if (!gameplayEnabled || !IsSpawned || !IsServer || !hasJumpedSinceLanding)
            return;

        if (body.linearVelocity.y <= 0f && IsGrounded())
        {
            hasJumpedSinceLanding = false;
            permissionManager?.OnPlayerLanded();
        }
    }

    // 권한 사용이 승인됐을 때 기존 고정 세로 속도로 점프합니다.
    public bool TryJumpFromPermission()
    {
        if (!gameplayEnabled || !IsSpawned || !IsServer)
            return false;

        Vector2 velocity = body.linearVelocity;
        velocity.y = jumpVelocity;
        body.linearVelocity = velocity;
        hasJumpedSinceLanding = true;
        return true;
    }

    // 스테이지 재시작 후 이전 점프의 착지 보충이 발생하지 않도록 상태를 지웁니다.
    public void ResetJumpState()
    {
        if (IsSpawned && IsServer) hasJumpedSinceLanding = false;
    }

    // 통신 대기 중에는 이전 점프의 착지 상태와 물리 처리를 그대로 보관합니다.
    public void SetGameplayEnabled(bool enabled) => gameplayEnabled = enabled;

    // 캐릭터 아래의 레이 검사에서 자기 몸을 제외한 지면을 찾습니다.
    public bool IsGrounded()
    {
        if (bodyCollider == null)
            return false;

        Vector2 origin = new(body.position.x, bodyCollider.bounds.min.y + 0.02f);
        RaycastHit2D[] hits = Physics2D.RaycastAll(origin, Vector2.down, groundCheckDistance, groundLayers);
        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider != null && hit.collider.attachedRigidbody != body)
                return true;
        }

        return false;
    }
}
