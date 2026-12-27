using System;

namespace DshScreenKit
{
    // Positions are fractional indices. One physical wheel notch advances one
    // item, regardless of its dimensions. Partial deltas accumulate until idle.
    internal sealed class PinPreviewMotion
    {
        private const double Response = 20;
        private const double Duration = 0.34;
        private const double WheelIdle = 0.125;
        private double _velocity, _last, _end, _snapAt;
        private int _limit;
        internal double Position { get; private set; }
        internal double Target { get; private set; }
        internal int Selected { get { return Nearest(Position); } }
        internal bool Active { get { return Position != Target || _snapAt > 0; } }

        private static int Nearest(double value) { return (int)Math.Floor(value + 0.5); }
        private double Limit(double value) { return Math.Max(0, Math.Min(_limit, value)); }

        internal void Reset(int count, int index)
        {
            _limit = Math.Max(0, count - 1);
            Jump(index);
        }

        internal void Jump(double index)
        {
            Position = Target = Limit(index);
            _velocity = _snapAt = 0;
        }

        internal void RemoveAt(int index)
        {
            _limit = Math.Max(0, _limit - 1);
            Position = AfterRemoval(Position, index);
            Target = AfterRemoval(Target, index);
            if (Position == Target) _velocity = 0;
        }

        private double AfterRemoval(double value, int index)
        {
            return Limit(value <= index ? value : Math.Max(index, value - 1));
        }

        internal void MoveTo(double index, double now)
        {
            double next = Limit(index);
            _snapAt = 0;
            if (next == Target) return;
            if (Position == Target) _last = now;
            if (Position == Target || (next - Position) * _velocity <= 0) _velocity = 0;
            Target = next;
            _end = now + Duration;
        }

        internal void Step(int delta, double now) { MoveTo(Nearest(Target) + delta, now); }

        internal void Wheel(int delta, double now)
        {
            if (delta % 120 == 0) { Step(-delta / 120, now); return; }
            MoveTo(Target - delta / 120.0, now);
            _snapAt = now + WheelIdle;
        }

        internal void Advance(double now)
        {
            if (_snapAt > 0 && now >= _snapAt) MoveTo(Nearest(Target), now);
            if (Position == Target) return;
            if (now >= _end) { Position = Target; _velocity = 0; return; }
            // Exact integration of a critically damped spring. Keep velocity
            // between notches, but stop immediately on a direction change.
            double dt = Math.Max(0, now - _last);
            _last = now;
            double offset = Position - Target;
            double step = (_velocity + Response * offset) * dt;
            double decay = Math.Exp(-Response * dt);
            _velocity = (_velocity - Response * step) * decay;
            double next = Target + (offset + step) * decay;
            if ((next - Target) * offset <= 0 || Math.Abs(next - Target) < 0.001)
            {
                next = Target;
                _velocity = 0;
            }
            Position = Limit(next);
        }
    }
}
