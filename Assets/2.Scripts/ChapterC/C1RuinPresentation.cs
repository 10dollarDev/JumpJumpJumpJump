using System;
using UnityEngine;
using static JumpJumpJumpJump.ChapterC.C1CrackedMoonRun;

namespace JumpJumpJumpJump.ChapterC
{
    internal sealed class C1RuinPresentation : IDisposable
    {
        private readonly Camera camera;
        private readonly SpriteRenderer vista;
        private readonly Transform goblin, course;
        private readonly Transform[] refills;
        private readonly Prop[] props, arrowProps;
        private readonly GoblinWalkAnimator walk;
        private readonly Vector3 cameraOrigin, goblinOrigin;
        private readonly AudioSource audio;
        private readonly AudioClip step, ring;
        private GUIStyle hudStyle;
        private Font font;

        private readonly struct Prop
        {
            internal readonly Transform Moving;
            internal readonly SpriteRenderer Field, Door, Lamp;
            internal Prop(Transform root)
            {
                Moving = root ? root.Find("Moving") : null;
                Field = Moving ? Moving.GetComponent<SpriteRenderer>() : null;
                Door = FindSprite(root, "Door");
                Lamp = FindSprite(root, "Lamp");
            }

            private static SpriteRenderer FindSprite(Transform root, string name)
                => root && root.Find(name) is Transform child ? child.GetComponent<SpriteRenderer>() : null;
        }

