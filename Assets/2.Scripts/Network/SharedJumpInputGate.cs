using System.Collections.Generic;

namespace JumpJumpJumpJump.Networking
{
    // 호스트가 보관한 참가자 순서로 발신자를 확인하고 중복·과거 입력을 걸러냅니다.
    public sealed class SharedJumpInputGate
    {
        private readonly Dictionary<ulong, int> slots = new Dictionary<ulong, int>();
        private readonly Dictionary<ulong, uint> sequences = new Dictionary<ulong, uint>();
        private readonly HashSet<ulong> pressedClients = new HashSet<ulong>();

        // 기존 방 참가자 목록의 순서를 스테이지의 A/B/C/D 슬롯으로 사용합니다.
        public void SetPlayers(IEnumerable<ulong> clientIds)
        {
            slots.Clear();
            sequences.Clear();
            pressedClients.Clear();
            int slot = 0;
            foreach (ulong clientId in clientIds)
                if (!slots.ContainsKey(clientId)) slots.Add(clientId, slot++);
        }

        // 통신 대기 전부터 눌려 있던 입력이 회복 후 이어지지 않게 정리합니다.
        public void ClearPressed() => pressedClients.Clear();

        // 떼기는 기록만 정리하고, 현재 구간의 새로운 누르기만 게임플레이에 전달합니다.
        public bool TryAccept(ulong sender, uint sequence, uint window, uint currentWindow,
            bool pressed, out int slot)
        {
            slot = -1;
            if (!slots.TryGetValue(sender, out int senderSlot)) return false;
            if (sequences.TryGetValue(sender, out uint previous)
                && unchecked((int)(sequence - previous)) <= 0) return false;
            sequences[sender] = sequence;
            if (!pressed)
            {
                pressedClients.Remove(sender);
                return false;
            }
            if (window != currentWindow || !pressedClients.Add(sender)) return false;
            slot = senderSlot;
            return true;
        }
    }
}
