using UnityEngine;
using UnityEngine.UI;
using static JumpJumpJumpJump.ChapterD.D6ChickRun;

namespace JumpJumpJumpJump.ChapterD
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class D6ChickArt : MaskableGraphic
    {
        [SerializeField] private D6ChickStage stage;
        private const int Ink = 0x663d32, Cream = 0xfff5d9, Honey = 0xf8bd48;
        private const int Left = 430, Top = 154;
        private static readonly int[] Shell = { 0xfff8de, 0x9ee5de, 0xffacab, 0xa6d86a,
            0x92caff, 0xc6a1ed, 0xff975e, 0xffd344 };
        private static readonly int[] Players = { 0xe96355, 0x438acf, 0xe9a422, 0x56ad72 };
        private VertexHelper vh;
        private float scale;
        private Vector2 origin;

        private void Point(float x, float y, int c)
        {
            vh.AddVert(new Vector3(origin.x + x * scale, origin.y - y * scale),
                new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255), Vector2.zero);
        }

        private void Box(float x, float y, float w, float h, int c, int bottom = -1)
        {
            int i = vh.currentVertCount;
            if (bottom < 0) bottom = c;
            Point(x,y,c); Point(x+w,y,c); Point(x+w,y+h,bottom); Point(x,y+h,bottom);
            vh.AddTriangle(i,i+1,i+2);
            vh.AddTriangle(i,i+2,i+3);
        }

        private void Oval(float x, float y, float w, float h, int c)
        {
            int i = vh.currentVertCount;
            int n = w > 45 ? 42 : w > 12 ? 24 : 10;
            for (int j = 0; j < n; ++j)
            {
                float a = j * (2 * Mathf.PI / n);
                Point(x + w * Mathf.Cos(a), y + h * Mathf.Sin(a), c);
                if (j >= 2) vh.AddTriangle(i,i+j-1,i+j);
            }
        }

        private void Dot(float x, float y, float r, int c) => Oval(x,y,r,r,c);
        private void Panel(float x, float y, float w, float h, float r, int c)
        {
            Box(x+r,y,w-2*r,h,c);
            Box(x,y+r,w,h-2*r,c);
            Dot(x+r,y+r,r,c); Dot(x+w-r,y+r,r,c);
            Dot(x+r,y+h-r,r,c); Dot(x+w-r,y+h-r,r,c);
        }

        private void Chick(float x, float y, float r, int level)
        {
            Dot(x,y,r,Ink);
            Dot(x,y,r*.95f,Shell[level]);
            Oval(x-.35f*r,y-.62f*r,.17f*r,.075f*r,0xffffff);
            if (level == 1)
            {
                for (int j = -2; j <= 2; ++j)
                    Dot(x+j*.18f*r,y+(.49f-.12f*(j&1))*r,r*.085f,0x559a9b);
            }
            if (level >= 2)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Oval(x+side*r*.75f,y+r*.27f,r*.15f,r*.23f,0xffde78);
                    Oval(x+side*r*.51f,y+r*.10f,r*.128f,r*.072f,0xf48471);
                }
                if (level >= 4) Oval(x,y+.52f*r,.46f*r,.29f*r,Cream);
                if (level >= 5) Oval(x,y+.46f*r,.15f*r,.10f*r,Ink);
                if (level == 6) Box(x-.48f*r,y-.39f*r,.96f*r,.08f*r,Ink);
            }
            for (int side = -1; side <= 1; side += 2)
                Oval(x+side*r*.31f,y-.10f*r,.073f*r,.106f*r,Ink);
            Oval(x,y+.046f*r,r*.175f,r*.104f,Ink);
            Oval(x,y+.046f*r,r*.146f,r*.074f,0xffa229);
            if (level != Crown) return;
            for (int j = -1; j <= 1; ++j)
            {
                float cx = x+j*r*.32f, cy = y-r*(j == 0 ? 1.10f : .99f);
                Panel(cx-.16f*r,cy,.32f*r,r*.44f,.09f*r,Ink);
                Panel(cx-.125f*r,cy,.25f*r,r*.40f,.08f*r,Honey);
                Dot(cx,cy,.072f*r,0xec5a55);
            }
            Panel(x-.47f*r,y-.82f*r,.94f*r,.22f*r,.08f*r,Ink);
            Panel(x-.43f*r,y-.79f*r,.86f*r,.15f*r,.05f*r,Honey);
            Dot(x,y-.72f*r,.087f*r,0xf0594f);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!stage || stage.Run == null) return;
            vh = mesh;
            Rect rect = rectTransform.rect;
            scale = Mathf.Min(rect.width/1280,rect.height/720);
            if (scale <= 0) return;
            origin = rect.center + new Vector2(-640,360)*scale;
            var run = stage.Run;
            // Warm wood backdrop, tiled counter and deep clear-sided tray.
            float w = rect.width/scale, h = rect.height/scale;
            Box(640-w/2,360-h/2,w,h,0xc77b47,0xffda91);
            Box(640-w/2,273,w,17,0xbb7142);
            Box(640-w/2,290,w,70+h/2,0xffe7a6,0xfff3ce);
            for (int y = 362; y < 360+h/2; y+=88) Box(640-w/2,y,w,3,0xf7d991);
            Oval(640,637,267,19,0xecc27d);
            Panel(416,119,448,521,20,0xb77943);
            Panel(419,116,442,518,18,0xffdf88);
            Box(Left,129,Width,Height+25,0xffedc5,0xffd49b);
            Box(Left,129,Width,7,Cream);
            Box(Left-7,145,4,459,Cream);
            Box(Left+Width+3,145,4,459,Cream);
            for (int x = Left+3; x < Left+Width; x+=23)
                Box(x,Top,14,3,run.Danger>0 ? 0xe75442 : 0xcf945a);

            if (run.State == Phase.Playing)
            {
                float x = Left + run.Claw;
                for (int y = Top+7; y < Top+Height; y+=13) Box(x-1.5f,y,3,8,0xfffaf0);
                Panel(Left,14,Width,9,4,0x8b563a);
                int color = Players[run.Turn];
                Box(x-4,21,8,43,Ink);
                Panel(x-32,6,64,24,10,Ink);
                Panel(x-28,9,56,17,7,color);
                float radius = Radius[run.Held];
                float grip = Top + SpawnY - radius;
                Panel(x-18,grip-8,36,17,7,Ink);
                Panel(x-15,grip-6,30,12,5,color);
                Chick(x,Top+SpawnY,radius,run.Held);
            }
            foreach (var b in run.Balls) Chick(Left+b.X,Top+b.Y,b.R,b.Level);

            // Team score, active seat and turn order.
            Dot(211,155,118,0xb87a44);
            Dot(211,150,117,0xffdf92);
            Dot(211,150,109,Cream);
            float panelHeight = 79 + 56 * run.Players;
            Panel(53,314,316,panelHeight,27,0xc08447);
            Panel(53,307,316,panelHeight,27,Cream);
            for (int i=0; i<run.Players; ++i)
            {
                int y = 374+i*56;
                bool active = run.Turn == i;
                Panel(69,y,284,48,16,active ? 0xffdc87 : 0xf7eacf);
                Dot(99,y+24,17,Players[i]);
                if (active) Dot(99,y+24,7,Cream);
                if (stage.LocalSlot == i || stage.ExtraSlot == i) Chick(319,y+24,16,Crown);
            }
            Dot(1069,160,101,0xba7944);
            Dot(1069,155,101,0xffdf92);
            Dot(1069,155,94,Cream);
            Chick(1069,178,Radius[run.Next],run.Next);
            Dot(1069,474,148,0xfff5d9);
            Dot(1069,474,109,0xf4ce88);
            Dot(1069,474,81,Cream);
            for (int i=0; i<=Crown; ++i)
            {
                float a = (i+1)*Mathf.PI/4;
                Chick(1069+111*Mathf.Sin(a),474-111*Mathf.Cos(a),19+i*1.7f,i);
            }
            Panel(434,662,412,42,20,run.Danger>0 ? 0xffba96 : Cream);
            if (run.Danger>0) Box(Left,Top+Height+5,Width*Mathf.Clamp01(run.Danger/Grace),6,0xe75442);
        }
    }
}
