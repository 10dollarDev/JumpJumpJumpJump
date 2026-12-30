using UnityEngine;

// The scenery root holds the clouds and one separate woodland panorama.
// Sample after StageCameraBounds so the backdrop stops at the same map edges.
[DefaultExecutionOrder(11200), DisallowMultipleComponent]
public sealed class Stage01SceneryParallax : MonoBehaviour
{
    [SerializeField] private Camera stageCamera;
    [SerializeField] private Transform grove;
    [SerializeField] private bool vertical;
    [SerializeField, Range(0f, 1f)] private float cloudSpeed = .05f;
    [SerializeField, Range(0f, 1f)] private float groveSpeed = .25f;

    private Vector3 cloudsStart, groveStart, cameraStart;
    private bool anchored;

    private void LateUpdate()
    {
        if (!stageCamera || !grove) return;
        Vector3 cameraPosition = stageCamera.transform.position;
        if (!anchored)
        {
            cameraStart = cameraPosition;
            cloudsStart = transform.position;
            groveStart = grove.position;
            anchored = true;
        }

        // Keep the perpendicular axis locked to the camera. Absolute offsets
        // restore the original composition on retracing a section or retrying.
        Vector3 delta = cameraPosition - cameraStart;
        delta.z = 0f;
        Vector3 travel = vertical ? Vector3.up * delta.y : Vector3.right * delta.x;
        transform.position = cloudsStart + delta - travel * cloudSpeed;
        grove.position = groveStart + delta - travel * groveSpeed;
    }

    private void OnDisable()
    {
        if (!anchored) return;
        transform.position = cloudsStart;
        if (grove) grove.position = groveStart;
        anchored = false;
    }
}
