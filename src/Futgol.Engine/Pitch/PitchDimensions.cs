namespace Futgol.Engine.Pitch
{
    using System;
    using Futgol.Engine.Math;
    public static class PitchDimensions
    {
        // Standard FIFA pitch dimensions in meters (origin (0,0) is center spot)
        public const float Length = 105.0f;
        public const float Width = 68.0f;

        public const float HalfLength = Length / 2.0f; // 52.5m
        public const float HalfWidth = Width / 2.0f;   // 34.0m

        // Goal specs
        public const float GoalWidth = 8.20f;
        public const float GoalHalfWidth = GoalWidth / 2.0f; // 4.10m
        public const float GoalDepth = 2.44f;
        public const float GoalHeight = 2.44f;

        // Box specs
        public const float PenaltyAreaLength = 16.5f;
        public const float PenaltyAreaWidth = 40.32f;
        public const float PenaltyAreaHalfWidth = PenaltyAreaWidth / 2.0f;

        public const float GoalAreaLength = 5.5f;
        public const float GoalAreaWidth = 18.32f;
        public const float GoalAreaHalfWidth = GoalAreaWidth / 2.0f;

        public const float PenaltySpotDistance = 11.0f;
        public const float CenterCircleRadius = 9.15f;
        public const float CornerArcRadius = 1.0f;

        // Goal center positions
        public static readonly Vector2D HomeGoalCenter = new(-HalfLength, 0f);
        public static readonly Vector2D AwayGoalCenter = new(HalfLength, 0f);

        public static bool IsInsidePitch(Vector2D pos, float margin = 0f)
        {
            return MathF.Abs(pos.X) <= (HalfLength + margin) && MathF.Abs(pos.Y) <= (HalfWidth + margin);
        }

        public static bool IsInGoalMouth(Vector2D pos, int goalDirection)
        {
            // goalDirection: -1 for Home goal (X <= -52.5), +1 for Away goal (X >= 52.5)
            if (MathF.Abs(pos.Y) > GoalHalfWidth) return false;

            if (goalDirection < 0)
                return pos.X <= -HalfLength && pos.X >= -(HalfLength + GoalDepth);
            else
                return pos.X >= HalfLength && pos.X <= (HalfLength + GoalDepth);
        }

        public static bool IsInsidePenaltyArea(Vector2D pos, int side)
        {
            // side: -1 for Home side, +1 for Away side
            if (MathF.Abs(pos.Y) > PenaltyAreaHalfWidth) return false;

            if (side < 0)
                return pos.X >= -HalfLength && pos.X <= (-HalfLength + PenaltyAreaLength);
            else
                return pos.X <= HalfLength && pos.X >= (HalfLength - PenaltyAreaLength);
        }

        public static Vector2D ClampToPitch(Vector2D pos, float margin = 0.5f)
        {
            float clampedX = MathF.Max(-HalfLength + margin, MathF.Min(HalfLength - margin, pos.X));
            float clampedY = MathF.Max(-HalfWidth + margin, MathF.Min(HalfWidth - margin, pos.Y));
            return new Vector2D(clampedX, clampedY);
        }

        public static Vector2D ClampToPenaltyArea(Vector2D pos, int side)
        {
            float minX = (side < 0) ? -HalfLength + 0.5f : (HalfLength - PenaltyAreaLength);
            float maxX = (side < 0) ? (-HalfLength + PenaltyAreaLength) : HalfLength - 0.5f;
            float clampedX = MathF.Max(minX, MathF.Min(maxX, pos.X));
            float clampedY = MathF.Max(-PenaltyAreaHalfWidth + 1.0f, MathF.Min(PenaltyAreaHalfWidth - 1.0f, pos.Y));
            return new Vector2D(clampedX, clampedY);
        }
    }
}
