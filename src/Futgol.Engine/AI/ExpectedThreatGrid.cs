namespace Futgol.Engine.AI
{
    using System;
    using System.Runtime.CompilerServices;
    using Futgol.Engine.Math;
    using Futgol.Engine.Pitch;
    public static class ExpectedThreatGrid
    {
        private const int Columns = 16;
        private const int Rows = 12;

        // Karun Singh calibrated 16x12 Expected Threat (xT) baseline matrix (Flat 1D array for maximum cache efficiency)
        private static readonly float[] s_threatMatrix = new float[192]
        {
            // Row 0 (Far Flank)
            0.003f, 0.004f, 0.005f, 0.006f, 0.008f, 0.010f, 0.012f, 0.015f, 0.019f, 0.024f, 0.032f, 0.045f, 0.062f, 0.082f, 0.095f, 0.080f,
            // Row 1
            0.004f, 0.005f, 0.006f, 0.008f, 0.010f, 0.012f, 0.015f, 0.019f, 0.024f, 0.032f, 0.044f, 0.060f, 0.085f, 0.115f, 0.135f, 0.100f,
            // Row 2 (Half-Space Flank)
            0.005f, 0.006f, 0.007f, 0.009f, 0.012f, 0.015f, 0.019f, 0.024f, 0.032f, 0.043f, 0.060f, 0.085f, 0.125f, 0.170f, 0.195f, 0.130f,
            // Row 3
            0.006f, 0.007f, 0.008f, 0.011f, 0.014f, 0.018f, 0.023f, 0.030f, 0.040f, 0.055f, 0.078f, 0.115f, 0.170f, 0.235f, 0.265f, 0.180f,
            // Row 4 (Half-Space Center)
            0.007f, 0.008f, 0.010f, 0.013f, 0.016f, 0.021f, 0.027f, 0.036f, 0.048f, 0.068f, 0.098f, 0.145f, 0.220f, 0.310f, 0.355f, 0.240f,
            // Row 5 (Central Channel)
            0.008f, 0.009f, 0.011f, 0.014f, 0.018f, 0.023f, 0.030f, 0.040f, 0.055f, 0.078f, 0.115f, 0.170f, 0.260f, 0.370f, 0.420f, 0.290f,
            // Row 6 (Central Channel)
            0.008f, 0.009f, 0.011f, 0.014f, 0.018f, 0.023f, 0.030f, 0.040f, 0.055f, 0.078f, 0.115f, 0.170f, 0.260f, 0.370f, 0.420f, 0.290f,
            // Row 7 (Half-Space Center)
            0.007f, 0.008f, 0.010f, 0.013f, 0.016f, 0.021f, 0.027f, 0.036f, 0.048f, 0.068f, 0.098f, 0.145f, 0.220f, 0.310f, 0.355f, 0.240f,
            // Row 8
            0.006f, 0.007f, 0.008f, 0.011f, 0.014f, 0.018f, 0.023f, 0.030f, 0.040f, 0.055f, 0.078f, 0.115f, 0.170f, 0.235f, 0.265f, 0.180f,
            // Row 9 (Half-Space Flank)
            0.005f, 0.006f, 0.007f, 0.009f, 0.012f, 0.015f, 0.019f, 0.024f, 0.032f, 0.043f, 0.060f, 0.085f, 0.125f, 0.170f, 0.195f, 0.130f,
            // Row 10
            0.004f, 0.005f, 0.006f, 0.008f, 0.010f, 0.012f, 0.015f, 0.019f, 0.024f, 0.032f, 0.044f, 0.060f, 0.085f, 0.115f, 0.135f, 0.100f,
            // Row 11 (Far Flank)
            0.003f, 0.004f, 0.005f, 0.006f, 0.008f, 0.010f, 0.012f, 0.015f, 0.019f, 0.024f, 0.032f, 0.045f, 0.062f, 0.082f, 0.095f, 0.080f
        };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetThreat(Vector2D position, int attackDirection)
        {
            // Normalize X based on attacking direction (0.0 = own goal, 1.0 = opponent goal)
            float normX = (position.X * attackDirection + PitchDimensions.HalfLength) / PitchDimensions.Length;
            normX = MathF.Max(0f, MathF.Min(0.999f, normX));

            // Normalize Y across width (0.0 = top touchline, 1.0 = bottom touchline)
            float normY = (position.Y + PitchDimensions.HalfWidth) / PitchDimensions.Width;
            normY = MathF.Max(0f, MathF.Min(0.999f, normY));

            int col = (int)(normX * Columns);
            int row = (int)(normY * Rows);

            col = System.Math.Max(0, System.Math.Min(Columns - 1, col));
            row = System.Math.Max(0, System.Math.Min(Rows - 1, row));

            return s_threatMatrix[row * Columns + col];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetThreatDelta(Vector2D origin, Vector2D destination, int attackDirection)
        {
            float startThreat = GetThreat(origin, attackDirection);
            float endThreat = GetThreat(destination, attackDirection);
            return endThreat - startThreat;
        }
    }
}
