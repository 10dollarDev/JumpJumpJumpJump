using JumpJumpJumpJump.Audio;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    // 신전의 늑대입니다. C-3처럼 가시와 다른 늑대를 뛰어넘어 달리고, 반대 속성을 두르고 부딪히면 쓰러뜨립니다.
    public sealed partial class C3CostStageController
    {
        // C-3 늑대의 빠르기, 도약과 몸 크기를 이 맵의 단위로 옮긴 값입니다.
        private const float WolfSpeed = 5.19f, LeapSpeed = 7.44f, LeapVelocity = 13.13f, WolfGravity = 36.25f;
        private const float WolfHalfWidth = .35f, WolfTall = .69f;
        // 다시 시작한 자리에서 이 거리 안에 서 있던 늑대는 돌아오지 않습니다.
        private const float RestartRoom = 6;

        private readonly float[] wolfRise = new float[8];
        private int leapingWolves;

        private static Vector2 Home(C3CostLayout.Wolf wolf) => wolf.body.localPosition;
        private bool Resting(int bit) => ((current.wolvesOut | current.wolvesGone) & bit) != 0;

        private void PlaceWolves(C3CostLayout map)
        {
            leapingWolves = 0;
            current.wolves.Clear();
            for (int i = 0; i < map.wolves.Length; i++)
            {
                current.wolves.Add(Home(map.wolves[i]));
                if (map.wolves[i].direction < 0) current.wolvesLeft |= (byte)(1 << i);
            }
        }

        // 앞에 남은 늑대는 처음 자리로 돌아가 다시 기다립니다. 이미 지나왔거나 다시 시작하는 자리에 가까운 늑대는 치웁니다.
        private void SendWolvesHome(C3CostLayout map, C3CostLayout.SafeSpot spot)
        {
            leapingWolves = 0;
            current.wolvesAwake = 0;
            for (int i = 0; i < map.wolves.Length; i++)
            {
                int bit = 1 << i;
                if (Resting(bit)) continue;
                Vector2 home = Home(map.wolves[i]), gap = home - spot.feet;
                if (Mathf.Abs(gap.y) < 1 && gap.x * spot.direction < RestartRoom)
                {
                    current.wolvesGone |= (byte)bit;
                    continue;
                }
                current.wolves[i] = home;
                Face(bit, map.wolves[i].direction);
            }
        }

        private void Face(int bit, int direction)
        {
            if (direction < 0) current.wolvesLeft |= (byte)bit;
            else current.wolvesLeft &= (byte)~bit;
        }

        private int Facing(int bit) => (current.wolvesLeft & bit) != 0 ? -1 : 1;

        // 늑대에게 다치면 참입니다. 반대 속성을 둘렀으면 속성을 쓰고 늑대가 쓰러집니다.
        private bool RunWolves(C3CostLayout map, Vector2 feet)
        {
            bool hurt = false;
            for (int i = 0; i < map.wolves.Length; i++)
            {
                int bit = 1 << i;
                var wolf = map.wolves[i];
                if (Resting(bit)) continue;
                if ((current.wolvesAwake & bit) != 0) MoveWolf(map, i);
                else if (wolf.wake.Contains(feet))
                {
                    current.wolvesAwake |= (byte)bit;
                    actor.Permissions.PlayApprovedEffect(SoundIds.WolfApproach);
                }
                Vector2 at = current.wolves[i];
                if (!Overlaps(feet, at.x - WolfHalfWidth, at.y, at.x + WolfHalfWidth, at.y + WolfTall)) continue;
                if (current.attribute == 0 || current.attribute == wolf.element)
                {
                    hurt = true;
                    continue;
                }
                current.attribute = 0;
                current.wolvesOut |= (byte)bit;
                current.wolves[i] = new Vector2(at.x, Home(wolf).y);
                leapingWolves &= ~bit;
                actor.Permissions.PlayApprovedEffect(SoundIds.Stomp);
            }
            return hurt;
        }

        private void MoveWolf(C3CostLayout map, int index)
        {
            int bit = 1 << index, direction = Facing(bit);
            var wolf = map.wolves[index];
            Vector2 at = current.wolves[index];
            bool leaping = (leapingWolves & bit) != 0;
            if (wolf.stopsAtLeft && direction < 0 && at.x <= wolf.left && !leaping) return;
            if (!leaping && MustLeap(map, index, at.x, direction))
            {
                leaping = true;
                leapingWolves |= bit;
                wolfRise[index] = LeapVelocity;
            }
            at.x += direction * (leaping ? LeapSpeed : WolfSpeed) * C3CostLayout.Tick;
            if (at.x <= wolf.left)
            {
                at.x = wolf.left;
                if (!wolf.stopsAtLeft) Face(bit, 1);
            }
            else if (at.x >= wolf.right)
            {
                at.x = wolf.right;
                Face(bit, -1);
            }
            if (leaping)
            {
                wolfRise[index] -= WolfGravity * C3CostLayout.Tick;
                at.y += wolfRise[index] * C3CostLayout.Tick;
                if (at.y <= Home(wolf).y)
                {
                    at.y = Home(wolf).y;
                    leapingWolves &= ~bit;
                }
            }
            current.wolves[index] = at;
        }

        // 바로 앞에 가시나 서 있는 늑대가 있으면 뜁니다. 마주 오는 둘 가운데서는 앞 번호만 뛰어 서로 부딪히지 않습니다.
        private bool MustLeap(C3CostLayout map, int index, float x, int direction)
        {
            float floor = Home(map.wolves[index]).y;
            foreach (var spike in map.spikes)
            {
                if (!spike) continue;
                Vector2 at = spike.transform.localPosition, half = spike.size * .5f;
                float gap = (at.x - x) * direction - half.x;
                if (Mathf.Abs(at.y - half.y - floor) < .1f && gap > .16f && gap < .9f) return true;
            }
            for (int i = 0; i < map.wolves.Length; i++)
            {
                int bit = 1 << i;
                if (i == index || (current.wolvesGone & bit) != 0 || (leapingWolves & bit) != 0
                    || Mathf.Abs(Home(map.wolves[i]).y - floor) > .1f) continue;
                float gap = (current.wolves[i].x - x) * direction;
                if (gap <= .8f) continue;
                bool still = Resting(bit) || (current.wolvesAwake & bit) == 0;
                if (still ? gap < 1.21f : Facing(bit) != direction && gap < 2.45f && index < i) return true;
            }
            return false;
        }

        // 달리는 늑대가 같은 층 가까이에 있을 때만 발소리를 냅니다.
        private bool WolfNearby(in C3CostFrame frame)
        {
            if (frame.mode != C3CostMode.Map) return false;
            Vector2 feet = transform.position - maps[frame.map].transform.position;
            for (int i = 0; i < frame.wolves.Length; i++)
            {
                Vector2 gap = frame.wolves[i] - feet;
                if (((frame.wolvesAwake & ~(frame.wolvesOut | frame.wolvesGone)) >> i & 1) != 0 && Mathf.Abs(gap.x) < 7 && Mathf.Abs(gap.y) < 1.8f)
                    return true;
            }
            return false;
        }
    }
}
