using System;
using UnityEngine;
using static JumpJumpJumpJump.ChapterC.C4EscapeLayout;
using static JumpJumpJumpJump.ChapterC.C4EscapeRun;
using static JumpJumpJumpJump.ChapterC.C4EscapeStageController;

namespace JumpJumpJumpJump.ChapterC
{
    [RequireComponent(typeof(C4EscapeLayout))]
    public sealed class C4EscapeView : MonoBehaviour
    {
        private C4EscapeLayout layout;
        private Course course;
        private SpriteRenderer chick;
        private Sprite idle, stone, scrap;
        private Vector2[] tilePositions;
        private int[] keys;
        private int[] gaps;
        private readonly bool[] hidden = new bool[32768];
        private int lastTick, oldCount;
        private float x, y, angle, look, front, cameraX, boarding;
        private bool riding, first = true;
        private float cameraDepth;
        private Vector3[] restPositions;

        internal void Bind(Course map, SpriteRenderer actor)
        {
            layout = GetComponent<C4EscapeLayout>();
            course = map; chick = actor; idle = actor.sprite;
            stone = layout.debris[0].sprite; scrap = layout.debris[^1].sprite;
            cameraDepth = layout.stageCamera.transform.position.z;
            restPositions = Array.ConvertAll(layout.railTiles, t => t.localPosition);
            tilePositions = Array.ConvertAll(layout.railTiles, t => layout.Draft(t));
            keys = new int[tilePositions.Length]; gaps = new int[tilePositions.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                int track = Array.FindIndex(layout.tracks, r => r.root == layout.railTiles[i].parent);
                double mid = layout.transform.InverseTransformPoint(layout.railTiles[i].position).x;
                keys[i] = Tile(track, mid);
                for (int j = 0; j < map.Traps.Length; j++)
                {
                    Trap t = map.Traps[j];
                    if (t.Track == track && mid > t.Left && mid < t.Right) gaps[i] |= 1 << j;
                }
            }
            Present(default, false);
        }

        private static void Visible(GameObject obj, bool on)
        {
            if (obj.activeSelf != on) obj.SetActive(on);
        }

        private Vector3 World(double px, double py) => layout.World(px, py);

        internal void Present(Frame f, bool playing, int players = 4)
        {
            bool ready = f.Tick > 0;
            float dt = playing ? Time.unscaledDeltaTime : 0;
            bool snap = first || f.Tick < lastTick || !ready || !playing;
            float alpha = snap ? 1 : 1 - Mathf.Exp(-35 * dt);
            float px = ready ? f.X : course.Start.x, py = ready ? f.Y : course.Start.y;
            if (snap) boarding = 0;
            else if (riding != f.Riding)
            {
                snap = true;
                boarding = f.Riding ? 1 : 0;
            }
            x = snap ? px : Mathf.Lerp(x, px, alpha);
            y = snap ? py : Mathf.Lerp(y, py, alpha);
            front = snap || !riding ? f.Front : Mathf.Lerp(front, f.Front, alpha);
            cameraX = snap ? f.CameraX : Mathf.Lerp(cameraX, f.CameraX, alpha);
            float target = f.Grounded ? f.Angle : Mathf.Clamp(f.Angle, -16, 16);
            angle = snap ? target : Mathf.LerpAngle(angle, target, 1 - Mathf.Exp(-17 * dt));
            if (!ready) angle = 0;
            riding = f.Riding;
            PositionCamera(f, dt, snap);
            DrawActor(f, ready);
            DrawWorld(f, ready, players);
            ShowTraps(f);
            DrawRubble(f);
            lastTick = f.Tick;
            first = false;
        }

        private void PositionCamera(Frame f, float dt, bool snap)
        {
            Camera cam = layout.stageCamera;
            // Match the C2 chase camera at every grade.
            cam.orthographicSize = 7.375f;
            float height = cam.orthographicSize * 2 / Unit;
            float width = height * cam.aspect;
            float focus, center;
            if (!riding)
            {
                focus = (float)(course.West + course.East) / 2;
                float top = (float)course.RoofY - 35;
                center = Mathf.Clamp(y - height * .66f, top, Mathf.Max(top, (float)course.Start.y + 88 - height)) + height / 2;
                look = -28;
            }
            else
            {
                float ahead = (float)(course.Route(x + 155) - course.Route(x));
                float target = Mathf.Clamp(ahead * .32f, -42, 42);
                look = snap ? target : Mathf.Lerp(look, target, 1 - Mathf.Exp(-19 * dt));
                center = y - height * .04f + look;
                focus = Mathf.Min(cameraX + width * .09f, (float)course.Finish + 170 - width / 2);
            }
            Vector3 dest = World(focus, center);
            // Blend from the shaft framing into the forward chase without changing the zoom.
            if (boarding > 0)
            {
                boarding = Mathf.Max(0, boarding - dt / .45f);
                float blend = Mathf.SmoothStep(0, 1, boarding);
                dest = Vector3.Lerp(dest, World((float)(course.West + course.East) * .5f,
                    (float)course.RoofY - 35 + height / 2), blend);
            }
            // Both blend endpoints lie on the track plane. Preserve the camera depth through boarding.
            dest.z = cameraDepth;
            cam.transform.position = dest;
        }

