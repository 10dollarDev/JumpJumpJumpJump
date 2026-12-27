using JumpJumpJumpJump.Networking;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace JumpJumpJumpJump.Audio
{
    [DisallowMultipleComponent]
    public sealed class UISoundEmitter : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        ISelectHandler, IDeselectHandler, IPointerClickHandler, ISubmitHandler, ICancelHandler
    {
        [SerializeField] private string selectId = SoundIds.UiSelect;
        [SerializeField] private string clickId = SoundIds.UiClick;
        [SerializeField] private string cancelId = SoundIds.UiCancel;
        [SerializeField] private string popupId = SoundIds.UiPopup;
        [SerializeField] private string errorId = SoundIds.UiError;
        [SerializeField] private bool pointerSelect = true;

        private Selectable selectable;
        private Button boundButton;
        private int lastSelectFrame = -1, lastClickFrame = -1;
        private bool hovered, focused;
        private bool automaticCancel = true;

        private void Awake() => Bind(GetComponent<Selectable>());

        // Controllers call this before their existing onClick listeners. It also works for inactive UI.
        internal static void Attach(Selectable control, bool cancel = false, bool suppressHover = false)
        {
            if (!control) return;
            var emitter = control.GetComponent<UISoundEmitter>();
            if (!emitter) emitter = control.gameObject.AddComponent<UISoundEmitter>();
            emitter.Bind(control);
            emitter.automaticCancel = false; // Actual Escape/back behavior belongs to the controller.
            if (suppressHover) emitter.pointerSelect = false;
            if (cancel) emitter.clickId = emitter.cancelId;
        }

        private void Bind(Selectable control)
        {
            selectable = control;
            var button = control as Button;
            if (boundButton == button) return;
            if (boundButton) boundButton.onClick.RemoveListener(PlayClick);
            boundButton = button;
            if (boundButton) boundButton.onClick.AddListener(PlayClick);
        }

        private bool Interactable => isActiveAndEnabled && (!selectable || selectable.IsInteractable());

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!Interactable || hovered) return;
            hovered = true;
            if (pointerSelect && !focused) PlaySelect();
        }

        public void OnPointerExit(PointerEventData eventData) => hovered = false;

        public void OnSelect(BaseEventData eventData)
        {
            if (!Interactable || focused) return;
            focused = true;
            if (!hovered) PlaySelect();
        }

        public void OnDeselect(BaseEventData eventData) => focused = false;

        public void OnPointerClick(PointerEventData eventData)
        {
            // Button.onClick already validates mouse and keyboard activation.
            if (!boundButton && eventData.button == PointerEventData.InputButton.Left) PlayClick();
        }

        public void OnSubmit(BaseEventData eventData)
        {
            if (!boundButton) PlayClick();
        }

        public void OnCancel(BaseEventData eventData)
        {
            if (automaticCancel && Interactable) PlayCancel();
        }

        public void PlaySelect()
        {
            if (!Interactable || lastSelectFrame == Time.frameCount) return;
            lastSelectFrame = Time.frameCount;
            PlayLocal(selectId);
        }

        public void PlayClick()
        {
            if (!Interactable || lastClickFrame == Time.frameCount) return;
            lastClickFrame = Time.frameCount;
            PlayLocal(clickId);
        }

        internal static void PlayLocal(string id) => AudioManager.PlayEffect(id, GameAudioBus.UI);

        public void PlayCancel() => PlayLocal(cancelId);
        public void PlayPopup() => PlayLocal(popupId);
        public void PlayError() => PlayLocal(errorId);

        private void OnDisable() => hovered = focused = false;

        private void OnDestroy()
        {
            if (boundButton) boundButton.onClick.RemoveListener(PlayClick);
        }
    }
}
