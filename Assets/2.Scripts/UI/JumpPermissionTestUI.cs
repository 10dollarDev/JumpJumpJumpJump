using UnityEngine;

[RequireComponent(typeof(JumpPermissionManager))]
public class JumpPermissionTestUI : MonoBehaviour
{
#if UNITY_EDITOR
    // 단독 테스트에서 남은 점프권을 색상과 도형으로 구분합니다.
    private static readonly string[] PlayerShapes =
        { "\u25CF", "\u25A0", "\u25B2", "\u25C6" };

    [SerializeField, Min(0f)]
    private float heightAbovePlayer = 1.25f;

    [SerializeField, Min(16f)]
    private float iconSize = 24f;

    [SerializeField, Min(0f)]
    private float iconSpacing = 3f;

    private JumpPermissionManager permissionManager;
    private PlayerJump playerJump;
    private GUIStyle iconStyle;
    private Camera targetCamera;

    private void Awake()
    {
        permissionManager = GetComponent<JumpPermissionManager>();
        playerJump = GetComponent<PlayerJump>();
    }

    private void OnGUI()
    {
        if (!Application.isPlaying || permissionManager == null || playerJump == null ||
            !permissionManager.IsSpawned)
        {
            return;
        }

        if (targetCamera == null)
            targetCamera = Camera.main;

        if (targetCamera == null)
            return;

        Vector3 worldPosition = playerJump.transform.position + Vector3.up * heightAbovePlayer;
        Vector3 screenPosition = targetCamera.WorldToScreenPoint(worldPosition);
        if (screenPosition.z <= 0f)
            return;

        EnsureStyles();

        float scale = Mathf.Clamp(Screen.width / 1000f, 0.75f, 1.5f);
        float scaledIconSize = iconSize * scale;
        iconStyle.fontSize = Mathf.RoundToInt(scaledIconSize * 0.82f);
        float scaledSpacing = iconSpacing * scale;
        float rowHeight = scaledIconSize + scaledSpacing;
        float x = screenPosition.x - (JumpPermissionManager.TeamJumpCapacity * rowHeight - scaledSpacing) * 0.5f;
        float y = Screen.height - screenPosition.y - rowHeight;
        int iconIndex = 0;
        for (int player = 0; player < permissionManager.PlayerCount; player++)
        {
            GUI.color = JumpPermissionManager.GetPlayerColor((JumpPlayerColor)player);
            int count = permissionManager.GetRemainingCount(player);
            for (int slot = 0; slot < count; slot++)
            {
                GUI.Label(new Rect(x + iconIndex * rowHeight, y, scaledIconSize, scaledIconSize),
                    PlayerShapes[player], iconStyle);
                iconIndex++;
            }
        }
        GUI.color = Color.white;
    }

    private void EnsureStyles()
    {
        if (iconStyle == null)
        {
            iconStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = Mathf.RoundToInt(iconSize),
                fontStyle = FontStyle.Bold
            };
        }
    }
#endif
}
