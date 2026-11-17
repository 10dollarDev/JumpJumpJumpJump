using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(Collider2D))]
public class JumpPermissionPickup : NetworkBehaviour
{
    [SerializeField, Range(0, 3)]
    private int playerIndex;

    private readonly NetworkVariable<bool> isCollected =
        new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private Collider2D pickupCollider;
    private Renderer[] childRenderers;

    private void Awake()
    {
        pickupCollider = GetComponent<Collider2D>();
        pickupCollider.isTrigger = true;
        childRenderers = GetComponentsInChildren<Renderer>(true);
    }

    public override void OnNetworkSpawn()
    {
        isCollected.OnValueChanged += OnCollectedChanged;
        ApplyCollectedState(isCollected.Value);
    }

    public override void OnNetworkDespawn()
    {
        isCollected.OnValueChanged -= OnCollectedChanged;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!IsServer || isCollected.Value)
            return;

        PlayerJump playerJump = other.GetComponentInParent<PlayerJump>();
        if (playerJump == null)
            return;

        JumpPermissionManager permissionManager = playerJump.GetComponent<JumpPermissionManager>();
        if (permissionManager == null ||
            !permissionManager.TryGrantOneTimePermission(playerIndex, NetworkObjectId))
        {
            return;
        }

        isCollected.Value = true;
        ApplyCollectedState(true);
    }

    public void RestoreOnServer()
    {
        if (!IsServer || !isCollected.Value)
            return;

        isCollected.Value = false;
        ApplyCollectedState(false);
    }

    private void OnCollectedChanged(bool previousValue, bool newValue)
    {
        ApplyCollectedState(newValue);
    }

    private void ApplyCollectedState(bool collected)
    {
        if (pickupCollider != null)
            pickupCollider.enabled = !collected;

        if (childRenderers == null)
            return;

        foreach (Renderer childRenderer in childRenderers)
        {
            if (childRenderer != null)
                childRenderer.enabled = !collected;
        }
    }

    private void OnValidate()
    {
        playerIndex = Mathf.Clamp(playerIndex, 0, 3);
    }
}

