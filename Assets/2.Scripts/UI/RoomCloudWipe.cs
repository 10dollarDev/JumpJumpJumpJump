using JumpJumpJumpJump.Networking;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace JumpJumpJumpJump.UI
{
    // A lightweight, non-interactive cloud curtain. It observes loading;
    // it never calls, delays or replaces a network scene-load operation.
    [DisallowMultipleComponent]
    public sealed class RoomCloudWipe : MonoBehaviour
    {
        private static RoomCloudWipe active;
        private RoomConnection connection;
        private int originHandle;
        private RectTransform viewport, curtain;
        private float age, covered, revealAge, abortAge, abortFrom;
        private bool arrived, aborting;
        private const float CoverTime = 0.26f;
        private const float RevealTime = 0.30f;
        private const float MaxWait = 8f;
        private static readonly Color CloudCream = new Color32(255, 245, 223, 255);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic() => active = null;

        public static void Begin(RoomConnection connection, Sprite cloud, int originHandle)
        {
            if (!connection || !cloud || connection.State != RoomState.LoadingStageSelection) return;
            if (active && !active.aborting) return;
            if (active)
            {
                active.gameObject.SetActive(false);
                Destroy(active.gameObject);
            }
            var root = new GameObject("Room cloud scene transition (visual only)", typeof(RectTransform), typeof(Canvas));
            try
            {
                var effect = root.AddComponent<RoomCloudWipe>();
                effect.Initialize(connection, cloud, originHandle);
                active = effect;
            }
            catch
            {
                Destroy(root);
                throw;
            }
        }

        private void Initialize(RoomConnection source, Sprite cloud, int handle)
        {
            connection = source;
            originHandle = handle;
            viewport = (RectTransform)transform;
            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            // No GraphicRaycaster is installed and every visual ignores raycasts.
            DontDestroyOnLoad(gameObject);
            curtain = MakeRect("Cloud curtain", viewport, Vector2.zero, Vector2.one);
            var body = curtain.gameObject.AddComponent<Image>();
            body.color = CloudCream;
            body.raycastTarget = false;

            for (int side = 0; side < 2; side++)
            {
                float edge = side == 0 ? 0f : 1f;
                for (int i = 0; i < 5; i++)
                {
                    float y = i * 0.25f;
                    float spread = (i % 2 == 0) ? 0.18f : 0.15f;
                    float center = edge + (side == 0 ? 0.035f : -0.035f);
                    RectTransform puff = MakeRect("Cloud edge", curtain,
                        new Vector2(center - spread, y - 0.19f), new Vector2(center + spread, y + 0.19f));
                    var image = puff.gameObject.AddComponent<Image>();
                    image.sprite = cloud;
                    image.color = Color.white;
                    image.raycastTarget = false;
                }
            }
            SetPosition(-1.35f);
            SceneManager.sceneLoaded += OnSceneLoaded;
            // Already loaded before our first frame? Cover the destination immediately.
            if (SceneManager.GetActiveScene().handle != originHandle) MarkArrived();
        }

        private static RectTransform MakeRect(string name, RectTransform parent, Vector2 min, Vector2 max)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
            return rect;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single && scene.handle != originHandle) MarkArrived();
        }

        private void MarkArrived()
        {
            if (arrived) return;
            arrived = true;
            aborting = false;
            covered = 1f;
            revealAge = 0f;
            SetPosition(0f);
        }

        private void Update()
        {
            if (!curtain) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            age += dt;
            if (!arrived && SceneManager.GetActiveScene().handle != originHandle) MarkArrived();
            if (arrived)
            {
                revealAge += dt;
                float t = Mathf.Clamp01((revealAge - 0.07f) / RevealTime);
                SetPosition(1.35f * Mathf.SmoothStep(0f, 1f, t));
                if (t >= 1f) Destroy(gameObject);
                return;
            }

            if (!aborting && (!connection || connection.State != RoomState.LoadingStageSelection || age >= MaxWait))
            {
                aborting = true;
                abortFrom = covered;
                abortAge = 0f;
            }
            if (aborting)
            {
                abortAge += dt;
                float t = Mathf.Clamp01(abortAge / 0.20f);
                covered = Mathf.Lerp(abortFrom, 0f, Mathf.SmoothStep(0f, 1f, t));
                SetPosition((covered - 1f) * 1.35f);
                if (t >= 1f) Destroy(gameObject);
            }
            else
            {
                covered = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / CoverTime));
                SetPosition((covered - 1f) * 1.35f);
            }
        }

        private void SetPosition(float fraction)
        {
            // canvas dimensions may be zero during construction; Screen.width is a safe startup fallback.
            float width = Mathf.Max(viewport.rect.width, Screen.width);
            curtain.anchoredPosition = new Vector2(fraction * width, 0f);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (active == this) active = null;
        }
    }
}
