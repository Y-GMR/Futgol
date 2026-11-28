namespace Futgol.Visualizer.Rendering
{
    using System;
    using System.Numerics;
    using Futgol.Engine.AI;
    using Futgol.Engine.Core;
    using Futgol.Engine.Entities;
    using Futgol.Engine.Math;
    using Futgol.Engine.Pitch;
    using Raylib_cs;

    public class DebugRenderer
    {
        private readonly PitchRenderer _pitch;
        private readonly PassOption[] _passBuffer = new PassOption[11];

        public bool ShowPassingLanes { get; set; } = true;
        public bool ShowTacticalAnchors { get; set; } = true;
        public bool ShowOffsideLines { get; set; } = true;
        public bool ShowVelocityVectors { get; set; } = true;

        public DebugRenderer(PitchRenderer pitch)
        {
            _pitch = pitch;
        }

        public void DrawDebugOverlays(MatchEngine match, Player? selectedPlayer)
        {
            if (ShowOffsideLines)
            {
                DrawOffsideLine(match.AwayTeam);
                DrawOffsideLine(match.HomeTeam);
            }

            if (ShowTacticalAnchors)
            {
                DrawAnchors(match.HomeTeam, new Color(180, 200, 220, 115));
                DrawAnchors(match.AwayTeam, new Color(215, 165, 165, 115));
            }

            if (selectedPlayer != null && !selectedPlayer.IsUnavailable)
            {
                DrawVisionCone(selectedPlayer, match);
            }

            if (ShowPassingLanes)
            {
                Player? focusPlayer = (selectedPlayer != null && !selectedPlayer.IsUnavailable)
                    ? selectedPlayer
                    : (match.HomeTeam.BallCarrier ?? match.AwayTeam.BallCarrier);
                if (focusPlayer != null && focusPlayer.HasBall && !focusPlayer.IsUnavailable)
                {
                    DrawPassingOptions(focusPlayer, match);
                }
            }

            if (ShowVelocityVectors)
            {
                DrawVelocities(match.HomeTeam);
                DrawVelocities(match.AwayTeam);
            }
        }

        private void DrawVisionCone(Player player, MatchEngine match)
        {
            TacticalMindEngine.GetVisionParameters(
                player,
                match.Ball,
                out Vector2D gazeDir,
                out float focusHalfAngleRad,
                out float peripheralHalfAngleRad,
                out _,
                out float blindSpotProximityRadius);

            Vector2 center = _pitch.WorldToScreen(player.Position);
            float gazeAngleRad = MathF.Atan2(gazeDir.Y, gazeDir.X);
            float proxScreenRadius = blindSpotProximityRadius * _pitch.Scale;

            const float maxVisualRange = 115.0f;
            const int periphSteps = 64;
            const int focusSteps = 40;
            const float occluderRadius = 0.48f;

            DrawRaytracedFan(player, match, gazeAngleRad - peripheralHalfAngleRad, gazeAngleRad + peripheralHalfAngleRad, periphSteps, maxVisualRange, occluderRadius,
                new Color(218, 175, 72, 20), new Color(218, 175, 72, 65));

            DrawRaytracedFan(player, match, gazeAngleRad - focusHalfAngleRad, gazeAngleRad + focusHalfAngleRad, focusSteps, maxVisualRange, occluderRadius,
                new Color(88, 196, 156, 30), new Color(88, 196, 156, 95));

            Vector2D toBall = match.Ball.Position - player.Position;
            float ballDist = toBall.Length();
            if (ballDist > 0.25f)
            {
                Vector2D ballDir = toBall / ballDist;
                float cosAngle = gazeDir.Dot(ballDir);
                if (cosAngle >= MathF.Cos(peripheralHalfAngleRad))
                {
                    float hitDist = CastVisionRay(player, ballDir, ballDist, occluderRadius, match);
                    Vector2 hitScreen = _pitch.WorldToScreen(player.Position + ballDir * hitDist);
                    bool occluded = hitDist < (ballDist - 0.15f);
                    Color losColor = occluded ? new Color(212, 82, 82, 165) : new Color(96, 205, 140, 155);
                    Raylib.DrawLineEx(center, hitScreen, occluded ? 1.8f : 1.3f, losColor);
                    if (occluded)
                    {
                        Raylib.DrawCircleV(hitScreen, 3.0f, new Color(212, 82, 82, 210));
                    }
                }
            }

            Raylib.DrawCircleLines((int)center.X, (int)center.Y, proxScreenRadius, new Color(215, 110, 110, 88));
        }

        private void DrawRaytracedFan(
            Player observer,
            MatchEngine match,
            float startAngle,
            float endAngle,
            int steps,
            float maxRange,
            float occluderRadius,
            Color fillColor,
            Color edgeColor)
        {
            Vector2 center = _pitch.WorldToScreen(observer.Position);
            float stepAngle = (endAngle - startAngle) / steps;
            Vector2 prevScreen = Vector2.Zero;

            for (int s = 0; s <= steps; s++)
            {
                float a = startAngle + stepAngle * s;
                Vector2D dir = new Vector2D(MathF.Cos(a), MathF.Sin(a));
                float rayDist = CastVisionRay(observer, dir, maxRange, occluderRadius, match);
                Vector2 currScreen = _pitch.WorldToScreen(observer.Position + dir * rayDist);

                if (s > 0)
                {
                    Raylib.DrawTriangle(center, currScreen, prevScreen, fillColor);
                    Raylib.DrawLineEx(prevScreen, currScreen, 1.0f, edgeColor);
                }
                if (s == 0 || s == steps)
                {
                    Raylib.DrawLineEx(center, currScreen, 1.0f, edgeColor);
                }
                prevScreen = currScreen;
            }
        }

        private static float CastVisionRay(Player observer, Vector2D rayDir, float maxRange, float occluderRadius, MatchEngine match)
        {
            float bestT = ClipRayToPitch(observer.Position, rayDir, maxRange);
            float radSq = occluderRadius * occluderRadius;

            var all = match.AllPlayers;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (p == observer || p.IsUnavailable) continue;

                Vector2D oc = p.Position - observer.Position;
                float proj = oc.Dot(rayDir);
                if (proj <= 0.25f || proj >= bestT) continue;

                float distSq = oc.LengthSquared() - proj * proj;
                if (distSq < radSq)
                {
                    float halfChord = MathF.Sqrt(MathF.Max(0f, radSq - distSq));
                    float hitT = proj - halfChord;
                    if (hitT > 0.25f && hitT < bestT)
                    {
                        bestT = hitT;
                    }
                }
            }

            return bestT;
        }

        private static float ClipRayToPitch(Vector2D origin, Vector2D dir, float maxRange)
        {
            float tMax = maxRange;
            const float pad = 1.5f;
            float minX = -PitchDimensions.HalfLength - pad;
            float maxX = PitchDimensions.HalfLength + pad;
            float minY = -PitchDimensions.HalfWidth - pad;
            float maxY = PitchDimensions.HalfWidth + pad;

            if (MathF.Abs(dir.X) > 1e-5f)
            {
                float tx = (dir.X > 0f) ? (maxX - origin.X) / dir.X : (minX - origin.X) / dir.X;
                if (tx > 0f && tx < tMax) tMax = tx;
            }
            if (MathF.Abs(dir.Y) > 1e-5f)
            {
                float ty = (dir.Y > 0f) ? (maxY - origin.Y) / dir.Y : (minY - origin.Y) / dir.Y;
                if (ty > 0f && ty < tMax) tMax = ty;
            }

            return MathF.Max(0.5f, tMax);
        }

        private void DrawOffsideLine(Team defendingTeam)
        {
            int defDir = defendingTeam.AttackDirection;
            float deepestX = (defDir > 0) ? 999f : -999f;
            float secondDeepestX = deepestX;

            var players = defendingTeam.Players;
            int count = players.Count;
            for (int i = 0; i < count; i++)
            {
                var p = players[i];
                if (p.IsUnavailable) continue;
                if (defDir > 0)
                {
                    if (p.Position.X < deepestX)
                    {
                        secondDeepestX = deepestX;
                        deepestX = p.Position.X;
                    }
                    else if (p.Position.X < secondDeepestX)
                    {
                        secondDeepestX = p.Position.X;
                    }
                }
                else
                {
                    if (p.Position.X > deepestX)
                    {
                        secondDeepestX = deepestX;
                        deepestX = p.Position.X;
                    }
                    else if (p.Position.X > secondDeepestX)
                    {
                        secondDeepestX = p.Position.X;
                    }
                }
            }

            if (MathF.Abs(secondDeepestX) < PitchDimensions.HalfLength)
            {
                Vector2 top = _pitch.WorldToScreen(new Vector2D(secondDeepestX, -PitchDimensions.HalfWidth));
                Vector2 bottom = _pitch.WorldToScreen(new Vector2D(secondDeepestX, PitchDimensions.HalfWidth));
                Color offsideColor = (defendingTeam.TeamId == 0) ? new Color(110, 175, 228, 95) : new Color(224, 108, 104, 95);

                const float dash = 7f;
                const float gap = 5f;
                for (float y = top.Y; y < bottom.Y; y += (dash + gap))
                {
                    float yEnd = MathF.Min(bottom.Y, y + dash);
                    Raylib.DrawLineEx(new Vector2(top.X, y), new Vector2(top.X, yEnd), 1.3f, offsideColor);
                }
            }
        }

        private void DrawPassingOptions(Player carrier, MatchEngine match)
        {
            Team myTeam = (carrier.TeamId == 0) ? match.HomeTeam : match.AwayTeam;
            Team oppTeam = (carrier.TeamId == 0) ? match.AwayTeam : match.HomeTeam;

            int count = PassingEvaluator.EvaluateAllPasses(carrier, myTeam, oppTeam, match.Ball, _passBuffer);
            Vector2 startScreen = _pitch.WorldToScreen(carrier.Position);

            for (int i = 0; i < count; i++)
            {
                var opt = _passBuffer[i];
                Vector2 endScreen = _pitch.WorldToScreen(opt.TargetPosition);
                Color laneColor = opt.IsLaneClear ? new Color(84, 198, 132, 130) : new Color(216, 92, 92, 90);
                float thickness = MathF.Max(1.0f, opt.Score * 3.0f);

                Raylib.DrawLineEx(startScreen, endScreen, thickness, laneColor);
            }
        }

        private void DrawAnchors(Team team, Color color)
        {
            var players = team.Players;
            int count = players.Count;
            for (int i = 0; i < count; i++)
            {
                var p = players[i];
                if (p.IsUnavailable) continue;
                Vector2 anchorScreen = _pitch.WorldToScreen(p.HomePosition);
                Vector2 playerScreen = _pitch.WorldToScreen(p.Position);

                Raylib.DrawCircleLines((int)anchorScreen.X, (int)anchorScreen.Y, 3.8f, color);
                Raylib.DrawLineEx(playerScreen, anchorScreen, 1.0f, new Color((int)color.R, (int)color.G, (int)color.B, 55));
            }
        }

        private void DrawVelocities(Team team)
        {
            var players = team.Players;
            int count = players.Count;
            for (int i = 0; i < count; i++)
            {
                var p = players[i];
                if (p.IsUnavailable) continue;
                if (p.Velocity.LengthSquared() > 0.2f)
                {
                    Vector2 start = _pitch.WorldToScreen(p.Position);
                    Vector2 end = _pitch.WorldToScreen(p.Position + p.Velocity * 0.4f);
                    Raylib.DrawLineEx(start, end, 1.4f, new Color(224, 190, 62, 200));
                }
            }
        }
    }
}
