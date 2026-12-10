using TMPro;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    public sealed class LabGravityHud : MonoBehaviour
    {
        [SerializeField] private LabGravityStage stage;
        [SerializeField] private GameObject laserReadout;
        [SerializeField] private TMP_Text laserTiming;

        private void Update()
        {
            // 레이저 층을 지날 때만 화면 아래에 두 발사기의 타이밍을 표시합니다.
            bool show = stage.ShowLaserTiming;
            if (laserReadout.activeSelf != show) laserReadout.SetActive(show);
            if (!show) return;
            string value = $"{stage.GetLaserStatus(0)}    {stage.GetLaserStatus(1)}";
            if (laserTiming.text != value) laserTiming.text = value;
        }
    }
}
