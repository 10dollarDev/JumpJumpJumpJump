using System.Collections.Generic;

namespace JumpJumpJumpJump.Networking
{
    // 호스트가 보관한 참가자 순서로 발신자를 확인하고 중복·과거 입력을 걸러냅니다.
    public sealed class SharedJumpInputGate
    {
        private readonly Dictionary<ulong, int> slots = new Dictionary<ulong, int>();
        private readonly Dictionary<ulong, uint> sequences = new Dictionary<ulong, uint>();
        private readonly HashSet<int> pressedSlots = new HashSet<int>();

        // 기존 방 참가자 목록의 순서를 스테이지의 A/B/C/D 슬롯으로 사용합니다.
        public void SetPlayers(IEnumerable<ulong> clientIds)
        {
            slots.Clear();
            sequences.Clear();
            pressedSlots.Clear();
            int slot = 0;
            foreach (ulong clientId in clientIds)
                if (!slots.ContainsKey(clientId)) slots.Add(clientId, slot++);
        }

        // 통신 대기 전부터 눌려 있던 입력이 회복 후 이어지지 않게 정리합니다.
        public void ClearPressed() => pressedSlots.Clear();

        // 새 누르기와 실제 눌렀던 참가자의 떼기를 검증해 해당 슬롯으로 전달합니다.
        public bool TryAccept(ulong sender, uint sequence, uint window, uint currentWindow,
            bool pressed, out int slot, bool secondary = false)
        {
            slot = -1;
            if (!slots.TryGetValue(sender, out int senderSlot)) return false;
            if (secondary)
            {
                // 보조 키는 비어 있는 슬롯에만 연결합니다. 2인은 0→2, 1→3이고 3인은 0→3입니다.
                senderSlot += slots.Count;
                if (slots.Count < 2 || senderSlot > 3) return false;
            }
            if (sequences.TryGetValue(sender, out uint previous)
                && unchecked((int)(sequence - previous)) <= 0) return false;
            sequences[sender] = sequence;
            if (!pressed)
            {
                // 권한 구간이 바뀌어도 이전에 시작한 가변 점프의 떼기는 전달합니다.
                if (!pressedSlots.Remove(senderSlot)) return false;
                slot = senderSlot;
                return true;
            }
            if (window != currentWindow || !pressedSlots.Add(senderSlot)) return false;
            slot = senderSlot;
            return true;
        }
    }
}
