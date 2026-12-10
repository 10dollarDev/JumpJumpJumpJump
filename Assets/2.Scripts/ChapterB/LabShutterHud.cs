using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    public sealed class LabShutterHud : MonoBehaviour
    {
        [SerializeField] private LabCharacterNetworkController character;
        [SerializeField] private GameObject rolePanel;

        private void Update()
        {
            bool choosing = character.Phase == LabGamePhase.WaitingForStageSetup;
            if (rolePanel.activeSelf != choosing) rolePanel.SetActive(choosing);
        }
    }
}
