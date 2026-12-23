using System;
using JumpJumpJumpJump.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace JumpJumpJumpJump.UI
{
    // Presentation only: this component does not change room state, input, or network callbacks.
    [DisallowMultipleComponent]
    public sealed class RoomAmbientPresentation : MonoBehaviour
    {
        [Header("Scenery")]
        [SerializeField] private RectTransform scenery;
        [SerializeField] private Image[] clouds = Array.Empty<Image>();
        [SerializeField] private RectTransform[] foliage = Array.Empty<RectTransform>();
        [SerializeField] private Image[] butterflies = Array.Empty<Image>();
        [SerializeField] private Sprite[] amberWingFrames = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] lavenderWingFrames = Array.Empty<Sprite>();
        [SerializeField] private Image windLeaf;

        [Header("Lobby chick (existing art)")]
        [SerializeField] private Image chick;
        [SerializeField] private Sprite jumpSprite;
        [SerializeField] private Sprite fallSprite;
        [SerializeField] private Image groundShadow;
        [SerializeField] private Image[] landingDust = Array.Empty<Image>();
        [SerializeField, Min(0f)] private float hopHeight = 76f;
        [SerializeField, Min(0.2f)] private float hopDuration = 0.76f;
        [Header("Title (J U M P, in reading order)")]
        [SerializeField] private TitleLetter[] titleLetters = Array.Empty<TitleLetter>();
        [SerializeField, Min(0f)] private float titleHopHeight = 26f;
        private bool titleMoving;

        [Serializable]
        private sealed class TitleLetter
        {
            public RectTransform glyph;
            public RectTransform shadow;
            private Vector2 home;
            private Quaternion rotation;
            private Vector3 scale, shadowScale;

            public void Capture()
            {
                if (!glyph) return;
                home = glyph.anchoredPosition;
                rotation = glyph.localRotation;
                scale = glyph.localScale;
                if (shadow) shadowScale = shadow.localScale;
            }

            public void Pose(float lift, float press, float height)
            {
                if (!glyph) return;
                glyph.anchoredPosition = home + Vector2.up * (lift * height);
                glyph.localRotation = rotation * Quaternion.Euler(0f, 0f, -5f * lift);
                glyph.localScale = Vector3.Scale(scale, new Vector3(1f + .055f * press, 1f - .16f * press + .04f * lift, 1f));
                if (shadow) shadow.localScale = shadowScale * (1f - .52f * lift);
            }
        }

        [Header("UI feedback")]
        [SerializeField] private GameObject entryPanel;
        [SerializeField] private GameObject lobbyPanel;
        [SerializeField] private RectTransform entryCard;
        [SerializeField] private RectTransform lobbyCard;
        [SerializeField] private GameObject settingsPanel;
        [SerializeField] private RectTransform settingsCard;
        [SerializeField] private RectTransform entryPost;
        [SerializeField] private RectTransform lobbyPost;
        [SerializeField] private Button[] buttons = Array.Empty<Button>();
        [SerializeField] private Image[] playerBadges = Array.Empty<Image>();
        [SerializeField] private TMP_Text[] playerNames = Array.Empty<TMP_Text>();
        [SerializeField] private Button copyButton;
        [SerializeField] private Image copyCheck;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private RoomConnection roomConnection;

        // A separate random source avoids affecting gameplay or network random state.
        private readonly System.Random visualRandom = new System.Random();
        private Vector2[] cloudHome;
        private Color[] cloudColors;
        private Quaternion[] foliageHome;
        private Vector2[] butterflyHome;
        private Quaternion[] butterflyRotations;
        private Sprite[] butterflySprites;
        private Vector3[] buttonScales;
        private Vector3[] badgeScales;
        private Vector3[] nameScales;
        private Color[] badgeColors, nameColors;
        private Vector2[] namePositions;
        private RoomButtonMotionTarget[] buttonMotion;
        private float[] buttonMotionScale;
        private float[] buttonPulseAt;
        private float[] badgePulseAt;
        private bool[] badgeWasVisible;
        private UnityAction[] buttonListeners;
        private WoodenSignTransition signTransition;
        private RoomConnection observedConnection;
        private Vector3 shadowScale;
        private Vector2 chickHome, leafHome;
        private Quaternion leafRotation;
        private Sprite idleSprite;
        private Color shadowColor, leafColor, checkColor;
        private Color[] dustColors;
        private bool copyRequested;
        private float clock, nextHop, hopAt, landedAt, nextLeaf, leafAt, checkAt;

        private void Awake()
        {
            cloudHome = new Vector2[clouds.Length];
            cloudColors = new Color[clouds.Length];
            for (int i = 0; i < clouds.Length; i++)
                if (clouds[i]) { cloudHome[i] = clouds[i].rectTransform.anchoredPosition; cloudColors[i] = clouds[i].color; }

            foliageHome = new Quaternion[foliage.Length];
            for (int i = 0; i < foliage.Length; i++)
                if (foliage[i]) foliageHome[i] = foliage[i].localRotation;

            butterflyHome = new Vector2[butterflies.Length];
            butterflyRotations = new Quaternion[butterflies.Length];
            butterflySprites = new Sprite[butterflies.Length];
            for (int i = 0; i < butterflies.Length; i++)
                if (butterflies[i])
                {
                    butterflyHome[i] = butterflies[i].rectTransform.anchoredPosition;
                    butterflyRotations[i] = butterflies[i].rectTransform.localRotation;
                    butterflySprites[i] = butterflies[i].sprite;
                }

            if (windLeaf)
            {
                leafHome = windLeaf.rectTransform.anchoredPosition;
                leafRotation = windLeaf.rectTransform.localRotation;
                leafColor = windLeaf.color;
                windLeaf.enabled = false;
            }
            foreach (TitleLetter letter in titleLetters) letter.Capture();
            if (chick) { chickHome = chick.rectTransform.anchoredPosition; idleSprite = chick.sprite; }
            if (groundShadow) { shadowScale = groundShadow.rectTransform.localScale; shadowColor = groundShadow.color; }
            dustColors = new Color[landingDust.Length];
            for (int i = 0; i < landingDust.Length; i++)
                if (landingDust[i]) { dustColors[i] = landingDust[i].color; landingDust[i].enabled = false; }

            signTransition = new WoodenSignTransition(entryPanel, entryCard, lobbyPanel, lobbyCard, settingsPanel, settingsCard);

            buttonScales = new Vector3[buttons.Length];
            buttonMotion = new RoomButtonMotionTarget[buttons.Length];
            buttonMotionScale = new float[buttons.Length];
            buttonPulseAt = new float[buttons.Length];
            buttonListeners = new UnityAction[buttons.Length];
            for (int i = 0; i < buttons.Length; i++)
            {
                if (!buttons[i]) continue;
                buttonScales[i] = buttons[i].transform.localScale;
                buttonMotion[i] = buttons[i].GetComponent<RoomButtonMotionTarget>();
                if (!buttonMotion[i]) buttonMotion[i] = buttons[i].gameObject.AddComponent<RoomButtonMotionTarget>();
                int captured = i;
                buttonListeners[i] = () => OnVisualClick(captured);
            }
            badgeScales = new Vector3[playerBadges.Length];
            badgeColors = new Color[playerBadges.Length];
            badgePulseAt = new float[playerBadges.Length];
            badgeWasVisible = new bool[playerBadges.Length];
            for (int i = 0; i < playerBadges.Length; i++)
                if (playerBadges[i])
                {
                    badgeScales[i] = playerBadges[i].rectTransform.localScale;
                    badgeColors[i] = playerBadges[i].color;
                }
            nameScales = new Vector3[playerNames.Length];
            namePositions = new Vector2[playerNames.Length];
            nameColors = new Color[playerNames.Length];
            for (int i = 0; i < playerNames.Length; i++)
                if (playerNames[i])
                {
                    nameScales[i] = playerNames[i].rectTransform.localScale;
                    namePositions[i] = playerNames[i].rectTransform.anchoredPosition;
                    nameColors[i] = playerNames[i].color;
                }
            if (copyCheck) { checkColor = copyCheck.color; copyCheck.enabled = false; }
        }

        private void OnEnable()
        {
            clock = 0f;
            nextHop = RandomBetween(3f, 5.5f);
            nextLeaf = RandomBetween(6f, 10f);
            hopAt = landedAt = leafAt = checkAt = -100f;
            copyRequested = false;
            signTransition?.Reset();
            signTransition?.Tick(clock);
            for (int i = 0; i < buttons.Length; i++)
            {
                buttonPulseAt[i] = -100f;
                buttonMotionScale[i] = 1f;
                if (buttons[i] && buttonListeners[i] != null) buttons[i].onClick.AddListener(buttonListeners[i]);
            }
            for (int i = 0; i < playerBadges.Length; i++)
            {
                badgePulseAt[i] = -100f;
                badgeWasVisible[i] = false;
            }
            ObserveConnection();
        }

        private void Start() => ObserveConnection();

        private void ObserveConnection()
        {
            var session = RoomReturnController.Instance;
            RoomConnection connection = session && session.Connection ? session.Connection : roomConnection;
            if (observedConnection == connection) return;
            if (observedConnection) observedConnection.Changed -= OnConnectionChanged;
            observedConnection = connection;
            if (observedConnection) observedConnection.Changed += OnConnectionChanged;
            OnConnectionChanged();
        }

        private void OnConnectionChanged()
        {
            if (!observedConnection || observedConnection.State != RoomState.LoadingStageSelection ||
                clouds.Length == 0 || !clouds[0] || !clouds[0].sprite) return;
            // This is an observer, never a gate on the actual load. Cosmetic errors must not interrupt networking.
            try { RoomCloudWipe.Begin(observedConnection, clouds[0].sprite, gameObject.scene.handle); }
            catch (Exception exception) { Debug.LogWarning("Room cloud transition could not start: " + exception.Message, this); }
        }

        private void OnDisable()
        {
            ResetTitle();
            // Returning to the menu or disabling this effect restores its original layout.
            if (buttonListeners == null) return;
            if (observedConnection) observedConnection.Changed -= OnConnectionChanged;
            observedConnection = null;
            signTransition?.Reset();
            for (int i = 0; i < buttons.Length; i++)
                if (buttons[i])
                {
                    if (buttonListeners[i] != null) buttons[i].onClick.RemoveListener(buttonListeners[i]);
                    buttons[i].transform.localScale = buttonScales[i];
                }
            for (int i = 0; i < playerBadges.Length; i++)
                if (playerBadges[i])
                {
                    playerBadges[i].rectTransform.localScale = badgeScales[i];
                    playerBadges[i].color = badgeColors[i];
                }
            for (int i = 0; i < playerNames.Length; i++) RestoreName(i);
            for (int i = 0; i < clouds.Length; i++)
                if (clouds[i]) { clouds[i].rectTransform.anchoredPosition = cloudHome[i]; clouds[i].color = cloudColors[i]; }
            for (int i = 0; i < foliage.Length; i++)
                if (foliage[i]) foliage[i].localRotation = foliageHome[i];
            for (int i = 0; i < butterflies.Length; i++)
                if (butterflies[i])
                {
                    butterflies[i].rectTransform.anchoredPosition = butterflyHome[i];
                    butterflies[i].rectTransform.localRotation = butterflyRotations[i];
                    butterflies[i].sprite = butterflySprites[i];
                }
            if (windLeaf)
            {
                windLeaf.enabled = false;
                windLeaf.rectTransform.anchoredPosition = leafHome;
                windLeaf.rectTransform.localRotation = leafRotation;
                windLeaf.color = leafColor;
            }
            if (chick) { chick.rectTransform.anchoredPosition = chickHome; chick.sprite = idleSprite; }
            if (groundShadow) { groundShadow.rectTransform.localScale = shadowScale; groundShadow.color = shadowColor; }
            foreach (Image dust in landingDust) if (dust) dust.enabled = false;
            if (copyCheck) { copyCheck.enabled = false; copyCheck.color = checkColor; }
        }

        private void OnDestroy() => signTransition?.Dispose();

        private float RandomBetween(float min, float max) => min + (float)visualRandom.NextDouble() * (max - min);

        private void Update()
        {
            // Unscaled time keeps the room's cosmetic loops independent of gameplay time scale.
            clock += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            AnimateScenery();
            AnimateChick();
        }

        private void LateUpdate()
        {
            // The network controller can activate the other panel at any time during Update.
            signTransition?.Tick(clock);
            AnimateInterface();
            signTransition?.Capture();
        }

        private void AnimateScenery()
        {
            if (!scenery) return;
            float w = scenery.rect.width;
            float h = scenery.rect.height;
            if (w < 1f || h < 1f) return;

            for (int i = 0; i < clouds.Length; i++)
            {
                Image cloud = clouds[i];
                if (!cloud) continue;
                float half = cloud.rectTransform.rect.width * 0.5f;
                float min = -w * 0.5f - half, span = w + half * 2f;
                float x = min + Mathf.Repeat(cloudHome[i].x - min + clock * (8f + i * 5f), span);
                cloud.rectTransform.anchoredPosition = new Vector2(x, cloudHome[i].y);
                // Leave the sky above the chick clear around the centered title.
                Color tint = cloudColors[i];
                float distance = Mathf.Abs(x - chickHome.x);
                tint.a *= Mathf.SmoothStep(0.35f, 1f, Mathf.InverseLerp(half, half + 235f, distance));
                cloud.color = tint;
            }

            float sharedWind = Mathf.Sin(clock * 1.1f) * (0.65f + 0.35f * Mathf.Sin(clock * 0.31f));
            for (int i = 0; i < foliage.Length; i++)
            {
                if (!foliage[i]) continue;
                float angle = 5f * sharedWind + 2.5f * Mathf.Sin(clock * 1.65f + i * 1.19f);
                foliage[i].localRotation = foliageHome[i] * Quaternion.Euler(0f, 0f, angle);
            }

            for (int i = 0; i < butterflies.Length; i++)
            {
                Image butterfly = butterflies[i];
                if (!butterfly) continue;
                bool onRight = i % 2 != 0;
                float t = clock + i * 7.4f;
                // Stays to the sides of the menu rather than crossing the buttons or text.
                float x = onRight ? 0.947f + 0.027f * Mathf.Sin(t * 0.41f) : 0.13f + 0.055f * Mathf.Sin(t * 0.36f);
                float y = onRight ? 0.30f + 0.13f * Mathf.Sin(t * 0.37f) : 0.48f + 0.125f * Mathf.Sin(t * 0.47f);
                y += 0.012f * Mathf.Sin(t * 2.1f);
                butterfly.rectTransform.anchoredPosition = new Vector2((x - 0.5f) * w, (y - 0.5f) * h);
                butterfly.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 12f * Mathf.Sin(t * 1.05f));
                Sprite[] frames = onRight ? lavenderWingFrames : amberWingFrames;
                int phase = Mathf.FloorToInt(t * 10f) % 4;
                int frame = phase == 3 ? 1 : phase;
                if (frame < frames.Length && frames[frame] && butterfly.sprite != frames[frame]) butterfly.sprite = frames[frame];
            }

            if (!windLeaf) return;
            if (clock >= nextLeaf)
            {
                leafAt = clock;
                nextLeaf = clock + RandomBetween(11f, 16f);
            }
            float leafT = (clock - leafAt) / 4.7f;
            windLeaf.enabled = leafT >= 0f && leafT < 1f;
            if (windLeaf.enabled)
            {
                windLeaf.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-w * 0.49f, w * 0.17f, leafT), -h * 0.30f + 25f * Mathf.Sin(leafT * 8f));
                windLeaf.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-18f, 92f, leafT) + 12f * Mathf.Sin(leafT * 12f));
                Color tint = leafColor;
                tint.a *= 0.73f * Mathf.Sin(leafT * Mathf.PI);
                windLeaf.color = tint;
            }
        }

        private void ResetTitle()
        {
            if (!titleMoving) return;
            foreach (TitleLetter letter in titleLetters) letter.Pose(0f, 0f, 0f);
            titleMoving = false;
        }

        // The last P lands after the chick. Keep the wave on its own timeline.
        private void AnimateTitle(float elapsed)
        {
            const float wordDelay = .185f, letterDelay = .082f;
            const float crouch = .11f, flight = .436f, settle = .19f;
            const float end = crouch + flight + settle;
            int last = titleLetters.Length - 1;
            if (last < 0 || elapsed >= (last / 4) * wordDelay + (last % 4) * letterDelay + end)
            {
                ResetTitle();
                return;
            }

            titleMoving = true;
            for (int i = 0; i < titleLetters.Length; i++)
            {
                float t = elapsed - (i / 4) * wordDelay - (i % 4) * letterDelay;
                float arc = Mathf.Clamp01((t - crouch) / flight);
                float compression = t < crouch ? t / crouch : (t - crouch - flight) / settle;
                float press = compression > 0f && compression < 1f ? Mathf.Sin(compression * Mathf.PI) : 0f;
                titleLetters[i].Pose(4f * arc * (1f - arc), press, titleHopHeight);
            }
        }

        private void AnimateChick()
        {
            if (!chick) return;
            if (clock >= nextHop)
            {
                hopAt = clock;
                nextHop = clock + hopDuration + RandomBetween(4f, 6.7f);
            }
            float t = (clock - hopAt) / Mathf.Max(hopDuration, 0.2f);
            bool hopping = t >= 0f && t < 1f;
            AnimateTitle(clock - hopAt);
            if (hopping)
            {
                float arc = 4f * t * (1f - t);
                chick.rectTransform.anchoredPosition = chickHome + Vector2.up * (hopHeight * arc);
                Sprite pose = t < 0.52f ? jumpSprite : fallSprite;
                if (pose && chick.sprite != pose) chick.sprite = pose;
                if (groundShadow)
                {
                    groundShadow.rectTransform.localScale = shadowScale * Mathf.Lerp(1f, 0.78f, arc);
                    Color tint = shadowColor;
                    tint.a *= Mathf.Lerp(1f, 0.72f, arc);
                    groundShadow.color = tint;
                }
            }
            else
            {
                if (hopAt > -99f && landedAt < hopAt) landedAt = clock;
                chick.rectTransform.anchoredPosition = chickHome;
                if (chick.sprite != idleSprite) chick.sprite = idleSprite;
                if (groundShadow) { groundShadow.rectTransform.localScale = shadowScale; groundShadow.color = shadowColor; }
            }

            Vector2 ground = groundShadow ? groundShadow.rectTransform.anchoredPosition : chickHome + Vector2.down * 165f;
            float dustT = (clock - landedAt) / 0.44f;
            bool dustVisible = dustT >= 0f && dustT < 1f;
            for (int i = 0; i < landingDust.Length; i++)
            {
                Image puff = landingDust[i];
                if (!puff) continue;
                puff.enabled = dustVisible;
                if (!dustVisible) continue;
                float side = i % 2 == 0 ? -1f : 1f;
                float distance = 34f + (i / 2) * 28f + 65f * dustT;
                puff.rectTransform.anchoredPosition = ground + new Vector2(side * distance, 6f + 24f * dustT + (i / 2) * 6f);
                puff.rectTransform.localScale = Vector3.one * (0.68f + 0.60f * dustT);
                Color tint = dustColors[i];
                tint.a *= 0.75f * (1f - dustT);
                puff.color = tint;
            }
        }

        private void OnVisualClick(int index)
        {
            buttonPulseAt[index] = clock;
            if (buttons[index] == copyButton) copyRequested = true;
        }

        private void AnimateInterface()
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                if (!buttons[i]) continue;
                bool interactive = buttons[i].isActiveAndEnabled && buttons[i].IsInteractable();
                bool hovered = interactive && buttonMotion[i] && buttonMotion[i].Hovered;
                bool pressed = interactive && buttonMotion[i] && buttonMotion[i].Pressed;
                float target = pressed ? 0.955f : hovered ? 1.035f : 1f;
                buttonMotionScale[i] = Mathf.MoveTowards(buttonMotionScale[i], target, Mathf.Min(Time.unscaledDeltaTime, 0.1f) * 0.8f);
                float t = Mathf.Clamp01((clock - buttonPulseAt[i]) / 0.15f);
                buttons[i].transform.localScale = buttonScales[i] * (buttonMotionScale[i] - 0.035f * Mathf.Sin(t * Mathf.PI));
            }

            for (int i = 0; i < playerBadges.Length; i++)
            {
                Image badge = playerBadges[i];
                if (!badge) continue;
                bool visible = badge.isActiveAndEnabled;
                if (visible && !badgeWasVisible[i])
                {
                    // During a panel change the entire player list fades in together.
                    badgePulseAt[i] = signTransition != null && signTransition.EnteringLobby ? clock - 0.27f : clock;
                }
                badgeWasVisible[i] = visible;
                float t = Mathf.Clamp01((clock - badgePulseAt[i]) / 0.27f);
                float pop = visible ? Mathf.Lerp(0.8f, 1f, t) + 0.12f * Mathf.Sin(t * Mathf.PI) : 1f;
                float alpha = visible ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.60f)) : 1f;
                badge.rectTransform.localScale = badgeScales[i] * pop;
                Color badgeTint = badgeColors[i];
                badgeTint.a *= alpha;
                badge.color = badgeTint;
                if (i < playerNames.Length && playerNames[i])
                {
                    if (!visible) RestoreName(i);
                    else
                    {
                        TMP_Text name = playerNames[i];
                        name.rectTransform.localScale = nameScales[i] * Mathf.Lerp(0.94f, 1f, t);
                        name.rectTransform.anchoredPosition = namePositions[i] + Vector2.down * (8f * (1f - t));
                        Color tint = nameColors[i];
                        tint.a *= alpha;
                        name.color = tint;
                    }
                }
            }

            if (copyRequested)
            {
                copyRequested = false;
                // Observe the existing controller's success message instead of guessing success or changing room code.
                if (statusText && (statusText.text == "Room code copied." || statusText.text == "Connection address copied.")) checkAt = clock;
            }
            if (copyCheck)
            {
                float t = (clock - checkAt) / 1.1f;
                copyCheck.enabled = t >= 0f && t < 1f;
                if (copyCheck.enabled)
                {
                    Color tint = checkColor;
                    tint.a *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 1f, t));
                    copyCheck.color = tint;
                }
            }
        }

        private void RestoreName(int i)
        {
            if (!playerNames[i]) return;
            playerNames[i].rectTransform.localScale = nameScales[i];
            playerNames[i].rectTransform.anchoredPosition = namePositions[i];
            playerNames[i].color = nameColors[i];
        }
    }
}
