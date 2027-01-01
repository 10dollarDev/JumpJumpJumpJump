using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Mode = JumpJumpJumpJump.ChapterD.LabBrainTestStage.Mode;
using Frame = JumpJumpJumpJump.ChapterD.LabBrainTestStage.Frame;

namespace JumpJumpJumpJump.ChapterD
{
    public sealed class LabBrainTestHud : MonoBehaviour
    {
        [Serializable]
        private struct PlayerCard
        {
            public GameObject Root;
            public Image ColorChip;
            public TMP_Text Name, Hint;
        }

        [SerializeField] private LabBrainTestStage stage;
        [SerializeField] private TMP_Text status, instructions, progress, clock, word, notice;
        [SerializeField] private TMP_Text briefingTitle, briefingCopy, hostPrompt;
        [SerializeField] private RectTransform briefingPanel, timerPanel, readout, error;
        [SerializeField] private Image[] errorStrokes;
        [SerializeField] private Image timer, sample;
        [SerializeField] private Image[] tiles;
        [SerializeField] private Image firstTileOutline;
        [SerializeField] private RectTransform queue, memory;
        [SerializeField] private PlayerCard[] cards;
        [SerializeField] private TMP_FontAsset nameFont;

        private static readonly string[] Titles = { "Color Order", "Color Memory", "Word Ink" };
        private static readonly string[] Rules = {
            "The player matching the leftmost color presses Space.",
            "Watch the colors, then repeat them in order.",
            "Press for the ink color of the word."
        };
        private static readonly string[] Briefings = {
            "If your color matches the leftmost tile, press Space.\nEnter 30 colors in 40 seconds.",
            "Watch 10 colors flash. Wait for INPUT,\nthen use Space to repeat the colors in order.",
            "If Blue is written in red, the red player presses Space.\nMatch the ink 20 times in 30 seconds."
        };
        private static readonly Color32 Accent = new(111, 244, 237, 255);
        private static readonly Color32 Urgent = new(255, 124, 134, 255);

        private Frame previous;
        private bool shown;
        private int rosterSize = -1, localSlot = -2;
        private double rosterAt;
        private float slide;
        private Vector2 queueRest;
        private TMP_FontAsset systemNameFont;

        private void Awake()
        {
            queueRest = queue.anchoredPosition;
            for (int i = 0; i < cards.Length; i++)
            {
                cards[i].ColorChip.color = LabBrainTestStage.Colors[i];
                cards[i].Name.richText = false;
                cards[i].Name.overflowMode = TextOverflowModes.Ellipsis;
            }
        }

        private void LateUpdate()
        {
            if (!stage) return;
            Frame view = stage.View;
            if (!shown || !view.Equals(previous)) Render(view);
            string header = stage.Status;
            TMP_Text phaseText = view.Status == Mode.Waiting ? notice : status;
            if (phaseText.text != header) phaseText.text = header;
            if (view.Status == Mode.Briefing)
            {
                string prompt = view.Paused ? "Waiting for players..." : stage.CanStartRound
                    ? "Host, press Space to start." : "Waiting for the host to press Space.";
                if (hostPrompt.text != prompt) hostPrompt.text = prompt;
            }
            DrawTimer(view);
            UpdateRoster(stage.Clock);

            if (slide > 0f && !view.Paused)
            {
                slide = Mathf.MoveTowards(slide, 0f, Time.deltaTime * 900f);
                queue.anchoredPosition = queueRest + Vector2.right * slide;
            }
            previous = view;
            shown = true;
        }

