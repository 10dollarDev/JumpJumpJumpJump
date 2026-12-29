using System;
using UnityEngine;
using UnityEngine.UI;
using static JumpJumpJumpJump.ChapterC.C3StaffLayout;

namespace JumpJumpJumpJump.ChapterC
{
    // 호스트가 보낸 상태를 읽어 병아리와 늑대, 발판과 봉인을 그립니다. 판정은 하지 않습니다.
    [RequireComponent(typeof(C3StaffLayout))]
    public sealed class C3StaffView : MonoBehaviour
    {
        [Header("월드")]
        public Camera stageCamera;
        public Sprite[] chickRun, fireWolf, iceWolf;
        public Sprite chickJump, flame, crystal;
        [Tooltip("병아리가 두른 속성")] public SpriteRenderer ring, heldMark;
        [Tooltip("얻은 뒤 병아리가 들고 다니는 지팡이")] public SpriteRenderer heldStaff;

        [Header("화면")]
        public Text banner;

        private const float Tick = .02f, WolfHeight = .69f, BannerSeconds = 1.6f, Radius = .3575f;
        private static readonly Color Fire = new(1f, .48f, .24f), Ice = new(.47f, .83f, 1f);

        private C3StaffLayout layout;
        private C3StaffRun.Course course;
        private SpriteRenderer chick;
        private Sprite idle;
        private Vector3[] wallHomes;
        private Color[] wolfColors, padGlows;
        private Vector2[] wolfAt;
        private StageCameraFollow.Tracking tracking;
        private Transform body;
        private int shownAttempt = -1;
        private float bannerUntil;
        private bool hadStaff;

        internal void Bind(C3StaffRun.Course map, SpriteRenderer actor)
        {
            layout = GetComponent<C3StaffLayout>();
            course = map;
            chick = actor;
            idle = actor.sprite;
            wallHomes = Array.ConvertAll(layout.walls, w => w.art.localPosition);
            wolfColors = Array.ConvertAll(layout.wolves, w => w.art.color);
            wolfAt = Array.ConvertAll(map.Wolves, w => w.Position);
            padGlows = Array.ConvertAll(layout.pads, p => p.glow.color);
            body = actor.transform.parent;
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Noto Sans CJK KR", "Arial" }, 34);
            if (font) banner.font = font;
        }

        private static void Visible(GameObject target, bool on)
        {
            if (target.activeSelf != on) target.SetActive(on);
        }

        private static bool Bit(int flags, int index) => (flags >> index & 1) != 0;

        internal void Present(in C3StaffFrame f, bool playing)
        {
            bool ready = f.attempt > 0, snap = f.attempt != shownAttempt || !playing;
            if (f.attempt != shownAttempt)
            {
                tracking.Reset();
                hadStaff = false;
                bannerUntil = 0;
            }
            shownAttempt = f.attempt;
            float follow = snap ? 1 : 1 - Mathf.Exp(-35 * Time.deltaTime);

            DrawChick(f, ready);
            for (int i = 0; i < layout.wolves.Length; i++) DrawWolf(f, i, ready, follow);
            DrawFloors(f);
            DrawPads(f);
            DrawWalls(f, snap);
            DrawStaff(f);
            tracking.Follow(stageCamera, tracking.Focus(Feet, f.left), 12);
        }

        private Vector3 Feet => body.position + Vector3.down * Radius;

        // 한 틱에 갈 수 없는 거리는 이어 그리지 않고 바로 옮깁니다.
        private static Vector2 Glide(Vector2 from, Vector2 to, float follow)
            => (to - from).sqrMagnitude > 90 * 90 ? to : Vector2.Lerp(from, to, follow);

        private void DrawChick(in C3StaffFrame f, bool ready)
        {
            Vector3 feet = Feet;
            ChickAnimation.ShowSynced(chick, ready, f.airborne, f.tick, idle, chickRun, chickJump);
            chick.flipX = f.left;
            bool dressed = f.held != Element.None;
            ring.enabled = heldMark.enabled = dressed;
            if (dressed)
            {
                Color tint = f.held == Element.Fire ? Fire : Ice;
                tint.a = .8f + .2f * Mathf.Sin(Time.time * 7);
                ring.color = tint;
                ring.transform.position = feet + Vector3.up * .42f;
                ring.transform.localRotation = Quaternion.Euler(0, 0, Time.time * 70);
                heldMark.sprite = f.held == Element.Fire ? flame : crystal;
                heldMark.transform.position = feet + Vector3.up * 1.2f;
            }
            float side = f.left ? -1 : 1;
            heldStaff.enabled = f.staff;
            heldStaff.transform.SetPositionAndRotation(feet + new Vector3(.4f * side, .52f, 0), Quaternion.Euler(0, 0, -16 * side));
        }

