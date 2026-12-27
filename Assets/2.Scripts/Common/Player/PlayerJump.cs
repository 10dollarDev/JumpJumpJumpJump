using System;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(NetworkObject))]
public class PlayerJump : NetworkBehaviour
{
    [SerializeField, Min(0f)]
    private float jumpVelocity = 8f;

    [SerializeField, Min(0f)]
    private float jumpHoldAcceleration = 12f;

    [SerializeField, Min(0.01f)]
    private float maxJumpHoldTime = 0.3f;

    [SerializeField, Min(1f)]
    private float fallGravityMultiplier = 1.6f;

    [SerializeField, Range(0f, 1f)]
    private float jumpReleaseVelocityMultiplier = 0.55f;

    [SerializeField]
    private LayerMask groundLayers = ~0;

    [SerializeField] private CircleCollider2D hitCollider;
    [SerializeField] private CircleCollider2D terrainCollider;

    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private readonly ContactPoint2D[] groundContacts = new ContactPoint2D[16];
    private float baseGravityScale;
    private JumpHold hold;
    private bool airborneFromJump;
    private bool visualWasFalling;
    private bool gameplayEnabled = true;
    private bool HasJumpAuthority => IsSpawned && IsServer;
    public event Action<bool> JumpStarted;
    public event Action<Vector2> LandingVisual;
    internal float JumpVelocity => jumpVelocity;
    internal float JumpHoldAcceleration => jumpHoldAcceleration;
    internal float MaxJumpHoldTime => maxJumpHoldTime;
    internal float FallGravityMultiplier => fallGravityMultiplier;
    internal float JumpReleaseVelocityMultiplier => jumpReleaseVelocityMultiplier;
    internal float BaseGravityScale => baseGravityScale;
    internal CircleCollider2D TerrainCollider => terrainCollider;
    internal Collider2D BodyCollider => bodyCollider;
    internal Collider2D InteractionCollider => terrainCollider && terrainCollider.enabled && hitCollider ? hitCollider : bodyCollider;
    internal bool AcceptsStageTrigger(Collider2D other) => InteractionCollider == bodyCollider || other == hitCollider;

