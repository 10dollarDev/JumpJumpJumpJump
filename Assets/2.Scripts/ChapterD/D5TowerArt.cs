using UnityEngine;
using UnityEngine.UI;
using static JumpJumpJumpJump.ChapterD.D1TowerStage;

namespace JumpJumpJumpJump.ChapterD
{
    public sealed class D5TowerArt : D1TowerArt
    {
        private static readonly int[] Walls = { 0xff7468, 0x69abff, 0xffdc52, 0x89d970 };

        private void Storey(Vector2 edges, float y, float h, int color)
        {
            float w = edges.y - edges.x;
            float mid = (edges.x + edges.y) / 2;
            Box(edges.x, y, w, h, color, 2);
            Box(edges.x, y, w, 4, Ivory);
            float window = Mathf.Min(w - 14, h * .7f);
            if (window < 6) return;
            Box(mid - window / 2, y + h * .2f, window, h * .63f, 0xbbeaff, 2);
            Box(mid - window / 2, y + h * .2f, window, 5, 0xffffff);
            Box(mid - 1, y + h * .2f, 2, h * .63f, Ivory);
        }

        private void DrawTower(D5TowerStage.Lane lane, int slot, float offset, float ground, float h)
        {
            // Translate the whole tower by its foundation, preserving every cut and gap.
            Box(D5TowerStage.Foundation.x + offset, ground, D5TowerStage.Width, 22, Walls[slot], 3);
            Vector2 shift = Vector2.one * offset;
            for (int row = 0; row < lane.Count; row++)
                Storey(lane.Floors[row] + shift, ground - (row + 1) * h, h, Walls[slot]);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            mesh = vh;
            Rect bounds = rectTransform.rect;
            scale = Mathf.Min(bounds.width / 1280, bounds.height / 720);
            origin = bounds.center + new Vector2(-640, 360) * scale;
            var stage = GetComponent<D5TowerStage>();
            if (!stage) return;
            int view = stage.View;
            if (view < 0 || view >= stage.Lanes.Length || (stage.Players > 0 && view >= stage.Players))
            {
                Background(0, 0);
                return;
            }
            var local = stage.Lanes[view];
            float t = Mathf.Max(0, (float)(stage.Now - local.Start));
            float height = local.Count - (local.State == Phase.Rising ? 1 - Mathf.SmoothStep(0, 1, t / .52f) : 0);
            const float ground = 564, hang = 119;
            float h = Mathf.Min(54, 366f / stage.Target);
            if (stage.ShowingResult)
            {
                Background((float)stage.Tallest / stage.Target, (float)stage.Now);
                for (int i = 0; i < stage.Players; i++)
                {
                    if (!stage.Revealed(i)) continue;
                    float x = stage.Offset(i), lift = stage.Lift(i);
                    DrawTower(stage.Lanes[i], i, x, ground - lift, h);
                    Box(640 + x - 69, 601 - lift, 138, 84, Ivory, 3);
                    Box(640 + x - 69, 601 - lift, 138, 7, Walls[i]);
                }
                if (stage.Joined)
                {
                    if (stage.Success)
                    {
                        for (int j = 0; j < 18; j++)
                            Box(976 + j * 47 % 190, 280 + (j * 79 + stage.HoldTime * 126) % 292,
                                6, 10, Walls[j % 4]);
                    }
                    else
                    {
                        float y = 460 + 7 * Mathf.Sin(stage.HoldTime * 9);
                        Circle(1114, y, 9, 0x45bff2, 2);
                        Circle(1112, y - 2, 3, Ivory);
                        Circle(1128, y - 16, 5, 0x45bff2, 2);
                    }
                    float titleY = 265 * scale;
                    origin = bounds.center;
                    scale = 1;
                    Badge(0, -titleY, stage.Success ? Gold : Ivory);
                }
                return;
            }

            Background(height / stage.Target, (float)stage.Now);
            DrawTower(local, view, 0, ground, h);
            if (local.State == Phase.Rising && !local.Perfect)
                Storey(local.Offcut, ground - local.Count * h + 1900 * t * t, h, Walls[view]);
            else if (local.State == Phase.Moving || local.State == Phase.Falling ||
                     (local.State == Phase.Missed && t < D5TowerStage.MissSeconds))
            {
                Vector2 support = local.Support;
                Vector2 block = local.State == Phase.Moving ? stage.MovingBlock(local, stage.Now) : local.Block;
                float x = (block.x + block.y) / 2;
                float landing = ground - (local.Count + 1) * h;
                if (local.State != Phase.Missed)
                {
                    Box(support.x, landing + h - 5, support.y - support.x, 5, Ivory, 1);
                    Box(0, 47, 1280, 12, Gold, 2);
                    Box(x - 31, 35, 62, 34, Walls[view], 3);
                    if (local.State == Phase.Moving) Box(x - 2, 70, 4, hang - 70, Ink);
                }
                float y = local.State == Phase.Missed ? landing + 1800 * t * t :
                    local.State == Phase.Falling ? Mathf.Lerp(hang, landing, t * t / (.34f * .34f)) : hang;
                Storey(block, y, h, Walls[view]);
            }
            DrawCounter(bounds, local.Perfect);
            if (local.Finished && !stage.AllFinished) Badge(bounds.width / 2, bounds.height / 2 + 405, Ivory);
        }
    }
}
