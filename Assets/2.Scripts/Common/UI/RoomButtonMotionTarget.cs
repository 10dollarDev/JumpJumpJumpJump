using UnityEngine;
using UnityEngine.EventSystems;

namespace JumpJumpJumpJump.UI
{
    // Observes pointer state without forwarding or consuming the button's own events.
    [DisallowMultipleComponent]
    public sealed class RoomButtonMotionTarget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler
    {
        public bool Hovered { get; private set; }
        public bool Pressed { get; private set; }
        public void OnPointerEnter(PointerEventData eventData) => Hovered = true;
        public void OnPointerExit(PointerEventData eventData) { Hovered = false; Pressed = false; }
        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left) Pressed = true;
        }
        public void OnPointerUp(PointerEventData eventData) => Pressed = false;
        private void OnDisable() { Hovered = false; Pressed = false; }
    }
}
