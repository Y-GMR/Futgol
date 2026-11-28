namespace Futgol.Visualizer.UI
{
    using System;
    using System.Numerics;
    using Futgol.Engine.Entities;
    using Futgol.Visualizer.Rendering;
    using Raylib_cs;

    public class PlayerInspector
    {
        private int _cachedPlayerId = -1;
        private int _cachedAdaptedMinute = -2;
        private string _cachedHeader = string.Empty;
        private string _cachedRole = string.Empty;
        private string _cachedPaceVal = string.Empty;
        private string _cachedShootVal = string.Empty;
        private string _cachedPassVal = string.Empty;
        private string _cachedDribVal = string.Empty;
        private string _cachedDefVal = string.Empty;
        private string _cachedPhysVal = string.Empty;

        private float _statPace = 0f;
        private float _statShoot = 0f;
        private float _statPass = 0f;
        private float _statDrib = 0f;
        private float _statDef = 0f;
        private float _statPhys = 0f;

        public bool DrawInspector(
            Player? player,
            int panelX,
            int topY,
            int panelW,
            int panelH,
            float alphaScale,
            Team? homeTeam,
            Team? awayTeam,
            Vector2 mousePos,
            bool mouseDown,
            bool mouseReleased)
        {
            if (player == null || alphaScale <= 0.01f) return false;

            bool closeClicked = false;
            Team? playerTeam = (player.TeamId == 0) ? homeTeam : awayTeam;
            int adaptedMin = playerTeam?.LastAdaptedMinute ?? 0;

            Raylib.DrawRectangle(panelX, topY, panelW, panelH, BroadcastTheme.WithAlpha(BroadcastTheme.Surface1, alphaScale));
            Raylib.DrawLine(panelX, topY, panelX, topY + panelH, BroadcastTheme.WithAlpha(BroadcastTheme.BorderSubtle, alphaScale));

            if (player.Id != _cachedPlayerId || adaptedMin != _cachedAdaptedMinute)
            {
                _cachedPlayerId = player.Id;
                _cachedAdaptedMinute = adaptedMin;
                _cachedHeader = $"#{player.Number} {player.Name}";
                string rating = BroadcastTheme.Fmt1(player.Attributes.CalculateRoleRating(player.Role));
                _cachedRole = $"{player.Role}   {rating} Rating   {player.Attributes.AcceleRATE}";

                _statPace = player.Attributes.Pace;
                _statShoot = player.Attributes.ShootingOverall;
                _statPass = player.Attributes.PassingOverall;
                _statDrib = player.Attributes.DribblingOverall;
                _statDef = player.Attributes.DefendingOverall;
                _statPhys = player.Attributes.PhysicalOverall;

                _cachedPaceVal = BroadcastTheme.Fmt0(_statPace);
                _cachedShootVal = BroadcastTheme.Fmt0(_statShoot);
                _cachedPassVal = BroadcastTheme.Fmt0(_statPass);
                _cachedDribVal = BroadcastTheme.Fmt0(_statDrib);
                _cachedDefVal = BroadcastTheme.Fmt0(_statDef);
                _cachedPhysVal = BroadcastTheme.Fmt0(_statPhys);
            }

            int innerX = panelX + 18;
            int innerW = panelW - 36;

            // 1. Identity Block (sentence case, no uppercase kickers, no middots)
            string teamName = playerTeam != null ? playerTeam.Name : ((player.TeamId == 0) ? "Home FC" : "Away FC");
            string tacticName = playerTeam?.Tactics.DisplayName ?? "";
            Color teamTint = BroadcastTheme.BrightenForDarkUi(
                playerTeam != null ? BroadcastTheme.FromRgba(playerTeam.PrimaryColorRgba) : BroadcastTheme.InkSecondary,
                0.38f);

            int y = topY + 16;
            BroadcastTheme.DrawText(teamName, innerX, y, 12.5f, BroadcastTheme.WithAlpha(teamTint, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.Medium);
            if (!string.IsNullOrEmpty(tacticName))
            {
                float teamNameW = BroadcastTheme.MeasureWidth(teamName, 12.5f, BroadcastTheme.DefaultFontSpacing, FontRole.Medium);
                BroadcastTheme.DrawText(tacticName, innerX + teamNameW + 10, y, 12f, BroadcastTheme.WithAlpha(BroadcastTheme.InkMuted, alphaScale));
            }

            Rectangle closeRect = new(panelX + panelW - 40, topY + 12, 24, 24);
            if (alphaScale > 0.7f && BroadcastTheme.DrawChipButton(closeRect, "X", false, BroadcastTheme.ActiveAccent, mousePos, mouseDown, mouseReleased, out _, 12f))
            {
                closeClicked = true;
            }

            y += 20;
            BroadcastTheme.DrawText(BroadcastTheme.TruncateToWidth(_cachedHeader, 19f, innerW - 22), innerX, y, 19f, BroadcastTheme.WithAlpha(BroadcastTheme.InkPrimary, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.Bold);

            if (player.IsInjured)
            {
                BroadcastTheme.DrawText("INJ", innerX + innerW - 32, y + 3, 12f, BroadcastTheme.WithAlpha(BroadcastTheme.RedCard, alphaScale));
            }
            else if (player.IsMinorInjured)
            {
                BroadcastTheme.DrawText("KNK", innerX + innerW - 36, y + 3, 12f, BroadcastTheme.WithAlpha(BroadcastTheme.SignalAmber, alphaScale));
            }
            else if (player.RedCards > 0)
            {
                Raylib.DrawRectangle(innerX + innerW - 14, y + 2, 10, 14, BroadcastTheme.WithAlpha(BroadcastTheme.RedCard, alphaScale));
            }
            else if (player.YellowCards > 0)
            {
                Raylib.DrawRectangle(innerX + innerW - 14, y + 2, 10, 14, BroadcastTheme.WithAlpha(BroadcastTheme.YellowCard, alphaScale));
            }

            y += 24;
            BroadcastTheme.DrawText(_cachedRole, innerX, y, 12.5f, BroadcastTheme.WithAlpha(BroadcastTheme.InkSecondary, alphaScale));

            if (!string.IsNullOrEmpty(player.PerMinuteTacticalModSummary))
            {
                y += 18;
                string modStr = BroadcastTheme.TruncateToWidth(BroadcastTheme.NormalizeDecimalCommas(player.PerMinuteTacticalModSummary), 12f, innerW);
                BroadcastTheme.DrawText(modStr, innerX, y, 12f, BroadcastTheme.WithAlpha(BroadcastTheme.InkMuted, alphaScale));
            }

            y += 22;
            Raylib.DrawLine(innerX, y, innerX + innerW, y, BroadcastTheme.WithAlpha(BroadcastTheme.Divider, alphaScale));

            // 2. Locomotion & Stamina (restrained monochrome meters; amber strictly on low stamina)
            float currentSpeed = player.Velocity.Length();
            float maxSprint = player.Attributes.GetMaxSprintSpeed();
            float speedPercent = MathF.Min(1.0f, currentSpeed / MathF.Max(1.0f, maxSprint));

            string runningState = ResolveMovementState(player, currentSpeed, maxSprint);
            Color speedTextColor = player.IsSprinting ? BroadcastTheme.InkPrimary : BroadcastTheme.InkSecondary;

            y += 14;
            BroadcastTheme.DrawText("Movement", innerX, y, 12.5f, BroadcastTheme.WithAlpha(BroadcastTheme.InkSecondary, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.Medium);
            float runStateW = BroadcastTheme.MeasureWidth(runningState, 12.5f);
            BroadcastTheme.DrawText(runningState, innerX + innerW - runStateW, y, 12.5f, BroadcastTheme.WithAlpha(speedTextColor, alphaScale));

            y += 19;
            string speedNum = $"{BroadcastTheme.Fmt1(currentSpeed)} m/s";
            string maxNum = $"/ {BroadcastTheme.Fmt1(maxSprint)} max";
            BroadcastTheme.DrawText(speedNum, innerX, y, 14.5f, BroadcastTheme.WithAlpha(BroadcastTheme.InkPrimary, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.MonoBold);
            float speedNumW = BroadcastTheme.MeasureWidth(speedNum, 14.5f, BroadcastTheme.DefaultFontSpacing, FontRole.MonoBold);
            BroadcastTheme.DrawText(maxNum, innerX + speedNumW + 6, y + 2, 12f, BroadcastTheme.WithAlpha(BroadcastTheme.InkMuted, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.Mono);

            y += 20;
            Raylib.DrawRectangle(innerX, y, innerW, 5, BroadcastTheme.WithAlpha(BroadcastTheme.Surface3, alphaScale));
            int speedFillW = (int)(innerW * speedPercent);
            if (speedFillW > 0)
            {
                Raylib.DrawRectangle(innerX, y, speedFillW, 5, BroadcastTheme.WithAlpha(BroadcastTheme.InkSecondary, alphaScale));
            }

            y += 16;
            BroadcastTheme.DrawText("Stamina", innerX, y, 12.5f, BroadcastTheme.WithAlpha(BroadcastTheme.InkSecondary, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.Medium);
            string stamLabel = $"Burst {(int)player.BurstStamina}% / Match {(int)player.MatchStamina}%";
            float stamLabelW = BroadcastTheme.MeasureWidth(stamLabel, 12f, BroadcastTheme.DefaultFontSpacing, FontRole.Mono);
            BroadcastTheme.DrawText(stamLabel, innerX + innerW - stamLabelW, y, 12f, BroadcastTheme.WithAlpha(BroadcastTheme.InkMuted, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.Mono);

            y += 18;
            Raylib.DrawRectangle(innerX, y, innerW, 5, BroadcastTheme.WithAlpha(BroadcastTheme.Surface3, alphaScale));
            int matchCapW = (int)(innerW * (player.MatchStamina / 100f));
            int burstFillW = (int)(innerW * (player.BurstStamina / 100f));
            Raylib.DrawRectangle(innerX, y, matchCapW, 5, BroadcastTheme.WithAlpha(new Color(98, 98, 98, 255), alphaScale));
            Color burstBarCol = (player.BurstStamina < 25f) ? BroadcastTheme.SignalAmber : BroadcastTheme.InkPrimary;
            Raylib.DrawRectangle(innerX, y, burstFillW, 5, BroadcastTheme.WithAlpha(burstBarCol, alphaScale));

            y += 18;
            Raylib.DrawLine(innerX, y, innerX + innerW, y, BroadcastTheme.WithAlpha(BroadcastTheme.Divider, alphaScale));

            // 3. Attributes Open 2x3 Matrix (monochrome tonal weight scale, zero bento cards)
            y += 14;
            BroadcastTheme.DrawText("Attributes", innerX, y, 12.5f, BroadcastTheme.WithAlpha(BroadcastTheme.InkSecondary, alphaScale));
            string adaptedTag = "Match adapted";
            float adaptedTagW = BroadcastTheme.MeasureWidth(adaptedTag, 12f);
            BroadcastTheme.DrawText(adaptedTag, innerX + innerW - adaptedTagW, y, 12f, BroadcastTheme.WithAlpha(BroadcastTheme.InkMuted, alphaScale));

            const int colGap = 16;
            int colW = (innerW - colGap * 2) / 3;
            int row1Y = y + 22;
            int row2Y = row1Y + 34;

            DrawOpenStatCell(innerX, row1Y, colW, "PAC", _cachedPaceVal, _statPace, alphaScale);
            DrawOpenStatCell(innerX + colW + colGap, row1Y, colW, "SHO", _cachedShootVal, _statShoot, alphaScale);
            DrawOpenStatCell(innerX + (colW + colGap) * 2, row1Y, colW, "PAS", _cachedPassVal, _statPass, alphaScale);

            Raylib.DrawLine(innerX, row2Y - 7, innerX + innerW, row2Y - 7, BroadcastTheme.WithAlpha(BroadcastTheme.Divider, alphaScale * 0.7f));

            DrawOpenStatCell(innerX, row2Y, colW, "DRI", _cachedDribVal, _statDrib, alphaScale);
            DrawOpenStatCell(innerX + colW + colGap, row2Y, colW, "DEF", _cachedDefVal, _statDef, alphaScale);
            DrawOpenStatCell(innerX + (colW + colGap) * 2, row2Y, colW, "PHY", _cachedPhysVal, _statPhys, alphaScale);

            y = row2Y + 34;
            Raylib.DrawLine(innerX, y, innerX + innerW, y, BroadcastTheme.WithAlpha(BroadcastTheme.Divider, alphaScale));

            // 4. Live Pitch State Specification Row
            y += 14;
            string posStr = $"({BroadcastTheme.Fmt1(player.Position.X)}m, {BroadcastTheme.Fmt1(player.Position.Y)}m)";
            string foulsStr = $"{player.FoulsCommitted}";
            string cardStr = $"Y{player.YellowCards} R{player.RedCards}";

            BroadcastTheme.DrawText("Position", innerX, y, 12f, BroadcastTheme.WithAlpha(BroadcastTheme.InkMuted, alphaScale));
            BroadcastTheme.DrawText(posStr, innerX, y + 16, 12.5f, BroadcastTheme.WithAlpha(BroadcastTheme.InkPrimary, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.Mono);

            int col2X = innerX + (int)(innerW * 0.54f);
            BroadcastTheme.DrawText("Fouls", col2X, y, 12f, BroadcastTheme.WithAlpha(BroadcastTheme.InkMuted, alphaScale));
            BroadcastTheme.DrawText(foulsStr, col2X, y + 16, 12.5f, BroadcastTheme.WithAlpha(BroadcastTheme.InkPrimary, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.MonoBold);

            int col3X = innerX + (int)(innerW * 0.78f);
            BroadcastTheme.DrawText("Cards", col3X, y, 12f, BroadcastTheme.WithAlpha(BroadcastTheme.InkMuted, alphaScale));
            Color cardInk = player.RedCards > 0 ? BroadcastTheme.RedCard : (player.YellowCards > 0 ? BroadcastTheme.YellowCard : BroadcastTheme.InkPrimary);
            BroadcastTheme.DrawText(cardStr, col3X, y + 16, 12.5f, BroadcastTheme.WithAlpha(cardInk, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.MonoBold);

            y += 42;
            Raylib.DrawLine(innerX, y, innerX + innerW, y, BroadcastTheme.WithAlpha(BroadcastTheme.Divider, alphaScale));

            // 5. Tactical Intent Prose (sits directly on panel surface, zero boxed carditis)
            y += 14;
            BroadcastTheme.DrawText("Tactical Intent", innerX, y, 12.5f, BroadcastTheme.WithAlpha(BroadcastTheme.InkSecondary, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.Medium);

            string reasoning = string.IsNullOrEmpty(player.LastDecisionLog)
                ? "Holding tactical formation spacing"
                : player.LastDecisionLog;
            BroadcastTheme.DrawWrappedLines(reasoning, innerX, y + 20, 12.5f, innerW, 17f, 3, BroadcastTheme.WithAlpha(BroadcastTheme.InkPrimary, alphaScale));

            return closeClicked;
        }

        private static void DrawOpenStatCell(int x, int y, int w, string label, string valStr, float val, float alphaScale)
        {
            Color valColor = (val >= 82f)
                ? BroadcastTheme.InkPrimary
                : ((val >= 68f) ? BroadcastTheme.InkSecondary : BroadcastTheme.InkMuted);
            BroadcastTheme.DrawText(label, x, y + 3, 12f, BroadcastTheme.WithAlpha(BroadcastTheme.InkMuted, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.Medium);
            float valW = BroadcastTheme.MeasureWidth(valStr, 16f, BroadcastTheme.DefaultFontSpacing, FontRole.MonoBold);
            BroadcastTheme.DrawText(valStr, x + w - valW, y, 16f, BroadcastTheme.WithAlpha(valColor, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.MonoBold);
        }

        private static string ResolveMovementState(Player player, float currentSpeed, float maxSprint)
        {
            if (player.IsSprinting) return "Sprinting";
            if (currentSpeed > maxSprint * 0.55f) return "High intensity";
            if (player.HasBall) return "Carrying ball";
            if (currentSpeed > 1.2f) return "Tactical jog";
            return "Holding shape";
        }
    }
}