        private void DrawWolf(in C3StaffFrame f, int i, bool ready, float follow)
        {
            var link = layout.wolves[i];
            wolfAt[i] = Glide(wolfAt[i], ready ? f.wolves[i] : course.Wolves[i].Position, follow);
            bool asleep = !ready || Bit(f.asleep, i), stunned = Bit(f.stunned, i), gone = wolfAt[i].y > course.Floors[link.floor].Y + 700;
            link.spawn.position = layout.World(wolfAt[i].x, wolfAt[i].y);
            Visible(link.spawn.gameObject, !gone);
            Sprite[] frames = link.element == Element.Fire ? fireWolf : iceWolf;
            link.art.sprite = frames[asleep || stunned ? 0 : f.tick / 7 % frames.Length];
            link.art.flipX = ready ? Bit(f.facing, i) : link.direction < 0;
            // 기절한 늑대는 뒤집혀 흐려지고, 깨어나기 직전까지 별이 돕니다.
            link.art.flipY = stunned;
            Color tint = wolfColors[i];
            if (stunned) tint.a = .55f;
            link.art.color = tint;
            float scale = WolfHeight / link.art.sprite.bounds.size.y;
            link.art.transform.localScale = new Vector3(scale, scale, 1);
            Vector3 feet = link.spawn.position;
            feet.y -= (stunned ? -link.art.sprite.bounds.max.y : link.art.sprite.bounds.min.y) * scale;
            link.art.transform.position = feet;
            link.mark.enabled = !stunned;
            link.stars.gameObject.SetActive(stunned);
            if (stunned) link.stars.localRotation = Quaternion.Euler(0, 0, Time.time * 200);
        }

        private void DrawFloors(in C3StaffFrame f)
        {
            for (int i = 0; i < layout.floors.Length; i++)
            {
                var link = layout.floors[i];
                if (link.bridge)
                {
                    Visible(link.bridgeArt, Bit(f.bridges, i));
                    Visible(link.bridgeSpikes, !Bit(f.bridges, i));
                }
                if (link.collapse)
                {
                    Visible(link.collapseArt, !Bit(f.broken, i));
                    // 금이 간 바닥은 조금씩 떨립니다.
                    link.collapseArt.transform.localPosition = Bit(f.armed, i) ? new Vector3(Mathf.Sin(Time.time * 45) * .02f, -.03f, 0) : Vector3.zero;
                }
            }
        }

        private void DrawPads(in C3StaffFrame f)
        {
            for (int i = 0; i < layout.pads.Length; i++)
            {
                Color glow = padGlows[i];
                glow.a *= Bit(f.restingPads, i) ? .2f : .8f + .2f * Mathf.Sin(Time.time * 3 + i);
                layout.pads[i].glow.color = glow;
            }
        }

        // 문은 천장으로 올라가고, 속성 봉인은 사라집니다. 한쪽 벽은 항상 보입니다.
        private void DrawWalls(in C3StaffFrame f, bool snap)
        {
            for (int i = 0; i < layout.walls.Length; i++)
            {
                var wall = layout.walls[i];
                bool open = Bit(f.opened, i);
                if (wall.kind == WallKind.Element) Visible(wall.art.gameObject, !open);
                else if (wall.kind != WallKind.OneWay)
                {
                    Vector3 goal = wallHomes[i] + (open ? Vector3.up * 1.75f : Vector3.zero);
                    wall.art.localPosition = snap ? goal : Vector3.MoveTowards(wall.art.localPosition, goal, Time.deltaTime * 7);
                }
            }
        }

        private void DrawStaff(in C3StaffFrame f)
        {
            if (f.staff && !hadStaff) bannerUntil = Time.time + BannerSeconds;
            hadStaff = f.staff;
            Visible(layout.staffArt.gameObject, !f.staff);
            banner.text = Time.time < bannerUntil ? "지팡이를 얻었다!" : "";
        }
    }
}
