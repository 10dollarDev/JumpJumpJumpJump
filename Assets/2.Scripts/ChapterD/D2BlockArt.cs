using UnityEngine;
using UnityEngine.UI;
using static JumpJumpJumpJump.ChapterD.D2BlockRun;

namespace JumpJumpJumpJump.ChapterD
{
    public abstract class D2Drawing : Graphic
    {
        protected const int Ink = 0x47352c, Paper = 0xfffaea, Gold = 0xffc839;
        protected const int Left = 402, Top = 116, Cell = 56;
        protected static readonly int[] Colors = { 0xf56555, 0x559af0, 0xffcb38, 0x58cb99 };
        protected static readonly int[] Shades = { 0xb83f38, 0x295c99, 0xd08622, 0x277b61 };
        protected static readonly int[] Shine = { 0xffbda5, 0xbce8ff, 0xfff49a, 0xbbf7d7 };
        protected VertexHelper mesh;

        protected static Color32 Tint(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        protected void V(float x, float y, Color32 c) =>
            mesh.AddVert(new Vector3((x - 640) * 1.5f, (360 - y) * 1.5f), c, Vector2.zero);

        protected void Box(float x, float y, float w, float h, int rgb, float edge = 0, int bottom = -1)
        {
            if (w <= 0 || h <= 0) return;
            if (edge > 0) Box(x - edge, y - edge, w + edge * 2, h + edge * 2, Ink);
            int i = mesh.currentVertCount;
            Color32 a = Tint(rgb), b = bottom < 0 ? a : Tint(bottom);
            V(x,y,a); V(x+w,y,a); V(x+w,y+h,b); V(x,y+h,b);
            mesh.AddTriangle(i,i+1,i+2); mesh.AddTriangle(i,i+2,i+3);
        }

        protected void Dot(float x, float y, float radius, int rgb)
        {
            int i = mesh.currentVertCount, sides = radius < 6 ? 10 : 24;
            Color32 c = Tint(rgb);
            V(x,y,c);
            for (int n = 0; n < sides; n++)
            {
                float a = 2 * Mathf.PI * n / sides;
                V(x+radius*Mathf.Cos(a), y+radius*Mathf.Sin(a), c);
                mesh.AddTriangle(i,i+n+1,i+(n+1)%sides+1);
            }
        }

        protected void Round(float x, float y, float w, float h, int rgb, float radius)
        {
            Box(x+radius,y,w-2*radius,h,rgb);
            Box(x,y+radius,w,h-2*radius,rgb);
            Dot(x+radius,y+radius,radius,rgb); Dot(x+w-radius,y+radius,radius,rgb);
            Dot(x+radius,y+h-radius,radius,rgb); Dot(x+w-radius,y+h-radius,radius,rgb);
        }

        protected void Panel(float x, float y, float w, float h, int rgb = Paper)
        {
            Round(x-4,y-4,w+8,h+14,Ink,22);
            Round(x,y+6,w,h,0xb67b49,18);
            Round(x,y,w,h,rgb,18);
        }

        protected void Tile(float x, float y, float s, int owner)
        {
            float u = s/56;
            Round(x+1*u,y+1*u,s-2*u,s-2*u,0x382e29,8*u);
            Round(x+3*u,y+3*u,s-6*u,s-6*u,Shades[owner],6*u);
            Round(x+3*u,y+3*u,s-6*u,s-12*u,Colors[owner],6*u);
            Box(x+9*u,y+6*u,s-18*u,4*u,Shine[owner]);
            Dot(x+s*.5f,y+s*.5f,4*u,Shine[owner]);
        }

    }

    [RequireComponent(typeof(CanvasRenderer), typeof(D2BlockStage))]
    public sealed class D2BlockArt : D2Drawing
    {
        private D2BlockStage stage;
        private D2BlockRun preview;

        private void Backdrop()
        {
            Box(-2000,-1000,5280,2600,0x7ccff5);
            Box(-2000,0,5280,720,0x7ccff5,0,0xffedb7);
            Dot(110,84,65,0xffeda0);
            for (int i=0; i<7; i++)
            {
                float x = 32 + i*215, y = 68 + i*83%226;
                Round(x-80,y,160,32,0xfffdf2,16);
                Dot(x-20,y,32,0xfffdf2); Dot(x+21,y,23,0xfffdf2);
            }
            for (int i=0; i<19; i++)
            {
                float x = i*80-40, y = 354+i*143%204;
                Box(x+16,y-14,42,16,0x9fc9d6);
                Box(x,y,74,400,i%2==0 ? 0xafd5db : 0x9ecacd);
                for(int j=0;j<7;j++)
                    for(int k=0;k<3;k++) Box(x+7+k*22,y+10+j*34,15,21,0x87b8c6);
            }
            for(int j=0;j<30;j++) Dot(j*48,660+j*21%31,54,0x79b599);
            Box(-2000,680,5280,48,0xe4ae70,3);
            Box(-2000,680,5280,12,0xffd98d,2);
        }

