using Unity.Netcode;
using UnityEngine;
using UnityEngine.Serialization;

[RequireComponent(typeof(NetworkObject), typeof(Collider2D))]
public class JumpPermissionPickup : NetworkBehaviour
{
    [SerializeField, Tooltip("켜면 모든 참가자의 점프권을 각자의 상한까지 회복")]
    private bool wholeTeam;

    [SerializeField, FormerlySerializedAs("playerIndex"), Tooltip("인원별 색 변환 전 배치 색상")]
    private JumpPlayerColor assignedColor;

    [SerializeField, Min(0.1f), Tooltip("획득 시점부터 원래 위치에 다시 나타나기까지 기다릴 초")]
    private float respawnSeconds = 3f;

    [SerializeField, Tooltip("팀 회복 오브젝트의 표시 색상")]
    private Color teamColor = new(0.2f, 0.93f, 0.9f);

    [SerializeField, Tooltip("개인 회복 아이템의 색상별 그림을 표시하는 SpriteRenderer")]
    private SpriteRenderer badgeArt;

    [SerializeField, Tooltip("빨강, 파랑, 노랑, 초록 순서로 배치하는 개인 회복 그림")]
    private Sprite[] badgeSprites;

    private readonly NetworkVariable<bool> isCollected = new(false);
    private readonly NetworkVariable<JumpPlayerColor> effectiveColor = new(JumpPlayerColor.Red);
    private Collider2D pickupCollider;
    private Renderer[] childRenderers;
    private SpriteRenderer[] colorRenderers;
    private double respawnAt;
    private bool localPlaytest;
    private bool localCollected;
    public event System.Action<SpriteRenderer> CollectedVisual;
    private bool CanManagePickup => localPlaytest || (IsSpawned && IsServer);
    private bool IsCollected => localPlaytest ? localCollected : isCollected.Value;

    // 같은 씬의 공유 캐릭터가 닿았는지 Trigger에서 확인합니다.
    private void Awake()
    {
        pickupCollider = GetComponent<Collider2D>();
        pickupCollider.isTrigger = true;
        childRenderers = GetComponentsInChildren<Renderer>(true);
        colorRenderers = GetComponentsInChildren<SpriteRenderer>(true);
    }

    public override void OnNetworkSpawn()
    {
        isCollected.OnValueChanged += OnCollectedChanged;
        effectiveColor.OnValueChanged += OnColorChanged;
        if (IsServer)
        {
            // 단독 테스트에서 캐릭터와 아이템의 스폰 순서가 달라도 초기 색을 맞춥니다.
            var manager = FindFirstObjectByType<JumpPermissionManager>();
            ResetForAttempt(manager && manager.PlayerCount >= 2 ? manager.PlayerCount : 4);
        }
        ApplyCollectedState(isCollected.Value);
        ApplyColor(effectiveColor.Value);
    }

    public override void OnNetworkDespawn()
    {
        isCollected.OnValueChanged -= OnCollectedChanged;
        effectiveColor.OnValueChanged -= OnColorChanged;
    }

    // 획득한 순간부터 재등장 시간을 셉니다. 해당 점프권을 쓰는 시점과는 별개입니다.
    private void Update()
    {
        if (!CanManagePickup || !IsCollected || Time.timeAsDouble < respawnAt) return;
        SetCollected(false);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!CanManagePickup || IsCollected) return;

        var manager = other.GetComponentInParent<JumpPermissionManager>();
        if (!manager || manager.gameObject.scene != gameObject.scene
            || (manager.TryGetComponent<PlayerJump>(out var jump) && !jump.AcceptsStageTrigger(other))
            || !manager.TryRecover(wholeTeam, assignedColor)) return;

        respawnAt = Time.timeAsDouble + Mathf.Max(0.1f, respawnSeconds);
        SetCollected(true);
    }

    // 새 시도에서는 남은 대기 시간을 버리고 실제 보상 대상과 같은 색으로 즉시 복원합니다.
    public void ResetForAttempt(int playerCount, bool enableLocalPlaytest = false)
    {
        localPlaytest = enableLocalPlaytest;
        if (!CanManagePickup) return;
        respawnAt = 0d;
        var color = JumpPermissionManager.ResolveRecoveryColor(assignedColor, playerCount);
        if (localPlaytest) ApplyColor(color);
        else effectiveColor.Value = color;
        SetCollected(false);
    }

    private void SetCollected(bool collected)
    {
        if (localPlaytest)
        {
            bool acquired = collected && !localCollected;
            localCollected = collected;
            if (acquired) NotifyCollectedVisual();
            ApplyCollectedState(collected);
        }
        else isCollected.Value = collected;
    }

    private void OnCollectedChanged(bool previous, bool current)
    {
        if (!previous && current) NotifyCollectedVisual();
        ApplyCollectedState(current);
    }

    internal Color VisualTint { get; private set; }

    internal SpriteRenderer VisualArt
    {
        get
        {
            SpriteRenderer art = badgeArt && badgeArt.sprite ? badgeArt : null;
            if (!art)
                foreach (SpriteRenderer candidate in colorRenderers ??= GetComponentsInChildren<SpriteRenderer>(true))
                    if (candidate && candidate.sprite && (!art || candidate.sortingOrder > art.sortingOrder))
                        art = candidate;
            return art;
        }
    }

    private void NotifyCollectedVisual()
    {
        if (CollectedVisual != null && VisualArt is SpriteRenderer art) CollectedVisual.Invoke(art);
    }

    private void OnColorChanged(JumpPlayerColor previous, JumpPlayerColor current) => ApplyColor(current);

    private void ApplyCollectedState(bool collected)
    {
        pickupCollider.enabled = !collected;
        foreach (Renderer childRenderer in childRenderers) childRenderer.enabled = !collected;
    }

    private void ApplyColor(JumpPlayerColor color)
    {
        Color tint = wholeTeam ? teamColor : JumpPermissionManager.GetPlayerColor(color);
        VisualTint = tint;
        foreach (SpriteRenderer sprite in colorRenderers) sprite.color = tint;
        UpdateBadgeArt(color);
    }

    // 색이 들어 있는 원본 그림을 골라 사용합니다.
    private bool UpdateBadgeArt(JumpPlayerColor color)
    {
        int index = (int)color;
        if (wholeTeam || !badgeArt || badgeSprites == null || index < 0 || index >= badgeSprites.Length)
            return false;

        Sprite sprite = badgeSprites[index];
        if (!sprite || (badgeArt.sprite == sprite && badgeArt.color == Color.white)) return false;
        badgeArt.sprite = sprite;
        badgeArt.color = Color.white;
        return true;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        // 씬을 읽거나 Inspector에서 색을 바꾼 뒤 에디터 메인 스레드에서 그림을 갱신합니다.
        UnityEditor.EditorApplication.delayCall -= RefreshAssignedColorPreview;
        UnityEditor.EditorApplication.delayCall += RefreshAssignedColorPreview;
    }

    private void RefreshAssignedColorPreview()
    {
        if (!this || Application.isPlaying || !gameObject.scene.IsValid()) return;
        if (UpdateBadgeArt(assignedColor)) UnityEditor.SceneView.RepaintAll();
    }
#endif
}
