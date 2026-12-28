using System;
using JumpJumpJumpJump.Audio;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    // 맵 안의 코스트, 부하, 화살, 속성과 회복을 호스트에서 판정합니다.
    public sealed partial class C3CostStageController
    {
        private const float HurtHalfWidth = .24f, HurtBottom = .08f, HurtTop = .6f, BodyHeight = .7f, BodyCentre = .33f;
        private const float RefillSeconds = 6, PadSeconds = 4;
        private readonly float[] refillAt = new float[32], padAt = new float[16];
        private readonly Vector2[] arrowTips = new Vector2[16];
        private readonly ContactPoint2D[] sides = new ContactPoint2D[12];
        private Vector2 previousFeet, holdFeet;
        private int safeSpot;

        private void ClearRunTimers()
        {
            Array.Clear(refillAt, 0, refillAt.Length);
            Array.Clear(padAt, 0, padAt.Length);
            safeSpot = 0;
        }

        private Vector2 LocalFeet(C3CostLayout map) => actor.Feet - (Vector2)map.transform.position;

        private void RunMap()
        {
            var map = maps[current.map];
            current.clock++;
            float time = current.clock * C3CostLayout.Tick;
            Vector2 feet = LocalFeet(map);
            bool grounded = actor.Grounded, guarded = current.clock < current.guardUntil;

            if (feet.y < map.fallLimit) { Mistake(SoundIds.Fall); return; }
            TurnAtWalls();
            UpdateArrowZone(map, feet);
            if (!guarded && Touches(map, feet, time) || !MeetPatrols(map, feet, time, guarded)) { Mistake(SoundIds.Hit); return; }
            CollectCoins(map, feet, grounded);
            StepOnPads(map, feet, grounded, time);
            TakeRefills(map, feet, time);
            RememberProgress(map, feet, grounded);
            previousFeet = feet;
            map.ApplyShapes(current);

            Vector3 goal = map.attackPoint.localPosition;
            if (grounded && feet.x >= goal.x && feet.y >= goal.y - .1f) BeginChoice(map);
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

        private bool Touches(C3CostLayout map, Vector2 feet, float time)
        {
            Vector2 origin = map.transform.position;
            foreach (var spike in map.spikes)
            {
                Bounds area = spike.bounds;
                if (Overlaps(feet, area.min.x - origin.x, area.min.y - origin.y, area.max.x - origin.x, area.max.y - origin.y)) return true;
            }
            foreach (var ball in map.balls)
            {
                Vector2 at = ball.At(time);
                if (Overlaps(feet, at.x - .4f, at.y - .4f, at.x + .4f, at.y + .4f)) return true;
            }
            if (current.zone < 0) return false;
            int count = C3CostLayout.Arrows(map.lanes[current.zone], (current.clock - current.zoneClock) * C3CostLayout.Tick, arrowTips);
            for (int i = 0; i < count; i++)
                if (Overlaps(feet, arrowTips[i].x, arrowTips[i].y - .1f, arrowTips[i].x + C3CostLayout.ArrowLength, arrowTips[i].y + .1f))
                    return true;
            return false;
        }

        // 화살은 병아리가 있는 층에만 옵니다. 층이 바뀌거나 팀 점프권이 없으면 조준부터 다시 시작합니다.
        private void UpdateArrowZone(C3CostLayout map, Vector2 feet)
        {
            int zone = -1;
            for (int i = 0; i < map.lanes.Length && zone < 0; i++)
                if (map.lanes[i].zone.Contains(feet)) zone = i;
            if (map.lanes.Length > 0 && (zone != current.zone || actor.Permissions.RemainingJumps == 0))
            {
                if (zone >= 0 && zone != current.zone) actor.Permissions.PlayApprovedEffect(SoundIds.Warning);
                current.zone = (sbyte)zone;
                current.zoneClock = current.clock;
            }
            for (int i = 0; i < map.footholds.Length; i++)
            {
                ref int started = ref (i == 0 ? ref current.firstFoothold : ref current.secondFoothold);
                if (started != 0 || !map.footholds[i].zone.Contains(feet)) continue;
                started = current.clock;
                actor.Permissions.PlayApprovedEffect(SoundIds.Launch);
            }
        }

        // 위에서 밟으면 튀어 오르고, 옆에 닿으면 실수입니다.
        private bool MeetPatrols(C3CostLayout map, Vector2 feet, float time, bool guarded)
        {
            for (int i = 0; i < map.patrols.Length; i++)
            {
                if ((current.stomped & 1 << i) != 0) continue;
                var item = map.patrols[i];
                Vector2 at = item.At(time);
                if (Mathf.Abs(feet.x - at.x) >= .69f || feet.y >= at.y + .45f || feet.y + BodyHeight <= at.y - .45f) continue;
                if (feet.y >= previousFeet.y || previousFeet.y < at.y + .1f)
                {
                    if (guarded) continue;
                    return false;
                }
                actor.Jump.Bounce(actor.Jump.JumpVelocity * item.bounce);
                actor.Permissions.PlayApprovedEffect(SoundIds.Stomp);
                current.stomped |= 1 << i;
            }
            return true;
        }

        // 색 코스트는 마지막으로 점프한 사람의 색, 갇힌 코스트는 두른 속성이 맞아야 얻습니다.
        private void CollectCoins(C3CostLayout map, Vector2 feet, bool grounded)
        {
            Vector2 centre = feet + Vector2.up * BodyCentre;
            for (int i = 0; i < map.coins.Length; i++)
            {
                int bit = 1 << i;
                var item = map.coins[i];
                if ((current.coins & bit) != 0 || Vector2.Distance(centre, item.body.localPosition) >= item.radius + .28f) continue;
                if (item.color >= 0 && (grounded || item.color != current.lastColor)) continue;
                if (item.element != 0 && item.element != current.attribute) continue;
                if (item.element != 0) current.attribute = 0;
                current.coins |= bit;
                actor.Permissions.PlayApprovedEffect(SoundIds.Collect);
            }
        }

        // 마지막에 밟은 속성만 남습니다.
        private void StepOnPads(C3CostLayout map, Vector2 feet, bool grounded, float time)
        {
            if (!grounded) return;
            for (int i = 0; i < map.pads.Length; i++)
            {
                var pad = map.pads[i];
                float reach = pad.floating ? .22f : .28f;
                if (Mathf.Abs(feet.y - pad.top) > .1f || feet.x <= pad.left - reach || feet.x >= pad.right + reach) continue;
                if (current.attribute != pad.element) actor.Permissions.PlayApprovedEffect(SoundIds.Button);
                current.attribute = (byte)pad.element;
                if (time < padAt[i]) return;
                bool first = actor.Permissions.RecoverMissing(pad.element - 1);
                if (actor.Permissions.RecoverMissing(pad.element + 1) || first) padAt[i] = time + PadSeconds;
                return;
            }
        }

        private void TakeRefills(C3CostLayout map, Vector2 feet, float time)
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

        // 지나온 층의 문을 닫고, 실수했을 때 이어서 시작할 자리를 기억합니다.
        private void RememberProgress(C3CostLayout map, Vector2 feet, bool grounded)
        {
            for (int i = 0; i < map.shutters.Length; i++)
            {
                if ((current.shut & 1 << i) != 0 || !map.shutters[i].passed.Contains(feet)) continue;
                current.shut |= (byte)(1 << i);
                actor.Permissions.PlayApprovedEffect(SoundIds.Gate);
            }
            if (!grounded) return;
            for (int i = 0; i < map.safeSpots.Length; i++)
            {
                Vector2 gap = map.safeSpots[i].feet - feet;
                if (Mathf.Abs(gap.x) < .6f && Mathf.Abs(gap.y) < .15f) safeSpot = i;
            }
        }
    }
}
