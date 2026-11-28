namespace Futgol.Engine.Math
{
    using System;
    using System.Runtime.CompilerServices;
    public readonly struct Vector2D : IEquatable<Vector2D>
    {
        public readonly float X;
        public readonly float Y;

        public static readonly Vector2D Zero = new(0f, 0f);
        public static readonly Vector2D One = new(1f, 1f);
        public static readonly Vector2D UnitX = new(1f, 0f);
        public static readonly Vector2D UnitY = new(0f, 1f);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector2D(float x, float y)
        {
            X = x;
            Y = y;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2D operator +(Vector2D a, Vector2D b) => new(a.X + b.X, a.Y + b.Y);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2D operator -(Vector2D a, Vector2D b) => new(a.X - b.X, a.Y - b.Y);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2D operator -(Vector2D v) => new(-v.X, -v.Y);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2D operator *(Vector2D v, float s) => new(v.X * s, v.Y * s);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2D operator *(float s, Vector2D v) => new(v.X * s, v.Y * s);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2D operator /(Vector2D v, float s)
        {
            float inv = 1f / s;
            return new Vector2D(v.X * inv, v.Y * inv);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool operator ==(Vector2D a, Vector2D b) => MathF.Abs(a.X - b.X) < 1e-5f && MathF.Abs(a.Y - b.Y) < 1e-5f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool operator !=(Vector2D a, Vector2D b) => !(a == b);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Length() => MathF.Sqrt(X * X + Y * Y);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float LengthSquared() => X * X + Y * Y;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector2D Normalized()
        {
            float len = Length();
            return len > 1e-6f ? this / len : Zero;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float DistanceTo(Vector2D other) => (this - other).Length();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float DistanceSquaredTo(Vector2D other) => (this - other).LengthSquared();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Dot(Vector2D other) => X * other.X + Y * other.Y;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Cross(Vector2D other) => X * other.Y - Y * other.X;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Angle() => MathF.Atan2(Y, X);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2D FromAngle(float radians) => new(MathF.Cos(radians), MathF.Sin(radians));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float AngleBetween(Vector2D a, Vector2D b)
        {
            float lenProd = a.Length() * b.Length();
            if (lenProd < 0.0001f) return 0f;
            float dot = MathUtils.Clamp(a.Dot(b) / lenProd, -1f, 1f);
            return MathF.Acos(dot);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2D Lerp(Vector2D a, Vector2D b, float t)
        {
            t = MathF.Max(0f, MathF.Min(1f, t));
            return new Vector2D(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector2D ClampMagnitude(float maxMagnitude)
        {
            float sqrLen = LengthSquared();
            if (sqrLen > maxMagnitude * maxMagnitude && sqrLen > 1e-6f)
            {
                float len = MathF.Sqrt(sqrLen);
                return this * (maxMagnitude / len);
            }
            return this;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector2D Rotate(float radians)
        {
            float cos = MathF.Cos(radians);
            float sin = MathF.Sin(radians);
            return new Vector2D(X * cos - Y * sin, X * sin + Y * cos);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2D Reflect(Vector2D vector, Vector2D normal)
        {
            return vector - 2f * vector.Dot(normal) * normal;
        }

        public bool Equals(Vector2D other) => this == other;
        public override bool Equals(object? obj) => obj is Vector2D other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X, Y);
        public override string ToString() => $"({X:F2}, {Y:F2})";
    }
}
