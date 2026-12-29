using System;
using System.Collections.Generic;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    // 수레 코스의 배치입니다. 자식 좌표는 도안 단위이고 Y만 위쪽이 양수입니다.
    public sealed class C2BowLayout : MonoBehaviour
    {
        public const float Unit = 6.72f / 230f;
        public enum Danger { FallingRock, Fire, Cart }

        [Serializable] public sealed class Track
        {
            public Transform root;
            public Transform[] points;
            [Tooltip("이어지는 레일 번호. 없으면 -1")] public int next = -1;
            [Tooltip("갈림길의 위쪽 길")] public bool upper;
            [Tooltip("끝에서 수레를 저절로 띄움")] public bool launch;
            [Tooltip("왼쪽부터 이어지는 충돌선. 보통은 하나")] public EdgeCollider2D[] edges;
        }

        [Serializable] public sealed class Roof
        {
            public int track;
            public Transform left, right;
            [Tooltip("레일에서 천장까지의 높이")] public float clearance;
            [Tooltip("양 끝에서 원래 천장으로 이어지는 길이")] public float taper;
        }

        [Serializable] public sealed class Block
        {
            public int track;
            public float radius;
            public Transform anchor;
        }

        [Serializable] public sealed class Trap
        {
            public Danger kind;
            public int track;
            [Tooltip("수레가 이 자리를 지나면 시작")] public Transform cue;
            public Transform source;
            public float delay, speed;
            [Tooltip("돌이 떨어지면 사라지는 레일")] public EdgeCollider2D gap;
            public SpriteRenderer warning, art;
        }

        [Serializable] public sealed class Target
        {
            [Tooltip("수레가 닿아야 하는 자리와 그림")] public Transform body;
            [Tooltip("0 빨강, 1 파랑, 2 노랑, 3 초록, -1 아무 비행")] public int color = -1;
            [Tooltip("맞히면 사라지는 돌 번호. 없으면 -1")] public int block = -1;
            [Tooltip("맞히면 사라지는 함정 번호. 없으면 -1")] public int trap = -1;
            [Tooltip("과녁과 위협을 잇는 점선")] public GameObject link;
        }

        public Transform start, finish, lavaOrigin;
        public Track[] tracks;
        public Roof[] roofs;
        public Block[] blocks;
        public Trap[] traps;
        public Target[] targets;
        [Tooltip("팀 전체 회복")] public SpriteRenderer[] refills;
        [Tooltip("회복마다 붙어 있는 레일 번호")] public int[] refillTracks;

        [Header("그림")]
        public Transform[] railTiles;
        public Transform[] ceilingTiles;
        public Transform minecart, lava, front;
        public SpriteRenderer[] debris;

        [Header("수레 속도 (도안 단위 / 초)")]
        [Min(1)] public float cruise = 560;
        [Min(1)] public float minimum = 325, maximum = 880;
        [Min(.1f)] public float slopeResponse = 2.9f;
        [Min(0)] public float slopeInfluence = 850;

        private readonly Dictionary<Collider2D, int> trackByEdge = new();

        internal int TrackOf(Collider2D edge) => trackByEdge.TryGetValue(edge, out int index) ? index : -1;

        internal void BindTracks()
        {
            trackByEdge.Clear();
            for (int i = 0; i < tracks.Length; i++)
                foreach (var edge in tracks[i].edges)
                {
                    edge.enabled = true;
                    trackByEdge.Add(edge, i);
                }
        }

        internal Vector3 World(double x, double y) => transform.TransformPoint((float)x, -(float)y, 0);

        // 도안은 아래쪽이 양수입니다.
        internal Vector2 Draft(Transform point)
        {
            Vector3 v = transform.InverseTransformPoint(point.position);
            return new Vector2(Mathf.Round(v.x * 10) / 10, Mathf.Round(-v.y * 100) / 100);
        }

        internal C2BowRun.Course Read() => new()
        {
            StartX = Draft(start).x, Finish = Draft(finish).x, LavaBase = Draft(lavaOrigin).y,
            Rails = Array.ConvertAll(tracks, t => new C2BowRun.Rail(Array.ConvertAll(t.points, Draft), t.next, t.upper, t.launch)),
            Roofs = Array.ConvertAll(roofs, r => (r.track, Draft(r.left).x, Draft(r.right).x, r.clearance, r.taper)),
            Blocks = Array.ConvertAll(blocks, b => (b.track, Draft(b.anchor).x, b.radius)),
            Refills = Array.ConvertAll(refills, r => Draft(r.transform)),
            Traps = Array.ConvertAll(traps, t =>
            {
                Vector2 source = Draft(t.source);
                float left = 0, right = 0;
                if (t.gap)
                {
                    left = Mathf.Round(t.gap.points[0].x);
                    right = Mathf.Round(t.gap.points[^1].x);
                }
                return new C2BowRun.Trap(t.kind, t.track, Draft(t.cue).x, source.x, source.y, t.delay, t.speed, left, right);
            }),
            Targets = Array.ConvertAll(targets, t => (Draft(t.body), t.color, t.block, t.trap)),
            Layout = this
        };
    }
}
