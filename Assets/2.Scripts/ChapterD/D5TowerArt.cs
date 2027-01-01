using UnityEngine;
using UnityEngine.UI;
using static JumpJumpJumpJump.ChapterD.D1TowerStage;

namespace JumpJumpJumpJump.ChapterD
{
    public sealed class D5TowerArt : D1TowerArt
    {
        [SerializeField] private Texture2D facade;
        public override Texture mainTexture => facade ? facade : base.mainTexture;

        private static readonly int[] PlayerColors = { 0xff7468, 0x69abff, 0xffdc52, 0x89d970 };
        // Pixel boundaries in the 676 x 916 atlas, measured upward from the lobby.
        // The two white pixels of padding below it keep the inherited HUD's UV (0,0) white.
        private static readonly int[] StoreyEdges = { 745, 641, 537, 434, 331, 228, 125, 0 };
        private const float LobbyHeight = 84, LobbyBottom = 914;
        private const float ResultGround = 500;
        private const int Border = 0x492618;

        private void Slice(float x, float y, float width, float height, float left, float right, float top, float bottom)
        {
            if (width <= 0 || !facade) return;
            float v0 = 1 - top / facade.height, v1 = 1 - bottom / facade.height;
            float x0 = origin.x + x*scale, x1 = origin.x + (x+width)*scale;
            float y0 = origin.y - y*scale, y1 = origin.y - (y+height)*scale;
            int start = mesh.currentVertCount;
            Color32 white = new(255,255,255,255);
            mesh.AddVert(new Vector3(x0,y0),white,new Vector2(left,v0));
            mesh.AddVert(new Vector3(x1,y0),white,new Vector2(right,v0));
            mesh.AddVert(new Vector3(x1,y1),white,new Vector2(right,v1));
            mesh.AddVert(new Vector3(x0,y1),white,new Vector2(left,v1));
            mesh.AddTriangle(start,start+1,start+2);
            mesh.AddTriangle(start,start+2,start+3);
        }

        // In a solo scene test, use the central section instead of squeezing four sections into one.
        private static float AtlasX(int slot, int players, float x)
        {
            float within = (x - D5TowerStage.Foundation.x) / D5TowerStage.Width;
            return players < 2 ? .375f + .25f*within : (slot + within) / players;
        }

        private void Storey(int slot, int players, int row, int target, Vector2 edges, float travel,
            float y, float h, float offset = 0, float width = D5TowerStage.Width, bool joined = false)
        {
            // A block keeps its original texture coordinates through travel, impact and trimming.
            int source = row == target-1 ? 6 : row % 6;
            float left = AtlasX(slot, players, edges.x - travel);
            float right = AtlasX(slot, players, edges.y - travel);
            float factor = width / D5TowerStage.Width;
            float x = 640 + offset + (edges.x - 640)*factor;
            float w = (edges.y - edges.x)*factor;
            Slice(x,y,w,h,left,right,StoreyEdges[source+1],StoreyEdges[source]);
            // Do not draw vertical separators through a correctly assembled facade.
            float line = Mathf.Min(2, w*.25f);
            if (!joined || edges.x > D5TowerStage.Foundation.x)
                Box(x,y,line,h,Border);
            if (!joined || edges.y < D5TowerStage.Foundation.y)
                Box(x+w-line,y,line,h,Border);
        }

        private void DrawTower(D5TowerStage stage, int slot, float ground, float h, float offset, float width)
        {
            var lane = stage.Lanes[slot];
            Vector2 support = D5TowerStage.Foundation;
            if (!stage.Joined || stage.Players == 1)
            {
                float left = stage.Players == 1 ? .31f : AtlasX(slot, stage.Players, support.x);
                float right = stage.Players == 1 ? .69f : AtlasX(slot, stage.Players, support.y);
                Slice(640+offset-width/2,ground,width,LobbyHeight,left,right,StoreyEdges[0],LobbyBottom);
            }
            for (int row = 0; row < lane.Count; row++)
            {
                Vector2 floor = lane.Floors[row];
                // The moving block was the support's width, so only one edge can have changed.
                float travel = (floor.x - support.x) + (floor.y - support.y);
                Storey(slot,stage.Players,row,stage.Target,floor,travel,ground-(row+1)*h,h,offset,width,stage.Joined);
                support = floor;
            }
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
            if (!Application.isPlaying)
            {
                Background(0,0);
                Slice(440,44,400,540,0,1,0,LobbyBottom);
                return;
            }
            int view = stage.View;
            if (view < 0 || view >= stage.Lanes.Length || (stage.Players > 0 && view >= stage.Players))
            {
                Background(0, 0);
                return;
            }
            var local = stage.Lanes[view];
            float t = Mathf.Max(0, (float)(stage.Now - local.Start));
            float height = local.Count - (local.State == Phase.Rising ? 1 - Mathf.SmoothStep(0, 1, t / .52f) : 0);
            const float ground = 526, hang = 119;
            float h = Mathf.Min(54, 350f / stage.Target);
            if (stage.ShowingResult)
            {
                Background((float)stage.Tallest / stage.Target, (float)stage.Now);
                if (stage.Joined && stage.Players > 1)
                {
                    float span = stage.ResultWidth * stage.Players;
                    Slice(640-span/2,ResultGround,span,LobbyHeight,0,1,StoreyEdges[0],LobbyBottom);
                }
                for (int i = 0; i < stage.Players; i++)
                {
                    if (!stage.Revealed(i)) continue;
                    float x = stage.Offset(i), lift = stage.Lift(i);
                    DrawTower(stage,i,ResultGround-lift,h,x,stage.ResultWidth);
                    float card = stage.CardWidth;
                    Box(640 + x - card/2, 601 - lift, card, 84, Ivory, 3);
                    Box(640 + x - card/2, 601 - lift, card, 7, PlayerColors[i]);
                }
                if (stage.Joined)
                {
                    if (stage.Success)
                    {
                        for (int j = 0; j < 18; j++)
                            Box(976 + j * 47 % 190, 280 + (j * 79 + stage.HoldTime * 126) % 292,
                                6, 10, PlayerColors[j % 4]);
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
            DrawTower(stage, view, ground, h, 0, D5TowerStage.Width);
            if (local.State == Phase.Rising && !local.Perfect)
            {
                Vector2 prior = local.Count == 1 ? D5TowerStage.Foundation : local.Floors[local.Count-2];
                Storey(view,stage.Players,local.Count-1,stage.Target,local.Offcut,local.Block.x-prior.x,
                    ground - local.Count * h + 1900 * t * t,h);
            }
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
                    Box(x - 31, 35, 62, 34, PlayerColors[view], 3);
                    if (local.State == Phase.Moving) Box(x - 2, 70, 4, hang - 70, Ink);
                }
                float y = local.State == Phase.Missed ? landing + 1800 * t * t :
                    local.State == Phase.Falling ? Mathf.Lerp(hang, landing, t * t / (.34f * .34f)) : hang;
                Storey(view,stage.Players,local.Count,stage.Target,block,block.x-support.x,y,h);
            }
            DrawCounter(bounds, local.Perfect);
            if (local.Finished && !stage.AllFinished) Badge(bounds.width / 2, bounds.height / 2 + 405, Ivory);
        }
    }
}
