using JumpJumpJumpJump.Audio;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static JumpJumpJumpJump.ChapterD.D3DuelRun;

namespace JumpJumpJumpJump.ChapterD
{
    public sealed class D3DuelStage : MonoBehaviour
    {
        [SerializeField] private D3DuelArt art;
        [SerializeField] private Image court, chick, outfit, owl;
        [SerializeField] private Sprite jumpBody, jumpOutfit;
        [SerializeField] private RawImage title;
        [SerializeField] private TMP_Text[] digits, doubleLabels;
        [SerializeField] private TMP_Text timer, hint, result;
        private readonly System.Random random = new();
        private static readonly Key[] Keys = { Key.A, Key.S, Key.K, Key.L };
        private static readonly Key[] Numbers = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4 };
        private bool online, waiting, solo = true;
        private double botAt;
        private D3DuelRun local;
        internal D3DuelRun Run { get; private set; }
        internal float Elapsed { get; private set; }
        internal float ChargeProgress { get; private set; }
        internal float Flight { get; private set; }
        internal float Recovery { get; private set; }
        internal Vector2 Shake { get; private set; }
        internal bool ShowOrder => Run.State == Phase.Input || Run.State == Phase.Ready ||
            (Run.State == Phase.Windup && !Run.Failed && Elapsed < .18f);
        internal bool WrongPress => Run.Error == Failure.WrongPlayer && !Run.Finished;
        internal const float ErrorX = 1030, ErrorY = 141;
        internal const float BadgeX = 35, BadgeY = 36;
        internal static float CommandX(int i, int count) => 640 + (i - (count - 1) * .5f) * 124;
        internal float CommandY(int i) => Run.State == Phase.Input && i == Run.Cursor
            ? 141 - 10 * Mathf.Abs(Mathf.Sin(Elapsed * 6.5f)) : 141;
        internal float Remaining => Mathf.Max(0, (float)Limit - Elapsed);
        internal float WarningPulse => Run.State == Phase.Input && Remaining <= 1
            ? .5f + .5f * Mathf.Cos(Remaining * 4 * Mathf.PI) : 0;

        private void Start()
        {
            online = NetworkManager.Singleton && NetworkManager.Singleton.IsListening;
            waiting = !online;
            local = Begin(4, 0, random);
            Show(local, 0, -1, -1);
        }

        // Opening this scene directly also supports a single keyboard, without a room.
        private void Update()
        {
            if (online) return;
            var kb = Keyboard.current;
            double now = Time.timeAsDouble;
            if (kb != null && kb.rKey.wasPressedThisFrame)
            {
                waiting = true;
                local = Begin(4, now, random);
            }
            if (waiting || local.Finished)
            {
                if (kb != null && kb.tabKey.wasPressedThisFrame) solo = !solo;
                if (kb != null && kb.spaceKey.wasPressedThisFrame)
                {
                    waiting = false;
                    local = Begin(4, now, random);
                }
            }
            if (!waiting)
            {
                if (local.Step(now, random)) botAt = now + .36;
                if (local.State == Phase.Input)
                {
                    for (int i = 0; kb != null && i < 4 && local.State == Phase.Input; i++)
                    {
                        if (!kb[Keys[i]].wasPressedThisFrame && !kb[Numbers[i]].wasPressedThisFrame &&
                            !(i == 0 && kb.spaceKey.wasPressedThisFrame)) continue;
                        local.Step(now, random, i);
                        botAt = now + .36;
                    }
                    if (solo && now >= botAt && local.State == Phase.Input && local.Slot(local.Cursor) != 0)
                    {
                        local.Step(now, random, local.Slot(local.Cursor));
                        botAt = now + .36;
                    }
                }
            }
            Show(local, now, -1, -1);
        }

