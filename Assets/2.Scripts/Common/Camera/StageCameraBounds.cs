using JumpJumpJumpJump.Networking;
using JumpJumpJumpJump.ChapterB;
using UnityEngine;

// The green rectangle is the visible world, not the path of the camera centre.
[DefaultExecutionOrder(11000), RequireComponent(typeof(Camera)), DisallowMultipleComponent]
public sealed class StageCameraBounds : MonoBehaviour
{
    [SerializeField] private GameObject player;
    [SerializeField] private SpriteRenderer chick;
    [SerializeField] private Transform ridingCart;
    [SerializeField] private bool constrainView;
    [SerializeField] private Rect visibleWorld;
    [SerializeField] private bool centreX;
    [SerializeField] private float parentLead;
    [SerializeField] private bool trackHeight;
    [SerializeField] private float heightOffset;
    [SerializeField, Min(0)] private float verticalSlack;
    [SerializeField, Min(0)] private float minimumViewWidth;
    [SerializeField] private bool stopBelow;
    [SerializeField] private float fallStartY;

    private enum VerticalFraming { Legacy, Fixed, Landing, Floor }

    [System.Serializable]
    private struct FloorHeight
    {
        public float minimumFootY;
        public float surfaceY;
    }

    [Header("Vertical framing")]
    [SerializeField] private VerticalFraming verticalFraming;
    [SerializeField, Min(.01f)] private float verticalSmoothTime = .18f;
    [SerializeField] private FloorHeight[] floorHeights;

    private enum LabFraming { None, ShutterFloors, GravityRelay, ColorLink }

    [Header("Chapter B framing")]
    [SerializeField] private LabFraming labFraming;
    [SerializeField, Min(0)] private float directionalLead;
    [SerializeField, Min(.01f)] private float horizontalSmoothTime = .24f;
    [SerializeField, Min(0)] private float gravityTravelLead;

    private Camera view;
    private SharedCharacterNetworkController shared;
    private float originalSize, elapsed;
    private Vector3 lastCamera, lastPlayer, artRest, cartRest, fallOrigin, cartOrigin;
    private bool framed, dropping, movedArt, movedCart;
    private PlayerJump jump;
    private float initialPlayerY, landingY, footOffset, verticalVelocity;
    private SharedGamePhase previousPhase;
    private LabShutterStage shutterStage;
    private LabGravityStage gravityStage;
    private LabColorLinkStage colorStage;
    private float horizontalVelocity, shutterBodyOffset;

    private void Awake()
    {
        view = GetComponent<Camera>();
        originalSize = view.orthographicSize;
        if (!player) return;
        shared = player.GetComponent<SharedCharacterNetworkController>();
        jump = player.GetComponent<PlayerJump>();
        initialPlayerY = landingY = player.transform.position.y;
        // Each laboratory supplies its own replicated motion state. No gameplay or
        // camera logic needs to guess facing from local physics on a remote peer.
        if (labFraming == LabFraming.ShutterFloors)
        {
            shutterStage = player.GetComponent<LabShutterStage>();
            if (shutterStage) shutterBodyOffset = initialPlayerY - shutterStage.CameraFloorY;
        }
        else if (labFraming == LabFraming.GravityRelay)
            gravityStage = player.GetComponent<LabGravityStage>();
        else if (labFraming == LabFraming.ColorLink)
            colorStage = player.GetComponent<LabColorLinkStage>();
        if (verticalFraming == VerticalFraming.Floor)
        {
            Collider2D shape = jump ? jump.BodyCollider : null;
            // Cache the fixed collider offset at spawn, before client interpolation.
            footOffset = shape && shape.enabled ? shape.bounds.min.y - initialPlayerY : -initialPlayerY;
        }
        if (!chick && player.transform.Find("Chick Art") is Transform art)
            chick = art.GetComponent<SpriteRenderer>();
    }

    private void OnEnable()
    {
        landingY = initialPlayerY;
        verticalVelocity = horizontalVelocity = 0f;
        if (shared) previousPhase = shared.Phase;
        if (jump && (verticalFraming == VerticalFraming.Landing || verticalFraming == VerticalFraming.Floor))
            jump.LandingVisual += OnLanding;
    }

    // The server's existing landing event provides the same reference on every peer.
    private void OnLanding(Vector2 position)
    {
        if (shared && shared.Phase != SharedGamePhase.Playing) return;
        float y = position.y;
        if (verticalFraming == VerticalFraming.Floor)
        {
            float footY = y + footOffset;
            y = initialPlayerY;
            if (floorHeights != null)
                foreach (var floor in floorHeights)
                    if (footY >= floor.minimumFootY) y = initialPlayerY + floor.surfaceY;
        }

        // Ignore tiny contact/physics differences on the same surface.
        if (Mathf.Abs(y - landingY) > .06f) landingY = y;
    }

