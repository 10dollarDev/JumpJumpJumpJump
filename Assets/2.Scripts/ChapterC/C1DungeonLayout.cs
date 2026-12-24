using System;
using System.Collections.Generic;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    public enum C1Prop
    {
        IntroWarn, IntroRest, IntroAttack, IntroOrb, Hawk,
        HallSpike, HallArrow1, HallArrow2, HallTrap, HallCeiling,
        ColorEntry, ColorEntryTrigger, ColorExit, ColorCeiling, ColorAfterCeiling,
        ColorRed, ColorBlue, ColorYellow, ColorGreen,
        QuietStart, QuietEnd, QuietEntranceCeiling, QuietCeiling, QuietAfterCeiling,
        QuietSpike1, QuietSpike2, QuietArrow, Golem, QuietWall,
        GasCeiling, GasAfterCeiling, GasButtonTop, GasButtonBottom,
        GasSpike1, GasSpike2, GasSpike3, GasSpike4, GasSpike5,
        GasFork1, GasFork2, GasFork1UpperWall, GasFork1LowerWall, GasFork2UpperWall, GasFork2LowerWall,
        GasArrow1, GasArrowHigh, GasArrowFinal, GasDialogueGate, GasRefill1, GasRefill2, GasCloud,
        SlopeStart, SlopeEnd, SlopeCeilingStart, SlopeFront, SlopeRear, SlopeRock, SlopeDoor,
        FinalRampStart, FinalRampEnd, FinalUpperStart, FinalUpperEnd,
        FinalMiddleStart, FinalMiddleEnd, FinalLowerStart, FinalLowerEnd,
        FinalWall, FinalDoorUpper = 68, FinalDoorMiddle, FinalDoorLower,
        FinalCeiling, HiddenDoor, FinalRefill,
        Bridge1Start, Bridge1Spike, Bridge1Wait, Bridge1Low, Bridge1High,
        Bridge2Start, Bridge2Spike, Bridge2Wait, Bridge2Low, Bridge2High,
        Bridge3Start, Bridge3Spike, Bridge3Wait, Bridge3Low, Bridge3High,
        Bridge4Start, Bridge4Spike, Bridge4Wait, Bridge4Low, Bridge4High,
        Bridge5Start, Bridge5Spike, Bridge5Wait, Bridge5Low, FinalRetryRefill,
        Bridge1SecondSpike, Bridge2SecondSpike, Bridge3SecondSpike, Bridge4SecondSpike, Bridge5SecondSpike, GasFork1Ceiling,
        HallPersonalRefill, GasFork2Ceiling, Bridge3SecondRefill, Bridge4SecondRefill,
        Bridge1SecondRefill, Bridge2SecondRefill, Bridge5SecondRefill
    }

    /// <summary>References the actual placed course objects and their collision geometry.</summary>
    public sealed class C1DungeonLayout : MonoBehaviour
    {
        public const float Unit = .035f;
        internal float HorizontalUnit => Unit * Mathf.Abs(transform.lossyScale.x);
        internal float VerticalUnit => Unit * Mathf.Abs(transform.lossyScale.y);

        [Serializable]
        public sealed class SectionLink
        {
            public string title;
            public Transform origin;
            public Transform end;
        }

        [Serializable]
        public sealed class PropLink
        {
            public C1Prop id;
            public int section;
            public Transform actor;
            public Collider2D collision;
        }

        [SerializeField] private SectionLink[] sections = Array.Empty<SectionLink>();
        [SerializeField] private PropLink[] props = Array.Empty<PropLink>();

        private Dictionary<C1Prop, PropLink> links;
        internal int SectionCount => sections.Length;
        internal SectionLink Section(int index) => sections[index];

        public void Configure(SectionLink[] courseSections, PropLink[] courseProps)
        {
            sections = courseSections;
            props = courseProps;
            links = null;
        }

        internal PropLink Get(C1Prop id)
        {
            if (links == null)
            {
                links = new Dictionary<C1Prop, PropLink>();
                foreach (PropLink link in props)
                    if (link != null && link.actor) links.Add(link.id, link);
            }
            return links[id];
        }

        internal Vector3 World(int section, float x, float y, float z = 0)
        {
            Vector3 origin = sections[section].origin.position;
            return origin + new Vector3(x * HorizontalUnit, y * VerticalUnit, z);
        }

        internal Vector2 Local(int section, Vector3 position)
        {
            Vector3 offset = position - sections[section].origin.position;
            return new Vector2(offset.x / HorizontalUnit, offset.y / VerticalUnit);
        }

        internal C1DungeonCourse ReadCourse()
        {
            if (sections.Length != 7) throw new InvalidOperationException("C1 requires seven authored dungeon sections.");
            var lengths = new float[sections.Length];
            for (int i = 0; i < sections.Length; i++)
            {
                if (!sections[i].origin || !sections[i].end)
                    throw new InvalidOperationException("C1 section is missing its origin or end marker.");
                lengths[i] = Local(i, sections[i].end.position).x;
            }

            var geometry = new Dictionary<C1Prop, Rect>();
            foreach (C1Prop id in Enum.GetValues(typeof(C1Prop)))
            {
                PropLink link = Get(id);
                if (link.collision)
                {
                    Bounds bounds = link.collision.bounds;
                    Vector2 min = Local(link.section, bounds.min);
                    Vector2 max = Local(link.section, bounds.max);
                    geometry.Add(id, Rect.MinMaxRect(min.x, min.y, max.x, max.y));
                }
                else
                {
                    Vector2 point = Local(link.section, link.actor.position);
                    geometry.Add(id, new Rect(point.x, point.y, 0, 0));
                }
            }
            return new C1DungeonCourse(lengths, geometry);
        }
    }

    internal sealed class C1DungeonCourse
    {
        internal readonly float[] Length;
        private readonly Dictionary<C1Prop, Rect> geometry;

        internal C1DungeonCourse(float[] length, Dictionary<C1Prop, Rect> geometry)
        {
            Length = length;
            this.geometry = geometry;
        }

        internal Rect Box(C1Prop prop) => geometry[prop];
        internal float X(C1Prop prop) => geometry[prop].center.x;
        internal float Y(C1Prop prop) => geometry[prop].center.y;

        internal static readonly C1Prop[] ColorButtons =
            { C1Prop.ColorRed, C1Prop.ColorBlue, C1Prop.ColorYellow, C1Prop.ColorGreen };
        internal static readonly C1Prop[] GasSpikes =
            { C1Prop.GasSpike1, C1Prop.GasSpike2, C1Prop.GasSpike3, C1Prop.GasSpike4, C1Prop.GasSpike5 };
        internal static readonly C1Prop[] GasForks = { C1Prop.GasFork1, C1Prop.GasFork2 };
        internal static readonly C1Prop[] QuietSpikes = { C1Prop.QuietSpike1, C1Prop.QuietSpike2 };
        internal static readonly C1Prop[] Refills =
        {
            C1Prop.Bridge1Low, C1Prop.Bridge1High, C1Prop.Bridge2Low, C1Prop.Bridge2High,
            C1Prop.Bridge3Low, C1Prop.Bridge3High, C1Prop.Bridge4Low, C1Prop.Bridge4High,
            C1Prop.Bridge5Low, C1Prop.FinalRetryRefill, C1Prop.GasRefill1, C1Prop.GasRefill2, C1Prop.FinalRefill,
            C1Prop.HallPersonalRefill, C1Prop.Bridge3SecondRefill, C1Prop.Bridge4SecondRefill,
            C1Prop.Bridge1SecondRefill, C1Prop.Bridge2SecondRefill, C1Prop.Bridge5SecondRefill
        };

        internal static C1Prop BridgeProp(int section, int index)
            => (C1Prop)((int)C1Prop.Bridge1Start + (section - 1) * 5 + index);

        internal static C1Prop BridgeSecondSpike(int section)
            => (C1Prop)((int)C1Prop.Bridge1SecondSpike + section - 1);

        internal static JumpPlayerColor? PersonalRefillColor(C1Prop prop) => prop switch
        {
            C1Prop.Bridge2SecondRefill or C1Prop.Bridge5Low => JumpPlayerColor.Red,
            C1Prop.HallPersonalRefill or C1Prop.Bridge2Low or C1Prop.Bridge3SecondRefill => JumpPlayerColor.Blue,
            C1Prop.Bridge1Low or C1Prop.Bridge3Low or C1Prop.Bridge4SecondRefill => JumpPlayerColor.Yellow,
            C1Prop.Bridge1SecondRefill or C1Prop.Bridge4Low or C1Prop.Bridge5SecondRefill => JumpPlayerColor.Green,
            _ => null
        };
    }
}
