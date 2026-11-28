namespace Futgol.Visualizer.UI
{
    using System;
    using System.Collections.Generic;
    using System.Numerics;
    using Futgol.Engine.Core;
    using Futgol.Engine.Events;
    using Futgol.Visualizer.Rendering;
    using Raylib_cs;

    public class MatchHud
    {
        public bool ShowFullActionLog { get; set; } = false;

        private int _lastHomeGoals = -1;
        private int _lastAwayGoals = -1;
        private string _cachedScoreText = "0  -  0";

        private int _lastSecond = -1;
        private int _lastHalf = -1;
        private string _cachedTimeText = "00:00";
        private int _cachedTimeW = 46;

        private int _lastHomeShots = -1;
        private int _lastAwayShots = -1;
        private int _lastHomeSot = -1;
        private int _lastAwaySot = -1;
        private float _lastHomeXg = -1f;
        private float _lastAwayXg = -1f;
        private string _cachedShotsText = "Shots 0 (0) - 0 (0)   xG 0.00 - 0.00";

        private int _lastHomePassComp = -1;
        private int _lastAwayPassComp = -1;
        private int _lastHomePassAtt = -1;
        private int _lastAwayPassAtt = -1;
        private string _cachedPassText = "Passes 0/0 (0%) - 0/0 (0%)";

        private float _celebrationTimer = 0f;
        private float _speedPillAnimX = -1f;
        private float _speedPillTargetX = -1f;
        private string? _hoveredTooltipText = null;
        private Rectangle _hoveredControlRect = default;

        public void SnapSpeedIndicator(float simSpeed)
        {
            if (_speedPillTargetX > 0f)
            {
                _speedPillAnimX = _speedPillTargetX;
            }
        }

        public HudCommandResult DrawHud(
            MatchEngine match,
            int screenWidth,
            int screenHeight,
            float simSpeed,
            bool isPaused,
            bool showLanes,
            bool showOffside,
            bool showAnchors,
            bool showVectors,
            float dt,
            Vector2 mousePos,
            bool mouseDown,
            bool mouseReleased,
            string? readyUpdateVersion = null)
        {
            bool togglePause = false;
            float? setSpeed = null;
            bool newMatch = false;
            bool applyUpdate = false;
            bool toggleLanes = false;
            bool toggleOffside = false;
            bool toggleAnchors = false;
            bool toggleVectors = false;
            bool toggleLog = false;

            _hoveredTooltipText = null;

            // =========================================================================
            // 1. TOP BROADCAST HEADER (52px, Achromatic Charcoal Ground + Hairline Seam)
            // =========================================================================
            const int topH = BroadcastTheme.TopBarHeight;
            Raylib.DrawRectangle(0, 0, screenWidth, topH, BroadcastTheme.BarBg);
            Raylib.DrawLine(0, topH, screenWidth, topH, BroadcastTheme.BorderSubtle);

            Color homeCol = BroadcastTheme.FromRgba(match.HomeTeam.PrimaryColorRgba);
            Color awayCol = BroadcastTheme.FromRgba(match.AwayTeam.PrimaryColorRgba);

            // 1a. Left Zone: Borderless Clock, Half Period, Added Time & Phase Status
            int curSec = (int)match.Clock.ElapsedSeconds;
            if (curSec != _lastSecond || match.Clock.CurrentHalf != _lastHalf)
            {
                _lastSecond = curSec;
                _lastHalf = match.Clock.CurrentHalf;
                _cachedTimeText = match.Clock.FormattedTime;
                _cachedTimeW = (int)MathF.Ceiling(BroadcastTheme.MeasureWidth(_cachedTimeText, 18f, BroadcastTheme.DefaultFontSpacing, FontRole.MonoBold));
            }

            int leftCursorX = 20;
            BroadcastTheme.DrawText(_cachedTimeText, leftCursorX, 16, 18f, BroadcastTheme.InkPrimary, BroadcastTheme.DefaultFontSpacing, FontRole.MonoBold);
            leftCursorX += _cachedTimeW + 14;

            string halfLabel = match.State switch
            {
                MatchState.HalfTime => "Half Time",
                MatchState.FullTime => "Full Time",
                _ => $"{_lastHalf}H"
            };
            BroadcastTheme.DrawText(halfLabel, leftCursorX, 19, 12.5f, BroadcastTheme.InkSecondary, BroadcastTheme.DefaultFontSpacing, FontRole.Medium);
            leftCursorX += (int)MathF.Ceiling(BroadcastTheme.MeasureWidth(halfLabel, 12.5f, BroadcastTheme.DefaultFontSpacing, FontRole.Medium)) + 12;

            if (match.Clock.IsAddedTimeSignaled)
            {
                string addedStr = $"+{match.Clock.CurrentAddedMinutes}";
                BroadcastTheme.DrawText(addedStr, leftCursorX, 19, 12.5f, BroadcastTheme.SignalAmber, BroadcastTheme.DefaultFontSpacing, FontRole.MonoBold);
                leftCursorX += (int)MathF.Ceiling(BroadcastTheme.MeasureWidth(addedStr, 12.5f, BroadcastTheme.DefaultFontSpacing, FontRole.MonoBold)) + 12;
            }

            if (screenWidth >= 1020 && match.State != MatchState.HalfTime && match.State != MatchState.FullTime)
            {
                Raylib.DrawLine(leftCursorX - 6, 19, leftCursorX - 6, 33, BroadcastTheme.Divider);
                (string stateText, Color stateColor) = ResolveMatchPhaseDisplay(match);
                BroadcastTheme.DrawText(stateText, leftCursorX + 2, 19, 12.5f, stateColor, BroadcastTheme.DefaultFontSpacing, FontRole.Medium);
                leftCursorX += (int)BroadcastTheme.MeasureWidth(stateText, 12.5f, BroadcastTheme.DefaultFontSpacing, FontRole.Medium) + 18;
            }

            // 1b. Right Zone: Interactive Controls (New Match + Playback Segmented Bar)
            int rightCursor = screenWidth - 20;

            const int pauseBtnW = 54;
            int[] speedBtnW = { 46, 36, 36, 36 };
            float[] speedValues = { 0.25f, 1.0f, 2.0f, 5.0f };
            string[] speedLabels = { "0.25x", "1x", "2x", "5x" };
            int speedSegW = pauseBtnW + speedBtnW[0] + speedBtnW[1] + speedBtnW[2] + speedBtnW[3];

            int segX = rightCursor - speedSegW;
            Rectangle segFrame = new(segX, 11, speedSegW, 30);
            Raylib.DrawRectangleRec(segFrame, BroadcastTheme.Surface1);
            Raylib.DrawRectangleLinesEx(segFrame, 1.0f, BroadcastTheme.BorderSubtle);

            int activeSpeedIdx = 1;
            for (int i = 0; i < speedValues.Length; i++)
            {
                if (MathF.Abs(simSpeed - speedValues[i]) < 0.05f) { activeSpeedIdx = i; break; }
            }

            int slotsStartX = segX + pauseBtnW;
            int targetSlotX = slotsStartX;
            for (int i = 0; i < activeSpeedIdx; i++) targetSlotX += speedBtnW[i];
            int targetSlotW = speedBtnW[activeSpeedIdx];

            _speedPillTargetX = targetSlotX;
            if (_speedPillAnimX < 0f) _speedPillAnimX = targetSlotX;
            else
            {
                float diff = targetSlotX - _speedPillAnimX;
                _speedPillAnimX += diff * MathF.Min(1f, dt * 18f);
            }

            Rectangle pauseRect = new(segX, 11, pauseBtnW, 30);
            bool pauseHover = Raylib.CheckCollisionPointRec(mousePos, pauseRect);
            if (isPaused || pauseHover)
            {
                Raylib.DrawRectangleRec(pauseRect, isPaused ? BroadcastTheme.AmberBg : BroadcastTheme.Surface2);
            }
            if (isPaused)
            {
                Raylib.DrawRectangle(segX + 1, 39, pauseBtnW - 2, 2, BroadcastTheme.SignalAmber);
            }
            BroadcastTheme.DrawCenteredText(
                isPaused ? "Play" : "Pause",
                new Vector2(segX + pauseBtnW * 0.5f, 26f),
                12f,
                isPaused ? BroadcastTheme.SignalAmber : (pauseHover ? BroadcastTheme.InkPrimary : BroadcastTheme.InkSecondary));
            if (pauseHover)
            {
                SetTooltip(pauseRect, "Toggle pause (Space)");
                if (mouseReleased) togglePause = true;
            }
            Raylib.DrawLine(slotsStartX, 12, slotsStartX, 40, BroadcastTheme.BorderSubtle);

            if (!isPaused)
            {
                Rectangle indRect = new(_speedPillAnimX + 1f, 12f, targetSlotW - 2f, 28f);
                Raylib.DrawRectangleRec(indRect, BroadcastTheme.Surface2);
                Raylib.DrawRectangle((int)indRect.X, 39, (int)indRect.Width, 2, BroadcastTheme.ActiveAccent);
            }

            int btnCursorX = slotsStartX;
            for (int i = 0; i < speedValues.Length; i++)
            {
                Rectangle spRect = new(btnCursorX, 11, speedBtnW[i], 30);
                bool hovered = Raylib.CheckCollisionPointRec(mousePos, spRect);
                bool selected = !isPaused && i == activeSpeedIdx;
                if (hovered && !selected)
                {
                    Raylib.DrawRectangleRec(new Rectangle(spRect.X + 1, spRect.Y + 1, spRect.Width - 2, spRect.Height - 2), BroadcastTheme.Surface2);
                }
                Color txtCol = selected ? BroadcastTheme.InkPrimary : (hovered ? BroadcastTheme.InkPrimary : BroadcastTheme.InkMuted);
                BroadcastTheme.DrawCenteredText(speedLabels[i], new Vector2(spRect.X + spRect.Width * 0.5f, 26f), 12f, txtCol);
                if (hovered)
                {
                    SetTooltip(spRect, $"Simulation speed {speedLabels[i]} (Key {i + 1})");
                    if (mouseReleased) setSpeed = speedValues[i];
                }
                btnCursorX += speedBtnW[i];
            }

            rightCursor = segX - 10;
            const int newW = 48;
            Rectangle newRect = new(rightCursor - newW, 11, newW, 30);
            if (BroadcastTheme.DrawChipButton(newRect, "New", false, BroadcastTheme.ActiveAccent, mousePos, mouseDown, mouseReleased, out bool newHov, 12f))
                newMatch = true;
            if (newHov) SetTooltip(newRect, "New match (F1)");

            int rightToolbarLeftX = (int)newRect.X;
            if (!string.IsNullOrEmpty(readyUpdateVersion))
            {
                const int updW = 60;
                Rectangle updRect = new((int)newRect.X - 6 - updW, 11, updW, 30);
                if (BroadcastTheme.DrawChipButton(updRect, "Update", true, BroadcastTheme.LiveStatus, mousePos, mouseDown, mouseReleased, out bool updHov, 12f))
                    applyUpdate = true;
                if (updHov) SetTooltip(updRect, $"Install update v{readyUpdateVersion}");
                rightToolbarLeftX = (int)updRect.X;
            }

            // 1c. Center Zone: Integrated Scorebug (clean inline team squares, full-perimeter 1px neutral border, zero thick left stripe)
            if (match.Stats.HomeGoals != _lastHomeGoals || match.Stats.AwayGoals != _lastAwayGoals)
            {
                _lastHomeGoals = match.Stats.HomeGoals;
                _lastAwayGoals = match.Stats.AwayGoals;
                _cachedScoreText = $"{_lastHomeGoals}  -  {_lastAwayGoals}";
            }

            bool compactNames = screenWidth < 1180;
            string homeDisplay = compactNames ? match.HomeTeam.ShortName : match.HomeTeam.Name;
            string awayDisplay = compactNames ? match.AwayTeam.ShortName : match.AwayTeam.Name;

            int scoreW = (int)MathF.Ceiling(BroadcastTheme.MeasureWidth(_cachedScoreText, 17f, BroadcastTheme.DefaultFontSpacing, FontRole.ExpandedHeavy));
            int scoreBoxW = Math.Max(66, scoreW + 24);
            int homeNameW = (int)MathF.Ceiling(BroadcastTheme.MeasureWidth(homeDisplay, 14f, BroadcastTheme.DefaultFontSpacing, FontRole.Bold));
            int awayNameW = (int)MathF.Ceiling(BroadcastTheme.MeasureWidth(awayDisplay, 14f, BroadcastTheme.DefaultFontSpacing, FontRole.Bold));
            int homeRcReserve = (match.Stats.HomeRedCards > 0) ? Math.Min(match.Stats.HomeRedCards, 3) * 9 + 6 : 0;
            int awayRcReserve = (match.Stats.AwayRedCards > 0) ? Math.Min(match.Stats.AwayRedCards, 3) * 9 + 6 : 0;

            int bugW = 34 + homeNameW + homeRcReserve + scoreBoxW + awayRcReserve + awayNameW + 34;
            int minCenterGap = leftCursorX + 12;
            int maxCenterEnd = rightToolbarLeftX - 12;
            if (bugW > (maxCenterEnd - minCenterGap))
            {
                homeDisplay = match.HomeTeam.ShortName;
                awayDisplay = match.AwayTeam.ShortName;
                homeNameW = (int)MathF.Ceiling(BroadcastTheme.MeasureWidth(homeDisplay, 14f, BroadcastTheme.DefaultFontSpacing, FontRole.Bold));
                awayNameW = (int)MathF.Ceiling(BroadcastTheme.MeasureWidth(awayDisplay, 14f, BroadcastTheme.DefaultFontSpacing, FontRole.Bold));
                bugW = 34 + homeNameW + homeRcReserve + scoreBoxW + awayRcReserve + awayNameW + 34;
            }

            int centerX = Math.Clamp(screenWidth / 2, minCenterGap + bugW / 2, Math.Max(minCenterGap + bugW / 2, maxCenterEnd - bugW / 2));
            int bugX = centerX - bugW / 2;
            Rectangle bugRect = new(bugX, 8, bugW, 36);
            Raylib.DrawRectangleRec(bugRect, BroadcastTheme.Surface1);
            Raylib.DrawRectangleLinesEx(bugRect, 1.0f, BroadcastTheme.BorderSubtle);

            // Home Kit Swatch + Name + Red Cards
            Raylib.DrawRectangle(bugX + 12, 22, 8, 8, homeCol);
            BroadcastTheme.DrawText(homeDisplay, bugX + 26, 19, 14f, BroadcastTheme.InkPrimary, BroadcastTheme.DefaultFontSpacing, FontRole.Bold);
            for (int rc = 0; rc < Math.Min(match.Stats.HomeRedCards, 3); rc++)
            {
                Raylib.DrawRectangle(bugX + 30 + homeNameW + rc * 9, 20, 6, 11, BroadcastTheme.RedCard);
            }

            // Tabular Score Box
            int scoreBoxX = bugX + 34 + homeNameW + homeRcReserve;
            Rectangle scoreCell = new(scoreBoxX, 11, scoreBoxW, 30);
            Raylib.DrawRectangleRec(scoreCell, BroadcastTheme.Surface2);
            BroadcastTheme.DrawCenteredText(_cachedScoreText, new Vector2(scoreBoxX + scoreBoxW * 0.5f, 26f), 17f, BroadcastTheme.InkPrimary, BroadcastTheme.DefaultFontSpacing, FontRole.ExpandedHeavy);

            // Away Red Cards + Name + Kit Swatch
            int awayTextX = scoreBoxX + scoreBoxW + 10 + awayRcReserve;
            for (int rc = 0; rc < Math.Min(match.Stats.AwayRedCards, 3); rc++)
            {
                Raylib.DrawRectangle(scoreBoxX + scoreBoxW + 10 + rc * 9, 20, 6, 11, BroadcastTheme.RedCard);
            }
            BroadcastTheme.DrawText(awayDisplay, awayTextX, 19, 14f, BroadcastTheme.InkPrimary, BroadcastTheme.DefaultFontSpacing, FontRole.Bold);
            Raylib.DrawRectangle(bugX + bugW - 20, 22, 8, 8, awayCol);

            // =========================================================================
            // 2. GOAL CELEBRATION BANNER (clean full 1px perimeter border, zero left stripe bar)
            // =========================================================================
            if (match.State == MatchState.GoalCelebration)
            {
                _celebrationTimer = MathF.Min(1f, _celebrationTimer + dt / 0.20f);
                float eased = BroadcastTheme.EaseOutKowalski(_celebrationTimer);

                int bannerW = Math.Min(500, screenWidth - 80);
                int bannerH = 52;
                int bannerX = (screenWidth - bannerW) / 2;
                int bannerY = (int)(topH + 2 + 12f * eased);

                Raylib.DrawRectangle(bannerX, bannerY, bannerW, bannerH, BroadcastTheme.WithAlpha(BroadcastTheme.Surface1, 0.25f + 0.75f * eased));
                Raylib.DrawRectangleLines(bannerX, bannerY, bannerW, bannerH, BroadcastTheme.WithAlpha(BroadcastTheme.BorderStrong, eased));

                MatchEvent? goalEv = null;
                for (int e = match.Log.Events.Count - 1; e >= 0; e--)
                {
                    if (match.Log.Events[e].Type == MatchEventType.GoalScored)
                    {
                        goalEv = match.Log.Events[e];
                        break;
                    }
                }

                string goalHeader = (goalEv != null) ? $"Goal  {goalEv.TimeFormatted}" : "Goal";
                string goalDetail;
                if (goalEv != null && goalEv.PrimaryPlayer != null)
                {
                    string teamName = (goalEv.TeamId == 0) ? match.HomeTeam.Name : match.AwayTeam.Name;
                    goalDetail = $"#{goalEv.PrimaryPlayer.Number} {goalEv.PrimaryPlayer.Name} ({teamName})  {match.Stats.HomeGoals} - {match.Stats.AwayGoals}";
                }
                else
                {
                    goalDetail = $"{match.HomeTeam.Name} {match.Stats.HomeGoals} - {match.Stats.AwayGoals} {match.AwayTeam.Name}";
                }

                BroadcastTheme.DrawText(goalHeader, bannerX + 16, bannerY + 9, 14.5f, BroadcastTheme.WithAlpha(BroadcastTheme.LiveStatus, eased));
                string detailText = BroadcastTheme.TruncateToWidth(goalDetail, 12.5f, bannerW - 32);
                BroadcastTheme.DrawText(detailText, bannerX + 16, bannerY + 29, 12.5f, BroadcastTheme.WithAlpha(BroadcastTheme.InkSecondary, eased));
            }
            else
            {
                _celebrationTimer = 0f;
            }

            // =========================================================================
            // 3. BOTTOM TELEMETRY & OVERLAY DOCK (60px, borderless metrics + clean status + interactive toggles)
            // =========================================================================
            const int botH = BroadcastTheme.BottomBarHeight;
            int bottomY = screenHeight - botH;
            Raylib.DrawRectangle(0, bottomY, screenWidth, botH, BroadcastTheme.BarBg);
            Raylib.DrawLine(0, bottomY, screenWidth, bottomY, BroadcastTheme.BorderSubtle);

            // 3a. Zone 1 (Left): Possession Bar & Match Stats
            float totalPoss = match.Stats.HomePossessionSeconds + match.Stats.AwayPossessionSeconds;
            float homePoss = (totalPoss > 0.1f) ? (match.Stats.HomePossessionSeconds / totalPoss) * 100f : 50f;
            float awayPoss = 100f - homePoss;

            const int possX = 20;
            const int possW = 152;
            string homePossStr = $"{BroadcastTheme.Fmt0(homePoss)}%";
            string awayPossStr = $"{BroadcastTheme.Fmt0(awayPoss)}%";
            BroadcastTheme.DrawText("Possession", possX, bottomY + 11, 12f, BroadcastTheme.InkSecondary);
            float pctPairW = BroadcastTheme.MeasureWidth($"{homePossStr} / {awayPossStr}", 12f);
            BroadcastTheme.DrawText($"{homePossStr} / {awayPossStr}", possX + possW - pctPairW, bottomY + 11, 12f, BroadcastTheme.InkPrimary);

            int barY = bottomY + 33;
            int homePx = Math.Clamp((int)(possW * (homePoss / 100f)), 2, possW - 2);
            Raylib.DrawRectangle(possX, barY, homePx - 1, 5, homeCol);
            Raylib.DrawRectangle(possX + homePx + 1, barY, possW - homePx - 1, 5, awayCol);

            if (match.Stats.HomeShots != _lastHomeShots || match.Stats.AwayShots != _lastAwayShots
                || match.Stats.HomeShotsOnTarget != _lastHomeSot || match.Stats.AwayShotsOnTarget != _lastAwaySot
                || MathF.Abs(match.Stats.HomeExpectedGoals - _lastHomeXg) > 0.005f
                || MathF.Abs(match.Stats.AwayExpectedGoals - _lastAwayXg) > 0.005f)
            {
                _lastHomeShots = match.Stats.HomeShots;
                _lastAwayShots = match.Stats.AwayShots;
                _lastHomeSot = match.Stats.HomeShotsOnTarget;
                _lastAwaySot = match.Stats.AwayShotsOnTarget;
                _lastHomeXg = match.Stats.HomeExpectedGoals;
                _lastAwayXg = match.Stats.AwayExpectedGoals;
                _cachedShotsText = $"Shots  {_lastHomeShots} ({_lastHomeSot}) - {_lastAwayShots} ({_lastAwaySot})   xG  {BroadcastTheme.Fmt2(_lastHomeXg)} - {BroadcastTheme.Fmt2(_lastAwayXg)}";
            }

            if (match.Stats.HomePassesCompleted != _lastHomePassComp || match.Stats.AwayPassesCompleted != _lastAwayPassComp
                || match.Stats.HomePassesAttempted != _lastHomePassAtt || match.Stats.AwayPassesAttempted != _lastAwayPassAtt)
            {
                _lastHomePassComp = match.Stats.HomePassesCompleted;
                _lastAwayPassComp = match.Stats.AwayPassesCompleted;
                _lastHomePassAtt = match.Stats.HomePassesAttempted;
                _lastAwayPassAtt = match.Stats.AwayPassesAttempted;
                int hPct = (_lastHomePassAtt > 0) ? (int)MathF.Round((_lastHomePassComp * 100f) / _lastHomePassAtt) : 0;
                int aPct = (_lastAwayPassAtt > 0) ? (int)MathF.Round((_lastAwayPassComp * 100f) / _lastAwayPassAtt) : 0;
                _cachedPassText = $"Passes  {_lastHomePassComp}/{_lastHomePassAtt} ({hPct}%) - {_lastAwayPassComp}/{_lastAwayPassAtt} ({aPct}%)";
            }

            int metricsX = possX + possW + 22;
            Raylib.DrawLine(metricsX - 11, bottomY + 12, metricsX - 11, bottomY + 48, BroadcastTheme.Divider);
            BroadcastTheme.DrawText(_cachedShotsText, metricsX, bottomY + 11, 12f, BroadcastTheme.InkPrimary);
            BroadcastTheme.DrawText(_cachedPassText, metricsX, bottomY + 32, 12f, BroadcastTheme.InkSecondary);

            // 3b. Zone 3 (Right): Interactive View Controls (shared active accent, zero neon)
            int toggleRight = screenWidth - 20;
            (string label, string tip, bool active, int w, int id)[] toggles =
            {
                ("Log",     "Match event feed (L)",   ShowFullActionLog, 46, 4),
                ("Vectors", "Velocity vectors (V)",   showVectors,       64, 3),
                ("Anchors", "Formation anchors (T)",  showAnchors,       66, 2),
                ("Offside", "Offside line (O)",       showOffside,       60, 1),
                ("Lanes",   "Passing lanes (Tab)",    showLanes,         56, 0)
            };

            int chipCursor = toggleRight;
            for (int i = 0; i < toggles.Length; i++)
            {
                chipCursor -= toggles[i].w;
                Rectangle chipRect = new(chipCursor, bottomY + 15, toggles[i].w, 30);
                if (BroadcastTheme.DrawChipButton(chipRect, toggles[i].label, toggles[i].active, BroadcastTheme.ActiveAccent, mousePos, mouseDown, mouseReleased, out bool hov, 12f))
                {
                    switch (toggles[i].id)
                    {
                        case 0: toggleLanes = true; break;
                        case 1: toggleOffside = true; break;
                        case 2: toggleAnchors = true; break;
                        case 3: toggleVectors = true; break;
                        case 4: toggleLog = true; break;
                    }
                }
                if (hov) SetTooltip(chipRect, toggles[i].tip);
                chipCursor -= 6;
            }
            int rightTogglesStartX = chipCursor + 6;

            // 3c. Zone 2 (Center): Borderless Latest Match Event Summary (zero cable-news ticker box, zero all-caps duplication)
            int metricsEnd = metricsX + (int)MathF.Max(BroadcastTheme.MeasureWidth(_cachedShotsText, 12f), BroadcastTheme.MeasureWidth(_cachedPassText, 12f));
            int latestX = metricsEnd + 24;
            int latestMaxX = rightTogglesStartX - 20;
            int latestW = latestMaxX - latestX;
            if (latestW >= 180)
            {
                Raylib.DrawLine(latestX - 12, bottomY + 12, latestX - 12, bottomY + 48, BroadcastTheme.Divider);
                int logCount = match.Log.Events.Count;
                if (logCount > 0)
                {
                    var latest = match.Log.Events[logCount - 1];
                    string tag = FormatEventLabel(latest.Type);
                    Color evCol = GetEventAccentColor(latest, homeCol, awayCol);

                    BroadcastTheme.DrawText($"Latest  {latest.TimeFormatted}", latestX, bottomY + 11, 12f, BroadcastTheme.InkMuted);
                    float hdrW = BroadcastTheme.MeasureWidth($"Latest  {latest.TimeFormatted}", 12f);
                    BroadcastTheme.DrawText(tag, latestX + hdrW + 10, bottomY + 11, 12f, evCol);

                    string desc = BroadcastTheme.TruncateToWidth(BroadcastTheme.CleanEventDescription(latest), 12.5f, latestW);
                    BroadcastTheme.DrawText(desc, latestX, bottomY + 32, 12.5f, BroadcastTheme.InkSecondary);
                }
                else
                {
                    BroadcastTheme.DrawText("Latest", latestX, bottomY + 11, 12f, BroadcastTheme.InkMuted);
                    BroadcastTheme.DrawText("Waiting for kickoff", latestX, bottomY + 32, 12.5f, BroadcastTheme.InkSecondary);
                }
            }

            DrawTooltipIfActive(screenWidth, screenHeight);

            return new HudCommandResult
            {
                TogglePause = togglePause,
                SetSimSpeed = setSpeed,
                TriggerNewMatch = newMatch,
                TriggerApplyUpdate = applyUpdate,
                ToggleLanes = toggleLanes,
                ToggleOffside = toggleOffside,
                ToggleAnchors = toggleAnchors,
                ToggleVectors = toggleVectors,
                ToggleActionLog = toggleLog
            };
        }

        public bool DrawMatchEventDrawer(
            IReadOnlyList<MatchEvent> events,
            int drawerX,
            int topY,
            int drawerW,
            int drawerH,
            float alphaScale,
            Color homeColor,
            Color awayColor,
            Vector2 mousePos,
            bool mouseDown,
            bool mouseReleased)
        {
            if (alphaScale <= 0.01f) return false;

            bool closeClicked = false;
            Raylib.DrawRectangle(drawerX, topY, drawerW, drawerH, BroadcastTheme.WithAlpha(BroadcastTheme.Surface1, alphaScale));
            Raylib.DrawLine(drawerX + drawerW - 1, topY, drawerX + drawerW - 1, topY + drawerH, BroadcastTheme.WithAlpha(BroadcastTheme.BorderSubtle, alphaScale));

            int innerX = drawerX + 18;
            int innerW = drawerW - 36;

            BroadcastTheme.DrawText("Match Feed", innerX, topY + 16, 15f, BroadcastTheme.WithAlpha(BroadcastTheme.InkPrimary, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.Bold);
            float feedTitleW = BroadcastTheme.MeasureWidth("Match Feed", 15f, BroadcastTheme.DefaultFontSpacing, FontRole.Bold);
            BroadcastTheme.DrawText($"{events.Count} events", innerX + feedTitleW + 10, topY + 18, 12f, BroadcastTheme.WithAlpha(BroadcastTheme.InkMuted, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.Mono);

            Rectangle closeRect = new(drawerX + drawerW - 40, topY + 12, 24, 24);
            if (alphaScale > 0.7f && BroadcastTheme.DrawChipButton(closeRect, "X", false, BroadcastTheme.ActiveAccent, mousePos, mouseDown, mouseReleased, out _, 12f))
            {
                closeClicked = true;
            }

            Raylib.DrawLine(innerX, topY + 46, innerX + innerW, topY + 46, BroadcastTheme.WithAlpha(BroadcastTheme.Divider, alphaScale));

            // Clean typographic list rows (zero border-l-4 colored left bars, sentence-case labels, crisp dividers)
            const int rowH = 58;
            int maxRows = Math.Max(1, (drawerH - 58) / rowH);
            int startIdx = Math.Max(0, events.Count - maxRows);
            int rowY = topY + 56;

            for (int i = events.Count - 1; i >= startIdx; i--)
            {
                var ev = events[i];
                Color accent = GetEventAccentColor(ev, homeColor, awayColor);

                BroadcastTheme.DrawText(ev.TimeFormatted, innerX, rowY + 2, 12f, BroadcastTheme.WithAlpha(BroadcastTheme.InkMuted, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.Mono);
                float tW = BroadcastTheme.MeasureWidth(ev.TimeFormatted, 12f, BroadcastTheme.DefaultFontSpacing, FontRole.Mono);
                BroadcastTheme.DrawText(FormatEventLabel(ev.Type), innerX + tW + 10, rowY + 2, 12f, BroadcastTheme.WithAlpha(accent, alphaScale), BroadcastTheme.DefaultFontSpacing, FontRole.Medium);

                BroadcastTheme.DrawWrappedLines(
                    BroadcastTheme.CleanEventDescription(ev),
                    innerX,
                    rowY + 19,
                    12f,
                    innerW,
                    15f,
                    2,
                    BroadcastTheme.WithAlpha(BroadcastTheme.InkSecondary, alphaScale));

                Raylib.DrawLine(innerX, rowY + rowH - 4, innerX + innerW, rowY + rowH - 4, BroadcastTheme.WithAlpha(BroadcastTheme.Divider, alphaScale));
                rowY += rowH;
            }

            return closeClicked;
        }

        private void SetTooltip(Rectangle anchor, string text)
        {
            _hoveredControlRect = anchor;
            _hoveredTooltipText = text;
        }

        private void DrawTooltipIfActive(int screenWidth, int screenHeight)
        {
            if (string.IsNullOrEmpty(_hoveredTooltipText)) return;
            float tipW = BroadcastTheme.MeasureWidth(_hoveredTooltipText, 12f) + 18f;
            const float tipH = 26f;
            float tipX = Math.Clamp(_hoveredControlRect.X + (_hoveredControlRect.Width - tipW) * 0.5f, 8f, screenWidth - tipW - 8f);
            float tipY = (_hoveredControlRect.Y < screenHeight * 0.5f)
                ? (_hoveredControlRect.Y + _hoveredControlRect.Height + 6f)
                : (_hoveredControlRect.Y - tipH - 6f);

            Rectangle tipRect = new(tipX, tipY, tipW, tipH);
            Raylib.DrawRectangleRec(tipRect, BroadcastTheme.Surface2);
            Raylib.DrawRectangleLinesEx(tipRect, 1.0f, BroadcastTheme.BorderStrong);
            BroadcastTheme.DrawCenteredText(_hoveredTooltipText, new Vector2(tipX + tipW * 0.5f, tipY + tipH * 0.5f), 12f, BroadcastTheme.InkPrimary);
        }

        private static (string Label, Color Accent) ResolveMatchPhaseDisplay(MatchEngine match)
        {
            return match.State switch
            {
                MatchState.InPlay => ("In Play", BroadcastTheme.LiveStatus),
                MatchState.KickOff => ("Kick-Off", BroadcastTheme.SignalAmber),
                MatchState.GoalCelebration => ("Goal", BroadcastTheme.LiveStatus),
                MatchState.ResettingToPositions => ("Resetting", BroadcastTheme.SignalAmber),
                MatchState.HalfTime => ("Half Time", BroadcastTheme.SignalAmber),
                MatchState.FullTime => ("Full Time", BroadcastTheme.InkSecondary),
                MatchState.SetPiecePending => (InferSetPieceLabel(match), BroadcastTheme.SignalAmber),
                _ => ("Live", BroadcastTheme.LiveStatus)
            };
        }

        private static string InferSetPieceLabel(MatchEngine match)
        {
            int count = match.Log.Events.Count;
            if (count == 0) return "Set Piece";
            return match.Log.Events[count - 1].Type switch
            {
                MatchEventType.ThrowIn => "Throw-In",
                MatchEventType.CornerKick => "Corner",
                MatchEventType.GoalKick => "Goal Kick",
                MatchEventType.FoulCommitted or MatchEventType.FreeKick => "Free Kick",
                MatchEventType.Offside => "Offside",
                _ => "Set Piece"
            };
        }

        private static Color GetEventAccentColor(MatchEvent ev, Color homeCol, Color awayCol)
        {
            return ev.Type switch
            {
                MatchEventType.GoalScored => BroadcastTheme.LiveStatus,
                MatchEventType.RedCard or MatchEventType.PlayerInjured => BroadcastTheme.RedCard,
                MatchEventType.YellowCard or MatchEventType.FoulCommitted => BroadcastTheme.YellowCard,
                MatchEventType.Offside or MatchEventType.DroppedBall => BroadcastTheme.SignalAmber,
                _ => (ev.TeamId == 0) ? BroadcastTheme.BrightenForDarkUi(homeCol, 0.36f) : ((ev.TeamId == 1) ? BroadcastTheme.BrightenForDarkUi(awayCol, 0.36f) : BroadcastTheme.InkSecondary)
            };
        }

        private static string FormatEventLabel(MatchEventType type) => type switch
        {
            MatchEventType.GoalScored => "Goal",
            MatchEventType.ShotOnTarget or MatchEventType.ShotOffTarget => "Shot",
            MatchEventType.ShotBlocked => "Block",
            MatchEventType.GoalkeeperSave => "Save",
            MatchEventType.YellowCard => "Yellow card",
            MatchEventType.RedCard => "Red card",
            MatchEventType.PlayerInjured => "Injury",
            MatchEventType.DroppedBall => "Drop ball",
            MatchEventType.FoulCommitted => "Foul",
            MatchEventType.Offside => "Offside",
            MatchEventType.FreeKick => "Free kick",
            MatchEventType.ThrowIn => "Throw-in",
            MatchEventType.CornerKick => "Corner",
            MatchEventType.GoalKick => "Goal kick",
            MatchEventType.PassIntercepted => "Interception",
            MatchEventType.ThroughBallCompleted => "Through ball",
            MatchEventType.PassCompleted => "Pass",
            MatchEventType.TackleWon => "Duel",
            MatchEventType.KickOff => "Kick-off",
            MatchEventType.HalfTime => "Half time",
            MatchEventType.FullTime => "Full time",
            _ => "Event"
        };
    }
}
