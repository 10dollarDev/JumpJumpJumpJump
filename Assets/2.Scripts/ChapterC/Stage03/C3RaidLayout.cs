using System;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    // 행동 하나의 맵입니다. 좌표는 모두 이 오브젝트 기준이며 씬에서 직접 고칠 수 있습니다.
    public sealed class C3RaidLayout : MonoBehaviour
    {
        internal const float Tick = .02f;

        [Serializable]
        public sealed class Patrol
        {
            public Transform body;
            public Vector2 from, to;
            public float period = 4, phase, bounce = 1.1f;
            [Tooltip("공격 2회 성공 후 가시 투구를 쓰는 부하")] public GameObject helmet;
            public float helmetOffset;

            internal Vector2 At(float time, float speedUp) => Vector2.Lerp(from, to, Swing(time, period * speedUp, phase));
            internal bool Armored(float time, int level)
                => helmet && level > 1 && Mathf.Repeat(time + helmetOffset, 3f) < 1.3f;
        }

        [Serializable]
        public sealed class Ball
        {
            public Transform body;
            public Vector2 from, to;
            public float period = 2.6f, phase;
            [Tooltip("이 횟수만큼 공격에 성공한 뒤부터 나타남")] public int level;

            internal Vector2 At(float time) => Vector2.Lerp(from, to, Swing(time, period, phase));
        }

        [Serializable]
        public sealed class Refill
        {
            public Transform body;
            [Tooltip("-1은 전원, 0~3은 빨강·파랑·노랑·초록")] public int color = -1;
        }

        [Serializable]
        public sealed class Gate
        {
            public BoxCollider2D shape;
            [Tooltip("모두 처리해야 열리는 부하·과녁·물방울의 비트")] public int needs;
        }

        [Serializable]
        public sealed class Target
        {
            public Transform body;
            public JumpPlayerColor color;
            public float radius = .75f;
        }

        [Serializable]
        public sealed class Pad
        {
            public Transform body;
            [Tooltip("1은 불, 2는 얼음")] public int element;
            public float left, right, top;
            public bool floating;
            public int level;
        }

        [Serializable]
        public sealed class ElementWall
        {
            public BoxCollider2D shape;
            [Tooltip("뚫는 데 필요한 속성. 1은 불, 2는 얼음")] public int element;
            public int direction = 1;
        }

        [Serializable]
        public sealed class ArrowLane
        {
            public Rect zone;
            public float height, startX, endX, speed, interval;
            [Tooltip("공격 1회 성공 후의 간격")] public float fastInterval;
            [Tooltip("1회 성공 후 높낮이를 번갈아 쏘고, 2회 성공 후 두 발씩 쏨")] public bool varied;
        }

        [Serializable]
        public sealed class Foothold
        {
            public Rect zone;
            public BoxCollider2D shape;
            public float fromX, speed;
        }

        public Transform entrance, attackPoint, bossSpot;
        public float fallLimit = -2;
        public Rect view;
        public Patrol[] patrols = Array.Empty<Patrol>();
        public Ball[] balls = Array.Empty<Ball>();
        public BoxCollider2D[] spikes = Array.Empty<BoxCollider2D>();
        public Refill[] refills = Array.Empty<Refill>();
        public Gate[] gates = Array.Empty<Gate>();
        public Target[] targets = Array.Empty<Target>();
        public Pad[] pads = Array.Empty<Pad>();
        public ElementWall[] walls = Array.Empty<ElementWall>();
        public ArrowLane[] lanes = Array.Empty<ArrowLane>();
        public Foothold[] footholds = Array.Empty<Foothold>();
        [Tooltip("초당 이동 거리. 0이면 독안개가 없음")] public float fogSpeed;
        public float fogDelay = 1.2f;
        public Transform fog;

        internal const float ArrowDelay = .8f, ArrowLength = .8f;

        internal int GoalCount => patrols.Length + targets.Length + walls.Length;
        internal int GoalMask => (1 << GoalCount) - 1;
        internal float FogFront(float time) => fogSpeed > 0 ? fogSpeed * (time - fogDelay) : float.NegativeInfinity;
        internal static float PatrolSpeed(int level) => level > 0 ? .72f : 1;

        internal static float Swing(float time, float period, float phase)
            => Mathf.PingPong((time / Mathf.Max(.01f, period) + phase) * 2, 1);

        internal bool FootholdReady(int index, int startedAt, float time)
        {
            if (startedAt <= 0) return false;
            var item = footholds[index];
            return time - startedAt * Tick >= ArrowDelay + (item.fromX - FootholdLeft(item)) / item.speed;
        }

        internal float FootholdLeft(Foothold item)
            => item.shape.transform.localPosition.x + item.shape.offset.x - item.shape.size.x * .5f;

        // 조준선이 보인 뒤 0.8초부터 같은 간격으로 쏩니다. 화면과 판정이 같은 계산을 씁니다.
        internal static int Arrows(ArrowLane lane, int level, float elapsed, Vector2[] tips)
        {
            int count = 0;
            float interval = level > 0 ? lane.fastInterval : lane.interval;
            for (int volley = 0; volley < (lane.varied && level > 1 ? 2 : 1); volley++)
            {
                float time = elapsed - ArrowDelay - volley * .22f;
                for (int shot = Mathf.FloorToInt(time / interval); shot >= 0 && count < tips.Length; shot--)
                {
                    float x = lane.startX - lane.speed * (time - shot * interval);
                    if (x < lane.endX) break;
                    tips[count++] = new Vector2(x, lane.height + (lane.varied && level > 0 && shot % 2 == 1 ? 1.1f : 0));
                }
            }
            return count;
        }

        // 호스트의 충돌과 각 PC의 화면에 같은 상태를 적용합니다.
        internal void ApplyShapes(in C3Frame frame, int level)
        {
            for (int i = 0; i < gates.Length; i++)
                gates[i].shape.enabled = (frame.cleared & gates[i].needs) != gates[i].needs;
            for (int i = 0; i < walls.Length; i++)
                walls[i].shape.enabled = (frame.opening & (1 << i)) == 0;
            for (int i = 0; i < footholds.Length; i++)
                footholds[i].shape.enabled = FootholdReady(i, i == 0 ? frame.firstFoothold : frame.secondFoothold, frame.tick * Tick);
            foreach (var pad in pads)
                if (pad.body.gameObject.activeSelf != level >= pad.level) pad.body.gameObject.SetActive(level >= pad.level);
        }
    }
}
