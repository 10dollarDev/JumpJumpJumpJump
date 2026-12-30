using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace JumpJumpJumpJump.Networking
{
    // Lives on the persistent pause canvas. The stage's network list is the source of truth.
    internal sealed class ColorAssignmentPanel
    {
        private static readonly string[] Colors = { "빨강", "파랑", "노랑", "초록" };
        private readonly GameObject root;
        private readonly TMP_FontAsset font;
        private readonly TMP_Text prompt, hint;
        private readonly Image[] icons = new Image[PlayerColorAssignment.ColorCount];
        private readonly TMP_Text[] roles = new TMP_Text[PlayerColorAssignment.ColorCount];
        private readonly TMP_Text[] names = new TMP_Text[PlayerColorAssignment.ColorCount];
        private readonly TMP_Text[] keys = new TMP_Text[PlayerColorAssignment.ColorCount];
        private readonly Image[] localRows = new Image[2];
        private readonly Image[] localIcons = new Image[2];
        private readonly TMP_Text[] localActions = new TMP_Text[2];
        private int lastCount = -1;
        private float nextRefresh;

        internal ColorAssignmentPanel(Transform parent, TMP_FontAsset font)
        {
            this.font = font;
            var shade = Box(parent, "Color Assignment", 0, 0, 0, 0, new Color(0.02f, .03f, .06f, .84f));
            root = shade.gameObject;
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = Vector2.one;
            var panel = Box(shade.transform, "Card", 0, 0, 900, 620, new Color32(31, 39, 54, 255)).transform;
            Label(panel, "색 배정", 0, 241, 750, 48);
            prompt = Label(panel, "", 0, 165, 850, 32);
            for (int i = 0; i < icons.Length; i++)
            {
                int y = 76 - i * 85;
                var row = Box(panel, Colors[i], 0, y, 780, 75, new Color32(45, 56, 74, 255)).transform;
                icons[i] = Box(row, "Icon", -337, 0, 44, 44, Color.white);
                icons[i].preserveAspect = true;
                Label(row, Colors[i], -253, 0, 108, 29);
                roles[i] = Label(row, "", -125, 0, 142, 25);
                roles[i].color = new Color32(192, 212, 231, 255);
                names[i] = Label(row, "", 34, 0, 425, 31);
                names[i].alignment = TextAlignmentOptions.MidlineLeft;
                keys[i] = Label(row, "", 312, 0, 140, 25);
            }
            hint = Label(panel, "", 0, -254, 858, 26);

            for (int i = 0; i < localRows.Length; i++)
            {
                string key = i == 0 ? PlayerColorAssignment.PrimaryKeyLabel : PlayerColorAssignment.ExtraKeyLabel;
                var row = Box(parent, key, 0, 0, 288, 56, new Color32(21, 29, 44, 220));
                row.raycastTarget = false;
                row.rectTransform.anchorMin = row.rectTransform.anchorMax = Vector2.zero;
                row.rectTransform.pivot = Vector2.zero;
                localRows[i] = row;
                Label(row.transform, key, -91, 0, 94, 26);
                var icon = Box(row.transform, "Color", -23, 0, 36, 36, Color.white);
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                localIcons[i] = icon;
                localActions[i] = Label(row.transform, "", 68, 0, 138, 24);
                row.gameObject.SetActive(false);
            }
            root.SetActive(false);
        }

        internal void Hide()
        {
            if (root.activeSelf) root.SetActive(false);
            HideKeys();
        }

        private void HideKeys()
        {
            foreach (var row in localRows)
                if (row.gameObject.activeSelf) row.gameObject.SetActive(false);
        }

        private static void SetIcon(Image icon, RoomConnection room, int slot)
        {
            icon.sprite = room.ColorIcons != null && slot < room.ColorIcons.Length ? room.ColorIcons[slot] : null;
            icon.color = icon.sprite ? Color.white : JumpPermissionManager.GetPlayerColor((JumpPlayerColor)slot);
        }

        internal void ShowKeys(RoomConnection room, SharedCharacterNetworkController character)
        {
            if (root.activeSelf) root.SetActive(false);
            if (localRows[0].gameObject.activeSelf) return;
            int primary = character.LocalPlayerSlot;
            if (primary < 0) return;
            int extra = character.ExtraPlayerSlot;
            ShowKey(0, primary, extra >= 0 ? 92 : 28, room, character);
            if (extra >= 0) ShowKey(1, extra, 28, room, character);
        }

        private void ShowKey(int index, int slot, float y, RoomConnection room, SharedCharacterNetworkController character)
        {
            localRows[index].rectTransform.anchoredPosition = new Vector2(28, y);
            SetIcon(localIcons[index], room, slot);
            localActions[index].text = character.ColorRole(slot) ?? Colors[slot];
            localRows[index].gameObject.SetActive(true);
        }

        internal void Show(RoomConnection room, SharedCharacterNetworkController character)
        {
            var assignment = character.Colors;
            int count = assignment.Count;
            if (root.activeSelf && lastCount == count && Time.unscaledTime < nextRefresh) return;
            HideKeys();
            root.SetActive(true);
            nextRefresh = Time.unscaledTime + .35f;
            lastCount = count;
            prompt.text = assignment.Complete ? $"호스트가 {PlayerColorAssignment.PrimaryKeyLabel}를 누르면 게임이 시작됩니다."
                : $"{PlayerColorAssignment.PrimaryKeyLabel}를 누른 순서대로 위에서부터 색이 배정됩니다.";
            int extras = assignment.RemainingExtras;
            for (int i = 0; i < icons.Length; i++)
            {
                SetIcon(icons[i], room, i);
                string role = character.ColorRole(i);
                roles[i].text = role ?? "";
                names[i].rectTransform.anchoredPosition = new Vector2(role == null ? 34 : 102, 0);
                names[i].rectTransform.sizeDelta = new Vector2(role == null ? 425 : 289, 64);
                int seat = character.SeatForColor(i);
                if (i >= count || seat < 0 || seat >= room.Players.Count)
                {
                    names[i].text = i == count ? "입력 대기 중" : "—";
                    names[i].color = new Color32(173, 184, 203, 255);
                    keys[i].text = "";
                    continue;
                }
                var player = room.Players[seat];
                string name = player.DisplayName ?? (player.IsHost ? "Host" : $"Client {seat}");
                names[i].text = (player.IsLocal ? "[나] " : "") + name.Replace('\n', ' ').Replace('\r', ' ');
                names[i].color = player.IsLocal ? new Color32(255, 222, 131, 255) : Color.white;
                keys[i].text = assignment.UsesExtraKey(i)
                    ? PlayerColorAssignment.ExtraKeyLabel : PlayerColorAssignment.PrimaryKeyLabel;
            }
            hint.text = extras > 0 ? $"{PlayerColorAssignment.ExtraKeyLabel}로 한 사람당 한 색을 추가로 맡을 수 있어요.  남은 추가 색 {extras}개"
                : "게임 중에는 각 색 옆에 표시된 키로 조작하세요.";
        }

        private TMP_Text Label(Transform parent, string text, float x, float y, float width, float size)
        {
            var label = Element(parent, "Label", x, y, width, 64).AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = size;
            label.richText = false;
            label.parseCtrlCharacters = false;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.raycastTarget = false;
            label.text = text;
            return label;
        }

        private static Image Box(Transform parent, string name, float x, float y, float width, float height, Color color)
        {
            var image = Element(parent, name, x, y, width, height).AddComponent<Image>();
            image.color = color;
            return image;
        }

        private static GameObject Element(Transform parent, string name, float x, float y, float width, float height)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            return rect.gameObject;
        }
    }
}
