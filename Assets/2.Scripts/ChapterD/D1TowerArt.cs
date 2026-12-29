using UnityEngine;
using UnityEngine.UI;
using static JumpJumpJumpJump.ChapterD.D1TowerStage;

namespace JumpJumpJumpJump.ChapterD
{
    // One canvas mesh. Coordinates are measured from the upper left at 1280 x 720.
    [RequireComponent(typeof(CanvasRenderer), typeof(D1TowerStage))]
    public sealed class D1TowerArt : Graphic
    {
        private VertexHelper mesh;
        private float scale;
        private Vector2 origin;
        private const int Ink = 0x53352b, Gold = 0xffcb42, Ivory = 0xfff8df;
        private const float RoofY = 506, FloorH = 80, CraneOffset = 66, HangY = 184 + CraneOffset;
        private static readonly int[] SkyTop = { 0x64caff, 0x55b7f7, 0x6374cf, 0x20255f, 0x090e32 };
        private static readonly int[] SkyBottom = { 0xfff6cf, 0xc8f5ff, 0xffba96, 0x9785df, 0x364597 };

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

        private void Box(float x, float y, float w, float h, int rgb, float edge = 0)
        {
            if (w <= 0 || h <= 0) return;
            if (edge > 0) Box(x - edge, y - edge, w + 2 * edge, h + 2 * edge, Ink);
            RectFill(x, y, w, h, Tint(rgb), Tint(rgb));
        }

        private void Circle(float x, float y, float r, int rgb, float border = 0)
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

