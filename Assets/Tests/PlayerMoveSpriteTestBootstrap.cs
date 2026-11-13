using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

public class PlayerMoveSpriteTestBootstrap : MonoBehaviour
{
    private void Start()
    {
        NetworkManager manager = GetComponent<NetworkManager>();
        UnityTransport transport = GetComponent<UnityTransport>();

        if (manager == null || transport == null)
        {
            Debug.LogError("Test bootstrap requires NetworkManager and UnityTransport.", this);
            return;
        }

        manager.NetworkConfig.NetworkTransport = transport;
        manager.NetworkConfig.EnableSceneManagement = true;
        transport.SetConnectionData("127.0.0.1", 7777, "0.0.0.0");

        if (!manager.StartHost())
        {
            Debug.LogError("Could not start the local test host.", this);
            return;
        }

        Debug.Log("PlayerMove sprite test host started.");
    }

    private void OnDestroy()
    {
        NetworkManager manager = GetComponent<NetworkManager>();
        if (manager != null && manager.IsListening)
            manager.Shutdown();
    }
}