using System;
using UnityEngine;
using static JumpJumpJumpJump.ChapterC.C1CrackedMoonRun;

namespace JumpJumpJumpJump.ChapterC
{
    internal sealed class C1RuinPresentation : IDisposable
    {
        private readonly Camera camera;
        private readonly SpriteRenderer vista, undergroundVista;
        private readonly Transform goblin, course;
        private readonly C1RuinCourseArt geometry;
        private readonly GoblinWalkAnimator walk;
        private readonly Vector3 cameraOrigin, goblinOrigin;
        private GUIStyle hudStyle;
        private Font font;
        private float lastX, lastHeight, followerHeight;

        internal C1RuinPresentation(Camera camera, SpriteRenderer vista, SpriteRenderer undergroundVista,
            Transform goblin, Transform course)
        {
            this.camera = camera;
            this.vista = vista;
            this.undergroundVista = undergroundVista;
            this.goblin = goblin;
            this.course = course;
            cameraOrigin = camera ? camera.transform.position : Vector3.zero;
            goblinOrigin = goblin ? goblin.position : Vector3.right * 2f;
            if (goblin) walk = goblin.GetComponent<GoblinWalkAnimator>();
            if (course) geometry = course.GetComponent<C1RuinCourseArt>();
        }

        internal GUIStyle HudStyle
        {
            get
            {
                if (hudStyle != null) return hudStyle;
                font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Arial" }, 17);
                hudStyle = new GUIStyle(GUI.skin.label)
                {
                    font = font, fontSize = Mathf.Clamp(Screen.width / 65, 13, 18), alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(1f,.91f,.78f) }
                };
                return hudStyle;
            }
        }

        internal void Draw(float tick, int dropTick, float height, byte activated, byte recovered, bool playing)
        {
            float x = DistanceAt(tick, dropTick);
            float descent = DropOffset(tick, dropTick);
            if (course) course.localPosition = Vector3.left * (x * Units);
            if (camera)
            {
                camera.transform.position = cameraOrigin + Vector3.down * descent;
                float blend = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(Depth * .12f, Depth * .78f, descent));
                DrawVista(vista, 2.2f - x * .00042f, descent, 1);
                DrawVista(undergroundVista, 1.6f - Mathf.Max(0, x - Moon) * .001f, descent, blend);
            }
            geometry?.Draw(x, dropTick, descent, activated, recovered);
            DrawGoblin(x, tick, dropTick, descent, height, playing);
        }

        private void DrawVista(SpriteRenderer layer, float drift, float descent, float opacity)
        {
            if (!layer || !layer.sprite) return;
            const float verticalParallax = .16f;
            float height = camera.orthographicSize * 2;
            Vector2 size = layer.sprite.bounds.size;
            float scale = Mathf.Max((height * camera.aspect + 7f) / size.x, (height + 2 * Depth * verticalParallax) / size.y);
            float yOffset = layer == undergroundVista ? (Depth - descent) * verticalParallax : -1.55f - descent * .04f;
            layer.transform.position = new Vector3(cameraOrigin.x + drift, camera.transform.position.y + yOffset, 5);
            layer.transform.localScale = new Vector3(scale, scale, 1);
            float tint = layer == undergroundVista ? .73f : 1f;
            layer.color = new Color(tint, tint, tint, opacity);
        }

        private void DrawGoblin(float x, float tick, int dropTick, float descent, float height, bool playing)
        {
            if (!goblin) return;
            goblin.gameObject.SetActive(x >= 110);
            if (!goblin.gameObject.activeSelf) return;
            float relativeX = 74;
            float lift = 0;
            bool move = playing;
            if (dropTick >= 0)
            {
                float dropAge = tick - dropTick;
                relativeX = Mathf.Lerp(Moon - x, -66, Mathf.InverseLerp(44, 110, dropAge));
                float npcDescent = DropOffset(tick - 15, dropTick);
                if (x <= lastX) followerHeight = 0;
                else
                {
                    float delay = 66 / 180f;
                    if (height > 4 && lastHeight <= 4) followerHeight = -delay;
                    if (followerHeight < .74f) followerHeight += (x - lastX) / 180;
                }
                if (followerHeight is > 0 and < .74f)
                    lift = Mathf.Sin(followerHeight / .74f * Mathf.PI) * 70;
                dropAge = npcDescent / Units;
                lift -= dropAge;
                move &= descent >= Depth;
            }
            else if (x < 218)
            {
                relativeX = Mathf.Lerp(212 - x, 74, Mathf.InverseLerp(138, 218, x));
            }
            else if (x < 510)
            {
                lift = Mathf.Clamp01(1 - Mathf.Pow((x - 456) / 65, 2)) * 77;
            }
            else if (x >= Gate + 45)
            {
                relativeX = 3300 - x;
                move = false;
            }
            else
            {
                for (int i = 0; i < Bridges.Length; i++)
                {
                    var bridge = Bridges[i];
                    float d = x - bridge.Plate;
                    if (d < -350 || x > bridge.Right + 26) continue;
                    if (d < -305)
                        relativeX = Mathf.Lerp(bridge.Plate - 276, bridge.Plate - 113, Mathf.InverseLerp(-350, -305, d)) - x;
                    else if (d < GoblinBridgeStart)
                    {
                        float t = Mathf.InverseLerp(-305, GoblinBridgeStart, d);
                        relativeX = Mathf.Lerp(bridge.Plate - 113, bridge.Plate, t) - x;
                        lift = Mathf.Sin(t * Mathf.PI) * 69;
                    }
                    else
                    {
                        float end = bridge.Right + 26;
                        float npcX = d < GoblinBridgeEnd ? GoblinBridgeX(i, x) : Mathf.Max(end, x + 74);
                        relativeX = npcX - x;
                        float t = Mathf.InverseLerp(BridgeDemoJump(i), bridge.Right + 18, npcX);
                        if (t is > 0 and < 1) lift = Mathf.Sin(t * Mathf.PI) * 77;
                    }
                    break;
                }
            }
            lastX = x;
            lastHeight = height;
            goblin.position = new Vector3(relativeX * Units, goblinOrigin.y + lift * Units, goblinOrigin.z);
            if (walk) walk.PresentStride(x * Units, move && lift < 8);
        }

        public void Dispose()
        {

            if (font) UnityEngine.Object.Destroy(font);
        }
    }
}
