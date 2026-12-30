using System;
using System.Collections.Generic;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    // 수레 코스의 배치입니다. 자식 좌표는 도안 단위이고 Y만 위쪽이 양수입니다.
    public sealed class C2BowLayout : MonoBehaviour
    {
        public const float Unit = 6.72f / 230f;

        [Serializable] public sealed class Track
        {
            public Transform root;
            public Transform[] points;
            [Tooltip("같은 자리에 기본 길이 따로 있는 갈림길")] public bool upper;
            [Tooltip("끝에서 수레를 저절로 띄우는 힘. 0이면 띄우지 않음")] public float launch;
            [Tooltip("저절로 뜬 뒤의 최소 속도")] public float launchPace;
            [Tooltip("이 과녁을 맞혀야 생기는 길. 없으면 -1")] public int on = -1;
            [Tooltip("이 과녁을 맞히면 사라지는 길. 없으면 -1")] public int off = -1;
            [Tooltip("과녁이 여는 빠른 길의 속도. 0이면 보통 길")] public float pace;
            [Tooltip("길이 있을 때만 보이는 레일 그림")] public GameObject art;
            public EdgeCollider2D edge;
        }

        [Serializable] public sealed class Roof
        {
            public int track;
            public Transform left, right;
            [Tooltip("레일에서 천장까지의 높이")] public float clearance;
            [Tooltip("양 끝에서 원래 천장으로 이어지는 길이")] public float taper;
            [Tooltip("이 과녁을 맞혀야 생기는 천장. 없으면 -1")] public int on = -1;
            [Tooltip("과녁으로 생기는 천장의 충돌선과 그림")] public EdgeCollider2D edge;
            public GameObject art;
        }

        [Serializable] public sealed class Block
        {
            public int track;
            public float radius;
            public Transform anchor;
        }

        [Tooltip("마주 오는 수레")]
        [Serializable] public sealed class Trap
        {
            public int track;
            [Tooltip("수레가 이 자리를 지나면 시작")] public Transform cue;
            public Transform source;
            public float delay, speed;
            public SpriteRenderer warning, art;
        }

        [Serializable] public sealed class Target
        {
            [Tooltip("수레가 닿아야 하는 자리와 그림")] public Transform body;
            [Tooltip("0 빨강, 1 파랑, 2 노랑, 3 초록, -1 아무 비행")] public int color = -1;
            [Tooltip("과녁과 바뀌는 길을 잇는 점선")] public GameObject link;
            [Tooltip("맞히면 화살이 날아가는 자리")] public Transform goal;
        }

        public Transform start, finish;
        [Tooltip("길 위에 놓인 활")] public Transform bow;
        public Track[] tracks;
        public Roof[] roofs;
        public Block[] blocks;
        public Trap[] traps;
        public Target[] targets;
        [Tooltip("팀 전체 회복")] public SpriteRenderer[] refills;
        [Tooltip("회복마다 붙어 있는 레일 번호")] public int[] refillTracks;

        [Header("그림")]
        public Transform minecart;
        [Tooltip("바닥의 용암. 높이는 변하지 않음")] public Transform lava;
        [Tooltip("뒤에서 쫓아오는 용암 파도")] public Transform wave;

        [Header("수레 속도 (도안 단위 / 초)")]
        [Min(1)] public float cruise = 560;
        [Min(1)] public float minimum = 325, maximum = 880;
        [Min(.1f)] public float slopeResponse = 2.9f;
        [Min(0)] public float slopeInfluence = 850;
        [Tooltip("점프했다가 내려온 순간 남는 속도 비율. 과녁을 맞힌 비행은 느려지지 않음")] [Range(.1f, 1)] public float landing = .68f;

        [Header("쫓아오는 용암 (도안 단위)")]
        [Min(1)] public float waveSpeed = 564;
        [Tooltip("이보다 멀리 떨어지지 않음")] [Min(1)] public float waveGap = 480;

        private readonly Dictionary<Collider2D, int> trackByEdge = new();

        internal int TrackOf(Collider2D edge) => trackByEdge.TryGetValue(edge, out int index) ? index : -1;

        internal void BindTracks()
        {
            trackByEdge.Clear();
            for (int i = 0; i < tracks.Length; i++)
                trackByEdge.Add(tracks[i].edge, i);
            OpenRoads(0);
        }

        internal static bool Open(int on, int off, int hits)
            => (on < 0 || (hits >> on & 1) != 0) && (off < 0 || (hits >> off & 1) == 0);

        // 맞힌 과녁에 따라 있는 길과 천장만 단단하게 합니다.
        internal void OpenRoads(int hits)
        {
            foreach (Track track in tracks) track.edge.enabled = Open(track.on, track.off, hits);
            foreach (Roof roof in roofs)
                if (roof.edge) roof.edge.enabled = Open(roof.on, -1, hits);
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
            StartX = Draft(start).x, Finish = Draft(finish).x, Lava = Draft(lava).y,
            Rails = Array.ConvertAll(tracks, t => new C2BowRun.Rail(Array.ConvertAll(t.points, Draft), t.upper, t.launch, t.launchPace, t.pace, t.on, t.off)),
            Roofs = Array.ConvertAll(roofs, r => (r.track, Draft(r.left).x, Draft(r.right).x, r.clearance, r.taper, r.on)),
            Blocks = Array.ConvertAll(blocks, b => (b.track, Draft(b.anchor).x, b.radius)),
            Refills = Array.ConvertAll(refills, r => Draft(r.transform)),
            Traps = Array.ConvertAll(traps, t => new C2BowRun.Trap(t.track, Draft(t.cue).x, Draft(t.source).x, t.delay, t.speed)),
            Targets = Array.ConvertAll(targets, t => (Draft(t.body), t.color)),
            Layout = this
        };
    }
}
