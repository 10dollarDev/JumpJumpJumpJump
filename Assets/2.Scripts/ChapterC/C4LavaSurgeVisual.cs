using UnityEngine;
using static JumpJumpJumpJump.ChapterC.C4MinecartRun;

namespace JumpJumpJumpJump.ChapterC
{
    internal sealed class C4LavaSurgeVisual
    {
        private const int BackColumns = 33, FaceColumns = 17, CurlColumns = 21, ContactColumns = 13, Bands = 6, Splashes = 6;
        private const int FaceStart = BackColumns * Bands;
        private const int RimStart = FaceStart + FaceColumns * Bands;
        private const int SplashStart = RimStart + (BackColumns + CurlColumns - 1) * Bands;
        private const int ContactStart = SplashStart + Splashes * 4;
        private static readonly float[] BandHeight = { 0f, .29f, .39f, .68f, .88f, 1f };
        private static readonly Color32[] BodyColors =
        {
            new(123, 27, 30, 255), new(166, 32, 24, 255), new(179, 36, 22, 255),
            new(195, 45, 21, 255), new(218, 55, 22, 255), new(226, 61, 22, 255)
        };
        private static readonly Color32[] LipColors =
        {
            new(226, 61, 22, 255), new(238, 81, 22, 255), new(255, 130, 30, 255),
            new(255, 186, 55, 255), new(249, 113, 24, 255), new(176, 35, 27, 255)
        };
        private static readonly Color32[] ContactColors =
        {
            new(225, 56, 14, 0), new(234, 77, 14, 0), new(244, 92, 18, 12),
            new(255, 114, 23, 55), new(255, 169, 38, 205), new(255, 249, 166, 255)
        };
        private static readonly Color32[] ContactEdgeColors =
        {
            new(225, 56, 14, 0), new(234, 77, 14, 20), new(244, 92, 18, 63),
            new(255, 142, 23, 165), new(255, 192, 58, 245), new(255, 249, 166, 255)
        };

        private readonly GameObject surface;
        private readonly MeshRenderer waveRenderer;
        private readonly int crestOrder;
        private readonly Mesh mesh;
        private readonly Material material;
        private readonly Vector3[] vertices = new Vector3[ContactStart + ContactColumns * Bands];
        private readonly Color32[] colors = new Color32[ContactStart + ContactColumns * Bands];

        internal C4LavaSurgeVisual(SpriteRenderer crest, Shader shader)
        {
            surface = new GameObject("Curling lava surge", typeof(MeshFilter), typeof(MeshRenderer));
            surface.transform.SetParent(crest.transform.parent, false);
            waveRenderer = surface.GetComponent<MeshRenderer>();
            material = new Material(shader);
            waveRenderer.sharedMaterial = material;
            waveRenderer.sortingLayerID = crest.sortingLayerID;
            crestOrder = crest.sortingOrder;

            mesh = new Mesh { name = "Lava surge body and falling lip" };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            int segments = 2 * (BackColumns - 1) + FaceColumns - 1 + CurlColumns - 1 + ContactColumns - 1;
            var triangles = new int[(segments * (Bands - 1) + Splashes) * 6];
            int index = 0;
            AddStrip(0, BackColumns);
            AddStrip(FaceStart, FaceColumns);
            AddStrip(RimStart, BackColumns + CurlColumns - 1);
            for (int i = 0; i < Splashes; i++)
            {
                int v = SplashStart + i * 4;
                AddQuad(v, v + 1, v + 2, v + 3);
            }
            AddStrip(ContactStart, ContactColumns);
            mesh.triangles = triangles;
            surface.GetComponent<MeshFilter>().sharedMesh = mesh;
            Hide();

            void AddStrip(int start, int columns)
            {
                for (int column = 1; column < columns; column++)
                    for (int band = 0; band < Bands - 1; band++)
                    {
                        int a = start + (column - 1) * Bands + band;
                        AddQuad(a, a + 1, a + Bands + 1, a + Bands);
                    }
            }

            void AddQuad(int a, int b, int c, int d)
            {
                triangles[index++] = a;
                triangles[index++] = b;
                triangles[index++] = c;
                triangles[index++] = a;
                triangles[index++] = c;
                triangles[index++] = d;
            }
        }

