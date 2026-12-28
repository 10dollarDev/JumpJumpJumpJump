using UnityEngine;
using UnityEngine.UI;

namespace JumpJumpJumpJump.ChapterC
{
    public sealed class C1DungeonDialogue : MonoBehaviour
    {
        public GameObject bubble;
        public Text question, reaction;
        public RawImage[] cards;
        [TextArea] public string[] lines =
        {
            "잠깐! 여긴 아무나 들어올 수 없다.\n무슨 일로 왔지?",
            "보물이라… 다리가 끊겼을 텐데,\n어느 길로 넘어왔지?",
            "그 험한 산을 넘었다고?\n산길에서 무슨 괴물을 잡았나?",
            "슬라임까지 잡았다니 제법이군.\n동굴이 무너지면 뭘 타고 탈출할 거지?",
            "좋아, 지나가도 된다.\n안쪽에 늑대가 있으니 조심해라!"
        };

        private void Awake()
        {
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Noto Sans CJK KR", "Arial" }, 34);
            if (font) question.font = reaction.font = font;
        }

        internal void Draw(C1Frame frame)
        {
            bool asking = frame.mode is C1Mode.Ask or C1Mode.Answer or C1Mode.Return;
            bubble.SetActive(asking || frame.mode == C1Mode.Open);
            question.text = lines[frame.index];
            reaction.enabled = frame.wrongUntil > frame.tick;
            for (int i = 0; i < cards.Length; i++)
            {
                cards[i].gameObject.SetActive(asking && frame.index < cards.Length);
                cards[i].color = i < frame.index ? new Color(.36f, .36f, .36f) : Color.white;
            }
        }
    }
}
