using UnityEngine;
using JumpJumpJumpJump.Networking;

internal enum ChickPose { Idle, Run, Rise, Fall, Failed }

internal struct ChickAnimation
{
    private Vector2 previousPosition;
    private Vector2 velocity;
    private float runTime;
    internal bool FacingRight;
    internal float LastStepX { get; private set; }

    internal void Reset(Vector2 position)
    {
        previousPosition = position;
        velocity = Vector2.zero;
        runTime = 0f;
        LastStepX = 0f;
        FacingRight = true;
    }

    // Use interpolated positions for courses without an explicit network pose.
    internal ChickPose Sample(Vector2 position, SharedGamePhase phase, bool paused = false)
    {
        Vector2 delta = position - previousPosition;
        LastStepX = delta.x;
        previousPosition = position;
        float elapsed = Time.deltaTime;
        if (paused || phase != SharedGamePhase.Playing || delta.sqrMagnitude > 4f)
        {
            velocity = Vector2.zero;
            runTime = 0f;
            return phase == SharedGamePhase.Retrying ? ChickPose.Failed : ChickPose.Idle;
        }

        if (elapsed > 0f)
            velocity = Vector2.Lerp(velocity, delta / elapsed, 1f - Mathf.Exp(-22f * elapsed));
        bool moving = Mathf.Abs(velocity.x) > .35f;
        if (moving) FacingRight = velocity.x > 0f;
        if (velocity.y > .55f) return ChickPose.Rise;
        if (velocity.y < -.55f) return ChickPose.Fall;
        runTime = moving ? runTime + elapsed : 0f;
        return moving ? ChickPose.Run : ChickPose.Idle;
    }

    internal static ChickPose Motion(bool playing, bool grounded, bool rising)
    {
        if (!playing) return ChickPose.Idle;
        if (grounded) return ChickPose.Run;
        return rising ? ChickPose.Rise : ChickPose.Fall;
    }

    internal int RunFrame(float fps = 10f) => Mathf.FloorToInt(runTime * fps);

    internal void Play(SpriteRenderer body, ChickPose pose, Sprite idle, Sprite[] running,
        Sprite rise, Sprite fall, bool keepStride = false, float fps = 10f)
    {
        if (pose == ChickPose.Run || keepStride) runTime += Time.deltaTime;
        else runTime = 0f;
        Show(body, pose, idle, running, RunFrame(fps), rise, fall);
    }

    internal static void Show(SpriteRenderer body, ChickPose pose, Sprite idle,
        Sprite[] running, int stride, Sprite rise, Sprite fall = null, Sprite failed = null)
    {
        Sprite next = pose switch
        {
            ChickPose.Failed => failed,
            ChickPose.Rise => rise,
            ChickPose.Fall => fall ? fall : rise,
            ChickPose.Run when running is { Length: > 0 } => running[stride % running.Length],
            _ => idle
        };
        Apply(body, next);
    }

    internal static bool Apply(SpriteRenderer body, Sprite next)
    {
        if (body.sprite == next) return false;
        body.sprite = next;
        return true;
    }

    // The host tick keeps all peers on the same running frame.
    internal static void ShowSynced(SpriteRenderer body, bool running, bool airborne, int tick,
        Sprite idle, Sprite[] frames, Sprite jump, int ticksPerFrame = 6)
    {
        ChickPose pose = airborne && jump ? ChickPose.Rise : running ? ChickPose.Run : ChickPose.Idle;
        Show(body, pose, idle, frames, tick / ticksPerFrame, jump);
    }
}
