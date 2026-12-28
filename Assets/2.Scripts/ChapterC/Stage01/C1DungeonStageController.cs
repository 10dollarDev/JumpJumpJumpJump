using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed partial class C1DungeonStageController : NetworkBehaviour, IStageRoleRules, IStageRules, ITwoPlayerJumpTest
    {
        public C1DungeonLayout[] maps;
        public Transform stop, door, bars, cart;
        public Camera stageCamera;
        public Sprite[] chickRun;
        public Sprite chickJump;
        public C1DungeonDialogue dialogue;
        private readonly NetworkVariable<C1Frame> state = new();
        private C1Frame current;
        private SharedCharacterNetworkController character;
        private CoursePhysics actor;
        private bool restoring, answered;
        private SpriteRenderer chick;
        private Sprite idle;
        private StageCameraFollow.Tracking tracking;
        private int seenAttempt = -1;
        private Vector3 closed;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            actor = new CoursePhysics(this);
            chick = transform.Find("Chick Art").GetComponent<SpriteRenderer>();
            idle = chick.sprite;
            closed = bars.position;
            foreach (var map in maps) map.Remember();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) actor.Bind(CanJump, Approved);
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) actor.Unbind();
        }

        private bool CanJump() => !restoring && !answered && actor.Permissions.PlayerCount == 4 &&
            current.mode is C1Mode.Ask or C1Mode.Recall;

        private void Approved(bool chained)
        {
            if (current.mode == C1Mode.Ask) answered = true;
        }

        bool IStageRoleRules.NeedsSelection => false;
        bool IStageRoleRules.TrySelect(int slot) => false;
        void IStageRoleRules.ResetSelection() { }

        bool IStageRoleRules.TryHandleSpacePress(int slot)
        {
            if (!CanJump()) return true;
            if (current.mode == C1Mode.Recall || slot == current.index) return false;
            current.wrongUntil = current.tick + 30;
            return true;
        }

        string IStageRules.GetStatus(SharedGamePhase phase, int localSlot)
        {
            if (phase != SharedGamePhase.Playing) return null;
            int players = NetworkManager.GetComponent<RoomConnection>().Players.Count;
            if (players == 2)
                return localSlot == 0 ? "Space: Red    F: Yellow" : "Space: Blue    F: Green";
            if (players == 3)
                return localSlot == 0 ? "Space: Red    F: Green" : localSlot == 1 ? "Space: Blue" : "Space: Yellow";
            return players == 4 ? "" : "2 to 4 players required";
        }

        void IStageRules.ResetForAttempt()
        {
            // Shared retry resets the body and permissions after this callback.
            // Restore the checkpoint once the roster and balances are ready.
            restoring = true;
        }

        private void StopAtGate()
        {
            actor.Resume();
            Vector2 center = actor.Body.position + (Vector2)stop.position - actor.Feet;
            character.RestartStageSection(center);
            actor.Travel(1, 0);
        }

        private void Change(C1Mode mode)
        {
            current.mode = mode;
            current.tick = current.wrongUntil = 0;
        }

        private void Restore()
        {
            restoring = false;
            if (current.mode is C1Mode.Recall or C1Mode.Answer || answered)
                BeginRecall();
            else if (current.mode != C1Mode.Walk)
            {
                StopAtGate();
                Change(current.index == maps.Length ? C1Mode.Open : C1Mode.Ask);
            }
            answered = false;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !character.IsStageGameplayRunning) return;
            if (actor.Permissions.PlayerCount != 4)
            {
                actor.Travel(1, 0);
                return;
            }
            if (restoring) Restore();
            current.tick++;
            switch (current.mode)
            {
                case C1Mode.Walk:
                    if (actor.Feet.x >= stop.position.x)
                    {
                        StopAtGate();
                        Change(C1Mode.Ask);
                    }
                    break;
                case C1Mode.Ask:
                    if (answered && actor.Permissions.GetRemainingCount(current.index) == 0)
                    {
                        answered = false;
                        Change(C1Mode.Answer);
                    }
                    break;
                case C1Mode.Answer:
                    if (current.tick >= 32) BeginRecall();
                    break;
                case C1Mode.Recall:
                    RunRecall();
                    break;
                case C1Mode.Return:
                    if (current.tick >= 25)
                    {
                        // Reject presses sent during the return transition.
                        StopAtGate();
                        Change(current.index == maps.Length ? C1Mode.Open : C1Mode.Ask);
                    }
                    break;
                case C1Mode.Open:
                    if (current.tick >= 115)
                    {
                        actor.Travel(1);
                        Change(C1Mode.Enter);
                    }
                    break;
                case C1Mode.Enter:
                    if (actor.Feet.x >= door.position.x && character.TryClearStage()) Change(C1Mode.Done);
                    break;
            }
            current.airborne = !actor.Grounded;
            state.Value = current;
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            var frame = state.Value;
            bool recall = frame.mode == C1Mode.Recall;
            bool riding = recall && frame.index == 3;
            if (recall && !IsServer) maps[frame.index].Present(frame);
            dialogue.Draw(frame);
            cart.gameObject.SetActive(riding);
            if (riding) cart.position = transform.position + Vector3.down * .23f;
            bars.position = closed + Vector3.up * (frame.mode == C1Mode.Open
                ? Mathf.SmoothStep(0, 2.6f, (frame.tick - 60) / 45f)
                : frame.mode is C1Mode.Enter or C1Mode.Done ? 2.6f : 0);
            chick.enabled = frame.mode != C1Mode.Done;
            ChickAnimation.ShowSynced(chick, frame.mode == C1Mode.Walk || frame.mode == C1Mode.Enter ||
                (recall && !riding), frame.mode == C1Mode.Answer || (recall && frame.airborne),
                frame.tick, idle, chickRun, chickJump);

            if (!recall || frame.attempt != seenAttempt) tracking.Reset();
            seenAttempt = frame.attempt;
            stageCamera.orthographicSize = riding ? Mathf.Max(5.6f, 12.5f / stageCamera.aspect)
                : recall ? (frame.index == 1 ? 6f : 4.5f) : 4f;
            Vector3 focus = new(0, 0, -10);
            if (recall)
            {
                focus = tracking.Focus(transform.position, false);
                if (frame.index == 1) focus.y += 1.1f;
                if (riding && frame.rear != 0)
                {
                    // Reveal the chase early, then look ahead again before the last gap.
                    float elapsed = (frame.tick - frame.rear) * Time.fixedDeltaTime;
                    focus.x -= Mathf.SmoothStep(0, 6, elapsed / .4f) *
                        (1 - Mathf.SmoothStep(0, 1, (elapsed - 1.8f) / .5f));
                }
            }
            tracking.Follow(stageCamera, focus, 12);
        }
    }
}
