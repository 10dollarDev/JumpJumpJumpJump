using UnityEngine;

// 각 PC의 카메라는 공유 캐릭터의 동기화된 가로 위치를 따라갑니다.
public sealed class StageCameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private bool followHorizontal = true;
    [SerializeField] private bool followVertical;
    [SerializeField, Tooltip("진행 방향 앞의 발판이 보이도록 카메라를 오른쪽으로 옮기는 거리")]
    private float lookAhead = 2f;
    [SerializeField] private float verticalOffset;

    internal struct Tracking
    {
        internal const float LookAhead = 3.1f;
        private bool following;

        internal void Reset() => following = false;

        internal Vector3 Focus(Vector3 position, bool left)
            => position + new Vector3(left ? -LookAhead : LookAhead, 1.45f, 0);

        internal void Follow(Camera camera, Vector3 focus, float snapDistance = float.PositiveInfinity)
        {
            Transform view = camera.transform;
            focus.z = view.position.z;
            view.position = !following || Vector3.Distance(view.position, focus) > snapDistance
                ? focus : Vector3.Lerp(view.position, focus, 1 - Mathf.Exp(-9 * Time.deltaTime));
            following = true;
        }
    }

    private void LateUpdate()
    {
        if (!target) return;
        Vector3 position = transform.position;
        if (followHorizontal) position.x = target.position.x + lookAhead;
        if (followVertical) position.y = target.position.y + verticalOffset;
        transform.position = position;
    }
}
