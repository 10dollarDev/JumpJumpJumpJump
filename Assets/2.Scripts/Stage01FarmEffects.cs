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
        public Vector3 origin;
        public Vector2 drift;
        public float elapsed, duration, startWidth, growth, opacity;
    }

    private JumpPermissionManager permissions;
    private PlayerJump jump;
    private JumpPermissionPickup[] pickups;
    private Burst[] dustBursts, recoveryBursts;
    private int nextDust, nextRecovery;

    private bool Playing => character && character.Phase == SharedGamePhase.Playing;

    private void OnEnable()
    {
        if (!character || !chick) return;
        permissions = character.GetComponent<JumpPermissionManager>();
        jump = character.GetComponent<PlayerJump>();
        if (permissions) permissions.JumpVisualApproved += ShowJump;
        if (jump) jump.LandingVisual += ShowLanding;
        character.StageStateChanged += ResetIfStopped;
        pickups = FindObjectsByType<JumpPermissionPickup>(FindObjectsSortMode.None);
        foreach (var pickup in pickups)
            if (pickup.gameObject.scene == gameObject.scene) pickup.CollectedVisual += ShowRecovery;
        dustBursts = new Burst[dust.Length];
        recoveryBursts = new Burst[recovery.Length];
        HideAll();
    }

    private void OnDisable()
    {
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
        if (!Playing) HideAll();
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
        Emit(dust, dustBursts, ref nextDust, null, position, new Vector2(0, -width * 0.1f),
            width * 0.54f, 0.26f, 0.52f, 0.77f);
    }

    private void ShowLanding(Vector2 bodyPosition)
    {
        if (!Playing || dustBursts == null) return;
        var b = chick.bounds;
        Vector3 offset = new Vector3(b.center.x, b.min.y + b.size.y * 0.08f, b.center.z) - character.transform.position;
        Vector3 position = (Vector3)bodyPosition + offset;
        Emit(dust, dustBursts, ref nextDust, null, position, Vector2.zero,
            b.size.x * 0.72f, 0.32f, 0.65f, 0.85f);
    }

    private void ShowRecovery(SpriteRenderer source)
    {
        if (!Playing || recoveryBursts == null || !source || !source.sprite) return;
        var b = source.bounds;
        Emit(recovery, recoveryBursts, ref nextRecovery, source.sprite, b.center,
            new Vector2(0, b.size.y * 0.42f), b.size.x, 0.34f, 0.24f, 0.94f);
    }

    private static void Emit(SpriteRenderer[] slots, Burst[] bursts, ref int next, Sprite sprite,
        Vector3 origin, Vector2 drift, float width, float duration, float growth, float opacity)
    {
        if (slots.Length == 0 || width <= 0) return;
        int index = next++ % slots.Length;
        var renderer = slots[index];
        if (!renderer) return;
        if (sprite) renderer.sprite = sprite;
        if (!renderer.sprite) return;
        bursts[index] = new Burst
        {
            origin = origin, drift = drift, startWidth = width, duration = duration,
            growth = growth, opacity = opacity
        };
        renderer.enabled = true;
        Draw(renderer, bursts[index], 0f);
    }

    private void LateUpdate()
    {
        if (!Playing) { HideAll(); return; }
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
        renderer.color = new Color(1f, 1f, 1f, burst.opacity * (1f - t));
    }
}
