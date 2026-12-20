using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace JumpJumpJumpJump.UI
{
    // Purely visual panel transitions. The room controller still owns panel activation.
    internal sealed class WoodenSignTransition : IDisposable
    {
        private const float ExitDuration = 0.16f;
        private const float EnterDuration = 0.32f;
        private const float InitialDuration = 0.40f;
        private readonly Sign entry, lobby;
        private Sign current, departing;
        private float startedAt, enterDelay, duration;
        private bool settled;

        public WoodenSignTransition(GameObject entryPanel, RectTransform entryCard, RectTransform entryPost,
            GameObject lobbyPanel, RectTransform lobbyCard, RectTransform lobbyPost)
        {
            entry = new Sign(entryPanel, entryCard, entryPost);
            lobby = new Sign(lobbyPanel, lobbyCard, lobbyPost);
        }

        public float LobbyReadyAt => current == lobby ? startedAt + enterDelay + duration : 0f;

        public void Tick(float now)
        {
            Sign desired = lobby.IsActive ? lobby : entry.IsActive ? entry : null;
            if (desired != current)
            {
                if (departing != null) departing.HideSnapshot();
                departing = current != null && current.HasSnapshot ? current : null;
                if (departing != null) departing.ShowSnapshot();
                current?.RestoreLive();
                current = desired;
                startedAt = now;
                enterDelay = departing != null ? ExitDuration : 0f;
                duration = departing != null ? EnterDuration : InitialDuration;
                settled = false;
                current?.HideSnapshot();
            }

            float elapsed = now - startedAt;
            if (departing != null)
            {
                float t = Mathf.Clamp01(elapsed / ExitDuration);
                departing.AnimateSnapshot(t);
                if (t >= 1f)
                {
                    departing.HideSnapshot();
                    departing = null;
                }
            }

            if (current == null || settled) return;
            float progress = Mathf.Clamp01((elapsed - enterDelay) / duration);
            current.AnimateLive(progress);
            settled = progress >= 1f;
        }

        // Capture after all live UI feedback has been updated. Only graphics are mirrored.
        public void Capture() => current?.Capture();

        public void Reset()
        {
            entry.RestoreLive();
            lobby.RestoreLive();
            entry.HideSnapshot();
            lobby.HideSnapshot();
            current = departing = null;
            settled = false;
        }

        public void Dispose()
        {
            Reset();
            entry.Dispose();
            lobby.Dispose();
        }

        private sealed class Sign : IDisposable
        {
            private static readonly Vector2 Travel = new Vector2(0f, 220f);
            private readonly GameObject panel;
            private readonly RectTransform card, post;
            private readonly Vector2 cardHome, postHome;
            private readonly Quaternion cardRotation, postRotation;
            private readonly CanvasGroup liveGroup;
            private readonly float liveAlpha;
            private readonly bool liveInteractable, liveRaycasts;
            private readonly RectTransform snapshotRoot;
            private readonly CanvasGroup snapshotGroup;
            private readonly List<VisualNode> nodes = new List<VisualNode>();
            private float snapshotAlpha;
            public bool HasSnapshot { get; private set; }
            public bool IsActive => panel && panel.activeInHierarchy;

            public Sign(GameObject panel, RectTransform card, RectTransform post)
            {
                this.panel = panel;
                this.card = card;
                this.post = post;
                if (card) { cardHome = card.anchoredPosition; cardRotation = card.localRotation; }
                if (post) { postHome = post.anchoredPosition; postRotation = post.localRotation; }
                if (!panel || !(panel.transform is RectTransform panelRect) || !panelRect.parent) return;
                liveGroup = panel.GetComponent<CanvasGroup>();
                if (!liveGroup) liveGroup = panel.AddComponent<CanvasGroup>();
                liveAlpha = liveGroup.alpha;
                liveInteractable = liveGroup.interactable;
                liveRaycasts = liveGroup.blocksRaycasts;

                var root = new GameObject(panel.name + " (visual transition only)", typeof(RectTransform), typeof(CanvasGroup));
                root.layer = panel.layer;
                root.SetActive(false);
                snapshotRoot = (RectTransform)root.transform;
                snapshotRoot.SetParent(panelRect.parent, false);
                snapshotRoot.SetSiblingIndex(panelRect.GetSiblingIndex() + 1);
                CopyRect(panelRect, snapshotRoot);
                snapshotGroup = root.GetComponent<CanvasGroup>();
                snapshotGroup.interactable = false;
                snapshotGroup.blocksRaycasts = false;
                if (post) nodes.Add(new VisualNode(post, snapshotRoot));
                if (card) nodes.Add(new VisualNode(card, snapshotRoot));
            }

            public void AnimateLive(float t)
            {
                // Back easing gives the wooden sign a small, controlled overshoot.
                float x = t - 1f;
                float eased = 1f + 2.15f * x * x * x + 1.15f * x * x;
                Vector2 offset = Travel * (eased - 1f);
                float tilt = 1.25f * Mathf.Sin(t * Mathf.PI * 2f) * (1f - t);
                if (card)
                {
                    card.anchoredPosition = cardHome + offset;
                    card.localRotation = cardRotation * Quaternion.Euler(0f, 0f, tilt);
                }
                if (post)
                {
                    post.anchoredPosition = postHome + offset;
                    post.localRotation = postRotation * Quaternion.Euler(0f, 0f, tilt);
                }
                if (liveGroup)
                {
                    liveGroup.alpha = liveAlpha * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.72f));
                    // Do not let hidden controls receive clicks or keyboard submits mid-transition.
                    liveGroup.interactable = liveInteractable && t >= 1f;
                    liveGroup.blocksRaycasts = liveRaycasts && t >= 1f;
                }
            }

            public void Capture()
            {
                if (!IsActive || !snapshotRoot || snapshotRoot.gameObject.activeSelf) return;
                foreach (VisualNode node in nodes) node.Capture();
                snapshotAlpha = liveGroup ? liveGroup.alpha : 1f;
                HasSnapshot = true;
            }

            public void ShowSnapshot()
            {
                if (!snapshotRoot || !HasSnapshot) return;
                snapshotRoot.anchoredPosition = Vector2.zero;
                snapshotGroup.alpha = snapshotAlpha;
                snapshotRoot.gameObject.SetActive(true);
            }

            public void AnimateSnapshot(float t)
            {
                if (!snapshotRoot) return;
                snapshotRoot.anchoredPosition = -Travel * (t * t);
                snapshotGroup.alpha = snapshotAlpha * (1f - Mathf.SmoothStep(0f, 1f, t));
            }

            public void HideSnapshot()
            {
                if (snapshotRoot) snapshotRoot.gameObject.SetActive(false);
                HasSnapshot = false;
            }

            public void RestoreLive()
            {
                if (card) { card.anchoredPosition = cardHome; card.localRotation = cardRotation; }
                if (post) { post.anchoredPosition = postHome; post.localRotation = postRotation; }
                if (liveGroup)
                {
                    liveGroup.alpha = liveAlpha;
                    liveGroup.interactable = liveInteractable;
                    liveGroup.blocksRaycasts = liveRaycasts;
                }
            }

            public void Dispose()
            {
                if (snapshotRoot) UnityEngine.Object.Destroy(snapshotRoot.gameObject);
            }
        }

        private static void CopyRect(RectTransform source, RectTransform target)
        {
            target.anchorMin = source.anchorMin;
            target.anchorMax = source.anchorMax;
            target.pivot = source.pivot;
            target.sizeDelta = source.sizeDelta;
            target.anchoredPosition3D = source.anchoredPosition3D;
            target.localRotation = source.localRotation;
            target.localScale = source.localScale;
        }

        // A deliberately restricted visual mirror: no Button, InputField, room controller,
        // event listeners or other operational components are cloned.
        private sealed class VisualNode
        {
            private readonly RectTransform source, target;
            private readonly Image sourceImage, targetImage;
            private readonly TextMeshProUGUI sourceText, targetText;
            private readonly List<VisualNode> children = new List<VisualNode>();

            public VisualNode(RectTransform source, RectTransform parent)
            {
                this.source = source;
                var go = new GameObject(source.name + " (visual)", typeof(RectTransform));
                go.layer = source.gameObject.layer;
                target = (RectTransform)go.transform;
                target.SetParent(parent, false);
                CopyRect(source, target);
                sourceImage = source.GetComponent<Image>();
                sourceText = source.GetComponent<TextMeshProUGUI>();
                if (sourceImage)
                {
                    targetImage = go.AddComponent<Image>();
                    targetImage.raycastTarget = false;
                }
                else if (sourceText)
                {
                    targetText = go.AddComponent<TextMeshProUGUI>();
                    targetText.raycastTarget = false;
                    targetText.fontSize = sourceText.fontSize;
                    targetText.enableAutoSizing = sourceText.enableAutoSizing;
                    targetText.fontSizeMin = sourceText.fontSizeMin;
                    targetText.fontSizeMax = sourceText.fontSizeMax;
                    targetText.alignment = sourceText.alignment;
                    targetText.fontStyle = sourceText.fontStyle;
                    targetText.margin = sourceText.margin;
                    targetText.characterSpacing = sourceText.characterSpacing;
                    targetText.wordSpacing = sourceText.wordSpacing;
                    targetText.lineSpacing = sourceText.lineSpacing;
                    targetText.paragraphSpacing = sourceText.paragraphSpacing;
                    targetText.textWrappingMode = sourceText.textWrappingMode;
                    targetText.overflowMode = sourceText.overflowMode;
                    targetText.richText = sourceText.richText;
                    targetText.parseCtrlCharacters = sourceText.parseCtrlCharacters;
                }
                var mask = source.GetComponent<RectMask2D>();
                if (mask)
                {
                    var copy = go.AddComponent<RectMask2D>();
                    copy.padding = mask.padding;
                    copy.softness = mask.softness;
                }
                // TMP maintains its own glyph submeshes; those are never mirrored as objects.
                if (!sourceText)
                    foreach (Transform child in source)
                        if (child is RectTransform rect) children.Add(new VisualNode(rect, target));
            }

            public void Capture()
            {
                if (!source || !target) return;
                bool active = source.gameObject.activeSelf;
                if (target.gameObject.activeSelf != active) target.gameObject.SetActive(active);
                if (!active) return;
                CopyRect(source, target);
                if (sourceImage && targetImage)
                {
                    targetImage.enabled = sourceImage.enabled;
                    targetImage.sprite = sourceImage.overrideSprite;
                    targetImage.type = sourceImage.type;
                    targetImage.preserveAspect = sourceImage.preserveAspect;
                    targetImage.fillCenter = sourceImage.fillCenter;
                    targetImage.fillMethod = sourceImage.fillMethod;
                    targetImage.fillAmount = sourceImage.fillAmount;
                    targetImage.fillOrigin = sourceImage.fillOrigin;
                    targetImage.fillClockwise = sourceImage.fillClockwise;
                    targetImage.pixelsPerUnitMultiplier = sourceImage.pixelsPerUnitMultiplier;
                    targetImage.material = sourceImage.material;
                    targetImage.color = sourceImage.color * sourceImage.canvasRenderer.GetColor();
                }
                if (sourceText && targetText)
                {
                    targetText.enabled = sourceText.enabled;
                    if (targetText.font != sourceText.font) targetText.font = sourceText.font;
                    if (sourceText.fontSharedMaterial && targetText.fontSharedMaterial != sourceText.fontSharedMaterial)
                        targetText.fontSharedMaterial = sourceText.fontSharedMaterial;
                    targetText.color = sourceText.color;
                    targetText.text = sourceText.text;
                    targetText.fontSize = sourceText.fontSize;
                }
                foreach (VisualNode child in children) child.Capture();
            }
        }
    }
}
