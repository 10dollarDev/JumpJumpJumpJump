using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    public sealed class CChapterSoloCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector2 offset = new(2.5f, 1.5f);
        [SerializeField] private bool followVertical = true;
        [SerializeField] private float smoothing = 5f;

        private void LateUpdate()
        {
            if (!target) return;
            Vector3 destination = transform.position;
            destination.x = target.position.x + offset.x;
            if (followVertical) destination.y = target.position.y + offset.y;
            transform.position = Vector3.Lerp(transform.position, destination,
                1f - Mathf.Exp(-smoothing * Time.deltaTime));
        }
    }
}
