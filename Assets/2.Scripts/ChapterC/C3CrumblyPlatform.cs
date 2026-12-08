using System.Collections;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    /// <summary>Collapses a C-3 ledge shortly after the runner lands on it.</summary>
    [RequireComponent(typeof(Collider2D))]
    public sealed class C3CrumblyPlatform : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float warningTime = 0.45f;
        [SerializeField, Min(0f)] private float resetTime = 2f;

        private Collider2D platformCollider;
        private Renderer[] visuals;
        private Vector3 startPosition;
        private bool collapsing;

        private void Awake()
        {
            platformCollider = GetComponent<Collider2D>();
            visuals = GetComponentsInChildren<Renderer>(true);
            startPosition = transform.position;
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (collapsing || collision.contactCount == 0 || collision.GetContact(0).normal.y < 0.5f) return;
            StartCoroutine(Collapse());
        }

        private IEnumerator Collapse()
        {
            collapsing = true;
            yield return new WaitForSeconds(warningTime);
            platformCollider.enabled = false;
            foreach (Renderer visual in visuals) visual.enabled = false;
            yield return new WaitForSeconds(resetTime);
            transform.position = startPosition;
            foreach (Renderer visual in visuals) visual.enabled = true;
            platformCollider.enabled = true;
            collapsing = false;
        }
    }
}
