using UnityEngine;

[RequireComponent(typeof(JumpPermissionManager))]
public class JumpPermissionTestUI : MonoBehaviour
{
    private static readonly string[] PlayerNames = { "Player A", "Player B", "Player C", "Player D" };
    private static readonly string[] PlayerKeys = { "Q", "W", "E", "R" };
    private static readonly Color[] PlayerColors =
    {
        new Color(1f, 0.28f, 0.28f),
        new Color(0.28f, 0.62f, 1f),
        new Color(1f, 0.83f, 0.18f),
        new Color(0.28f, 0.86f, 0.48f)
    };

    private JumpPermissionManager permissionManager;
    private GUIStyle headerStyle;
    private GUIStyle rowStyle;
    private GUIStyle footerStyle;

    private void Awake()
    {
        permissionManager = GetComponent<JumpPermissionManager>();
    }

    private void OnGUI()
    {
        if (!Application.isPlaying || permissionManager == null || !permissionManager.IsSpawned)
            return;

        EnsureStyles();

        float scale = Mathf.Clamp(Screen.width / 1280f, 0.75f, 1.25f);
        float width = 330f * scale;
        float rowHeight = 34f * scale;
        float height = (96f + permissionManager.PlayerCount * 34f) * scale;
        Rect panel = new Rect(16f * scale, 16f * scale, width, height);

        GUI.Box(panel, GUIContent.none);
        GUI.Label(new Rect(panel.x + 14f * scale, panel.y + 9f * scale, width - 28f * scale, 26f * scale),
            "현재 점프 가능한 플레이어", headerStyle);

        float rowY = panel.y + 42f * scale;
        for (int i = 0; i < permissionManager.PlayerCount; i++)
        {
            int permissions = permissionManager.GetPermissionCount(i);
            string status = permissions > 0
                ? $"점프 가능  ·  권한 {permissions}개"
                : "권한 없음";

            GUI.color = PlayerColors[i];
            GUI.Label(new Rect(panel.x + 15f * scale, rowY, width - 30f * scale, rowHeight),
                $"●  {PlayerNames[i]}  [{PlayerKeys[i]}]   {status}", rowStyle);
            rowY += rowHeight;
        }

        GUI.color = Color.white;
        string refillTarget = PlayerNames[Mathf.Clamp(permissionManager.NextRefillPlayerIndex, 0, 3)];
        GUI.Label(new Rect(panel.x + 14f * scale, rowY + 2f * scale, width - 28f * scale, 24f * scale),
            $"점프 순서 자유  ·  다음 착지 보충: {refillTarget}", footerStyle);
    }

    private void EnsureStyles()
    {
        if (headerStyle != null)
            return;

        headerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 16,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft,
            normal = { textColor = Color.white }
        };

        rowStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };

        footerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            alignment = TextAnchor.MiddleLeft,
            normal = { textColor = new Color(0.78f, 0.82f, 0.88f) }
        };
    }
}