        internal C1RuinPresentation(Camera camera, SpriteRenderer vista, Transform goblin, Transform course,
            Transform[] obstacles, Transform[] highArrows, Transform[] refills)
        {
            this.camera = camera;
            this.vista = vista;
            this.goblin = goblin;
            this.course = course;
            this.refills = refills;
            props = Array.ConvertAll(obstacles, root => new Prop(root));
            arrowProps = Array.ConvertAll(highArrows, root => new Prop(root));
            cameraOrigin = camera ? camera.transform.position : Vector3.zero;
            goblinOrigin = goblin ? goblin.position : Vector3.right * 2f;
            if (goblin) walk = goblin.GetComponent<GoblinWalkAnimator>();
            if (course)
            {
                audio = course.gameObject.AddComponent<AudioSource>();
                audio.playOnAwake = false;
                step = MakeTone("Village footstep", .13f, false);
                ring = MakeTone("Ruin bell", .65f, true);
            }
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

        internal void Draw(float time, float descent, int passed, int recovered, Mistake mistake, float failAge, bool playing)
        {
            if (course) course.localPosition = Vector3.left * (Speed * time);
            float wrongRouteDrop = (mistake is Mistake.WrongMoon or Mistake.WrongStar) ? Mathf.Min(3f, failAge * failAge * 9) : 0;
            if (camera) camera.transform.position = cameraOrigin + Vector3.down * (descent + wrongRouteDrop);
            if (camera && vista && vista.sprite)
            {
                float blend = Mathf.Clamp01(descent / (Depth * .62f));
                Vector2 size = vista.sprite.bounds.size;
                float height = camera.orthographicSize * 2;
                vista.transform.position = new Vector3(cameraOrigin.x + 2.3f - time * .075f, cameraOrigin.y - descent * .42f, 5);
                vista.transform.localScale = new Vector3(height * Mathf.Max(camera.aspect, 1.4f) * 1.45f / size.x, (height + 3f) / size.y, 1);
                vista.color = new Color(1 - .58f * blend,.95f - .56f * blend,.99f - .50f * blend);
            }
            DrawGoblin(time, descent, playing);
            for (int i = 0; i < Mathf.Min(props.Length, Beats.Length); i++) DrawObstacle(props[i], Beats[i], time, i < passed);
            for (int i = 0; i < Mathf.Min(arrowProps.Length, HighArrows.Length); i++) DrawArrow(arrowProps[i], time - HighArrows[i]);
            for (int i = 0; i < refills.Length; i++)
            {
                if (!refills[i]) continue;
                refills[i].gameObject.SetActive(i >= recovered);
                refills[i].localPosition = Vector3.up * (Mathf.Sin(time * 4f + i) * .09f);
            }
        }

        private void DrawGoblin(float time, float descent, bool playing)
        {
            if (!goblin) return;
            goblin.gameObject.SetActive(time >= 1.05f);
            if (!goblin.gameObject.activeSelf) return;
            float join = 1 - Mathf.Clamp01((time - 1.05f) / .65f);
            float hop = 0;
            foreach (Beat beat in Beats)
            {
                if (beat.Kind == Obstacle.Plate || beat.Kind == Obstacle.Bell) continue;
                float progress = (time - beat.Time + .85f) / .84f;
                if (progress is > 0 and < 1) hop = Mathf.Sin(progress * Mathf.PI) * 1.6f;
            }
            goblin.position = goblinOrigin + new Vector3(join * 2.35f, hop + join * 2.35f - descent, 0);
            if (walk) walk.PresentStride(time * Speed, playing);
        }

        private static void DrawObstacle(Prop prop, Beat beat, float time, bool passed)
        {
            if (!prop.Moving) return;
            float age = time - beat.Time;
            switch (beat.Kind)
            {
                case Obstacle.Rock:
                    prop.Moving.gameObject.SetActive(age is >= -2.75f and <= 1.6f);
                    float fall = Mathf.Clamp01((age + 2.45f) / .99f);
                    float x = -age * (229f * Units - Speed);
                    prop.Moving.SetLocalPositionAndRotation(new Vector3(x, .62f + (1 - fall * fall) * 3.45f, 0),
                        Quaternion.Euler(0, 0, -age * 360));
                    break;
                case Obstacle.Gap:
                    prop.Moving.gameObject.SetActive(age < .35f);
                    float progress = Mathf.Clamp01((age + .57f) / .9f);
                    prop.Moving.SetLocalPositionAndRotation(Vector3.down * (progress * progress * 3.6f), Quaternion.Euler(0, 0, progress * 39));
                    break;
                case Obstacle.Arm:
                    prop.Moving.localRotation = Quaternion.Euler(0, 0, Mathf.Clamp(age * 210, -76, 76));
                    break;
                case Obstacle.Plate:
                case Obstacle.Bell:
                    if (prop.Door) prop.Door.enabled = !passed;
                    if (prop.Lamp) prop.Lamp.color = passed ? new Color(1f,.91f,.45f) : new Color(.6f,.38f,.29f);
                    if (beat.Kind == Obstacle.Bell)
                    {
                        float swing = passed && age < .9f ? Mathf.Sin((age + .2f) * 28) * 24 * (1 - Mathf.Clamp01(age / .9f)) : 0;
                        prop.Moving.localRotation = Quaternion.Euler(0, 0, swing);
                    }
                    else if (prop.Field) prop.Field.color = passed ? new Color(1,.99f,.66f) : Color.white;
                    break;
                case Obstacle.Arrow:
                    DrawArrow(prop, age);
                    break;
                case Obstacle.Mimic:
                    bool shake = age is > -1.55f and < -1.31f or > -.76f and < -.5f;
                    float leap = age is > -.42f and < .25f ? Mathf.Sin(((age + .42f) / .67f) * Mathf.PI) * .55f : 0;
                    prop.Moving.localPosition = new Vector3(shake ? Mathf.Sin(time * 66) * .08f : 0, leap + .4f, 0);
                    if (prop.Door) prop.Door.enabled = leap > .15f;
                    break;
            }
        }

        private static void DrawArrow(Prop prop, float age)
        {
            if (!prop.Moving) return;
            prop.Moving.gameObject.SetActive(age is >= -.93f and <= 1.23f);
            prop.Moving.localPosition = Vector3.left * (age * (400 * Units - Speed));
            if (prop.Lamp) prop.Lamp.color = age is > -1.36f and < -.93f ? new Color(1f,.82f,.47f) : new Color(.42f,.27f,.31f);
        }

        internal void PlayFeedback(bool bell)
        {
            if (audio) audio.PlayOneShot(bell ? ring : step, bell ? .38f : .46f);
        }

        private static AudioClip MakeTone(string name, float duration, bool bell)
        {
            const int rate = 16000;
            var samples = new float[Mathf.RoundToInt(rate * duration)];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)rate;
                float envelope = Mathf.Min(1, t * 180) * Mathf.Pow(1 - t / duration, 2.2f);
                samples[i] = envelope * (bell
                    ? .4f * Mathf.Sin(2 * Mathf.PI * 695 * t) + .22f * Mathf.Sin(2 * Mathf.PI * 1126 * t)
                    : .66f * Mathf.Sin(2 * Mathf.PI * (124 * t - 265 * t * t)));
            }
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        public void Dispose()
        {
            if (step) UnityEngine.Object.Destroy(step);
            if (ring) UnityEngine.Object.Destroy(ring);
            if (font) UnityEngine.Object.Destroy(font);
        }
    }
}