        internal void Show(D3DuelRun run, double now, int slot, int extra)
        {
            bool orderChanged = Run.Players == 0 || Run.State != run.State || Run.Cursor != run.Cursor ||
                Run.Started != run.Started || Run.Players != run.Players;
            if (Run.State != run.State)
            {
                if (run.State == Phase.Windup)
                    AudioManager.PlayEffect(run.Failed ? SoundIds.Incorrect : SoundIds.Launch);
                if (run.State == Phase.Impact)
                    AudioManager.PlayEffect(run.Failed ? SoundIds.Hit : run.Defense ? SoundIds.Rebound : SoundIds.BossHit);
            }
            else if (run.State == Phase.Input && (run.Cursor > Run.Cursor ||
                (Run.NeedsDouble(Run.Cursor) && !run.NeedsDouble(run.Cursor))))
                AudioManager.PlayEffect(SoundIds.UiSelect);
            Run = run;
            Elapsed = Mathf.Max(0, (float)(now - run.Started));
            Pose((float)(now % 1000));
            bool input = run.State == Phase.Input;
            bool showOrder = ShowOrder;
            bool impact = run.State == Phase.Impact;
            int badges = 0;
            for (int i = 0; i < digits.Length; i++)
            {
                var label = digits[i];
                bool mistake = WrongPress && i == 0;
                label.enabled = mistake || (showOrder && i >= run.Cursor && i < run.TokenCount);
                if (!label.enabled) continue;
                float x = mistake ? ErrorX : CommandX(i, run.TokenCount);
                float y = mistake ? ErrorY : CommandY(i);
                label.rectTransform.anchoredPosition = Position(x, y);
                if (!mistake && run.NeedsDouble(i))
                {
                    var badge = doubleLabels[badges++];
                    badge.enabled = true;
                    badge.rectTransform.anchoredPosition = Position(x+BadgeX, y+BadgeY);
                }
                if (!orderChanged) continue;
                int who = mistake ? run.Offender : run.Slot(i);
                label.SetText("{0}", who + 1);
                label.color = who == 2 ? new Color(.27f, .16f, .13f) : Color.white;
            }
            for (int i = badges; i < doubleLabels.Length; i++) doubleLabels[i].enabled = false;

            int move = run.Move + (run.BossActs ? 3 : 0);
            int row = run.Finished ? (run.State == Phase.Won ? 14 : 15) :
                run.Failed ? (run.Error == Failure.Timeout ? 13 : 12) :
                input || run.State == Phase.Ready ? move : 6 + move;
            title.uvRect = new Rect(0, (15-row)/16f, 1, 1/16f);
            title.rectTransform.anchoredPosition = Position(640, showOrder ? 234 : 144);
            title.rectTransform.sizeDelta = new Vector2(8, 1) * (showOrder ? 102 : 129);
            timer.enabled = input || run.State == Phase.Ready;
            timer.color = Color.Lerp(Color.white, new Color(1,.38f,.32f), WarningPulse);
            if (input) timer.SetText("{0:1}", Mathf.Ceil(Remaining*10) * .1f);
            else if (run.State == Phase.Ready) timer.text = waiting ? "PLAY" : "READY";
            result.enabled = impact;
            if (impact)
            {
                result.rectTransform.anchoredPosition = Position(run.BossActs ? 288 : 961, (run.BossActs ? 359 : 226) - Recovery * 49);
                result.color = run.Failed ? new Color(1,.72f,.58f) : run.Defense ? Color.cyan : Color.yellow;
                if (run.Failed) result.text = "K.O.";
                else if (run.Defense) result.text = "BLOCK!";
                else result.SetText("-{0}", run.Damage);
            }

            if (WrongPress)
                hint.SetText("NEXT   {0}P        /        PRESSED   {1}P", run.Slot(run.Cursor)+1, run.Offender+1);
            else if (online)
            {
                if (slot < 0) hint.text = "D-3";
                else if (extra < 0) hint.SetText("{0}P   SPACE", slot+1);
                else hint.SetText("{0}P   SPACE       /       {1}P   F", slot+1, extra+1);
            }
            else if (waiting || run.Finished)
                hint.text = solo ? "SOLO   1P      /      SPACE   START      /      TAB   4P" :
                    "4P   A S K L      /      SPACE   START      /      TAB   SOLO";
            else hint.text = solo ? "1P   SPACE      /      2P  3P  4P   AUTO      /      R   RESET" :
                "1P   A       2P   S       3P   K       4P   L       /       R   RESET";
            art.SetVerticesDirty();
        }

        private static Vector2 Position(float x, float y) => new Vector2(x-640, 360-y) * 1.5f;