        private void DrawActor(Frame f, bool ready)
        {
            var cart = layout.minecart;
            var tilt = Quaternion.Euler(0, 0, angle);
            cart.position = riding ? World(x, y) : World(course.Rails[0].Left, course.Rails[0].Height(course.Rails[0].Left));
            cart.localRotation = tilt;
            chick.flipX = ready && !riding && f.Left;
            chick.sprite = !ready || riding ? idle : f.Grounded ? layout.running[f.Tick / 6 % layout.running.Length] : layout.jumping;
            Vector3 feet = riding ? cart.position + tilt * Vector3.up * (25 * Unit) : World(x, y);
            chick.transform.position = feet + tilt * Vector3.up * (15 * Unit) - chick.transform.TransformVector(chick.sprite.bounds.center);
            chick.transform.rotation = tilt;
            chick.color = ready && f.Tick - f.Bump < 15 ? new Color(1, .47f, .28f) : Color.white;
        }

        private void DrawWorld(Frame f, bool ready, int players)
        {
            layout.shaftLava.position = World((course.West + course.East) / 2, ready ? f.ShaftLava : course.Start.y + 135);
            layout.lava.position = World(Math.Max(course.East + 1100, x), ready ? f.Lava : course.LavaBase);
            Visible(layout.crest.gameObject, f.Pursued);
            if (f.Pursued) layout.crest.position = World(front, course.Ceiling(front));
            for (int i = 0; i < layout.pickups.Length; i++)
            {
                var art = layout.pickups[i].art;
                art.enabled = (f.Collected & (1 << i)) == 0;
                if (!art.enabled || players is < 2 or > 4) continue;
                int slot = course.Refills[i].Recipient(players);
                if (slot >= 0 && art.sprite != layout.personalRecoverySprites[slot])
                    art.sprite = layout.personalRecoverySprites[slot];
            }
            foreach (ushort key in f.Missing) hidden[key] = true;
            for (int i = 0; i < keys.Length; i++)
            {
                Vector2 center = tilePositions[i];
                bool broken = hidden[keys[i]] || (gaps[i] & f.Broken) != 0;
                bool show = !broken && (!f.Pursued || center.x > cameraX - Behind - 200);
                var tile = layout.railTiles[i];
                Visible(tile.gameObject, show);
                if (!show || gaps[i] == 0) continue;
                bool shaking = (gaps[i] & f.Triggered & ~f.Spawned) != 0;
                float shake = shaking ? Mathf.Sin(f.Tick * 1.7f + center.x) * 5 : 0;
                tile.localPosition = restPositions[i] + Vector3.up * shake;
            }
            foreach (ushort key in f.Missing) hidden[key] = false;
            foreach (var roof in layout.ceilingTiles)
                Visible(roof.gameObject, !f.Pursued || roof.localPosition.x > front - 10);
        }

        private void ShowTraps(Frame f)
        {
            for (int i = 0; i < layout.traps.Length; i++)
            {
                var link = layout.traps[i];
                link.art.enabled = false;
                bool warn = (f.Triggered & (1 << i)) != 0 && (f.Spawned & (1 << i)) == 0;
                if (link.kind is Danger.Impact or Danger.Shake) warn = false;
                link.warning.enabled = warn;
                if (!warn) continue;
                var t = course.Traps[i];
                double x0 = t.Kind == Danger.Wave ? x - t.Offset : t.X;
                link.warning.transform.position = World(x0, course.Route(x0, t.Track) - 86);
            }
            foreach (Vector4 o in f.Objects)
            {
                int i = Mathf.Abs((int)o.z) - 1;
                var trap = layout.traps[i];
                bool fire = o.z < 0;
                SpriteRenderer art = fire && trap.kind == Danger.Ember ? trap.warning : trap.art;
                art.enabled = true;
                double top = fire ? 0 : trap.kind == Danger.Wave ? 26.5 : trap.kind == Danger.Cart ? 17 : 0;
                float rotation = o.w * Mathf.Rad2Deg;
                if (trap.kind == Danger.Cart || trap.kind == Danger.Wave)
                {
                    // The host follows the current rail, including a cart crossing onto the previous one.
                    art.transform.position = World(o.x, o.y) + Quaternion.Euler(0, 0, rotation) * Vector3.up * (float)(top * Unit);
                }
                else art.transform.position = World(o.x, o.y);
                art.transform.localRotation = Quaternion.Euler(0, 0, rotation);
            }
        }

        private void DrawRubble(Frame f)
        {
            int count = 0;
            foreach (Vector3 d in f.Falling)
            {
                var r = layout.debris[count++];
                r.enabled = true;
                r.sprite = d.z > 0 ? stone : scrap;
                float w = Mathf.Abs(d.z) * 2, h = d.z > 0 ? w : 10;
                r.transform.position = World(d.x, d.y);
                r.transform.localRotation = Quaternion.Euler(0, 0, d.x + d.y * .16f);
                r.transform.localScale = new Vector3(w / r.sprite.bounds.size.x, h / r.sprite.bounds.size.y, 1);
            }
            for (int i = count; i < oldCount; i++) layout.debris[i].enabled = false;
            oldCount = count;
        }
    }
}
