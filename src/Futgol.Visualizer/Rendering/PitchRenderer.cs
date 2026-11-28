using System;
using System.Numerics;
using Futgol.Engine.Math;
using Futgol.Engine.Pitch;
using Raylib_cs;

namespace Futgol.Visualizer.Rendering
{
    public class PitchRenderer
    {
        public Vector2 ScreenOrigin { get; set; } // Screen pixel coordinates for Pitch (0,0) center spot
        public float Scale { get; set; }          // Pixels per meter
        public AssetManager Assets { get; set; }

        // Palette (Calibrated Dark Turf & Chalk Hierarchy)
        private readonly Color _grassDark = new(28, 66, 37, 255);
        private readonly Color _grassLight = new(33, 76, 43, 255);
        private readonly Color _pitchBorder = new(14, 29, 20, 255);
        private readonly Color _pitchPerimeterLine = new(34, 58, 42, 235);
        private readonly Color _lineColor = new(235, 244, 238, 225);
        private readonly Color _goalPostColor = new(245, 248, 250, 255);
        private readonly Color _goalNetColor = new(215, 228, 220, 72);

        public PitchRenderer(Vector2 origin, float scale, AssetManager assets)
        {
            ScreenOrigin = origin;
            Scale = scale;
            Assets = assets;
        }

        public Vector2 WorldToScreen(Vector2D worldPos)
        {
            return new Vector2(ScreenOrigin.X + worldPos.X * Scale, ScreenOrigin.Y + worldPos.Y * Scale);
        }

        public Vector2D ScreenToWorld(Vector2 screenPos)
        {
            return new Vector2D((screenPos.X - ScreenOrigin.X) / Scale, (screenPos.Y - ScreenOrigin.Y) / Scale);
        }

        public void DrawPitch()
        {
            float halfLengthPx = PitchDimensions.HalfLength * Scale;
            float halfWidthPx = PitchDimensions.HalfWidth * Scale;
            float lineThick = MathF.Max(1.6f, 0.20f * Scale);
            float apron = MathF.Max(24f, 3.5f * Scale);
            float spotR = MathF.Max(2.5f, 0.30f * Scale);

            int pitchLeft = (int)(ScreenOrigin.X - halfLengthPx);
            int pitchTop = (int)(ScreenOrigin.Y - halfWidthPx);
            int pitchWidth = (int)(halfLengthPx * 2);
            int pitchHeight = (int)(halfWidthPx * 2);

            // 1. Draw calibrated outer turf apron with crisp architectural border
            Rectangle outerApron = new(pitchLeft - apron, pitchTop - apron, pitchWidth + apron * 2f, pitchHeight + apron * 2f);
            Raylib.DrawRectangleRec(outerApron, _pitchBorder);
            Raylib.DrawRectangleLinesEx(outerApron, MathF.Max(1.0f, lineThick * 0.55f), _pitchPerimeterLine);

            // 2. Draw Pitch Surface (100% Procedural Mowed Lawn Stripes)
            int stripeCount = 18;
            float stripeWidth = (float)pitchWidth / stripeCount;
            for (int i = 0; i < stripeCount; i++)
            {
                Color stripeColor = (i % 2 == 0) ? _grassDark : _grassLight;
                Raylib.DrawRectangle((int)(pitchLeft + i * stripeWidth), pitchTop, (int)MathF.Ceiling(stripeWidth), pitchHeight, stripeColor);
            }

            // Chalk Lines
            Raylib.DrawRectangleLinesEx(new Rectangle(pitchLeft, pitchTop, pitchWidth, pitchHeight), lineThick, _lineColor);
            Raylib.DrawLineEx(new Vector2(ScreenOrigin.X, pitchTop), new Vector2(ScreenOrigin.X, pitchTop + pitchHeight), lineThick, _lineColor);
            float ccR = PitchDimensions.CenterCircleRadius * Scale;
            Raylib.DrawRing(ScreenOrigin, ccR - lineThick * 0.5f, ccR + lineThick * 0.5f, 0f, 360f, 64, _lineColor);
            Raylib.DrawCircleV(ScreenOrigin, spotR, _lineColor);
            DrawBoxElements(-1, lineThick, spotR);
            DrawBoxElements(1, lineThick, spotR);

            // 3. Corner Arcs & Corner Flags (true 90-degree interior quadrants, zero apron bleed)
            DrawCornerArcsAndFlags(pitchLeft, pitchTop, pitchWidth, pitchHeight, lineThick);

            // 4. Procedural 3D Depth Goal Posts and Nets
            DrawGoals(lineThick);
        }

