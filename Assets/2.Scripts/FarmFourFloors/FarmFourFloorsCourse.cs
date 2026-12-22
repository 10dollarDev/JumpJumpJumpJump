using System;
using JumpJumpJumpJump.Networking;
using JumpJumpJumpJump.Audio;
using Unity.Netcode;
using UnityEngine;

[DefaultExecutionOrder(100)]
[RequireComponent(typeof(SharedCharacterNetworkController))]
public sealed class FarmFourFloorsCourse : NetworkBehaviour
{
    [Serializable]
    private sealed class Drop
    {
        public int floor;
        public float x1, x2, lip;
        public int landingFloor;
        public float landingX, landingY, courseDistance;
        public bool reset;
    }

    [Serializable]
    private sealed class Launcher
    {
        public Vector2 muzzle;
        public float direction, radius, speed, firstFire, period, flight, warning;
        public SpriteRenderer warningArt, projectileArt;

        public float Position(double age) => muzzle.x + direction * speed * (float)age;
    }

    [Serializable]
    private struct Recovery
    {
        public int floor;
        public JumpPermissionPickup pickup;
    }

    [SerializeField] private Drop[] drops;
    [SerializeField] private Launcher[] launchers;
    [SerializeField] private Recovery[] recoveries;
    [SerializeField] private JumpPermissionPickup[] turnRecovery;
    [SerializeField] private Vector2 wallTurns = new(.325f, 51.875f);

    private readonly NetworkVariable<double> courseEpoch = new();
    private readonly NetworkVariable<double> pausedAt = new();
    private SharedCharacterNetworkController character;
    private PlayerMove movement;
    private PlayerJump jump;
    private JumpPermissionManager permissions;
    private Rigidbody2D body;
    private Collider2D shape;
    private Drop activeDrop;
    private int floor = 1;
    private float previousFoot;
    private double simulatedCourseTime;
    private bool turned;

    private double ServerTime => character.StageClock;
    private double CourseTime => (pausedAt.Value > 0 ? pausedAt.Value : ServerTime) - courseEpoch.Value;

    private void Awake()
    {
        character = GetComponent<SharedCharacterNetworkController>();
        movement = GetComponent<PlayerMove>();
        jump = GetComponent<PlayerJump>();
        permissions = GetComponent<JumpPermissionManager>();
        body = GetComponent<Rigidbody2D>();
    }

    public override void OnNetworkSpawn()
    {
        shape = jump.BodyCollider;
        if (!IsServer) return;
        character.StageStateChanged += SyncClock;
        SyncClock();
    }

    public override void OnNetworkDespawn()
    {
        character.StageStateChanged -= SyncClock;
    }

    private void SyncClock()
    {
        if (character.Phase == SharedGamePhase.Playing)
        {
            if (pausedAt.Value > 0)
            {
                courseEpoch.Value = ServerTime - simulatedCourseTime;
                pausedAt.Value = 0;
            }
            else if (courseEpoch.Value == 0) Rephase(0);
            return;
        }

        if (character.Phase == SharedGamePhase.WaitingForConnection && courseEpoch.Value != 0)
        {
            if (pausedAt.Value == 0) pausedAt.Value = ServerTime;
            return;
        }

        courseEpoch.Value = 0;
        pausedAt.Value = 0;
        floor = 1;
        turned = false;
        activeDrop = null;
        previousFoot = shape.bounds.min.y;
    }

    private void Rephase(float distance)
    {
        simulatedCourseTime = distance / 4d;
        courseEpoch.Value = ServerTime - simulatedCourseTime;
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsServer || character.Phase != SharedGamePhase.Playing) return;

        simulatedCourseTime += Time.fixedDeltaTime;
        Bounds bounds = shape.bounds;
        float foot = bounds.min.y;
        if (activeDrop != null)
        {
            FollowDrop(foot);
            previousFoot = foot;
            return;
        }

