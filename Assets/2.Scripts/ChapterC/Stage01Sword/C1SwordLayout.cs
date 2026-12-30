using System;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    // 문지기 앞과 던전의 배치입니다. 좌표와 크기는 씬에서 직접 고칠 수 있습니다.
    public sealed class C1SwordLayout : MonoBehaviour
    {
        internal const float Tick = .02f, HammerHalf = .4f;

        // 스위치 자리를 지나면 철창이 열리고 안의 물건이 앞길로 떨어집니다.
        [Serializable]
        public sealed class Cage
        {
            [Tooltip("병아리가 지나가면 스위치가 눌리는 영역")] public BoxCollider2D trigger;
            public Transform button;
            [Tooltip("떨어지는 물건. 이 콜라이더에 닿으면 얻음")] public BoxCollider2D item;
            public SpriteRenderer cage, rope;
            [Tooltip("스위치가 눌린 뒤 떨어지기까지 걸리는 초")] public float delay = .3f;
            [Tooltip("처음 매달린 높이, 멈추는 높이, 떨어지는 속도")] public float from = 2.2f, to = .7f, speed = 3;

            internal bool Falling(int pressedAt, float clock) => pressedAt > 0 && (clock - pressedAt) * Tick >= delay;

            internal float Height(int pressedAt, float clock)
                => pressedAt <= 0 ? from : Mathf.Max(to, from - speed * Mathf.Max(0, (clock - pressedAt) * Tick - delay));
        }

        [Header("문지기 앞")]
        public Transform post;
        [Tooltip("처음 걸어 들어오는 자리, 말을 듣는 자리, 들어가는 문")] public Transform arrive, stop, door;
        public BoxCollider2D trapdoor;
        public Transform leftLeaf, rightLeaf, bars, guard;
        [Tooltip("바닥이 열리기 전까지 구멍을 가리는 돌")] public GameObject pitCover;
        [Tooltip("창살이 올라간 뒤 보이는 문 안쪽")] public SpriteRenderer opening;
        [Tooltip("문이 열릴 때 문지기가 비켜서는 자리")] public Transform aside;

        [Header("던전")]
        public Transform entrance;
        public Transform fallLimit;
        public BoxCollider2D[] spikes;
        [Tooltip("C-4와 같은 철퇴. 좌표는 입구가 있는 던전 오브젝트 기준")] public C3CostLayout.Ball[] hammers;
        public Cage refillCage, swordCage;
        [Tooltip("철창 밖에 놓인 팀 회복. 지나온 순서대로")] public BoxCollider2D[] refills;
        public BoxCollider2D exit;
        [Tooltip("카메라가 벗어나지 않을 던전의 범위")] public Rect view;
    }
}