    // 공유 캐릭터의 물리와 충돌 컴포넌트를 확보합니다.
    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        baseGravityScale = body.gravityScale;
        // Scenes with their own body shape or network controller keep that shape.
        if (hitCollider && hitCollider.enabled && terrainCollider &&
            TryGetComponent<SharedCharacterNetworkController>(out _))
        {
            hitCollider.isTrigger = true;
            terrainCollider.enabled = true;
            bodyCollider = terrainCollider;
            return;
        }
        foreach (var shape in GetComponents<Collider2D>())
        {
            if (!shape.enabled || shape.isTrigger) continue;
            bodyCollider = shape;
            break;
        }
    }

    // 실제 착지는 공중 연속 점프 상태만 끝냅니다. 보유량은 그대로 둡니다.
    private void FixedUpdate()
    {
        if (!gameplayEnabled || !HasJumpAuthority)
            return;

        bool grounded = (airborneFromJump || LandingVisual != null) && IsGrounded();
        if (LandingVisual != null)
        {
            if (grounded && visualWasFalling)
            {
                LandingVisualRpc(body.position);
            }
            if (grounded) visualWasFalling = false;
            else if (body.linearVelocity.y < -0.3f) visualWasFalling = true;
        }
        if (airborneFromJump && grounded) airborneFromJump = false;
        UpdateJumpHold();
        UpdateGravity();
    }

    // HUD 표시와 실제 점프 판정에 같은 접지·체공 조건을 사용합니다.
    internal System.Func<bool> StageAllowsJump { get; set; }

    public bool CanJumpFromCurrentState() => (StageAllowsJump?.Invoke() ?? true) && gameplayEnabled && (airborneFromJump || IsGrounded());

    // 승인된 참가자의 점프를 실행하고 해당 참가자를 누르기 유지의 소유자로 기록합니다.
    public bool TryJumpFromPermission(int playerIndex)
    {
        // 발판에서 걸어 떨어졌다면 새로 뛰지 못합니다. 실제 점프로 시작한 체공 중에는 허용합니다.
        if (!HasJumpAuthority || !CanJumpFromCurrentState()) return false;

        Vector2 velocity = body.linearVelocity;
        bool chainedWhileRising = airborneFromJump && velocity.y > 0.01f;
        velocity.y = jumpVelocity;
        body.linearVelocity = velocity;

        hold = new JumpHold(this);
        hold.Begin(playerIndex);
        airborneFromJump = true;
        JumpStarted?.Invoke(chainedWhileRising);
        return true;
    }

    // 현재 점프를 시작한 참가자가 키를 떼었을 때만 상승 유지와 상승 속도를 종료합니다.
    public void ReleaseJumpForPlayer(int playerIndex)
    {
        if (!HasJumpAuthority || !hold.IsHeldBy(playerIndex)) return;
        Vector2 velocity = body.linearVelocity;
        hold.Release(playerIndex, ref velocity.y);
        body.linearVelocity = velocity;
    }

    // Reuse the normal jump state after a monster stomp or a rail launch.
    internal void Bounce(float upwardSpeed)
    {
        if (!HasJumpAuthority) return;
        hold.Reset();
        body.linearVelocityY = upwardSpeed;
        airborneFromJump = true;
    }

    internal bool AllowUphillContact { get; set; }

    public bool IsGrounded()
    {
        if (bodyCollider == null || (body.linearVelocity.y > 0.01f && !AllowUphillContact))
            return false;

        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(groundLayers);
        int count = bodyCollider.GetContacts(filter, groundContacts);
        for (int i = 0; i < count; i++)
        {
            ContactPoint2D contact = groundContacts[i];
            // 일방통행 발판을 통과하는 동안 비활성화된 접점은 착지로 보지 않습니다.
            if (!contact.enabled || contact.normal.y <= 0.5f) continue;
            if (AllowUphillContact && Vector2.Dot(body.linearVelocity, contact.normal) > .1f) continue;
            return true;
        }

        return false;
    }

    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    private void LandingVisualRpc(Vector2 position) => LandingVisual?.Invoke(position);

    // 재시작 시 누르기 소유자와 체공 상태, 세로 속도와 중력을 초기화합니다.
    public void ResetForStageRestart()
    {
        if (!IsServer)
            return;

        hold.Reset();
        Vector2 velocity = body.linearVelocity;
        velocity.y = 0f;
        body.linearVelocity = velocity;
        airborneFromJump = false;
        visualWasFalling = false;
        body.gravityScale = baseGravityScale;
    }

    // 통신 대기 중 처리를 멈추고, 회복 후 이전 누르기가 계속되지 않도록 해제합니다.
    public void SetGameplayEnabled(bool enabled)
    {
        gameplayEnabled = enabled;
        if (!enabled) hold.Reset();
    }

    // 최대 유지 시간과 상승 조건 안에서만 팀원의 추가 상승 가속을 적용합니다.
    private void UpdateJumpHold()
    {
        Vector2 velocity = body.linearVelocity;
        float previous = velocity.y;
        hold.Step(ref velocity.y, Time.fixedDeltaTime, jumpHoldAcceleration);
        if (velocity.y != previous) body.linearVelocity = velocity;
    }

    // 낙하 중에만 팀원이 지정한 중력 배수를 적용합니다.
    private void UpdateGravity()
    {
        body.gravityScale = body.linearVelocity.y < 0f
            ? baseGravityScale * fallGravityMultiplier
            : baseGravityScale;
    }
}

// 새 점프를 한 참가자만 그 점프를 중단할 수 있습니다.
internal struct JumpHold
{
    private int owner;
    private double elapsed;
    private readonly double maxSeconds, releaseMultiplier;

    internal JumpHold(PlayerJump settings) : this(settings.MaxJumpHoldTime, settings.JumpReleaseVelocityMultiplier) { }

    internal JumpHold(double maxSeconds, double releaseMultiplier)
    {
        this.maxSeconds = maxSeconds;
        this.releaseMultiplier = releaseMultiplier;
        owner = 0;
        elapsed = 0;
    }

    internal void Begin(int slot)
    {
        owner = slot + 1;
        elapsed = 0;
    }

    internal void Reset() => owner = 0;
    internal bool IsHeldBy(int slot) => owner != 0 && owner == slot + 1;

    // 상승 속도를 양수로 계산하고, Y축이 아래쪽으로 증가하는 코스에서는 부호를 바꿉니다.
    private double StepUp(double speed, double seconds, double acceleration)
    {
        if (owner == 0) return speed;
        elapsed += seconds;
        if (speed <= 0) { Reset(); return speed; }
        if (elapsed + 1e-8 < maxSeconds) return speed + acceleration * seconds;
        Reset();
        return speed * releaseMultiplier;
    }

    internal void Step(ref double verticalSpeed, double seconds)
        => verticalSpeed = -StepUp(-verticalSpeed, seconds, 0);

    internal void Step(ref float verticalSpeed, float seconds, float acceleration)
        => verticalSpeed = (float)StepUp(verticalSpeed, seconds, acceleration);

    internal void Release(int slot, ref double verticalSpeed)
    {
        if (!IsHeldBy(slot)) return;
        if (verticalSpeed < 0) verticalSpeed *= releaseMultiplier;
        Reset();
    }

    internal void Release(int slot, ref float verticalSpeed)
    {
        if (!IsHeldBy(slot)) return;
        if (verticalSpeed > 0) verticalSpeed *= (float)releaseMultiplier;
        Reset();
    }
}
