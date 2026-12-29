using System;
using UnityEngine;
using UnityEngine.UI;
using static JumpJumpJumpJump.ChapterC.C2BowLayout;

namespace JumpJumpJumpJump.ChapterC
{
    // 호스트가 보낸 상태를 읽어 수레와 광산, 과녁과 카메라를 그립니다. 판정은 하지 않습니다.
    [RequireComponent(typeof(C2BowLayout))]
    public sealed class C2BowView : MonoBehaviour
    {
        [Header("월드")]
        public Camera stageCamera;
        public Sprite[] chickRun;
        public Sprite chickJump;
        [Tooltip("위에서 떨어져 병아리가 들고 다니는 활")] public SpriteRenderer bow;
        [Tooltip("과녁을 맞히면 이어진 위협으로 날아가는 화살")] public SpriteRenderer arrow;

        [Header("화면")]
        public Text banner;

        private const float CameraSize = 7.375f, BowDrop = .35f, BowCaught = 1.05f, ArrowFlight = .22f, Tick = .02f;

        private C2BowLayout layout;
        private C2BowRun.Course course;
        private SpriteRenderer chick;
        private Sprite idle, stone, scrap;
        private float depth;
        private Vector2[] tileCenters;
        private int[] tileKeys, tileGaps;
        private readonly bool[] missing = new bool[32768];

        private (Vector3 at, Quaternion turn)[] waiting;

        private int shownAttempt = -1, shownDebris;
        private float x, y, angle, look, front, cameraX, clock;

        internal void Bind(C2BowRun.Course map, SpriteRenderer actor)
        {
            layout = GetComponent<C2BowLayout>();
            course = map;
            chick = actor;
            idle = actor.sprite;
            stone = layout.debris[0].sprite;
            scrap = layout.debris[^1].sprite;
            depth = stageCamera.transform.position.z;
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Noto Sans CJK KR", "Arial" }, 34);
            if (font) banner.font = font;

            waiting = Array.ConvertAll(layout.traps, t => (t.art.transform.position, t.art.transform.rotation));
            tileCenters = Array.ConvertAll(layout.railTiles, layout.Draft);
            tileKeys = new int[tileCenters.Length];
            tileGaps = new int[tileCenters.Length];
            for (int i = 0; i < tileKeys.Length; i++)
            {
                int track = Array.FindIndex(layout.tracks, t => t.root == layout.railTiles[i].parent);
                double middle = tileCenters[i].x;
                tileKeys[i] = C2BowRun.Tile(track, middle);
                for (int j = 0; j < map.Traps.Length; j++)
                    if (map.Traps[j].Track == track && middle > map.Traps[j].Left && middle < map.Traps[j].Right)
                        tileGaps[i] |= 1 << j;
            }
        }

        private static void Visible(GameObject target, bool on)
        {
            if (target.activeSelf != on) target.SetActive(on);
        }

        internal void Present(in C2BowFrame f, bool playing)
        {
            bool ready = f.attempt > 0, snap = f.attempt != shownAttempt || !playing;
            shownAttempt = f.attempt;
            float dt = playing ? Time.unscaledDeltaTime : 0, follow = snap ? 1 : 1 - Mathf.Exp(-35 * dt);
            x = Mathf.Lerp(x, ready ? f.x : (float)course.StartX, follow);
            y = Mathf.Lerp(y, ready ? f.y : (float)course.Route(course.StartX), follow);
            cameraX = Mathf.Lerp(cameraX, ready ? f.cameraX : (float)course.StartX, follow);
            front = Mathf.Lerp(front, f.front, follow);
            clock = snap || Mathf.Abs(clock - f.tick) > 12 ? f.tick : clock + dt / Tick + (f.tick - clock) * Mathf.Min(1, dt * 4);
            float tilt = f.grounded ? f.angle : Mathf.Clamp(f.angle, -16, 16);
            angle = snap ? tilt : Mathf.LerpAngle(angle, tilt, 1 - Mathf.Exp(-17 * dt));

            PlaceCamera(dt, snap);
            DrawCart(f);
            DrawBow(f);
            DrawTargets(f);
            DrawTrack(f);
            DrawHazards(f);
            DrawDebris(f);
        }

        // 수레를 화면 왼쪽에 두고, 앞 레일의 높낮이에 맞춰 조금 위아래를 봅니다.
        private void PlaceCamera(float dt, bool snap)
        {
            stageCamera.orthographicSize = CameraSize;
            float height = CameraSize * 2 / Unit, width = height * stageCamera.aspect;
            float ahead = Mathf.Clamp((float)(course.Route(x + 155) - course.Route(x)) * .32f, -42, 42);
            look = snap ? ahead : Mathf.Lerp(look, ahead, 1 - Mathf.Exp(-19 * dt));
            Vector3 at = layout.World(Mathf.Min(cameraX + width * .09f, (float)course.Finish + 170 - width / 2), y - height * .04f + look);
            at.z = depth;
            stageCamera.transform.position = at;
        }

        private void DrawCart(in C2BowFrame f)
        {
            Quaternion tilt = Quaternion.Euler(0, 0, angle);
            layout.minecart.SetPositionAndRotation(layout.World(x, y), tilt);
            ChickAnimation.ShowSynced(chick, false, false, f.tick, idle, chickRun, chickJump);
            chick.flipX = false;
            chick.transform.rotation = tilt;
            chick.transform.position = layout.minecart.position + tilt * Vector3.up * (40 * Unit)
                - chick.transform.TransformVector(chick.sprite.bounds.center);
            chick.color = Color.white;
        }

