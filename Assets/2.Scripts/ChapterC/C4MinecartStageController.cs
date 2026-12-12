using System;
using System.Collections.Generic;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using UnityEngine;
using static JumpJumpJumpJump.ChapterC.C4MinecartRun;

namespace JumpJumpJumpJump.ChapterC
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(JumpPermissionManager))]
    public sealed class C4MinecartStageController : NetworkBehaviour, IStageJumpInput
    {
        [SerializeField] private Camera stageCamera;
        [SerializeField] private Transform cart, wave, wake, shaftLava, shaftBoulder, overheadRock;
        [SerializeField] private SpriteRenderer boardSignal, relayRailSignal, relaySparks, speedTrail;
        [SerializeField] private Transform[] boulders = Array.Empty<Transform>();
        [SerializeField] private SpriteRenderer[] rockWarnings = Array.Empty<SpriteRenderer>();
        [SerializeField] private Transform[] breakawayTrestles = Array.Empty<Transform>();
        [SerializeField] private SpriteRenderer[] vents = Array.Empty<SpriteRenderer>();
        [SerializeField] private SpriteRenderer[] ventWarning = Array.Empty<SpriteRenderer>();
        [SerializeField] private Transform[] jumpRefills = Array.Empty<Transform>();
        [SerializeField] private Sprite[] chickRun = Array.Empty<Sprite>();
        [SerializeField] private Sprite chickJump;
        [SerializeField] private AudioClip stoneImpact, relayChime;

        private struct View : INetworkSerializable, IEquatable<View>
        {
            internal float X, Y, Speed, Slope, Wave, RelayX;
            internal int Tick, Board, ShaftRock, RockA, RockB, RockC, VentA, VentB, Presses, RelayLand, RelayJump;
            internal byte Direction, Floor, Recovered, Failed, Shelf, RelayPlayer;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref X);
                serializer.SerializeValue(ref Y);
                serializer.SerializeValue(ref Speed);
                serializer.SerializeValue(ref Slope);
                serializer.SerializeValue(ref Wave);
                serializer.SerializeValue(ref RelayX);
                serializer.SerializeValue(ref Tick);
                serializer.SerializeValue(ref Board);
                serializer.SerializeValue(ref ShaftRock);
                serializer.SerializeValue(ref RockA);
                serializer.SerializeValue(ref RockB);
                serializer.SerializeValue(ref RockC);
                serializer.SerializeValue(ref VentA);
                serializer.SerializeValue(ref VentB);
                serializer.SerializeValue(ref Presses);
                serializer.SerializeValue(ref RelayLand);
                serializer.SerializeValue(ref RelayJump);
                serializer.SerializeValue(ref Direction);
                serializer.SerializeValue(ref Floor);
                serializer.SerializeValue(ref Recovered);
                serializer.SerializeValue(ref Failed);
                serializer.SerializeValue(ref Shelf);
                serializer.SerializeValue(ref RelayPlayer);
            }

            public bool Equals(View other) => Tick == other.Tick && X == other.X && Y == other.Y && Speed == other.Speed
                && Slope == other.Slope && Wave == other.Wave && Board == other.Board && ShaftRock == other.ShaftRock
                && RockA == other.RockA && RockB == other.RockB && RockC == other.RockC && VentA == other.VentA
                && VentB == other.VentB && Presses == other.Presses && Direction == other.Direction && Floor == other.Floor
                && Recovered == other.Recovered && Failed == other.Failed && Shelf == other.Shelf
                && RelayLand == other.RelayLand && RelayJump == other.RelayJump && RelayPlayer == other.RelayPlayer
                && RelayX == other.RelayX;
        }

        private readonly NetworkVariable<View> state = new();
        private View localState;
        private bool IsStageActive => character.IsLocalPlaytest || IsSpawned;
        private bool OwnsStage => character.IsLocalPlaytest || IsServer;
        private View CurrentState
        {
            get => character.IsLocalPlaytest ? localState : state.Value;
            set
            {
                if (character.IsLocalPlaytest) localState = value;
                else state.Value = value;
            }
        }
        private readonly Queue<(int Slot, bool Pressed)> inputs = new();
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private C4MinecartRun run;
        private SpriteRenderer chick;
        private Sprite chickIdle;
        private Vector3 chickOffset;
        private Vector3[] trestleOrigins, refillOrigins;
        private Vector2 renderedPosition;
        private int lastTick, lastFloor, lastRelay = -1;
        private float impact, cartTilt;
        private bool snap = true;
        private double carry;
        private AudioSource audioSource;
        private GUIStyle textStyle;
        private Font hudFont;
        private static readonly string[] SlotNames = { "빨강", "파랑", "노랑", "초록" };
        private static readonly Color BoardGold = new(1f, .78f, .32f);
        private static readonly Color RelayReady = new(.46f, .89f, 1f);

        bool IStageJumpInput.CanAcceptJump => run?.CanJump == true;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            if (transform.Find("Chick Art") is Transform art)
            {
                chick = art.GetComponent<SpriteRenderer>();
                chickOffset = art.localPosition;
                if (chick) chickIdle = chick.sprite;
            }
            trestleOrigins = Array.ConvertAll(breakawayTrestles, item => item ? item.position : Vector3.zero);
            refillOrigins = Array.ConvertAll(jumpRefills, item => item ? item.position : Vector3.zero);
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
        }

        private void Start()
        {
            if (character.IsLocalPlaytest) character.StageStateChanged += PhaseChanged;
        }

        public override void OnNetworkSpawn() => character.StageStateChanged += PhaseChanged;

        public override void OnNetworkDespawn()
        {
            character.StageStateChanged -= PhaseChanged;
            inputs.Clear();
            run = null;
        }

        void IStageJumpInput.QueueJumpInput(int slot, bool pressed) => inputs.Enqueue((slot, pressed));

        private void PhaseChanged()
        {
            if (character.Phase != SharedGamePhase.Playing)
            {
                inputs.Clear();
                carry = 0;
                run?.ClearInput();
            }
            if (character.Phase != SharedGamePhase.Loading) return;
            snap = true;
            lastTick = lastFloor = 0;
            lastRelay = -1;
            impact = cartTilt = 0;
            if (!OwnsStage) return;
            run = null;
            CurrentState = default;
        }

        private void FixedUpdate()
        {
            if (!IsStageActive || !OwnsStage || !character.IsStageGameplayRunning) return;
            if (run == null)
            {
                if (permissions.PlayerCount is < 2 or > 4) return;
                run = new C4MinecartRun(permissions.PlayerCount);
            }
            carry += Time.fixedDeltaTime;
            while (carry >= StepSeconds && run.Failed == Failure.None && !run.Cleared)
            {
                carry -= StepSeconds;
                while (inputs.Count != 0)
                {
                    var input = inputs.Dequeue();
                    run.Input(input.Slot, input.Pressed);
                }
                run.Step();
            }

            transform.position = new Vector3(run.X, run.Y + (run.Riding ? .84f : .4f), 0);
            permissions.PublishStageBalances(run.Stock(0), run.Stock(1), run.Stock(2), run.Stock(3));
            CurrentState = new View
            {
                X = run.X, Y = run.Y, Speed = run.Speed, Slope = run.Slope, Wave = run.WaveX,
                Tick = run.Tick, Board = run.BoardTick, ShaftRock = run.ShaftRock,
                RockA = run.RockA, RockB = run.RockB, RockC = run.RockC, VentA = run.VentA, VentB = run.VentB,
                Presses = run.Presses, Direction = (byte)(run.Direction < 0 ? 1 : 0), Floor = (byte)(run.Ground + 1),
                Recovered = (byte)run.Recovered, Failed = (byte)run.Failed, Shelf = (byte)run.ShelfReached,
                RelayLand = run.RelayLandingTick, RelayX = run.RelayLandingX, RelayJump = run.RelayJumpTick, RelayPlayer = (byte)(run.RelaySlot + 1)
            };
            if (run.Failed != Failure.None) character.TryFailStage();
            else if (run.Cleared) character.TryClearStage();
        }

        private void LateUpdate()
        {
            if (!IsStageActive) return;
            View view = CurrentState;
            bool ready = view.Tick > 0;
            bool riding = ready && view.Board >= 0;
            bool playing = character.Phase == SharedGamePhase.Playing;
            if (view.Tick < lastTick) snap = true;
            bool relayContact = riding && view.RelayLand >= 0 && view.RelayLand != lastRelay;
            if (relayContact && !snap && Age(view.Tick, view.RelayLand) < .25f)
            {
                impact = .1f;
                if (relayChime && audioSource) audioSource.PlayOneShot(relayChime, .68f);
                else PlayImpact(.42f);
            }
            else if (riding && !snap && ((lastFloor == 0 && view.Floor > 0) || (lastTick < view.Board && view.Tick >= view.Board)))
            {
                impact = .18f;
                PlayImpact(.33f);
            }
            if (view.Failed != 0 && playing == false && view.Tick != lastTick) PlayImpact(.54f);
            lastFloor = view.Floor;
            lastTick = view.Tick;
            lastRelay = riding ? view.RelayLand : -1;

            Vector2 target = ready ? new Vector2(view.X, view.Y) : new Vector2(StartX, StartY);
            float ease = 1 - Mathf.Exp(-26 * Time.unscaledDeltaTime);
            renderedPosition = snap || !ready ? target : Vector2.Lerp(renderedPosition, target, ease);
            float clock = view.Tick * StepSeconds;
            float targetTilt = riding ? Mathf.Atan(view.Slope) * Mathf.Rad2Deg * (view.Floor == 0 ? .28f : 1) : 0;
            cartTilt = snap ? targetTilt : Mathf.Lerp(cartTilt, targetTilt, ease);
            if (cart)
            {
                Vector2 cartFeet = riding ? renderedPosition : new Vector2(BoardingX + .44f, BoardingY);
                cart.SetPositionAndRotation(new Vector3(cartFeet.x, cartFeet.y + .49f), Quaternion.Euler(0, 0, cartTilt));
            }
            DrawChick(view, riding, playing, clock);
            DrawHazards(view, riding, ready, clock);
            DrawRouteSignals(view, riding, clock);
            MoveCamera(view, riding);
            impact = Mathf.MoveTowards(impact, 0, Time.unscaledDeltaTime * .86f);
            snap = false;
        }

        private void DrawChick(View view, bool riding, bool playing, float clock)
        {
            if (!chick) return;
            chick.transform.position = new Vector3(renderedPosition.x, renderedPosition.y + (riding ? .89f : .4f), 0) + chickOffset;
            chick.flipX = !riding && view.Direction != 0;
            chick.sprite = !riding && playing && view.Floor == 0 && chickJump ? chickJump
                : !riding && playing && chickRun.Length > 0 ? chickRun[Mathf.FloorToInt(clock * 9) % chickRun.Length] : chickIdle;
        }

        private void DrawHazards(View view, bool riding, bool ready, float clock)
        {
            SetVisible(wave, riding);
            SetVisible(wake, riding);
            if (riding && wave)
            {
                float surface = WaveSurface(view.Wave);
                wave.position = new Vector3(view.Wave - 1.35f, surface + 1.38f + Mathf.Sin(clock * 7f) * .09f, 0);
                if (wake) wake.position = new Vector3(view.Wave - 11.2f, surface - 1.05f, 0);
            }
            if (shaftLava)
            {
                float top = ShaftLavaAt(riding ? view.Board * StepSeconds : clock);
                float height = top - ShaftBottom;
                Vector3 scale = shaftLava.localScale;
                var sprite = shaftLava.GetComponent<SpriteRenderer>().sprite;
                shaftLava.localScale = new Vector3(scale.x, height / sprite.bounds.size.y, scale.z);
                shaftLava.position = new Vector3(ShaftCenter, top - height * .5f, 0);
            }

            bool shaftActive = ready && !riding && TryShaftRock(view.Tick, view.ShaftRock, out _);
            SetVisible(shaftBoulder, shaftActive);
            if (shaftActive && shaftBoulder && TryShaftRock(view.Tick, view.ShaftRock, out Vector2 fall))
                shaftBoulder.SetPositionAndRotation(fall, Quaternion.Euler(0, 0, -clock * 196f));
            DrawRock(0, FirstRock, view.Tick, riding ? view.RockA : -1, riding ? view.X : -100);
            DrawRock(1, SecondRock, view.Tick, riding ? view.RockB : -1, riding ? view.X : -100);
            DrawRock(2, LastRock, view.Tick, riding ? view.RockC : -1, riding ? view.X : -100);
            float overheadAge = ready && riding ? Age(view.Tick, view.RockA) : -1;
            SetVisible(overheadRock, overheadAge is >= 0 and < 1.45f);
            if (overheadRock && overheadRock.gameObject.activeSelf)
            {
                float arc = Mathf.Sin(Mathf.Clamp01(overheadAge / 1.45f) * Mathf.PI);
                overheadRock.SetPositionAndRotation(new Vector3(RoofLeft + overheadAge * 5.7f, RoofBottom + 1.23f + arc * 1.03f),
                    Quaternion.Euler(0, 0, -overheadAge * 285));
            }
            DrawVent(0, FirstVent, view.Tick, ready && riding ? view.VentA : -1);
            DrawVent(1, SecondVent, view.Tick, ready && riding ? view.VentB : -1);

            for (int i = 0; i < breakawayTrestles.Length; i++)
            {
                Transform fragment = breakawayTrestles[i];
                if (!fragment) continue;
                Vector3 origin = trestleOrigins[i];
                float fallDistance = riding ? Mathf.Max(0, view.Wave - origin.x + 1.7f) : 0;
                SetVisible(fragment, fallDistance < 6);
                fragment.SetPositionAndRotation(origin + Vector3.down * (.21f * fallDistance * fallDistance),
                    Quaternion.Euler(0, 0, -12 * fallDistance));
            }
            for (int i = 0; i < jumpRefills.Length; i++)
            {
                Transform refill = jumpRefills[i];
                if (!refill) continue;
                SetVisible(refill, view.Recovered <= i);
                refill.position = refillOrigins[i] + Vector3.up * (Mathf.Sin(clock * 4 + i) * .085f);
            }
        }

        private void DrawRock(int i, Trap trap, int tick, int at, float playerX)
        {
            float age = Age(tick, at);
            if (i < rockWarnings.Length && rockWarnings[i])
            {
                float fromRock = playerX - RockStart(trap);
                float light = fromRock >= -RockWarningLead && (at < 0 || age < RockDropSeconds + .24f)
                    ? (at < 0 ? .55f + .45f * Mathf.Sin(tick * .23f) : 1 - Mathf.Clamp01(age / (RockDropSeconds + .24f))) : 0;
                TintCue(rockWarnings[i], BoardGold, light);
            }
            if (i >= boulders.Length || !boulders[i]) return;
            Transform rock = boulders[i];
            bool active = TryRock(trap, tick, at, out Vector2 pose, out float roll);
            SetVisible(rock, active);
            if (active) rock.SetPositionAndRotation(pose, Quaternion.Euler(0, 0, 42 + roll * 248));
        }

        private void DrawRouteSignals(View view, bool riding, float clock)
        {
            float boarding = !riding ? (view.Shelf >= Shelves.Length - 2 ? .64f + Mathf.Sin(clock * 8) * .3f : .27f) : 0;
            TintCue(boardSignal, BoardGold, boarding);
            bool approach = riding && view.X >= Rails[RelayRail - 1][^1].x - 9f && view.RelayJump < 0;
            float contactAge = riding ? Age(view.Tick, view.RelayLand) : -1;
            float flash = contactAge is >= 0 and < .24f ? 1 - contactAge / .24f : 0;
            TintCue(relayRailSignal, RelayReady, Mathf.Max(flash, approach ? .6f : .22f));
            TintCue(relaySparks, RelayReady, flash);
            if (relaySparks && flash > 0)
                relaySparks.transform.position = new Vector3(view.RelayX, RailHeight(RelayRail, view.RelayX, out _) + .16f, 0);
            float trail = riding ? Mathf.InverseLerp(8.5f, 11.1f, view.Speed) * .53f : 0;
            TintCue(speedTrail, new Color(1, .72f, .5f), trail);
            if (speedTrail && trail > 0)
            {
                Vector3 at = new(renderedPosition.x - 2.06f, renderedPosition.y + .32f + Mathf.Sin(clock * 25f) * .07f, 0);
                speedTrail.transform.SetPositionAndRotation(at, Quaternion.Euler(0, 0, cartTilt * .42f));
            }
        }

        private static void TintCue(SpriteRenderer sprite, Color color, float alpha)
        {
            if (!sprite) return;
            sprite.enabled = alpha > .01f;
            if (!sprite.enabled) return;
            color.a = alpha;
            sprite.color = color;
        }

        private void DrawVent(int i, Trap trap, int tick, int at)
        {
            float height = Jet(trap, tick, at);
            float age = Age(tick, at);
            if (i < ventWarning.Length && ventWarning[i])
            {
                Color ember = new(1f,.47f,.12f);
                ventWarning[i].color = Color.Lerp(new Color(.46f,.16f,.13f), ember, age is >= 0 and < 1.7f ? .6f + .4f * Mathf.Sin(age * 22) : .15f);
            }
            if (i >= vents.Length || !vents[i]) return;
            var vent = vents[i];
            vent.enabled = height > .045f;
            if (!vent.enabled) return;
            Vector3 scale = vent.transform.localScale;
            vent.transform.localScale = new Vector3(scale.x, height / vent.sprite.bounds.size.y, scale.z);
            vent.transform.position = new Vector3(trap.X, GroundY(trap.X) + height * .5f, 0);
        }

        private void MoveCamera(View view, bool riding)
        {
            if (!stageCamera) return;
            float factor = Mathf.InverseLerp(7, 13, view.Speed);
            float desiredSize = riding ? Mathf.Lerp(6.55f, 8.2f, factor) : 5.65f;
            float look = riding ? Mathf.Lerp(3.55f, 5.9f, factor) : 0;
            if (riding)
            {
                float rock = Mathf.Max(RockPreview(view.X, FirstRock), Mathf.Max(RockPreview(view.X, SecondRock), RockPreview(view.X, LastRock)));
                look += rock * 3f;
                float beforeRock = 20.4f / Mathf.Max(stageCamera.aspect, .75f);
                desiredSize = Mathf.Lerp(desiredSize, Mathf.Max(desiredSize, beforeRock - 2.7f), rock);
            }
            if (riding && renderedPosition.x > 191) look = 3.35f;
            float stationLook = Mathf.SmoothStep(0, 1.12f, Mathf.InverseLerp(2.8f, 4.1f, renderedPosition.y));
            Vector3 desired = new(riding ? renderedPosition.x + look : ShaftCenter + stationLook, renderedPosition.y + (riding ? 1.05f : 1.72f), stageCamera.transform.position.z);
            desired.y += impact * Mathf.Sin(view.Tick * .84f);
            float blend = 1 - Mathf.Exp(-8 * Time.unscaledDeltaTime);
            stageCamera.transform.position = snap ? desired : Vector3.Lerp(stageCamera.transform.position, desired, blend);
            stageCamera.orthographicSize = snap ? desiredSize : Mathf.Lerp(stageCamera.orthographicSize, desiredSize, blend);
        }

        private static float RockPreview(float x, Trap trap)
        {
            float start = RockStart(trap);
            return Mathf.InverseLerp(start - RockWarningLead - 5, start - RockWarningLead, x)
                * (1 - Mathf.InverseLerp(trap.X - 3f, trap.X + 3f, x));
        }

        private static float WaveSurface(float x)
        {
            if (x < BoardingX) return BoardingY;
            for (int i = 1; i < Rails.Length; i++)
            {
                Vector2 left = Rails[i - 1][^1], right = Rails[i][0];
                if (x > left.x && x < right.x) return Mathf.Lerp(left.y, right.y, Mathf.InverseLerp(left.x, right.x, x));
            }
            return GroundY(x);
        }

        private static void SetVisible(Transform target, bool visible)
        {
            if (target && target.gameObject.activeSelf != visible) target.gameObject.SetActive(visible);
        }

        private void PlayImpact(float volume)
        {
            if (stoneImpact && audioSource) audioSource.PlayOneShot(stoneImpact, volume);
        }

        private void OnGUI()
        {
            if (!IsStageActive) return;
            if (textStyle == null)
            {
                hudFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Arial" }, 17);
                textStyle = new GUIStyle(GUI.skin.label) { font = hudFont, fontSize = 17, alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(1, .92f, .76f) } };
            }
            View view = CurrentState;
            bool ride = view.Tick > 0 && view.Board >= 0;
            string line = ride ? $"수레 탈출   ·   팀 입력 {view.Presses}회" : "발판을 올라 수레로 뛰어들기";
            Color panelColor = new(.19f,.12f,.19f,.9f);
            if (!ride && view.Shelf == Shelves.Length - 1) line = "수레에 뛰어타기   ·   Space";
            if (ride && view.RelayPlayer > 0)
            {
                string player = SlotNames[view.RelayPlayer - 1];
                bool landed = view.RelayLand >= 0 && view.RelayJump < 0;
                line = landed ? $"{player} · 지금 이어 뛰기" : $"{player} · 착지에 맞춰 준비";
                if (landed) panelColor = new Color(.09f,.26f,.32f,.94f);
            }
            if (view.Failed != 0) line = (Failure)view.Failed switch
            {
                Failure.ShaftLava => "용암이 발판까지 올라왔어요.", Failure.MissedCart => "수레에 착지하지 못했어요.",
                Failure.Roof => "낮은 석문 아래에서는 뛰면 닿아요.", Failure.Jet => "선로 아래 용암이 솟았어요.",
                Failure.Boulder => "굴러오는 돌에 부딪혔어요.", Failure.Wave => "용암 파도에 따라잡혔어요.", _ => "선로에 착지하지 못했어요."
            };
            else if (character.Phase == SharedGamePhase.Cleared) line = $"탈출 성공   ·   팀 입력 {view.Presses}회";
            float width = Mathf.Min(370, Screen.width - 20);
            var panel = new Rect((Screen.width - width) * .5f, 11, width, 38);
            GUI.DrawTexture(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, panelColor, 0, 9);
            GUI.Label(panel, line, textStyle);
        }

        public override void OnDestroy()
        {
            if (character && character.IsLocalPlaytest) character.StageStateChanged -= PhaseChanged;
            if (hudFont) Destroy(hudFont);
            base.OnDestroy();
        }
    }
}
