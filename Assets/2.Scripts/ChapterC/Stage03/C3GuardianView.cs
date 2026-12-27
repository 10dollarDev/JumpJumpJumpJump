using UnityEngine;
using UnityEngine.UI;
using static JumpJumpJumpJump.ChapterC.C3GuardianRun;
using static JumpJumpJumpJump.ChapterC.C3GuardianStageController;

namespace JumpJumpJumpJump.ChapterC
{
    [RequireComponent(typeof(C3GuardianLayout))]
    public sealed class C3GuardianView : MonoBehaviour
    {
        [SerializeField] private Sprite[] running;
        [SerializeField] private Sprite jumping;
        [SerializeField] private Text objective;
        private Font combatFont;
        private SpriteRenderer chick;
        private Transform armor;
        private int lastHint = -1;
        private Sprite idle;
        private C3GuardianLayout layout;
        private Arena[] rooms;
        private Vector3 leftHome, rightHome;
        private int used;
        private readonly Color warning = new(1, .52f, .23f, .48f);
        private readonly Color flame = new(1, .31f, .08f);


        internal void Bind(Arena[] maps, SpriteRenderer actor)
        {
            layout = GetComponent<C3GuardianLayout>();
            rooms = maps;
            chick = actor;
            idle = actor.sprite;
            armor = layout.shell[0].transform.parent;
            combatFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 27);
            if (combatFont) objective.font = combatFont;
            leftHome = layout.leftHand.localPosition;
            rightHome = layout.rightHand.localPosition;
            Present(default);
        }

        internal Vector3 World(double x, double y) => layout.World(x, y);

        private void OnDestroy()
        {
            if (combatFont && Application.isPlaying) Destroy(combatFont);
        }

        private void LateUpdate()
        {
            if (!layout) return;
            Camera cam = layout.arenaCamera;
            // B4's fixed arena frame, including extra vertical room on narrow displays.
            cam.orthographicSize = Mathf.Max(20.72f, 35.2f / cam.aspect) * .5f;
        }

        internal void Present(Frame f)
        {
            bool core = f.Room == 2;
            Arena map = rooms[core ? 1 : 0];
            C3GuardianLayout.Room room = core ? layout.core : layout.armor;
            if (layout.armor.root.activeSelf == core)
            {
                layout.armor.root.SetActive(!core);
                layout.core.root.SetActive(core);
            }

            Vector2 feet = f.Tick == 0 ? map.Start : f.Feet;
            ChickAnimation.ShowSynced(chick, f.Tick != 0, f.Tick != 0 && f.Airborne, f.Tick, idle, running, jumping);
            chick.flipX = f.Left;
            chick.transform.position = World(feet.x, feet.y - 15) - chick.transform.TransformVector(chick.sprite.bounds.center);
            float lava = core ? f.Lava : (float)map.Floor;
            if (core)
            {
                layout.lava.transform.localPosition = new Vector3(600, -lava, 0);
                for (int i = 0; i < layout.monsters.Length; i++)
                {
                    SpriteRenderer m = layout.monsters[i];
                    bool visible = i < f.Monsters.Length && f.Monsters[i].y > 0;
                    m.enabled = visible;
                    if (visible) m.transform.position = World(f.Monsters[i].x, f.Monsters[i].y - 11.5);
                }
            }
            else foreach (Transform spike in layout.floorSpikes) spike.gameObject.SetActive(f.Armed);

            for (int i = 0; i < room.crystals.Length; i++)
            {
                bool intact = (f.Broken & (1 << i)) == 0;
                room.crystals[i].enabled = intact;
                if (core) room.shields[i].gameObject.SetActive(intact && !f.Open);
            }
            for (int i = 0; i < room.pickups.Length; i++) room.pickups[i].enabled = (f.Spent & (1 << i)) == 0;

            int oldCount = used;
            used = 0;
            Pose(f, core);
            Hint(f, core);
            if (f.Enraged && !f.Armed)
                foreach (float x in map.Spikes) Draw(layout.square, x, map.Floor - 14, 42, 28, warning);
            if (core && f.Pattern == Pattern.Flood && f.PatternTime < 2.5f)
                Draw(layout.square, (map.Left + map.Right) / 2, map.Rise, map.Right - map.Left, 4, warning);
            foreach (Vector4 fx in f.Effects) DrawAttack(fx, map, lava, f.Tick);
            for (int i = used; i < oldCount; i++) layout.effects[i].enabled = false;
        }

