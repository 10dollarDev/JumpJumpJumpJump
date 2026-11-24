using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerJump))]
public sealed class SoloJumpTestInput : MonoBehaviour
{
    private PlayerJump playerJump;
    private bool canJump = true;
    private bool jumpButtonHeld;

    private void Awake()
    {
        playerJump = GetComponent<PlayerJump>();
    }

    private void Update()
    {
        NetworkObject networkObject = GetComponent<NetworkObject>();
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkObject == null || !networkObject.IsSpawned
            || networkManager == null || !networkManager.IsServer || Keyboard.current == null)
            return;

        if (playerJump.IsGrounded())
            canJump = true;

        if (Keyboard.current.spaceKey.wasPressedThisFrame && canJump)
        {
            jumpButtonHeld = playerJump.TryJumpFromPermission(0);
            if (jumpButtonHeld)
                canJump = false;
        }

        if (jumpButtonHeld && Keyboard.current.spaceKey.wasReleasedThisFrame)
        {
            playerJump.ReleaseJumpForPlayer(0);
            jumpButtonHeld = false;
        }
    }
}
