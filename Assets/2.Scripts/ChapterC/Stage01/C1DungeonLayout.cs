using System;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    public sealed class C1DungeonLayout : MonoBehaviour
    {
        [Serializable]
        public sealed class Obstacle
        {
            public BoxCollider2D shape;
            public Transform destination;
            public Transform activation;
            public float speed;
            public float hopHeight;
            public float hopPeriod = 1;
            public bool slime;
            private Vector3 origin;

            internal void Remember()
            {
                origin = shape.transform.position;
                if (activation) shape.gameObject.SetActive(false);
            }

            internal void Present(float seconds, bool defeated)
            {
                shape.gameObject.SetActive(!defeated);
                if (defeated || !destination) return;
                Vector3 delta = destination.position - origin;
                float duration = delta.magnitude / Mathf.Max(.01f, Mathf.Abs(speed));
                float progress = speed == 0 ? 0 : seconds / Mathf.Max(.01f, duration);
                Vector3 position = origin + delta * (slime ? Mathf.PingPong(progress, 1) : Mathf.Clamp01(progress));
                if (!slime && progress >= 1) shape.gameObject.SetActive(false);
                if (slime)
                    position.y += hopHeight * Mathf.Abs(Mathf.Sin(Mathf.PI * seconds / Mathf.Max(.1f, hopPeriod)));
                else
                    shape.transform.GetChild(0).rotation = Quaternion.Euler(0, 0, (origin.x - position.x) * 100);
                shape.transform.position = position;
            }
        }

        public Transform entrance;
        public Transform fallLimit;
        public BoxCollider2D goal;
        public BoxCollider2D team;
        public BoxCollider2D blue;
        public Obstacle[] obstacles;

        internal void Remember()
        {
            foreach (var obstacle in obstacles) obstacle.Remember();
        }

        internal void Present(C1Frame frame)
        {
            team.gameObject.SetActive((frame.collected & 1) == 0);
            if (blue) blue.gameObject.SetActive((frame.collected & 2) == 0);
            for (int i = 0; i < obstacles.Length; i++)
            {
                var item = obstacles[i];
                int start = item.speed < 0 ? frame.front : frame.rear;
                int elapsed = item.activation ? frame.tick - start : frame.tick;
                bool waiting = item.activation && start == 0;
                item.Present(elapsed * Time.fixedDeltaTime, waiting || (frame.defeated & (1 << i)) != 0);
            }
        }
    }
}
