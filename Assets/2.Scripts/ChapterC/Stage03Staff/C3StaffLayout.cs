using System;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    // 늑대 유적의 배치입니다. 충돌체와 자리는 씬에 놓고, 규칙은 도안 단위(Y는 아래쪽이 양수)로 읽습니다.
    public sealed class C3StaffLayout : MonoBehaviour
    {
        public const float Unit = 4.8f / 245f;
        public enum Element : byte { None, Fire, Ice }
        // Crate는 늑대가 뛰어넘는 턱, Upper는 병아리만 쓰는 위쪽 선반입니다. 선반은 아래에서 뚫고 올라갑니다.
        public enum SolidKind { Crate, Upper }
        public enum StairKind { Left, Right, Return }
        [Tooltip("늑대가 달리기 시작하는 때. 그 전에는 제자리에 서 있음")] public enum Wake { OwnFloor, FirstPad, Start }

        [Serializable] public sealed class SolidLink { public SolidKind kind; public BoxCollider2D collider; }

        [Serializable] public sealed class FloorLink
        {
            public BoxCollider2D leftWall, rightWall, slab, ceiling, bridge, collapse;
            public BoxCollider2D[] spikes = Array.Empty<BoxCollider2D>();
            public GameObject bridgeArt, bridgeSpikes, collapseArt;
            public SolidLink[] solids = Array.Empty<SolidLink>();
        }

        [Serializable] public sealed class StairLink
        {
            public int from, to;
            public StairKind kind;
            public Transform[] points;
        }

        [Serializable] public sealed class WolfLink
        {
            public Transform spawn;
            public SpriteRenderer art;
            [Tooltip("머리 위 속성 표시")] public SpriteRenderer mark;
            [Tooltip("기절했을 때 도는 별")] public Transform stars;
            public Element element;
            public int floor, direction = 1, firstFloor, lastFloor, travel;
            public float speed;
            [Tooltip("층을 내려가며 병아리를 따라옴")] public bool pursuer;
            public Wake wake;
            [Tooltip("이 사이만 오가는 늑대. 층 전체를 달리면 비워 둠")] public Transform laneLeft, laneRight;
        }

        [Serializable] public sealed class PadLink
        {
            public int floor;
            public Element element;
            [Tooltip("밟는 자리. 아래 변이 밟는 높이")] public BoxCollider2D area;
            [Tooltip("점프권을 다시 채울 수 있을 때 켜지는 빛")] public SpriteRenderer glow;
        }

        [Tooltip("첫 발판을 밟으면 열리는 문")]
        [Serializable] public sealed class DoorLink
        {
            public int floor;
            public BoxCollider2D wall;
            [Tooltip("열리면 위로 올라가는 그림")] public Transform art;
        }

        public Transform start;
        public BoxCollider2D exit;
        [Tooltip("바닥부터 천장까지 이어져 지나치면 반드시 얻음")] public BoxCollider2D staff;
        public Transform staffArt;
        [Tooltip("지팡이를 줍는 순간 살아남은 늑대가 몰려오는 자리")] public Transform ambush;
        [Min(1)] public float ambushGap = 90, ambushSpeed = 220;
        public FloorLink[] floors;
        public StairLink[] stairs;
        public WolfLink[] wolves;
        public PadLink[] pads;
        public DoorLink[] doors;

        internal Vector3 World(double x, double y) => transform.position + new Vector3((float)x * Unit, -(float)y * Unit, 0);

        internal Vector2 Draft(Vector3 world)
        {
            Vector3 p = world - transform.position;
            return new Vector2((float)Math.Round(p.x / Unit, 2), (float)Math.Round(-p.y / Unit, 2));
        }

        // 꺼져 있는 충돌체도 읽을 수 있게 크기로 계산합니다.
        private C3StaffRun.Area AreaOf(BoxCollider2D shape)
        {
            if (!shape) return default;
            Vector3 half = Vector3.Scale(shape.size, shape.transform.lossyScale) / 2, middle = shape.transform.TransformPoint(shape.offset);
            Vector2 a = Draft(middle - half), b = Draft(middle + half);
            return new C3StaffRun.Area(a.x, b.x, b.y, a.y);
        }

        private C3StaffRun.Area LaneOf(WolfLink wolf)
            => wolf.laneLeft && wolf.laneRight ? new C3StaffRun.Area(Draft(wolf.laneLeft.position).x, Draft(wolf.laneRight.position).x, 0, 0) : default;

        internal C3StaffRun.Course Read()
        {
            var rooms = new C3StaffRun.Floor[floors.Length];
            for (int i = 0; i < rooms.Length; i++)
            {
                var f = floors[i];
                rooms[i] = new C3StaffRun.Floor(i, AreaOf(f.leftWall).Right, AreaOf(f.rightWall).Left, AreaOf(f.slab).Top,
                    AreaOf(f.ceiling).Top, Array.ConvertAll(f.spikes, AreaOf), AreaOf(f.bridge), AreaOf(f.collapse),
                    Array.ConvertAll(f.solids, s => new C3StaffRun.Solid(s.kind, AreaOf(s.collider))));
            }
            var paths = new C3StaffRun.Stair[stairs.Length];
            for (int i = 0; i < paths.Length; i++)
            {
                var s = stairs[i];
                paths[i] = new C3StaffRun.Stair(i, s.from, s.to, s.kind, Array.ConvertAll(s.points, p => Draft(p.position)));
            }
            for (int i = 0; i < rooms.Length; i++)
            {
                rooms[i].Down = Array.FindAll(paths, p => p.From == i && p.Kind != StairKind.Return);
                rooms[i].Return = Array.Find(paths, p => p.From == i && p.Kind == StairKind.Return);
            }
            return new C3StaffRun.Course
            {
                Floors = rooms, Stairs = paths, Start = Draft(start.position), Exit = AreaOf(exit), Staff = AreaOf(staff),
                Wolves = Array.ConvertAll(wolves, w => new C3StaffRun.WolfStart(w, Draft(w.spawn.position), LaneOf(w))),
                Pads = Array.ConvertAll(pads, p => new C3StaffRun.Pad(p.floor, p.element, AreaOf(p.area))),
                Ambush = Draft(ambush.position)
            };
        }
    }
}
