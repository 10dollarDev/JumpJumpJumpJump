using JumpJumpJumpJump.Networking;
using UnityEngine;

// Presentation only: the scene camera remains a child of the shared character.
// Smooth only the horizontal lead so jumping, the existing vertical framing,
// orthographic size and gameplay physics are not affected.
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
[DefaultExecutionOrder(100)]
public sealed class StageDirectionCamera : MonoBehaviour
{
    [SerializeField] private SharedCharacterNetworkController character;
    [SerializeField, Range(0f, 0.3f)] private float forwardScreenFraction = 0.15f;
    [SerializeField, Min(0.01f)] private float reversalSmoothTime = 0.2f;
    [SerializeField, Min(0f)] private float reversalTravel = 0.12f;
    [SerializeField, Min(0.5f)] private float teleportDistance = 2f;
    [SerializeField] private bool startFacingRight = true;

    private Camera stageCamera;
    private Vector3 previousPosition;
    private SharedGamePhase previousPhase;
    private int facing;
    private float oppositeTravel;
    private float lead;
    private float leadVelocity;

    private float LeadDistance => stageCamera.orthographicSize * 2f
        * stageCamera.aspect * forwardScreenFraction;

    private void OnEnable()
    {
        stageCamera = GetComponent<Camera>();
        if (!character) return;
        previousPosition = character.transform.position;
        previousPhase = character.Phase;
        ResetLead();
        ApplyLead(previousPosition);
    }

    private void LateUpdate()
    {
        if (!character || !stageCamera) return;
        Vector3 position = character.transform.position;
        Vector3 displacement = position - previousPosition;
        var phase = character.Phase;

        // A retry/teleport is a new camera framing, not a turn animation.
        bool restarted = phase == SharedGamePhase.Loading
            || (previousPhase == SharedGamePhase.Retrying && phase == SharedGamePhase.Playing)
            || displacement.sqrMagnitude > teleportDistance * teleportDistance;
        if (restarted)
        {
            ResetLead();
        }
        else if (phase == SharedGamePhase.Playing)
        {
            // Read the rendered pose on every peer, rather than using a remote
            // Rigidbody2D velocity (which may not reflect the host's direction).
            float dx = displacement.x;
            if (Mathf.Abs(dx) > 0.001f)
            {
                int direction = dx > 0f ? 1 : -1;
                if (direction == facing) oppositeTravel = 0f;
                else
                {
                    oppositeTravel += Mathf.Abs(dx);
                    if (oppositeTravel >= reversalTravel)
                    {
                        facing = direction;
                        oppositeTravel = 0f;
                    }
                }
            }

            lead = Mathf.SmoothDamp(lead, facing * LeadDistance, ref leadVelocity,
                reversalSmoothTime, Mathf.Infinity, Time.deltaTime);
        }
        else
        {
            // Don't introduce a direction change from pause/settling jitter.
            oppositeTravel = 0f;
            leadVelocity = 0f;
        }

        previousPosition = position;
        previousPhase = phase;
        ApplyLead(position);
    }

    private void ResetLead()
    {
        facing = startFacingRight ? 1 : -1;
        oppositeTravel = 0f;
        leadVelocity = 0f;
        lead = facing * LeadDistance;
    }

    private void ApplyLead(Vector3 position)
    {
        Vector3 cameraPosition = transform.position;
        cameraPosition.x = position.x + lead;
        transform.position = cameraPosition;
    }
}
