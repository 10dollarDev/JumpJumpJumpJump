using System;
using System.Collections.Generic;
using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace JumpJumpJumpJump.ChapterC
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(JumpPermissionManager))]
    public sealed class C1DungeonStageController : NetworkBehaviour, IStageJumpInput
    {
        private const float CameraLookAhead = 3.1f;
        [SerializeField] private C1DungeonLayout layout;
        [SerializeField] private C1DungeonDialogue dialogue;
        [SerializeField] private Camera stageCamera;
        [SerializeField] private Transform npc;
        [SerializeField] private GameObject dialoguePanel;
        [SerializeField] private Text speakerText, dialogueText;
        [SerializeField] private TextMesh[] doorSigns;
        [SerializeField] private Sprite[] chickRun = Array.Empty<Sprite>();
        [SerializeField] private Sprite chickJump;
        [SerializeField] private Sprite[] personalRecoverySprites = Array.Empty<Sprite>();

        private readonly NetworkVariable<C1DungeonFrame> state = new();
        private readonly Queue<(int slot, bool pressed)> pending = new();
        private readonly Dictionary<C1Prop, Vector3> originalPositions = new(), originalScales = new();
        private readonly Dictionary<C1Prop, Color> originalColors = new();
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private C1DungeonCourse course;
        private C1DungeonMovement movement;
        private C1DungeonRun run;
        private C1DungeonPuzzle displayedPuzzle;
        private SpriteRenderer chick, npcRenderer;
        private Sprite chickIdle;
        private Font font;
        private float npcFootOffset, startX, introNpcX, initialCameraSize;
        private int displayedSeed = -1, displayedPlayers, shownLineSerial = -1, recoveryVersion, eventVersion;
        private int? previousAttemptSeed;
        private bool snapCamera = true, initialized;

        bool IStageJumpInput.CanAcceptJump => run?.CanJump == true;
        void IStageJumpInput.QueueJumpInput(int slot, bool pressed)
        {
            if (initialized && IsServer && IsSpawned && character.IsStageGameplayRunning) pending.Enqueue((slot, pressed));
        }

        public void Configure(C1DungeonLayout courseLayout, C1DungeonDialogue dialogueAsset, Camera camera,
            Transform guide, GameObject panel, Text speaker, Text line, TextMesh[] signs, Sprite[] running, Sprite jumping)
        {
            layout = courseLayout; dialogue = dialogueAsset; stageCamera = camera; npc = guide;
            dialoguePanel = panel; speakerText = speaker; dialogueText = line; doorSigns = signs;
            chickRun = running; chickJump = jumping;
        }

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            if (!layout || !dialogue || !stageCamera || !npc || !speakerText || !dialogueText)
            {
                Debug.LogError("C1 dungeon guide scene has an unassigned layout, dialogue, camera or UI reference.", this);
                enabled = false;
                return;
            }
            course = layout.ReadCourse();
            PlayerMove playerMove = GetComponent<PlayerMove>();
            PlayerJump playerJump = GetComponent<PlayerJump>();
            if (!playerMove || !playerJump || !playerJump.TerrainCollider)
            {
                Debug.LogError("C1 is missing PlayerMove, PlayerJump or the prefab's Terrain Collider reference.", this);
                enabled = false;
                return;
            }
            CircleCollider2D terrainCollider = playerJump.TerrainCollider;
            Vector3 colliderScale = terrainCollider.transform.lossyScale;
            float radiusX = terrainCollider.radius * Mathf.Abs(colliderScale.x);
            float radiusY = terrainCollider.radius * Mathf.Abs(colliderScale.y);
            float feetOffset = transform.position.y - terrainCollider.transform.TransformPoint(terrainCollider.offset).y + radiusY;
            movement = new C1DungeonMovement(playerMove.MoveSpeed / layout.HorizontalUnit,
                -Physics2D.gravity.y * playerJump.BaseGravityScale / layout.VerticalUnit,
                playerJump.JumpVelocity / layout.VerticalUnit, playerJump.JumpHoldAcceleration / layout.VerticalUnit,
                playerJump.MaxJumpHoldTime, playerJump.FallGravityMultiplier, playerJump.JumpReleaseVelocityMultiplier,
                radiusX / layout.HorizontalUnit, 2 * radiusY / layout.VerticalUnit, feetOffset / layout.VerticalUnit,
                Time.fixedDeltaTime);
            startX = layout.Local(0, transform.position).x;
            introNpcX = layout.Local(0, npc.position).x;
            initialCameraSize = stageCamera.orthographicSize;
            foreach (C1Prop id in Enum.GetValues(typeof(C1Prop)))
            {
                Transform actor = layout.Get(id).actor;
                originalPositions[id] = actor.position;
                originalScales[id] = actor.localScale;
                if (actor.TryGetComponent(out SpriteRenderer renderer)) originalColors[id] = renderer.color;
            }
            npcRenderer = npc.GetComponent<SpriteRenderer>();
            if (npcRenderer && npcRenderer.sprite) npcFootOffset = -npcRenderer.sprite.bounds.min.y * npc.lossyScale.y;
            Transform art = transform.Find("Chick Art");
            if (art) { chick = art.GetComponent<SpriteRenderer>(); if (chick) chickIdle = chick.sprite; }
            font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Noto Sans CJK KR", "Arial Unicode MS", "Arial" }, 28);
            if (font)
            {
                speakerText.font = dialogueText.font = font;
                foreach (TextMesh label in layout.GetComponentsInChildren<TextMesh>(true))
                {
                    label.font = font;
                    if (label.TryGetComponent(out MeshRenderer renderer)) renderer.sharedMaterial = font.material;
                }
            }
            initialized = true;
            ResetPresentation();
        }

        public override void OnNetworkSpawn()
        {
            if (!initialized) return;
            character.StageStateChanged += OnStageStateChanged;
            OnStageStateChanged();
        }

        public override void OnNetworkDespawn()
        {
            if (character) character.StageStateChanged -= OnStageStateChanged;
            pending.Clear(); run = null;
        }

        private void OnStageStateChanged()
        {
            if (!initialized) return;
            if (character.Phase != SharedGamePhase.Playing)
            {
                pending.Clear();
                run?.StopJumpHold(false);
            }
            if (character.Phase != SharedGamePhase.Loading) return;
            run = null;
            recoveryVersion = eventVersion = 0;
            shownLineSerial = -1;
            if (IsServer && IsSpawned) state.Value = default;
            ResetPresentation();
        }

        private void FixedUpdate()
        {
            if (!initialized || !IsSpawned || !IsServer || !character.IsStageGameplayRunning) return;
            if (run == null)
            {
                if (permissions.PlayerCount is < 2 or > 4) return;
                run = CreateRun(permissions.PlayerCount, NextAttemptSeed());
                recoveryVersion = eventVersion = 0;
            }
            if (run.Failure == C1Failure.None && !run.Cleared)
            {
                int beforeLine = run.LineSerial;
                while (pending.Count > 0)
                {
                    var input = pending.Dequeue();
                    if (run.Input(input.slot, input.pressed)) permissions.PlayApprovedActionSound(input.slot);
                }
                run.Step();
                if (run.LineSerial != beforeLine) permissions.PlayApprovedEffect(SoundIds.Npc);
                if (run.RecoveryVersion != recoveryVersion)
                {
                    recoveryVersion = run.RecoveryVersion;
                    int recipient = run.RecoverySlot;
                    permissions.TryRecover(recipient < 0, recipient < 0 ? JumpPlayerColor.Red : (JumpPlayerColor)recipient);
                }
                if (run.EventVersion != eventVersion)
                {
                    eventVersion = run.EventVersion;
                    permissions.PlayApprovedEffect(run.EventSound);
                }
            }
            transform.position = layout.World(run.Stage, run.X, run.Y + movement.FeetOffset);
            permissions.PublishStageBalances(run.Remaining(0), run.Remaining(1), run.Remaining(2), run.Remaining(3));
            state.Value = run.Capture();
            if (run.Cleared) character.TryClearStage();
            else if (run.Failure != C1Failure.None) character.TryFailStage(run.Failure switch
            {
                C1Failure.NoJumps or C1Failure.ColorCrush or C1Failure.Gas or C1Failure.MissedClue => SoundIds.Incorrect,
                _ => SoundIds.Hit
            });
        }

        private C1DungeonRun CreateRun(int players, int seed)
        {
            float aspect = Mathf.Max(16f / 9f, stageCamera.aspect);
            float viewHalfWidth = initialCameraSize * aspect / layout.HorizontalUnit;
            return new C1DungeonRun(course, movement, players, seed, startX, introNpcX,
                viewHalfWidth, CameraLookAhead / layout.HorizontalUnit);
        }

        private int NextAttemptSeed()
        {
            C1DungeonPuzzle previous = previousAttemptSeed.HasValue ? new C1DungeonPuzzle(previousAttemptSeed.Value) : null;
            int seed;
            C1DungeonPuzzle next;
            do
            {
                seed = Guid.NewGuid().GetHashCode() & int.MaxValue;
                next = new C1DungeonPuzzle(seed);
            }
            while (previous != null && (next.HasSameGasAnswers(previous) || next.HasSameFinalAnswer(previous)));
            previousAttemptSeed = seed;
            return seed;
        }

        private void ResetPresentation()
        {
            if (!initialized) return;
            foreach (var pair in originalPositions)
            {
                Transform actor = layout.Get(pair.Key).actor;
                actor.position = pair.Value;
                actor.localScale = originalScales[pair.Key];
                if (originalColors.TryGetValue(pair.Key, out Color color) && actor.TryGetComponent(out SpriteRenderer renderer))
                    renderer.color = color;
            }
            displayedSeed = -1;
            snapCamera = true;
            if (course != null)
            {
                var preview = CreateRun(4, 1);
                Present(preview.Capture(), false);
            }
            if (dialoguePanel) dialoguePanel.SetActive(false);
        }

        private void LateUpdate()
        {
            if (!initialized) return;
            // The menu can pause time without changing the shared game phase.
            if (IsSpawned && IsServer && !character.IsStageGameplayRunning)
            {
                pending.Clear();
                run?.StopJumpHold(false);
            }
            if (!IsSpawned || state.Value.Players == 0) return;
            Present(state.Value, character.Phase is SharedGamePhase.Playing or SharedGamePhase.WaitingForConnection or SharedGamePhase.Retrying);
            UpdateCamera(state.Value);
        }

        private void Visible(C1Prop id, bool visible)
        {
            GameObject actor = layout.Get(id).actor.gameObject;
            if (actor.activeSelf != visible) actor.SetActive(visible);
        }

        private void Move(C1Prop id, Vector2 local)
        {
            C1DungeonLayout.PropLink link = layout.Get(id);
            link.actor.position = layout.World(link.section, local.x, local.y, originalPositions[id].z - layout.Section(link.section).origin.position.z);
        }

        private void Tint(C1Prop id, bool active, Color color)
        {
            if (layout.Get(id).actor.TryGetComponent(out SpriteRenderer renderer) && originalColors.TryGetValue(id, out Color original))
                renderer.color = active ? color : original;
        }

        private static readonly C1Prop[] ArrowActors =
            { C1Prop.IntroAttack, C1Prop.HallArrow1, C1Prop.HallArrow2, C1Prop.QuietArrow, C1Prop.GasArrow1, C1Prop.GasArrowFinal };

        private void Present(C1DungeonFrame frame, bool showDialogue)
        {
            if (displayedSeed != frame.Seed || displayedPlayers != frame.Players)
            {
                displayedSeed = frame.Seed; displayedPlayers = frame.Players;
                displayedPuzzle = new C1DungeonPuzzle(frame.Seed);
                shownLineSerial = -1;
                for (int i = 0; i < 3; i++)
                {
                    string symbol = C1DungeonPuzzle.Symbols[displayedPuzzle.Doors[i]];
                    C1Prop door = (C1Prop)((int)C1Prop.FinalDoorUpper + i);
                    TextMesh label = layout.Get(door).actor.GetComponentInChildren<TextMesh>(true);
                    if (label) label.text = symbol;
                    if (doorSigns != null && i < doorSigns.Length && doorSigns[i])
                        doorSigns[i].text = i switch { 0 => $"↑ {symbol}  첫 갈림길에서 점프", 1 => $"→ {symbol}  두 번째에서 점프", _ => $"↓ {symbol}  걸어서 이동" };
                }
                foreach (C1Prop prop in C1DungeonCourse.Refills)
                {
                    JumpPlayerColor? color = C1DungeonCourse.PersonalRefillColor(prop);
                    if (!color.HasValue) continue;
                    int owner = (int)JumpPermissionManager.ResolveRecoveryColor(color.Value, frame.Players);
                    Transform art = layout.Get(prop).actor.Find("Recovery Art");
                    if (art && owner < personalRecoverySprites.Length && art.TryGetComponent(out SpriteRenderer renderer))
                        renderer.sprite = personalRecoverySprites[owner];
                }
                for (int i = 0; i < 2; i++)
                {
                    Visible((C1Prop)((int)C1Prop.GasFork1UpperWall + i * 2), !displayedPuzzle.ForkUpper[i]);
                    Visible((C1Prop)((int)C1Prop.GasFork1LowerWall + i * 2), displayedPuzzle.ForkUpper[i]);
                }
            }

            Visible(C1Prop.IntroOrb, frame.Has(C1VisualFlags.Orb));
            Move(C1Prop.IntroOrb, frame.Orb);
            Visible(C1Prop.Hawk, frame.Has(C1VisualFlags.Hawk));
            Move(C1Prop.Hawk, frame.Hawk);
            foreach (C1Prop id in ArrowActors)
            {
                bool active = frame.Has(C1VisualFlags.Arrow) && frame.ArrowId == (int)id;
                Visible(id, active);
                if (active) Move(id, frame.Arrow);
            }
            Visible(C1Prop.HallTrap, frame.Has(C1VisualFlags.HallTrap));
            PresentGate(C1Prop.ColorEntry, frame.LeftGate, frame.GateHeight, frame.Has(C1VisualFlags.ColorLocked) && !frame.Has(C1VisualFlags.ColorExited), frame.Has(C1VisualFlags.ColorCrushing));
            PresentGate(C1Prop.ColorExit, frame.RightGate, frame.GateHeight, frame.Has(C1VisualFlags.ColorLocked) && !frame.Has(C1VisualFlags.ColorComplete), frame.Has(C1VisualFlags.ColorCrushing));
            for (int i = 0; i < 4; i++)
            {
                bool pressed = (frame.ColorsPressed & (1 << i)) != 0, correct = (frame.ColorsCorrect & (1 << i)) != 0;
                Tint(C1DungeonCourse.ColorButtons[i], pressed, correct ? new Color(.5f, .87f, .65f) : new Color(.85f, .32f, .29f));
            }
            for (int i = 0; i < C1DungeonCourse.QuietSpikes.Length; i++)
                Visible(C1DungeonCourse.QuietSpikes[i], (frame.QuietRemoved & (1 << i)) == 0);
            Move(C1Prop.Golem, new Vector2(frame.GolemX, course.Y(C1Prop.Golem)));
            Tint(C1Prop.Golem, frame.Has(C1VisualFlags.GolemAwake), new Color(.82f, .48f, .36f));
            Tint(C1Prop.GasButtonTop, frame.Has(C1VisualFlags.GasButton) && displayedPuzzle.ButtonUpper, new Color(.53f, .84f, .66f));
            Tint(C1Prop.GasButtonBottom, frame.Has(C1VisualFlags.GasButton) && !displayedPuzzle.ButtonUpper, new Color(.53f, .84f, .66f));
            Visible(C1Prop.GasCloud, frame.Has(C1VisualFlags.GasPuff));
            Tint(C1Prop.SlopeFront, frame.Has(C1VisualFlags.SlopeFront), new Color(.65f, .81f, .59f));
            Tint(C1Prop.SlopeRear, frame.Has(C1VisualFlags.SlopeRear), new Color(.8f, .55f, .33f));
            Visible(C1Prop.SlopeRock, frame.Has(C1VisualFlags.Rock));
            if (frame.Has(C1VisualFlags.Rock)) Move(C1Prop.SlopeRock, frame.Rock);
            Visible(C1Prop.SlopeDoor, !frame.Has(C1VisualFlags.SlopeOpen));
            Transform hiddenDoor = layout.Get(C1Prop.HiddenDoor).actor;
            Vector3 scale = originalScales[C1Prop.HiddenDoor];
            hiddenDoor.localScale = new Vector3(scale.x * Mathf.Max(.04f, frame.DoorFold), scale.y, scale.z);
            for (int i = 0; i < 3; i++)
                Tint((C1Prop)((int)C1Prop.FinalDoorUpper + i), frame.WrongDoor == i, new Color(.5f, .33f, .31f));
            for (int i = 0; i < C1DungeonCourse.Refills.Length; i++)
            {
                C1Prop prop = C1DungeonCourse.Refills[i];
                bool available = (frame.Refills & (1UL << i)) == 0;
                Visible(prop, available && (prop != C1Prop.FinalRetryRefill || frame.WrongDoor >= 0));
            }

            npc.position = layout.World(frame.Stage, frame.Npc.x, frame.Npc.y) + Vector3.up * npcFootOffset;
            if (npcRenderer)
            {
                npcRenderer.flipX = frame.Has(C1VisualFlags.Left) || frame.Stage == 0 && frame.Player.x < introNpcX - 70;
                Color color = npcRenderer.color;
                color.a = frame.NpcAlpha;
                npcRenderer.color = color;
            }
            if (chick)
            {
                chick.flipX = frame.Has(C1VisualFlags.Left);
                int stride = frame.Tick / 10;
                chick.sprite = !frame.Has(C1VisualFlags.Grounded) && chickJump ? chickJump
                    : chickRun.Length > 0 && character.Phase == SharedGamePhase.Playing ? chickRun[stride % chickRun.Length] : chickIdle;
            }
            if (shownLineSerial != frame.LineSerial)
            {
                shownLineSerial = frame.LineSerial;
                speakerText.text = dialogue.Speaker;
                dialogueText.text = displayedPuzzle.Format(dialogue.GetLine((C1DialogueCue)frame.Line));
            }
            if (frame.Failure != 0)
            {
                speakerText.text = "실패";
                dialogueText.text = FailureText((C1Failure)frame.Failure);
            }
            dialoguePanel.SetActive(showDialogue && !string.IsNullOrWhiteSpace(dialogueText.text));
        }

        private void PresentGate(C1Prop id, float left, float progress, bool visible, bool crushing)
        {
            Visible(id, visible);
            if (!visible) return;
            Rect closed = course.Box(id);
            Vector3 scale = originalScales[id];
            layout.Get(id).actor.localScale = new Vector3(scale.x, scale.y * Mathf.Max(.02f, progress), scale.z);
            Move(id, new Vector2(left + closed.width / 2, closed.yMax - closed.height * progress / 2));
            Tint(id, crushing, new Color(.79f, .36f, .31f));
        }

        private void UpdateCamera(C1DungeonFrame frame)
        {
            bool locked = frame.Stage == 2 && frame.Has(C1VisualFlags.ColorLocked) && !frame.Has(C1VisualFlags.ColorComplete);
            float aspect = Mathf.Max(.5f, stageCamera.aspect);
            float halfWidth = initialCameraSize * aspect;
            stageCamera.orthographicSize = initialCameraSize;
            float lookAhead = frame.Has(C1VisualFlags.Left) ? -CameraLookAhead : CameraLookAhead;
            Vector3 focus = transform.position + new Vector3(lookAhead, 1.45f, 0);
            float sectionY = layout.Section(frame.Stage).origin.position.y;
            if (frame.Stage is 5 or 6) focus.y = Mathf.Clamp(focus.y, sectionY - 1, sectionY + 5);
            else
            {
                focus.y = sectionY + 2.1f;
                if (frame.Stage == 3 && frame.Player.x >= course.Box(C1Prop.QuietWall).xMin)
                    focus.y += course.Box(C1Prop.QuietWall).yMax * layout.VerticalUnit;
            }
            float left = layout.Section(0).origin.position.x + halfWidth;
            float right = layout.Section(layout.SectionCount - 1).end.position.x - halfWidth;
            if (locked)
            {
                float roomLeft = layout.World(2, frame.LeftGate, 0).x;
                float roomRight = layout.World(2, frame.RightGate + course.Box(C1Prop.ColorExit).width, 0).x;
                left = right = (roomLeft + roomRight) * .5f;
            }
            focus.x = Mathf.Clamp(focus.x, left, right);
            focus.z = stageCamera.transform.position.z;
            if (snapCamera || Vector3.Distance(stageCamera.transform.position, focus) > 35)
            {
                stageCamera.transform.position = focus; snapCamera = false;
            }
            else stageCamera.transform.position = Vector3.Lerp(stageCamera.transform.position, focus, 1 - Mathf.Exp(-9 * Time.deltaTime));
        }

        private static string FailureText(C1Failure failure) => failure switch
        {
            C1Failure.Arrow => "화살에 맞았습니다. 대사와 점프 타이밍을 확인하세요.",
            C1Failure.NoJumps => "점프권을 너무 일찍 모두 사용했습니다.",
            C1Failure.Hawk => "매보다 먼저 점프권을 챙기지 못했습니다.",
            C1Failure.ColorCrush => "양쪽 벽이 닫혔습니다. 버튼 색과 순서에 주의하세요.",
            C1Failure.Golem => "소리를 듣고 깨어난 골렘에게 잡혔습니다.",
            C1Failure.Gas => "가스에 걸린 안내자의 지시를 반대로 따라야 합니다.",
            C1Failure.Boulder => "굴러오는 바위에 부딪혔습니다.",
            C1Failure.Gate => "문이 열리지 않았습니다.",
            C1Failure.MissedClue => "필요한 대사나 점프 타이밍을 놓쳤습니다.",
            _ => "함정에 닿았습니다."
        };

        public override void OnDestroy()
        {
            if (character) character.StageStateChanged -= OnStageStateChanged;
            if (font) Destroy(font);
            base.OnDestroy();
        }
    }
}
