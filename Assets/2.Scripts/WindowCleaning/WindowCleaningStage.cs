using System;
using UnityEngine;

namespace JJJJ.ChapterA.StageA03
{
    public enum CleaningPhase { Ready, Playing, Transition, Cleared, TimedOut }

    [Serializable]
    public sealed class CleaningSnapshot
    {
        public int windowIndex;
        public CleaningPhase phase;
        public float remaining, transitionRemaining;
        public int[] contacts;
        public bool[] refills;
    }

    public sealed class WindowCleaningStage : MonoBehaviour
    {
        [Serializable]
        public sealed class Target
        {
            public Transform point;
            public SpriteRenderer visual;
            [Range(1, 2)] public int requiredContacts = 2;

            internal bool Intersects(Vector2 from, Vector2 to, Vector2 bodyHalfSize)
            {
                Bounds stain = visual.bounds;
                Vector2 inverseSize = new(1f / (stain.extents.x + bodyHalfSize.x),
                    1f / (stain.extents.y + bodyHalfSize.y));
                Vector2 start = Vector2.Scale(from - (Vector2)stain.center, inverseSize);
                Vector2 movement = Vector2.Scale(to - from, inverseSize);
                float span = movement.sqrMagnitude;
                float closest = span > 0 ? Mathf.Clamp01(-Vector2.Dot(start, movement) / span) : 0;
                return (start + movement * closest).sqrMagnitude <= 1f;
            }
        }

        [Serializable]
        public sealed class Refill
        {
            public Transform point;
            public Vector2 halfSize;
            [Range(0, 3)] public int playerSlot;

            internal bool Contains(Vector2 position)
            {
                Vector2 offset = (Vector2)point.InverseTransformPoint(position);
                return Mathf.Abs(offset.x) <= halfSize.x && Mathf.Abs(offset.y) <= halfSize.y;
            }
        }

        [Serializable]
        public sealed class Pane
        {
            public GameObject root;
            public Collider2D[] solids;
            public bool returnAtFloor;
            public Target[] stains;
            public Refill[] refills;
        }

        [SerializeField] float limitSeconds = 90f;
        [SerializeField] float slideSeconds = .48f;
        [SerializeField] Transform spawn;
        [SerializeField] Transform leftReturn;
        [SerializeField] Transform rightTurn;
        [SerializeField] Pane[] panes;
        [SerializeField] Sprite fullStainSprite;
        [SerializeField] Sprite partialStainSprite;

        public Transform Spawn => spawn;
        public Transform LeftReturn => leftReturn;
        public Transform RightTurn => rightTurn;
        public Pane ActivePane => panes[WindowIndex];
        public Pane GetPane(int index) => panes[index];
        public int WindowIndex { get; private set; }
        public int WindowCount => panes.Length;
        public int CleanedCount
        {
            get
            {
                int cleaned = 0;
                if (contacts == null) return cleaned;
                for (int i = 0; i < contacts.Length; i++)
                    if (contacts[i] >= ActivePane.stains[i].requiredContacts) cleaned++;
                return cleaned;
            }
        }
        public float Remaining { get; private set; }
        public CleaningPhase Phase { get; private set; }
        public event Action<int> AttemptStarted;
        public event Action<CleaningPhase> Finished;
        public event Action StainCleaned;
        public event Action StainPartiallyCleaned;
        public event Action PaneCompleted;
        public Func<int, bool> TryRestorePlayerJump { private get; set; }

        int players;
        int[] contacts;
        bool[] touching;
        bool[] restored;
        float transitionRemaining;
        Vector3[] restingPositions;
        Vector2 previousBody;
        bool hasPreviousBody;

#if UNITY_EDITOR
        public void Configure(float seconds, Transform start, Transform returnPoint, Transform turn, Pane[] windows)
        {
            limitSeconds = seconds;
            spawn = start;
            leftReturn = returnPoint;
            rightTurn = turn;
            panes = windows;
        }
#endif

        void Awake()
        {
            restingPositions = new Vector3[panes.Length];
            for (int i = 0; i < panes.Length; i++)
                restingPositions[i] = panes[i].root.transform.localPosition;
        }

        // The host starts the run after assigning its existing character and jump system.
        public void StartRun(int playerCount, int firstWindow = 0)
        {
            if (playerCount < 2 || playerCount > 4)
                throw new ArgumentOutOfRangeException(nameof(playerCount));
            if (firstWindow < 0 || firstWindow >= panes.Length)
                throw new ArgumentOutOfRangeException(nameof(firstWindow));
            players = playerCount;
            Remaining = limitSeconds;
            BeginAttempt(firstWindow, false);
        }

        void BeginAttempt(int index, bool slide)
        {
            WindowIndex = index;
            Phase = slide && slideSeconds > 0 ? CleaningPhase.Transition : CleaningPhase.Playing;
            transitionRemaining = Phase == CleaningPhase.Transition ? slideSeconds : 0;
            contacts = new int[ActivePane.stains.Length];
            touching = new bool[contacts.Length];
            hasPreviousBody = false;
            restored = new bool[ActivePane.refills.Length];
            RefreshView();
            AttemptStarted?.Invoke(WindowIndex);
        }