        private void Hint(Frame f, bool core)
        {
            int remaining = rooms[core ? 1 : 0].Gems.Length;
            for (int mask = f.Broken; mask != 0; mask >>= 1) remaining -= mask & 1;
            int alive = 0;
            foreach (Vector2 m in f.Monsters) if (m.y > 0) alive++;
            bool flood = f.Pattern == Pattern.Flood && f.PatternTime < 5;
            bool sweep = f.Pattern == Pattern.Sweep && f.PatternTime < 2.7f;
            int key = (int)f.Result * 100000 + f.Room * 10000 + remaining * 1000 + f.SpecialIn * 100 + alive * 10
                + (sweep ? 1 : 0) + (f.Open ? 2 : 0) + (flood ? 4 : 0);
            if (key == lastHint) return;
            lastHint = key;
            objective.enabled = f.Room > 0 && f.Result is (Outcome.Playing or Outcome.Transition);
            if (!objective.enabled) return;
            string goal;
            if (f.Result == Outcome.Transition) goal = "돌갑옷이 무너진다!  용암을 조심해!";
            else if (!core)
                goal = sweep ? "조준이 멈추면 점프해서 주먹을 피해!" : $"가로 주먹을 초록 결정으로 유도해!    ·    가로 주먹까지 {f.SpecialIn}번";
            else if (flood) goal = "용암이 차오른다!  위쪽 두 층으로 올라가!";
            else if (f.Open) goal = "보호막이 깨졌어!  파란 결정을 밟아!";
            else if (f.SpecialIn == 0) goal = alive > 0 ? $"몬스터를 위에서 밟아 보호막을 깨!    ·    남은 몬스터 {alive}마리" : "몬스터가 나타난다!";
            else goal = $"몬스터를 모두 밟으면 보호막이 깨져!    ·    소환까지 {f.SpecialIn}번";
            objective.text = $"{f.Room}페이즈    |    남은 결정 {remaining}    |    {goal}";
        }

        private void Pose(Frame f, bool core)
        {
            float t = f.PatternTime;
            float Pulse(float at, float width) => Mathf.Max(0, 1 - Mathf.Abs(t - at) / width);
            float impact = f.Pattern switch
            {
                Pattern.Spikes => Pulse(1, .65f),
                Pattern.Break => Pulse(1.8f, .5f),
                Pattern.Flood => Pulse(2.5f, .7f),
                _ => 0
            };
            float extend = f.Pattern == Pattern.Rocks ? Pulse(1.05f, .65f) * 300 : 0;
            float smash = f.Pattern == Pattern.Smash ? Mathf.Max(Pulse(1.25f, .5f), Pulse(3, .5f)) : 0;
            Vector3 drop = Vector3.down * (impact * 180 + smash * 36);
            layout.leftHand.localPosition = leftHome + Vector3.left * extend + drop;
            layout.rightHand.localPosition = rightHome + Vector3.right * extend + drop;
            float collapse = f.Pattern == Pattern.Break ? Mathf.InverseLerp(1.8f, 2.65f, t) : core ? 1 : 0;
            armor.localPosition = Vector3.down * (collapse * collapse * 650);
            armor.localRotation = Quaternion.Euler(0, 0, collapse * 37);
            foreach (SpriteRenderer piece in layout.shell) piece.enabled = !core;
            layout.heart.SetActive(core);
            layout.statue.localPosition = new Vector3(600, -350 - impact * 16, 0);
            if (f.Result == Outcome.Transition)
            {
                float cover = Mathf.Clamp01(1 - Mathf.Abs(t - 2.65f) / .84f);
                if (cover > 0)
                {
                    Draw(layout.square, 600, 350, 1200, 700, new Color(.12f, .14f, .18f, cover));
                    for (int i = 0; i < 22; i++)
                        Draw(layout.boulder, (i * 173) % 1200, (i * 119 + t * 245) % 800 - 55,
                            82, 77, new Color(.56f, .61f, .65f, cover), i * 41 + t * 120);
                }
            }
            foreach (SpriteRenderer eye in layout.eyes) eye.color = core ? new Color(1, .48f, .14f) : new Color(.55f, .88f, .81f);
        }

