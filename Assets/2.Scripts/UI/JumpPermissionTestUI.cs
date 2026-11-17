using UnityEngine;

[RequireComponent(typeof(JumpPermissionManager))]
public class JumpPermissionTestUI : MonoBehaviour
{
    private static readonly Color[] PlayerColors =
    {
        new Color(1f, 0.28f, 0.28f),
        new Color(0.28f, 0.62f, 1f),
        new Color(1f, 0.83f, 0.18f),
        new Color(0.28f, 0.86f, 0.48f)
    };

    // The icon combines a fixed entry-order color and shape for each player.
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
    private GUIStyle backgroundStyle;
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
        int oneTimeCount = permissionManager.OneTimePermissionCount;
        int basicCount = permissionManager.StageJumpCount;
        float rowHeight = scaledIconSize + scaledSpacing;
        float width = Mathf.Max(oneTimeCount, basicCount) * rowHeight - scaledSpacing;
        float height = oneTimeCount > 0 ? rowHeight * 2f : rowHeight;
        float x = screenPosition.x - width * 0.5f;
        float y = Screen.height - screenPosition.y - height;

        GUI.depth = 0;
        GUI.Box(new Rect(x - 5f * scale, y - 3f * scale,
            width + 10f * scale, height + 6f * scale), GUIContent.none, backgroundStyle);

        if (oneTimeCount > 0)
            DrawOneTimeRow(x, y, rowHeight, scaledIconSize);

        DrawBasicRow(x, y + (oneTimeCount > 0 ? rowHeight : 0f),
            rowHeight, scaledIconSize);
    }

    private void DrawOneTimeRow(float x, float y, float rowHeight, float scaledIconSize)
    {
        int iconIndex = 0;
        for (int playerIndex = 0; playerIndex < permissionManager.PlayerCount; playerIndex++)
        {
            // 기본 권한을 먼저 사용하므로 그 권한이 없는 참가자의 일회성 권한만 활성 표시합니다.
            bool usable = !permissionManager.IsInitialJumpLocked &&
                          permissionManager.GetBasicActiveCount(playerIndex) == 0;
            int count = permissionManager.GetOneTimeCount(playerIndex);
            for (int i = 0; i < count; i++)
            {
                DrawPermissionIcon(x, y, rowHeight, scaledIconSize, iconIndex,
                    playerIndex, usable);
                iconIndex++;
            }
        }
    }

    private void DrawBasicRow(float x, float y, float rowHeight, float scaledIconSize)
    {
        for (int slotIndex = 0; slotIndex < permissionManager.StageJumpCount; slotIndex++)
        {
            int playerIndex = permissionManager.GetBasicPermissionOwner(slotIndex);
            if (playerIndex < 0 || playerIndex >= permissionManager.PlayerCount)
                continue;

            // 공중에서도 남아 있는 기본 권한을 사용할 수 있도록 사용 여부로 표시합니다.
            bool usable = !permissionManager.IsBasicPermissionReserved(slotIndex) &&
                          !permissionManager.IsInitialJumpLocked;
            DrawPermissionIcon(x, y, rowHeight, scaledIconSize, slotIndex,
                playerIndex, usable);
        }
    }

    private void DrawPermissionIcon(float x, float y, float rowHeight, float scaledIconSize,
        int iconIndex, int playerIndex, bool usable)
    {
        Color playerColor = PlayerColors[playerIndex];
        if (!usable)
            playerColor.a = 0.28f;

        GUI.color = playerColor;
        GUI.Label(new Rect(x + iconIndex * rowHeight, y, scaledIconSize, scaledIconSize),
            PlayerShapes[playerIndex], iconStyle);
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

        if (backgroundStyle == null)
        {
            backgroundStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = MakeBackgroundTexture() }
            };
        }
    }

    private static Texture2D MakeBackgroundTexture()
    {
        Texture2D texture = new Texture2D(1, 1);
        texture.SetPixel(0, 0, new Color(0.04f, 0.05f, 0.08f, 0.72f));
        texture.Apply();
        return texture;
    }
}
