using System;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static JumpJumpJumpJump.ChapterD.D2BlockRun;

namespace JumpJumpJumpJump.ChapterD
{
    public sealed class D2BlockStage : MonoBehaviour
    {
        [SerializeField, Range(2, 4)] private int localPlayers = 4;
        [SerializeField, Min(1)] private int targetLines = 10;
        [SerializeField, Min(1)] private int fourPlayerTarget = 8;
        [SerializeField, Min(.05f)] private float stepSeconds = .929f;
        [SerializeField, Min(1)] private float dropSeconds = 8;
        [SerializeField] private D2BlockArt art;
        [SerializeField] private TMP_Text score, timer, controls, status;
        [SerializeField] private TMP_Text[] labels;
        [SerializeField] private Image chick, overalls;
        [SerializeField] private Sprite jumpBody, jumpOutfit;
        [SerializeField] private D2ForemanArt foreman;
        private static readonly Key[] Keys = { Key.A, Key.S, Key.K, Key.L };
        private static readonly string[] LocalNames = { "1P   A", "2P   S", "3P   K", "4P   L" };
        private static readonly string[] Names = { "1P", "2P", "3P", "4P" };
        private static readonly string[] Auto = { "AUTO  1P", "AUTO  2P", "AUTO  3P", "AUTO  4P" };
        private static readonly string[] Bindings = { "1P   SPACE", "2P   SPACE", "3P   SPACE", "4P   SPACE" };
        private readonly System.Random random = new();
        private bool online;
        private int lastLines = -1, lastTick = -1;
        internal int LocalSlot = -1;
        internal D2BlockRun Run;
        internal float Leap { get; private set; }
        private void Start()
        {
            online = NetworkManager.Singleton && NetworkManager.Singleton.IsListening;
            if (!online) Restart(localPlayers);
        }

        private D2BlockRun CreateRun(int players, System.Random rng) =>
            new(players, players == 4 ? fourPlayerTarget : targetLines,
                Math.Round(stepSeconds, 3), Math.Round(dropSeconds, 3), rng);

        internal D2BlockRun CreatePreview() => CreateRun(localPlayers, new System.Random(13));
        internal void Restart(int players) => Run = CreateRun(players, random);

        private void Update()
        {
            if (online) return;
            var kb = Keyboard.current;
            if ((kb != null && kb.rKey.wasPressedThisFrame) ||
                (Run.State == Phase.Lost && Run.Elapsed >= 1.45) ||
                (Run.State == Phase.Won && kb != null && kb.spaceKey.wasPressedThisFrame))
            {
                Restart(localPlayers);
                return;
            }
            int slot = -1;
            if (kb != null && Run.State == Phase.Aim)
            {
                for (int i = 0; i < Run.Players; i++)
                    if (Run.Hand[i] != 0 && kb[Keys[i]].wasPressedThisFrame) { slot = i; break; }
                if (slot < 0 && kb.spaceKey.wasPressedThisFrame)
                    slot = Array.FindIndex(Run.Hand, item => item != 0);
            }
            Run.Advance(Run.Elapsed + Time.deltaTime, slot);
        }

        private void LateUpdate()
        {
            var r = Run;
            if (r == null) return;
            if (lastLines != r.Lines)
            {
                lastLines = r.Lines;
                score.SetText("{0} / {1}", r.Lines, r.Goal);
            }
            int tick = r.State == Phase.Aim ? (int)Math.Ceiling(r.Remaining * 10 - .00001) : -1;
            if (tick != lastTick)
            {
                lastTick = tick;
                timer.text = tick < 0 ? "--" : (tick / 10f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s";
            }
            timer.color = r.Urgent ? new Color32(184, 46, 31, 255) : new Color32(57, 46, 38, 255);
            controls.text = !online ? "SPACE" :
                LocalSlot >= 0 && LocalSlot < r.Players ? Bindings[LocalSlot] : "...";
            for (int i = 0; i < labels.Length; i++)
                labels[i].text = i >= r.Players ? "" : online ? Names[i] : LocalNames[i];
            status.text = r.State switch
            {
                Phase.Won => "CLEAR!",
                Phase.Lost => "OH NO!",
                Phase.Clear => "NICE!",
                Phase.Fall => r.Automatic ? Auto[r.Owner] : "DROP!",
                Phase.Aim when r.Automatic && r.Elapsed < .8 => Auto[r.Owner],
                Phase.Aim when r.Urgent => "HURRY!",
                _ => r.High ? "WATCH OUT!" : "READY"
            };

            float t = (float)r.Elapsed;
            Leap = r.State switch
            {
                Phase.Fall => Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / (float)r.FallDuration)),
                Phase.Clear => Mathf.Abs(Mathf.Sin(t * 18)) * .72f,
                Phase.Won => 1f,
                _ => 0
            };
            float press = r.State == Phase.Fall ? Leap : 0;
            chick.rectTransform.anchoredPosition = new Vector2(390 + 110 * press, -228 + 52 * Leap) * 1.5f;
            chick.overrideSprite = Leap > .1f ? jumpBody : null;
            overalls.overrideSprite = Leap > .1f ? jumpOutfit : null;
            foreman.SetVerticesDirty();
            art.SetVerticesDirty();
        }
    }
}
