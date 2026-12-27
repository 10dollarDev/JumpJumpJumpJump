using System;
using System.Collections.Generic;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    public sealed class C2RedesignedLayout : MonoBehaviour
    {
        // Scale the draft so its 245 units/s match C1's 4.8 Unity units/s.
        public const float DraftUnit = 4.8f / 245f;
        public enum SolidKind { Crate, Upper, Hanger }
        public enum StairKind { Left, Right, Return }
        public enum WolfKind { Red, Blue, Green }

        [Serializable] public sealed class SolidLink { public SolidKind kind; public Collider2D collider; }
        [Serializable] public sealed class FloorLink
        {
            public BoxCollider2D leftWall, rightWall, slab, ceiling, spikes, bridge, collapse;
            public GameObject bridgeSpikes;
            public SpriteRenderer bridgeArt, collapseArt;
            public SolidLink[] solids = Array.Empty<SolidLink>();
        }
        [Serializable] public sealed class StairLink
        {
            public int from, to;
            public StairKind kind;
            public Transform[] points;
        }
        [Serializable] public sealed class RefillLink
        {
            public BoxCollider2D trigger;
            public SpriteRenderer art;
            public int floor;
            public JumpPlayerColor color;
        }
        [Serializable] public sealed class WolfLink
        {
            public Transform spawn;
            public SpriteRenderer art;
            public WolfKind kind;
            public int floor, direction, firstFloor, lastFloor, travel;
            public float speed;
            public bool pursuer;
        }

        [SerializeField] private Transform playerSpawn;
        [SerializeField] private BoxCollider2D exit;
        [SerializeField] private FloorLink[] floors;
        [SerializeField] private StairLink[] stairs;
        [SerializeField] private RefillLink[] refills;
        [SerializeField] private WolfLink[] wolves;

        internal Transform PlayerSpawn => playerSpawn;
        internal FloorLink[] Floors => floors;
        internal RefillLink[] Refills => refills;
        internal WolfLink[] Wolves => wolves;
        internal float HorizontalUnit => Mathf.Abs(transform.lossyScale.x);

        public void Configure(Transform start, BoxCollider2D goal, FloorLink[] rooms, StairLink[] routes,
            RefillLink[] pickups, WolfLink[] enemies)
        {
            playerSpawn = start;
            exit = goal;
            floors = rooms;
            stairs = routes;
            refills = pickups;
            wolves = enemies;
        }

        internal Vector3 World(double x, double y) => transform.TransformPoint((float)x, -(float)y, 0);

        private Vector2 Point(Vector3 world)
        {
            Vector3 point = transform.InverseTransformPoint(world);
            return new Vector2((float)Math.Round(point.x, 2), (float)Math.Round(-point.y, 2));
        }

        private C2RedesignedRun.Area BoundsOf(Collider2D collider)
        {
            if (!collider) return default;
            Bounds bounds = collider.bounds;
            Vector2 a = Point(bounds.min), b = Point(bounds.max);
            return new C2RedesignedRun.Area(a.x, b.x, b.y, a.y);
        }

        internal C2RedesignedRun.Course ReadCourse()
        {
            if (!playerSpawn || !exit || floors == null || floors.Length is < 2 or > 16 ||
                wolves == null || wolves.Length is < 1 or > 16 || refills == null || refills.Length > 64 || stairs == null)
                throw new InvalidOperationException("C2 requires scene-authored floors, paths, wolves, refills and an exit.");

            var rooms = new C2RedesignedRun.Floor[floors.Length];
            var down = new List<C2RedesignedRun.Stair>[floors.Length];
            for (int i = 0; i < floors.Length; i++)
            {
                var link = floors[i];
                if (!link.leftWall || !link.rightWall || !link.slab || !link.ceiling)
                    throw new InvalidOperationException($"C2 floor {i + 1} has missing terrain links.");
                var solids = Array.ConvertAll(link.solids, s => new C2RedesignedRun.Solid(s.kind, BoundsOf(s.collider)));
                rooms[i] = new C2RedesignedRun.Floor(i, BoundsOf(link.leftWall).Right, BoundsOf(link.rightWall).Left,
                    BoundsOf(link.slab).Top, BoundsOf(link.ceiling).Top, BoundsOf(link.spikes), BoundsOf(link.bridge),
                    BoundsOf(link.collapse), solids);
                down[i] = new List<C2RedesignedRun.Stair>();
            }
            var paths = new C2RedesignedRun.Stair[stairs.Length];
            for (int i = 0; i < stairs.Length; i++)
            {
                StairLink link = stairs[i];
                if ((uint)link.from >= rooms.Length || (uint)link.to >= rooms.Length || link.points is not { Length: >= 2 })
                    throw new InvalidOperationException($"C2 stair {i} has invalid floor or point links.");
                paths[i] = new C2RedesignedRun.Stair(i, link.from, link.to, link.kind,
                    Array.ConvertAll(link.points, point => Point(point.position)));
                if (link.kind == StairKind.Return) rooms[link.from].Return = paths[i];
                else down[link.from].Add(paths[i]);
            }
            for (int i = 0; i < rooms.Length; i++) rooms[i].Down = down[i].ToArray();
            return new C2RedesignedRun.Course(rooms, paths, Point(playerSpawn.position), BoundsOf(exit),
                Array.ConvertAll(refills, link => new C2RedesignedRun.Refill(link.floor, link.color, BoundsOf(link.trigger))),
                Array.ConvertAll(wolves, link => new C2RedesignedRun.WolfStart(link, Point(link.spawn.position))));
        }
    }
}