        // Only the visual timeline slows down on a knockout. The server clock and input windows never change.
        private void Pose(float clock)
        {
            var r = Run;
            bool windup = r.State == Phase.Windup, impact = r.State == Phase.Impact;
            bool finishing = impact && r.BossHp == 0;
            bool block = r.Defense && !r.Failed;
            ChargeProgress = windup ? Mathf.Clamp01(Elapsed / (float)r.Charge) : 0;
            Flight = windup ? Mathf.Clamp01((Elapsed - (float)r.Charge)/(float)r.Travel) : impact ? 1 : 0;
            if (r.Move == 2) Flight *= Flight;
            float afterHit = impact ? Mathf.Max(0, Elapsed - (float)r.Freeze) : 0;
            Recovery = finishing ? Mathf.Pow(Mathf.Clamp01(afterHit/.94f), 2.3f) :
                Mathf.Clamp01(afterHit/.72f);

            float retreat = Mathf.SmoothStep(0, 1, Recovery);
            float recoil = Mathf.Sin(Recovery * Mathf.PI);
            float lunge = r.Move == 1 ? 0 : Flight * (1-retreat);
            float pull = ChargeProgress * (1-Flight);
            float shake = impact ? (5 + 3*r.Move + (finishing ? 4 : 0)) * Mathf.Clamp01(1 - Elapsed*3.8f) : 0;
            Shake = new Vector2(Mathf.Sin(Elapsed*94), .52f*Mathf.Sin(Elapsed*69)) * shake;
            court.rectTransform.anchoredPosition = new Vector2(Shake.x, -Shake.y)*1.5f;
            court.rectTransform.localScale = Vector3.one * (1 + shake*.002f);
            float dim = r.Move == 2 ? (windup ? Mathf.SmoothStep(0,1,ChargeProgress) : impact ? 1-retreat : 0) : 0;
            if (finishing) dim = 1-retreat;
            court.color = Color.Lerp(Color.white, new Color(.29f,.27f,.52f), dim);

            float cx = 270, cy = 545, ox = 992, oy = 436;
            float chickAngle = 0, owlAngle = 0;
            if (r.BossActs)
            {
                float fall = r.State == Phase.Lost ? 1 : retreat;
                cx -= block ? 11*recoil : 95*fall;
                cy -= block ? 6*recoil : 86*recoil;
                chickAngle = block ? 5*recoil : 95*fall;
                // A successful parry sends the owl away even when it attacked from range.
                float push = block ? Mathf.Sin(Mathf.PI * Mathf.Sqrt(Recovery)) : 0;
                ox += -464*lunge + 35*pull + (r.Move == 1 ? 79 : 161)*push;
                oy -= (r.Move == 2 ? 198*pull : 0) + 13*lunge + 56*push;
                owlAngle = lunge*9 - pull*6 - push*19;
            }
            else
            {
                if (r.Move == 1)
                {
                    float flip = Mathf.SmoothStep(0,1,ChargeProgress);
                    cx += 55 * Mathf.Sin(flip*Mathf.PI);
                    cy -= 152 * 4*flip*(1-flip);
                    chickAngle = -360 * flip;
                }
                else if (r.Move == 2)
                {
                    float rise = 1-(1-ChargeProgress)*(1-ChargeProgress);
                    cx += 250*rise*(1-Flight) + 500*lunge;
                    cy -= 327*rise*(1-Flight) + 78*lunge;
                    chickAngle = 21*pull - 36*lunge;
                }
                else
                {
                    cx += 500*lunge - 29*pull;
                    cy -= 78*lunge + 22*Mathf.Sin(Flight*Mathf.PI);
                    chickAngle = 12*pull - 16*lunge;
                }
                ox += finishing ? 250*Recovery : 74*recoil;
                oy -= finishing ? 131*recoil : 34*recoil;
                owlAngle = finishing ? -52*Recovery : -10*recoil;
            }

            if (!windup && !impact) cy += 2*Mathf.Sin(clock*3);
            chick.rectTransform.anchoredPosition = Position(cx+Shake.x, cy+Shake.y);
            owl.rectTransform.anchoredPosition = Position(ox+Shake.x, oy+Shake.y);
            chick.rectTransform.localRotation = Quaternion.Euler(0,0,chickAngle);
            owl.rectTransform.localRotation = Quaternion.Euler(0,0,owlAngle);
            bool airborne = cy < 535;
            chick.overrideSprite = airborne ? jumpBody : null;
            outfit.overrideSprite = airborne ? jumpOutfit : null;
            bool flash = impact && afterHit < .08f;
            var tint = new Color(1, .42f, .45f);
            var owlTint = flash && !r.BossActs ? tint : Color.white;
            if (finishing) owlTint.a = Mathf.Clamp01((1-Recovery)*2);
            if (r.State == Phase.Won) owlTint.a = 0;
            owl.color = owlTint;
            chick.color = outfit.color = flash && r.Failed ? tint : Color.white;
        }
    }
}
