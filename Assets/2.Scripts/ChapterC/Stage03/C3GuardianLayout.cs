using System;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    // Match the draft's horizontal travel time to the speed used in B4.
    public sealed class C3GuardianLayout : MonoBehaviour
    {
        public const float Unit = 6.72f / 230f;

        [Serializable] public sealed class Ledge
        {
            public BoxCollider2D surface;
            public Transform leftStop, rightStop;
        }

        [Serializable] public sealed class Room
        {
            public GameObject root;
            public Transform start;
            public Ledge[] platforms;
            public Transform[] ports;
            public SpriteRenderer[] crystals, pickups;
            public Transform[] monsterSpawns;
            public SpriteRenderer[] shields;
        }

        public Room armor, core;
        public Transform west, east, ceiling, floor, highWater;
        public Transform[] ceilingSpikes, floorSpikes;
        public SpriteRenderer lava;
        public Transform statue, leftHand, rightHand;
        public SpriteRenderer[] shell, eyes;
        public GameObject heart;
        public SpriteRenderer[] monsters;
        public SpriteRenderer[] effects;
        public Sprite square, spike, fist, boulder, round;
        public Camera arenaCamera;

        internal Vector3 World(double x, double y) => transform.TransformPoint((float)x, -(float)y, 0);

        // Inactive phase colliders have empty world bounds, so read their local edges directly.
        private Vector2 Draft(Vector3 world)
        {
            Vector3 v = transform.InverseTransformPoint(world);
            return new Vector2(Mathf.Round(v.x * 2) / 2, Mathf.Round(-v.y * 2) / 2);
        }

        internal C3GuardianRun.Arena Read(Room room)
        {
            var arena = new C3GuardianRun.Arena
            {
                Start = Draft(room.start.position),
                Platforms = Array.ConvertAll(room.platforms, link =>
                {
                    BoxCollider2D box = link.surface;
                    Vector2 left = Draft(box.transform.TransformPoint(box.offset + Vector2.Scale(box.size, new Vector2(-.5f, .5f))));
                    Vector2 right = Draft(box.transform.TransformPoint(box.offset + box.size * .5f));
                    return new C3GuardianRun.Ledge(left.x, right.x, left.y, link.leftStop, link.rightStop);
                }),
                Ports = Array.ConvertAll(room.ports, p => Draft(p.position).y),
                Gems = Array.ConvertAll(room.crystals, g => Draft(g.transform.position)),
                Pickups = Array.ConvertAll(room.pickups, r => Draft(r.transform.position)),
                Spawns = Array.ConvertAll(room.monsterSpawns, m => Draft(m.position)),
                Spikes = Array.ConvertAll(floorSpikes, p => Draft(p.position).x),
                Columns = Array.ConvertAll(ceilingSpikes, p => Draft(p.position).x),
                Left = Draft(west.position).x, Right = Draft(east.position).x,
                Top = Draft(ceiling.position).y, Floor = Draft(floor.position).y,
                Lava = Draft(lava.transform.position).y, Rise = Draft(highWater.position).y
            };
            return arena;
        }
    }
}
