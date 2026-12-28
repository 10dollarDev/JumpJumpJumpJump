using Unity.Netcode;
using UnityEngine;
using JumpJumpJumpJump.Audio;

namespace JumpJumpJumpJump.ChapterC
{
    internal enum C1Mode { Walk, Ask, Answer, Recall, Return, Open, Enter, Done }

    internal struct C1Frame : INetworkSerializeByMemcpy
    {
        public C1Mode mode;
        public bool airborne;
        public int index, tick, attempt, wrongUntil;
        public int front, rear, defeated;
        public ulong collected;
    }

    public sealed partial class C1DungeonStageController
    {
        private float previousFeet;

        private void BeginRecall()
        {
            current = new C1Frame { mode = C1Mode.Recall, index = current.index, attempt = current.attempt + 1 };
            var map = maps[current.index];
            map.Present(current);
            // Invalidate old presses without triggering a full-team recovery sound.
            character.SetStageSectionPaused(true);
            actor.Move.ResetMovement();
            actor.Resume();
            actor.Place(map.entrance.position);
            if (current.index == 3) actor.Travel(1, 1.6);
            GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(
                actor.Body.position, transform.rotation, transform.localScale);
            character.SetStageSectionPaused(false);
            previousFeet = actor.Feet.y;
            Physics2D.SyncTransforms();

            // The answer already used its jump. Retry restores the same three available slots.
            var stock = JumpPermissionManager.GetStartingBalances(4);
            stock.Set(current.index, 0);
            actor.Permissions.PublishStageBalances(stock);
        }

        private void RunRecall()
        {
            var map = maps[current.index];
            Vector2 feet = actor.Feet;
            foreach (var item in map.obstacles)
            {
                if (!item.activation || feet.x < item.activation.position.x) continue;
                ref int start = ref (item.speed < 0 ? ref current.front : ref current.rear);
                if (start != 0) continue;
                start = current.tick;
                actor.Permissions.PlayApprovedEffect(SoundIds.Warning);
            }
            map.Present(current);
            Physics2D.SyncTransforms();
            bool fell = feet.y < map.fallLimit.position.y;
            if (fell || HitObstacle(map, feet))
            {
                character.TryFailStage(fell ? SoundIds.Fall : SoundIds.Hit);
                return;
            }
            previousFeet = feet.y;
            var hit = actor.Jump.InteractionCollider;
            JumpPermissionPickup.CollectOnce(actor.Permissions, ref current.collected, 0,
                JumpPermissionPickup.Touching(hit, map.team), null);
            if (map.blue)
                JumpPermissionPickup.CollectOnce(actor.Permissions, ref current.collected, 1,
                    JumpPermissionPickup.Touching(hit, map.blue), JumpPlayerColor.Blue);

            bool reached = JumpPermissionPickup.Touching(hit, map.goal);
            if (!reached && feet.x <= map.goal.bounds.max.x) return;
            if (!reached || (current.index == 2 && current.defeated != 15))
            {
                character.TryFailStage(SoundIds.Incorrect);
                return;
            }
            actor.Permissions.PlayApprovedEffect(SoundIds.Success);
            current.index++;
            Change(C1Mode.Return);
            StopAtGate();
        }

        private bool HitObstacle(C1DungeonLayout map, Vector2 feet)
        {
            for (int i = 0; i < map.obstacles.Length; i++)
            {
                var item = map.obstacles[i];
                if ((current.defeated & (1 << i)) != 0) continue;
                if (!item.slime)
                {
                    if (JumpPermissionPickup.Touching(actor.Jump.InteractionCollider, item.shape)) return true;
                    continue;
                }

                Bounds bounds = item.shape.bounds;
                // Allow the edge of a foot to catch the upper flank on a diagonal descent.
                float reach = bounds.extents.x + actor.Shape.bounds.extents.x + .25f;
                if (feet.y < previousFeet && actor.Body.linearVelocityY < 0 &&
                    feet.y <= bounds.max.y + .15f && previousFeet >= bounds.center.y - .08f &&
                    Mathf.Abs(feet.x - bounds.center.x) <= reach)
                {
                    current.defeated |= 1 << i;
                    actor.Permissions.PlayApprovedEffect(SoundIds.Stomp);
                    actor.Jump.Bounce(actor.Jump.JumpVelocity);
                    break;
                }
                if (JumpPermissionPickup.Touching(actor.Jump.InteractionCollider, item.shape)) return true;
            }
            return false;
        }
    }
}
