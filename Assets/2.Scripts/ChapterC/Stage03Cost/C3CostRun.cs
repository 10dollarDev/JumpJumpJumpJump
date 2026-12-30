using System;
using JumpJumpJumpJump.Audio;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    // 맵 안의 코스트, 스위치, 화살, 속성과 회복을 호스트에서 판정합니다.
    public sealed partial class C3CostStageController
    {
        private const float HurtHalfWidth = .24f, HurtBottom = .08f, HurtTop = .6f, BodyHeight = .7f, BodyCentre = .33f;
        private const float RefillSeconds = 6, PadSeconds = 4;
        private readonly float[] refillAt = new float[32], padAt = new float[16];
        private readonly Vector2[] arrowTips = new Vector2[16];
        private readonly ContactPoint2D[] sides = new ContactPoint2D[12];
        private Vector2 holdFeet;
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
            if (!guarded && Touches(map, feet, time)) { Mistake(SoundIds.Hit); return; }
            PressLevers(map, feet, grounded);
            CollectCoins(map, feet, grounded, time);
            StepOnPads(map, feet, grounded, time);
            TakeRefills(map, feet, time);
            RememberProgress(map, feet, grounded);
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
            foreach (var lane in map.lanes)
            {
                if (lane.zone != map.lanes[current.zone].zone) continue;
                int count = C3CostLayout.Arrows(lane, (current.clock - current.zoneClock) * C3CostLayout.Tick, arrowTips);
                for (int i = 0; i < count; i++)
                    if (Overlaps(feet, arrowTips[i].x, arrowTips[i].y - .1f, arrowTips[i].x + C3CostLayout.ArrowLength, arrowTips[i].y + .1f))
                        return true;
            }
            return false;
        }

        // 같은 영역을 쓰는 화살 줄은 함께 움직입니다. 화살은 병아리가 있는 층에만 옵니다. 층이 바뀌거나 팀 점프권이 없으면 조준부터 다시 시작합니다.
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

        // 밟힌 스위치는 그대로 눌려 있고, 사슬로 이어진 코스트가 움직이기 시작합니다.
        private void PressLevers(C3CostLayout map, Vector2 feet, bool grounded)
        {
            if (!grounded) return;
            for (int i = 0; i < map.levers.Length; i++)
            {
                if (current.LeverClock(i) > 0) continue;
                Vector2 gap = (Vector2)map.levers[i].body.localPosition - feet;
                if (Mathf.Abs(gap.x) >= .5f || Mathf.Abs(gap.y) >= .1f) continue;
                current.SetLever(i, current.clock);
                actor.Permissions.PlayApprovedEffect(SoundIds.Button);
            }
        }

        // 못 먹은 코스트가 남은 층에서 죽으면 스위치 앞으로 돌아가고, 그 코스트는 다시 매달립니다.
        private void RehangMissedCoins(C3CostLayout map)
        {
            for (int i = 0; i < map.levers.Length; i++)
            {
                var lever = map.levers[i];
                if (current.LeverClock(i) == 0 || safeSpot < lever.firstSpot || safeSpot > lever.lastSpot) continue;
                for (int c = 0; c < map.coins.Length; c++)
                {
                    if (map.coins[c].lever != i || (current.coins & 1 << c) != 0) continue;
                    current.SetLever(i, 0);
                    safeSpot = lever.firstSpot;
                    break;
                }
            }
        }

        // 색 코스트는 마지막으로 점프한 사람의 색, 갇힌 코스트는 두른 속성이 맞아야 얻습니다.
        private void CollectCoins(C3CostLayout map, Vector2 feet, bool grounded, float time)
        {
            Vector2 centre = feet + Vector2.up * BodyCentre;
            for (int i = 0; i < map.coins.Length; i++)
            {
                int bit = 1 << i;
                var item = map.coins[i];
                if ((current.coins & bit) != 0) continue;
                int pressedAt = item.lever < 0 ? 0 : current.LeverClock(item.lever);
                if (!C3CostLayout.CoinAt(item, item.body.localPosition, pressedAt, time, out Vector2 at)) continue;
                if (Vector2.Distance(centre, at) >= item.radius + .28f) continue;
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
                safeSpot = Mathf.Max(safeSpot, map.shutters[i].nextSpot);
                actor.Permissions.PlayApprovedEffect(SoundIds.Gate);
            }
            if (!grounded) return;
            // 뛰어넘은 자리도 같은 층에서 지나왔으면 인정해, 죽었을 때 멀리 되돌아가지 않습니다.
            for (int i = safeSpot + 1; i < map.safeSpots.Length; i++)
            {
                Vector2 past = feet - map.safeSpots[i].feet;
                if (past.x * map.safeSpots[i].direction > -.6f && Mathf.Abs(past.y) < .15f) safeSpot = i;
            }
        }
    }
}
