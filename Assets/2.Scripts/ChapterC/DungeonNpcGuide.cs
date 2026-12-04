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
        [SerializeField] private Vector3 npcFollowOffset = new(-1.35f, 0.32f, 0f);
        [SerializeField, Min(0.5f)] private float defaultDuration = 3f;

        private SharedCharacterNetworkController observedCharacter;
        private CChapterSoloTestPlayer soloPlayer;
        private string speaker;
        private string line;
        private float lineUntil;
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
            soloPlayer = FindFirstObjectByType<CChapterSoloTestPlayer>();
            if (soloPlayer) soloPlayer.Retrying += ClearDialogue;
        }

        private void Update()
        {
            BindCharacter();
            if (!soloPlayer) soloPlayer = FindFirstObjectByType<CChapterSoloTestPlayer>();
            if (!character && !soloPlayer) return;

            bool playing = character ? character.Phase == SharedGamePhase.Playing : soloPlayer && soloPlayer.IsPlaying;
            if (!playing)
            {
                if (character && character.Phase == SharedGamePhase.Cleared || soloPlayer && soloPlayer.IsTerminal) ClearDialogue();
                return;
            }

            if (Time.unscaledTime >= lineUntil) ClearDialogue();
            if (npcActor)
            {
                Vector3 target = (character ? character.transform.position : soloPlayer.transform.position) + npcFollowOffset;
                npcActor.position = Vector3.Lerp(npcActor.position, target,
                    1f - Mathf.Exp(-8f * Time.deltaTime));
            }
        }

        /// <summary>Assigns the visible sphinx that follows beside the runner.</summary>
        public void SetNpcActor(Transform actor) => npcActor = actor;

        /// <summary>Shows a line from a trigger or another NPC interaction.</summary>
        public bool ShowDialogue(string speakerName, string message, float duration = 0f)
        {
            BindCharacter();
            if (!soloPlayer) soloPlayer = FindFirstObjectByType<CChapterSoloTestPlayer>();
            bool playing = character ? character.Phase == SharedGamePhase.Playing : soloPlayer && soloPlayer.IsPlaying;
            if (!playing || string.IsNullOrWhiteSpace(message))
                return false;

            speaker = string.IsNullOrWhiteSpace(speakerName) ? "NPC" : speakerName;
            line = message;
            lineUntil = Time.unscaledTime + (duration > 0f ? duration : defaultDuration);
            return true;
        }

        private void BindCharacter()
        {
            if (!character) character = FindFirstObjectByType<SharedCharacterNetworkController>();
            if (observedCharacter == character) return;
            if (observedCharacter) observedCharacter.StageStateChanged -= OnStageStateChanged;
            observedCharacter = character;
            if (observedCharacter) observedCharacter.StageStateChanged += OnStageStateChanged;
        }

        private void OnStageStateChanged()
        {
            if (!character) return;
            if (character.Phase == SharedGamePhase.Retrying)
            {
                ClearDialogue();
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
            bool playing = character ? character.Phase == SharedGamePhase.Playing : soloPlayer && soloPlayer.IsPlaying;
            if (!playing || string.IsNullOrEmpty(line)) return;

            if (speakerStyle == null)
            {
                speakerStyle = new GUIStyle(GUI.skin.label)
                {
                    font = dialogueFont,
                    fontSize = Mathf.Clamp(Screen.height / 42, 18, 27),
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(1f, .82f, .48f) }
                };
                lineStyle = new GUIStyle(GUI.skin.label)
                {
                    font = dialogueFont,
                    fontSize = Mathf.Clamp(Screen.height / 34, 22, 34),
                    wordWrap = true,
                    normal = { textColor = Color.white }
                };
            }

            float width = Mathf.Min(Screen.width - 48f, 900f);
            var panel = new Rect(24f, 24f, width, 132f);
            Color previousColor = GUI.color;
            GUI.color = new Color(.045f, .055f, .09f, .94f);
            GUI.Box(panel, GUIContent.none);
            GUI.color = previousColor;
            GUI.Label(new Rect(panel.x + 24f, panel.y + 12f, width - 48f, 36f), speaker, speakerStyle);
            GUI.Label(new Rect(panel.x + 24f, panel.y + 48f, width - 48f, 72f), line, lineStyle);
        }

        private void OnDestroy()
        {
            if (observedCharacter) observedCharacter.StageStateChanged -= OnStageStateChanged;
            if (soloPlayer) soloPlayer.Retrying -= ClearDialogue;
            if (Active == this) Active = null;
        }
    }
}
