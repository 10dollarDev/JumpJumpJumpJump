using System.Collections;
using UnityEngine;
using JumpJumpJumpJump.Networking;

namespace JumpJumpJumpJump.ChapterC
{
    public sealed class BossAttackDirector : MonoBehaviour
    {
        [SerializeField] private GameObject projectileWarning;
        [SerializeField] private GameObject projectileHazard;
        [SerializeField] private GameObject laserWarning;
        [SerializeField] private GameObject laserHazard;
        [SerializeField] private GameObject floorBreakWarning;
        [SerializeField] private GameObject breakableFloor;
        [SerializeField, Min(0f)] private float recoveryBeat = 0.7f;
        [SerializeField, Min(0.05f)] private float warningBeat = 0.65f;
        [SerializeField, Min(0.05f)] private float attackBeat = 0.7f;

        private SharedCharacterNetworkController character;
        private CChapterSoloTestPlayer soloPlayer;
        private Coroutine cycle;

        private void Awake()
        {
            character = FindFirstObjectByType<SharedCharacterNetworkController>();
            soloPlayer = FindFirstObjectByType<CChapterSoloTestPlayer>();
            ResetPatternObjects();
        }

        private void Update()
        {
            if (!character) character = FindFirstObjectByType<SharedCharacterNetworkController>();
            if (!soloPlayer) soloPlayer = FindFirstObjectByType<CChapterSoloTestPlayer>();
            bool playing = character ? character.Phase == SharedGamePhase.Playing : soloPlayer && soloPlayer.IsPlaying;
            if (playing && cycle == null) cycle = StartCoroutine(PlayAttackCycle());
            else if (!playing && cycle != null)
            {
                StopCoroutine(cycle);
                cycle = null;
                ResetPatternObjects();
            }
        }

        private IEnumerator PlayAttackCycle()
        {
            while (IsPlaying())
            {
                yield return new WaitForSeconds(recoveryBeat);
                if (!IsPlaying()) break;
                yield return FirePattern(projectileWarning, projectileHazard);
                if (!IsPlaying()) break;
                yield return FirePattern(laserWarning, laserHazard);
                if (!IsPlaying()) break;

                SetActive(floorBreakWarning, true);
                yield return new WaitForSeconds(warningBeat);
                SetActive(floorBreakWarning, false);
                if (!IsPlaying()) break;
                SetActive(breakableFloor, false);
                yield return new WaitForSeconds(attackBeat);
                SetActive(breakableFloor, true);
            }
            cycle = null;
            ResetPatternObjects();
        }

        private IEnumerator FirePattern(GameObject warning, GameObject hazard)
        {
            SetActive(warning, true);
            yield return new WaitForSeconds(warningBeat);
            SetActive(warning, false);
            if (!IsPlaying()) yield break;
            SetActive(hazard, true);
            yield return new WaitForSeconds(attackBeat);
            SetActive(hazard, false);
        }

        private bool IsPlaying() => character ? character.Phase == SharedGamePhase.Playing : soloPlayer && soloPlayer.IsPlaying;
        private static void SetActive(GameObject target, bool active) { if (target) target.SetActive(active); }

        private void ResetPatternObjects()
        {
            SetActive(projectileWarning, false);
            SetActive(projectileHazard, false);
            SetActive(laserWarning, false);
            SetActive(laserHazard, false);
            SetActive(floorBreakWarning, false);
            SetActive(breakableFloor, true);
        }

        private void OnDestroy()
        {
            if (cycle != null) StopCoroutine(cycle);
        }
    }
}
