using System;
using JumpJumpJumpJump.Networking;
using UnityEngine;

namespace JumpJumpJumpJump.Burger
{
    public sealed class BurgerKitchenPresentation : MonoBehaviour
    {
        [Serializable]
        private struct Frame
        {
            public Sprite chick, hat, apron;
            public Vector2 plateAnchor;
            public float footY;
        }

        [SerializeField] private SharedCharacterNetworkController character;
        [SerializeField] private SpriteRenderer chick, hat, apron;
        [SerializeField] private Frame[] right, left;
        [SerializeField] private Transform plate;
        [SerializeField] private SpriteRenderer[] layers;
        [SerializeField] private SpriteRenderer bottomBun, topBun;
        [SerializeField] private float bottomBunHeight = .20f;
        [SerializeField] private Sprite[] ingredients;
        [SerializeField] private float[] ingredientHeights;
        [SerializeField] private float plateHeight;
        [SerializeField] private float standingFootY;
        [SerializeField] private Camera stageCamera;
        [SerializeField] private Vector2 cameraLimits;
        [SerializeField] private float cameraLookAhead = 1.65f;

        private Vector2 previousPosition, displayedVelocity;
        private bool facingRight = true;
        private float runTime;

        private void Awake()
        {
            if (layers.Length == 0 || layers.Length >= 10) return;
            int existing = layers.Length;
            Array.Resize(ref layers, 10);
            for (int i = existing; i < layers.Length; i++)
            {
                layers[i] = Instantiate(layers[existing - 1], plate);
                layers[i].sortingOrder += i - existing + 1;
            }
            topBun.sortingOrder = Mathf.Max(topBun.sortingOrder, layers[layers.Length - 1].sortingOrder + 1);
        }

        private void OnEnable()
        {
            restingArtPosition = chick.transform.localPosition;
            previousPosition = character.transform.position;
            ApplyFrame(right[0]);
            FollowCamera(previousPosition.x, true);
        }

        private bool waitingForOrder;
        private Vector2 waitPosition;
        private Vector3 restingArtPosition;

        public void SetOrderWait(bool waiting, bool faceRight, Vector2 position)
        {
            if (waitingForOrder && !waiting) chick.transform.localPosition = restingArtPosition;
            waitPosition = position;
            waitingForOrder = waiting;
            if (waiting) facingRight = faceRight;
        }

        private void LateUpdate()
        {
            var position = waitingForOrder ? waitPosition : (Vector2)character.transform.position;
            Vector2 displacement = position - previousPosition;
            previousPosition = position;
            float elapsed = Time.deltaTime;
            if (waitingForOrder || character.Phase != SharedGamePhase.Playing || displacement.sqrMagnitude > 4f)
            {
                displayedVelocity = Vector2.zero;
                runTime = 0f;
            }
            else if (elapsed > 0f)
            {
                displayedVelocity = Vector2.Lerp(displayedVelocity, displacement / elapsed,
                    1f - Mathf.Exp(-22f * elapsed));
                if (Mathf.Abs(displayedVelocity.x) > .35f) facingRight = displayedVelocity.x > 0f;
            }

            Frame[] direction = facingRight ? right : left;
            int index = 0;
            if (character.Phase == SharedGamePhase.Retrying) index = 7;
            else if (displayedVelocity.y > .55f) index = 5;
            else if (displayedVelocity.y < -.55f) index = 6;
            else if (Mathf.Abs(displayedVelocity.x) > .35f)
            {
                runTime += elapsed;
                index = 1 + Mathf.FloorToInt(runTime * 10f) % 4;
            }
            else runTime = 0f;

            if (chick.sprite != direction[index].chick) ApplyFrame(direction[index]);
            // Network interpolation can still be finishing the previous leg on a client.
            // Anchor only the artwork to the host's stop point during the wait.
            if (waitingForOrder && !character.IsServer)
                chick.transform.localPosition = restingArtPosition +
                    character.transform.InverseTransformVector((Vector3)waitPosition - character.transform.position);
            FollowCamera(position.x, Mathf.Abs(displacement.x) > 4f);
        }

        private void ApplyFrame(Frame frame)
        {
            chick.sprite = frame.chick;
            hat.sprite = frame.hat;
            apron.sprite = frame.apron;
            Bounds bounds = frame.chick.bounds;
            Vector3 position = waitingForOrder ? restingArtPosition : chick.transform.localPosition;
            position.y = standingFootY - (bounds.min.y + frame.footY * bounds.size.y) * chick.transform.localScale.y;
            restingArtPosition = position;
            chick.transform.localPosition = position;
            plate.localPosition = bounds.min + Vector3.Scale(bounds.size, frame.plateAnchor) + Vector3.up * .10f;
        }

        public void ShowPlate(uint order, bool visible, bool showBottomBun, bool showTopBun)
        {
            plate.gameObject.SetActive(visible);
            int shift = 0;
            for (uint remaining = order >> 3; remaining != 0; remaining >>= 3) shift += 3;

            float height = plateHeight;
            bottomBun.enabled = showBottomBun;
            bottomBun.transform.localPosition = new Vector3(0f, height, 0f);
            if (showBottomBun) height += bottomBunHeight;
            foreach (SpriteRenderer layer in layers)
            {
                int ingredient = shift < 0 ? -1 : (int)((order >> shift) & 7) - 1;
                layer.enabled = ingredient >= 0;
                if (ingredient >= 0)
                {
                    layer.sprite = ingredients[ingredient];
                    layer.transform.localPosition = new Vector3(0f, height, 0f);
                    height += ingredientHeights[ingredient];
                }
                shift -= 3;
            }
            topBun.enabled = showTopBun;
            topBun.transform.localPosition = new Vector3(0f, height, 0f);
        }

        private void FollowCamera(float characterX, bool snap)
        {
            float halfWidth = stageCamera.orthographicSize * stageCamera.aspect;
            float left = cameraLimits.x + halfWidth;
            float right = cameraLimits.y - halfWidth;
            float lead = facingRight ? cameraLookAhead : -cameraLookAhead;
            float target = left <= right ? Mathf.Clamp(characterX + lead, left, right) : (left + right) * .5f;
            Vector3 position = stageCamera.transform.position;
            position.x = snap ? target : Mathf.Lerp(position.x, target, 1f - Mathf.Exp(-8f * Time.deltaTime));
            stageCamera.transform.position = position;
        }
    }
}
