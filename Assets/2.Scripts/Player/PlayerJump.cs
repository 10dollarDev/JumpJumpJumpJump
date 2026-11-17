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

    public float CoyoteTime => coyoteTime;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        permissionManager = GetComponent<JumpPermissionManager>();
        baseGravityScale = body.gravityScale;
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer)
            return;

        wasGrounded = IsGrounded();
        timeSinceLeftGround = wasGrounded ? 0f : float.PositiveInfinity;
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsServer)
            return;

        UpdateGroundState();
        UpdateJumpHold();
        UpdateGravity();
    }

    public bool CanStartInitialJump()
    {
        return IsGrounded() || timeSinceLeftGround <= coyoteTime;
    }

    public bool TryJumpFromPermission(int playerIndex)
    {
        if (!IsSpawned || !IsServer)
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

    public void ReleaseJumpForPlayer(int playerIndex)
    {
        if (!IsSpawned || !IsServer || !jumpButtonHeld || jumpButtonOwner != playerIndex)
            return;

        StopJumpHold(true);
    }

    public bool IsGrounded()
    {
        if (bodyCollider == null || body.linearVelocity.y > 0.01f)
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

    private void UpdateGravity()
    {
        body.gravityScale = body.linearVelocity.y < 0f
            ? baseGravityScale * fallGravityMultiplier
            : baseGravityScale;
    }
}
