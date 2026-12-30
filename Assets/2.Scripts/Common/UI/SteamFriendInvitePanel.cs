using System.Collections.Generic;
using Steamworks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace JumpJumpJumpJump.Networking
{
    // The Steam client still delivers the invitation and handles acceptance.
    internal sealed class SteamFriendInvitePanel : MonoBehaviour
    {
        private const int PageSize = 5;
        private const EFriendFlags Friends = EFriendFlags.k_EFriendFlagImmediate;
        private readonly List<(CSteamID id, string name)> online = new();
        private readonly HashSet<CSteamID> sent = new();
        private RoomConnection connection;
        private SteamRoomLobby lobby;
        private TMP_Text status;
        private int page;

        internal static void Open(RoomConnection connection, SteamRoomLobby lobby)
        {
            if (FindFirstObjectByType<SteamFriendInvitePanel>()) return;
            var root = new GameObject("Invite Steam friends", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = .5f;

            var dialog = root.AddComponent<SteamFriendInvitePanel>();
            dialog.connection = connection;
            dialog.lobby = lobby;
            dialog.Refresh();
        }

        private void Update()
        {
            if (!connection || !connection.CanInviteFriends || !SteamClientRuntime.IsInitialized)
                Destroy(gameObject);
        }

        private void Refresh()
        {
            online.Clear();
            int count = SteamFriends.GetFriendCount(Friends);
            for (int i = 0; i < count; i++)
            {
                var id = SteamFriends.GetFriendByIndex(i, Friends);
                if (!id.IsValid() || SteamFriends.GetFriendPersonaState(id) == EPersonaState.k_EPersonaStateOffline ||
                    lobby.ContainsMember((ulong)id)) continue;
                online.Add((id, SteamFriends.GetFriendPersonaName(id)));
            }
            online.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase));
            page = 0;
            DrawPage();
        }

        private void DrawPage()
        {
            foreach (Transform child in transform) Destroy(child.gameObject);
            var shade = gameObject.GetComponent<Image>() ?? gameObject.AddComponent<Image>();
            shade.color = new Color(0, 0, 0, .65f);
            var panel = Element("Friends", transform, 0, 0, 620, 520);
            panel.gameObject.AddComponent<Image>().color = new Color(.07f, .12f, .19f);
            Label(panel, "Invite Steam friends", 0, 211, 570, 32);
            status = Label(panel, online.Count == 0 ? "No online friends available. Share the room code."
                : "Select a friend to send a Steam invite.", 0, 161, 580, 19);
            for (int i = page * PageSize; i < Mathf.Min(online.Count, (page + 1) * PageSize); i++)
            {
                var friend = online[i];
                float y = 105 - i % PageSize * 57;
                Label(panel, friend.name, -78, y, 380, 22);
                var invite = ActionButton(panel, sent.Contains(friend.id) ? "Sent" : "Invite", 205, y);
                invite.interactable = !sent.Contains(friend.id);
                invite.onClick.AddListener(() =>
                {
                    if (!connection || !connection.CanInviteFriends || !lobby.TryInvite(friend.id))
                    {
                        status.text = "Invite failed. Refresh the list or share the room code.";
                        return;
                    }
                    sent.Add(friend.id);
                    invite.interactable = false;
                    invite.GetComponentInChildren<TMP_Text>().text = "Sent";
                    status.text = "Invitation sent to " + friend.name;
                });
            }
            var back = ActionButton(panel, "Back", -222, -203);
            back.interactable = page > 0;
            back.onClick.AddListener(() => { page--; DrawPage(); });
            var next = ActionButton(panel, "Next", -74, -203);
            next.interactable = (page + 1) * PageSize < online.Count;
            next.onClick.AddListener(() => { page++; DrawPage(); });
            ActionButton(panel, "Refresh", 74, -203).onClick.AddListener(Refresh);
            ActionButton(panel, "Close", 222, -203).onClick.AddListener(() => Destroy(gameObject));
        }

        private static RectTransform Element(string title, Transform parent, float x, float y, float w, float h)
        {
            var rect = new GameObject(title, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(w, h);
            rect.anchoredPosition = new Vector2(x, y);
            return rect;
        }

        private static TMP_Text Label(Transform parent, string caption, float x, float y, float width, int size)
        {
            var label = Element("Label", parent, x, y, width, 46).gameObject.AddComponent<TextMeshProUGUI>();
            label.richText = false;
            label.raycastTarget = false;
            label.fontSize = size;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.text = caption;
            return label;
        }

        private static Button ActionButton(Transform parent, string title, float x, float y)
        {
            var rect = Element(title, parent, x, y, 135, 44);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(.12f, .38f, .58f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            Label(rect, title, 0, 0, 130, 20);
            return button;
        }
    }
}
