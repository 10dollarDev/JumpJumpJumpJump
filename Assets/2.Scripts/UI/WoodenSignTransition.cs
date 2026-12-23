using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace JumpJumpJumpJump.UI
{
    // The room controller switches panels immediately. Fade only the artwork on the wood.
    internal sealed class WoodenSignTransition : IDisposable
    {
        private const float FadeOut = 0.09f;
        private const float FadeIn = 0.13f;
        private readonly Sign entry, lobby, settings;
        private Sign current, departing;
        private float startedAt;
        private bool transitioning, fadingSnapshot;

        public WoodenSignTransition(GameObject entryPanel, RectTransform entryCard,
            GameObject lobbyPanel, RectTransform lobbyCard, GameObject settingsPanel, RectTransform settingsCard)
        {
            entry = new Sign(entryPanel, entryCard);
            lobby = new Sign(lobbyPanel, lobbyCard);
            settings = new Sign(settingsPanel, settingsCard, false);
        }

        public bool EnteringLobby => current == lobby && transitioning;

        public void Tick(float now)
        {
            Sign desired = settings.IsActive ? settings : lobby.IsActive ? lobby : entry.IsActive ? entry : null;
            if (desired != current)
            {
                departing?.HideSnapshot();
                departing = desired != null && current != null && current.HasSnapshot ? current : null;
                transitioning = desired != null && current != null;
                fadingSnapshot = departing != null;
                current?.RestoreLive();
                current = desired;
                startedAt = now;
                departing?.ShowSnapshot();
            }

            if (!transitioning) return;
            float elapsed = now - startedAt;
            float outTime = fadingSnapshot ? FadeOut : 0f;
            if (elapsed < outTime)
            {
                departing.FadeSnapshot(Mathf.SmoothStep(1f, 0f, elapsed / FadeOut));
                current.FadeLive(0f);
                return;
            }

            departing?.HideSnapshot();
            departing = null;
            if (elapsed < outTime + FadeIn)
            {
                current.FadeLive(Mathf.SmoothStep(0f, 1f, (elapsed - outTime) / FadeIn));
                return;
            }
            current.RestoreLive();
            transitioning = false;
        }

        public void Capture()
        {
            if (departing == null) current?.Capture();
        }

        public void Reset()
        {
            entry.RestoreLive();
            lobby.RestoreLive();
            settings.RestoreLive();
            entry.HideSnapshot();
            lobby.HideSnapshot();
            settings.HideSnapshot();
            current = departing = null;
            transitioning = false;
        }

        public void Dispose()
        {
            Reset();
            entry.Dispose();
            lobby.Dispose();
            settings.Dispose();
        }

        private sealed class Sign : IDisposable
        {
            private readonly GameObject panel;
            private readonly RectTransform card, snapshotRoot;
            private readonly CanvasGroup snapshotGroup;
            private readonly List<VisualNode> nodes = new List<VisualNode>();
            private readonly List<(CanvasGroup group, float alpha, bool interactable, bool raycasts)> content = new List<(CanvasGroup, float, bool, bool)>();
            private float opacity = 1f, capturedOpacity;
            public bool HasSnapshot { get; private set; }
            public bool IsActive => panel && panel.activeInHierarchy;

            public Sign(GameObject panel, RectTransform card, bool captureSnapshot = true)
            {
                this.panel = panel;
                this.card = card;
                if (!panel || !card || !panel.transform.parent) return;

                if (captureSnapshot)
                {
                    var root = new GameObject(panel.name + " (content only)", typeof(RectTransform), typeof(CanvasGroup));
                    root.layer = panel.layer;
                    root.SetActive(false);
                    snapshotRoot = (RectTransform)root.transform;
                    snapshotRoot.SetParent(panel.transform.parent, false);
                    snapshotRoot.SetSiblingIndex(panel.transform.GetSiblingIndex() + 1);
                    snapshotGroup = root.GetComponent<CanvasGroup>();
                    snapshotGroup.interactable = false;
                    snapshotGroup.blocksRaycasts = false;
                }

                // Card and post stay opaque. Only their foreground controls participate.
                foreach (Transform child in card)
                {
                    if (!(child is RectTransform rect)) continue;
                    var group = rect.GetComponent<CanvasGroup>();
                    if (!group) group = rect.gameObject.AddComponent<CanvasGroup>();
                    content.Add((group, group.alpha, group.interactable, group.blocksRaycasts));
                    if (captureSnapshot) nodes.Add(new VisualNode(rect, snapshotRoot));
                }
            }

            public void FadeLive(float alpha)
            {
                opacity = alpha;
                foreach (var item in content)
                {
                    if (!item.group) continue;
                    item.group.alpha = item.alpha * alpha;
                    item.group.interactable = false;
                    item.group.blocksRaycasts = false;
                }
            }

            public void Capture()
            {
                if (!IsActive || !snapshotRoot || !card) return;
                CopyRect(card, snapshotRoot);
                foreach (VisualNode node in nodes) node.Capture();
                capturedOpacity = opacity;
                HasSnapshot = true;
            }

            public void ShowSnapshot()
            {
                // Keep the departing foreground above the newly active sign during its fade.
                snapshotRoot.SetAsLastSibling();
                snapshotGroup.alpha = capturedOpacity;
                snapshotRoot.gameObject.SetActive(true);
            }

            public void FadeSnapshot(float alpha) => snapshotGroup.alpha = capturedOpacity * alpha;

            public void HideSnapshot()
            {
                if (snapshotRoot) snapshotRoot.gameObject.SetActive(false);
                HasSnapshot = false;
            }

            public void RestoreLive()
            {
                opacity = 1f;
                foreach (var item in content)
                {
                    if (!item.group) continue;
                    item.group.alpha = item.alpha;
                    item.group.interactable = item.interactable;
                    item.group.blocksRaycasts = item.raycasts;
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
