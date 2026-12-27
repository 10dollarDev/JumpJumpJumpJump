using System;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    public enum C1DialogueCue
    {
        None, Approach, Warning, IntroMeet, IntroRemember, IntroLook, IntroGrant,
        RefillExplain, HawkWarning, HawkApproach, HawkDouble,
        HallArrow, HallAgain, HallNoJump, HallButton, HallTrap, HallFiller,
        BridgeHall1, BridgeHall2, BridgeHall3,
        ColorOrder = 22, ColorDistrust, ColorCorrection, ColorWrong, ColorMissed, ColorComplete,
        BridgeColor1, BridgeColor2, BridgeColor3,
        QuietWarning, QuietExit, BridgeQuiet1, BridgeQuiet2, BridgeQuiet3,
        GasButton, GasArrow, GasFork1, GasFork2, GasFinal = 41, GasRecovered,
        GasFiller, BridgeGas1, BridgeGas2, BridgeGas3,
        SlopeHint, SlopeRock, BridgeSlope1, BridgeSlope2, BridgeSlope3,
        ColorFirst, ColorThird, ColorFourth, SlopeEvade = 56, IntroEnter
    }

    [CreateAssetMenu(fileName = "C1DungeonDialogue", menuName = "JumpJumpJumpJump/Chapter C/Dungeon Guide Dialogue")]
    public sealed class C1DungeonDialogue : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public C1DialogueCue cue;
            [TextArea(2, 5)] public string text;

            public Entry(C1DialogueCue cue, string text)
            {
                this.cue = cue;
                this.text = text;
            }
        }

        [SerializeField] private string speaker = "고블린";
        [SerializeField] private Entry[] lines = Defaults();

        public string Speaker => speaker;

        public string GetLine(C1DialogueCue cue)
        {
            if (cue == C1DialogueCue.None || lines == null) return string.Empty;
            foreach (Entry entry in lines)
                if (entry != null && entry.cue == cue) return entry.text ?? string.Empty;
            return string.Empty;
        }

        // Only used when creating a new asset. The serialized Inspector text is authoritative.
        private static Entry[] Defaults() => new[]
        {
            new Entry(C1DialogueCue.Warning, "조심해!!"),
            new Entry(C1DialogueCue.IntroMeet, "휴, 잘 피했어! 어이, 여행자들. 저 앞이 오래된 던전의 입구야. 내가 같이 가줄게."),
            new Entry(C1DialogueCue.IntroRemember, "잠깐, 이것부터 꼭 기억해. 마지막에 쓰일지도 몰라. 『{symbol}』 문양을 잊으면 안 돼!"),
            new Entry(C1DialogueCue.IntroLook, "던전에서는 내 말을 잘 듣고, 발밑과 천장을 번갈아 살펴야 할 거야."),
            new Entry(C1DialogueCue.IntroGrant, "준비됐지? 너희에게 점프권을 내려줄게. 머리 위를 잘 봐."),
            new Entry(C1DialogueCue.RefillExplain, "방금 하늘에서 떨어진 빛을 봤지? 저게 점프권이야."),
            new Entry(C1DialogueCue.HawkWarning, "어, 하늘에서 점프권이 떨어지고 있어! 매가 점프권을 노리고 있으니 조심해!"),
            new Entry(C1DialogueCue.HawkApproach, "매가 점프권 쪽으로 오고 있어!"),
            new Entry(C1DialogueCue.HawkDouble, "매보다 먼저 점프권을 챙겨야겠어!"),
            new Entry(C1DialogueCue.IntroEnter, "자, 이제 던전 안으로 들어가자!"),
            new Entry(C1DialogueCue.HallArrow, "좋아. 가시를 넘고 나면 앞에서 낮은 화살이 날아올 거야. 잠시 후에 와!"),
            new Entry(C1DialogueCue.HallAgain, "한 번 더 화살이 올 거야!"),
            new Entry(C1DialogueCue.HallNoJump, "한 번 더 화살이 올 거야! 그런데 이제 점프 못 하지 않아?"),
            new Entry(C1DialogueCue.HallButton, "이제 앞에 버튼이 하나 보일 거야."),
            new Entry(C1DialogueCue.HallTrap, "저 버튼은 함정이야. 누르면 안 돼!"),
            new Entry(C1DialogueCue.HallFiller, "저 버튼은 함정이었어."),
            new Entry(C1DialogueCue.BridgeHall2, "다음 방 천장에는 빨강, 파랑, 노랑, 초록 버튼이 있어. 점프로 버튼을 눌러야 해."),
            new Entry(C1DialogueCue.ColorOrder, "『{order}』 순서대로 천장 버튼을 누르면 다음 문이 열려. 잘 기억해 둬!"),
            new Entry(C1DialogueCue.ColorCorrection, "앗, 세 번째와 네 번째를 반대로 말했어! {third}, {fourth} 순서야!"),
            new Entry(C1DialogueCue.ColorWrong, "이런, 순서가 틀렸어! 양쪽 벽이 다가오고 있어!"),
            new Entry(C1DialogueCue.ColorMissed, "버튼을 누를 점프권이 부족해! 양쪽 벽이 다가오고 있어!"),
            new Entry(C1DialogueCue.ColorComplete, "좋아, 버튼을 모두 눌렀어! 오른쪽 출구가 열렸어. 계속 가자."),
            new Entry(C1DialogueCue.BridgeColor2, "저 앞에는 잠든 골렘이 있어. 그 방 안에서는 큰 소리를 내면 절대 안 돼. 착지 소리도 마찬가지야."),
            new Entry(C1DialogueCue.BridgeColor3, "내가 앞서 가면서 함정을 치워 줄게. 이제부터는 나를 믿고 조용히 걸어서 따라와."),
            new Entry(C1DialogueCue.QuietWarning, "쉿! 여기서는 소리를 내면 안 돼!"),
            new Entry(C1DialogueCue.QuietExit, "이제는 뛰어도 괜찮아. 저 벽을 넘으면 돼."),
            new Entry(C1DialogueCue.BridgeQuiet1, "휴, 골렘을 지나왔어. 저 앞에 이상한 냄새가 나는데..."),
            new Entry(C1DialogueCue.BridgeQuiet2, "저 작은 가시까지 넘어가자. 그런데 천장에서 뭔가 새고 있어. 잠깐, 저게 뭐지?"),
            new Entry(C1DialogueCue.BridgeQuiet3, "윽! 가스를 맞았어. 잠깐, 방향을 반대로 말하게 되는 함정인가 봐! 다음부터는 내 지시와 반대로 행동해."),
            new Entry(C1DialogueCue.GasButton, "저기 {button} 버튼을 눌러! 다른 버튼은 폭발할 테니 조심해."),
            new Entry(C1DialogueCue.GasArrow, "{arrow}에서 화살이 날아올 거야. 지금은 아직 아니야!"),
            new Entry(C1DialogueCue.GasFork1, "첫 번째 갈래길에서는 {fork1}로 가! 그 길이 안전해."),
            new Entry(C1DialogueCue.GasFork2, "두 번째 갈래길에서는 {fork2}로 가! 그 길이 안전해."),
            new Entry(C1DialogueCue.GasFinal, "잠깐! 위에서 화살이 날아올 거야. 점프 하지 마!"),
            new Entry(C1DialogueCue.GasRecovered, "휴, 이제 정신이 돌아온 것 같아!"),
            new Entry(C1DialogueCue.GasFiller, "이런, 아주 엉망이군!"),
            new Entry(C1DialogueCue.BridgeGas2, "저 앞 내리막에 버튼이 두 개 있어. 앞쪽 버튼은 위험하니 밟지 마."),
            new Entry(C1DialogueCue.BridgeGas3, "그리고 뒤쪽 버튼을 밟으면 뒤에서 큰 바위가 굴러올 거야."),
            new Entry(C1DialogueCue.SlopeHint, "저 앞의 문은 큰 충격을 받아야 부서진대."),
            new Entry(C1DialogueCue.BridgeSlope2, "조금만 더 가면 길이 세 갈래로 나뉘어. 표지판도 잘 살펴보고."),
            new Entry(C1DialogueCue.BridgeSlope3, "나는 다른 볼일이 있어서 곧 헤어져야 해. 처음 만났을 때 알려 준 문양의 문을 기억하고 있지?"),
            new Entry(C1DialogueCue.ColorFirst, "천장 버튼의 색과 순서를 잘 봐."),
            new Entry(C1DialogueCue.ColorThird, "남은 버튼의 순서도 잊지 마."),
            new Entry(C1DialogueCue.ColorFourth, "마지막 버튼을 누르면 문이 열려."),
            new Entry(C1DialogueCue.SlopeEvade, "조심해!!")
        };
    }
}
