using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JumpJumpJumpJump.ChapterC
{
    /// <summary>Local retry/clear lifecycle for the network-free Chapter C test character.</summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(PlayerTestMove), typeof(PlayerTestJump))]
    public sealed class CChapterSoloTestPlayer : MonoBehaviour
    {
        public static CChapterSoloTestPlayer Active { get; private set; }

        private Rigidbody2D body;
        private PlayerTestMove movement;
        private PlayerTestJump jump;
        private Vector2 startPosition;
        private bool terminal;
        private float terminalUntil;

        public bool IsPlaying => !terminal || Time.time >= terminalUntil;
        public bool IsTerminal => terminal && Time.time >= terminalUntil;
        public event System.Action Retrying;

        private void Awake()
        {
            Active = this;
            body = GetComponent<Rigidbody2D>();
            movement = GetComponent<PlayerTestMove>();
            jump = GetComponent<PlayerTestJump>();
            startPosition = body.position;
        }

        private void Update()
        {
            if (IsTerminal && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
                Restart();
            if (terminal && Time.time >= terminalUntil) Restart();
        }

        public void Fail()
        {
            if (terminal) return;
            terminal = true;
            terminalUntil = Time.time + .65f;
            StopRunner();
            StartCoroutine(RestartAfterBeat());
        }

        public void Clear()
        {
            if (terminal) return;
            terminal = true;
            terminalUntil = Time.time + 999999f;
            StopRunner();
        }

        public void Restart()
        {
            terminal = false;
            movement.SetGameplayEnabled(true);
            jump.SetGameplayEnabled(true);
            body.position = startPosition;
            body.linearVelocity = Vector2.zero;
            movement.ResetMovement();
            jump.ResetForStageRestart();
            Retrying?.Invoke();
        }

        private void StopRunner()
        {
            movement.SetGameplayEnabled(false);
            jump.SetGameplayEnabled(false);
        }

        private IEnumerator RestartAfterBeat()
        {
            yield return new WaitForSeconds(.65f);
            if (terminal && Time.time < terminalUntil + .1f) Restart();
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
        }

        private void OnGUI()
        {
            GUI.Label(new Rect(18f, Screen.height - 38f, 700f, 24f),
                IsTerminal ? "Stage cleared  |  R: retry" : "Auto-run  |  Jump 4 times per attempt  |  R: retry",
                new GUIStyle(GUI.skin.label) { fontSize = 18, normal = { textColor = Color.white } });
        }
    }
}
