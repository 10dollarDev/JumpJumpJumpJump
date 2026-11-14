using Unity.Netcode;
using Unity.Netcode.Components;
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

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer)
            return;

        moveDirection = startMovingRight ? 1f : -1f;
        SetHorizontalVelocity();
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsServer)
            return;

        SetHorizontalVelocity();
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (!IsSpawned || !IsServer)
            return;

        foreach (ContactPoint2D contact in collision.contacts)
        {
            bool hitSide = Mathf.Abs(contact.normal.x) > Mathf.Abs(contact.normal.y);
            bool hitInFront = contact.normal.x * moveDirection < 0f;

            if (hitSide && hitInFront)
            {
                moveDirection *= -1f;
                SetHorizontalVelocity();
                break;
            }
        }
    }

    private void SetHorizontalVelocity()
    {
        Vector2 velocity = body.linearVelocity;
        velocity.x = moveDirection * moveSpeed;
        body.linearVelocity = velocity;
    }
}