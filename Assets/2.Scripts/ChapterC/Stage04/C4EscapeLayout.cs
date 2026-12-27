using System;
using UnityEngine;
namespace JumpJumpJumpJump.ChapterC
{
    public sealed class C4EscapeLayout : MonoBehaviour
    {
        // C3 scale. The draft has a downward Y axis; scene transforms are in Unity's upward space.
        public const float Unit = 6.72f / 230f;
        public enum Danger { Impact, Rock, Ember, Cart, Fire, Wave, Shake }
        [Serializable] public sealed class Track
        {
            public Transform root;
            public Transform[] points;
            public int next;
            public bool upper, launch;
        }
        [Serializable] public sealed class Roof
        {
            public int track;
            public Transform left, right;
            public float clearance, taper;
        }
        [Serializable] public sealed class Trigger
        {
            public Danger kind;
            public int track;
            public Transform cue, source, gapStart, gapEnd;
            public double delay, speed, maxSpeed, offset, end;
            public SpriteRenderer warning, art;
        }
        [Serializable] public sealed class Block
        {
            public int track;
            public bool cart;
            public float radius;
            public Transform anchor;
        }
        [Serializable] public sealed class Pickup
        {
            public SpriteRenderer art;
            public int track;
            public bool personal;
            public JumpPlayerColor color;
        }
        public Transform start, west, east, shaftTop, finish, lavaOrigin;
        public BoxCollider2D[] shelves, boxes;
        public Track[] tracks;
        public Roof[] roofs;
        public Trigger[] traps;
        public Pickup[] pickups;
        public Sprite[] personalRecoverySprites;
        public Block[] blocks;
        public Transform[] railTiles, ceilingTiles;
        public Transform minecart, shaftLava, lava, crest;
        public SpriteRenderer[] debris;
        public Camera stageCamera;
        public Sprite[] running;
        public Sprite jumping;
        [Header("Cart travel (Unity units / second)")]
        [Min(0.01f)] public float cruise = 560 * Unit, minimum = 325 * Unit, maximum = 880 * Unit;
        [Min(.1f)] public float slopeResponse = 2.9f;
        [Min(0)] public float slopeInfluence = 850 * Unit;
        internal readonly System.Collections.Generic.List<(EdgeCollider2D edge, int index, float x)> Surfaces = new();
        private readonly System.Collections.Generic.Dictionary<Collider2D, int> tracksByCollider = new();

        internal int TrackOf(Collider2D edge) => tracksByCollider.TryGetValue(edge, out int index) ? index : -1;

        internal void BindTracks()
        {
            Surfaces.Clear();
            tracksByCollider.Clear();
            foreach (Transform tile in railTiles)
            {
                var edge = tile.GetComponent<EdgeCollider2D>();
                int index = Array.FindIndex(tracks, rail => rail.root == tile.parent);
                if (!edge || index < 0) throw new InvalidOperationException("Missing rail collision link: " + tile.name);
                tracksByCollider.Add(edge, index);
                Surfaces.Add((edge, index, Draft(tile).x));
            }
        }

        internal Vector3 World(double x, double y) => transform.TransformPoint((float)x, -(float)y, 0);
        internal Vector2 Draft(Transform t)
        {
            Vector3 v = transform.InverseTransformPoint(t.position);
            return new Vector2(Mathf.Round(v.x), Mathf.Round(-v.y * 100) / 100);
        }
        internal C4EscapeRun.Course Read()
        {
            float ShelfHeight(BoxCollider2D box)
            {
                var top = box.transform.TransformPoint(box.offset + Vector2.up * (box.size.y * .5f));
                return Mathf.Round(-transform.InverseTransformPoint(top).y);
            }
            double Speed(float v) => Math.Round(v / Unit, 3);
            var rails = Array.ConvertAll(tracks, track =>
                new C4EscapeRun.Rail(track.root.name, Array.ConvertAll(track.points, Draft), track.next, track.upper, track.launch));
            return new C4EscapeRun.Course
            {
                Start = Draft(start), West = Draft(west).x, East = Draft(east).x, RoofY = Draft(shaftTop).y,
                Finish = Draft(finish).x, LavaBase = Draft(lavaOrigin).y,
                FirstShelfY = ShelfHeight(shelves[0]), BoardingY = ShelfHeight(shelves[^1]),
                Rails = rails, Roofs = Array.ConvertAll(roofs, r => new C4EscapeRun.Roof(
                    r.track, Draft(r.left).x, Draft(r.right).x, r.clearance, r.taper)),
                Blocks = Array.ConvertAll(blocks, b => new C4EscapeRun.Block(b.track, Draft(b.anchor).x, b.radius, b.cart)),
                Refills = Array.ConvertAll(pickups, p => new C4EscapeRun.Refill(
                    p.track, Draft(p.art.transform), p.personal ? p.color : null)),
                Traps = Array.ConvertAll(traps, t =>
                {
                    Vector2 point = Draft(t.source);
                    return new C4EscapeRun.Trap(t.kind, t.track, Draft(t.cue).x, point.x, point.y, t.delay,
                        t.speed, t.maxSpeed, t.offset, t.end, t.gapStart ? Draft(t.gapStart).x : 0,
                        t.gapEnd ? Draft(t.gapEnd).x : 0);
                }),
                Cruise = Speed(cruise), MinSpeed = Speed(minimum), MaxSpeed = Speed(maximum),
                Response = Math.Round(slopeResponse, 3), Grade = Speed(slopeInfluence)
            };
        }
    }
}