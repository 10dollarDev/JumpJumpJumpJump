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
        [SerializeField] private Transform phaseProgress;
        [SerializeField] private GameObject weakPoint;
        [SerializeField] private float stageLength = 160f;
        [SerializeField, Min(0.1f)] private float weakPointBeat = 2.5f;

        private SharedCharacterNetworkController character;
        private CChapterSoloTestPlayer soloPlayer;
        private Coroutine cycle;
        private int currentPhase = -1;
        private bool phaseWeakPointShown;
        private static readonly float[] BreakPoints = { 25f, 55.5f, 66.5f, 127f, 133f, 139f };
        private static readonly float[] LaserHeights = { -0.1f, 1.5f, 0.7f };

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
            if (playing) UpdatePhase();
            if (playing && cycle == null) cycle = StartCoroutine(PlayAttackCycle());
            else if (!playing && cycle != null)
            {
                StopCoroutine(cycle);
                cycle = null;
                currentPhase = -1;
                ResetPatternObjects();
            }
        }

        private IEnumerator PlayAttackCycle()
        {
            while (IsPlaying())
            {
                PositionAttackObjects();
                yield return new WaitForSeconds(recoveryBeat);
                if (!IsPlaying()) break;
                int phase = GetPhase();
                if (phase == 2)
                {
                    yield return FireLaserSequence();
                }
                else if (phase == 3)
                {
                    yield return FireCombinedAttack();
                }
                else
                {
                    yield return FireProjectileVolley(phase == 0 ? 3 : 5);
                    if (IsPlaying()) yield return BreakFloor();
                }

                if (!IsPlaying()) break;
                phase = GetPhase();
                if (!phaseWeakPointShown && phase >= 0 && phase < 4 && phaseProgress && phaseProgress.position.x >= (phase + 1) * stageLength / 4f - 2f)
                {
                    phaseWeakPointShown = true;
                    SetActive(weakPoint, true);
                    yield return new WaitForSeconds(weakPointBeat);
                    SetActive(weakPoint, false);
                }
            }
            cycle = null;
            ResetPatternObjects();
        }

        private IEnumerator FireProjectileVolley(int shots)
        {
            SetActive(projectileWarning, true);
            yield return new WaitForSeconds(warningBeat);
            SetActive(projectileWarning, false);
            if (!IsPlaying()) yield break;
            for (int i = 0; i < shots && IsPlaying(); i++)
            {
                SetActive(projectileHazard, true);
                yield return new WaitForSeconds(0.14f);
                SetActive(projectileHazard, false);
                if (i + 1 < shots) yield return new WaitForSeconds(0.26f);
            }
        }

        private IEnumerator BreakFloor()
        {
            SetActive(floorBreakWarning, true);
            yield return new WaitForSeconds(0.8f);
            SetActive(floorBreakWarning, false);
            if (!IsPlaying()) yield break;
            SetActive(breakableFloor, false);
            yield return new WaitForSeconds(attackBeat);
            SetActive(breakableFloor, true);
        }

        private IEnumerator FireCombinedAttack()
        {
            SetActive(projectileWarning, true);
            SetActive(floorBreakWarning, true);
            yield return new WaitForSeconds(0.8f);
            SetActive(projectileWarning, false);
            SetActive(floorBreakWarning, false);
            if (!IsPlaying()) yield break;
            SetActive(projectileHazard, true);
            SetActive(breakableFloor, false);
            yield return new WaitForSeconds(attackBeat);
            SetActive(projectileHazard, false);
            SetActive(breakableFloor, true);
        }

        private IEnumerator FireLaserSequence()
        {
            for (int i = 0; i < LaserHeights.Length && IsPlaying(); i++)
            {
                float y = LaserHeights[i];
                if (laserWarning) laserWarning.transform.position = new Vector3(phaseProgress.position.x + 7f, y, 0f);
                if (laserHazard) laserHazard.transform.position = new Vector3(phaseProgress.position.x + 7f, y, 0f);
                Quaternion laserRotation = Quaternion.Euler(0f, 0f, i == 2 ? -12f : 0f);
                if (laserWarning) laserWarning.transform.rotation = laserRotation;
                if (laserHazard) laserHazard.transform.rotation = laserRotation;
                SetActive(laserWarning, true);
                yield return new WaitForSeconds(1f);
                SetActive(laserWarning, false);
                if (!IsPlaying()) yield break;
                SetActive(laserHazard, true);
                yield return new WaitForSeconds(0.6f);
                SetActive(laserHazard, false);
                if (laserWarning) laserWarning.transform.rotation = Quaternion.identity;
                if (laserHazard) laserHazard.transform.rotation = Quaternion.identity;
                if (i + 1 < LaserHeights.Length) yield return new WaitForSeconds(0.3f);
            }
        }

        private bool IsPlaying() => character ? character.Phase == SharedGamePhase.Playing : soloPlayer && soloPlayer.IsPlaying;
        private int GetPhase() => phaseProgress ? Mathf.Clamp(Mathf.FloorToInt(phaseProgress.position.x / (stageLength / 4f)), 0, 3) : 0;
        private void PositionAttackObjects()
        {
            if (!phaseProgress) return;
            float playerX = phaseProgress.position.x;
            int phase = GetPhase();
            if (projectileWarning) projectileWarning.transform.position = new Vector3(playerX + 8f, 1.4f, 0f);
            if (projectileHazard) projectileHazard.transform.position = new Vector3(playerX + 8f, 1.4f, 0f);
            if (laserWarning) laserWarning.transform.position = new Vector3(playerX + 7f, 0.5f, 0f);
            if (laserHazard) laserHazard.transform.position = new Vector3(playerX + 7f, 0.5f, 0f);
            if (phaseProgress && floorBreakWarning && breakableFloor)
            {
                float targetX = playerX + 12f;
                if (phase == 0) targetX = 25f;
                else if (phase == 1 || phase == 3)
                {
                    float best = float.MaxValue;
                    foreach (float point in BreakPoints)
                        if (point >= playerX - 1f && point - playerX < best) { best = point - playerX; targetX = point; }
                }
                floorBreakWarning.transform.position = new Vector3(targetX, -1.12f, 0f);
                breakableFloor.transform.position = new Vector3(targetX, -1.5f, 0f);
            }
        }
        private void UpdatePhase()
        {
            int phase = GetPhase();
            if (phase == currentPhase) return;
            currentPhase = phase;
            phaseWeakPointShown = false;
            if (weakPoint) weakPoint.SetActive(false);
            if (projectileHazard) projectileHazard.transform.localScale = new Vector3(phase == 0 ? 3f : phase == 1 ? 5f : 6f, 0.45f, 1f);
            if (laserHazard) laserHazard.transform.localScale = phase < 2 ? new Vector3(14f, 0.35f, 1f) : new Vector3(18f, phase == 2 ? 0.4f : 0.65f, 1f);
            recoveryBeat = phase == 3 ? 0.5f : phase == 2 ? 0.6f : 0.7f;
        }
        private static void SetActive(GameObject target, bool active) { if (target) target.SetActive(active); }

        private void ResetPatternObjects()
        {
            SetActive(projectileWarning, false);
            SetActive(projectileHazard, false);
            SetActive(laserWarning, false);
            SetActive(laserHazard, false);
            if (laserWarning) laserWarning.transform.rotation = Quaternion.identity;
            if (laserHazard) laserHazard.transform.rotation = Quaternion.identity;
            SetActive(floorBreakWarning, false);
            SetActive(breakableFloor, true);
            SetActive(weakPoint, false);
        }

        private void OnDestroy()
        {
            if (cycle != null) StopCoroutine(cycle);
        }
    }
}
