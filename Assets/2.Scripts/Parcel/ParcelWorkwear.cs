using System;
using System.Collections.Generic;
using UnityEngine;

namespace JumpJumpJumpJump.Parcel
{
    [DefaultExecutionOrder(150)]
    public sealed class ParcelWorkwear : MonoBehaviour
    {
        [Serializable]
        private struct Frame
        {
            public Sprite chick;
            public Sprite vest;
            public Sprite cap;
            public Vector2 localScale;
            public float localHeight;
        }

        [SerializeField] private SpriteRenderer chick;
        [SerializeField] private SpriteRenderer vest;
        [SerializeField] private SpriteRenderer cap;
        [SerializeField] private Frame[] frames;

        private readonly Dictionary<Sprite, Frame> byChick = new();

        private void Awake()
        {
            foreach (Frame frame in frames)
                byChick.Add(frame.chick, frame);
        }

        private void LateUpdate()
        {
            Frame frame = default;
            if (chick.sprite) byChick.TryGetValue(chick.sprite, out frame);
            vest.sprite = frame.vest;
            cap.sprite = frame.cap;
            vest.flipX = cap.flipX = chick.flipX;
            vest.flipY = cap.flipY = chick.flipY;

            if (frame.localScale.y <= 0f) return;
            // Fit the visible feet and cap to the existing collider without scaling the player.
            Vector3 position = chick.transform.localPosition;
            position.y = frame.localHeight;
            chick.transform.localPosition = position;
            chick.transform.localScale = new Vector3(frame.localScale.x, frame.localScale.y, 1f);
        }
    }
}

