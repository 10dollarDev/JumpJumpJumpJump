using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace JJJJ.ChapterA.StageA04
{
    public sealed class ConveyorStagePreview : MonoBehaviour
    {
        private sealed class Press { internal int Slot; internal bool Held = true; }
        private struct Drop { internal Stomp Hit; internal Parcel Parcel; internal int Born; }

        private static readonly Color[] SlotColors = {
            new Color32(173,56,55,255), new Color32(44,92,154,255),
            new Color32(145,104,31,255), new Color32(50,111,83,255)
        };
        private static readonly Color[] ParcelColors = {
            new Color32(217,157,94,255), new Color32(148,185,201,255), new Color32(197,150,195,255), new Color32(155,65,59,255)
        };

        private readonly Queue<Press> pending = new Queue<Press>();
        private readonly Press[] held = new Press[5];
        private readonly List<Drop> drops = new List<Drop>();
        private Press active;
        private ConveyorStage stage;
        private IReadOnlyList<GuideJump>[] guides;
        private int players = 4, startWave, seed, guideIndex, guideWave = -1;
        private double accumulator;
        private bool replay;
        private int recoveryRoute;
        private string lastGuide = "";
        private int lastGuideTick = -120, lastFaultTick = -120;
        private const float Floor = 433, LowerBelt = 531;

        private void Awake() => Restart(false, true);

        private void Restart(bool watch, bool reshuffle)
        {
            if (reshuffle) seed = Guid.NewGuid().GetHashCode();
            stage = new ConveyorStage(players, startWave, seed);
            stage.ParcelStomped += hit => drops.Add(new Drop {
                Hit = hit, Parcel = stage.GetParcel(hit.Index), Born = stage.ElapsedTicks
            });
            guides = new IReadOnlyList<GuideJump>[ConveyorStage.WaveCount];
            if (watch)
                for (int i = 0; i < guides.Length; i++)
                    guides[i] = stage.Guide(i, i == 2 && recoveryRoute == 1);
            stage.ParcelRejected += _ => lastFaultTick = stage.ElapsedTicks;
            lastFaultTick = -120;
            accumulator = 0;
            replay = watch;
            guideIndex = 0;
            guideWave = -1;
            lastGuideTick = -120;
            drops.Clear();
            ClearInput();
        }

        private void Update()
        {
            PollKeyboard();
            if (stage.Failed || stage.Cleared) return;
            accumulator += Math.Min(.05, Time.unscaledDeltaTime);
            while (accumulator >= ConveyorStage.TickSeconds && !stage.Failed && !stage.Cleared)
            {
                if (replay) ReplayTick();
                else ManualTick();
                accumulator -= ConveyorStage.TickSeconds;
            }
            drops.RemoveAll(drop => stage.ElapsedTicks - drop.Born > 1080);
        }

        private void ManualTick()
        {
            if (active == null || !active.Held) stage.ReleaseJumpHold();
            Press press = pending.Count == 0 ? null : pending.Dequeue();
            int slot = press?.Slot ?? -1;
            if (slot == 4)
            {
                slot = 0;
                while (slot < stage.Players && stage.GetRights(slot) == 0) slot++;
            }
            if (stage.Advance(slot, press != null && press.Held ? ConveyorStage.MaxHold : 1)) active = press;
        }

        private void ReplayTick()
        {
            if (guideWave != stage.Wave) { guideWave = stage.Wave; guideIndex = 0; }
            var route = guides[guideWave];
            if (guideIndex < route.Count && route[guideIndex].Frame == stage.Frame)
            {
                GuideJump jump = route[guideIndex++];
                if (guideWave == 2 && recoveryRoute == 2 && guideIndex == 3)
                {
                    stage.Advance();
                    return;
                }
                if (stage.Advance(jump.Slot, jump.Hold))
                {
                    string hold = jump.Hold < 8 ? "tap" : jump.Hold < 17 ? "medium hold" : "long hold";
                    lastGuide = "P" + (jump.Slot + 1) + "  " + hold;
                    lastGuideTick = stage.ElapsedTicks;
                }
            }
            else stage.Advance();
        }

        private void QueueKey(int slot, bool down, bool up)
        {
            if (down && held[slot] == null && !replay && !stage.Failed && !stage.Cleared)
            {
                held[slot] = new Press { Slot = slot };
                pending.Enqueue(held[slot]);
            }
            if (up && held[slot] != null)
            {
                held[slot].Held = false;
                held[slot] = null;
            }
        }

        private void OnApplicationFocus(bool focus) { if (!focus) ClearInput(); }

        private void ClearInput()
        {
            Array.Clear(held, 0, held.Length);
            pending.Clear();
            active = null;
        }

        private void PollKeyboard()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            var keys = new[] { keyboard.digit1Key, keyboard.digit2Key, keyboard.digit3Key,
                keyboard.digit4Key, keyboard.spaceKey };
            for (int i = 0; i < keys.Length; i++)
                QueueKey(i, keys[i].wasPressedThisFrame, keys[i].wasReleasedThisFrame);
            if (keyboard.rKey.wasPressedThisFrame) Restart(false, true);
#elif ENABLE_LEGACY_INPUT_MANAGER
            for (int i = 0; i < 5; i++)
            {
                KeyCode key = i == 4 ? KeyCode.Space : (KeyCode)((int)KeyCode.Alpha1 + i);
                QueueKey(i, Input.GetKeyDown(key), Input.GetKeyUp(key));
            }
            if (Input.GetKeyDown(KeyCode.R)) Restart(false, true);
#endif
        }

        private void OnGUI()
        {
            if (stage == null) return;
            Matrix4x4 old = GUI.matrix;
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 660f);
            GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1280 * scale) / 2,
                (Screen.height - 660 * scale) / 2, 0), Quaternion.identity, Vector3.one * scale);
            DrawStage();
            DrawControls();
            GUI.matrix = old;
        }

        private void DrawStage()
        {
            Fill(0, 0, 1280, 660, new Color32(241,226,193,255));
            Fill(0, Floor, 1280, 32, new Color32(75,103,93,255));
            Fill(0, LowerBelt, 1280, 28, new Color32(75,103,93,255));
            bool shelf = false;
            for (int i = 0; i < stage.ParcelCount; i++) shelf |= stage.GetParcel(i).Base > 0;
            if (shelf) Fill(200, Floor - 140, 1080, 6, new Color32(116,139,117,255));
            Fill((float)ConveyorStage.ExitLine, Floor - 98, 3, 98, new Color32(167,67,57,255));

            for (int i = 0; i < stage.ParcelCount; i++)
            {
                if (stage.GetResult(i) == ParcelResult.Stomped ||
                    stage.GetResult(i) == ParcelResult.Rejected) continue;
                Parcel parcel = stage.GetParcel(i);
                DrawParcel((float)stage.ParcelX(i), Floor - (float)parcel.Base,
                    (float)(parcel.Top - parcel.Base), parcel, stage.GetColor(i));
            }
            foreach (Drop drop in drops)
            {
                float time = (float)((stage.ElapsedTicks - drop.Born) * ConveyorStage.TickSeconds);
                float t = Mathf.Clamp01(time / .36f);
                float x = (float)drop.Hit.X + Mathf.Max(0, time - .36f) * 157;
                float start = Floor - (float)drop.Parcel.Base;
                float h = (float)(drop.Parcel.Top - drop.Parcel.Base);
                DrawParcel(x, Mathf.Lerp(start, LowerBelt, t * t), Mathf.Lerp(h, Mathf.Min(64, h), t),
                    drop.Parcel, drop.Hit.Color);
            }

            if (stage.BadgeVisible) Fill((float)stage.BadgeX - 24, Floor - 44, 48, 44, new Color32(35,109,88,255));
            float runnerX = (float)stage.X, runnerY = Floor - (float)stage.Y;
            Fill(runnerX - 23, runnerY - 50, 46, 50, new Color32(243,192,67,255));
            Fill(runnerX + 11, runnerY - 40, 4, 4, new Color32(66,47,33,255));
            Fill(runnerX + 23, runnerY - 28, 7, 6, new Color32(189,110,48,255));
        }

        private void DrawControls()
        {
            Fill(0, 0, 1280, 53, new Color32(41,62,58,255));
            GUI.Label(new Rect(14, 13, 350, 28),
                "Wave " + (stage.Wave + 1) + "/" + ConveyorStage.WaveCount +
                "   " + (stage.RemainingTicks * ConveyorStage.TickSeconds).ToString("0.0") +
                " s   Sorted " + stage.Score + "   Faults " + stage.Faults);
            for (int i = 0; i < stage.Players; i++)
            {
                Fill(365 + i * 70, 10, 64, 30, SlotColors[i]);
                GUI.Label(new Rect(372 + i * 70, 14, 60, 24), "P" + (i + 1) + "  " + stage.GetRights(i));
            }
            string status = stage.Failed ? (stage.RemainingTicks == 0 ? "Time elapsed" : "Exit line crossed") : stage.Cleared ? "Run complete" :
                stage.ElapsedTicks - lastFaultTick < 90 ? "Restricted parcel sent: pushed back" :
                stage.BadgeTaken ? "Team refilled" : stage.Pushing ? "Being pushed" :
                replay && stage.ElapsedTicks - lastGuideTick < 45 ? lastGuide : "";
            GUI.Label(new Rect(675, 13, 550, 28), status);

            Fill(0, 565, 1280, 95, new Color32(41,62,58,255));
            GUI.Label(new Rect(14, 568, 1230, 22),
                "1-4 jump / hold for height   Space: available slot   R: restart     Brown: Standard   Blue v: Cushioned   Purple ^: Elastic   Red X: Restricted");
            if (GUI.Button(new Rect(14, 595, 110, 30), "Play / reroll")) Restart(false, true);
            if (GUI.Button(new Rect(132, 595, 108, 30), "Watch guide")) Restart(true, false);
            if (GUI.Button(new Rect(248, 595, 110, 30), "Players: " + players))
            {
                players = players == 4 ? 2 : players + 1;
                Restart(false, true);
            }
            for (int i = 0; i < ConveyorStage.WaveCount; i++)
            {
                if (GUI.Button(new Rect(368 + i * 49, 595, 45, 30), "W" + (i + 1)))
                {
                    startWave = i;
                    Restart(replay, false);
                }
            }
            if (GUI.Button(new Rect(628, 595, 220, 30), recoveryRoute == 0 ? "W3: take recovery" : recoveryRoute == 1 ? "W3: skip recovery" : "W3: miss follow-up"))
            {
                recoveryRoute = (recoveryRoute + 1) % 3;
                if (replay) Restart(true, false);
            }

        }

        private static void DrawParcel(float x, float bottom, float h, Parcel parcel, int color)
        {
            float w = (float)parcel.Width;
            if (x + w / 2 < 0 || x - w / 2 > 1280) return;
            Fill(x - w / 2, bottom - h, w, h, ParcelColors[(int)parcel.Kind]);
            if (color >= 0) Fill(x - 12, bottom - h / 2 - 8, 24, 16, SlotColors[color]);
            if (parcel.Kind != ParcelKind.Standard)
                GUI.Label(new Rect(x + w / 2 - 18, bottom - h, 16, 18),
                    parcel.Kind == ParcelKind.Restricted ? "X" : parcel.Kind == ParcelKind.Cushioned ? "v" : "^");
        }

        private static void Fill(float x, float y, float w, float h, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
