using System;
using UnityEngine;

namespace JumpJumpJumpJump.WindowCleaning
{
    // Follow the pose already chosen by Stage01FarmPresentation on each peer.
    [DefaultExecutionOrder(100)]
    public sealed class WindowCleaningChickArt : MonoBehaviour
    {
        [Serializable]
        private struct Pose
        {
            public Sprite body;
            public Sprite apron;
            public Vector2 toolPosition;
            public bool facesLeft;
        }

        [SerializeField] private SpriteRenderer body;
        [SerializeField] private SpriteRenderer apron;
        [SerializeField] private SpriteRenderer squeegee;
        [SerializeField] private Pose[] poses;

        private void LateUpdate()
        {
            foreach (Pose pose in poses)
            {
                if (pose.body != body.sprite) continue;

                apron.sprite = pose.apron;
                squeegee.enabled = true;
                apron.flipX = body.flipX;
                apron.flipY = body.flipY;
                squeegee.flipX = pose.facesLeft ^ body.flipX;
                squeegee.flipY = body.flipY;
                Vector3 tool = squeegee.transform.localPosition;
                tool.x = body.flipX ? -pose.toolPosition.x : pose.toolPosition.x;
                tool.y = body.flipY ? -pose.toolPosition.y : pose.toolPosition.y;
                squeegee.transform.localPosition = tool;
                return;
            }

            apron.sprite = null;
            squeegee.enabled = false;
        }
    }
}
