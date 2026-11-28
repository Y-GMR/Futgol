namespace Futgol.Visualizer.Rendering
{
    using System;
    using System.Collections.Generic;
    using System.Numerics;
    using Futgol.Engine.Entities;
    using Futgol.Engine.Math;
    using Futgol.Visualizer.UI;
    using Raylib_cs;

    public class EntityRenderer
    {
        private readonly PitchRenderer _pitch;
        private readonly AssetManager _assets;
        private float _ballRotation = 0f;
        private readonly List<(Vector2D GroundPos, float Height)> _ballTrail = new(28);

        private readonly Color _gkRingColor = new(224, 180, 62, 210);
        private readonly Color _selectedMarker = new(242, 242, 242, 245);
        private readonly Color _ballColor = new(242, 242, 242, 255);
        private readonly Color _ballShadow = new(8, 18, 10, 145);
        private readonly Color _shapeCollar = new(240, 240, 240, 245);
        private readonly Color _outerContrastRim = new(17, 17, 17, 220);

        private static readonly string[] s_numStrings = new string[100];
        static EntityRenderer()
        {
            for (int i = 0; i < 100; i++)
            {
                s_numStrings[i] = i.ToString();
            }
        }

        public EntityRenderer(PitchRenderer pitch, AssetManager assets)
        {
            _pitch = pitch;
            _assets = assets;
        }

        public void DrawTeam(Team team, Player? selectedPlayer)
        {
            var players = team.Players;
            int count = players.Count;
            Color teamColor = BroadcastTheme.FromRgba(team.PrimaryColorRgba);
            float luminance = teamColor.R * 0.299f + teamColor.G * 0.587f + teamColor.B * 0.114f;
            Color digitInk = (luminance > 180f) ? BroadcastTheme.GroundCanvas : BroadcastTheme.InkPrimary;
            float unit = MathF.Max(0.75f, _pitch.Scale / 9.0f);
            float radius = MathF.Max(7.2f, _pitch.Scale * 0.96f);

            for (int i = 0; i < count; i++)
            {
                var player = players[i];
                if (player.IsUnavailable) continue;
                Vector2 screenPos = _pitch.WorldToScreen(player.Position);

                // 1. Consistent circular collider representation across teams and GK stances
                Raylib.DrawCircleV(screenPos, radius + 2.2f * unit, _outerContrastRim);
                Raylib.DrawCircleV(screenPos, radius + 1.3f * unit, _shapeCollar);
                Raylib.DrawCircleV(screenPos, radius, teamColor);

                // 2. Goalkeeper gold identification ring
                if (player.Role == PlayerRole.GK)
                {
                    Raylib.DrawRing(screenPos, radius + 3.0f * unit, radius + 4.4f * unit, 0f, 360f, 28, _gkRingColor);
                }

                // 3. Restrained sprint motion trail (clean neutral-frost stroke, zero cyber-neon)
                if (player.IsSprinting && (player.State == PlayerState.ChasingBall || player.HasBall) && player.Velocity.LengthSquared() > 5.8f * 5.8f)
                {
                    Raylib.DrawRing(screenPos, radius + 1.8f * unit, radius + 3.0f * unit, 0f, 360f, 28, new Color(220, 228, 236, 115));
                    Vector2 screenVel = new Vector2(player.Velocity.X, player.Velocity.Y) * _pitch.Scale;
                    if (screenVel.LengthSquared() > 1.0f)
                    {
                        Vector2 trailEnd = screenPos - Vector2.Normalize(screenVel) * (8.5f * unit);
                        Raylib.DrawLineEx(screenPos, trailEnd, 1.5f * unit, new Color(220, 228, 236, 120));
                    }
                }

                // 4. Selection marker
                if (player == selectedPlayer)
                {
                    DrawSelectionIndicator(screenPos, radius, unit);
                }

                // 5. Ball carrier ring & touch placement cue
                if (player.HasBall)
                {
                    Raylib.DrawRing(screenPos, radius + 2.0f * unit, radius + 3.2f * unit, 0f, 360f, 28, new Color(242, 242, 242, 200));
                    Vector2 touchScreenPos = _pitch.WorldToScreen(player.Position + player.DribbleTouchOffset);
                    Raylib.DrawLineEx(screenPos, touchScreenPos, 1.4f * unit, new Color(228, 228, 228, 135));

                    if (player.IsShielding)
                    {
                        Raylib.DrawRing(screenPos, radius + 3.8f * unit, radius + 5.0f * unit, 0f, 360f, 28, new Color(200, 210, 220, 170));
                    }
                }

                // 6. Anti-aliased jersey number centered optically inside collider
                int num = (player.Number >= 0 && player.Number < 100) ? player.Number : 0;
                float digitSize = MathF.Max(8.5f, radius * 1.15f);
                BroadcastTheme.DrawCenteredText(s_numStrings[num], screenPos, digitSize, digitInk, spacing: 0.4f, role: FontRole.Condensed);

                // 7. Broadcast Yellow Card indicator badge (sharp rectangle top-right)
                if (player.YellowCards > 0)
                {
                    int pad = Math.Max(1, (int)MathF.Round(unit));
                    int badgeW = Math.Max(4, (int)MathF.Round(5.0f * unit));
                    int badgeH = Math.Max(6, (int)MathF.Round(7.0f * unit));
                    int badgeX = (int)(screenPos.X + radius - unit);
                    int badgeY = (int)(screenPos.Y - radius - 2.0f * unit);
                    Raylib.DrawRectangle(badgeX - pad, badgeY - pad, badgeW + pad * 2, badgeH + pad * 2, BroadcastTheme.GroundCanvas);
                    Raylib.DrawRectangle(badgeX, badgeY, badgeW, badgeH, BroadcastTheme.YellowCard);
                }
            }
        }

        public void DrawBall(Ball ball, float dt = 0.016f)
        {
            float unit = MathF.Max(0.75f, _pitch.Scale / 9.0f);
            Vector2 groundPos = _pitch.WorldToScreen(ball.Position);
            float heightPx = ball.Height * _pitch.Scale;
            float ballSpeed = ball.Velocity.Length();

            bool hasSpecialAero = ball.IsKnuckleball
                || ball.LastKickType == KickType.Knuckle
                || ball.LastKickType == KickType.Curve
                || ball.LastKickType == KickType.Power
                || MathF.Abs(ball.Spin) >= 2.2f
                || ball.IsSupercriticalPowerShot;

            if (ball.Owner == null && ballSpeed > 9.5f && hasSpecialAero)
            {
                if (_ballTrail.Count > 0 && _ballTrail[^1].GroundPos.DistanceTo(ball.Position) > 7.5f)
                {
                    _ballTrail.Clear();
                }

                if (_ballTrail.Count == 0 || _ballTrail[^1].GroundPos.DistanceTo(ball.Position) >= 0.35f)
                {
                    _ballTrail.Add((ball.Position, ball.Height));
                    if (_ballTrail.Count > 26)
                        _ballTrail.RemoveAt(0);
                }

                if (_ballTrail.Count >= 2)
                {
                    byte baseR = 215, baseG = 225, baseB = 235;
                    if (ball.IsKnuckleball || ball.LastKickType == KickType.Knuckle)
                    {
                        baseR = 218; baseG = 158; baseB = 62;
                    }
                    else if (ball.IsSupercriticalPowerShot || (ball.LastKickType == KickType.Power && MathF.Abs(ball.Spin) < 2.2f))
                    {
                        baseR = 232; baseG = 186; baseB = 64;
                    }

                    int trailCount = _ballTrail.Count;
                    for (int i = 1; i < trailCount; i++)
                    {
                        float t = (float)i / trailCount;
                        Vector2 p0 = _pitch.WorldToScreen(_ballTrail[i - 1].GroundPos);
                        Vector2 p1 = _pitch.WorldToScreen(_ballTrail[i].GroundPos);
                        p0.Y -= _ballTrail[i - 1].Height * _pitch.Scale;
                        p1.Y -= _ballTrail[i].Height * _pitch.Scale;

                        byte alpha = (byte)Math.Clamp((int)(t * 175f), 16, 180);
                        float width = (1.2f + t * 3.2f) * unit;
                        Raylib.DrawLineEx(p0, p1, width, new Color(baseR, baseG, baseB, alpha));
                    }
                }
            }
            else if (ball.Owner != null || ballSpeed < 7.0f)
            {
                _ballTrail.Clear();
            }

            float shadowRadius = MathF.Max(2.5f * unit, (0.50f * _pitch.Scale) - (ball.Height * 0.036f * _pitch.Scale));
            Raylib.DrawCircleV(groundPos, shadowRadius, _ballShadow);

            _ballRotation += (ball.Spin * 57.3f * dt) + (ballSpeed * 16.0f * dt);

            Vector2 elevatedPos = new(groundPos.X, groundPos.Y - heightPx);
            float ballRadius = MathF.Max(4.2f, (0.50f * _pitch.Scale) + (ball.Height * 0.045f * _pitch.Scale));

            if (_assets.HasBall)
            {
                var tex = _assets.ActiveBallTexture;
                float ballDiameter = ballRadius * 2.2f;
                Rectangle src = new(0, 0, tex.Width, tex.Height);
                Rectangle dest = new(elevatedPos.X, elevatedPos.Y, ballDiameter, ballDiameter);
                Vector2 origin = new(ballDiameter / 2f, ballDiameter / 2f);
                Raylib.DrawTexturePro(tex, src, dest, origin, _ballRotation, Color.White);
            }
            else
            {
                Raylib.DrawCircleV(elevatedPos, ballRadius + 0.8f * unit, BroadcastTheme.GroundCanvas);
                Raylib.DrawCircleV(elevatedPos, ballRadius, _ballColor);
            }
        }

        public void DrawOfficials(IReadOnlyList<MatchOfficial> officials)
        {
            float outerRadius = MathF.Max(6.5f, 0.74f * _pitch.Scale);
            float innerRadius = MathF.Max(5.2f, 0.58f * _pitch.Scale);
            float labelSize = MathF.Max(8.5f, 0.92f * _pitch.Scale);
            int count = officials.Count;
            for (int i = 0; i < count; i++)
            {
                var off = officials[i];
                Vector2 screenPos = _pitch.WorldToScreen(off.Position);

                Raylib.DrawCircleV(screenPos, outerRadius, BroadcastTheme.GroundCanvas);
                Raylib.DrawCircleV(screenPos, innerRadius, BroadcastTheme.YellowCard);
                BroadcastTheme.DrawCenteredText("R", screenPos, labelSize, BroadcastTheme.GroundCanvas, spacing: 0f, role: FontRole.Condensed);
            }
        }

        private void DrawSelectionIndicator(Vector2 center, float radius, float unit)
        {
            Raylib.DrawRing(center, radius + 3.8f * unit, radius + 5.2f * unit, 0f, 360f, 28, new Color(242, 242, 242, 225));

            float markerY = center.Y - radius - 7.5f * unit;
            Vector2 pTip = new(center.X, markerY + 4.0f * unit);
            Vector2 pLeft = new(center.X - 4.5f * unit, markerY - 2.5f * unit);
            Vector2 pRight = new(center.X + 4.5f * unit, markerY - 2.5f * unit);
            Raylib.DrawTriangle(pTip, pLeft, pRight, _selectedMarker);
        }
    }
}
