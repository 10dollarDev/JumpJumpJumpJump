using UnityEngine;

namespace JumpJumpJumpJump.Networking
{
    // 기존 음원의 기본 볼륨을 유지하면서 BGM 또는 SFX 설정을 곱합니다.
    public sealed class GameAudioChannel : MonoBehaviour
    {
        [SerializeField] private AudioSource source;
        [SerializeField] private GameAudioBus bus = GameAudioBus.Sfx;
        private float originalVolume;
        internal GameAudioBus Bus => bus;

        private void Reset() => source = GetComponent<AudioSource>();

        private void Awake()
        {
            if (source) originalVolume = source.volume;
        }

        private void OnEnable()
        {
            LocalGameSettings.AudioChanged += RefreshVolume;
            RefreshVolume();
        }

        private void OnDisable()
        {
            LocalGameSettings.AudioChanged -= RefreshVolume;
            if (source) source.volume = originalVolume;
        }

        private void RefreshVolume()
        {
            if (source) source.volume = originalVolume * (bus == GameAudioBus.Master ? 1f : LocalGameSettings.GetVolume(bus));
        }

        internal static void AttachSfx(AudioSource source)
            => Attach(source, GameAudioBus.Sfx);

        internal static GameAudioChannel Attach(AudioSource source, GameAudioBus bus)
        {
            foreach (var existing in source.GetComponents<GameAudioChannel>())
            {
                if (existing.source != source) continue;
                existing.Configure(bus, existing.originalVolume);
                return existing;
            }
            var channel = source.gameObject.AddComponent<GameAudioChannel>();
            channel.source = source;
            channel.Configure(bus, source.volume);
            return channel;
        }

        internal void Configure(GameAudioBus channelBus, float baseVolume)
        {
            bus = channelBus;
            originalVolume = Mathf.Clamp01(baseVolume);
            RefreshVolume();
        }
    }
}
