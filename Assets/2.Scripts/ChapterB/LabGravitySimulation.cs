using System;

namespace JumpJumpJumpJump.ChapterB
{
    public enum LabGravitySurface : byte { Fixed, GreenGate, BlueGate, Spring }
    public enum LabGravityMode : byte { Surface, Fall, Relay, Spring }

    // 씬에서 읽은 경계로 HTML과 동일한 120Hz 물리와 장애물 판정을 진행합니다.
    internal sealed class LabGravitySimulation
    {
        internal enum Outcome : byte { Running, Cleared, Spikes, Laser, Saw, Projectile }

        internal readonly struct Rect
        {
            internal readonly double Left, Top, Right, Bottom;

            internal Rect(double left, double top, double right, double bottom)
            {
                Left = left;
                Top = top;
                Right = right;
                Bottom = bottom;
            }
        }

        internal const double StepSeconds = 1.0 / 120;
        internal const double HalfWidth = 8;
        internal const double HalfHeight = 9;
        private const double Tolerance = .0001;
        private const double HorizontalSpeed = 124;
        private const double GravityAcceleration = 620 * .68;
        private const double RetainedFlipVelocity = .60;
        private const double SpeedLimit = 480 * .68;
        private const double SpringSpeed = 615 * .68;
        private const double SpringAcceleration = 790 * .68;

        private readonly (Rect Box, LabGravitySurface Kind)[] solids;
        private readonly Rect[] spikes;
        private readonly (Rect Box, bool OnCeiling)[] buttons;
        private readonly (double Left, double Right, double Y)[] lasers;
        private readonly (double Start, double End, double Y, double Radius, double Period, double Offset)[] saws;
        private readonly (double Y, double Offset)[] shooters;
        private readonly Rect exit;
        private readonly double left, right, startX, startY;
        private double velocityY;
        private bool supported;

        internal int Tick { get; private set; }
        internal double X { get; private set; }
        internal double Y { get; private set; }
        internal int Direction { get; private set; }
        internal int Gravity { get; private set; }
        internal LabGravityMode Mode { get; private set; }
        internal int LastSlot { get; private set; }
        internal byte OpenGates { get; private set; }
        internal Outcome Result { get; private set; }
        internal bool Rising => velocityY * Gravity < 0;
        internal bool CanFlip => Result == Outcome.Running && (Mode == LabGravityMode.Surface || Mode == LabGravityMode.Relay);

        internal LabGravitySimulation((Rect, LabGravitySurface)[] solids, Rect[] spikes, (Rect, bool)[] buttons,
            (double, double, double)[] lasers, (double, double, double, double, double, double)[] saws,
            (double, double)[] shooters, Rect exit, double left, double right, double startX, double startY)
        {
            this.solids = solids;
            this.spikes = spikes;
            this.buttons = buttons;
            this.lasers = lasers;
            this.saws = saws;
            this.shooters = shooters;
            this.exit = exit;
            this.left = left;
            this.right = right;
            this.startX = startX;
            this.startY = startY;
            Reset();
        }

        internal void Reset()
        {
            Tick = 0;
            X = startX;
            Y = startY;
            Direction = 1;
            Gravity = 1;
            Mode = LabGravityMode.Surface;
            LastSlot = -1;
            OpenGates = 0;
            Result = Outcome.Running;
            velocityY = 0;
            supported = true;
        }

        internal bool TryFlip(int slot)
        {
            if (!CanFlip) return false;
            // 방향을 반전할 때 남은 세로 속도를 줄여 이전 방향으로 밀리는 거리를 짧게 합니다.
            velocityY *= RetainedFlipVelocity;
            Gravity = -Gravity;
            supported = false;
            Mode = LabGravityMode.Relay;
            LastSlot = slot;
            return true;
        }

        internal void Step()
        {
            if (Result != Outcome.Running) return;
            Tick++;
            MoveHorizontally();
            MoveVertically();
            PressButtons();
            Result = HitHazard(Tick * StepSeconds);
        }

        // 위험물 판정 후 회복을 먼저 처리하고, 같은 틱에 출구를 확인합니다.
        internal void CheckExit()
        {
            if (Result == Outcome.Running && OpenGates == 3 && OverlapsX(exit)
                && Y + HalfHeight > exit.Top && Y < exit.Bottom) Result = Outcome.Cleared;
        }

        private void MoveHorizontally()
        {
            double from = X + Direction * HalfWidth;
            double next = X + Direction * HorizontalSpeed * StepSeconds;
            double edge = Direction > 0 ? right : left;
            foreach (var (box, kind) in solids)
            {
                if (IsOpen(kind) || Y + HalfHeight <= box.Top + Tolerance || Y - HalfHeight >= box.Bottom - Tolerance) continue;
                if (Direction > 0 && from <= box.Left + Tolerance && box.Left < edge) edge = box.Left;
                if (Direction < 0 && from >= box.Right - Tolerance && box.Right > edge) edge = box.Right;
            }
            if ((next + Direction * HalfWidth - edge) * Direction >= 0)
            {
                next = edge - Direction * HalfWidth;
                Direction = -Direction;
            }
            X = next;
        }

