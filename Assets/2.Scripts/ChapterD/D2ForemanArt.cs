using UnityEngine;
using UnityEngine.UI;
using static JumpJumpJumpJump.ChapterD.D2BlockRun;

namespace JumpJumpJumpJump.ChapterD
{
    public sealed class D2ForemanArt : D2Drawing
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            mesh = vh;
            mesh.Clear();
            var stage = GetComponentInParent<D2BlockStage>();
            if (!stage) return;
            var run = stage.Run;
            float lift = stage.Leap;
            float x = 1030 + (run?.State == Phase.Fall ? 110 * lift : 0);
            float y = 588 - 52 * lift;
            Dot(x, y-30, 30, Ink);
            Dot(x, y-30, 27, Gold);
            Round(x-5, y-63, 10, 29, Ink, 4);
            Round(x-3, y-61, 6, 26, 0xffeb90, 3);
            Round(x-36, y-39, 80, 12, Ink, 6);
            Round(x-34, y-37, 76, 8, Gold, 4);
            if (run == null) return;
            if (run.High)
            {
                float dy = y - 13 + Mathf.Sin((float)run.Elapsed * 8) * 5;
                Dot(x-34, dy, 6, 0x307897);
                Dot(x-34, dy, 4, 0x5dcffa);
                Dot(x-35, dy-2, 2, Paper);
            }
            if (run.State == Phase.Lost)
                for (int i = 0; i < 8; i++)
                {
                    float t = Mathf.Max(0, (float)run.Elapsed - i * .055f);
                    Tile(966+i%4*32, Mathf.Min(594-i/4*32, 514+900*t*t), 32, i%4);
                }
            if (run.State == Phase.Won || run.State == Phase.Clear)
                for (int i = 0; i < 16; i++)
                    Box(944+i*17, 515+(i*41+(float)run.Elapsed*90)%98, 5, 9, Colors[i%4]);
        }
    }
}
