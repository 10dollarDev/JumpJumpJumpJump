using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    [RequireComponent(typeof(SpriteRenderer))]
    [DefaultExecutionOrder(200)]
    public sealed class GoblinWalkAnimator : MonoBehaviour
    {
        [SerializeField] private Sprite idleFrame;
        [SerializeField] private Sprite[] runFrames;
        [SerializeField, Min(.1f)] private float strideLength = 1.45f;

        private SpriteRenderer spriteRenderer;
        private Vector3 previousPosition;
        private float strideDistance;
        private float lastMovementTime;

        private void OnEnable()
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
            previousPosition = transform.position;
            lastMovementTime = float.NegativeInfinity;
            strideDistance = 0f;
        }

        private void LateUpdate()
        {
            Vector3 position = transform.position;
            float movement = position.x - previousPosition.x;
            float distance = Mathf.Abs(movement);
            previousPosition = position;
            if (runFrames == null || runFrames.Length == 0) return;

            if (distance > strideLength * 2f)
            {
                // A stage retry teleports the guide back to the start.
                strideDistance = 0f;
                lastMovementTime = float.NegativeInfinity;
            }
            else if (distance > .001f)
            {
                strideDistance = Mathf.Repeat(strideDistance + distance, strideLength);
                lastMovementTime = Time.time;
                if (distance > .005f) spriteRenderer.flipX = movement < 0f;
            }

            if (Time.time - lastMovementTime > .1f)
            {
                if (idleFrame) spriteRenderer.sprite = idleFrame;
                strideDistance = 0f;
                return;
            }

            int frame = Mathf.Min(runFrames.Length - 1, (int)(strideDistance / strideLength * runFrames.Length));
            if (runFrames[frame]) spriteRenderer.sprite = runFrames[frame];
        }
    }
}