        // Positions are world-space. The mover reports the actual left boundary contact.
        public void HostStep(float deltaTime, Vector2 feet, Bounds characterBody, bool leftWallContact, bool atGroundFloor)
        {
            if (Phase != CleaningPhase.Playing && Phase != CleaningPhase.Transition) return;

            Remaining = Mathf.Max(0, Remaining - deltaTime);
            if (Remaining <= 0)
            {
                Finish(CleaningPhase.TimedOut);
                return;
            }

            if (Phase == CleaningPhase.Transition)
            {
                transitionRemaining = Mathf.Max(0, transitionRemaining - deltaTime);
                if (transitionRemaining <= 0)
                {
                    Phase = CleaningPhase.Playing;
                    PlaceActivePane();
                    Physics2D.SyncTransforms();
                }
                else
                    PlaceActivePane();
                return;
            }

            Pane pane = ActivePane;
            Vector2 center = characterBody.center;
            Vector2 halfSize = characterBody.extents;
            Vector2 from = hasPreviousBody ? previousBody : center;
            previousBody = center;
            hasPreviousBody = true;
            for (int i = 0; i < pane.stains.Length; i++)
            {
                Target target = pane.stains[i];
                if (contacts[i] >= target.requiredContacts) continue;

                bool inside = target.Intersects(center, center, halfSize);
                if (!touching[i] && (inside || target.Intersects(from, center, halfSize)))
                {
                    contacts[i]++;
                    ShowStain(i);
                    if (contacts[i] >= target.requiredContacts) StainCleaned?.Invoke();
                    else StainPartiallyCleaned?.Invoke();
                }
                touching[i] = inside;
            }

            for (int i = 0; i < pane.refills.Length; i++)
            {
                Refill refill = pane.refills[i];
                if (restored[i] || !refill.Contains(feet)) continue;

                if (TryRestorePlayerJump?.Invoke(refill.playerSlot % players) == true)
                {
                    restored[i] = true;
                    refill.point.gameObject.SetActive(false);
                }
            }

            if (!leftWallContact || (pane.returnAtFloor && !atGroundFloor)) return;
            if (CleanedCount < pane.stains.Length)
                BeginAttempt(WindowIndex, false);
            else
            {
                PaneCompleted?.Invoke();
                if (WindowIndex + 1 == panes.Length) Finish(CleaningPhase.Cleared);
                else BeginAttempt(WindowIndex + 1, true);
            }
        }

        void Finish(CleaningPhase result)
        {
            Phase = result;
            transitionRemaining = 0;
            PlaceActivePane();
            Finished?.Invoke(result);
        }

        public CleaningSnapshot CaptureSnapshot() => new CleaningSnapshot
        {
            windowIndex = WindowIndex, phase = Phase, remaining = Remaining,
            transitionRemaining = transitionRemaining,
            contacts = contacts == null ? Array.Empty<int>() : (int[])contacts.Clone(),
            refills = restored == null ? Array.Empty<bool>() : (bool[])restored.Clone(),
        };

        // The network bridge delivers host snapshots in order, including a full snapshot on join.
        // A replica only calls this method. It does not run HostStep or emit host events.
        public void ApplySnapshot(CleaningSnapshot snapshot)
        {
            if (snapshot.windowIndex < 0 || snapshot.windowIndex >= panes.Length) return;
            Pane pane = panes[snapshot.windowIndex];
            if (snapshot.contacts == null || snapshot.contacts.Length != pane.stains.Length ||
                snapshot.refills == null || snapshot.refills.Length != pane.refills.Length) return;

            WindowIndex = snapshot.windowIndex;
            Phase = snapshot.phase;
            Remaining = snapshot.remaining;
            transitionRemaining = snapshot.transitionRemaining;
            contacts = (int[])snapshot.contacts.Clone();
            restored = (bool[])snapshot.refills.Clone();
            RefreshView();
        }

        void RefreshView()
        {
            for (int i = 0; i < panes.Length; i++)
                panes[i].root.SetActive(i == WindowIndex);
            PlaceActivePane();
            for (int i = 0; i < contacts.Length; i++) ShowStain(i);
            for (int i = 0; i < restored.Length; i++)
                ActivePane.refills[i].point.gameObject.SetActive(!restored[i]);
        }

        void PlaceActivePane()
        {
            bool sliding = Phase == CleaningPhase.Transition;
            float offset = sliding ? (rightTurn.localPosition.x - leftReturn.localPosition.x)
                * (transitionRemaining / slideSeconds) : 0;
            ActivePane.root.transform.localPosition = restingPositions[WindowIndex] + Vector3.right * offset;
            foreach (Collider2D solid in ActivePane.solids)
                solid.enabled = !sliding;
        }

        void ShowStain(int index)
        {
            Target stain = ActivePane.stains[index];
            int remaining = stain.requiredContacts - contacts[index];
            stain.visual.enabled = remaining > 0;
            if (fullStainSprite && partialStainSprite)
            {
                stain.visual.sprite = remaining > 1 ? fullStainSprite : partialStainSprite;
                return;
            }
            Color tint = stain.visual.color;
            tint.a = contacts[index] == 0 ? 1f : .42f;
            stain.visual.color = tint;
        }
    }
}
