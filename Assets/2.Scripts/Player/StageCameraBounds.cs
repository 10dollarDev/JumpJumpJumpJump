using JumpJumpJumpJump.ChapterB;
using JumpJumpJumpJump.Networking;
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

    private Camera view;
    private SharedCharacterNetworkController shared;
    private LabCharacterNetworkController lab;
    private float originalSize, elapsed;
    private Vector3 lastCamera, lastPlayer, artRest, cartRest, fallOrigin, cartOrigin;
    private bool framed, dropping, movedArt, movedCart;

    private void Awake()
    {
        view = GetComponent<Camera>();
        originalSize = view.orthographicSize;
        if (!player) return;
        shared = player.GetComponent<SharedCharacterNetworkController>();
        lab = player.GetComponent<LabCharacterNetworkController>();
        if (!chick && player.transform.Find("Chick Art") is Transform art)
            chick = art.GetComponent<SpriteRenderer>();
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
        RestoreArt();
        framed = dropping = false;
        if (view && constrainView) view.orthographicSize = originalSize;
    }

    private void LateUpdate()
    {
        if (!player || !view.orthographic) return;
        Vector3 p = player.transform.position;
        bool failed = (shared && shared.IsFallRetry) || (lab && lab.IsFallRetry);
        bool snap = !framed || (dropping && !failed) || (p - lastPlayer).sqrMagnitude > 16f;
        Vector3 next = transform.position;
        if (constrainView && visibleWorld.width > 0 && visibleWorld.height > 0)
        {
            float aspect = Mathf.Max(.01f, view.aspect);
            float maxSize = Mathf.Min(visibleWorld.height, visibleWorld.width / aspect) * .5f;
            float half = Mathf.Min(maxSize, Mathf.Max(originalSize, minimumViewWidth * .5f / aspect));
            view.orthographicSize = half;
            if (centreX) next.x = visibleWorld.center.x;
            else if (parentLead != 0) next.x = p.x + parentLead;
            if (trackHeight)
            {
                float goal = p.y + heightOffset;
                float slack = Mathf.Min(verticalSlack, half * .2f);
                next.y = snap ? goal : Mathf.Clamp(lastCamera.y, goal - slack, goal + slack);
                // Do not let the dead zone hide the bird on a tall jump.
                next.y = Mathf.Clamp(next.y, p.y - half * .76f, p.y + half * .76f);
            }
        }

        bool falling = stopBelow && p.y < fallStartY && p.y <= lastPlayer.y;
        if (framed && (failed || (falling && !snap)))
            next = lastCamera;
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
