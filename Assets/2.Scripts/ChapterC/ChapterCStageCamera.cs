using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    [DefaultExecutionOrder(10000)]
    public sealed class ChapterCStageCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Transform secondaryTarget;
        [SerializeField] private Vector2 offset = new(2.5f, 1.5f);
        [SerializeField] private bool followVertical = true;
        [SerializeField] private float smoothing = 5f;
        [SerializeField] private bool keepTargetsInFrame;
        [SerializeField] private float horizontalPadding = 2f;
        [SerializeField] private float verticalPadding = 1.5f;
        [SerializeField] private float minimumOrthographicSize = 7f;

        private void LateUpdate()
        {
            if (!target) return;
            Vector3 destination = transform.position;
            destination.x = secondaryTarget
                ? (target.position.x + secondaryTarget.position.x) * 0.5f + offset.x
                : target.position.x + offset.x;
            if (followVertical)
                destination.y = secondaryTarget
                    ? (target.position.y + secondaryTarget.position.y) * 0.5f + offset.y
                    : target.position.y + offset.y;
            transform.position = keepTargetsInFrame
                ? destination
                : Vector3.Lerp(transform.position, destination,
                    1f - Mathf.Exp(-smoothing * Time.deltaTime));

            Camera attachedCamera = GetComponent<Camera>();
            if (!keepTargetsInFrame || !attachedCamera || !attachedCamera.orthographic || !secondaryTarget) return;

            float aspect = Mathf.Max(0.01f, attachedCamera.aspect);
            float horizontalSize = (Mathf.Abs(target.position.x - secondaryTarget.position.x) * 0.5f
                                    + horizontalPadding) / aspect;
            float verticalSize = Mathf.Abs(target.position.y - secondaryTarget.position.y) * 0.5f
                                 + verticalPadding;
            attachedCamera.orthographicSize = Mathf.Max(minimumOrthographicSize, horizontalSize, verticalSize);
        }
    }
}
