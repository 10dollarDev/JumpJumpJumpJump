using JumpJumpJumpJump.Networking;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace JumpJumpJumpJump.Audio
{
    [DisallowMultipleComponent]
    public sealed class UISoundEmitter : MonoBehaviour, IPointerEnterHandler, ISelectHandler,
        IPointerClickHandler, ISubmitHandler, ICancelHandler
    {
        [SerializeField] private string selectId = SoundIds.UiSelect;
        [SerializeField] private string clickId = SoundIds.UiClick;
        [SerializeField] private string cancelId = SoundIds.UiCancel;
        [SerializeField] private string popupId = SoundIds.UiPopup;
        [SerializeField] private string errorId = SoundIds.UiError;
        [SerializeField] private bool pointerSelect = true;

        private Selectable selectable;
        private int lastSelectFrame = -1;

        private void Awake() => selectable = GetComponent<Selectable>();

        private bool Interactable => isActiveAndEnabled && (!selectable || selectable.IsInteractable());

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (pointerSelect) PlaySelect();
        }

        public void OnSelect(BaseEventData eventData) => PlaySelect();

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left) PlayClick();
        }

        public void OnSubmit(BaseEventData eventData) => PlayClick();
        public void OnCancel(BaseEventData eventData) => PlayCancel();

        public void PlaySelect()
        {
            if (!Interactable || lastSelectFrame == Time.frameCount) return;
            lastSelectFrame = Time.frameCount;
            AudioManager.PlayEffect(selectId, GameAudioBus.UI);
        }

        public void PlayClick()
        {
            if (Interactable) AudioManager.PlayEffect(clickId, GameAudioBus.UI);
        }

        public void PlayCancel() => AudioManager.PlayEffect(cancelId, GameAudioBus.UI);
        public void PlayPopup() => AudioManager.PlayEffect(popupId, GameAudioBus.UI);
        public void PlayError() => AudioManager.PlayEffect(errorId, GameAudioBus.UI);
    }
}