    // Restore only the artwork before the stage draws the next pose.
    private void Update() => RestoreArt();

    private void RestoreArt()
    {
        if (movedArt && chick) chick.transform.localPosition = artRest;
        if (movedCart && ridingCart) ridingCart.localPosition = cartRest;
        movedArt = movedCart = false;
    }

    private void OnDisable()
    {
        if (jump) jump.LandingVisual -= OnLanding;
        RestoreArt();
        framed = dropping = false;
        if (view && constrainView) view.orthographicSize = originalSize;
    }

    private void LateUpdate()
    {
        if (!player || !view.orthographic) return;
        Vector3 p = player.transform.position;
        bool failed = shared && shared.IsFallRetry;
        bool snap = !framed || (dropping && !failed) || (p - lastPlayer).sqrMagnitude > 16f;
        Vector3 next = transform.position;
        bool resetHeight = !framed;
        if ((verticalFraming != VerticalFraming.Legacy || labFraming != LabFraming.None) && shared)
        {
            SharedGamePhase phase = shared.Phase;
            resetHeight |= phase == SharedGamePhase.Loading
                || (previousPhase == SharedGamePhase.Retrying && phase != SharedGamePhase.Retrying);
            previousPhase = phase;
        }
        if (resetHeight)
        {
            landingY = initialPlayerY;
            verticalVelocity = horizontalVelocity = 0f;
        }
        if (constrainView && visibleWorld.width > 0 && visibleWorld.height > 0)
        {
            float aspect = Mathf.Max(.01f, view.aspect);
            float maxSize = Mathf.Min(visibleWorld.height, visibleWorld.width / aspect) * .5f;
            float half = Mathf.Min(maxSize, Mathf.Max(originalSize, minimumViewWidth * .5f / aspect));
            view.orthographicSize = half;
            if (labFraming != LabFraming.None)
            {
                FrameLaboratory(p, half, aspect, snap || resetHeight, ref next);
            }
            else
            {
                if (centreX) next.x = visibleWorld.center.x;
                else if (parentLead != 0) next.x = p.x + parentLead;
                if (trackHeight)
                {
                    if (verticalFraming == VerticalFraming.Legacy)
                    {
                        float goal = p.y + heightOffset;
                        float slack = Mathf.Min(verticalSlack, half * .2f);
                        next.y = snap ? goal : Mathf.Clamp(lastCamera.y, goal - slack, goal + slack);
                        // Do not let the dead zone hide the bird on a tall jump.
                        next.y = Mathf.Clamp(next.y, p.y - half * .76f, p.y + half * .76f);
                    }
                    else
                    {
                        next.y = StableHeight(p.y, half, resetHeight);
                    }
                }
            }
        }

        bool falling = stopBelow && p.y < fallStartY && p.y <= lastPlayer.y;
        if (framed && (failed || (falling && !snap)))
        {
            next = lastCamera;
            verticalVelocity = horizontalVelocity = 0f;
        }
        // A resolution change during a fall must still respect the edges.
        if (constrainView && visibleWorld.width > 0 && visibleWorld.height > 0)
        {
            float half = view.orthographicSize;
            next.x = ClampCentre(next.x, visibleWorld.xMin, visibleWorld.xMax, half * view.aspect);
            next.y = ClampCentre(next.y, visibleWorld.yMin, visibleWorld.yMax, half);
        }
        transform.position = next;
        lastCamera = next;
        lastPlayer = p;
        framed = true;

        // Physics is already stopped in Retrying. Finish the fall on the art only.
        if (failed && chick && chick.transform != player.transform)
        {
            if (!dropping)
            {
                elapsed = 0;
                fallOrigin = chick.transform.position;
                if (ridingCart) cartOrigin = ridingCart.position;
            }
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / .34f);
            float distance = Mathf.Max(0, fallOrigin.y - (next.y - view.orthographicSize)
                + chick.bounds.extents.y + .3f);
            Vector3 drop = Vector3.down * (distance * t * (.5f + .5f * t));
            artRest = chick.transform.localPosition;
            chick.transform.position = fallOrigin + drop;
            movedArt = true;
            if (ridingCart && Mathf.Abs(cartOrigin.x - fallOrigin.x) < 2f && Mathf.Abs(cartOrigin.y - fallOrigin.y) < 2f)
            {
                cartRest = ridingCart.localPosition;
                ridingCart.position = cartOrigin + drop;
                movedCart = true;
            }
        }
        dropping = failed;
    }

    private void FrameLaboratory(Vector3 p, float half, float aspect, bool snap, ref Vector3 next)
    {
        bool right = shutterStage ? shutterStage.CameraFacingRight : gravityStage
            ? gravityStage.CameraFacingRight : !colorStage || colorStage.CameraFacingRight;
        float halfWidth = half * aspect;
        float dt = Time.deltaTime;
        // A narrow monitor must not let look-ahead push the chick out of shot.
        float lead = Mathf.Min(directionalLead, halfWidth * .68f);
        next.x = FollowLabAxis(lastCamera.x, p.x + (right ? lead : -lead), p.x,
            halfWidth * .84f, halfWidth * .84f, visibleWorld.xMin, visibleWorld.xMax,
            halfWidth, horizontalSmoothTime, dt, snap, ref horizontalVelocity);

        if (gravityStage)
        {
            // Gravity flips and spring launches need genuine vertical tracking, not a floor lock.
            float goal = p.y + heightOffset + gravityStage.CameraVerticalTravel * gravityTravelLead;
            next.y = FollowLabAxis(lastCamera.y, goal, p.y, half * .80f, half * .80f,
                visibleWorld.yMin, visibleWorld.yMax, half, verticalSmoothTime, dt, snap, ref verticalVelocity);
            return;
        }

        // Shutter uses the authored floor datums; Color Link uses the displayed grounded height
        // so a moving platform/climb changes the baseline while an ordinary jump does not.
        if (shutterStage) landingY = shutterStage.CameraFloorY + shutterBodyOffset;
        else if (snap || (colorStage && colorStage.CameraGrounded)) landingY = p.y;

        float anchor = ClampCentre(landingY + heightOffset, visibleWorld.yMin, visibleWorld.yMax, half);
        float above = Mathf.Min(half * .95f, Mathf.Max(half * .80f, landingY - anchor + .07f));
        float below = Mathf.Min(half * .95f, Mathf.Max(half * .80f, anchor - landingY + .07f));
        next.y = FollowLabAxis(lastCamera.y, anchor, p.y, above, below,
            visibleWorld.yMin, visibleWorld.yMax, half, verticalSmoothTime, dt, snap, ref verticalVelocity);
    }

    // Smooth both the tracking and the change of leading direction. The safety window has
    // priority over smoothing, and the authored map limits always have the final say.
    internal static float FollowLabAxis(float previous, float goal, float subject, float before,
        float after, float min, float max, float half, float smoothTime, float dt, bool snap, ref float velocity)
    {
        float safeMin = subject - before, safeMax = subject + after;
        goal = ClampCentre(Mathf.Clamp(goal, safeMin, safeMax), min, max, half);
        if (snap)
        {
            velocity = 0f;
            return goal;
        }
        float result = dt > 0f ? Mathf.SmoothDamp(previous, goal, ref velocity,
            Mathf.Max(.01f, smoothTime), Mathf.Infinity, dt) : previous;
        float clamped = ClampCentre(Mathf.Clamp(result, safeMin, safeMax), min, max, half);
        if (clamped != result) velocity = 0f;
        return clamped;
    }

    private float StableHeight(float playerY, float half, bool reset)
    {
        float goal = ClampCentre(landingY + heightOffset, visibleWorld.yMin, visibleWorld.yMax, half);
        if (verticalFraming == VerticalFraming.Fixed) return goal;

        // Ordinary jumps do not move the baseline. Only protect visibility on unusually
        // tall jumps or long drops; this temporary offset has no effect on the landing reference.
        // The landing composition itself must remain inside the safe area, including
        // when an ultrawide view forces a smaller orthographic size.
        float above = Mathf.Min(half * .95f, Mathf.Max(half * .80f, landingY - goal + .07f));
        float below = Mathf.Min(half * .95f, Mathf.Max(half * .80f, goal - landingY + .07f));
        if (!reset)
            goal = Mathf.Clamp(goal, playerY - above, playerY + below);
        goal = ClampCentre(goal, visibleWorld.yMin, visibleWorld.yMax, half);
        if (reset || Mathf.Abs(lastCamera.y - goal) < .002f)
        {
            verticalVelocity = 0f;
            return goal;
        }
        float y = Mathf.SmoothDamp(lastCamera.y, goal, ref verticalVelocity, verticalSmoothTime);
        // Smooth the return to the baseline, but don't allow the bird to leave the safe area.
        float safeY = Mathf.Clamp(y, playerY - above, playerY + below);
        if (safeY != y) verticalVelocity = 0f;
        return ClampCentre(safeY, visibleWorld.yMin, visibleWorld.yMax, half);
    }

    private static float ClampCentre(float value, float min, float max, float extent)
        => max - min <= 2f * extent ? (min + max) * .5f : Mathf.Clamp(value, min + extent, max - extent);

    private void OnDrawGizmos()
    {
        if (!constrainView) return;
        Color previous = Gizmos.color;
        Gizmos.color = Color.green;
        Gizmos.DrawWireCube(visibleWorld.center, visibleWorld.size);
        if (stopBelow)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(new Vector3(visibleWorld.xMin, fallStartY), new Vector3(visibleWorld.xMax, fallStartY));
        }
        Gizmos.color = previous;
    }
}
