using UnityEngine;

namespace JumpJumpJumpJump.Audio
{
    [CreateAssetMenu(menuName = "JumpJumpJumpJump/Audio/Jump Sound Set")]
    public sealed class JumpSoundSet : ScriptableObject
    {
        [SerializeField] private string id;
        [SerializeField] private SoundCue red = new();
        [SerializeField] private SoundCue blue = new();
        [SerializeField] private SoundCue yellow = new();
        [SerializeField] private SoundCue green = new();
        [SerializeField, Tooltip("Temporary audio for Editor and Development builds only.")]
        private bool testOnly;

        public string Id => id;
        public bool IsTestOnly => testOnly;
        public bool IsAvailable => !testOnly || Debug.isDebugBuild || Application.isEditor;

        public SoundCue GetCue(int slot) => slot switch
        {
            (int)JumpPlayerColor.Red => red,
            (int)JumpPlayerColor.Blue => blue,
            (int)JumpPlayerColor.Yellow => yellow,
            (int)JumpPlayerColor.Green => green,
            _ => null
        };
    }
}
