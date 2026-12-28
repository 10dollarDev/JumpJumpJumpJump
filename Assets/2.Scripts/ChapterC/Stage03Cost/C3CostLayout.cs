using System;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    // 코스트 맵 하나의 배치입니다. 좌표는 모두 이 오브젝트 기준이며 씬에서 직접 고칠 수 있습니다.
    public sealed class C3CostLayout : MonoBehaviour
    {
        internal const float Tick = .02f, ArrowDelay = .8f, ArrowLength = .8f;

        [Serializable]
        public sealed class Patrol
        {
            public Transform body;
            public Vector2 from, to;
            public float period = 4, phase, bounce = 1.1f;

            internal Vector2 At(float time) => Vector2.Lerp(from, to, Swing(time, period, phase));
        }

        [Serializable]
        public sealed class Ball
        {
            public Transform body;
            public Vector2 from, to;
            public float period = 2.6f, phase;

            internal Vector2 At(float time) => Vector2.Lerp(from, to, Swing(time, period, phase));
        }

        [Serializable]
        public sealed class Coin
        {
            public Transform body;
            public float radius = .35f;
            [Tooltip("-1은 누구나, 0~3은 마지막으로 점프한 색이 빨강·파랑·노랑·초록일 때만")] public int color = -1;
            [Tooltip("0은 조건 없음, 1은 불, 2는 얼음을 두르고 닿아야 함")] public int element;
        }

        [Serializable]
        public sealed class Refill
        {
            public Transform body;
            [Tooltip("-1은 전원, 0~3은 빨강·파랑·노랑·초록")] public int color = -1;
        }

        [Serializable]
        public sealed class Pad
        {
            public Transform body;
            [Tooltip("1은 불, 2는 얼음")] public int element;
            public float left, right, top;
            public bool floating;
        }

        [Serializable]
        public sealed class ArrowLane
        {
            public Rect zone;
            public float height, startX, endX, speed, interval;
        }

        [Serializable]
        public sealed class Foothold
        {
            public Rect zone;
            public BoxCollider2D shape;
            public float fromX, speed;
        }

        [Serializable]
        public sealed class Shutter
        {
            [Tooltip("이 영역에 들어서면 닫힘")] public Rect passed;
            public BoxCollider2D shape;
        }

        [Serializable]
        public sealed class SafeSpot
        {
            public Vector2 feet;
            [Tooltip("다시 시작할 때 나아갈 방향. 1은 오른쪽, -1은 왼쪽")] public int direction = 1;
        }

        public Transform entrance, attackPoint, bossSpot;
        public float fallLimit = -2;
        public Rect view;
        public Coin[] coins = Array.Empty<Coin>();
        public Patrol[] patrols = Array.Empty<Patrol>();
        public Ball[] balls = Array.Empty<Ball>();
        public BoxCollider2D[] spikes = Array.Empty<BoxCollider2D>();
        public Refill[] refills = Array.Empty<Refill>();
        public Pad[] pads = Array.Empty<Pad>();
        public ArrowLane[] lanes = Array.Empty<ArrowLane>();
        public Foothold[] footholds = Array.Empty<Foothold>();
        public Shutter[] shutters = Array.Empty<Shutter>();
        [Tooltip("지나가며 밟은 마지막 자리에서 이어서 시작함")] public SafeSpot[] safeSpots = Array.Empty<SafeSpot>();

        internal static float Swing(float time, float period, float phase)
            => Mathf.PingPong((time / Mathf.Max(.01f, period) + phase) * 2, 1);

        internal bool FootholdReady(int index, int startedAt, float time)
        {
            if (startedAt <= 0) return false;
            var item = footholds[index];
            return time - startedAt * Tick >= ArrowDelay + (item.fromX - FootholdLeft(item)) / item.speed;
        }

        internal static float FootholdLeft(Foothold item)
            => item.shape.transform.localPosition.x + item.shape.offset.x - item.shape.size.x * .5f;

        // 조준선이 보인 뒤 0.8초부터 같은 간격으로 쏩니다. 화면과 판정이 같은 계산을 씁니다.
        internal static int Arrows(ArrowLane lane, float elapsed, Vector2[] tips)
        {
            int count = 0;
            float time = elapsed - ArrowDelay;
            for (int shot = Mathf.FloorToInt(time / lane.interval); shot >= 0 && count < tips.Length; shot--)
            {
                float x = lane.startX - lane.speed * (time - shot * lane.interval);
                if (x < lane.endX) break;
                tips[count++] = new Vector2(x, lane.height);
            }
            return count;
        }

        // 호스트의 충돌과 각 PC의 화면에 같은 상태를 적용합니다.
        internal void ApplyShapes(in C3CostFrame frame)
        {
            for (int i = 0; i < footholds.Length; i++)
                footholds[i].shape.enabled = FootholdReady(i, i == 0 ? frame.firstFoothold : frame.secondFoothold, frame.clock * Tick);
            for (int i = 0; i < shutters.Length; i++)
                shutters[i].shape.enabled = (frame.shut & 1 << i) != 0;
        }
    }
}
