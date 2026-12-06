using UnityEngine;
using System.Linq;
using JumpJumpJumpJump.Networking;

namespace JumpJumpJumpJump.ChapterC
{
    /// <summary>Activates the authored wolf patrols as the player descends through C-2's maze.</summary>
    public sealed class C2WolfChaseDirector : MonoBehaviour
    {
        [SerializeField] private WolfPatrolController wolfA;
        [SerializeField] private WolfPatrolController wolfB;
        [SerializeField] private GameObject trapDoor;
        [SerializeField] private BoxCollider2D trapDoorCollider;
        [SerializeField] private GameObject wolfBTunnel;
        [SerializeField] private GameObject wolfBExitCover;

        private SharedCharacterNetworkController character;
        private CChapterSoloTestPlayer soloPlayer;
        private bool aDetoured;
        private bool bStarted;
        private bool aReentered;
        private bool bEmerged;
        private bool pincerStarted;
        private bool wolvesStunned;
        private float stunnedAt;
        private C1JumpRefillPickup[] jumpRefills;

        private float PlayerY => character ? character.transform.position.y
            : soloPlayer ? soloPlayer.transform.position.y : float.PositiveInfinity;

        private void Awake()
        {
            if (!wolfA) wolfA = GameObject.Find("Wolf Patrol A")?.GetComponent<WolfPatrolController>();
            if (!wolfB) wolfB = GameObject.Find("Wolf Patrol B")?.GetComponent<WolfPatrolController>();
            character = FindFirstObjectByType<SharedCharacterNetworkController>();
            soloPlayer = FindFirstObjectByType<CChapterSoloTestPlayer>();
            if (character) character.StageStateChanged += OnStageStateChanged;
            if (soloPlayer) soloPlayer.Retrying += ResetForAttempt;
            jumpRefills = FindObjectsByType<C1JumpRefillPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(pickup => pickup.gameObject.scene == gameObject.scene).ToArray();
            ResetForAttempt();
        }

        private void Update()
        {
            bool playing = character ? character.Phase == SharedGamePhase.Playing : soloPlayer && soloPlayer.IsPlaying;
            if (!playing || !wolfA || !wolfB) return;
            float y = PlayerY;

            // Player descends through five alternating openings. Wolves run on their own horizontal lanes.
            if (!aDetoured && y <= 31f)
            {
                aDetoured = true;
                wolfA.HideOnRoute();
            }

            if (!bStarted && y <= 29.5f)
            {
                bStarted = true;
                wolfB.PlaceAndRun(new Vector2(5f, 28.49f), 3.5f, true);
                wolfB.ConfigureRoute(3.5f, true, true, 4f, 29.5f);
            }

            if (!aReentered && y <= 23f)
            {
                aReentered = true;
                wolfA.PlaceAndRun(new Vector2(25f, 20.49f), 4.6f, false);
                wolfA.ConfigureRoute(4.6f, false, true, .5f, 25.5f);
                if (wolfBTunnel) wolfBTunnel.SetActive(true);
            }

            if (!bEmerged && y <= 15f)
            {
                bEmerged = true;
                if (wolfBExitCover) wolfBExitCover.SetActive(false);
                wolfB.PlaceAndRun(new Vector2(5f, 12.49f), 3.8f, true);
                wolfB.ConfigureRoute(3.8f, true, true, 4.5f, 29.5f);
                if (wolfBTunnel) wolfBTunnel.SetActive(false);
            }

            if (!pincerStarted && y <= 7f)
            {
                pincerStarted = true;
                wolfA.PlaceAndRun(new Vector2(7f, 4.49f), 5.5f, true);
                wolfA.ConfigureRoute(5.5f, true, true, .5f, 29.5f);
                wolfB.PlaceAndRun(new Vector2(23f, 4.49f), 5.5f, false);
                wolfB.ConfigureRoute(5.5f, false, true, .5f, 29.5f);
            }

            if (pincerStarted && !wolvesStunned && Mathf.Abs(wolfA.Position.x - wolfB.Position.x) <= 1.25f)
            {
                wolvesStunned = true;
                stunnedAt = Time.time;
                wolfA.Stun();
                wolfB.Stun();
            }

            if (wolvesStunned && Time.time - stunnedAt >= 1.4f)
            {
                wolfA.gameObject.SetActive(false);
                wolfB.gameObject.SetActive(false);
            }
        }

        private void ResetForAttempt()
        {
            aDetoured = false;
            bStarted = false;
            aReentered = false;
            bEmerged = false;
            pincerStarted = false;
            wolvesStunned = false;

            if (wolfA)
            {
                wolfA.gameObject.SetActive(true);
                wolfA.PlaceAndRun(new Vector2(2f, 36.49f), 5.2f, true);
                wolfA.ConfigureRoute(5.2f, true, true, .5f, 25.5f);
            }
            if (wolfB)
            {
                wolfB.gameObject.SetActive(true);
                wolfB.PlaceAndRun(new Vector2(5f, 28.49f), 3.5f, true);
                wolfB.HideOnRoute();
            }
            foreach (C1JumpRefillPickup pickup in jumpRefills)
                if (pickup) pickup.ResetForAttempt();
            if (trapDoor) trapDoor.SetActive(false);
            if (trapDoorCollider) trapDoorCollider.enabled = false;
            if (wolfBTunnel) wolfBTunnel.SetActive(false);
            if (wolfBExitCover) wolfBExitCover.SetActive(true);
        }

        private void OnStageStateChanged()
        {
            if (character && character.Phase == SharedGamePhase.Retrying) ResetForAttempt();
        }

        private void OnDestroy()
        {
            if (character) character.StageStateChanged -= OnStageStateChanged;
            if (soloPlayer) soloPlayer.Retrying -= ResetForAttempt;
        }
    }
}
