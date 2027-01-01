using UnityEngine;
using UnityEngine.UI;
using static JumpJumpJumpJump.ChapterD.D3DuelRun;

namespace JumpJumpJumpJump.ChapterD
{
    [RequireComponent(typeof(CanvasRenderer), typeof(D3DuelStage))]
    public sealed class D3DuelArt : D2Drawing
    {
        private const int Navy = 0x291c46;
        private D3DuelStage stage;
        private D3DuelRun preview;

        private void Line(Vector2 p, Vector2 q, float width, int rgb)
        {
            if (width <= 0 || (q-p).sqrMagnitude < .000001f) return;
            Vector2 n = Vector2.Perpendicular(q-p).normalized * (width*.5f);
            int i = mesh.currentVertCount;
            var c = Tint(rgb);
            V(p.x-n.x,p.y-n.y,c); V(q.x-n.x,q.y-n.y,c);
            V(q.x+n.x,q.y+n.y,c); V(p.x+n.x,p.y+n.y,c);
            mesh.AddTriangle(i,i+1,i+2); mesh.AddTriangle(i,i+2,i+3);
        }

        private static Vector2 Dir(float a) => new(Mathf.Cos(a), Mathf.Sin(a));

        private void Arc(Vector2 center, float radius, float start, float angle, float width, int rgb)
        {
            Vector2 p = center + radius * Dir(start);
            int count = Mathf.CeilToInt(Mathf.Abs(angle)*12);
            for (int i=1; i<=count; i++)
            {
                Vector2 q = center + radius * Dir(start + angle*i/count);
                Line(p,q,width,rgb);
                p=q;
            }
        }

        private void Hud(D3DuelRun r)
        {
            Round(178,11,924,64,Ink,32);
            Round(183,16,914,54,0xc17848,27);
            Round(186,17,908,45,0xffc47f,22);
            Round(194,24,892,36,0x542432,18);
            const int cells = 10;
            const float cellWidth = 884f / cells;
            float hp = r.BossHp * 884f / MaxBossHp;
            if (hp > 0)
            {
                Round(198,28,hp,28,0xf4234b,Mathf.Min(14,hp/2));
                if (hp > 20) Round(206,31,hp-16,6,0xff7175,3);
            }
            for (int i=1; i<cells; i++)
            {
                float x=198+i*cellWidth;
                Box(x-2,26,4,32,0x331826);
                Box(x+2,28,1,28,0x985051);
            }
            Round(332,657,616,48,Navy,24);
            if (stage.WrongPress)
            {
                // Show the submitted number even when it never appears in the remaining sequence.
                const float x=D3DuelStage.ErrorX, y=D3DuelStage.ErrorY;
                Token(x,y,r.Offender);
                var center = new Vector2(x+35,y+28);
                Dot(center.x,center.y,25,Navy);
                Dot(center.x,center.y,21,Paper);
                for (int i=-1;i<=1;i+=2)
                {
                    var d = new Vector2(11,11*i);
                    Line(center-d,center+d,8,0xe51b3c);
                }
            }
            if (!stage.ShowOrder) return;

            for (int i=0; i<r.TokenCount; i++)
            {
                float x=D3DuelStage.CommandX(i,r.TokenCount), y=stage.CommandY(i);
                if (i<r.Cursor)
                {
                    Dot(x,y,43,Navy);
                    Dot(x,y,38,0x1d706c);
                    var corner = new Vector2(x-5,y+12);
                    Line(new Vector2(x-21,y-3),corner,10,Paper);
                    Line(corner,new Vector2(x+20,y-16),10,Paper);
                    Dot(corner.x,corner.y,5,Paper);
                    continue;
                }
                int who = r.Slot(i);
                bool active = i==r.Cursor && r.State==Phase.Input;
                bool twice = r.NeedsDouble(i);
                if (twice)
                {
                    Dot(x,y,57,Navy);
                    Dot(x,y,54,Colors[who]);
                }
                Token(x,y,who);
                if (active)
                {
                    Arc(new Vector2(x,y),44,-Mathf.PI,2*Mathf.PI,4,Paper);
                    var arrow = new Vector2(x,y+59);
                    Line(arrow,new Vector2(x-12,y+69),6,Gold);
                    Line(arrow,new Vector2(x+12,y+69),6,Gold);
                }
                if (twice)
                {
                    float bx = x+D3DuelStage.BadgeX, by = y+D3DuelStage.BadgeY;
                    Round(bx-23,by-16,46,32,Paper,12);
                    Round(bx-21,by-14,42,28,Navy,10);
                }
            }

            if (r.State==Phase.Windup) return;
            float left = r.State == Phase.Input ? Mathf.Clamp01(stage.Remaining/(float)Limit) : 1;
            float pulse = stage.WarningPulse;
            int color = left <= .25f ? 0xff615c : 0xffd163;
            if (pulse>0) Dot(640,392,87+6*pulse,0xda2e54);
            Dot(640,392,85,Navy);
            Dot(640,392,76,left<=.25f ? 0x581f3b : 0x443d83);
            Arc(new Vector2(640,392),81,-Mathf.PI/2,2*Mathf.PI*left,9+4*pulse,color);
            Vector2 tip = new Vector2(640,392) + Dir(Mathf.PI*(2*left-.5f))*81;
            Dot(tip.x,tip.y,8,Paper);
        }