        private void MoveVertically()
        {
            if (supported)
            {
                if (HasSupport()) return;
                supported = false;
                Mode = LabGravityMode.Fall;
            }

            bool spring = Mode == LabGravityMode.Spring;
            double limit = spring ? SpringSpeed : SpeedLimit;
            velocityY = Math.Clamp(velocityY + Gravity * (spring ? SpringAcceleration : GravityAcceleration) * StepSeconds, -limit, limit);
            int direction = Math.Sign(velocityY);
            if (direction == 0) return;
            double from = Y + direction * HalfHeight;
            double edge = from + velocityY * StepSeconds;
            bool hit = false;
            LabGravitySurface surface = LabGravitySurface.Fixed;
            foreach (var (box, kind) in solids)
            {
                if (IsOpen(kind) || !OverlapsX(box)) continue;
                double face = direction > 0 ? box.Top : box.Bottom;
                if ((face - from) * direction < -Tolerance || (face - edge) * direction > 0) continue;
                edge = face;
                hit = true;
                surface = kind;
            }

            Y = edge - direction * HalfHeight;
            if (!hit) return;
            velocityY = 0;
            if (direction != Gravity) return;
            LastSlot = -1;
            if (surface == LabGravitySurface.Spring && direction > 0)
            {
                velocityY = -SpringSpeed;
                Mode = LabGravityMode.Spring;
                return;
            }
            supported = true;
            Mode = LabGravityMode.Surface;
        }

        private bool HasSupport()
        {
            double edge = Y + Gravity * HalfHeight;
            foreach (var (box, kind) in solids)
                if (!IsOpen(kind) && OverlapsX(box) && Math.Abs(edge - (Gravity > 0 ? box.Top : box.Bottom)) < Tolerance)
                    return true;
            return false;
        }

        private void PressButtons()
        {
            if (!supported) return;
            double contact = Y + Gravity * HalfHeight;
            foreach (var (box, ceiling) in buttons)
            {
                if (Gravity != (ceiling ? -1 : 1) || !OverlapsX(box)) continue;
                if (Math.Abs(contact - (ceiling ? box.Top : box.Bottom)) < .01)
                    OpenGates |= (byte)(ceiling ? 1 : 2);
            }
        }

        private Outcome HitHazard(double time)
        {
            foreach (var box in spikes)
                if (X + HalfWidth - 3 > box.Left && X - HalfWidth + 3 < box.Right
                    && Y - HalfHeight + 4.5 < box.Bottom && Y + HalfHeight - 4.5 > box.Top)
                    return Outcome.Spikes;

            if (LaserOn(time))
                foreach (var laser in lasers)
                    if (X + HalfWidth > laser.Left && X - HalfWidth < laser.Right && Math.Abs(Y - laser.Y) < HalfHeight + 1)
                        return Outcome.Laser;

            foreach (var saw in saws)
                if (HitsCircle(SawX(saw.Start, saw.End, saw.Period, saw.Offset, time), saw.Y, saw.Radius - 1))
                    return Outcome.Saw;

            foreach (var gun in shooters)
                if (BulletX(left, right, gun.Offset, time) is double x && HitsCircle(x, gun.Y, 5))
                    return Outcome.Projectile;
            return Outcome.Running;
        }

        private bool HitsCircle(double x, double y, double radius)
        {
            double dx = Math.Max(0, Math.Abs(x - X) - HalfWidth + 1);
            double dy = Math.Max(0, Math.Abs(y - Y) - HalfHeight + 1);
            return dx * dx + dy * dy < radius * radius;
        }

        private bool OverlapsX(Rect box) => X + HalfWidth > box.Left && X - HalfWidth < box.Right;
        internal static byte GateBit(LabGravitySurface kind) => kind switch
        {
            LabGravitySurface.GreenGate => 1,
            LabGravitySurface.BlueGate => 2,
            _ => 0
        };
        private bool IsOpen(LabGravitySurface kind) => (OpenGates & GateBit(kind)) != 0;
        internal static bool LaserOn(double time) => time % 4 < 2;
        internal static double SawX(double start, double end, double period, double offset, double time)
            => start + (end - start) * (1 - Math.Abs((time + offset) % period / period * 2 - 1));

        internal static double? BulletX(double left, double right, double offset, double time)
        {
            if (time < offset) return null;
            double x = left + (time - offset) % 4 * 345;
            return x <= right + 8 ? x : null;
        }
    }
}