        private void Background(float p, float time)
        {
            RectFill(-2000, 0, 5280, 720, Blend(SkyTop, p), Blend(SkyBottom, p));
            if (p < .5f) Circle(170, 211 + p * 1200, 52, 0xfff2a7);
            for (int i = 1; i < 140; i++)
            {
                if (i > (p - .4f) * 240) break;
                float x = i * 457 % 1279, y = (i * i * 17 + 300 * p) % 720;
                Box(x, y, 3, 3, Ivory);
                if (i % 8 == 0) { Box(x - 5, y, 13, 3, Ivory); Box(x, y - 5, 3, 13, Ivory); }
            }
            if (p > .45f)
            {
                float y = 208 + (1 - p) * 1100;
                Circle(1060, y, 59, 0xffb492);
                Box(977, y + 4, 166, 6, 0xffdfad);
                Circle(1036, y - 21, 12, 0xffd3b4);
                float horizon = 1400 + 492 + (1 - p) * 690;
                Circle(640, horizon, 1400, 0xb4f4ff);
                Circle(640, horizon, 1388, 0x469cf0);
                Circle(640, horizon, 1335, 0x3376cb);
            }
            for (int i = 0; i < 13; i++)
            {
                float y = 320 - i * 94 + p * 1650;
                if (y < -80 || y > 800) continue;
                float x = (i * 461 + time * 6 + 410) % 1580 - 150;
                Circle(x, y, 34, 0xfffaff); Circle(x - 40, y + 9, 23, 0xfffaff);
                Circle(x + 38, y + 5, 27, 0xfffaff); Box(x - 65, y + 8, 132, 26, 0xfffaff);
            }
            for (int row = 0; row < 2; row++)
            {
                float bottom = 690 + p * (820 + row * 580);
                for (int j = 0; j < 17; j++)
                {
                    float x = j * 94 - 73 - row * 46, h = 130 + (j * 137 + row * 61) % 207;
                    float y = bottom - h;
                    if (y > 720) continue;
                    Box(x, y, 87, h, row == 0 ? 0xb5dce9 : j % 2 == 0 ? 0xa1cec9 : 0xffe8bf);
                    if (row == 0) continue;
                    for (int u = 0; u < 3; u++)
                        for (int v = 14; v < h - 24; v += 32)
                            Box(x + 10 + u * 24, y + v, 16, 20, 0x86b9cb);
                }
            }
            float ground = RoofY + FloorH + p * 1850;
            if (ground > 850) return;
            for (int j = 0; j < 16; j++)
            {
                float x = 25 + j * 88, y = ground - 65 - j % 3 * 12;
                Box(x - 6, y, 12, 100, 0x996049);
                Circle(x, y, 45, j % 2 == 0 ? 0x79bf80 : 0x96d574, 3);
                Circle(x - 12, y - 15, 19, 0xbce988);
            }
            Box(-2000, ground, 5280, 150, 0xe6b884);
            Box(-2000, ground, 5280, 22, 0xa8df71, 3);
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

        private void Crane(Vector2 block, Phase phase, float t)
        {
            float x = (block.x + block.y) / 2;
            Box(-2000, 67, 5280, 24, 0xef9636, 4);
            Box(-2000, 67, 5280, 12, Gold);
            for (int j = 0; j < 21; j++) Circle(18 + j * 62, 80, 3, Ink);
            if (phase == Phase.Moving)
                for (int d = -1; d <= 1; d += 2) Cable(x + d * 40, x + d * (block.y - block.x) * .36f);
            Box(x - 75, 7, 150, 103, Gold, 4);
            Box(x - 62, 18, 124, 73, 0xbce6ef, 3);
            float y = 69 - (phase == Phase.Falling ? Mathf.Sin(t * Mathf.PI / .34f) * 13 : 0);
            Circle(x - 9, y, 25, 0xffdf51, 3);
            for (int d = -1; d <= 1; d += 2)
            {
                Circle(x - 9 + d * 12, y - 1, 3, Ink);
                Circle(x - 9 + d * 18, y + 6, 4, 0xff9e6d);
                Circle(x + d * 48, 107, 10, 0x996750, 3);
            }
            Box(x - 15, y + 3, 12, 6, 0xee9235, 2);
            Box(x - 30, y - 30, 42, 14, Ivory, 3);
            Box(x - 37, y - 19, 56, 5, Ivory, 3);
            Box(x + 27, 74, 23, 14, 0xe9524b, 3);
        }

        private void Badge(float x, float y, int color)
        {
            Circle(x - 94, y, 31, color, 5);
            Circle(x + 94, y, 31, color, 5);
            Box(x - 94, y - 36, 188, 72, Ink);
            Box(x - 94, y - 31, 188, 62, color);
        }

        private void DrawCounter(Rect bounds, bool perfect)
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
            Background(preview ? 0 : stage.Progress, time);
            int count = preview ? 0 : stage.Count;
            float height = preview ? 0 : stage.Height;
            if (height < 3) Box(412, RoofY + height * FloorH + 60, 456, 200, 0xf0cb95, 4);
            for (int j = Mathf.Max(0, count - 4); j <= count; j++)
                Floor(preview ? new Vector2(405, 875) : stage.Floors[j], RoofY + (height - j) * FloorH);
            Phase phase = preview ? Phase.Moving : stage.State;
            float t = preview ? 0 : stage.Elapsed;
            Vector2 block = preview ? new Vector2(210, 680) : stage.Block;
            if (phase == Phase.Cleared)
            {
                var roof = stage.Floors[count];
                float x = (roof.x + roof.y) / 2;
                Box(x - 3, RoofY - 105, 6, 105, Ink);
                Box(x, RoofY - 105, 74, 44, Gold, 3);
                Circle(x + 36, RoofY - 83, 12, Ivory, 2);
                for (int j = 0; j < 96; j++)
                    Box(j * 461 % 1280, (j * 277 + t * 135) % 720, 7, 12, j % 2 == 0 ? Gold : 0xff85b3);
                DrawCounter(bounds, false);
                return;
            }
            origin.y -= CraneOffset * scale;
            Crane(block, phase, t);
            origin.y += CraneOffset * scale;
            if (phase == Phase.Rising)
            {
                var cut = stage.Offcut;
                float drift = cut.x <= block.x ? -1 : 1;
                Floor(cut + Vector2.one * (drift * 100 * t), RoofY - FloorH + 1600 * t * t);
            }
            else
            {
                float y = phase == Phase.Missed ? RoofY - FloorH + 1350 * t :
                    phase == Phase.Falling ? Mathf.Lerp(HangY, RoofY - FloorH, t * t / (.34f * .34f)) : HangY;
                Floor(block, y);
            }
            DrawCounter(bounds, !preview && stage.Perfect);
        }
    }
}
