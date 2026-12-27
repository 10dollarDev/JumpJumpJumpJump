using JumpJumpJumpJump.Networking;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JumpJumpJumpJump.UI
{
    // The artwork is authored in 01_Room. Only this canvas survives the
    // local scene change, and it is removed when the reveal has finished.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Canvas), typeof(CanvasGroup))]
    public sealed class RoomCloudWipe : MonoBehaviour
    {
        [SerializeField] private RectTransform curtain;
        [SerializeField, Min(0.05f)] private float coverTime = 0.55f;
        [SerializeField, Min(0f)] private float revealDelay = 0.08f;
        [SerializeField, Min(0.05f)] private float revealTime = 0.65f;
        [SerializeField, Min(1f)] private float maxWait = 20f;

        // Includes the cloud puffs extending beyond the sides of the curtain.
        private const float Travel = 1.35f;

        private static RoomCloudWipe available;
        private Canvas canvas;
        private CanvasGroup group;
        private RoomConnection connection;
        private AsyncOperation activation;
        private Scene origin;
        private string destination;
        private float elapsed, waitAge, revealFrom, position, revealPosition, revealTarget;
        private bool running, coveredFrame, revealing, arrived;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic() => available = null;

        private void Awake()
        {
            canvas = GetComponent<Canvas>();
            group = GetComponent<CanvasGroup>();
            canvas.enabled = false;
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            SetPosition(-Travel);
        }

        private void OnEnable()
        {
            if (!running) available = this;
        }

        // NGO supplies its own AsyncOperation on every peer. Hold only local
        // scene activation, not transport messages or the scene-load request.
        // Without an authored overlay, leave loading completely unchanged.
        public static void Begin(RoomConnection connection, string destination, AsyncOperation operation)
        {
            RoomCloudWipe effect = available;
            if (!effect || !effect.curtain || effect.running || !connection || operation == null || operation.isDone
                || !operation.allowSceneActivation || effect.gameObject.scene != SceneManager.GetActiveScene()) return;

            try
            {
                effect.StartFade(connection, destination, operation);
            }
            catch (System.Exception exception)
            {
                effect.ReleaseActivation();
                effect.Finish();
                Debug.LogWarning("Room cloud fade could not start: " + exception.Message, effect);
            }
        }

        private void StartFade(RoomConnection source, string sceneName, AsyncOperation operation)
        {
            origin = gameObject.scene;
            destination = sceneName;
            connection = source;
            elapsed = waitAge = 0f;
            coveredFrame = revealing = arrived = false;
            running = true;
            available = null;
            group.alpha = 0f;
            SetPosition(-Travel);
            canvas.enabled = true;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += OnSceneLoaded;
            activation = operation;
            operation.allowSceneActivation = false;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!running || mode != LoadSceneMode.Single || scene.handle == origin.handle) return;
            // The same moving curtain stays in place over the first destination frames.
            // Also release it if a recovery scene is loaded instead.
            arrived = scene.name == destination || scene.path == destination;
            StartReveal(arrived);
        }

        private void Update()
        {
            if (!running) return;
            // Unscaled and capped so a slow frame never produces a large motion jump.
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (revealing)
            {
                elapsed += dt;
                float delay = arrived ? revealDelay : 0f;
                float t = Mathf.Clamp01((elapsed - delay) / Mathf.Max(0.05f, revealTime));
                float eased = Mathf.SmoothStep(0f, 1f, t);
                SetPosition(Mathf.Lerp(revealPosition, revealTarget, eased));
                // Keep the actual wipe opaque, gently fading only as its trailing edge leaves.
                float fade = arrived ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 1f, t)) : eased;
                group.alpha = Mathf.Lerp(revealFrom, 0f, fade);
                if (t >= 1f) Finish();
                return;
            }

            if (!connection || connection.State != RoomState.LoadingStageSelection)
            {
                StartReveal(false);
                return;
            }

            if (!coveredFrame)
            {
                elapsed += dt;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, coverTime));
                SetPosition(Mathf.Lerp(-Travel, 0f, Mathf.SmoothStep(0f, 1f, t)));
                group.alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.25f));
                coveredFrame = t >= 1f;
                return;
            }

            // The opaque cover has had an entire frame to render before we
            // allow Unity to activate the new scene. No position snap.
            ReleaseActivation();
            waitAge += Time.unscaledDeltaTime;
            SetPosition(0f);
            if (waitAge >= maxWait) StartReveal(false);
        }

        private void StartReveal(bool destinationLoaded)
        {
            ReleaseActivation();
            if (revealing) return;
            arrived = destinationLoaded;
            revealing = true;
            elapsed = 0f;
            revealFrom = group.alpha;
            revealPosition = position;
            // A normal load always continues right, never jumps or reverses.
            // If loading was canceled before coverage, retreat to expose the original scene.
            revealTarget = destinationLoaded || coveredFrame ? Travel : -Travel;
        }

        private void SetPosition(float fraction)
        {
            position = fraction;
            if (!curtain) return;
            float width = ((RectTransform)transform).rect.width;
            if (width <= 0f) width = Screen.width;
            curtain.anchoredPosition = new Vector2(fraction * width, 0f);
        }

        private void ReleaseActivation()
        {
            if (activation == null) return;
            if (!activation.isDone) activation.allowSceneActivation = true;
            activation = null;
        }

        private void Finish()
        {
            ReleaseActivation();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            running = false;
            connection = null;
            group.alpha = 0f;
            canvas.enabled = false;
            SetPosition(-Travel);
            // A canceled request keeps its scene-authored canvas for the next attempt.
            if (origin.IsValid() && origin.isLoaded && SceneManager.GetActiveScene() == origin)
            {
                if (gameObject.scene != origin) SceneManager.MoveGameObjectToScene(gameObject, origin);
                available = this;
            }
            else Destroy(gameObject);
        }

        private void OnDisable()
        {
            // Never leave an AsyncOperation at 90% if the overlay is disabled/destroyed.
            ReleaseActivation();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (available == this) available = null;
        }
    }
}
