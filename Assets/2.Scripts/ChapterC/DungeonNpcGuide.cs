using UnityEngine;
using JumpJumpJumpJump.Networking;

namespace JumpJumpJumpJump.ChapterC
{
    /// <summary>Reusable dialogue display and retry lifecycle for NPC cue triggers.</summary>
    public sealed class DungeonNpcGuide : MonoBehaviour
    {
        public static DungeonNpcGuide Active { get; private set; }

        [SerializeField] private SharedCharacterNetworkController character;
        [SerializeField] private Transform npcActor;
        [SerializeField, Min(0f)] private float npcLead = 1.45f;
        [SerializeField] private float npcGroundY = -1.35f;
        [SerializeField] private Collider2D[] npcWalkSurfaces;
        [SerializeField, Min(0.5f)] private float defaultDuration = 3f;

        private const float DodgeDuration = .72f;
        private SharedCharacterNetworkController observedCharacter;
        private bool externalPresentation;
        private string speaker;
        private string line;
        private float lineUntil;
        private float dodgeStartedAt = float.NegativeInfinity;
        private bool positionNpcOnNextFrame = true;
        private float previousPlayerX;
        private float npcDirection = 1f;
        private float currentLead;
        private GUIStyle speakerStyle;
        private GUIStyle lineStyle;
        private Font dialogueFont;

        private void Awake()
        {
            if (Active && Active != this)
            {
                enabled = false;
                return;
            }

            Active = this;
            dialogueFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Arial" }, 26);
            BindCharacter();
        }

        private void Update()
        {
            if (externalPresentation) return;
            BindCharacter();
            if (!character) return;

            bool playing = character.Phase == SharedGamePhase.Playing;
            if (!playing)
            {
                if (character.Phase == SharedGamePhase.Cleared) ClearDialogue();
                return;
            }

            if (Time.time >= lineUntil) ClearDialogue();
        }

        private void LateUpdate()
        {
            if (externalPresentation || !character || !npcActor || character.Phase != SharedGamePhase.Playing) return;

            float dodgeTime = (Time.time - dodgeStartedAt) / DodgeDuration;
            // A quick forward burst on takeoff, followed by a return to the usual lead.
            float burst = dodgeTime is >= 0f and < 1f ? Mathf.Sin(dodgeTime * Mathf.PI) : 0f;
            Vector3 position = npcActor.position;
            float playerX = character.transform.position.x;
            float movement = playerX - previousPlayerX;
            if (positionNpcOnNextFrame)
            {
                npcDirection = 1f;
                currentLead = npcLead;
            }
            else if (Mathf.Abs(movement) > .008f)
            {
                npcDirection = Mathf.Sign(movement);
            }

            previousPlayerX = playerX;
            currentLead = Mathf.MoveTowards(currentLead, npcDirection * npcLead, 8f * Time.deltaTime);
            position.x = playerX + currentLead + npcDirection * burst * .85f;
            float footY = GetWalkSurfaceY(position.x);
            float targetY = footY + burst * 1.25f;
            position.y = positionNpcOnNextFrame || burst > 0f
                ? targetY
                : Mathf.MoveTowards(position.y, targetY, 7f * Time.deltaTime);
            npcActor.position = position;
            positionNpcOnNextFrame = false;
        }

        private float GetWalkSurfaceY(float x)
        {
            float y = npcGroundY;
            if (npcWalkSurfaces == null) return y;
            foreach (Collider2D surface in npcWalkSurfaces)
            {
                if (!surface || !surface.isActiveAndEnabled) continue;
                Bounds bounds = surface.bounds;
                if (x >= bounds.min.x && x <= bounds.max.x)
                    y = Mathf.Max(y, bounds.max.y);
            }
            return y;
        }

        public void DodgeHazard()
        {
            if (!externalPresentation) dodgeStartedAt = Time.time;
        }

        internal void UseExternalPresentation(SharedCharacterNetworkController owner)
        {
            externalPresentation = true;
            ObserveCharacter(null);
            character = owner;
            ClearDialogue();
        }