        if (body.linearVelocity.y < 0)
        {
            foreach (Drop drop in drops)
            {
                float edge = drop.lip - .26f;
                if (drop.floor != floor || previousFoot < edge || foot >= edge ||
                    bounds.center.x < drop.x1 || bounds.center.x > drop.x2) continue;
                activeDrop = drop;
                FollowDrop(foot);
                previousFoot = foot;
                return;
            }
        }
        previousFoot = foot;
        UpdateFloor(foot);
        CheckProjectiles(jump.InteractionCollider.bounds);
    }

    private void FollowDrop(float foot)
    {
        Drop drop = activeDrop;
        if (foot <= drop.landingY + .06f && jump.IsGrounded())
        {
            activeDrop = null;
            floor = drop.landingFloor;
            turned = false;
            if (drop.reset)
            {
                permissions.ResetForStageRestart(true);
            }
            else
            {
                float direction = movement.IsMovingRight ? 1f : -1f;
                foreach (Recovery recovery in recoveries)
                {
                    float ahead = (recovery.pickup.transform.position.x - body.position.x) * direction;
                    if (recovery.floor > floor || recovery.floor == floor && ahead >= -.36f)
                        recovery.pickup.ResetForAttempt(permissions.PlayerCount);
                }
            }
            Rephase(drop.courseDistance);
            return;
        }

        Vector2 velocity = body.linearVelocity;
        float heading = movement.IsMovingRight ? 1f : -1f;
        float remaining = (drop.landingX - body.position.x) * heading;
        velocity.x = Mathf.Clamp(remaining / Time.fixedDeltaTime, 0f, 7f) * heading;
        body.linearVelocity = velocity;
    }

    private void UpdateFloor(float foot)
    {
        if (jump.IsGrounded())
        {
            int landed = foot >= 9.46f ? 4 : foot >= 5.68f ? 3 : foot >= 2.55f ? 2 : 1;
            if (landed != floor)
            {
                floor = landed;
                turned = false;
            }
        }

        if (floor == 4) return;
        bool approachesRightWall = floor % 2 != 0;
        float x = body.position.x;
        float fromWall = approachesRightWall ? wallTurns.y - x : x - wallTurns.x;
        bool movingOut = movement.IsMovingRight != approachesRightWall;
        if (fromWall < .16f && movingOut) turned = true;
        float retryDistance = floor == 2 ? 3.8f : 2.9f;
        if (!turned || fromWall < retryDistance || !jump.IsGrounded()) return;

        // Restore the badge after a missed climb while the character keeps moving away from the wall.
        turned = false;
        turnRecovery[floor - 1].ResetForAttempt(permissions.PlayerCount);
        float distance = floor == 1 ? x - .75f : floor == 2 ? 51.125f + 51.55f - x + .325f :
            102.675f + x - .325f;
        Rephase(distance);
    }

    private void CheckProjectiles(Bounds bounds)
    {
        double now = simulatedCourseTime;
        foreach (Launcher launcher in launchers)
        {
            if (now < launcher.firstFire) continue;
            double age = (now - launcher.firstFire) % launcher.period;
            if (age > launcher.flight) continue;
            float x1 = launcher.Position(Math.Max(0, age - Time.fixedDeltaTime));
            float x2 = launcher.Position(age);
            float dx = Mathf.Max(0, Mathf.Max(bounds.min.x - Mathf.Max(x1, x2), Mathf.Min(x1, x2) - bounds.max.x));
            float dy = Mathf.Max(0, Mathf.Max(bounds.min.y - launcher.muzzle.y, launcher.muzzle.y - bounds.max.y));
            if (dx * dx + dy * dy < launcher.radius * launcher.radius && character.TryFailStage(SoundIds.Hit)) return;
        }
    }

    private void LateUpdate()
    {
        bool running = IsSpawned && courseEpoch.Value != 0;
        double now = running ? (IsServer ? simulatedCourseTime : CourseTime) : 0;
        foreach (Launcher launcher in launchers)
        {
            double elapsed = now - launcher.firstFire;
            double phase = elapsed - launcher.period * Math.Floor(elapsed / launcher.period);
            bool flying = running && elapsed >= 0 && phase <= launcher.flight;
            bool warning = running && elapsed >= -launcher.warning && launcher.period - phase <= launcher.warning;
            launcher.warningArt.enabled = warning;
            launcher.projectileArt.enabled = flying;
            if (flying)
                launcher.projectileArt.transform.position = new Vector3(launcher.Position(phase), launcher.muzzle.y);
        }
    }
}