        private void DrawCornerArcsAndFlags(int left, int top, int width, int height, float lineThick)
        {
            float r = MathF.Max(6.5f, PitchDimensions.CornerArcRadius * Scale * 1.45f);
            DrawQuarterArc(new Vector2(left, top), r, 0f, MathF.PI * 0.5f, lineThick);
            DrawQuarterArc(new Vector2(left + width, top), r, MathF.PI * 0.5f, MathF.PI, lineThick);
            DrawQuarterArc(new Vector2(left + width, top + height), r, MathF.PI, MathF.PI * 1.5f, lineThick);
            DrawQuarterArc(new Vector2(left, top + height), r, MathF.PI * 1.5f, MathF.PI * 2.0f, lineThick);

            if (Assets.HasCornerFlag)
            {
                float flagSize = MathF.Max(14f, 1.55f * Scale);
                float offX = 0.35f * flagSize;
                float offY = 0.78f * flagSize;
                Rectangle src = new(0, 0, Assets.CornerFlagTexture.Width, Assets.CornerFlagTexture.Height);

                Raylib.DrawTexturePro(Assets.CornerFlagTexture, src, new Rectangle(left - offX, top - offY, flagSize, flagSize), Vector2.Zero, 0f, Color.White);
                Raylib.DrawTexturePro(Assets.CornerFlagTexture, src, new Rectangle(left + width - offX * 0.8f, top - offY, flagSize, flagSize), Vector2.Zero, 0f, Color.White);
                Raylib.DrawTexturePro(Assets.CornerFlagTexture, src, new Rectangle(left - offX, top + height - offY, flagSize, flagSize), Vector2.Zero, 0f, Color.White);
                Raylib.DrawTexturePro(Assets.CornerFlagTexture, src, new Rectangle(left + width - offX * 0.8f, top + height - offY, flagSize, flagSize), Vector2.Zero, 0f, Color.White);
            }
        }

        private void DrawQuarterArc(Vector2 center, float radius, float startRad, float endRad, float lineThick)
        {
            const int segments = 10;
            float step = (endRad - startRad) / segments;
            Vector2 prev = new(center.X + MathF.Cos(startRad) * radius, center.Y + MathF.Sin(startRad) * radius);
            for (int i = 1; i <= segments; i++)
            {
                float a = startRad + step * i;
                Vector2 next = new(center.X + MathF.Cos(a) * radius, center.Y + MathF.Sin(a) * radius);
                Raylib.DrawLineEx(prev, next, lineThick, _lineColor);
                prev = next;
            }
        }

        private void DrawBoxElements(int side, float lineThick, float spotR)
        {
            float goalLineX = (side < 0) ? ScreenOrigin.X - PitchDimensions.HalfLength * Scale
                                         : ScreenOrigin.X + PitchDimensions.HalfLength * Scale;

            float penAreaWidthPx = PitchDimensions.PenaltyAreaWidth * Scale;
            float penAreaLenPx = PitchDimensions.PenaltyAreaLength * Scale;
            float penAreaTop = ScreenOrigin.Y - (penAreaWidthPx / 2f);

            float penAreaX = (side < 0) ? goalLineX : goalLineX - penAreaLenPx;
            Raylib.DrawRectangleLinesEx(new Rectangle(penAreaX, penAreaTop, penAreaLenPx, penAreaWidthPx), lineThick, _lineColor);

            // Goal Area (6-yard box)
            float goalAreaWidthPx = PitchDimensions.GoalAreaWidth * Scale;
            float goalAreaLenPx = PitchDimensions.GoalAreaLength * Scale;
            float goalAreaTop = ScreenOrigin.Y - (goalAreaWidthPx / 2f);
            float goalAreaX = (side < 0) ? goalLineX : goalLineX - goalAreaLenPx;
            Raylib.DrawRectangleLinesEx(new Rectangle(goalAreaX, goalAreaTop, goalAreaLenPx, goalAreaWidthPx), lineThick, _lineColor);

            // Penalty Spot
            float spotX = (side < 0) ? goalLineX + PitchDimensions.PenaltySpotDistance * Scale
                                     : goalLineX - PitchDimensions.PenaltySpotDistance * Scale;
            Raylib.DrawCircleV(new Vector2(spotX, ScreenOrigin.Y), spotR, _lineColor);
        }

