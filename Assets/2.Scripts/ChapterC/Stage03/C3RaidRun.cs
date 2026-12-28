using System;
using JumpJumpJumpJump.Audio;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    // 맵 안의 부하, 화살, 속성과 회복을 호스트에서 판정합니다.
    public sealed partial class C3RaidStageController
    {
        private const float HurtHalfWidth = .24f, HurtBottom = .08f, HurtTop = .6f, BodyHeight = .7f, BodyCentre = .33f;
        private const float RefillSeconds = 6, PadSeconds = 4, AttributeSeconds = 8;
        private readonly float[] refillAt = new float[32], padAt = new float[16];
        private readonly Vector2[] arrowTips = new Vector2[16];
        private readonly ContactPoint2D[] sides = new ContactPoint2D[12];
        private Vector2 previousFeet, holdFeet;

        private void ClearRunTimers()
        {
            Array.Clear(refillAt, 0, refillAt.Length);
            Array.Clear(padAt, 0, padAt.Length);
        }

        private Vector2 LocalFeet(C3RaidLayout map) => actor.Feet - (Vector2)map.transform.position;

        private void RunMap()
        {
            var map = maps[current.map];
            float time = current.tick * C3RaidLayout.Tick;
            int level = current.Level;
            Vector2 feet = LocalFeet(map);
            bool grounded = actor.Grounded;

            if (feet.y < map.fallLimit) { Mistake(SoundIds.Fall); return; }
            TurnAtWalls();
            UpdateArrowZone(map, feet);
            if (Touches(map, feet, time, level) || !MeetPatrols(map, feet, time, level)) { Mistake(SoundIds.Hit); return; }
            HitTargets(map, feet, grounded);
            StepOnPads(map, feet, grounded, time, level);
            PassWalls(map, feet);
            TakeRefills(map, feet, time);
            previousFeet = feet;
            map.ApplyShapes(current, level);

            Vector3 goal = map.attackPoint.localPosition;
            if (!grounded || feet.x < goal.x || feet.y < goal.y - .1f || current.cleared != map.GoalMask) return;
            actor.Travel(1, 0);
            actor.Permissions.PlayApprovedEffect(SoundIds.Success);
            Change(C3Mode.Strike);
        }

        // 통과할 수 있는 얇은 발판은 옆으로 스쳐도 그대로 지나가고, 막힌 벽에서만 돌아섭니다.
        private void TurnAtWalls()
        {
            int count = actor.Shape.GetContacts(sides);
            for (int i = 0; i < count; i++)
            {
                Vector2 normal = sides[i].normal;
                if (!sides[i].enabled || Mathf.Abs(normal.x) <= Mathf.Abs(normal.y) || normal.x * actor.Direction >= 0) continue;
                actor.Travel(-actor.Direction);
                actor.Permissions.PlayApprovedEffect(SoundIds.Collision);
                return;
            }
        }

        private static bool Overlaps(Vector2 feet, float left, float bottom, float right, float top)
            => feet.x + HurtHalfWidth > left && feet.x - HurtHalfWidth < right
                && feet.y + HurtTop > bottom && feet.y + HurtBottom < top;

        private bool Touches(C3RaidLayout map, Vector2 feet, float time, int level)
        {
            if (feet.x - .3f < map.FogFront(time)) return true;
            Vector2 origin = map.transform.position;
            foreach (var spike in map.spikes)
            {
                Bounds area = spike.bounds;
                if (Overlaps(feet, area.min.x - origin.x, area.min.y - origin.y, area.max.x - origin.x, area.max.y - origin.y)) return true;
            }
            foreach (var ball in map.balls)
            {
                if (level < ball.level) continue;
                Vector2 at = ball.At(time);
                if (Overlaps(feet, at.x - .4f, at.y - .4f, at.x + .4f, at.y + .4f)) return true;
            }
            if (current.zone < 0) return false;
            int count = C3RaidLayout.Arrows(map.lanes[current.zone], level,
                (current.tick - current.zoneTick) * C3RaidLayout.Tick, arrowTips);
            for (int i = 0; i < count; i++)
                if (Overlaps(feet, arrowTips[i].x, arrowTips[i].y - .1f, arrowTips[i].x + C3RaidLayout.ArrowLength, arrowTips[i].y + .1f))
                    return true;
            return false;
        }

        // 화살은 병아리가 있는 층에만 옵니다. 층이 바뀌거나 팀 점프권이 없으면 조준부터 다시 시작합니다.
        private void UpdateArrowZone(C3RaidLayout map, Vector2 feet)
        {
            int zone = -1;
            for (int i = 0; i < map.lanes.Length && zone < 0; i++)
                if (map.lanes[i].zone.Contains(feet)) zone = i;
            if (map.lanes.Length > 0 && (zone != current.zone || actor.Permissions.RemainingJumps == 0))
            {
                if (zone >= 0 && zone != current.zone) actor.Permissions.PlayApprovedEffect(SoundIds.Warning);
                current.zone = (sbyte)zone;
                current.zoneTick = current.tick;
            }
            for (int i = 0; i < map.footholds.Length; i++)
            {
                ref int started = ref (i == 0 ? ref current.firstFoothold : ref current.secondFoothold);
                if (started != 0 || !map.footholds[i].zone.Contains(feet)) continue;
                started = current.tick;
                actor.Permissions.PlayApprovedEffect(SoundIds.Launch);
            }
        }

        // 위에서 밟으면 튀어 오르고, 옆에 닿거나 가시 투구를 밟으면 실수입니다.
        private bool MeetPatrols(C3RaidLayout map, Vector2 feet, float time, int level)
        {
            for (int i = 0; i < map.patrols.Length; i++)
            {
                if ((current.cleared & 1 << i) != 0) continue;
                var item = map.patrols[i];
                Vector2 at = item.At(time, C3RaidLayout.PatrolSpeed(level));
                if (Mathf.Abs(feet.x - at.x) >= .69f || feet.y >= at.y + .45f || feet.y + BodyHeight <= at.y - .45f) continue;
                if (feet.y >= previousFeet.y || previousFeet.y < at.y + .1f || item.Armored(time, level)) return false;
                actor.Jump.Bounce(actor.Jump.JumpVelocity * item.bounce);
                actor.Permissions.PlayApprovedEffect(SoundIds.Stomp);
                MarkCleared(map, i);
            }
            return true;
        }

        // 과녁과 물방울은 마지막으로 점프한 사람의 색이 같을 때만 반응합니다.
        private void HitTargets(C3RaidLayout map, Vector2 feet, bool grounded)
        {
            if (grounded) return;
            for (int i = 0; i < map.targets.Length; i++)
            {
                var item = map.targets[i];
                int bit = map.patrols.Length + i;
                if ((current.cleared & 1 << bit) != 0 || (int)item.color != current.lastColor) continue;
                if (Vector2.Distance(feet + Vector2.up * BodyCentre, item.body.localPosition) >= item.radius + .28f) continue;
                actor.Permissions.PlayApprovedEffect(SoundIds.Collect);
                MarkCleared(map, bit);
            }
        }

        private void MarkCleared(C3RaidLayout map, int bit)
        {
            int before = current.cleared;
            current.cleared |= 1 << bit;
            foreach (var gate in map.gates)
                if ((before & gate.needs) != gate.needs && (current.cleared & gate.needs) == gate.needs)
                    actor.Permissions.PlayApprovedEffect(SoundIds.Gate);
        }

        // 마지막에 밟은 속성만 남습니다.
        private void StepOnPads(C3RaidLayout map, Vector2 feet, bool grounded, float time, int level)
        {
            if (current.attribute != 0 && level > 1 && (current.tick - current.attributeTick) * C3RaidLayout.Tick > AttributeSeconds)
                current.attribute = 0;
            if (!grounded) return;
            for (int i = 0; i < map.pads.Length; i++)
            {
                var pad = map.pads[i];
                float reach = pad.floating ? .22f : .28f;
                if (level < pad.level || Mathf.Abs(feet.y - pad.top) > .1f
                    || feet.x <= pad.left - reach || feet.x >= pad.right + reach) continue;
                if (current.attribute != pad.element) actor.Permissions.PlayApprovedEffect(SoundIds.Button);
                current.attribute = (byte)pad.element;
                current.attributeTick = current.tick;
                if (time < padAt[i]) return;
                bool first = actor.Permissions.RecoverMissing(pad.element - 1);
                if (actor.Permissions.RecoverMissing(pad.element + 1) || first) padAt[i] = time + PadSeconds;
                return;
            }
        }

        // 맞는 속성이면 벽이 열리면서 속성이 사라집니다. 지나가면 뒤에서 닫힙니다.
        private void PassWalls(C3RaidLayout map, Vector2 feet)
        {
            for (int i = 0; i < map.walls.Length; i++)
            {
                int bit = 1 << i;
                if ((current.cleared & bit) != 0) continue;
                var wall = map.walls[i];
                Vector2 centre = wall.shape.transform.localPosition;
                float half = wall.shape.size.x * .5f, radius = actor.Shape.bounds.extents.x;
                float ahead = (centre.x - feet.x) * wall.direction;
                if ((current.opening & bit) != 0)
                {
                    if (ahead > -(half + radius + .03f)) continue;
                    current.opening &= ~bit;
                    current.cleared |= bit;
                    continue;
                }
                if (current.attribute != wall.element || ahead <= 0 || actor.Direction != wall.direction || ahead > half + radius + .13f
                    || feet.y >= centre.y + wall.shape.size.y * .5f || feet.y + BodyHeight <= centre.y - wall.shape.size.y * .5f) continue;
                current.opening |= bit;
                current.attribute = 0;
                actor.Permissions.PlayApprovedEffect(SoundIds.Clean);
            }
        }

        private void TakeRefills(C3RaidLayout map, Vector2 feet, float time)
        {
            Vector2 centre = feet + Vector2.up * BodyCentre;
            for (int i = 0; i < map.refills.Length; i++)
            {
                int bit = 1 << i;
                if ((current.spentRefills & bit) != 0)
                {
                    if (time < refillAt[i]) continue;
                    current.spentRefills &= ~bit;
                }
                var item = map.refills[i];
                if (Vector2.Distance(centre, item.body.localPosition) >= .73f || !actor.Permissions.RecoverMissing(item.color)) continue;
                current.spentRefills |= bit;
                refillAt[i] = time + RefillSeconds;
            }
        }
    }
}
