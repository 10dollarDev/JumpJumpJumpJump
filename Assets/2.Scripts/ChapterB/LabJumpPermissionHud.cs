using UnityEngine;
using UnityEngine.UI;

namespace JumpJumpJumpJump.ChapterB
{
    // 직접 배치한 Image 네 칸에 각 참가자의 상한과 현재 점프 가능 상태를 표시합니다.
    public sealed class LabJumpPermissionHud : MonoBehaviour
    {
        [SerializeField] private LabJumpPermissionManager permissionManager;
        [SerializeField, Tooltip("왼쪽부터 점프권 한 개에 대응하는 Image 네 칸")]
        private Image[] iconSlots = new Image[JumpPermissionManager.TeamJumpCapacity];
        [SerializeField] private Sprite[] playerShapes;
        [SerializeField] private Image[] slotFrames;
        [SerializeField] private Sprite litFrame;
        [SerializeField] private Sprite dimFrame;
        [SerializeField, Range(0f, 1f), Tooltip("이미 사용한 점프권 칸의 불투명도")]
        private float spentOpacity = 0.25f;
        [SerializeField, Range(0f, 1f), Tooltip("권한은 있지만 자연 낙하나 통신 대기로 점프할 수 없는 칸의 불투명도")]
        private float blockedOpacity = 0.55f;

        private void OnEnable()
        {
            if (permissionManager) permissionManager.JumpStateChanged += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            if (permissionManager) permissionManager.JumpStateChanged -= Refresh;
        }

        private void Refresh()
        {
            int iconIndex = 0;
            if (permissionManager)
            {
                bool canJump = permissionManager.IsJumpAvailable;
                for (int player = 0; player < permissionManager.PlayerCount; player++)
                {
                    int remaining = permissionManager.GetRemainingCount(player);
                    int capacity = permissionManager.GetCapacity(player);
                    // 사용해도 상한만큼 자리를 유지하고 자기 색의 사용한 칸만 흐리게 표시합니다.
                    for (int i = 0; i < capacity && iconIndex < iconSlots.Length; i++)
                    {
                        Image icon = iconSlots[iconIndex++];
                        if (!icon) continue;
                        Sprite shape = playerShapes != null && player < playerShapes.Length ? playerShapes[player] : null;
                        Color color = shape ? Color.white : JumpPermissionManager.GetPlayerColor((JumpPlayerColor)player);
                        if (shape) icon.sprite = shape;
                        bool lit = i < remaining && canJump;
                        SetFrame(iconIndex - 1, lit);
                        color.a = i >= remaining ? spentOpacity : lit ? 1f : blockedOpacity;
                        icon.color = color;
                        icon.enabled = true;
                    }
                }
            }
            for (; iconIndex < iconSlots.Length; iconIndex++)
            {
                SetFrame(iconIndex, false);
                if (iconSlots[iconIndex]) iconSlots[iconIndex].enabled = false;
            }
        }

        private void SetFrame(int index, bool lit)
        {
            if (slotFrames != null && index < slotFrames.Length && slotFrames[index])
                slotFrames[index].sprite = lit ? litFrame : dimFrame;
        }
    }
}