        private void DrawGoals(float lineThick)
        {
            float halfWidthPx = PitchDimensions.GoalHalfWidth * Scale; // 4.10m
            float depthPx = PitchDimensions.GoalDepth * Scale;          // 2.44m
            float rearHalfWidthPx = 3.90f * Scale;                     // 7.80m tapered rear width

            float homeLineX = ScreenOrigin.X - PitchDimensions.HalfLength * Scale;
            float awayLineX = ScreenOrigin.X + PitchDimensions.HalfLength * Scale;

            // Draw Home Goal (Left, extending backwards -X)
            Draw3DGoal(homeLineX, -depthPx, halfWidthPx, rearHalfWidthPx, lineThick);

            // Draw Away Goal (Right, extending backwards +X)
            Draw3DGoal(awayLineX, depthPx, halfWidthPx, rearHalfWidthPx, lineThick);
        }

        private void Draw3DGoal(float goalLineX, float depthOffset, float frontHalfWidthPx, float rearHalfWidthPx, float lineThick)
        {
            float backX = goalLineX + depthOffset;
            float topYFront = ScreenOrigin.Y - frontHalfWidthPx;
            float botYFront = ScreenOrigin.Y + frontHalfWidthPx;
            float topYBack = ScreenOrigin.Y - rearHalfWidthPx;
            float botYBack = ScreenOrigin.Y + rearHalfWidthPx;

            float minX = MathF.Min(goalLineX, backX);
            float maxX = MathF.Max(goalLineX, backX);
            Raylib.DrawRectangle((int)minX, (int)topYBack, (int)(maxX - minX), (int)(botYBack - topYBack), _goalNetColor);

            // Volumetric mesh grid
            float step = 0.30f * Scale;
            float meshThick = MathF.Max(1.0f, lineThick * 0.55f);
            if (step > 2f)
            {
                for (float yOffset = -rearHalfWidthPx; yOffset <= rearHalfWidthPx; yOffset += step)
                {
                    float yFront = ScreenOrigin.Y + (yOffset / rearHalfWidthPx) * frontHalfWidthPx;
                    float yBack = ScreenOrigin.Y + yOffset;
                    Raylib.DrawLineEx(new Vector2(goalLineX, yFront), new Vector2(backX, yBack), meshThick, _goalNetColor);
                }
                for (float x = minX; x <= maxX; x += step)
                {
                    float t = (x - minX) / (maxX - minX);
                    float curHalfW = frontHalfWidthPx * (1f - t) + rearHalfWidthPx * t;
                    Raylib.DrawLineEx(new Vector2(x, ScreenOrigin.Y - curHalfW), new Vector2(x, ScreenOrigin.Y + curHalfW), meshThick, _goalNetColor);
                }
            }

            // Rear stanchion and back frame
            Raylib.DrawLineEx(new Vector2(backX, topYBack), new Vector2(backX, botYBack), lineThick, new Color(200, 205, 200, 255));

            // Depth bars connecting front posts to back stanchions
            Raylib.DrawLineEx(new Vector2(goalLineX, topYFront), new Vector2(backX, topYBack), lineThick, _goalPostColor);
            Raylib.DrawLineEx(new Vector2(goalLineX, botYFront), new Vector2(backX, botYBack), lineThick, _goalPostColor);

            // Goalposts on goal line
            float postThick = lineThick * 1.25f;
            float postRadius = MathF.Max(2.5f, 0.25f * Scale);
            Raylib.DrawLineEx(new Vector2(goalLineX, topYFront), new Vector2(goalLineX, botYFront), postThick, _goalPostColor);
            Raylib.DrawCircleV(new Vector2(goalLineX, topYFront), postRadius, _goalPostColor);
            Raylib.DrawCircleV(new Vector2(goalLineX, botYFront), postRadius, _goalPostColor);
        }
    }
}
