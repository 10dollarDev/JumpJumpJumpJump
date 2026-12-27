using JumpJumpJumpJump.Networking;
using UnityEngine;

// All renderers are authored in the chapter scene. Only their visual state is animated.
[DisallowMultipleComponent]
public sealed class Stage01FarmEffects : MonoBehaviour
{
    [SerializeField] private SharedCharacterNetworkController character;
    [SerializeField] private SpriteRenderer chick;
    [SerializeField] private SpriteRenderer[] dust;
    [SerializeField] private SpriteRenderer[] recovery;

    private struct Burst
    {
        public Color tint;
        public Vector3 origin;
        public Vector2 drift;
        public float elapsed, duration, startWidth, growth, opacity;
    }

    private JumpPermissionManager permissions;
    private PlayerJump jump;
    private JumpPermissionPickup[] pickups;
    private SpriteRenderer[] badgeArt;
    private Vector3[] badgeRest;
    private Burst[] dustBursts, recoveryBursts;
    private int nextDust, nextRecovery;

    private bool Playing => character && character.Phase == SharedGamePhase.Playing;

    private void OnEnable()
    {
        if (!character || !chick) { enabled = false; return; }
        permissions = character.GetComponent<JumpPermissionManager>();
        jump = character.GetComponent<PlayerJump>();
        if (permissions) permissions.JumpVisualApproved += ShowJump;
        if (jump) jump.LandingVisual += ShowLanding;
        character.StageStateChanged += ResetIfStopped;
        pickups = FindObjectsByType<JumpPermissionPickup>(FindObjectsSortMode.None);
        badgeArt = new SpriteRenderer[pickups.Length];
        badgeRest = new Vector3[pickups.Length];
        for (int i = 0; i < pickups.Length; i++)
        {
            var pickup = pickups[i];
            if (pickup.gameObject.scene != gameObject.scene) continue;
            pickup.CollectedVisual += ShowRecovery;
            var art = pickup.VisualArt;
            if (!art || art.transform == pickup.transform) continue;
            badgeArt[i] = art;
            badgeRest[i] = art.transform.localPosition;
        }
        dustBursts = new Burst[dust.Length];
        recoveryBursts = new Burst[recovery.Length];
        HideAll();
    }

    private void OnDisable()
    {
        RestoreChick();
        celebrating = false;
        FloatBadges(false);
        if (permissions) permissions.JumpVisualApproved -= ShowJump;
        if (jump) jump.LandingVisual -= ShowLanding;
        if (character) character.StageStateChanged -= ResetIfStopped;
        if (pickups != null)
            foreach (var pickup in pickups)
                if (pickup) pickup.CollectedVisual -= ShowRecovery;
        HideAll();
    }

    private void ResetIfStopped()
    {
        if (!Playing && character.Phase != SharedGamePhase.Cleared) HideAll();
    }

    private void HideAll()
    {
        if (dust != null)
            foreach (var renderer in dust) if (renderer) renderer.enabled = false;
        if (recovery != null)
            foreach (var renderer in recovery) if (renderer) renderer.enabled = false;
    }

    private void ShowJump()
    {
        if (!Playing || dustBursts == null) return;
        var b = chick.bounds;
        float width = b.size.x;
        var position = new Vector3(b.center.x, b.min.y + b.size.y * 0.12f, b.center.z);
        Emit(dust, dustBursts, ref nextDust, Color.white, position, new Vector2(0, width * 0.09f),
            width * 0.42f, 0.22f, 0.55f, 0.8f);
    }

    private void ShowLanding(Vector2 bodyPosition)
    {
        if (!Playing || dustBursts == null) return;
        var b = chick.bounds;
        Vector3 offset = new Vector3(b.center.x, b.min.y + b.size.y * 0.08f, b.center.z) - character.transform.position;
        Vector3 position = (Vector3)bodyPosition + offset;
        for (int side = -1; side <= 1; side += 2)
        {
            Emit(dust, dustBursts, ref nextDust, Color.white,
                position + Vector3.right * (side * b.size.x * 0.16f),
                new Vector2(side * 0.39f, 0.08f) * b.size.x,
                b.size.x * 0.32f, 0.28f, 0.55f, 0.84f);
        }
    }

    private void ShowRecovery(SpriteRenderer source)
    {
        if (!Playing || recoveryBursts == null || !source || !source.sprite) return;
        var b = source.bounds;
        var pickup = source.GetComponentInParent<JumpPermissionPickup>();
        Color tint = pickup ? pickup.VisualTint : Color.white;
        Sparkles(b.center, b.size.x, tint);
    }