        private void Board(D2BlockRun r)
        {
            Panel(379,25,494,670,Gold);
            Round(393,38,466,648,Ink,13);
            Round(398,42,456,63,0x213948,9);
            Box(Left-3,Top-3,454,566,0x1e3342);
            int column = r.Column;
            for(int c=0;c<Width;c++)
            {
                float x = Left+c*Cell;
                Dot(x+28,73,5,0x577687);
                for(int row=0;row<Height;row++)
                {
                    float y = Top+row*Cell;
                    int bg = (row+c)%2==0 ? 0x345467 : 0x304d60;
                    Box(x+1,y+1,54,54,c==column ? 0x6c7567 : bg);
                    Dot(x+28,y+28,2,c==column ? 0xf4cc68 : 0x48687b);
                    byte owner = r.Grid[row*Width+c];
                    if(owner!=0) Tile(x,y,Cell,owner-1);
                    if((r.ClearMask & (1<<row))!=0 && (int)(r.Elapsed*18)%2==0)
                        Box(x+2,y+2,52,52,0xfff4ad);
                }
            }
            float mid = Left+column*Cell+28;
            Box(mid-28,Top,3,560,Gold); Box(mid+25,Top,3,560,Gold);
            Round(mid-24,49,48,49,Gold,10);
            Box(mid-7,58,14,17,Ink);
            for(int j=0;j<15;j++) Box(mid-15+j,74+j,30-2*j,1.2f,Ink);
            if(r.State==Phase.Fall || r.State==Phase.Lost)
            {
                var shape = Shapes[r.Piece];
                float t = r.State==Phase.Lost ? 1 : Mathf.Clamp01((float)(r.Elapsed/r.FallDuration));
                float y = Mathf.Lerp(-shape.Height,r.Y,t*t);
                foreach(var cell in shape.Cells)
                {
                    float top = Top+(y+cell.y)*Cell;
                    if(top>=Top) Tile(Left+(r.X+cell.x)*Cell,top,Cell,r.Owner);
                    else if(top+Cell>Top) Box(Left+(r.X+cell.x)*Cell+2,Top,52,top+Cell-Top,Colors[r.Owner]);
                }
            }
        }

        private void Dashboard(D2BlockRun r)
        {
            Panel(55,68,278,202);
            Round(70,82,248,50,Gold,12);
            for(int i=0;i<10;i++)
                Box(76+24*i,225,19,23,(i+1)*r.Goal<=10*r.Lines ? 0x4ec296 : 0xe0d6c3,1);
            Panel(55,304,278,174);
            float remain = r.State==Phase.Aim ? (float)(r.Remaining/r.Limit) : 0;
            Round(74,432,240,23,Ink,9);
            Box(80,437,228*remain,13,remain<.25f ? 0xf36b4c : Gold);
            Panel(55,518,278,108,Gold);
            Round(77,537,234,67,Paper,12);

            Panel(918,68,314,350);
            for(int i=0;i<4;i++)
            {
                float x=936+(i%2)*144, y=128+(i/2)*137;
                bool held = r.Hand[i]!=0;
                Round(x-3,y-3,137,129,held ? Shades[i] : 0xc5b9a2,15);
                Round(x,y,131,123,held ? 0xfff9e6 : 0xe6dece,12);
                if(i>=r.Players) continue;
                Dot(x+19,y+20,9,held ? Colors[i] : 0xa9a69d);
                if(stage.LocalSlot==i) Box(x+36,y+34,68,3,Shades[i]);
                if(!held)
                {
                    for(int j=0;j<11;j++) Dot(x+46+j,y+74+j,4,0x93a496);
                    for(int j=0;j<24;j++) Dot(x+56+j,y+84-j,4,0x93a496);
                    continue;
                }
                var shape=Shapes[r.Hand[i]];
                float size=Mathf.Min(32,Mathf.Min(110f/shape.Width,72f/shape.Height));
                foreach(var cell in shape.Cells)
                    Tile(x+65.5f+(cell.x-shape.Width*.5f)*size,y+78+(cell.y-shape.Height*.5f)*size,size,i);
            }
            Panel(918,442,314,217,0xffe39e);
            Round(930,452,290,186,0xb5e1ea,14);
            Box(930,626,290,13,0xcf8e48);
            Round(946,453,258,29,Paper,12);
            float push = r.State==Phase.Fall ? stage.Leap*12 : 0;
            Box(1102,599,78,27,0x7394a7,3);
            Round(1113,578+push,56,28,0xbc4438,9);
            Round(1113,578+push,56,13,0xff7656,6);
            Box(1095,601,92,10,Gold,3);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            mesh=vh;
            mesh.Clear();
            if(!stage) stage=GetComponent<D2BlockStage>();
            var r=stage.Run ?? (preview ??= new D2BlockRun(4,10,.52,6,new System.Random(13)));
            Backdrop();
            Board(r);
            Dashboard(r);
        }
    }
}
