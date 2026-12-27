using System.Collections.Generic;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JumpJumpJumpJump.Audio
{
    [DisallowMultipleComponent]
    public sealed class AudioManager : MonoBehaviour
    {
        private const string DropletRecoveryId = "Test.PersonalRecovery.Droplet";

        private sealed class Voice
        {
            internal AudioSource Source;
            internal GameAudioChannel Channel;
            internal double AvailableAt;
            internal bool Gimmick;
        }

        [SerializeField] private GameAudioCatalog catalog;
        private readonly List<Voice> voices = new();
        private readonly Dictionary<string, AudioSource> stageLoops = new();
        private bool stageLoopsBlocked;
        private AudioSource bgm;
        private GameAudioChannel bgmChannel;
        private string selectedJumpSetId;
        private string personalRecoveryId = SoundIds.PersonalRecovery;
        private Scene lastScene;
        private RoomConnection lastRoom;
        private RoomState lastRoomState;
        private StageCatalog lastCatalog;
        private bool musicInitialized;
        private double lastUiSelectAt = double.NegativeInfinity;

        public static AudioManager Instance { get; private set; }
        internal static string AuthoritySetId(string sceneName)
            => Instance && Instance.catalog
                ? Instance.catalog.GetSetIdForScene(Instance.selectedJumpSetId, sceneName) : string.Empty;

        // Resolve on the authority before dispatch so every recipient plays the same cue.
        internal static string ResolveApprovedEffectId(string id)
            => id == SoundIds.PersonalRecovery && Instance ? Instance.personalRecoveryId : id;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (!Instance) new GameObject(nameof(AudioManager)).AddComponent<AudioManager>();
        }

        private void Awake()
        {
            if (Instance && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            if (!catalog) catalog = Resources.Load<GameAudioCatalog>("Audio/GameAudioCatalog");
            selectedJumpSetId = catalog ? catalog.DefaultJumpSetId : string.Empty;
            if (catalog && catalog.FindEffect(DropletRecoveryId)?.Clip != null)
                personalRecoveryId = DropletRecoveryId;
            bgm = CreateSource("BGM");
            bgm.loop = true;
            bgmChannel = GameAudioChannel.Attach(bgm, GameAudioBus.Bgm);
            SceneManager.activeSceneChanged += OnSceneChanged;
        }

        private void Update()
        {
            Scene scene = SceneManager.GetActiveScene();
            RoomConnection room = CurrentRoom;
            RoomState state = room ? room.State : RoomState.Idle;
            StageCatalog stageCatalog = ResolveCatalog(room);
            if (musicInitialized && scene == lastScene && room == lastRoom && state == lastRoomState
                && stageCatalog == lastCatalog) return;

            musicInitialized = true;
            lastScene = scene;
            lastRoom = room;
            lastRoomState = state;
            lastCatalog = stageCatalog;
            bgmChannel.Configure(GameAudioBus.Bgm, stageCatalog ? stageCatalog.BgmBaseVolume : 1f);
            SetBgm(stageCatalog ? stageCatalog.ResolveBgm(scene.name, room && room.IsInRoom) : null);
        }

        private static RoomConnection CurrentRoom => RoomReturnController.Instance
            ? RoomReturnController.Instance.Connection : null;

        private StageCatalog ResolveCatalog(RoomConnection room)
            => room && room.Catalog ? room.Catalog : catalog ? catalog.DefaultStageCatalog : null;

        private AudioSource CreateSource(string sourceName)
        {
            var child = new GameObject(sourceName);
            child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            return source;
        }

        private void SetBgm(AudioClip clip)
        {
            if (bgm.clip == clip) return;
            bgm.Stop();
            bgm.clip = clip;
            if (clip) bgm.Play();
        }

        private void OnSceneChanged(Scene previous, Scene current)
        {
            StopStageLoops();
            stageLoopsBlocked = false;
            // Clear transient gameplay effects from the unloaded scene. Keep UI and BGM.
            foreach (Voice voice in voices)
            {
                if (voice.Channel.Bus == GameAudioBus.UI) continue;
                voice.Source.Stop();
                voice.AvailableAt = 0;
            }
            musicInitialized = false;
        }

        private bool PlayCue(SoundCue cue, GameAudioBus bus, bool gimmick = false)
        {
            if (cue == null || !cue.Clip) return false;
            double now = AudioSettings.dspTime;
            Voice voice = null;
            foreach (Voice candidate in voices)
                if (!candidate.Source.isPlaying && now >= candidate.AvailableAt)
                {
                    voice = candidate;
                    break;
                }

            if (voice == null)
            {
                AudioSource source = CreateSource("Effect Voice");
                voice = new Voice { Source = source, Channel = GameAudioChannel.Attach(source, bus) };
                voices.Add(voice);
            }
            voice.Channel.Configure(bus, cue.Volume);
            voice.Gimmick = gimmick;
            voice.Source.clip = cue.Clip;
            voice.Source.pitch = cue.Pitch;
            voice.AvailableAt = now + cue.Clip.length / cue.Pitch;
            voice.Source.Play();
            return true;
        }

        public static bool PlayEffect(string id, GameAudioBus bus = GameAudioBus.Sfx)
        {
            if (!Instance || !Instance.catalog) return false;
            if (id == SoundIds.UiSelect && bus == GameAudioBus.UI)
            {
                double now = Time.unscaledTimeAsDouble;
                if (now - Instance.lastUiSelectAt < .075d) return false;
                Instance.lastUiSelectAt = now;
            }
            if (id == SoundIds.StageFail || id == SoundIds.StageRestart)
                Instance.StopGimmicks();
            else if (id == SoundIds.StageClear) Instance.StopStageLoops();
            if (id == SoundIds.StageFail || id == SoundIds.StageClear) Instance.stageLoopsBlocked = true;
            else if (id == SoundIds.StageStart || id == SoundIds.StageRestart) Instance.stageLoopsBlocked = false;
            bool gimmick = id != null && (id.StartsWith("Gimmick.", System.StringComparison.Ordinal) || id == SoundIds.Warning);
            return Instance.PlayCue(Instance.catalog.FindEffect(id), bus, gimmick);
        }

        // The server confirms the event; each receiving player checks their own camera.
        internal static bool PlayVisibleEffect(string id, Vector3 center, Vector3 size)
        {
            Camera camera = Camera.main;
            if (!camera || !camera.isActiveAndEnabled) return false;
            Bounds bounds = new(center, size);
            bounds.Expand(.2f);
            if (!GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera), bounds)) return false;
            return PlayEffect(id);
        }

        // Continuous effects follow authoritative stage snapshots on each peer.
        internal static void SetStageLoop(string id, bool playing)
        {
            if (!Instance || !Instance.catalog) return;
            Instance.SetLoop(id, playing);
        }

        private void SetLoop(string id, bool playing)
        {
            stageLoops.TryGetValue(id, out AudioSource source);
            SoundCue cue = playing && !stageLoopsBlocked ? catalog.FindEffect(id) : null;
            if (cue == null || !cue.Clip)
            {
                if (source && source.isPlaying) source.Stop();
                return;
            }
            if (!source)
            {
                source = CreateSource(id);
                source.loop = true;
                GameAudioChannel.Attach(source, GameAudioBus.Sfx);
                stageLoops[id] = source;
            }
            if (source.isPlaying && source.clip == cue.Clip) return;
            source.clip = cue.Clip;
            source.pitch = cue.Pitch;
            source.GetComponent<GameAudioChannel>().Configure(GameAudioBus.Sfx, cue.Volume);
            source.Play();
        }

        private void StopStageLoops()
        {
            foreach (AudioSource source in stageLoops.Values) if (source) source.Stop();
        }

        private void StopGimmicks()
        {
            StopStageLoops();
            foreach (Voice voice in voices)
            {
                if (!voice.Gimmick) continue;
                voice.Source.Stop();
                voice.AvailableAt = 0;
            }
        }

        // Called by the receive side of an authoritative gameplay event, including the host.
        internal static bool ReceiveApprovedAction(string sceneName, int slot, string role, bool actualJump, string setId)
        {
            if (!Instance || slot < 0 || slot > 3) return false;
            return Instance.PlayAction(sceneName, slot, role, actualJump, setId);
        }

        private bool PlayAction(string sceneName, int slot, string role, bool actualJump, string setId)
        {
            StageCatalog stageCatalog = ResolveCatalog(CurrentRoom);
            StageAudioProfile profile = stageCatalog ? stageCatalog.GetAudioProfile(sceneName) : null;
            if (profile)
            {
                JumpSoundPolicy policy = profile.Resolve(slot, role, out SoundCue replacement);
                if (policy == JumpSoundPolicy.Disabled) return false;
                if (policy == JumpSoundPolicy.Override) return profile.CanPlayReplacement && PlayCue(replacement, GameAudioBus.Jump);
            }
            if (!actualJump || !catalog) return false;
            JumpSoundSet set = catalog.FindJumpSet(setId);
            return set && PlayCue(set.GetCue(slot), GameAudioBus.Jump);
        }

        // Test-only selection; clients always receive the host's set ID with the action.
        public bool TrySelectJumpSetForTesting(string id)
        {
            if (!Application.isEditor && !Debug.isDebugBuild) return false;
            NetworkManager manager = NetworkManager.Singleton;
            if (manager && manager.IsListening && !manager.IsServer) return false;
            if (!catalog || !catalog.FindJumpSet(id)) return false;
            selectedJumpSetId = id;
            Debug.Log($"Jump sound set: {selectedJumpSetId}", this);
            return true;
        }

        [ContextMenu("Test/A")]
        private void SelectTestSetA() => SelectTestSet("TEST_Set_A");

        [ContextMenu("Test/B")]
        private void SelectTestSetB() => SelectTestSet("TEST_Set_B");

        [ContextMenu("Test/E")]
        private void SelectTestSetE() => SelectTestSet("TEST_Set_E");

        [ContextMenu("Test/Refined A")]
        private void SelectRefinedA() => SelectTestSet("TEST_Set_A_Refined");

        [ContextMenu("Test/Refined B")]
        private void SelectRefinedB() => SelectTestSet("TEST_Set_B_Refined");

        [ContextMenu("Test/Refined E")]
        private void SelectRefinedE() => SelectTestSet("TEST_Set_E_Refined");

        [ContextMenu("Test/Clear A")]
        private void SelectClearA() => SelectTestSet("TEST_Set_A_Clear");

        [ContextMenu("Test/Clear B")]
        private void SelectClearB() => SelectTestSet("TEST_Set_B_Clear");

        [ContextMenu("Test/Clear E")]
        private void SelectClearE() => SelectTestSet("TEST_Set_E_Clear");

        private void SelectTestSet(string id)
        {
            if (Application.isPlaying) TrySelectJumpSetForTesting(id);
        }

        [ContextMenu("Personal Recovery/Original")]
        private void SelectOriginalRecovery() => SelectPersonalRecovery(SoundIds.PersonalRecovery, "Original");

        [ContextMenu("Personal Recovery/01 Collect")]
        private void SelectCollectRecovery() => SelectPersonalRecovery("Test.PersonalRecovery.Collect", "01 Collect");

        [ContextMenu("Personal Recovery/02 Droplet")]
        private void SelectDropletRecovery() => SelectPersonalRecovery(DropletRecoveryId, "02 Droplet");

        [ContextMenu("Personal Recovery/03 Reward")]
        private void SelectRewardRecovery() => SelectPersonalRecovery("Test.PersonalRecovery.Reward", "03 Reward");

        private void SelectPersonalRecovery(string id, string label)
        {
            if (!Application.isPlaying || (!Application.isEditor && !Debug.isDebugBuild)) return;
            NetworkManager manager = NetworkManager.Singleton;
            if (manager && manager.IsListening && !manager.IsHost) return;
            if (!catalog || catalog.FindEffect(id)?.Clip == null) return;

            personalRecoveryId = id;
            Debug.Log($"Personal recovery sound: {label}", this);
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            SceneManager.activeSceneChanged -= OnSceneChanged;
            Instance = null;
        }
    }
}