    private void Sparkles(Vector3 center, float size, Color tint)
    {
        for (int i = -1; i <= 1; i++)
        {
            var drift = new Vector2(i * 0.68f, i == 0 ? 0.92f : 0.45f) * size;
            Emit(recovery, recoveryBursts, ref nextRecovery, i == 0 ? Color.white : tint,
                center + (Vector3)drift * 0.22f, drift, size * 0.36f, 0.38f, -0.64f, 1f);
        }
    }

    private static void Emit(SpriteRenderer[] slots, Burst[] bursts, ref int next, Color tint,
        Vector3 origin, Vector2 drift, float width, float duration, float growth, float opacity)
    {
        if (slots.Length == 0 || width <= 0) return;
        int index = next++ % slots.Length;
        var renderer = slots[index];
        if (!renderer) return;
        if (!renderer.sprite) return;
        bursts[index] = new Burst
        {
            tint = tint, origin = origin, drift = drift, startWidth = width, duration = duration,
            growth = growth, opacity = opacity
        };
        renderer.enabled = true;
        Draw(renderer, bursts[index], 0f);
    }

    private void FloatBadges(bool animate)
    {
        if (badgeArt == null) return;
        for (int i = 0; i < badgeArt.Length; i++)
        {
            var art = badgeArt[i];
            if (!art) continue;
            float phase = Time.time * 3.2f + art.transform.position.x;
            float height = animate ? 0.035f * (1f + Mathf.Sin(phase)) : 0f;
            art.transform.localPosition = badgeRest[i] + Vector3.up * height;
        }
    }

    private bool celebrating, movingChick;
    private Vector3 restPosition;
    private float motionTime;
    private SharedGamePhase motionPhase;

    private void RestoreChick()
    {
        if (movingChick && chick) chick.transform.localPosition = restPosition;
        movingChick = false;
    }

    private void AnimateResult(bool clear)
    {
        if (!character || !chick || chick.transform == character.transform) return;
        bool failed = character.Phase == SharedGamePhase.Retrying && !character.IsFallRetry;
        if (!failed && !clear)
        {
            RestoreChick();
            return;
        }
        if (!movingChick || motionPhase != character.Phase)
        {
            RestoreChick();
            restPosition = chick.transform.localPosition;
            motionTime = 0f;
            motionPhase = character.Phase;
            movingChick = true;
        }
        motionTime += Time.deltaTime;
        float t = Mathf.Clamp01(motionTime / (failed ? 0.5f : 0.43f));
        float lift = failed ? t * (1.8f - 3.4f * t) : 1.6f * t * (1f - t);
        chick.transform.localPosition = restPosition;
        chick.transform.position += Vector3.up * (lift * chick.bounds.size.y);
    }

    private void LateUpdate()
    {
        FloatBadges(Playing);
        bool clear = character && character.Phase == SharedGamePhase.Cleared;
        AnimateResult(clear);
        if (clear && !celebrating)
        {
            HideAll();
            Sparkles(chick.bounds.center, chick.bounds.size.x, new Color(1f, 0.79f, 0.23f));
        }
        celebrating = clear;
        if (!Playing && !clear) { HideAll(); return; }
        Tick(dust, dustBursts);
        Tick(recovery, recoveryBursts);
    }

    private static void Tick(SpriteRenderer[] slots, Burst[] bursts)
    {
        if (bursts == null) return;
        for (int i = 0; i < slots.Length; i++)
        {
            var renderer = slots[i];
            if (!renderer || !renderer.enabled) continue;
            bursts[i].elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(bursts[i].elapsed / bursts[i].duration);
            if (t >= 1f) renderer.enabled = false;
            else Draw(renderer, bursts[i], t);
        }
    }

    private static void Draw(SpriteRenderer renderer, Burst burst, float t)
    {
        float eased = 1f - (1f - t) * (1f - t);
        renderer.transform.position = burst.origin + (Vector3)(burst.drift * eased);
        float scale = burst.startWidth * (1f + burst.growth * eased) / renderer.sprite.bounds.size.x;
        renderer.transform.localScale = new Vector3(scale, scale, 1f);
        renderer.color = burst.tint * new Color(1f, 1f, 1f, burst.opacity * (1f - t));
    }
}
