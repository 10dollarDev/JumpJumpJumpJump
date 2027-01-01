using UnityEngine;
using UnityEngine.UI;
using static JumpJumpJumpJump.ChapterD.D1TowerStage;

namespace JumpJumpJumpJump.ChapterD
{
    // One canvas mesh. Coordinates are measured from the upper left at 1280 x 720.
    [RequireComponent(typeof(CanvasRenderer))]
    public class D1TowerArt : Graphic
    {
        protected VertexHelper mesh;
        protected float scale;
        protected Vector2 origin;
        protected const int Ink = 0x53352b, Gold = 0xffcb42, Ivory = 0xfff8df;
        private const float RoofY = 506, FloorH = 80, CraneOffset = 66, HangY = 184 + CraneOffset;
        private static readonly int[] SkyTop = { 0x64caff, 0x55b7f7, 0x709ae8, 0x59468b, 0x090e32 };
        private static readonly int[] SkyBottom = { 0xfff6cf, 0xc8f5ff, 0xffe8ca, 0xffa889, 0x364597 };

        private static Color32 Tint(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        private void Vertex(float x, float y, Color32 color32) =>
            mesh.AddVert(new Vector3(origin.x + x * scale, origin.y - y * scale), color32, Vector2.zero);

        private void RectFill(float x, float y, float w, float h, Color32 top, Color32 bottom)
        {
            int i = mesh.currentVertCount;
            Vertex(x, y, top); Vertex(x + w, y, top);
            Vertex(x + w, y + h, bottom); Vertex(x, y + h, bottom);
            mesh.AddTriangle(i, i + 1, i + 2);
            mesh.AddTriangle(i, i + 2, i + 3);
        }

        protected void Box(float x, float y, float w, float h, int rgb, float edge = 0)
        {
            if (w <= 0 || h <= 0) return;
            if (edge > 0) Box(x - edge, y - edge, w + 2 * edge, h + 2 * edge, Ink);
            RectFill(x, y, w, h, Tint(rgb), Tint(rgb));
        }

        protected void Circle(float x, float y, float r, int rgb, float border = 0)
        {
            if (border > 0) Circle(x, y, r + border, Ink);
            int i = mesh.currentVertCount;
            int sides = r > 100 ? 96 : r > 6 ? 24 : 10;
            var c = Tint(rgb);
            Vertex(x, y, c);
            for (int j = 0; j < sides; j++)
            {
                float a = j * (2 * Mathf.PI / sides);
                Vertex(x + Mathf.Cos(a) * r, y + Mathf.Sin(a) * r, c);
                mesh.AddTriangle(i, i + 1 + j, i + 1 + (j + 1) % sides);
            }
        }

        private void Cable(float x, float end)
        {
            int i = mesh.currentVertCount;
            var c = Tint(Ink);
            Vertex(x - 2, 104, c); Vertex(x + 2, 104, c);
            Vertex(end + 2, HangY - CraneOffset, c); Vertex(end - 2, HangY - CraneOffset, c);
            mesh.AddTriangle(i, i + 1, i + 2);
            mesh.AddTriangle(i, i + 2, i + 3);
        }

        private static Color32 Blend(int[] colors, float p)
        {
            int i = Mathf.Min(3, (int)(p * 4));
            return Color32.Lerp(Tint(colors[i]), Tint(colors[i + 1]), p * 4 - i);
        }

        private void Skyline(float p, float time)
        {
            // Distant towers descend more slowly than the road and the foreground trees.
            for (int layer = 0; layer < 2; layer++)
            {
                float bottom = 710 + p * (670 + layer * 430);
                for (int i = 0; i < 18; i++)
                {
                    float x = i * 84 - 80 - 29 * layer;
                    float y = bottom - 185 - (i * 137 + 87 * layer) % 246;
                    if (y > 765) continue;
                    int wall = layer == 0 ? 0xaed8ed : i % 2 == 0 ? 0x99cccd : 0xffdfb6;
                    Box(x + 16, y - 16, 44, 16, wall);
                    if (i % 3 == 0) Box(x + 36, y - 42, 4, 32, wall);
                    Box(x, y, 76, bottom - y, wall);
                    Box(x + 62, y, 14, bottom - y, layer == 0 ? 0xa4cde2 : 0x8cbac8);
                    for (float v = y + 12; v < Mathf.Min(720, bottom - 12); v += 26)
                        for (int u = 0; u < 3; u++)
                            Box(x + 7 + u * 18, v, 12, 15, layer == 0 ? 0x95c4db : 0x80afbf);
                }
            }

            float ground = RoofY + FloorH + p * 1700;
            if (ground > 850) return;
            for (int j = 0; j < 16; j++)
            {
                float x = 25 + j * 88, y = ground - 65 - j % 3 * 12;
                Box(x - 6, y, 12, 100, 0x996049);
                Circle(x, y, 45, j % 2 == 0 ? 0x79bf80 : 0x96d574, 3);
                Circle(x - 12, y - 15, 19, 0xbce988);
            }
            Box(-2000, ground, 5280, 150, 0x73859b);
            Box(-2000, ground, 5280, 22, 0xa8df71, 3);
            Box(-2000, ground + 24, 5280, 9, 0xffe7c2);
            for (int i = 0; i < 16; i++) Box(i * 96, ground + 81, 52, 5, Ivory);
            float car = time * 110 % 1450 - 120;
            Box(car + 18, ground + 41, 49, 18, 0xff906d, 2);
            Box(car + 24, ground + 45, 36, 14, 0xc0eff8);
            Box(car, ground + 56, 91, 20, 0xff906d, 2);
            Circle(car + 19, ground + 76, 9, Ink);
            Circle(car + 71, ground + 76, 9, Ink);
        }

        private void Flight(float p, float time)
        {
            float y = 330 + (p - .49f) * 2900;
            if (y > -70 && y < 785)
            {
                float x = 100 + Mathf.Clamp01((p - .36f) / .26f) * 188 + 19 * Mathf.Sin(time * .8f);
                Box(x - 158, y, 132, 4, 0xe2f5ff);
                Box(x - 112, y + 8, 81, 3, 0xd3f0ff);
                Box(x - 44, y - 29, 12, 29, 0xec947d);
                Circle(x + 44, y, 11, Ivory);
                Box(x - 45, y - 11, 89, 22, Ivory);
                for (int j = 0; j < 5; j++) Circle(x + 12 + j * 7, y - 3, 2, 0x73a7bc);
                for (int j = 0; j < 6; j++)
                    Box(x - j * 5, y + 3 + j * 5, 22 - j * 2, 6, 0xb9dce8);
            }
            y = 160 + (p - .82f) * 2100 + Mathf.Sin(time) * 7;
            if (y < -60 || y > 785) return;
            float sx = 148 + 62 * Mathf.Sin(time * .36f);
            Box(sx - 68, y - 2, 136, 4, 0xbab6e0);
            for (int d = -1; d <= 1; d += 2)
                for (int i = 0; i < 4; i++)
                    Box(sx + d * (29 + 12 * i) - 5, y - 11, 10, 22, 0x565eaa, 1);
            Box(sx - 16, y - 14, 32, 28, 0xffbf74, 2);
            Box(sx - 8, y - 24, 16, 10, 0xdce9fe);
            Circle(sx, y - 26, 5, Ivory);
            Circle(sx, y, 8, 0x7985bc);
        }

        protected void Background(float p, float time)
        {
            Color32 top = Blend(SkyTop, p), bottom = Blend(SkyBottom, p);
            float margin = scale > 0 ? (rectTransform.rect.height / scale - 736) * .5f : 0;
            if (margin > 0)
            {
                RectFill(-2000, -8-margin, 5280, margin, top, top);
                RectFill(-2000, 728, 5280, margin, bottom, bottom);
            }
            RectFill(-2000, -8, 5280, 736, top, bottom);
            if (p < .5f) Circle(170, 211 + p * 1200, 52, 0xfff2a7);
            if (p > .52f && p < .9f)
            {
                float sunset = 325 + (p - .69f) * 3400;
                Circle(1090, sunset, 72, 0xffc88e);
                Circle(1090, sunset, 57, 0xffedae);
            }
            for (int i = 1; i < 140 && i < (p - .56f) * 330; i++)
            {
                float x = i * 457 % 1279, y = (i * i * 17 + 300 * p) % 720;
                Box(x, y, 3, 3, Ivory);
                if (i % 8 == 0) { Box(x - 5, y, 13, 3, Ivory); Box(x, y - 5, 3, 13, Ivory); }
            }
            if (p > .72f)
            {
                float y = 208 + (1 - p) * 2180;
                Circle(940, y, 59, 0xffb492);
                Box(857, y + 4, 166, 6, 0xffdfad);
                Circle(916, y - 21, 12, 0xffd3b4);
                float horizon = 1400 + 492 + (1 - p) * 1050;
                Circle(640, horizon, 1400, 0xb4f4ff);
                Circle(640, horizon, 1388, 0x469cf0);
                Circle(640, horizon, 1335, 0x3376cb);
                for (int j = 0; j < 12; j++)
                {
                    float cx = 120 + j * 91;
                    float cy = horizon - 1326 + (cx - 640) * (cx - 640) / 2500 + j % 3 * 21;
                    if (j % 4 != 1)
                    {
                        Circle(cx, cy, 18 + j % 4 * 7, 0x64c2ad);
                        Circle(cx + 31, cy + 12, 23, 0x64c2ad);
                        Circle(cx + 4, cy + 34, 26, 0x64c2ad);
                    }
                    Box(cx - 23, cy + 32, 35 + j % 5 * 13, 5, 0xb9e5f6);
                }
            }
            Flight(p, time);
            for (int i = 0; i < 13; i++)
            {
                float y = 320 - i * 94 + p * 1930;
                if (y < -80 || y > 800) continue;
                float x = (i * 461 + time * (6 + i % 3 * 4) + 410) % 1580 - 150;
                int cloud = p > .57f ? 0xffdfd1 : 0xfffaff;
                Circle(x, y, 34, cloud); Circle(x - 40, y + 9, 23, cloud);
                Circle(x + 38, y + 5, 27, cloud); Box(x - 65, y + 8, 132, 26, cloud);
            }
            Skyline(p, time);
        }

        private void Floor(Vector2 edges, float y)
        {
            float x = edges.x, w = edges.y - x;
            Box(x, y, w, FloorH, Ink);
            if (w < 9) return;
            Box(x + 3, y + 3, w - 6, FloorH - 6, Ivory);
            Box(x + 3, y + 3, w - 6, 6, 0x74dac1);
            Box(x + 3, y + 69, w - 6, 8, 0xeda952);
            if (w < 34) return;
            int panes = Mathf.Max(1, Mathf.RoundToInt((w - 18) / 54));
            float pitch = (w - 18) / panes;
            for (int j = 0; j < panes; j++)
            {
                float a = x + 12 + j * pitch;
                Box(a, y + 15, pitch - 6, 48, 0x80cadb, 2);
                RectFill(a, y + 15, pitch - 6, 48, Tint(0x6bbbd2), Tint(0xbcf6ea));
                Box(a, y + 51, pitch - 6, 2, 0x54899a);
                Box(a + 2, y + 17, (pitch - 6) * .2f, 32, 0xc6f4f7);
            }
        }

        private void Crane(Vector2 block, Phase phase, float t, float time, bool perfect)
        {
            float x = (block.x + block.y) / 2;
            Box(-2000, 67, 5280, 24, 0xef9636, 4);
            Box(-2000, 67, 5280, 12, Gold);
            for (int j = 0; j < 21; j++) Circle(18 + j * 62, 80, 3, Ink);
            if (phase == Phase.Moving)
                for (int d = -1; d <= 1; d += 2) Cable(x + d * 40, x + d * (block.y - block.x) * .36f);
            Box(x - 75, 7, 150, 103, Gold, 4);
            Box(x - 62, 18, 124, 73, 0xbce6ef, 3);
            bool missed = phase == Phase.Missed;
            bool nervous = block.y - block.x < 190;
            bool happy = phase == Phase.Rising && (perfect || !nervous);
            float jump = phase == Phase.Falling ? Mathf.Sin(Mathf.Clamp01(t / .34f) * Mathf.PI) * 13 : 0;
            float y = 69 - jump + Mathf.Sin(time * 3) * 1.4f;
            if (missed) y += 6 * Mathf.Clamp01(t * 5);
            if (happy) y -= 9 * Mathf.Abs(Mathf.Sin(t * 12));
            Circle(x - 9, y, 25, 0xffdf51, 3);
            for (int d = -1; d <= 1; d += 2)
            {
                float eye = x - 9 + d * 12;
                if (happy)
                {
                    Circle(eye, y, 4, Ink);
                    Circle(eye, y + 3, 4, 0xffdf51);
                    Circle(x - 9 + d * 26, y - 6, 7, 0xffdf51, 2);
                }
                else if (missed)
                {
                    for (int i = -3; i <= 3; i++)
                        Circle(eye + d * i, y - 1 - i, 1.8f, Ink);
                    Box(eye - 2, y + 3, 4, 12, 0x75caff);
                }
                else if (time % 3.6f > 3.46f) Box(eye - 4, y - 2, 8, 3, Ink);
                else Circle(eye, y - 1, nervous ? 4 : 3, Ink);
                Circle(x - 9 + d * 18, y + 6, 4, 0xff9e6d);
                Circle(x + d * 48, 107, 10, 0x996750, 3);
            }
            if (nervous && !happy && !missed)
            {
                float drop = y - 12 + time * 24 % 17;
                Circle(x + 14, drop, 4, 0x71ccff, 1);
                Circle(x + 14, drop - 1, 1.5f, Ivory);
            }
            if (missed || happy) Circle(x - 9, y + 7, 5, missed ? Ink : 0xee9235, 2);
            else Box(x - 15, y + 3, 12, 6, 0xee9235, 2);
            Box(x - 30, y - 30, 42, 14, Ivory, 3);
            Box(x - 37, y - 19, 56, 5, Ivory, 3);
            Box(x + 27, 74, 23, 14, 0xe9524b, 3);
        }

        protected void Badge(float x, float y, int color)
        {
            Circle(x - 94, y, 31, color, 5);
            Circle(x + 94, y, 31, color, 5);
            Box(x - 94, y - 36, 188, 72, Ink);
            Box(x - 94, y - 31, 188, 62, color);
        }

        protected void DrawCounter(Rect bounds, bool perfect)
        {
            // Match the scene's top-left and center TMP anchors in canvas units.
            origin = new Vector2(bounds.xMin, bounds.yMax);
            scale = 1;
            Badge(152, 49, Ivory);
            Box(50, 28, 34, 42, Gold, 3);
            for (int row = 0; row < 3; row++)
                Box(55, 33 + row * 12, 24, 7, 0x478692);
            Box(44, 70, 46, 5, Ink);
            if (perfect) Badge(bounds.width / 2, bounds.height / 2, Gold);
        }

        private void Impact(Vector2 edges, Vector2 cut, float roof, float t)
        {
            float compression = t < .24f ? Mathf.Sin(t * 29) * Mathf.Exp(-14 * t) * .24f : 0;
            int first = mesh.currentVertCount;
            Floor(edges, roof);
            TransformFloor(first, new Vector2((edges.x + edges.y) * .5f, roof + FloorH),
                0, 1 - compression);
            if (cut.y > cut.x)
            {
                float side = cut.x >= edges.y ? 1 : -1;
                float shift = side * (150 * t + 120 * t * t);
                float y = roof + 1500 * t * t;
                first = mesh.currentVertCount;
                Floor(cut + Vector2.one * shift, y);
                TransformFloor(first, new Vector2((cut.x + cut.y) * .5f + shift, y + FloorH / 2),
                    -side * 5.4f * t, 1);
            }
            float fade = 1 - Mathf.Clamp01(t / .36f);
            if (fade <= 0) return;
            for (int d = -1; d <= 1; d += 2)
            {
                float edge = d < 0 ? edges.x : edges.y;
                for (int i = 0; i < 7; i++)
                {
                    float x = edge + d * (5 + (104 + i * 34) * t);
                    float y = roof + FloorH - (65 + i % 4 * 47) * t + 270 * t * t;
                    Circle(x, y, (5 + i % 3 * 3) * fade, i % 2 == 0 ? Ivory : 0xffd698);
                }
            }
        }

        private void TransformFloor(int first, Vector2 pivot, float angle, float vertical)
        {
            Vector2 center = origin + new Vector2(pivot.x, -pivot.y) * scale;
            float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
            UIVertex vertex = default;
            for (int i = first; i < mesh.currentVertCount; i++)
            {
                mesh.PopulateUIVertex(ref vertex, i);
                float x = vertex.position.x - center.x;
                float y = (vertex.position.y - center.y) * vertical;
                vertex.position = new Vector3(center.x + x * c - y * s, center.y + x * s + y * c);
                mesh.SetUIVertex(vertex, i);
            }
        }

        private void Finale(D1TowerStage stage, float t)
        {
            Vector2 start = origin;
            float initial = scale;
            float zoom = Mathf.SmoothStep(0, 1, t / 1.2f);
            float height = (stage.Count + 1) * FloorH;
            float ratio = Mathf.Min(1, 476 / (height + 110));
            float roof = Mathf.Lerp(RoofY, 92 + 110 * ratio, zoom);
            scale *= Mathf.Lerp(1, ratio, zoom);
            origin.x += 640 * (initial - scale);
            origin.y -= roof * initial;
            for (int i = 0; i <= stage.Count; i++)
                Floor(stage.Floors[i], (stage.Count - i) * FloorH);
            Box(393, height, 494, 16, Gold, 4);
            Vector2 top = stage.Floors[stage.Count];
            float x = (top.x + top.y) * .5f;
            Box(x - 3, -105, 6, 105, Ink);
            Box(x, -105, 74, 44, Gold, 3);
            Circle(x + 36, -83, 12, Ivory, 2);
            origin = start;
            scale = initial;
            for (int j = 0; j < 96; j++)
                Box(j * 461 % 1280, (j * 277 + t * 135) % 720, 7, 12, j % 2 == 0 ? Gold : 0xff85b3);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            mesh = vh;
            var bounds = rectTransform.rect;
            scale = Mathf.Min(bounds.width / 1280, bounds.height / 720);
            origin = bounds.center + new Vector2(-640, 360) * scale;
            var stage = GetComponent<D1TowerStage>();
            bool preview = !stage || stage.Floors.Count == 0;
            float time = preview ? 0 : stage.AnimationTime;
            int count = preview ? 0 : stage.Count;
            float height = preview ? 0 : stage.Height;
            Phase phase = preview ? Phase.Moving : stage.State;
            float t = preview ? 0 : stage.Elapsed;
            Vector2 block = preview ? new Vector2(210, 680) : stage.Block;
            bool landing = phase == Phase.Rising;
            if (landing && t < .2f)
            {
                float decay = 1 - t / .2f;
                origin += new Vector2(1.6f * Mathf.Sin(110 * t), -4 * Mathf.Sin(87 * t)) * (scale * decay);
            }
            Background(preview ? 0 : stage.Progress, time);
            if (phase == Phase.Cleared)
            {
                Finale(stage, t);
                DrawCounter(bounds, false);
                return;
            }
            if (height < 3) Box(412, RoofY + height * FloorH + 60, 456, 200, 0xf0cb95, 4);
            for (int j = Mathf.Max(0, count - 4); j <= count; j++)
            {
                float roof = RoofY + (height - j) * FloorH;
                if (landing && j == count) Impact(stage.Floors[j], stage.Offcut, roof, t);
                else Floor(preview ? new Vector2(405, 875) : stage.Floors[j], roof);
            }
            origin.y -= CraneOffset * scale;
            Crane(block, phase, t, time, !preview && stage.Perfect);
            origin.y += CraneOffset * scale;
            if (!landing)
            {
                float y = phase == Phase.Missed ? RoofY - FloorH + 1350 * t :
                    phase == Phase.Falling ? Mathf.Lerp(HangY, RoofY - FloorH, t * t / (.34f * .34f)) : HangY;
                Floor(block, y);
            }
            DrawCounter(bounds, !preview && stage.Perfect);
        }
    }
}