        private void Draw(Sprite sprite, double x, double y, double width, double height, Color color, float rotation = 0)
        {
            SpriteRenderer r = layout.effects[used++];
            r.enabled = true;
            r.sprite = sprite;
            r.color = color;
            r.transform.position = World(x, y);
            r.transform.localRotation = Quaternion.Euler(0, 0, rotation);
            r.transform.localScale = new Vector3((float)width / sprite.bounds.size.x, (float)height / sprite.bounds.size.y, 1);
            r.transform.position -= r.transform.TransformVector(sprite.bounds.center);
        }

        // The fist sprite points down. Swap its pre-rotation dimensions to keep the 78 x 50 hitbox.
        private void DrawSweep(double x, double y, float direction, Color color)
            => Draw(layout.fist, x, y, 50, 78, color, direction > 0 ? 90 : -90);

        private void DrawAttack(Vector4 fx, Arena map, float lava, int tick)
        {
            float x = fx.x, y = fx.y, value = fx.w;
            Kind kind = (Kind)Mathf.Abs((int)fx.z);
            Color alert = warning;
            alert.a += .17f * Mathf.Sin(tick * .32f);
            float edge = (float)(value < 0 ? map.Left : map.Right);
            double width = map.Right - map.Left, center = (map.Left + map.Right) / 2;
            if (fx.z < 0)
            {
                switch (kind)
                {
                    case Kind.Smash:
                        Draw(layout.square, x, y - 13, 84, 26, alert);
                        Draw(layout.spike, x, y - 43, 18, 22, Color.yellow, 180);
                        if (value < .22f) Draw(layout.fist, x, y - 11.5f - 64 * value / .22f, 78, 23, Color.white);
                        break;
                    case Kind.Sweep:
                        bool locked = value > 0;
                        Draw(layout.square, center, y, width, locked ? 5 : 2, locked ? new Color(1, .25f, .18f) : Color.yellow);
                        DrawSweep(x < 0 ? map.Left : map.Right, y, -x, locked ? Color.red : Color.yellow);
                        break;
                    case Kind.Arrow:
                        Draw(layout.square, center, y, width, 10, alert);
                        Draw(layout.spike, edge - value * 16, y, 22, 21, Color.yellow, value * 90);
                        break;
                    case Kind.Rock: Draw(layout.round, edge, y, 56, 56, alert); break;
                    case Kind.Spike:
                        Draw(layout.square, x, (map.Top + lava) / 2, 3, lava - map.Top, alert);
                        Draw(layout.spike, x, map.Top + 19, 24, 38, new Color(1, .24f, .16f), 180);
                        break;
                    case Kind.Fire: Draw(layout.square, x, lava - value / 2, 38, value, alert); break;
                    case Kind.Summon:
                        foreach (Vector2 p in map.Spawns) Draw(layout.round, p.x, p.y - 14, 46, 46, alert);
                        break;
                }
                return;
            }
            switch (kind)
            {
                case Kind.Smash: Draw(layout.fist, x, y - 11.5, 78, 23, Color.white); break;
                case Kind.Sweep: DrawSweep(x, y, value, Color.white); break;
                case Kind.Arrow:
                    Draw(layout.square, x, y, 46, 6, new Color(1, .85f, .52f));
                    Draw(layout.spike, x + Mathf.Sign(value) * 17, y, 13, 13, Color.white, -Mathf.Sign(value) * 90);
                    break;
                case Kind.Rock: Draw(layout.boulder, x, y, 36, 36, Color.white, -tick * 6); break;
                case Kind.Spike: Draw(layout.spike, x, y + 16.5, 20, 33, new Color(1, .62f, .5f), 180); break;
                case Kind.Fire: Draw(layout.round, x, y, 32, 32, flame); break;
                case Kind.Plume:
                    Draw(layout.square, x, (lava + y - 12) / 2, 40, Mathf.Max(15, lava - y + 12), flame);
                    break;
            }
        }
    }
}