        private void Render(Frame view)
        {
            int selected = view.Round - 1;
            bool waiting = view.Status == Mode.Waiting;
            bool briefing = view.Status == Mode.Briefing;
            bool cleared = view.Status == Mode.Cleared;
            bool passed = view.Status == Mode.Passed;
            status.gameObject.SetActive(!waiting);
            briefingPanel.gameObject.SetActive(briefing);
            if (briefing)
            {
                briefingTitle.text = Titles[selected];
                briefingCopy.text = Briefings[selected];
            }
            bool activeRound = !waiting && !briefing && !passed && !cleared;
            readout.gameObject.SetActive(activeRound);
            if (activeRound)
            {
                instructions.text = Rules[selected];
                progress.text = $"{view.Progress} / {LabBrainTestStage.RoundRun.Length(view.Round)}";
            }

            bool showQueue = activeRound && view.Round == 1;
            bool showMemory = activeRound && view.Round == 2;
            bool showWord = activeRound && view.Round == 3;
            queue.gameObject.SetActive(showQueue);
            memory.gameObject.SetActive(showMemory);
            word.gameObject.SetActive(showWord);
            notice.gameObject.SetActive(waiting || cleared || passed);
            if (cleared || passed) notice.text = cleared ? "All tests passed" : "Test passed";

            if (showQueue)
            {
                if (!shown || view.Attempt != previous.Attempt || view.Status == Mode.Retry)
                {
                    slide = 0f;
                    queue.anchoredPosition = queueRest;
                }
                else if (view.Progress > previous.Progress && !view.Paused)
                {
                    slide = 134f;
                    queue.anchoredPosition = queueRest + Vector2.right * slide;
                }

                for (int i = 0; i < tiles.Length; i++)
                {
                    bool active = i < view.QueueCount;
                    tiles[i].gameObject.SetActive(active);
                    if (!active) continue;
                    Color color = LabBrainTestStage.Colors[view.QueueColor(i)];
                    color.a = i == 0 ? 1f : .77f;
                    tiles[i].color = color;
                }
                firstTileOutline.gameObject.SetActive(view.QueueCount > 0);
            }

            if (showMemory)
            {
                bool hasCue = view.Cue < LabBrainTestStage.Colors.Length;
                sample.gameObject.SetActive(hasCue);
                if (hasCue) sample.color = LabBrainTestStage.Colors[view.Cue];
            }
            if (showWord)
            {
                word.text = LabBrainTestStage.ColorNames[view.Word];
                word.color = LabBrainTestStage.Colors[view.Cue];
            }

            bool wrong = view.Status == Mode.Retry && view.ErrorSlot < LabBrainTestStage.Colors.Length;
            error.gameObject.SetActive(wrong);
            if (wrong)
            {
                foreach (Image stroke in errorStrokes) stroke.color = LabBrainTestStage.Colors[view.ErrorSlot];
                error.anchoredPosition = Vector2.right * (showQueue ? -402f : 0f);
            }
        }

        private void DrawTimer(Frame view)
        {
            bool retry = view.Status == Mode.Retry;
            bool timedInput = view.Status == Mode.Input && view.EndsAt > 0d;
            timerPanel.gameObject.SetActive(retry || timedInput);
            double left = retry || timedInput ? Math.Max(0d, view.EndsAt - (view.Paused ? view.PausedAt : stage.Clock)) : 0d;
            string label = retry ? $"{left:0.0}" : $"{Math.Ceiling(left):00}";
            if (label != clock.text) clock.text = label;
            Vector2 edge = timer.rectTransform.anchorMax;
            edge.x = Mathf.Clamp01((float)(left / (retry ? 2d : view.Round == 1 ? 40d : 30d)));
            timer.rectTransform.anchorMax = edge;
            clock.color = timer.color = retry || left <= 5d ? Urgent : Accent;
        }

        private void UpdateRoster(double now)
        {
            int count = stage.PlayerCount;
            int local = stage.LocalSlot;
            if (rosterSize == count && localSlot == local && now < rosterAt) return;
            rosterSize = count;
            localSlot = local;
            rosterAt = now + .25d;
            for (int i = 0; i < cards.Length; i++)
            {
                PlayerCard card = cards[i];
                bool active = i < count;
                card.Root.SetActive(active);
                if (!active) continue;
                string name = stage.PlayerName(i);
                if (card.Name.text != name)
                {
                    card.Name.font = FontFor(name);
                    card.Name.text = name;
                }
                string color = LabBrainTestStage.ColorNames[i].ToUpperInvariant();
                card.Hint.text = i == local ? $"{color} · SPACE" : i == stage.ExtraSlot ? $"{color} · F" : color;
            }
        }

        private TMP_FontAsset FontFor(string value)
        {
            if (nameFont.HasCharacters(value)) return nameFont;
            if (!systemNameFont)
            {
                string[] installed = Font.GetOSInstalledFontNames();
                foreach (string family in new[] { "Malgun Gothic", "Noto Sans CJK KR", "Apple SD Gothic Neo" })
                {
                    if (Array.IndexOf(installed, family) < 0) continue;
                    systemNameFont = TMP_FontAsset.CreateFontAsset(family, "Regular", 52);
                    if (systemNameFont) break;
                }
            }
            return systemNameFont ? systemNameFont : nameFont;
        }

        private void OnDestroy()
        {
            if (systemNameFont) Destroy(systemNameFont);
        }
    }
}
