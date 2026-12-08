using System;
using UnityEditor;
using UnityEngine;

namespace JJJJ.ChapterA.StageA04
{
    internal static class ConveyorPreviewChecks
    {
        [MenuItem("Tools/JJJJ/Chapter A/Check A-4 Conveyor Routes")]
        internal static void Check()
        {
            int routes = 0;
            for (int players = 2; players <= 4; players++)
            for (int seed = 0; seed < 12; seed++)
            for (int options = 0; options < 2; options++)
            {
                bool skipRecovery = options == 1;
                var stage = new ConveyorStage(players, 0, seed);
                int refills = 0;
                bool usefulCushion = false, shelfStomp = false, skippedElastic = true;
                bool recovered = false, openingRecovery = false, finaleStomp = false;
                stage.TeamRefilled += _ => refills++;
                stage.ParcelStomped += hit =>
                {
                    if (hit.Wave == 1 && stage.GetParcel(hit.Index).Kind == ParcelKind.Cushioned) usefulCushion = true;
                    if (hit.Wave == 2 && hit.Index == 3) recovered = hit.Refilled;
                    if (hit.Wave == 3 && hit.Index == 3) shelfStomp = true;
                    if (hit.Wave == 3 && hit.Index == 5) skippedElastic = false;
                    if (hit.Wave == 4 && hit.Index == 4) openingRecovery = hit.Refilled;
                    if (hit.Wave == 4 && hit.Index == 26) finaleStomp = true;
                };
                for (int wave = 0; wave < ConveyorStage.WaveCount; wave++)
                {
                    var route = stage.Guide(wave, wave == 2 && skipRecovery);
                    int next = 0;
                    int limit = 12000;
                    while (stage.Wave == wave && !stage.Failed && !stage.Cleared && limit-- > 0)
                    {
                        if (next < route.Count && route[next].Frame == stage.Frame)
                        {
                            GuideJump jump = route[next++];
                            Require(stage.Advance(jump.Slot, jump.Hold),
                                $"Rejected jump. Players {players}, seed {seed}, wave {wave + 1}, frame {jump.Frame}");
                        }
                        else stage.Advance();
                    }
                    Require(next == route.Count && !stage.Failed && limit >= 0, "Guide did not complete a wave.");
                }
                Require(stage.ElapsedTicks == 9600, "The full run exceeded 80 seconds.");
                Require(stage.Cleared && refills == 4 && stage.Faults == 0, "Run did not clear with four team refills.");
                Require(stage.Score == 61 - (skipRecovery ? 1 : 0), "Unexpected sorted count.");
                Require(usefulCushion && shelfStomp && skippedElastic, "Wrong rebound route.");
                Require(recovered != skipRecovery && openingRecovery && finaleStomp, "Wrong branch or finale outcome.");
                routes++;
            }
            var idle = new ConveyorStage(4, 0, 0);
            for (int tick = 0; tick < 500 && !idle.Failed; tick++) idle.Advance();
            Require(idle.Failed, "Idle run did not fail at the exit line.");
            CheckRestrictedParcel(0, 431, 3, 3);
            CheckRestrictedParcel(2, 361, 2, 2);
            CheckRestrictedParcel(4, 399, 3, 3);
            var late = new ConveyorStage(4, 0, 0);
            var opening = late.Guide(0)[0];
            while (late.Frame < opening.Frame) late.Advance();
            late.Advance(opening.Slot, opening.Hold);
            while (late.Frame < opening.Frame + 150 && late.Score == 0) late.Advance();
            int stompFrame = late.Frame;
            while (late.Frame < stompFrame + 44) late.Advance();
            Require(late.Score > 0 && late.Y > 0 && late.VerticalSpeed <= 0, "No descending stomp rebound.");
            int lateSlot = 0;
            while (lateSlot < late.Players && late.GetRights(lateSlot) == 0) lateSlot++;
            Require(late.Advance(lateSlot, 5), "Rejected a delayed stomp jump.");
            Debug.Log($"A-4 Conveyor: {routes} guide runs and the exit-line failure passed.");
        }

        private static void CheckRestrictedParcel(int wave, int missedFrame, int hazard, int score)
        {
            var stage = new ConveyorStage(4, wave, 0);
            var route = stage.Guide(wave);
            int next = 0;
            bool rejected = false;
            stage.ParcelRejected += hit =>
            {
                Require(hit.Index == hazard && stage.GetResult(hit.Index) == ParcelResult.Rejected,
                    "The restricted parcel was not rejected.");
                Require(stage.Score == score && stage.X == ConveyorStage.Center - (wave == 4 ? 100 : 76),
                    "Restricted parcel changed the sorted count or used the wrong pushback.");
                rejected = true;
            };
            while (stage.Frame < 620 && !stage.Failed && !rejected)
            {
                if (next < route.Count && route[next].Frame == stage.Frame)
                {
                    GuideJump jump = route[next++];
                    if (jump.Frame != missedFrame) stage.Advance(jump.Slot, jump.Hold);
                    else stage.Advance();
                }
                else stage.Advance();
            }
            Require(rejected && stage.Faults == 1 && !stage.Failed, "No penalty for missing a follow-up jump.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