        internal void SetExternalLine(string speakerName, string message)
        {
            if (!externalPresentation) return;
            if (string.IsNullOrWhiteSpace(message))
            {
                ClearDialogue();
                return;
            }
            speaker = speakerName;
            line = message;
        }

        /// <summary>Shows a line from a trigger or another NPC interaction.</summary>
        public bool ShowDialogue(string speakerName, string message, float duration = 0f)
        {
            if (externalPresentation) return false;
            BindCharacter();
            bool playing = character && character.Phase == SharedGamePhase.Playing;
            if (!playing || string.IsNullOrWhiteSpace(message))
                return false;

            speaker = string.IsNullOrWhiteSpace(speakerName) ? "NPC" : speakerName;
            line = message;
            lineUntil = Time.time + (duration > 0f ? duration : defaultDuration);
            return true;
        }

        private void BindCharacter()
        {
            if (!character) character = FindFirstObjectByType<SharedCharacterNetworkController>();
            ObserveCharacter(character);
        }

        private void ObserveCharacter(SharedCharacterNetworkController next)
        {
            if (observedCharacter == next) return;
            if (observedCharacter)
            {
                observedCharacter.StageStateChanged -= OnStageStateChanged;
                observedCharacter.LocalJumpPressed -= AdvanceDialogue;
            }
            observedCharacter = next;
            if (observedCharacter)
            {
                observedCharacter.StageStateChanged += OnStageStateChanged;
                observedCharacter.LocalJumpPressed += AdvanceDialogue;
            }
        }

        private void AdvanceDialogue()
        {
            if (!string.IsNullOrEmpty(line)) ClearDialogue();
        }

        private void OnStageStateChanged()
        {
            if (!character) return;
            if (character.Phase == SharedGamePhase.Retrying)
            {
                ClearDialogue();
                dodgeStartedAt = float.NegativeInfinity;
                positionNpcOnNextFrame = true;
                foreach (NpcDialogueCue cue in FindObjectsByType<NpcDialogueCue>(FindObjectsInactive.Include,
                    FindObjectsSortMode.None))
                    cue.ResetForAttempt();
            }
            else if (character.Phase == SharedGamePhase.Cleared)
            {
                ClearDialogue();
            }
        }

        private void ClearDialogue()
        {
            speaker = null;
            line = null;
            lineUntil = 0f;
        }

        private void OnGUI()
        {
            bool playing = character && character.Phase == SharedGamePhase.Playing;
            if (!playing || string.IsNullOrEmpty(line)) return;

            if (speakerStyle == null)
            {
                speakerStyle = new GUIStyle(GUI.skin.label)
                {
                    font = dialogueFont,
                    fontSize = Mathf.Clamp(Screen.height / 42, 18, 27),
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(.48f, .29f, .16f) }
                };
                lineStyle = new GUIStyle(GUI.skin.label)
                {
                    font = dialogueFont,
                    fontSize = Mathf.Clamp(Screen.height / 34, 22, 34),
                    wordWrap = true,
                    normal = { textColor = new Color(.29f, .23f, .19f) }
                };
            }

            float width = Mathf.Min(Screen.width - 48f, 900f);
            var panel = new Rect((Screen.width - width) * .5f, Screen.height - 154f, width, 128f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                new Color(.74f, .48f, .32f), 0f, 17f);
            var interior = new Rect(panel.x + 3f, panel.y + 3f, panel.width - 6f, panel.height - 6f);
            GUI.DrawTexture(interior, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                new Color(1f, .96f, .86f), 0f, 14f);
            GUI.Label(new Rect(panel.x + 24f, panel.y + 12f, width - 48f, 36f), speaker, speakerStyle);
            GUI.Label(new Rect(panel.x + 24f, panel.y + 48f, width - 48f, 72f), line, lineStyle);
        }

        private void OnDestroy()
        {
            ObserveCharacter(null);
            if (Active == this) Active = null;
        }
    }
}
