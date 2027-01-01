using System;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    // 코스트 맵 하나의 배치입니다. 좌표는 모두 이 오브젝트 기준이며 씬에서 직접 고칠 수 있습니다.
    public sealed class C3CostLayout : MonoBehaviour
    {
        internal const float Tick = .02f, ArrowDelay = .8f, ArrowLength = .8f;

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
            [Tooltip("-1은 그냥 놓인 코스트, 0부터는 이 번호의 스위치를 밟아야 철창이 열림")] public int lever = -1;
            [Tooltip("스위치를 밟은 뒤 움직이기까지 걸리는 초")] public float delay;
            [Tooltip("떨어지는 속도와 멈추는 높이. 먹을 때까지 그 높이에 매달려 있음")] public float fallSpeed, endHeight;
            [Tooltip("사슬이 매달린 곳. 길이가 0보다 크면 떨어지지 않고 좌우로 흔들림")] public Vector2 hook;
            public float ropeLength, swingPeriod;
            [Tooltip("흔들리는 폭. 양수면 오른쪽, 음수면 왼쪽에서 시작함")] public float swingWidth;
            public SpriteRenderer cage, rope;

            internal bool Swings => ropeLength > 0;
        }

        [Serializable]
        public sealed class Lever
        {
            public Transform body, button;
            [Tooltip("못 먹은 코스트를 남기고 이 구간에서 죽으면 처음 자리로 돌아가 다시 매달림")] public int firstSpot, lastSpot;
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
            [Tooltip("자리는 body를 따라가고, left와 right의 차이는 밟는 폭으로만 씀")] public float left, right, top;
            public bool floating;
        }

        [Serializable]
        public sealed class ArrowLane
        {
            [Tooltip("영역이 똑같은 줄은 함께 쏨 (낮은 줄과 높은 줄)")] public Rect zone;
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
            [Tooltip("가로 문. 90도 돌리면 옆길을 막는 세로 문이 됨")] public BoxCollider2D shape;
            [Tooltip("닫힌 뒤에는 적어도 이 안전 지점부터 다시 시작함")] public int nextSpot;
        }

        [Serializable]
        public sealed class SafeSpot
        {
            public Vector2 feet;
            [Tooltip("다시 시작할 때 나아갈 방향. 1은 오른쪽, -1은 왼쪽")] public int direction = 1;
        }

        [Serializable]
        public sealed class Wolf
        {
            [Tooltip("처음 서 있는 자리. 첫 자식에 그림이 있고, 달릴 때는 그 자식만 움직임")] public Transform body;
            public SpriteRenderer art, mark;
            [Tooltip("기절했을 때 도는 별")] public Transform stars;
            [Tooltip("1은 불, 2는 얼음")] public int element;
            [Tooltip("처음 달리는 방향. 1은 오른쪽, -1은 왼쪽")] public int direction = -1;
            [Tooltip("병아리가 이 영역에 들어서면 달리기 시작함")] public Rect wake;
            [Tooltip("달리는 범위의 양 끝")] public float left, right;
            [Tooltip("켜면 왼쪽 끝에서 돌아서지 않고 멈춤 (용암 앞)")] public bool stopsAtLeft;
        }

        public Transform entrance, attackPoint, bossSpot;
        public float fallLimit = -2;
        public Rect view;
        public Coin[] coins = Array.Empty<Coin>();
        [Tooltip("최대 3개")] public Lever[] levers = Array.Empty<Lever>();
        public Ball[] balls = Array.Empty<Ball>();
        public BoxCollider2D[] spikes = Array.Empty<BoxCollider2D>();
        public Refill[] refills = Array.Empty<Refill>();
        public Pad[] pads = Array.Empty<Pad>();
        [Tooltip("최대 8마리")] public Wolf[] wolves = Array.Empty<Wolf>();
        public ArrowLane[] lanes = Array.Empty<ArrowLane>();
        public Foothold[] footholds = Array.Empty<Foothold>();
        public Shutter[] shutters = Array.Empty<Shutter>();
        [Tooltip("같은 층에서 마지막으로 지나온 자리에서 이어서 시작함")] public SafeSpot[] safeSpots = Array.Empty<SafeSpot>();

        internal static float Swing(float time, float period, float phase)
            => Mathf.PingPong((time / Mathf.Max(.01f, period) + phase) * 2, 1);

        // 스위치를 밟은 뒤 흐른 시간으로 정해지므로 박자가 매번 같습니다. 먹을 수 있을 때만 참입니다.
        internal static bool CoinAt(Coin coin, Vector2 rest, int pressedAt, float time, out Vector2 at)
        {
            at = rest;
            if (coin.lever < 0) return true;
            float moved = time - pressedAt * Tick - coin.delay;
            bool open = pressedAt > 0 && moved >= 0;
            if (coin.Swings)
            {
                float side = coin.swingWidth * Mathf.Cos(2 * Mathf.PI * (open ? moved : 0) / coin.swingPeriod);
                at = coin.hook + new Vector2(side, -Mathf.Sqrt(coin.ropeLength * coin.ropeLength - side * side));
                return open;
            }
            if (!open) return false;
            at.y = Mathf.Max(coin.endHeight, at.y - coin.fallSpeed * moved);
            return true;
        }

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
