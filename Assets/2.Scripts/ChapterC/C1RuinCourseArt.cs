using UnityEngine;
using static JumpJumpJumpJump.ChapterC.C1CrackedMoonRun;

namespace JumpJumpJumpJump.ChapterC
{
    [DisallowMultipleComponent]
    public sealed class C1RuinCourseArt : MonoBehaviour
    {
        [SerializeField] private Transform tunnel, club;
        [SerializeField] private SpriteRenderer[] decks, bridgeTails, plates, volley, spikes;
        [SerializeField] private SpriteRenderer door, shaft, surfaceRock, tunnelRock, diagonalArrow, fallingRock;
        [SerializeField] private SpriteRenderer diagonalSignal;
        [SerializeField] private SpriteRenderer[] volleySignals;
        [SerializeField] private SpriteRenderer[] refills;
        [SerializeField] private SpriteRenderer spikeWarning, fallingRockWarning, clubWarning;
        private static readonly Color Inactive = new(.63f, .64f, .91f);
        private static readonly Color Active = new(1f, .86f, .49f);

        internal void Draw(float x, int dropTick, float descent, byte activated, byte recovered)
        {
            for (int i = 0; i < refills.Length; i++) refills[i].enabled = i >= recovered;
            for (int i = 0; i < Bridges.Length; i++)
            {
                bool demo = GoblinBridgeOpen(x, Bridges[i].Plate);
                decks[i].enabled = IsSet(activated, i) || demo;
                DrawBridgeTail(i, demo ? GoblinBridgeX(i, x) : x);
                plates[i].color = decks[i].enabled ? Active : Inactive;
            }
            for (int i = 0; i < Pads.Length; i++) plates[i + 2].color = IsSet(activated, i + 2) ? Active : Inactive;
            door.enabled = (activated & 12) != 12;
            surfaceRock.enabled = x < 555;
            PlaceRock(surfaceRock, SurfaceRockX(x), SurfaceRockBottom(x), Mathf.Max(0, x - 110));
            shaft.enabled = dropTick >= 0 && descent < Depth;
            tunnel.gameObject.SetActive(dropTick >= 0);
            if (dropTick < 0) return;

            float entry = dropTick * PixelsPerTick;
            float d = x - entry;
            tunnel.localPosition = new Vector3(entry * Units, -Depth, 0);
            tunnelRock.gameObject.SetActive(d < 240);
            PlaceRock(tunnelRock, TunnelRockX(d), TunnelRockBottom(d), d);
            DrawProjectile(diagonalArrow, d is >= 215 and < 375, DiagonalArrowX(d), DiagonalArrowY(d), 6);
            DrawSignal(diagonalSignal, d - 215);
            DrawHazardWarning(spikeWarning, d, SpikeRise - 75, SpikeStart + 18);
            DrawHazardWarning(fallingRockWarning, d, 940, 1128);
            DrawHazardWarning(clubWarning, d, 1245, 1365);
            float rise = Mathf.Clamp01((d - SpikeRise) / 62);
            for (int i = 0; i < spikes.Length; i++)
            {
                var renderer = spikes[i];
                renderer.enabled = rise > 0;
                renderer.transform.localPosition = Point(SpikeStart + 10 + i * 22, 14.5f * rise);
                Resize(renderer, 20, 29 * rise);
            }
            for (int i = 0; i < volley.Length; i++)
            {
                var shot = Volley[i];
                DrawProjectile(volley[i], Mathf.Abs(d - shot.Cross) < 78, VolleyX(d, shot.Cross), VolleyY(d, shot.Cross, shot.Y), 2);
                DrawSignal(volleySignals[i], d - (shot.Cross - 78));
            }
            fallingRock.gameObject.SetActive(d < 1260);
            PlaceRock(fallingRock, FallingRockX(d), FallingRockBottom(d), Mathf.Max(0, d - 1128));
            club.localRotation = Quaternion.Euler(0, 0, ClubAngle(d) * Mathf.Rad2Deg);
        }

        private void DrawBridgeTail(int index, float crossingX)
        {
            var tail = bridgeTails[index];
            float offset = crossingX - BridgeLip(index);
            float fall = Mathf.Clamp01(offset / 68f);
            bool warning = offset >= -BridgeWarningDistance(index) && offset < 0;
            tail.enabled = decks[index].enabled && fall < 1f;
            tail.color = warning
                ? Color.Lerp(new Color(.93f, .84f, .69f), new Color(1.45f, 1.05f, .68f), .5f + .5f * Mathf.Sin(crossingX * .18f))
                : new Color(.92f, .92f, 1f);
            float shake = warning ? Mathf.Sin(crossingX * .55f) * 2f : 0f;
            tail.transform.localPosition = Point(BridgeLip(index) + BridgeTailLength / 2, -9 + shake - 104 * fall * fall);
            tail.transform.localRotation = Quaternion.Euler(0, 0, -26 * fall);
        }

        private static void PlaceRock(SpriteRenderer rock, float x, float bottom, float rotation)
        {
            rock.transform.localPosition = Point(x, bottom + 24);
            rock.transform.localRotation = Quaternion.Euler(0, 0, rotation * 2.4f);
        }

        private static void DrawSignal(SpriteRenderer signal, float fromLaunch)
        {
            signal.color = fromLaunch is >= -92 and <= 8 ? new Color(1f, .84f, .38f) : new Color(.43f, .32f, .31f);
        }

        private static void DrawHazardWarning(SpriteRenderer marker, float distance, float start, float end)
        {
            marker.enabled = distance >= start && distance < end;
            marker.color = new Color(1f, .62f, .27f, .52f + .34f * (.5f + .5f * Mathf.Sin(distance * .16f)));
        }

        private static void DrawProjectile(SpriteRenderer renderer, bool active, float x, float y, float angle)
        {
            renderer.enabled = active;
            renderer.transform.localPosition = Point(x + 16, y);
            renderer.transform.localRotation = Quaternion.Euler(0, 0, angle);
        }

        private static Vector3 Point(float x, float y) => new(x * Units, y * Units, 0);

        private static void Resize(SpriteRenderer renderer, float width, float height)
        {
            Vector2 size = renderer.sprite.bounds.size;
            renderer.transform.localScale = new Vector3(width * Units / size.x, height * Units / size.y, 1);
        }

    }
}
