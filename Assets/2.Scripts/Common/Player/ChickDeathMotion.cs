using JumpJumpJumpJump.Networking;
using UnityEngine;

// Apply the shared hop after the course pose and the final camera framing.
[DefaultExecutionOrder(11100), DisallowMultipleComponent]
[RequireComponent(typeof(SharedCharacterNetworkController))]
public sealed class ChickDeathMotion : MonoBehaviour
{
    internal const float Duration = .5f;
    [SerializeField] private SpriteRenderer chick;

    private SharedCharacterNetworkController character;
    private Camera view;
    private Transform cart;
    private Vector3 artRest, cartRest, artOrigin, cartOrigin;
    private bool animating, moveCart, offsetApplied;
    private float elapsed, height, centerY;

    private void Awake() => character = GetComponent<SharedCharacterNetworkController>();

    internal void BindFallView(Camera camera, SpriteRenderer art, Transform ridingCart)
    {
        view = camera;
        if (art) chick = art;
        cart = ridingCart;
    }

    private void Update() => RestorePose();

    private void OnDisable()
    {
        RestorePose();
        animating = false;
    }

    private void RestorePose()
    {
        if (!offsetApplied) return;
        if (chick) chick.transform.localPosition = artRest;
        if (moveCart && cart) cart.localPosition = cartRest;
        offsetApplied = false;
    }

    private void LateUpdate()
    {
        if (!character.IsDeathRetry || !chick || !chick.enabled || !chick.sprite ||
            !chick.gameObject.activeInHierarchy || chick.transform == transform)
        {
            animating = false;
            return;
        }

        if (!animating)
        {
            animating = true;
            elapsed = 0f;
            artOrigin = chick.transform.position;
            Bounds bounds = chick.bounds;
            height = bounds.size.y;
            centerY = bounds.center.y;
            moveCart = character.IsFallRetry && cart && Mathf.Abs(cart.position.x - artOrigin.x) < 2f
                && Mathf.Abs(cart.position.y - artOrigin.y) < 2f;
            if (moveCart) cartOrigin = cart.position;
        }

        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / Duration);
        float? bottom = character.IsFallRetry && view && view.orthographic
            ? view.transform.position.y - view.orthographicSize : (float?)null;
        Vector3 offset = Vector3.up * HopOffset(t, height, centerY, bottom);
        artRest = chick.transform.localPosition;
        chick.transform.position = artOrigin + offset;
        if (moveCart && cart)
        {
            cartRest = cart.localPosition;
            cart.position = cartOrigin + offset;
        }
        offsetApplied = true;
    }

    internal static float HopOffset(float t, float height, float center, float? bottom)
    {
        // Keep the original chapter 1 hit arc and its time to peak.
        if (!bottom.HasValue) return height * t * (1.8f - 3.4f * t);
        const float peakTime = 1.8f / (2f * 3.4f);
        // A deep kill zone can trigger after the entire sprite has left the screen.
        float hidden = bottom.Value - height * .5f;
        float start = Mathf.Max(center, hidden);
        float peak = Mathf.Max(start + height * .9f * peakTime, bottom.Value + height * .75f);
        float end = Mathf.Min(start - 1.6f * height, hidden - .3f);
        bool rising = t < peakTime;
        float u = (t - peakTime) / (rising ? peakTime : 1f - peakTime);
        return peak + ((rising ? start : end) - peak) * u * u - center;
    }
}