        private void DrawBow(in C2BowFrame f)
        {
            float t = clock * Tick, fall = Mathf.InverseLerp(BowDrop, BowCaught, t);
            Quaternion tilt = Quaternion.Euler(0, 0, angle);
            Vector3 hand = layout.minecart.position + tilt * new Vector3(20 * Unit, 42 * Unit, 0);
            bow.enabled = f.attempt > 0 && t >= BowDrop;
            bow.transform.SetPositionAndRotation(hand + Vector3.up * ((1 - fall * fall) * 7), tilt);
            banner.text = t >= BowCaught && t < BowCaught + 1.5f ? "활을 얻었다!" : "";

            arrow.enabled = false;
            if (f.hitIndex < 0) return;
            var target = layout.targets[f.hitIndex];
            float flown = (clock - f.hitTick) * Tick / ArrowFlight;
            Vector3 goal = target.block >= 0 ? layout.blocks[target.block].anchor.position + Vector3.up * (22 * Unit)
                : layout.traps[target.trap].art.transform.position;
            if (flown < 0 || flown >= 1) return;
            arrow.enabled = true;
            Vector3 way = goal - target.body.position;
            arrow.transform.SetPositionAndRotation(target.body.position + way * flown,
                Quaternion.Euler(0, 0, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg));
        }

        private void DrawTargets(in C2BowFrame f)
        {
            for (int i = 0; i < layout.targets.Length; i++)
            {
                var target = layout.targets[i];
                bool hit = (f.hits >> i & 1) != 0, flying = i == f.hitIndex && (clock - f.hitTick) * Tick < ArrowFlight;
                // 이어진 위협이 이미 떨어졌으면 맞힐 것이 없습니다.
                bool useless = target.trap >= 0 && (f.broken >> target.trap & 1) != 0;
                Visible(target.body.gameObject, !hit && !useless);
                Visible(target.link, !hit && !useless);
                if (target.block >= 0) Visible(layout.blocks[target.block].anchor.gameObject, !hit || flying);
            }
            for (int i = 0; i < layout.refills.Length; i++) layout.refills[i].enabled = (f.refills >> i & 1) == 0;
        }

        private void DrawTrack(in C2BowFrame f)
        {
            layout.lava.position = layout.World(x, f.attempt > 0 ? f.lava : course.LavaBase);
            Visible(layout.front.gameObject, f.pursued);
            if (f.pursued) layout.front.position = layout.World(front, course.Ceiling(front));
            foreach (ushort key in f.missing) missing[key] = true;
            for (int i = 0; i < tileKeys.Length; i++)
            {
                bool gone = missing[tileKeys[i]] || (tileGaps[i] & f.broken) != 0
                    || f.pursued && tileCenters[i].x < cameraX - C2BowRun.Behind - 200;
                Visible(layout.railTiles[i].gameObject, !gone);
            }
            foreach (ushort key in f.missing) missing[key] = false;
            foreach (Transform roof in layout.ceilingTiles)
                Visible(roof.gameObject, !f.pursued || roof.localPosition.x > front - 10);
        }

        private bool Shot(int hits, int trap)
        {
            for (int i = 0; i < layout.targets.Length; i++)
                if (layout.targets[i].trap == trap && (hits >> i & 1) != 0) return true;
            return false;
        }

        private void DrawHazards(in C2BowFrame f)
        {
            for (int i = 0; i < layout.traps.Length; i++)
            {
                var trap = layout.traps[i];
                // 돌과 수레는 움직이기 전에도 제자리에 보입니다.
                trap.art.enabled = trap.kind != Danger.Fire && (f.spawned >> i & 1) == 0 && !Shot(f.hits, i);
                if (trap.art.enabled) trap.art.transform.SetPositionAndRotation(waiting[i].at, waiting[i].turn);
                trap.warning.enabled = trap.kind != Danger.FallingRock && (f.triggered >> i & 1) != 0 && (f.spawned >> i & 1) == 0;
            }
            foreach (Vector4 h in f.hazards)
            {
                var trap = layout.traps[(int)h.z];
                Quaternion turn = Quaternion.Euler(0, 0, h.w);
                trap.art.enabled = true;
                trap.art.transform.position = layout.World(h.x, h.y)
                    + turn * Vector3.up * (trap.kind == Danger.Cart ? 17 * Unit : 0);
                trap.art.transform.localRotation = turn;
            }
        }

        private void DrawDebris(in C2BowFrame f)
        {
            int count = 0;
            foreach (Vector3 d in f.debris)
            {
                var piece = layout.debris[count++];
                piece.enabled = true;
                piece.sprite = d.z > 0 ? stone : scrap;
                float wide = Mathf.Abs(d.z) * 2, high = d.z > 0 ? wide : 10;
                Vector2 size = piece.sprite.bounds.size;
                piece.transform.position = layout.World(d.x, d.y);
                piece.transform.localRotation = Quaternion.Euler(0, 0, d.x + d.y * .16f);
                piece.transform.localScale = new Vector3(wide / size.x, high / size.y, 1);
            }
            for (int i = count; i < shownDebris; i++) layout.debris[i].enabled = false;
            shownDebris = count;
        }
    }
}
