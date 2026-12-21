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
        private sealed class Voice
        {
            internal AudioSource Source;
            internal GameAudioChannel Channel;
            internal double AvailableAt;
        }

        [SerializeField] private GameAudioCatalog catalog;
        private readonly List<Voice> voices = new();
        private AudioSource bgm;
        private string selectedJumpSetId;
        private Scene lastScene;
        private RoomConnection lastRoom;
        private RoomState lastRoomState;
        private StageCatalog lastCatalog;
        private bool musicInitialized;

        public static AudioManager Instance { get; private set; }
        internal static string AuthoritySetId(string sceneName)
            => Instance && Instance.catalog
                ? Instance.catalog.GetSetIdForScene(Instance.selectedJumpSetId, sceneName) : string.Empty;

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
            bgm = CreateSource("BGM");
            bgm.loop = true;
            GameAudioChannel.Attach(bgm, GameAudioBus.Bgm);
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
            // Clear transient gameplay effects from the unloaded scene. Keep UI and BGM.
            foreach (Voice voice in voices)
            {
                if (voice.Channel.Bus == GameAudioBus.UI) continue;
                voice.Source.Stop();
                voice.AvailableAt = 0;
            }
            musicInitialized = false;
        }

        private bool PlayCue(SoundCue cue, GameAudioBus bus)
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
            voice.Source.clip = cue.Clip;
            voice.Source.pitch = cue.Pitch;
            voice.AvailableAt = now + cue.Clip.length / cue.Pitch;
            voice.Source.Play();
            return true;
        }

        public static bool PlayEffect(string id, GameAudioBus bus = GameAudioBus.Sfx)
        {
            if (!Instance || !Instance.catalog) return false;
            return Instance.PlayCue(Instance.catalog.FindEffect(id), bus);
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
                if (policy == JumpSoundPolicy.Override) return PlayCue(replacement, GameAudioBus.Jump);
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

        [ContextMenu("Test/C")]
        private void SelectTestSetC() => SelectTestSet("TEST_Set_C");

        [ContextMenu("Test/D")]
        private void SelectTestSetD() => SelectTestSet("TEST_Set_D");

        [ContextMenu("Test/E")]
        private void SelectTestSetE() => SelectTestSet("TEST_Set_E");

        private void SelectTestSet(string id)
        {
            if (Application.isPlaying) TrySelectJumpSetForTesting(id);
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            SceneManager.activeSceneChanged -= OnSceneChanged;
            Instance = null;
        }
    }
}
