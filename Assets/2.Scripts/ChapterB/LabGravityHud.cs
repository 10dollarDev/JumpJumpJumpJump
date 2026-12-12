using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    public sealed class LabGravityHud : MonoBehaviour
    {
        [SerializeField] private GameObject laserReadout;

        private void Awake()
        {
            // 레이저 타이밍은 빔의 색으로만 안내하므로 기존 카운트다운 패널을 숨긴다.
            if (laserReadout) laserReadout.SetActive(false);
        }
    }
}