        internal void Draw(float x, float height, float gap, float pursuingLavaX, float time, bool showContact)
        {
            float floor = WaveSurface(x);
            float fold = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, 1.1f, gap));
            float collapse = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.4f, -3.4f, gap));
            var shoulder = new Vector2(Mathf.Lerp(-1.28f, -1.62f, collapse), height * Mathf.Lerp(2.42f, 1.30f, collapse));
            var tip = new Vector2(SurgeHalfWidth + Mathf.Lerp(-.46f, .02f, fold),
                height * (Mathf.Lerp(2.03f, .93f, fold) - collapse * .79f));
            float rimDepth = height * Mathf.Lerp(.94f, .72f, collapse);
            Vector2 innerShoulder = shoulder - Vector2.up * rimDepth;
            float opacity = Mathf.Clamp01(height * 3.7f) * (showContact ? .78f : 1f);
            surface.transform.position = new Vector3(x, floor, 0f);
            waveRenderer.sortingOrder = showContact ? crestOrder - 1 : crestOrder + 1;

            const float bodyBottom = -6.8f;
            const float bottomSetback = 1.7f;
            var tail = new Vector2(Mathf.Min(-9.8f, pursuingLavaX - x - 1.1f), 0f);
            for (int column = 0; column < BackColumns; column++)
            {
                float t = column / (BackColumns - 1f);
                Vector2 top = Cubic(tail, new Vector2(tail.x * .60f, .08f * height),
                    shoulder - new Vector2(1.95f, height * .88f), shoulder, t);
                float ripple = Mathf.Sin(top.x * 2.5f - time * 13f) * .11f * (1f - t) * Mathf.Sin(t * Mathf.PI);
                top.y += (WaveSurface(x + top.x) - floor) * (1f - t * t) + ripple;
                var inner = top - Vector2.up * (rimDepth * (.48f + .52f * t));
                float alpha = opacity * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(tail.x, tail.x + 3.2f, top.x));
                WriteColumn(column * Bands, new Vector2(top.x - bottomSetback * t, bodyBottom), inner, BodyColors, alpha);
                WriteColumn(RimStart + column * Bands, inner, top, LipColors, alpha);
            }

            float toe = Mathf.Lerp(-.34f, tip.x + .38f, collapse);
            var wash = new Vector2(toe, -.38f);
            for (int column = 0; column < FaceColumns; column++)
            {
                float t = column / (FaceColumns - 1f);
                Vector2 top = Cubic(innerShoulder, innerShoulder - new Vector2(.6f, .58f * height),
                    wash - new Vector2(.93f, .07f), wash, t);
                var bottom = new Vector2(Mathf.Lerp(shoulder.x - bottomSetback, toe, t),
                    Mathf.Lerp(bodyBottom, wash.y, t * (2f - t)));
                WriteColumn(FaceStart + column * Bands, bottom, top, BodyColors, opacity);
            }

            // The curl continues the same ribbon that feeds it from behind.
            Vector2 arch = shoulder + new Vector2(1.78f, height * .81f);
            var bend = new Vector2(tip.x + Mathf.Lerp(.15f, .84f, fold), Mathf.Lerp(shoulder.y, tip.y, .42f));
            for (int column = 1; column < CurlColumns; column++)
            {
                float t = column / (CurlColumns - 1f);
                Vector2 top = Cubic(shoulder, arch, bend, tip, t);
                Vector2 inner = Cubic(innerShoulder, arch - new Vector2(.25f, rimDepth),
                    bend - new Vector2(.62f, rimDepth * .55f), tip - new Vector2(.21f, .1f * height), t);
                WriteColumn(RimStart + (BackColumns + column - 1) * Bands, inner, top, LipColors, opacity);
            }

            for (int i = 0; i < Splashes; i++)
            {
                float phase = Mathf.Repeat(time * (1.9f + i * .16f) + i * .37f, 1f);
                float flow = fold * (1f - collapse);
                float fall = phase * phase * .69f;
                var center = new Vector2(tip.x - .31f + i * .085f - .16f * phase, tip.y - fall - .07f);
                float radius = height * (.032f + (i % 3) * .014f);
                int v = SplashStart + i * 4;
                vertices[v] = center + Vector2.left * radius;
                vertices[v + 1] = center + Vector2.up * radius * 1.45f;
                vertices[v + 2] = center + Vector2.right * radius;
                vertices[v + 3] = center - Vector2.up * radius * 1.45f;
                for (int corner = 0; corner < 4; corner++)
                    colors[v + corner] = WithOpacity(LipColors[corner % 2 + 2], opacity * flow * (1f - phase));
            }

            DrawContactBand(x, height, floor, showContact);

            mesh.vertices = vertices;
            mesh.colors32 = colors;
            mesh.RecalculateBounds();
            if (!surface.activeSelf) surface.SetActive(true);
        }

        private void DrawContactBand(float x, float height, float floor, bool visible)
        {
            float opacity = visible ? Mathf.Clamp01(height / .28f) : 0f;
            for (int column = 0; column < ContactColumns; column++)
            {
                float localX = Mathf.Lerp(-SurgeHalfWidth, SurgeHalfWidth, (float)column / (ContactColumns - 1));
                float top = SurgeContactTop(x + localX, height) - floor;
                Color32[] palette = column == 0 || column == ContactColumns - 1 ? ContactEdgeColors : ContactColors;
                WriteColumn(ContactStart + column * Bands, new Vector2(localX, top - .54f),
                    new Vector2(localX, top), palette, opacity);
            }
        }

        private void WriteColumn(int start, Vector2 bottom, Vector2 top, Color32[] palette, float opacity)
        {
            for (int band = 0; band < Bands; band++)
            {
                vertices[start + band] = Vector2.Lerp(bottom, top, BandHeight[band]);
                colors[start + band] = WithOpacity(palette[band], opacity);
            }
        }

        private static Vector2 Cubic(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
        {
            Vector2 ab = Vector2.Lerp(a, b, t), bc = Vector2.Lerp(b, c, t), cd = Vector2.Lerp(c, d, t);
            return Vector2.Lerp(Vector2.Lerp(ab, bc, t), Vector2.Lerp(bc, cd, t), t);
        }

        private static Color32 WithOpacity(Color32 color, float opacity)
        {
            color.a = (byte)(color.a * opacity);
            return color;
        }

        internal void Hide()
        {
            if (surface.activeSelf) surface.SetActive(false);
        }

        internal void Destroy()
        {
            if (surface) Object.Destroy(surface);
            if (mesh) Object.Destroy(mesh);
            if (material) Object.Destroy(material);
        }
    }
}