        private void Token(float x,float y,int who)
        {
            Dot(x,y,47,Navy);
            Dot(x,y,42,Shades[who]);
            Dot(x,y-4,38,Colors[who]);
            Dot(x-20,y-25,6,Shine[who]);
        }

        private void Shield(Vector2 hit, bool windup)
        {
            float progress = Mathf.Clamp01(stage.Recovery*1.65f);
            if (progress >= 1) return;
            const int ice = 0x65edff;
            var center = hit - Vector2.right*125;
            if (windup || progress == 0)
            {
                float span = windup ? Mathf.SmoothStep(.12f,1.22f,stage.ChargeProgress) : 1.22f;
                Arc(center,125,-span,span*2,24,0x298cdb);
                Arc(center,125,-span,span*2,15,ice);
                Arc(center,130,-span,span*2,5,Paper);
                return;
            }
            // The shield breaks outward from the contact point, toward the owl.
            for (int i=-4; i<=4; i++)
            {
                float a = .27f*i;
                Vector2 p = center + Dir(a)*125 + Dir(a*1.45f)*(125+18*(i%3))*progress;
                Vector2 d = Dir(a+1.4f+progress*i);
                float size = (1-progress)*16;
                Line(p-d*size,p+d*size,size*.85f,ice);
                Line(p-d*size,p+d*size,size*.36f,Paper);
            }
        }

        private void Crescent(Vector2 p, float sign, int color)
        {
            float size = Mathf.SmoothStep(.05f,1,(stage.ChargeProgress-.58f)/.42f);
            float radius = 110*size;
            Vector2 center = p - Vector2.right*sign*radius;
            float start = (sign<0 ? Mathf.PI : 0)-1.45f;
            Vector2 prev = center+Dir(start)*radius;
            for (int i=1; i<=28; i++)
            {
                Vector2 next = center + Dir(start+2.9f*i/28)*radius;
                float thickness = size*38*Mathf.Sin(Mathf.PI*(i-.5f)/28);
                Line(prev,next,thickness,color);
                Line(prev,next,thickness*.41f,Paper);
                prev=next;
            }
        }

        private void Spark(Vector2 p, float size, int color)
        {
            if (size < .5f) return;
            Line(p-Vector2.up*size,p+Vector2.up*size,size*.34f,color);
            Line(p-Vector2.right*size,p+Vector2.right*size,size*.34f,color);
            Dot(p.x,p.y,.42f*size,Paper);
        }

        private void Action(D3DuelRun r)
        {
            bool windup = r.State==Phase.Windup;
            if (!windup && r.State!=Phase.Impact) return;
            int color = r.BossActs ? 0xc484ff : r.Move==1 ? 0x64f1ff : Gold;
            float sign = r.BossActs ? -1 : 1;
            var hit = (r.BossActs ? new Vector2(356,529) : new Vector2(829,459)) + stage.Shake;
            var origin = r.BossActs ? new Vector2(846,453) : new Vector2(342,517);
            float t=stage.Flight;
            if (r.Defense && !r.Failed) Shield(hit,windup);
            if (windup)
            {
                if (r.Move==1)
                {
                    Crescent(Vector2.Lerp(origin,hit,t),sign,color);
                    return;
                }
                if (r.Move==2)
                {
                    origin = r.BossActs ? new Vector2(848,280) : new Vector2(565,235);
                    float charge = stage.ChargeProgress;
                    if (t==0)
                    {
                        for (int i=0; i<8; i++)
                        {
                            Vector2 p = origin + Dir(i*Mathf.PI/4+charge)*(188-130*charge);
                            Spark(p,charge*(i%2==0 ? 19 : 11),color);
                        }
                        return;
                    }
                }
                if (t<=0) return;
                Vector2 head=Vector2.Lerp(origin,hit,t);
                Vector2 normal=Vector2.Perpendicular(hit-origin).normalized;
                for (int i=-2; i<=2; i++)
                {
                    if (i==0) continue;
                    Vector2 offset = normal*i*25;
                    Vector2 tail = Vector2.Lerp(head,origin,.58f+.12f*(i%2));
                    Line(head+offset,tail+offset,7,color);
                    Line(head+offset,tail+offset,2,Paper);
                }
                if (r.Move==2) Spark(head,38,color);
                return;
            }

            float fade = 1-Mathf.Clamp01(stage.Recovery*1.7f);
            if (fade<=0) return;
            color = r.Failed ? 0xff593d : r.Defense ? 0x79efff : color;
            float size=1+r.Move*.26f;
            for (int i=0; i<14; i++)
            {
                Vector2 d = Dir(i*Mathf.PI/7+.14f);
                float distance = (i%2==0 ? 95 : 65)*size;
                Vector2 end = hit+d*distance*(2-fade);
                Line(hit+d*(1-fade)*distance*1.9f,end,12*fade,color);
                if ((r.BossHp==0 || r.Move==2) && i%2==0)
                    Spark(end+d*24,16*fade,color);
            }
            Dot(hit.x,hit.y,46*fade*size,Paper);
            Arc(hit,(40+90*(1-fade))*size,0,2*Mathf.PI,9*fade,Paper);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            mesh=vh;
            mesh.Clear();
            if (!stage) stage=GetComponent<D3DuelStage>();
            if (!stage) return;
            var r=stage.Run;
            if (r.Players==0)
            {
                if (preview.Players==0) preview=Begin(4,0,new System.Random(3));
                r=preview;
            }
            Hud(r);
            Action(r);
        }
    }
}
