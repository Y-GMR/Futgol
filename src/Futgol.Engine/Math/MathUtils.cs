namespace Futgol.Engine.Math
{
    using System;
    using System.Runtime.CompilerServices;
    public static class MathUtils
    {
        public const float Deg2Rad = MathF.PI / 180f;
        public const float Rad2Deg = 180f / MathF.PI;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Clamp(float val, float min, float max) => MathF.Max(min, MathF.Min(max, val));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp(t, 0f, 1f);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float NormalizeAngle(float angle)
        {
            while (angle > MathF.PI) angle -= MathF.PI * 2f;
            while (angle < -MathF.PI) angle += MathF.PI * 2f;
            return angle;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float DistanceSquaredPointToSegment(Vector2D p, Vector2D a, Vector2D b, out Vector2D closestPoint)
        {
            Vector2D ab = b - a;
            float abLenSq = ab.LengthSquared();
            if (abLenSq < 1e-6f)
            {
                closestPoint = a;
                return p.DistanceSquaredTo(a);
            }

            float t = (p - a).Dot(ab) / abLenSq;
            t = Clamp(t, 0f, 1f);
            closestPoint = a + ab * t;
            return p.DistanceSquaredTo(closestPoint);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float DistancePointToSegment(Vector2D p, Vector2D a, Vector2D b, out Vector2D closestPoint)
        {
            return MathF.Sqrt(DistanceSquaredPointToSegment(p, a, b, out closestPoint));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float DistancePointToSegment(Vector2D p, Vector2D a, Vector2D b)
        {
            return DistancePointToSegment(p, a, b, out _);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool LineIntersectsCircle(Vector2D start, Vector2D end, Vector2D circleCenter, float circleRadius)
        {
            float distSq = DistanceSquaredPointToSegment(circleCenter, start, end, out _);
            return distSq <= circleRadius * circleRadius;
        }
    }
}
