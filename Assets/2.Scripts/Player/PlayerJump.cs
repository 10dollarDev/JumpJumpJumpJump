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

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        permissionManager = GetComponent<JumpPermissionManager>();
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsServer || !hasJumpedSinceLanding)
            return;

        if (body.linearVelocity.y <= 0f && IsGrounded())
        {
            hasJumpedSinceLanding = false;
            permissionManager?.OnPlayerLanded();
        }
    }

    public bool TryJumpFromPermission()
    {
        if (!IsSpawned || !IsServer)
            return false;

        Vector2 velocity = body.linearVelocity;
        velocity.y = jumpVelocity;
        body.linearVelocity = velocity;
        hasJumpedSinceLanding = true;
        return true;
    }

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
