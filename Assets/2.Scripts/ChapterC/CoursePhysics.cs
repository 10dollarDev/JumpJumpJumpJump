using UnityEngine;
using Unity.Netcode;
using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.Networking;

namespace JumpJumpJumpJump.ChapterC
{
    // Read the shared body's feet after the host physics step. Encounter coordinates
    // are local to each scene, so only the stage knows their origin and scale.
    internal sealed class CoursePhysics
    {
        internal readonly PlayerMove Move;
        internal readonly PlayerJump Jump;
        internal readonly Rigidbody2D Body;
        internal readonly JumpPermissionManager Permissions;
        internal readonly Collider2D Shape;
        private readonly ContactPoint2D[] contacts = new ContactPoint2D[12];
        private readonly Vector2 pivot;
        private readonly float gravity;
        internal CoursePhysics(Component actor)
        {
            Move = actor.GetComponent<PlayerMove>();
            Jump = actor.GetComponent<PlayerJump>();
            Body = actor.GetComponent<Rigidbody2D>();
            Permissions = actor.GetComponent<JumpPermissionManager>();
            var circle = Jump.TerrainCollider;
            Shape = circle;
            pivot = (Vector2)(circle.transform.TransformPoint(circle.offset) - actor.transform.position)
                - Vector2.up * (circle.radius * circle.transform.lossyScale.y);
            gravity = Body.gravityScale;
        }
        private System.Action<bool> onJump;

        internal void Bind(System.Func<bool> allowed, System.Action<bool> approved = null)
        {
            Jump.StageAllowsJump = allowed;
            onJump = approved;
            if (approved != null) Jump.JumpStarted += approved;
        }

        internal void Unbind()
        {
            Jump.StageAllowsJump = null;
            if (onJump != null) Jump.JumpStarted -= onJump;
            onJump = null;
            Resume();
        }

        internal Vector2 Feet => Body.position + pivot;

        internal bool Grounded => Jump.IsGrounded();
        internal int Direction => Move.IsMovingRight ? 1 : -1;

        internal void Travel(int sign, double factor = 1)
            => Move.SetCourseTravel(sign > 0, (float)factor);

        internal void Place(Vector2 feet, bool right = true)
        {
            Jump.ResetForStageRestart();
            Body.WakeUp();
            Body.linearVelocity = Vector2.zero;
            Body.position = feet - pivot;
            Travel(right ? 1 : -1);
        }

        // Only stairs and scripted cutscenes suspend free movement.
        internal void Guide(Vector2 feet)
        {
            Travel(1, 0);
            Body.gravityScale = 0;
            Body.linearVelocity = Vector2.zero;
            Body.position = feet - pivot;
        }

        internal void SetClipping(bool enabled)
        {
            if (Shape.enabled != enabled) Shape.enabled = enabled;
        }

        internal bool ResetForLoading<TFrame, TRun>(SharedCharacterNetworkController character,
            NetworkVariable<TFrame> state, ref TRun run) where TFrame : unmanaged where TRun : class
        {
            if (character.Phase != SharedGamePhase.Loading) return false;
            run = null;
            if (character.IsServer)
            {
                Resume();
                if (character.IsSpawned) state.Value = default;
            }
            return true;
        }

        internal void Resume()
        {
            Jump.AllowUphillContact = false;
            Move.CourseControlsDirection = false;
            Move.FollowGroundSlope = false;
            Body.gravityScale = gravity;
            SetClipping(true);
        }

        // CourseControlsDirection을 켠 스테이지에서 씁니다. 통과할 수 있는 얇은 발판은 옆으로 스쳐도 그대로 지나가고, 막힌 벽에서만 돌아섭니다.
        internal bool TurnAtWall()
        {
            int count = Shape.GetContacts(contacts);
            for (int i = 0; i < count; i++)
            {
                Vector2 normal = contacts[i].normal;
                if (!contacts[i].enabled || Mathf.Abs(normal.x) <= Mathf.Abs(normal.y) || normal.x * Direction >= 0) continue;
                Travel(-Direction);
                Permissions.PlayApprovedEffect(SoundIds.Collision);
                return true;
            }
            return false;
        }

        internal Collider2D Support(out bool ceiling, out bool side)
        {
            ceiling = side = false;
            Collider2D floor = null;
            int count = Shape.GetContacts(contacts);
            for (int i = 0; i < count; i++)
            {
                var c = contacts[i];
                if (!c.enabled || c.collider.isTrigger) continue;
                if (c.normal.y > .5f && Vector2.Dot(Body.linearVelocity, c.normal) < 1f) floor = c.collider;
                if (c.normal.y < -.5f) ceiling = true;
                if (c.normal.x < -.75f) side = true;
            }
            return floor;
        }
    }
}