using System;
using System.Collections.Generic;
using Futgol.Engine.AI;
using Futgol.Engine.Entities;
using Futgol.Engine.Events;
using Futgol.Engine.Logging;
using Futgol.Engine.Math;
using Futgol.Engine.Pitch;
using Futgol.Engine.Rules;
using Futgol.Engine.Tactics;

namespace Futgol.Engine.Core
{
    public partial class MatchEngine
    {
        public static void AssignCornerRoles(Team awardTeam, Team oppTeam, Player taker, Vector2D restartPos)
        {
            // 1. Attacking Roles
            var atkOutfield = new System.Collections.Generic.List<Player>();
            for (int i = 0; i < awardTeam.Players.Count; i++)
            {
                var p = awardTeam.Players[i];
                if (p != taker && p.Role != PlayerRole.GK && !p.IsUnavailable)
                {
                    p.SetPieceAttackingRole = SetPieceAttackingRole.None;
                    atkOutfield.Add(p);
                }
            }

            // Short-Corner Support Option: closest agile winger/fullback to restartPos
            Player? shortOption = null;
            float minShortDist = 999f;
            for (int i = 0; i < atkOutfield.Count; i++)
            {
                var p = atkOutfield[i];
                float d = p.Position.DistanceTo(restartPos);
                if (d < minShortDist)
                {
                    minShortDist = d;
                    shortOption = p;
                }
            }
            if (shortOption != null)
            {
                shortOption.SetPieceAttackingRole = SetPieceAttackingRole.ShortCornerSupport;
                atkOutfield.Remove(shortOption);
            }

            // Far-Post Towering Target: highest Aerial Reach
            Player? farPost = null;
            float maxReach = -1f;
            for (int i = 0; i < atkOutfield.Count; i++)
            {
                var p = atkOutfield[i];
                float reach = (p.HeightCm / 100f) + (p.Attributes.Jumping / 99f) * 0.75f + (p.Attributes.HasPlayStyle(PlayStyle.Aerial) ? 0.20f : 0f);
                if (reach > maxReach)
                {
                    maxReach = reach;
                    farPost = p;
                }
            }
            if (farPost != null)
            {
                farPost.SetPieceAttackingRole = SetPieceAttackingRole.FarPostTarget;
                atkOutfield.Remove(farPost);
            }

            // Near-Post Flick Runner: from remaining, highest Heading + Agility
            Player? nearPost = null;
            float maxNear = -1f;
            for (int i = 0; i < atkOutfield.Count; i++)
            {
                var p = atkOutfield[i];
                float score = (p.Attributes.HeadingAccuracy * 0.50f) + (p.Attributes.Agility * 0.50f);
                if (score > maxNear)
                {
                    maxNear = score;
                    nearPost = p;
                }
            }
            if (nearPost != null)
            {
                nearPost.SetPieceAttackingRole = SetPieceAttackingRole.NearPostRunner;
                atkOutfield.Remove(nearPost);
            }

            // Penalty Spot Disruptor: highest Strength + Bruiser
            Player? disruptor = null;
            float maxStr = -1f;
            for (int i = 0; i < atkOutfield.Count; i++)
            {
                var p = atkOutfield[i];
                float score = p.Attributes.Strength + (p.Attributes.HasPlayStyle(PlayStyle.Bruiser) ? 15f : 0f);
                if (score > maxStr)
                {
                    maxStr = score;
                    disruptor = p;
                }
            }
            if (disruptor != null)
            {
                disruptor.SetPieceAttackingRole = SetPieceAttackingRole.PenaltySpotDisruptor;
                atkOutfield.Remove(disruptor);
            }

            // Edge-of-Box Cutback Lurker: highest LongShots + ShotPower
            Player? cutback = null;
            float maxShot = -1f;
            for (int i = 0; i < atkOutfield.Count; i++)
            {
                var p = atkOutfield[i];
                float score = (p.Attributes.LongShots * 0.60f) + (p.Attributes.ShotPower * 0.40f);
                if (score > maxShot)
                {
                    maxShot = score;
                    cutback = p;
                }
            }
            if (cutback != null)
            {
                cutback.SetPieceAttackingRole = SetPieceAttackingRole.CutbackLurker;
                atkOutfield.Remove(cutback);
            }

            // Rest-Defense Anchors: remaining 2 fullbacks/defenders
            for (int i = 0; i < atkOutfield.Count; i++)
            {
                atkOutfield[i].SetPieceAttackingRole = SetPieceAttackingRole.RestDefenseAnchor;
            }

            // 2. Defending Roles
            var defOutfield = new System.Collections.Generic.List<Player>();
            for (int i = 0; i < oppTeam.Players.Count; i++)
            {
                var p = oppTeam.Players[i];
                if (p.Role != PlayerRole.GK && !p.IsUnavailable)
                {
                    p.SetPieceDefendingRole = SetPieceDefendingRole.None;
                    defOutfield.Add(p);
                }
            }

            // Counter Outlet: fastest forward
            Player? outlet = null;
            float maxSpeed = -1f;
            for (int i = 0; i < defOutfield.Count; i++)
            {
                var p = defOutfield[i];
                if (p.Role == PlayerRole.ST || p.Role == PlayerRole.RW || p.Role == PlayerRole.LW)
                {
                    float spd = p.Attributes.SprintSpeed;
                    if (spd > maxSpeed) { maxSpeed = spd; outlet = p; }
                }
            }
            if (outlet != null)
            {
                outlet.SetPieceDefendingRole = SetPieceDefendingRole.CounterAttackOutlet;
                defOutfield.Remove(outlet);
            }

            // Near-Post Zonal Guard: FB or agile defender
            Player? nearGuard = null;
            for (int i = 0; i < defOutfield.Count; i++)
            {
                var p = defOutfield[i];
                if (p.Role == PlayerRole.LB || p.Role == PlayerRole.RB)
                {
                    nearGuard = p;
                    break;
                }
            }
            nearGuard ??= defOutfield.Count > 0 ? defOutfield[0] : null;
            if (nearGuard != null)
            {
                nearGuard.SetPieceDefendingRole = SetPieceDefendingRole.NearPostGuard;
                defOutfield.Remove(nearGuard);
            }

            // Central 6-Yard Zonal Anchor: tallest CB
            Player? centralAnchor = null;
            float maxH = -1f;
            for (int i = 0; i < defOutfield.Count; i++)
            {
                var p = defOutfield[i];
                if (p.HeightCm > maxH) { maxH = p.HeightCm; centralAnchor = p; }
            }
            if (centralAnchor != null)
            {
                centralAnchor.SetPieceDefendingRole = SetPieceDefendingRole.Central6YardAnchor;
                defOutfield.Remove(centralAnchor);
            }

            // 3 Man-to-Man Aerial Markers: 3 tallest remaining
            defOutfield.Sort((a, b) => b.HeightCm.CompareTo(a.HeightCm));
            int markersCount = System.Math.Min(3, defOutfield.Count);
            for (int i = 0; i < markersCount; i++)
            {
                defOutfield[i].SetPieceDefendingRole = SetPieceDefendingRole.ManToManAerialMarker;
            }
            for (int i = 0; i < markersCount; i++)
            {
                defOutfield.RemoveAt(0);
            }

            // Edge-of-Box Patroller
            if (defOutfield.Count > 0)
            {
                defOutfield[0].SetPieceDefendingRole = SetPieceDefendingRole.EdgeOfBoxPatroller;
                defOutfield.RemoveAt(0);
            }
        }

        private void ExecuteThrowIn(Player taker, Team awardTeam, Team oppTeam)
        {
            State = MatchState.InPlay;
            _pendingPasser = taker;
            _isShotInFlight = false;

            float touchlineY = (_restartPos.Y > 0) ? PitchDimensions.HalfWidth : -PitchDimensions.HalfWidth;
            float touchlineSign = (_restartPos.Y > 0) ? -1.0f : 1.0f;
            float clampedX = MathUtils.Clamp(_restartPos.X, -PitchDimensions.HalfLength + 1.5f, PitchDimensions.HalfLength - 1.5f);
            taker.Velocity = Vector2D.Zero;

            // Place ball clearly inside the pitch at release (0.55m inside touchline)
            Vector2D releasePos = new Vector2D(clampedX, touchlineY + touchlineSign * 0.55f);
            Ball.Reset(releasePos);
            Ball.Position = releasePos;
            Ball.Height = 1.1f;
            _consecutiveAerialHeaders = 0;

            // Find best open receiver among teammates inside the pitch with a clear throwing lane
            Player? bestReceiver = null;
            float bestScore = -1f;

            for (int t = 0; t < awardTeam.Players.Count; t++)
            {
                var tm = awardTeam.Players[t];
                if (tm == taker || tm.Role == PlayerRole.GK || tm.IsUnavailable) continue;

                // Receiver must be clearly inside the field of play (at least 3.5m inside touchline)
                if (MathF.Abs(tm.Position.Y) > PitchDimensions.HalfWidth - 3.5f) continue;

                float dist = taker.Position.DistanceTo(tm.Position);
                if (dist > 3.0f && dist < 21.0f)
                {
                    // Strict lane clearance check against all opponents
                    bool laneClear = true;
                    float minOppDistToLaneSq = 999f;
                    for (int o = 0; o < oppTeam.Players.Count; o++)
                    {
                        float dSq = MathUtils.DistanceSquaredPointToSegment(oppTeam.Players[o].Position, taker.Position, tm.Position, out _);
                        if (dSq < minOppDistToLaneSq) minOppDistToLaneSq = dSq;
                        if (dSq < 3.61f) // 1.9m corridor
                        {
                            laneClear = false;
                        }
                    }

                    if (!laneClear) continue; // Never throw straight into an enemy!

                    float markerDist = 999f;
                    for (int o = 0; o < oppTeam.Players.Count; o++)
                    {
                        float md = oppTeam.Players[o].Position.DistanceTo(tm.Position);
                        if (md < markerDist) markerDist = md;
                    }

                    float infieldDepth = PitchDimensions.HalfWidth - MathF.Abs(tm.Position.Y);
                    float forwardX = (tm.Position.X - taker.Position.X) * awardTeam.AttackDirection;
                    float score = 100f - dist * 3.0f + markerDist * 7.5f + forwardX * 0.8f + MathF.Sqrt(minOppDistToLaneSq) * 4.5f + MathF.Min(10.0f, infieldDepth) * 1.2f;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestReceiver = tm;
                    }
                }
            }

            if (bestReceiver == null)
            {
                // Fallback: pick the closest outfield player safely infield (>= 3.5m inside touchline)
                float bestDist = 999f;
                for (int t = 0; t < awardTeam.Players.Count; t++)
                {
                    var tm = awardTeam.Players[t];
                    if (tm == taker || tm.Role == PlayerRole.GK) continue;
                    if (MathF.Abs(tm.Position.Y) > PitchDimensions.HalfWidth - 3.5f) continue;
                    float d = taker.Position.DistanceTo(tm.Position);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestReceiver = tm;
                    }
                }
            }

            Vector2D throwDir;
            float throwDist;
            float throwSpeed;
            float throwLoft = 0.20f;

            if (bestReceiver != null)
            {
                throwDir = (bestReceiver.Position - releasePos).Normalized();
                throwDist = releasePos.DistanceTo(bestReceiver.Position);
                throwSpeed = MathF.Max(8.5f, MathF.Min(13.5f, 7.0f + throwDist * 0.35f));
            }
            else
            {
                // Fallback: throw firmly infield toward center of pitch
                throwDir = new Vector2D(awardTeam.AttackDirection * 0.35f, touchlineSign * 0.94f).Normalized();
                throwDist = 11.0f;
                throwSpeed = 9.5f;
            }

            // Guarantee throw direction is oriented safely INFIELD away from touchline
            if (throwDir.Y * touchlineSign < 0.50f)
            {
                throwDir = new Vector2D(throwDir.X * 0.55f, touchlineSign * 0.84f).Normalized();
            }

            if (taker.TeamId == 0) Stats.HomePassesAttempted++;
            else Stats.AwayPassesAttempted++;

            Ball.Kick(throwDir, throwSpeed, verticalSpeed: throwLoft, kicker: taker);
            Ball.IsDeliberateFootPass = true; // IFAB Law 12: GK cannot handle ball received directly from teammate throw-in
            Ball.IntendedReceiver = bestReceiver;
            Ball.TargetPosition = (bestReceiver != null) ? bestReceiver.Position : (releasePos + throwDir * throwDist);
            _pendingReceiver = bestReceiver;
            _pendingPasser = taker;

            taker.BallControlCooldown = 1.0f;
            taker.ActionCooldown = 0.50f;
            taker.Facing = throwDir;
            taker.Velocity = Vector2D.Zero;

            if (bestReceiver != null)
            {
                bestReceiver.IsSprintLatched = true;
                bestReceiver.SprintLatchTarget = bestReceiver.Position;
                bestReceiver.DribblePace = DribblePaceState.SprintBurst;
                bestReceiver.State = PlayerState.ChasingBall;
                bestReceiver.ActionCooldown = 0.0f;
                bestReceiver.BallControlCooldown = 0.0f;
                bestReceiver.TargetPosition = bestReceiver.Position;
                bestReceiver.Facing = -throwDir;
            }

            string receiverDesc = (bestReceiver != null)
                ? $"#{bestReceiver.Number} {bestReceiver.Name} ({bestReceiver.Position.X:F1}m, {bestReceiver.Position.Y:F1}m)"
                : $"infield space ({taker.Position.X + throwDir.X * throwDist:F1}m, {taker.Position.Y + throwDir.Y * throwDist:F1}m)";

            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.ThrowIn, taker.TeamId,
                $"THROW-IN! #{taker.Number} {taker.Name} ({taker.Position.X:F1}m, {taker.Position.Y:F1}m) throws in to {receiverDesc} [Dist: {throwDist:F1}m, Speed: {throwSpeed:F1}m/s, Dir: ({throwDir.X:F2}, {throwDir.Y:F2})]",
                taker.Position, taker, bestReceiver));

            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, taker, "THROW_IN", taker.Position,
                    $"Throw-in from ({taker.Position.X:F1}m, {taker.Position.Y:F1}m) to {receiverDesc} [Dist: {throwDist:F1}m, Speed: {throwSpeed:F1}m/s]");
            }
        }

        private void ExecuteOffsideFreeKick(Player taker, Team awardTeam, Team oppTeam)
        {
            State = MatchState.InPlay;
            _pendingPasser = taker;
            _isShotInFlight = false;

            // Ball is at the restart spot; taker walked naturally to spot
            Ball.Reset(_restartPos);

            // Find best passing option via normalized Risk vs Reward EV (supports safe short resets & medium/long forward restarts)
            Player? bestTarget = null;
            float bestEv = -1f;
            bool chosenIsShort = false;

            for (int t = 0; t < awardTeam.Players.Count; t++)
            {
                var tm = awardTeam.Players[t];
                if (tm == taker || tm.Role == PlayerRole.GK || tm.IsUnavailable) continue;

                float dist = _restartPos.DistanceTo(tm.Position);
                float forwardX = (tm.Position.X - _restartPos.X) * awardTeam.AttackDirection;

                if (dist >= 4.0f && dist <= 48.0f && forwardX >= -8.0f)
                {
                    if (OffsideChecker.CheckPassInstant(taker, tm, oppTeam, _restartPos, awardTeam).IsPlayerOffside(tm))
                    {
                        continue;
                    }
                    bool laneClear = true;
                    for (int o = 0; o < oppTeam.Players.Count; o++)
                    {
                        if (oppTeam.Players[o].IsUnavailable) continue;
                        if (MathUtils.DistanceSquaredPointToSegment(oppTeam.Players[o].Position, _restartPos, tm.Position, out _) < 5.76f)
                        {
                            laneClear = false;
                            break;
                        }
                    }

                    if (!laneClear && dist < 18.0f) continue;

                    float markerDist = 999f;
                    for (int o = 0; o < oppTeam.Players.Count; o++)
                    {
                        if (oppTeam.Players[o].IsUnavailable) continue;
                        float md = oppTeam.Players[o].Position.DistanceTo(tm.Position);
                        if (md < markerDist) markerDist = md;
                    }
                    if (markerDist < 2.8f) continue;

                    bool isShortOption = dist <= 20.0f && laneClear;
                    float retentionProb = isShortOption
                        ? MathUtils.Clamp(0.76f + (markerDist - 2.8f) * 0.03f, 0.76f, 0.94f)
                        : MathUtils.Clamp(0.42f + (markerDist - 2.8f) * 0.03f + (laneClear ? 0.14f : 0f), 0.42f, 0.76f);
                    float territoryValue = MathUtils.Clamp(0.42f + (forwardX + 8.0f) / 56.0f * 0.56f, 0.38f, 0.98f);
                    float roleBonus = (tm.Role == PlayerRole.CM || tm.Role == PlayerRole.DM) ? 1.08f : 1.0f;
                    float ev = retentionProb * (0.55f + 0.45f * territoryValue) * roleBonus;

                    if (ev > bestEv)
                    {
                        bestEv = ev;
                        bestTarget = tm;
                        chosenIsShort = isShortOption;
                    }
                }
            }

            if (bestTarget == null)
            {
                float bestFallbackDist = float.MaxValue;
                Vector2D idealSpot = _restartPos + new Vector2D(awardTeam.AttackDirection * 12.0f, 0f);
                for (int t = 0; t < awardTeam.Players.Count; t++)
                {
                    var tm = awardTeam.Players[t];
                    if (tm == taker || tm.Role == PlayerRole.GK) continue;
                    if (OffsideChecker.CheckPassInstant(taker, tm, oppTeam, _restartPos, awardTeam).IsPlayerOffside(tm)) continue;
                    float d = tm.Position.DistanceTo(idealSpot);
                    if (d < bestFallbackDist)
                    {
                        bestFallbackDist = d;
                        bestTarget = tm;
                    }
                }
            }

            if (bestTarget != null)
            {
                Vector2D kickDir = (bestTarget.Position - _restartPos).Normalized();
                float dist = _restartPos.DistanceTo(bestTarget.Position);
                float kickSpeed = chosenIsShort
                    ? MathUtils.Clamp(dist * 0.85f + 4.8f, 10.5f, 17.5f)
                    : MathF.Max(13.5f, MathF.Min(24.0f, dist * 1.05f + 5.0f));
                float kickHeight = (dist > 22.0f || !chosenIsShort && dist > 18.0f) ? 2.4f : 0.0f;

                if (taker.TeamId == 0) Stats.HomePassesAttempted++;
                else Stats.AwayPassesAttempted++;

                _pendingOffside = OffsideChecker.CheckPassInstant(taker, bestTarget, oppTeam, _restartPos, awardTeam);
                _passFlightTime = 0f;
                Ball.Kick(kickDir, kickSpeed, verticalSpeed: kickHeight, kicker: taker);
                Ball.IntendedReceiver = bestTarget;
                Ball.IsDeliberateFootPass = true;
                Ball.TargetPosition = bestTarget.Position;

                taker.ActionCooldown = 0.50f;
                taker.BallControlCooldown = 1.00f;
                taker.Facing = kickDir;
                taker.Velocity = Vector2D.Zero;

                bestTarget.IsSprintLatched = true;
                bestTarget.SprintLatchTarget = bestTarget.Position;
                bestTarget.DribblePace = DribblePaceState.SprintBurst;
                bestTarget.State = PlayerState.ChasingBall;
                bestTarget.TargetPosition = bestTarget.Position;
                bestTarget.Facing = -kickDir;
                bestTarget.ActionCooldown = 0.30f;
                bestTarget.BallControlCooldown = 0.0f;

                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.FreeKick, taker.TeamId,
                    $"OFFSIDE FREE KICK! #{taker.Number} {taker.Name} ({taker.Position.X:F1}m, {taker.Position.Y:F1}m) delivers free kick forward to #{bestTarget.Number} {bestTarget.Name} ({bestTarget.Position.X:F1}m, {bestTarget.Position.Y:F1}m)",
                    _restartPos, taker, bestTarget));

                if (Logger.EnableActionLogging)
                {
                    Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, taker, "OFFSIDE_FREE_KICK", bestTarget.Position,
                        $"Offside restart from ({taker.Position.X:F1}m, {taker.Position.Y:F1}m) to #{bestTarget.Number} {bestTarget.Name} ({bestTarget.Position.X:F1}m, {bestTarget.Position.Y:F1}m) [Dist: {dist:F1}m]");
                }
            }
            else
            {
                // Forward distribution punt
                Vector2D kickDir = new Vector2D(awardTeam.AttackDirection, 0f);
                Ball.Kick(kickDir, 18.0f, verticalSpeed: 1.8f, kicker: taker);
                taker.ActionCooldown = 0.50f;
                taker.BallControlCooldown = 1.00f;
            }
        }

        private void ExecuteDirectFreeKick(Player taker, Team awardTeam, Team oppTeam)
        {
            State = MatchState.InPlay;
            _pendingPasser = taker;
            _isShotInFlight = false;
            Ball.Reset(_restartPos);

            Vector2D oppGoal = (awardTeam.AttackDirection > 0) ? PitchDimensions.AwayGoalCenter : PitchDimensions.HomeGoalCenter;
            float distToGoal = _restartPos.DistanceTo(oppGoal);

            // 1. Direct Free Kick Strike on Goal (IFAB Law 13: inside 25m)
            bool isDangerousShootingRange = distToGoal <= 27.0f && (taker.Attributes.FreeKickAccuracy > 72f || distToGoal <= 20.0f);
            if (isDangerousShootingRange && Rng.NextDouble() < 0.38)
            {
                _isShotInFlight = true;
                if (awardTeam.TeamId == 0) Stats.HomeShots++;
                else Stats.AwayShots++;

                float xg = MathF.Max(0.05f, MathF.Min(0.25f, 0.22f * (taker.Attributes.FreeKickAccuracy / 99f) * MathF.Exp(-0.08f * MathF.Max(0f, distToGoal - 16.5f))));
                if (awardTeam.TeamId == 0) Stats.HomeExpectedGoals += xg;
                else Stats.AwayExpectedGoals += xg;

                float sideSign = (_restartPos.Y >= 0) ? -1f : 1f;
                float targetY = sideSign * (PitchDimensions.GoalHalfWidth * 0.72f) + (float)(Rng.NextDouble() * 1.5f - 0.75f);
                Vector2D shotTarget = new Vector2D(oppGoal.X, targetY);
                Vector2D kickDir = (shotTarget - _restartPos).Normalized();
                float kickSpeed = MathF.Max(21.0f, MathF.Min(28.0f, 18.0f + (taker.Attributes.ShotPower / 99f) * 10.0f));
                float kickHeight = 1.6f + (float)Rng.NextDouble() * 0.5f;
                float kickSpin = sideSign * (2.8f + (taker.Attributes.Curve / 99f) * 2.8f);

                Ball.Kick(kickDir, kickSpeed, verticalSpeed: kickHeight, kicker: taker, spin: kickSpin);
                taker.ActionCooldown = 0.80f;
                taker.BallControlCooldown = 1.00f;
                taker.Facing = kickDir;
                taker.Velocity = Vector2D.Zero;

                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.ShotOnTarget, taker.TeamId,
                    $"DIRECT FREE KICK! #{taker.Number} {taker.Name} ({taker.Position.X:F1}m, {taker.Position.Y:F1}m) curls a direct free kick strike towards goal (xG: {xg:F2})!",
                    _restartPos, taker, null));

                if (Logger.EnableActionLogging)
                {
                    Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, taker, "DIRECT_FREE_KICK", _restartPos,
                        $"Direct free kick strike on goal (xG: {xg:F2}) from ({taker.Position.X:F1}m, {taker.Position.Y:F1}m)");
                }
                return;
            }

            // 2. Short Build-Up vs Cross into Box vs Forward Long Pass on Unified Risk-Reward EV Scale
            Player? bestTarget = null;
            float bestEv = -1f;
            bool chosenIsShort = false;

            for (int t = 0; t < awardTeam.Players.Count; t++)
            {
                var tm = awardTeam.Players[t];
                if (tm == taker || tm.Role == PlayerRole.GK || tm.IsUnavailable) continue;

                float dist = _restartPos.DistanceTo(tm.Position);
                float forwardX = (tm.Position.X - _restartPos.X) * awardTeam.AttackDirection;

                if (dist > 3.5f && dist < 36.0f && forwardX > -15.0f)
                {
                    if (OffsideChecker.CheckPassInstant(taker, tm, oppTeam, _restartPos, awardTeam).IsPlayerOffside(tm))
                    {
                        continue; // Never restart a free kick straight into an offside trap
                    }
                    bool groundLaneClear = true;
                    for (int o = 0; o < oppTeam.Players.Count; o++)
                    {
                        if (oppTeam.Players[o].IsUnavailable) continue;
                        if (MathUtils.DistanceSquaredPointToSegment(oppTeam.Players[o].Position, _restartPos, tm.Position, out _) < 4.84f)
                        {
                            groundLaneClear = false;
                            break;
                        }
                    }

                    bool isAttackingBoxTarget = distToGoal < 28.0f && tm.Position.DistanceTo(oppGoal) < 18.0f;
                    bool isLoftedTarget = (dist > 22.0f) || isAttackingBoxTarget;
                    if (!groundLaneClear && !isLoftedTarget) continue; // Reject blocked short ground pass

                    float markerDist = 999f;
                    for (int o = 0; o < oppTeam.Players.Count; o++)
                    {
                        if (oppTeam.Players[o].IsUnavailable) continue;
                        float md = oppTeam.Players[o].Position.DistanceTo(tm.Position);
                        if (md < markerDist) markerDist = md;
                    }

                    if (markerDist < (isAttackingBoxTarget ? 2.2f : 3.2f)) continue;

                    bool isShortBuildUp = dist <= 22.0f && groundLaneClear && !isAttackingBoxTarget;
                    float retentionProb = isShortBuildUp
                        ? MathUtils.Clamp(0.76f + (markerDist - 3.2f) * 0.03f, 0.76f, 0.94f)
                        : (isAttackingBoxTarget
                            ? MathUtils.Clamp(0.40f + (markerDist - 2.2f) * 0.035f, 0.40f, 0.66f)
                            : MathUtils.Clamp(0.42f + (markerDist - 3.2f) * 0.03f + (groundLaneClear ? 0.14f : 0f), 0.42f, 0.76f));
                    float territoryValue = isAttackingBoxTarget
                        ? 0.98f
                        : MathUtils.Clamp(0.40f + (forwardX + 15.0f) / 48.0f * 0.52f, 0.36f, 0.92f);
                    float ev = retentionProb * (0.55f + 0.45f * territoryValue);
                    if (ev > bestEv)
                    {
                        bestEv = ev;
                        bestTarget = tm;
                        chosenIsShort = isShortBuildUp;
                    }
                }
            }

            if (bestTarget == null)
            {
                // Onside fallback: never launch a free kick straight into an offside trap even when marked forward
                float bestFallbackDist = float.MaxValue;
                Vector2D desiredSpot = _restartPos + new Vector2D(awardTeam.AttackDirection * 12.0f, 0f);
                for (int t = 0; t < awardTeam.Players.Count; t++)
                {
                    var tm = awardTeam.Players[t];
                    if (tm == taker || tm.Role == PlayerRole.GK) continue;
                    if (OffsideChecker.CheckPassInstant(taker, tm, oppTeam, _restartPos, awardTeam).IsPlayerOffside(tm)) continue;
                    float d = tm.Position.DistanceTo(desiredSpot);
                    if (d < bestFallbackDist)
                    {
                        bestFallbackDist = d;
                        bestTarget = tm;
                    }
                }
            }
            if (bestTarget == taker) bestTarget = null;

            if (bestTarget != null)
            {
                Vector2D targetLead = bestTarget.Position;
                bool isBoxCross = (distToGoal < 34.0f && bestTarget.Position.DistanceTo(oppGoal) < 18.5f);
                if (isBoxCross)
                {
                    // Lead box runners toward goal mouth only if teammate started clearly onside
                    targetLead = PitchDimensions.ClampToPitch(bestTarget.Position + new Vector2D(awardTeam.AttackDirection * 2.0f, 0f), 2.5f);
                }

                Vector2D kickDir = (targetLead - _restartPos).Normalized();
                float dist = _restartPos.DistanceTo(targetLead);
                float kickSpeed = chosenIsShort
                    ? MathUtils.Clamp(dist * 0.85f + 5.0f, 10.5f, 18.5f)
                    : MathF.Max(15.0f, MathF.Min(26.0f, dist * 1.08f + 6.0f));
                float flightTime = dist / MathF.Max(10.0f, kickSpeed);
                float kickHeight = (!chosenIsShort && (dist > 21.0f || isBoxCross))
                    ? MathUtils.Clamp(0.5f * Ball.Gravity * flightTime * 0.72f, 3.4f, 6.2f)
                    : 0.0f;

                if (taker.TeamId == 0) Stats.HomePassesAttempted++;
                else Stats.AwayPassesAttempted++;

                _pendingOffside = OffsideChecker.CheckPassInstant(taker, bestTarget, oppTeam, _restartPos, awardTeam);
                _passFlightTime = 0f;
                Ball.Kick(kickDir, kickSpeed, verticalSpeed: kickHeight, kicker: taker);
                Ball.IntendedReceiver = bestTarget;
                Ball.IsDeliberateFootPass = true;
                Ball.TargetPosition = targetLead;
                _pendingReceiver = bestTarget;

                taker.ActionCooldown = 0.50f;
                taker.BallControlCooldown = 1.00f;
                taker.Facing = kickDir;
                taker.Velocity = Vector2D.Zero;

                bestTarget.IsSprintLatched = true;
                bestTarget.SprintLatchTarget = targetLead;
                bestTarget.DribblePace = DribblePaceState.SprintBurst;
                bestTarget.State = PlayerState.ChasingBall;
                bestTarget.TargetPosition = targetLead;
                bestTarget.Facing = isBoxCross ? (oppGoal - bestTarget.Position).Normalized() : -kickDir;
                bestTarget.ActionCooldown = 0.20f;
                bestTarget.BallControlCooldown = 0.0f;

                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.FreeKick, taker.TeamId,
                    $"FREE KICK! #{taker.Number} {taker.Name} ({taker.Position.X:F1}m, {taker.Position.Y:F1}m) delivers free kick to #{bestTarget.Number} {bestTarget.Name} ({bestTarget.Position.X:F1}m, {bestTarget.Position.Y:F1}m)",
                    _restartPos, taker, bestTarget));

                if (Logger.EnableActionLogging)
                {
                    Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, taker, "FREE_KICK", bestTarget.Position,
                        $"Delivered free kick from ({taker.Position.X:F1}m, {taker.Position.Y:F1}m) to #{bestTarget.Number} {bestTarget.Name} ({bestTarget.Position.X:F1}m, {bestTarget.Position.Y:F1}m)");
                }
            }
            else
            {
                Vector2D kickDir = new Vector2D(awardTeam.AttackDirection, 0f);
                Ball.Kick(kickDir, 16.0f, verticalSpeed: 1.5f, kicker: taker);
                taker.ActionCooldown = 0.50f;
                taker.BallControlCooldown = 1.00f;
            }
        }

        private void ExecuteCornerKick(Player taker, Team awardTeam, Team oppTeam)
        {
            State = MatchState.InPlay;
            _pendingPasser = taker;
            _isShotInFlight = false;
            Ball.Reset(_restartPos);
            _consecutiveAerialHeaders = 0;

            Vector2D oppGoal = (awardTeam.AttackDirection > 0) ? PitchDimensions.AwayGoalCenter : PitchDimensions.HomeGoalCenter;
            float cornerSign = (_restartPos.Y >= 0f) ? 1.0f : -1.0f;

            // Count attacking vs defending box density to decide short-corner retain vs direct box delivery
            int boxAtts = 0;
            int boxDefs = 0;
            Player? shortOption = null;
            float shortMarkerDist = 0f;
            for (int t = 0; t < awardTeam.Players.Count; t++)
            {
                var tm = awardTeam.Players[t];
                if (tm == taker || tm.Role == PlayerRole.GK || tm.IsUnavailable) continue;
                if (tm.Position.DistanceTo(oppGoal) <= 18.5f) boxAtts++;
                if (tm.SetPieceAttackingRole == SetPieceAttackingRole.ShortCornerSupport && _restartPos.DistanceTo(tm.Position) <= 14.5f)
                {
                    float minMd = 999f;
                    for (int o = 0; o < oppTeam.Players.Count; o++)
                    {
                        float d = oppTeam.Players[o].Position.DistanceTo(tm.Position);
                        if (d < minMd) minMd = d;
                    }
                    if (minMd >= 3.2f)
                    {
                        shortOption = tm;
                        shortMarkerDist = minMd;
                    }
                }
            }
            for (int o = 0; o < oppTeam.Players.Count; o++)
            {
                var op = oppTeam.Players[o];
                if (op.Role != PlayerRole.GK && !op.IsUnavailable && op.Position.DistanceTo(oppGoal) <= 18.5f) boxDefs++;
            }

            if (shortOption != null && boxDefs >= boxAtts + 2 && Rng.NextDouble() < 0.28)
            {
                Vector2D shortDir = (shortOption.Position - _restartPos).Normalized();
                float sDist = _restartPos.DistanceTo(shortOption.Position);
                float shortSpeed = MathUtils.Clamp(11.5f + sDist * 0.25f, 12.0f, 15.2f);
                Ball.Kick(shortDir, shortSpeed, verticalSpeed: 0f, kicker: taker);
                Ball.IntendedReceiver = shortOption;
                Ball.IsDeliberateFootPass = true;
                Ball.TargetPosition = shortOption.Position;
                _pendingReceiver = shortOption;

                taker.ActionCooldown = 0.55f;
                taker.BallControlCooldown = 0.90f;
                taker.Facing = shortDir;
                taker.Velocity = Vector2D.Zero;

                shortOption.IsSprintLatched = true;
                shortOption.SprintLatchTarget = shortOption.Position;
                shortOption.DribblePace = DribblePaceState.SprintBurst;
                shortOption.State = PlayerState.ChasingBall;
                shortOption.TargetPosition = shortOption.Position;
                shortOption.BallControlCooldown = 0f;
                shortOption.ActionCooldown = 0f;

                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.CornerKick, taker.TeamId,
                    $"CORNER KICK! #{taker.Number} {taker.Name} plays short corner to #{shortOption.Number} {shortOption.Name} [Dist: {sDist:F1}m, Open: {shortMarkerDist:F1}m]",
                    _restartPos, taker, shortOption));
                return;
            }

            // Select best box target FIRST based on aerial ability, height, and marker separation outside GK 5.5m claim zone
            Player? bestReceiver = null;
            float bestTargetScore = -999f;
            for (int t = 0; t < awardTeam.Players.Count; t++)
            {
                var tm = awardTeam.Players[t];
                if (tm == taker || tm.Role == PlayerRole.GK || tm.IsUnavailable) continue;
                if (tm.SetPieceAttackingRole == SetPieceAttackingRole.RestDefenseAnchor) continue;
                float distToGoal = tm.Position.DistanceTo(oppGoal);
                if (distToGoal > 24.0f) continue;

                float markerDist = 999f;
                for (int o = 0; o < oppTeam.Players.Count; o++)
                {
                    if (oppTeam.Players[o].IsUnavailable) continue;
                    float md = oppTeam.Players[o].Position.DistanceTo(tm.Position);
                    if (md < markerDist) markerDist = md;
                }

                float score = (tm.Attributes.Heading * 0.35f) + (tm.Attributes.Jumping * 0.30f) + (tm.HeightCm * 0.20f) + markerDist * 7.5f;
                if (tm.Attributes.HasPlayStyle(PlayStyle.Aerial)) score += 12f;
                if (tm.SetPieceAttackingRole == SetPieceAttackingRole.NearPostRunner ||
                    tm.SetPieceAttackingRole == SetPieceAttackingRole.FarPostTarget ||
                    tm.SetPieceAttackingRole == SetPieceAttackingRole.PenaltySpotDisruptor) score += 10f;
                if (distToGoal < 5.5f) score -= 18f; // Avoid GK 6-yard claim radius

                if (score > bestTargetScore)
                {
                    bestTargetScore = score;
                    bestReceiver = tm;
                }
            }

            Vector2D crossTarget = (bestReceiver != null)
                ? PitchDimensions.ClampToPitch(bestReceiver.Position + new Vector2D(awardTeam.AttackDirection * 0.7f, -cornerSign * 0.7f), 3.0f)
                : oppGoal + new Vector2D(-awardTeam.AttackDirection * 11.5f, 0f);

            Vector2D idealKickDir = (crossTarget - _restartPos).Normalized();
            float dist = _restartPos.DistanceTo(crossTarget);
            float flightTime = MathUtils.Clamp(dist / 21.0f, 1.05f, 1.85f);
            float kickSpeed = MathUtils.Clamp(dist / (flightTime * 0.84f), 20.0f, 27.5f);
            float kickHeight = MathUtils.Clamp((1.70f + 0.5f * Ball.Gravity * flightTime * flightTime) / flightTime, 6.2f, 10.2f);
            float curlSpin = cornerSign * awardTeam.AttackDirection * 2.6f;

            float cornerErrRad = ComputeKickAngularErrorRad(
                taker, oppTeam, idealKickDir, kickSpeed, taker.Attributes.Crossing,
                settledHoldTime: 0.80f, baseFloorRad: 0.008f, skillSpreadRad: 0.032f, spin: curlSpin);
            Vector2D kickDir = ApplyKickScatter(idealKickDir, cornerErrRad, out _);

            if (taker.TeamId == 0) Stats.HomePassesAttempted++;
            else Stats.AwayPassesAttempted++;

            Ball.Kick(kickDir, kickSpeed, verticalSpeed: kickHeight, kicker: taker, spin: curlSpin);
            Ball.IntendedReceiver = bestReceiver;
            Ball.TargetPosition = crossTarget;
            _pendingReceiver = bestReceiver;

            taker.ActionCooldown = 0.60f;
            taker.BallControlCooldown = 1.00f;
            taker.Facing = kickDir;
            taker.Velocity = Vector2D.Zero;

            if (bestReceiver != null)
            {
                bestReceiver.IsSprintLatched = true;
                bestReceiver.SprintLatchTarget = crossTarget;
                bestReceiver.DribblePace = DribblePaceState.SprintBurst;
                bestReceiver.State = PlayerState.ChasingBall;
                bestReceiver.TargetPosition = crossTarget;
                bestReceiver.BallControlCooldown = 0f;
                bestReceiver.ActionCooldown = 0f;
            }

            string receiverDesc = (bestReceiver != null)
                ? $"#{bestReceiver.Number} {bestReceiver.Name} ({bestReceiver.Position.X:F1}m, {bestReceiver.Position.Y:F1}m)"
                : $"penalty area ({crossTarget.X:F1}m, {crossTarget.Y:F1}m)";

            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.CornerKick, taker.TeamId,
                $"CORNER KICK! #{taker.Number} {taker.Name} ({taker.Position.X:F1}m, {taker.Position.Y:F1}m) swings corner kick towards {receiverDesc} [Dist: {dist:F1}m, Speed: {kickSpeed:F1}m/s, Loft: {kickHeight:F1}m/s]",
                _restartPos, taker, bestReceiver));
            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, taker, "CORNER_KICK", crossTarget,
                    $"Swung corner kick into box towards {receiverDesc} from ({taker.Position.X:F1}m, {taker.Position.Y:F1}m) at {kickSpeed:F1}m/s");
            }
        }

        private void ExecutePenaltyKick(Player taker, Team awardTeam, Team oppTeam)
        {
            State = MatchState.InPlay;
            _pendingPasser = null;
            _pendingOffside = null;
            _isShotInFlight = true;
            Ball.Reset(_restartPos);

            Vector2D oppGoal = (awardTeam.AttackDirection > 0) ? PitchDimensions.AwayGoalCenter : PitchDimensions.HomeGoalCenter;

            // Kicker chooses Left (45%), Right (45%), or Center/Panenka (10%)
            double zoneRoll = Rng.NextDouble();
            int shotZone; // -1 = Left (-Y), 0 = Center, +1 = Right (+Y)
            if (zoneRoll < 0.45) shotZone = -1;
            else if (zoneRoll < 0.90) shotZone = 1;
            else shotZone = 0;

            float penSkill = MathUtils.Clamp((taker.Attributes.Penalties * 0.55f + taker.Attributes.Composure * 0.25f + taker.Attributes.Finishing * 0.20f) / 99f, 0f, 1f);
            float missChance = MathUtils.Clamp(0.08f - penSkill * 0.05f, 0.02f, 0.08f);
            bool deliberateWideMiss = Rng.NextDouble() < missChance;

            float targetY;
            float kickSpeed;
            float kickHeight;
            if (shotZone == 0)
            {
                targetY = (float)(Rng.NextDouble() * 0.90 - 0.45);
                kickSpeed = 20.5f + penSkill * 3.5f; // Placed central/Panenka chip
                kickHeight = 1.15f + (float)Rng.NextDouble() * 0.55f;
            }
            else
            {
                float cornerOffset = 2.75f + (float)Rng.NextDouble() * 0.65f;
                if (deliberateWideMiss)
                {
                    cornerOffset = PitchDimensions.GoalHalfWidth + 0.35f + (float)Rng.NextDouble() * 0.65f;
                }
                targetY = shotZone * cornerOffset;
                kickSpeed = 26.5f + (taker.Attributes.ShotPower / 99f) * 4.5f;
                kickHeight = 0.50f + (float)Rng.NextDouble() * 0.95f;
            }

            Vector2D shotTarget = new Vector2D(oppGoal.X, targetY);
            Vector2D kickDir = (shotTarget - _restartPos).Normalized();

            if (awardTeam.TeamId == 0)
            {
                Stats.HomeShots++;
                Stats.HomeExpectedGoals += 0.78f;
            }
            else
            {
                Stats.AwayShots++;
                Stats.AwayExpectedGoals += 0.78f;
            }

            Ball.Kick(kickDir, kickSpeed, verticalSpeed: kickHeight, kicker: taker);
            taker.ActionCooldown = 0.90f;
            taker.BallControlCooldown = 1.20f;
            taker.Facing = kickDir;
            taker.Velocity = Vector2D.Zero;

            // Goalkeeper anticipatory guess (PMC6162804 / PMC7985061: 11m flight ~365-500ms < 700-900ms visual react+dive)
            Player? defGk = oppTeam.Goalkeeper;
            string gkGuessStr = string.Empty;
            if (defGk != null)
            {
                float cueReadEdge = ((defGk.Attributes.Anticipation + defGk.Attributes.GkReflexes) - (taker.Attributes.Penalties + taker.Attributes.Composure)) * 0.0012f;
                float correctReadProb = MathUtils.Clamp(0.46f + cueReadEdge, 0.35f, 0.56f);
                int gkGuessZone;
                if (Rng.NextDouble() < correctReadProb)
                {
                    gkGuessZone = shotZone;
                }
                else
                {
                    if (shotZone == 0)
                    {
                        gkGuessZone = (Rng.NextDouble() < 0.5) ? -1 : 1;
                    }
                    else
                    {
                        // Strongly prefer diving to opposite corner rather than standing center on a wrong guess
                        gkGuessZone = (Rng.NextDouble() < 0.88) ? -shotZone : 0;
                    }
                }

                bool stayCenter = (gkGuessZone == 0);
                float guessY = gkGuessZone * (2.85f + (float)Rng.NextDouble() * 0.45f);
                Vector2D guessPoint = new Vector2D(oppGoal.X - awardTeam.AttackDirection * 0.45f, guessY);
                float maxDiveSpd = Futgol.Engine.Entities.Goalkeeper.ScriptedPhysicsGoalkeeper.ComputeMaxDiveSpeed(defGk);
                Futgol.Engine.Entities.Goalkeeper.ScriptedPhysicsGoalkeeper.Instance.CommitPenaltyGuess(
                    defGk,
                    guessPoint,
                    maxDiveSpd,
                    stayCenter,
                    penaltyTaker: taker,
                    ball: Ball);

                string guessLabel = gkGuessZone == 0 ? "stays center" : (gkGuessZone > 0 ? "dives right" : "dives left");
                gkGuessStr = (gkGuessZone == shotZone) ? $" [GK guessed right: {guessLabel}]" : $" [GK guessed wrong: {guessLabel}]";
            }

            string shotZoneStr = shotZone == 0 ? "down the middle" : (shotZone > 0 ? "towards right corner" : "towards left corner");
            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.ShotOnTarget, taker.TeamId,
                $"PENALTY KICK! #{taker.Number} {taker.Name} ({taker.Position.X:F1}m, {taker.Position.Y:F1}m) strikes penalty {shotZoneStr} (xG: 0.78)!{gkGuessStr}",
                _restartPos, taker, null));
            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, taker, "PENALTY_KICK", shotTarget,
                    $"Penalty kick strike from ({_restartPos.X:F1}m, {_restartPos.Y:F1}m) towards ({shotTarget.X:F1}m, {shotTarget.Y:F1}m){gkGuessStr}");
            }
        }

        private void ExecuteGoalKick(Player taker, Team awardTeam, Team oppTeam)
        {
            State = MatchState.InPlay;
            _pendingPasser = taker;
            _pendingOffside = null;
            _isShotInFlight = false;
            Ball.Reset(_restartPos);
            _consecutiveAerialHeaders = 0;

            bool prefersShortPlay = awardTeam.Tactics.Style == TacticalStyle.TikiTaka || awardTeam.Tactics.Style == TacticalStyle.JogoBonito;
            bool prefersLongDirect = awardTeam.Tactics.Style == TacticalStyle.KickAndRush || awardTeam.Tactics.Style == TacticalStyle.DirectCounter;

            Player? chosenTarget = null;
            bool chosenIsShort = false;
            float bestEv = -1f;

            float ownGoalX = awardTeam.AttackDirection > 0 ? -PitchDimensions.HalfLength : PitchDimensions.HalfLength;
            int highPressers = 0;
            float nearestOppToOwnGoal = 999f;
            for (int o = 0; o < oppTeam.Players.Count; o++)
            {
                var opp = oppTeam.Players[o];
                if (opp.IsUnavailable || opp.Role == PlayerRole.GK) continue;
                float distToOwnGoalX = MathF.Abs(opp.Position.X - ownGoalX);
                // Genuine box high-press only counts inside ~23m of goal line (mid-block forwards stand ~30-35m out)
                if (distToOwnGoalX <= 23.0f) highPressers++;
                if (distToOwnGoalX < nearestOppToOwnGoal) nearestOppToOwnGoal = distToOwnGoalX;
            }
            float pressRiskPenalty = (highPressers >= 2 || nearestOppToOwnGoal < 20.5f)
                ? MathUtils.Clamp(1.0f - (highPressers * 0.16f) - MathF.Max(0f, 22.0f - nearestOppToOwnGoal) * 0.020f, 0.24f, 0.65f)
                : 1.0f;

            for (int t = 0; t < awardTeam.Players.Count; t++)
            {
                var tm = awardTeam.Players[t];
                if (tm == taker || tm.Role == PlayerRole.GK || tm.IsUnavailable) continue;

                float dist = _restartPos.DistanceTo(tm.Position);
                if (dist < 4.5f || dist >= 80.0f) continue;

                float markerDist = 999f;
                int oppNearTarget = 0;
                for (int o = 0; o < oppTeam.Players.Count; o++)
                {
                    if (oppTeam.Players[o].IsUnavailable) continue;
                    float md = oppTeam.Players[o].Position.DistanceTo(tm.Position);
                    if (md < markerDist) markerDist = md;
                    if (md <= 6.5f) oppNearTarget++;
                }

                bool laneClear = true;
                for (int o = 0; o < oppTeam.Players.Count; o++)
                {
                    if (oppTeam.Players[o].IsUnavailable) continue;
                    if (MathUtils.DistanceSquaredPointToSegment(oppTeam.Players[o].Position, _restartPos, tm.Position, out _) < 6.25f)
                    {
                        laneClear = false;
                        break;
                    }
                }

                // Short build-up option: high retention when unmarked in open corridor; risky only when box is genuinely high-pressed
                float reqShortMarker = (highPressers >= 2) ? 4.5f : 3.8f;
                if (dist <= 30.0f && laneClear && markerDist >= reqShortMarker)
                {
                    float retentionProb = MathUtils.Clamp(0.78f + (markerDist - 3.8f) * 0.025f + (taker.Attributes.ShortPassing / 99f) * 0.06f, 0.78f, 0.95f);
                    float territoryValue = MathUtils.Clamp(0.48f + (dist / 30.0f) * 0.18f, 0.48f, 0.66f);
                    float roleBonus = (tm.Role == PlayerRole.CB || tm.Role == PlayerRole.LB || tm.Role == PlayerRole.RB || tm.Role == PlayerRole.DM) ? 1.06f : 1.0f;
                    float styleMod = prefersShortPlay ? 1.15f : (prefersLongDirect ? 0.85f : 1.0f);
                    float jitter = 1.0f + ((float)Rng.NextDouble() * 0.08f - 0.04f);
                    float ev = retentionProb * (0.55f + 0.45f * territoryValue) * roleBonus * styleMod * pressRiskPenalty * jitter;

                    if (ev > bestEv)
                    {
                        bestEv = ev;
                        chosenTarget = tm;
                        chosenIsShort = true;
                    }
                }

                // Long distribution option: higher territory upside balanced against aerial contest density
                if (dist > 29.0f && markerDist >= 3.2f)
                {
                    float aerialEdge = MathUtils.Clamp((tm.Attributes.Heading + tm.Attributes.Strength + tm.Attributes.Jumping) / 297f, 0f, 1f);
                    float aerialCrowdMod = (highPressers >= 2) ? 0.92f : ((oppNearTarget >= 2) ? 0.74f : ((oppNearTarget == 1 && markerDist < 5.5f) ? 0.88f : 1.0f));
                    float retentionProb = MathUtils.Clamp((0.46f + (markerDist - 3.2f) * 0.030f + aerialEdge * 0.15f) * aerialCrowdMod, 0.36f, 0.74f);
                    if (MathF.Abs(tm.Position.Y) > 18.5f) retentionProb *= 0.75f;
                    float territoryValue = MathUtils.Clamp(0.70f + ((dist - 29.0f) / 50.0f) * 0.20f, 0.70f, 0.90f);
                    float roleBonus = ((tm.Role == PlayerRole.ST || tm.Role == PlayerRole.CAM || tm.Role == PlayerRole.CM) && MathF.Abs(tm.Position.Y) <= 16.0f)
                        ? 1.08f
                        : ((tm.Role == PlayerRole.LW || tm.Role == PlayerRole.RW) ? 1.04f : 0.95f);
                    float styleMod = prefersLongDirect ? 1.18f : (prefersShortPlay ? 0.82f : 1.0f);
                    float jitter = 1.0f + ((float)Rng.NextDouble() * 0.10f - 0.05f);
                    float ev = retentionProb * (0.50f + 0.50f * territoryValue) * roleBonus * styleMod * jitter;

                    if (ev > bestEv)
                    {
                        bestEv = ev;
                        chosenTarget = tm;
                        chosenIsShort = false;
                    }
                }
            }

            if (chosenTarget == null)
            {
                chosenTarget = awardTeam.GetClosestOutfieldPlayer(_restartPos + new Vector2D(awardTeam.AttackDirection * 32.0f, 0f), exclude: taker);
                chosenIsShort = false;
            }
            if (chosenTarget != null)
            {
                bool isShortBuildUp = chosenIsShort;
                Vector2D aimPos = (!isShortBuildUp && MathF.Abs(chosenTarget.Position.Y) > 18.0f)
                    ? new Vector2D(chosenTarget.Position.X, MathUtils.Clamp(chosenTarget.Position.Y * 0.80f, -18.0f, 18.0f))
                    : chosenTarget.Position;
                Vector2D kickDir = (aimPos - _restartPos).Normalized();
                float dist = _restartPos.DistanceTo(aimPos);
                // Calibrated ballistic goal kick: lands infield at central/wide aerial targets (~50-65m) without overshooting into throw-ins
                float kickSpeed = isShortBuildUp
                    ? MathF.Max(12.0f, MathF.Min(18.5f, dist * 0.90f + 4.5f))
                    : MathUtils.Clamp(22.5f + dist * 0.085f, 25.0f, 27.8f);
                float kickHeight = isShortBuildUp
                    ? 0.0f
                    : MathUtils.Clamp(13.6f + MathF.Max(0f, dist - 48.0f) * 0.04f, 13.6f, 14.5f);

                if (taker.TeamId == 0) Stats.HomePassesAttempted++;
                else Stats.AwayPassesAttempted++;

                Ball.Kick(kickDir, kickSpeed, verticalSpeed: kickHeight, kicker: taker);
                Ball.IntendedReceiver = chosenTarget;
                Ball.IsDeliberateFootPass = true;
                Ball.TargetPosition = aimPos;
                _pendingReceiver = chosenTarget;

                taker.ActionCooldown = 0.60f;
                taker.BallControlCooldown = 1.00f;
                taker.Facing = kickDir;
                taker.Velocity = Vector2D.Zero;

                chosenTarget.IsSprintLatched = true;
                chosenTarget.SprintLatchTarget = chosenTarget.Position;
                chosenTarget.DribblePace = DribblePaceState.SprintBurst;
                chosenTarget.State = PlayerState.ChasingBall;
                chosenTarget.TargetPosition = chosenTarget.Position;
                chosenTarget.Facing = -kickDir;
                chosenTarget.ActionCooldown = 0.20f;
                chosenTarget.BallControlCooldown = 0.0f;

                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.GoalKick, taker.TeamId,
                    $"GOAL KICK! #{taker.Number} {taker.Name} ({taker.Position.X:F1}m, {taker.Position.Y:F1}m) distributes {(isShortBuildUp ? "short build-up" : "long")} goal kick to #{chosenTarget.Number} {chosenTarget.Name} ({chosenTarget.Position.X:F1}m, {chosenTarget.Position.Y:F1}m) [Dist: {dist:F1}m]",
                    _restartPos, taker, chosenTarget));
            }
        }

        private void HandleOffsideWhistle(Player offsidePlayer)
        {
            Vector2D offsideSpot = offsidePlayer.Position;
            Player? passer = _pendingPasser;
            _pendingOffside = null;
            _isShotInFlight = false;
            _pendingPasser = null;
            int defendingTeamId = (offsidePlayer.TeamId == 0) ? 1 : 0;

            if (offsidePlayer.TeamId == 0)
            {
                Stats.HomeOffsides++;
                Stats.HomePossessionLosses++;
            }
            else
            {
                Stats.AwayOffsides++;
                Stats.AwayPossessionLosses++;
            }

            Clock.RecordDeadTime(35.0f);

            string passerInfo = (passer != null) ? $" [Passer: #{passer.Number} {passer.Name} ({passer.Position.X:F1}m, {passer.Position.Y:F1}m)]" : "";
            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.Offside, offsidePlayer.TeamId,
                $"OFFSIDE! Whistle blows on #{offsidePlayer.Number} {offsidePlayer.Name} ({offsidePlayer.Position.X:F1}m, {offsidePlayer.Position.Y:F1}m){passerInfo}", offsideSpot, offsidePlayer, passer));
            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, offsidePlayer, "OFFSIDE", offsideSpot,
                    $"Offside whistle on #{offsidePlayer.Number} {offsidePlayer.Name} ({offsidePlayer.Position.X:F1}m, {offsidePlayer.Position.Y:F1}m)");
            }

            HandleSetPieceRestart(offsideSpot, defendingTeamId, "OFFSIDE_FREE_KICK");
        }

        public enum DisciplinaryCardType : byte
        {
            None = 0,
            YellowCard = 1,
            SecondYellowRedCard = 2,
            DirectRedCard = 3
        }

        /// <summary>
        /// Evaluates IFAB Law 12 disciplinary sanctions (Yellow Card, Second Yellow -> Red, Direct Red)
        /// based on foul severity, excessive force, DOGSO 4-criteria (with penalty-area Double Jeopardy downgrade),
        /// Stopping a Promising Attack (SPA), and persistent offences.
        /// </summary>
        public DisciplinaryCardType EvaluateDisciplinarySanction(
            Player tackler,
            Player fouledPlayer,
            string reason,
            bool isSlide,
            bool isFromBehind,
            float closingSpeed,
            bool attemptedBall,
            bool isPenaltyBoxFoul,
            out string cardReason)
        {
            cardReason = string.Empty;
            Team defTeam = (tackler.TeamId == 0) ? HomeTeam : AwayTeam;
            int defGoalSide = -defTeam.AttackDirection;
            Vector2D defGoalCenter = (defGoalSide < 0) ? PitchDimensions.HomeGoalCenter : PitchDimensions.AwayGoalCenter;

            Vector2D foulSpot = fouledPlayer.Position;
            Vector2D toGoal = defGoalCenter - foulSpot;
            float distToDefGoal = toGoal.Length();
            Vector2D toGoalDir = (distToDefGoal > 0.01f) ? (toGoal / distToDefGoal) : new Vector2D(defGoalSide, 0f);

            // IFAB Law 12 DOGSO Criteria: distance to goal, general direction of play, control likelihood, number/location of covering defenders
            bool movingTowardGoal = (fouledPlayer.Facing.Dot(toGoalDir) > 0.25f)
                || (fouledPlayer.Velocity.LengthSquared() > 0.25f && fouledPlayer.Velocity.Normalized().Dot(toGoalDir) > 0.25f);
            bool inDogsoRange = distToDefGoal <= 34.0f;

            int coveringOutfieldDefenders = 0;
            int aheadCorridorDefenders = 0;
            for (int i = 0; i < defTeam.Players.Count; i++)
            {
                var def = defTeam.Players[i];
                if (def == tackler || def.Role == PlayerRole.GK || def.IsUnavailable) continue;

                float defDistToGoal = def.Position.DistanceTo(defGoalCenter);
                float distToGoalLineSeg = MathUtils.DistancePointToSegment(def.Position, foulSpot, defGoalCenter, out _);
                if (defDistToGoal <= distToDefGoal + 1.5f && distToGoalLineSeg <= 6.0f)
                {
                    coveringOutfieldDefenders++;
                }
                if (defDistToGoal <= distToDefGoal + 2.0f && distToGoalLineSeg <= 11.0f)
                {
                    aheadCorridorDefenders++;
                }
            }

            bool isDogso = inDogsoRange && movingTowardGoal && coveringOutfieldDefenders == 0;

            // 1. Serious Foul Play / Excessive Force -> Direct Red Card (IFAB Law 12: contact force/safety endangerment, not outcome alone)
            bool isSeriousFoulPlay = (isSlide && isFromBehind && closingSpeed >= 5.0f)
                || (isSlide && !attemptedBall && closingSpeed >= 6.8f)
                || (isFromBehind && !attemptedBall && closingSpeed >= 6.4f);
            if (isSeriousFoulPlay)
            {
                cardReason = "Serious foul play (excessive force)";
                return DisciplinaryCardType.DirectRedCard;
            }

            // 2. DOGSO Adjudication (IFAB Law 12 + Penalty Area Double Jeopardy Rule)
            if (isDogso)
            {
                if (!isPenaltyBoxFoul || !attemptedBall)
                {
                    cardReason = isPenaltyBoxFoul
                        ? "DOGSO inside penalty area (no attempt to play ball)"
                        : "DOGSO outside penalty area";
                    return DisciplinaryCardType.DirectRedCard;
                }
                else
                {
                    // Inside penalty area + genuine attempt to play/challenge for the ball -> Yellow Card (Double Jeopardy downgrade)
                    cardReason = "DOGSO inside penalty area (ball attempt downgrade)";
                    return (tackler.YellowCards >= 1)
                        ? DisciplinaryCardType.SecondYellowRedCard
                        : DisciplinaryCardType.YellowCard;
                }
            }

            // 3. Cautionable Offences (IFAB Law 12): Reckless foul, Stopping a Promising Attack (SPA), Persistent Offences
            bool isReckless = (isSlide && (isFromBehind || closingSpeed >= 3.2f || !attemptedBall))
                || (reason == "SLIDE_CRASH")
                || (closingSpeed >= 4.8f && !attemptedBall)
                || (isFromBehind && !attemptedBall && closingSpeed >= 4.0f);
            bool isBreakingAtPace = fouledPlayer.Velocity.Dot(toGoalDir) >= 2.2f;
            bool isSpa = !isDogso && movingTowardGoal && isBreakingAtPace && distToDefGoal <= 42.0f && aheadCorridorDefenders <= 1;
            bool isPersistent = (tackler.YellowCards == 0 && tackler.FoulsCommitted >= 3)
                || (tackler.YellowCards >= 1 && tackler.FoulsCommitted >= 5);

            if (isReckless || isSpa || isPersistent)
            {
                cardReason = isReckless
                    ? "Reckless challenge"
                    : (isSpa ? "Stopping a promising attack (SPA)" : $"Persistent offences ({tackler.FoulsCommitted} fouls)");
                return (tackler.YellowCards >= 1)
                    ? DisciplinaryCardType.SecondYellowRedCard
                    : DisciplinaryCardType.YellowCard;
            }

            return DisciplinaryCardType.None;
        }

        private void MovePlayerOffPitch(Player player)
        {
            player.HasBall = false;
            player.GkHoldingInHands = false;
            player.GkHandsHoldTimer = 0f;
            player.IsSprintLatched = false;
            player.IsMicroShuffling = false;
            player.Velocity = Vector2D.Zero;
            player.Acceleration = Vector2D.Zero;
            player.State = PlayerState.Idle;
            if (Ball.Owner == player) Ball.SetOwner(null);
            if (Ball.IntendedReceiver == player) Ball.IntendedReceiver = null;
            if (_pendingReceiver == player) _pendingReceiver = null;
            if (_setPieceTaker == player) _setPieceTaker = null;

            // Park cleanly off the pitch in the technical area sideline
            float benchX = (player.TeamId == 0) ? (-10.0f - (player.Number % 5) * 1.2f) : (10.0f + (player.Number % 5) * 1.2f);
            player.Position = new Vector2D(benchX, -PitchDimensions.HalfWidth - 3.2f);
            player.TargetPosition = player.Position;
            player.HomePosition = player.Position;
        }

        private void SendPlayerOff(Player player)
        {
            player.IsSentOff = true;
            MovePlayerOffPitch(player);
        }

        private void RemoveInjuredPlayerFromPitch(Player player)
        {
            player.IsInjured = true;
            MovePlayerOffPitch(player);
        }

        public void HandleFoulCommitted(
            Player tackler,
            Player fouledPlayer,
            string reason = "",
            bool isSlide = false,
            bool isFromBehind = false,
            float closingSpeed = 0f,
            bool attemptedBall = true)
        {
            Vector2D foulSpot = fouledPlayer.Position;
            Vector2D tacklerSpot = tackler.Position;
            int awardTeamId = fouledPlayer.TeamId;
            _isShotInFlight = false;
            _pendingPasser = null;
            Clock.RecordDeadTime(22.0f);

            if (tackler.TeamId == 0) Stats.HomeFouls++;
            else Stats.AwayFouls++;
            tackler.FoulsCommitted++;

            tackler.ActionCooldown = 0.80f;
            tackler.BallControlCooldown = 1.20f;

            // IFAB Law 14: Foul committed by defending player inside their own 18-yard penalty area awards a Penalty Kick
            Team foulDefTeam = (tackler.TeamId == 0) ? HomeTeam : AwayTeam;
            int defGoalSide = -foulDefTeam.AttackDirection;
            bool isPenaltyBoxFoul = (defGoalSide < 0 ? foulSpot.X <= -PitchDimensions.HalfLength + 16.5f : foulSpot.X >= PitchDimensions.HalfLength - 16.5f)
                                    && MathF.Abs(foulSpot.Y) <= 20.16f;

            DisciplinaryCardType sanction = EvaluateDisciplinarySanction(
                tackler, fouledPlayer, reason, isSlide, isFromBehind, closingSpeed, attemptedBall, isPenaltyBoxFoul, out string cardReason);

            string cardText = "";
            if (sanction == DisciplinaryCardType.YellowCard)
            {
                tackler.YellowCards++;
                if (tackler.TeamId == 0) Stats.HomeYellowCards++;
                else Stats.AwayYellowCards++;
                cardText = $" [YELLOW CARD: {cardReason}]";
                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.YellowCard, tackler.TeamId,
                    $"YELLOW CARD! #{tackler.Number} {tackler.Name} cautioned ({cardReason})", foulSpot, tackler, fouledPlayer));
                if (Logger.EnableActionLogging)
                {
                    Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, tackler, "YELLOW_CARD", foulSpot, cardReason);
                }
            }
            else if (sanction == DisciplinaryCardType.SecondYellowRedCard)
            {
                tackler.YellowCards++;
                tackler.RedCards++;
                if (tackler.TeamId == 0) { Stats.HomeYellowCards++; Stats.HomeRedCards++; }
                else { Stats.AwayYellowCards++; Stats.AwayRedCards++; }
                cardText = $" [2ND YELLOW -> RED CARD: {cardReason}]";
                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.YellowCard, tackler.TeamId,
                    $"SECOND YELLOW CARD! #{tackler.Number} {tackler.Name} cautioned ({cardReason})", foulSpot, tackler, fouledPlayer));
                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.RedCard, tackler.TeamId,
                    $"RED CARD (2nd Yellow)! #{tackler.Number} {tackler.Name} sent off ({cardReason})", foulSpot, tackler, fouledPlayer));
                if (Logger.EnableActionLogging)
                {
                    Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, tackler, "RED_CARD", foulSpot, $"2nd Yellow: {cardReason}");
                }
                SendPlayerOff(tackler);
            }
            else if (sanction == DisciplinaryCardType.DirectRedCard)
            {
                tackler.RedCards++;
                if (tackler.TeamId == 0) Stats.HomeRedCards++;
                else Stats.AwayRedCards++;
                cardText = $" [RED CARD: {cardReason}]";
                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.RedCard, tackler.TeamId,
                    $"DIRECT RED CARD! #{tackler.Number} {tackler.Name} sent off ({cardReason})", foulSpot, tackler, fouledPlayer));
                if (Logger.EnableActionLogging)
                {
                    Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, tackler, "RED_CARD", foulSpot, $"Direct Red: {cardReason}");
                }
                SendPlayerOff(tackler);
            }

            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.FoulCommitted, tackler.TeamId,
                $"FOUL [{reason}]! #{tackler.Number} {tackler.Name} ({tacklerSpot.X:F1}m, {tacklerSpot.Y:F1}m) fouls #{fouledPlayer.Number} {fouledPlayer.Name} ({fouledPlayer.Position.X:F1}m, {fouledPlayer.Position.Y:F1}m){cardText}{(isPenaltyBoxFoul ? " -> PENALTY KICK AWARDED!" : "")}", foulSpot, tackler, fouledPlayer));
            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, tackler, "FOUL", foulSpot,
                    $"Fouled #{fouledPlayer.Number} {fouledPlayer.Name} ({fouledPlayer.Position.X:F1}m, {fouledPlayer.Position.Y:F1}m) from ({tacklerSpot.X:F1}m, {tacklerSpot.Y:F1}m){cardText}");
            }

            EvaluateFoulContactInjury(tackler, fouledPlayer, isSlide, isFromBehind, closingSpeed, attemptedBall, foulSpot, sanction);

            if (isPenaltyBoxFoul)
            {
                Vector2D penSpot = new Vector2D(defGoalSide * (PitchDimensions.HalfLength - 11.0f), 0f);
                HandleSetPieceRestart(penSpot, awardTeamId, "PENALTY_KICK");
            }
            else
            {
                HandleSetPieceRestart(foulSpot, awardTeamId, "FREE_KICK");
            }
        }

        /// <summary>
        /// Enforces IFAB Law 12 when a goalkeeper handles or carries the ball in hands outside their own 18-yard penalty area:
        /// awards a Direct Free Kick at the spot of the offence plus Yellow Card (or Direct Red Card on DOGSO).
        /// </summary>
        public void HandleGkHandballOutsideBox(Player gk, Vector2D violationSpot)
        {
            gk.GkHoldingInHands = false;
            gk.GkHandsHoldTimer = 0f;
            gk.GkOutsideBoxHandballPending = false;
            gk.HasBall = false;
            if (Ball.Owner == gk) Ball.SetOwner(null);
            Ball.IntendedReceiver = null;
            _pendingPasser = null;
            _pendingReceiver = null;
            _isShotInFlight = false;

            Team defTeam = (gk.TeamId == 0) ? HomeTeam : AwayTeam;
            Team oppTeam = (gk.TeamId == 0) ? AwayTeam : HomeTeam;
            int defGoalSide = -defTeam.AttackDirection;
            Vector2D defGoalCenter = (defGoalSide < 0) ? PitchDimensions.HomeGoalCenter : PitchDimensions.AwayGoalCenter;
            Vector2D foulSpot = PitchDimensions.ClampToPitch(violationSpot, 0.5f);

            Clock.RecordDeadTime(20.0f);
            if (gk.TeamId == 0) Stats.HomeFouls++;
            else Stats.AwayFouls++;
            gk.FoulsCommitted++;
            gk.ActionCooldown = 0.80f;
            gk.BallControlCooldown = 1.20f;

            // IFAB Law 12 DOGSO check for GK handball outside the penalty area: attacker in danger zone with no covering defender
            Player? closestAttacker = null;
            float bestOppDist = 999f;
            for (int i = 0; i < oppTeam.Players.Count; i++)
            {
                var opp = oppTeam.Players[i];
                if (opp.IsUnavailable || opp.Role == PlayerRole.GK) continue;
                float d = opp.Position.DistanceTo(foulSpot);
                if (d < bestOppDist)
                {
                    bestOppDist = d;
                    closestAttacker = opp;
                }
            }

            int coveringDefenders = 0;
            float spotGoalDist = foulSpot.DistanceTo(defGoalCenter);
            for (int i = 0; i < defTeam.Players.Count; i++)
            {
                var def = defTeam.Players[i];
                if (def == gk || def.IsUnavailable) continue;
                float dGoal = def.Position.DistanceTo(defGoalCenter);
                float dCorridor = MathUtils.DistancePointToSegment(def.Position, foulSpot, defGoalCenter, out _);
                if (dGoal <= spotGoalDist + 1.5f && dCorridor <= 6.5f)
                {
                    coveringDefenders++;
                }
            }

            bool isDogsoHandball = (closestAttacker != null && bestOppDist <= 10.5f && spotGoalDist <= 34.0f && coveringDefenders == 0);
            DisciplinaryCardType sanction = isDogsoHandball
                ? DisciplinaryCardType.DirectRedCard
                : (gk.YellowCards >= 1 ? DisciplinaryCardType.SecondYellowRedCard : DisciplinaryCardType.YellowCard);
            string cardReason = isDogsoHandball
                ? "DOGSO (GK handling outside penalty area)"
                : "GK handling/carrying ball outside penalty area";

            string cardText;
            if (sanction == DisciplinaryCardType.DirectRedCard)
            {
                gk.RedCards++;
                if (gk.TeamId == 0) Stats.HomeRedCards++;
                else Stats.AwayRedCards++;
                cardText = $" [RED CARD: {cardReason}]";
                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.RedCard, gk.TeamId,
                    $"DIRECT RED CARD! #{gk.Number} {gk.Name} sent off ({cardReason})", foulSpot, gk, closestAttacker));
                SendPlayerOff(gk);
            }
            else if (sanction == DisciplinaryCardType.SecondYellowRedCard)
            {
                gk.YellowCards++;
                gk.RedCards++;
                if (gk.TeamId == 0) { Stats.HomeYellowCards++; Stats.HomeRedCards++; }
                else { Stats.AwayYellowCards++; Stats.AwayRedCards++; }
                cardText = $" [2ND YELLOW -> RED CARD: {cardReason}]";
                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.YellowCard, gk.TeamId,
                    $"SECOND YELLOW CARD! #{gk.Number} {gk.Name} cautioned ({cardReason})", foulSpot, gk, closestAttacker));
                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.RedCard, gk.TeamId,
                    $"RED CARD (2nd Yellow)! #{gk.Number} {gk.Name} sent off ({cardReason})", foulSpot, gk, closestAttacker));
                SendPlayerOff(gk);
            }
            else
            {
                gk.YellowCards++;
                if (gk.TeamId == 0) Stats.HomeYellowCards++;
                else Stats.AwayYellowCards++;
                cardText = $" [YELLOW CARD: {cardReason}]";
                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.YellowCard, gk.TeamId,
                    $"YELLOW CARD! #{gk.Number} {gk.Name} cautioned ({cardReason})", foulSpot, gk, closestAttacker));
            }

            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.FoulCommitted, gk.TeamId,
                $"HANDBALL OUTSIDE BOX! GK #{gk.Number} {gk.Name} handled outside the 18-yard area ({foulSpot.X:F1}m, {foulSpot.Y:F1}m){cardText} -> DIRECT FREE KICK!",
                foulSpot, gk, closestAttacker));

            HandleSetPieceRestart(foulSpot, oppTeam.TeamId, "FREE_KICK");
        }

        /// <summary>
        /// Evaluates contact trauma probability from a tackle foul based on collision severity and victim fatigue.
        /// Sanction (YC/RC) remains strictly determined by IFAB Law 12 contact criteria already evaluated.
        /// </summary>
        public static float ComputeFoulContactInjuryProbability(
            Player tackler,
            Player victim,
            bool isSlide,
            bool isFromBehind,
            float closingSpeed,
            bool attemptedBall)
        {
            if (victim.IsUnavailable) return 0f;

            float impact = 0.006f;
            if (isSlide) impact += 0.030f;
            if (isFromBehind) impact += 0.025f;
            if (!attemptedBall) impact += 0.022f;
            if (closingSpeed > 3.2f) impact += MathUtils.Clamp((closingSpeed - 3.2f) * 0.026f, 0f, 0.11f);
            if (tackler.Attributes.HasPlayStyle(PlayStyle.Bruiser)) impact *= 1.18f;

            float victimToughness = 1.15f - (victim.Attributes.Strength / 99f) * 0.30f;
            float exhaustionScale = 1.0f + ((100f - victim.MatchStamina) / 100f) * 0.70f;
            float reinjuryScale = victim.IsMinorInjured ? 1.50f : 1.0f;
            return MathUtils.Clamp(impact * victimToughness * exhaustionScale * reinjuryScale, 0f, 0.35f);
        }

        private void EvaluateFoulContactInjury(
            Player tackler,
            Player victim,
            bool isSlide,
            bool isFromBehind,
            float closingSpeed,
            bool attemptedBall,
            Vector2D foulSpot,
            DisciplinaryCardType sanction)
        {
            float injProb = ComputeFoulContactInjuryProbability(tackler, victim, isSlide, isFromBehind, closingSpeed, attemptedBall);
            if (injProb <= 0f || _injuryRng.NextDouble() >= injProb) return;

            bool highTraumaImpact = victim.IsMinorInjured
                || (isSlide && (isFromBehind || closingSpeed >= 5.2f))
                || (!attemptedBall && closingSpeed >= 5.8f)
                || sanction == DisciplinaryCardType.DirectRedCard;
            bool isSeriousExit = victim.Role != PlayerRole.GK && highTraumaImpact && _injuryRng.NextDouble() < 0.35;

            if (victim.TeamId == 0) Stats.HomeInjuries++;
            else Stats.AwayInjuries++;

            if (isSeriousExit)
            {
                victim.InjuryType = "Contact injury (forced off)";
                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.PlayerInjured, victim.TeamId,
                    $"INJURY! #{victim.Number} {victim.Name} ({victim.Position.X:F1}m, {victim.Position.Y:F1}m) suffers contact injury from #{tackler.Number} {tackler.Name} and is forced off!",
                    foulSpot, victim, tackler));
                RemoveInjuredPlayerFromPitch(victim);
            }
            else
            {
                victim.IsMinorInjured = true;
                victim.InjuryType = "Contact knock";
                victim.BodyBalance = MathF.Min(victim.BodyBalance, 0.45f);
                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.PlayerInjured, victim.TeamId,
                    $"KNOCK! #{victim.Number} {victim.Name} ({victim.Position.X:F1}m, {victim.Position.Y:F1}m) picks up a contact knock from #{tackler.Number} {tackler.Name} and plays on limping.",
                    foulSpot, victim, tackler));
            }
        }

        private void HandleDroppedBallRestart(Vector2D spot, int preferredTeamId, string? customReason = null)
        {
            Vector2D clampedSpot = PitchDimensions.ClampToPitch(spot, 1.0f);
            bool inWestBox = PitchDimensions.IsInsidePenaltyArea(clampedSpot, -1);
            bool inEastBox = PitchDimensions.IsInsidePenaltyArea(clampedSpot, 1);
            int westDefTeamId = (HomeTeam.AttackDirection > 0) ? 0 : 1;
            int eastDefTeamId = 1 - westDefTeamId;
            int awardTeamId = inWestBox ? westDefTeamId : (inEastBox ? eastDefTeamId : (preferredTeamId == 0 || preferredTeamId == 1 ? preferredTeamId : 0));

            HandleSetPieceRestart(clampedSpot, awardTeamId, "DROPPED_BALL");
            if ((inWestBox || inEastBox))
            {
                Team boxTeam = (awardTeamId == 0) ? HomeTeam : AwayTeam;
                if (boxTeam.Goalkeeper != null)
                {
                    _setPieceTaker = boxTeam.Goalkeeper;
                    _setPieceTaker.TargetPosition = clampedSpot;
                }
            }

            string teamName = (awardTeamId == 0) ? HomeTeam.Name : AwayTeam.Name;
            string reasonSuffix = string.IsNullOrWhiteSpace(customReason) ? string.Empty : $" ({customReason})";
            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.DroppedBall, awardTeamId,
                $"DROPPED BALL! Referee restarts play via Law 8 dropped ball for {teamName} at ({clampedSpot.X:F1}m, {clampedSpot.Y:F1}m){reasonSuffix}",
                clampedSpot, _setPieceTaker));
        }

        private void HandleSetPieceRestart(Vector2D spot, int restartTeamId, string actionName)
        {
            bool isOffside = actionName.Contains("OFFSIDE");
            bool isCorner = actionName.Contains("CORNER");
            bool isPenalty = actionName.Contains("PENALTY");
            bool isThrowIn = !isCorner && !isPenalty && (MathF.Abs(spot.Y) > PitchDimensions.HalfWidth - 1.8f || actionName.Contains("THROW"));

            State = MatchState.SetPiecePending;
            _pendingSetPieceType = actionName;
            _setPiecePhase = SetPiecePhase.Repositioning;
            _settledHoldTimer = 0f;
            _refereePauseTimer = 0f;
            _takerRunUpTimer = 0f;
            _refereeRequiredPause = isThrowIn ? 0.45f : (isPenalty ? 1.8f : (isCorner ? 1.0f : 0.85f));
            _stateTimer = isOffside ? 11.0f : (isThrowIn ? 5.0f : (isCorner ? 12.0f : (isPenalty ? 9.0f : 9.5f)));
            _restartTeamId = restartTeamId;
            _restartPos = spot;
            _pendingOffside = null;
            _isShotInFlight = false;
            _pendingPasser = null;

            Team awardTeam = (restartTeamId == 0) ? HomeTeam : AwayTeam;
            Team oppTeam = (restartTeamId == 0) ? AwayTeam : HomeTeam;
            Ball.Reset(spot);

            // Dedicated Taker Selection:
            Player taker;
            if (isPenalty)
            {
                taker = awardTeam.GetStriker();
            }
            else if (isOffside)
            {
                // In defensive half, designate the nearest Center Back or Goalkeeper (if inside penalty box)
                bool isInsidePenaltyBox = MathF.Abs(spot.Y) < 20.16f && (awardTeam.AttackDirection > 0 ? spot.X < -PitchDimensions.HalfLength + 16.5f : spot.X > PitchDimensions.HalfLength - 16.5f);
                if (isInsidePenaltyBox && awardTeam.Goalkeeper != null)
                {
                    taker = awardTeam.Goalkeeper;
                }
                else
                {
                    // Find nearest Center Back or Fullback
                    Player? bestDef = null;
                    float minDefDist = 999f;
                    for (int p = 0; p < awardTeam.Players.Count; p++)
                    {
                        var player = awardTeam.Players[p];
                        if (player.Role == PlayerRole.GK || player.IsUnavailable) continue;
                        float d = player.Position.DistanceTo(spot);
                        if (player.Role == PlayerRole.CB) d *= 0.6f; // Strongly prefer CB to step up and claim offside kick
                        if (d < minDefDist)
                        {
                            minDefDist = d;
                            bestDef = player;
                        }
                    }
                    taker = bestDef ?? awardTeam.GetClosestOutfieldPlayer(spot);
                }
            }
            else if (isThrowIn)
            {
                // Find nearest Fullback (LB/RB) or Winger (LW/RW) on that flank
                Player? bestThrower = null;
                float minThrowDist = 999f;
                for (int p = 0; p < awardTeam.Players.Count; p++)
                {
                    var player = awardTeam.Players[p];
                    if (player.Role == PlayerRole.GK || player.IsUnavailable) continue;
                    float d = player.Position.DistanceTo(spot);
                    bool isFlank = (player.Role == PlayerRole.LB || player.Role == PlayerRole.RB || player.Role == PlayerRole.LW || player.Role == PlayerRole.RW);
                    if (isFlank) d *= 0.88f;
                    if (d < minThrowDist)
                    {
                        minThrowDist = d;
                        bestThrower = player;
                    }
                }
                taker = bestThrower ?? awardTeam.GetClosestOutfieldPlayer(spot);
            }
            else
            {
                taker = awardTeam.GetClosestOutfieldPlayer(spot);
            }

            _setPieceTaker = taker;
            Vector2D throwerSpot = isThrowIn 
                ? new Vector2D(MathUtils.Clamp(spot.X, -PitchDimensions.HalfLength + 1.5f, PitchDimensions.HalfLength - 1.5f), (spot.Y > 0) ? PitchDimensions.HalfWidth - 0.55f : -PitchDimensions.HalfWidth + 0.55f)
                : PitchDimensions.ClampToPitch(spot, 0.55f);
            taker.TargetPosition = throwerSpot;
            taker.BallControlCooldown = 0.0f;

            if (isThrowIn)
            {
                // Infield facing for thrower
                float throwYDir = (spot.Y > 0) ? -1.0f : 1.0f;
                taker.Facing = new Vector2D(awardTeam.AttackDirection * 0.35f, throwYDir).Normalized();
            }
            else
            {
                taker.Facing = (spot - taker.Position).LengthSquared() > 0.01f ? (spot - taker.Position).Normalized() : new Vector2D(awardTeam.AttackDirection, 0f);
            }

            int oppCount = oppTeam.Players.Count;
            for (int i = 0; i < oppCount; i++)
            {
                var opp = oppTeam.Players[i];
                if (opp.Position.DistanceSquaredTo(spot) < 36.0f) // 6m
                {
                    Vector2D retreatDir = (opp.Position.DistanceSquaredTo(spot) > 0.01f) 
                        ? (opp.Position - spot).Normalized() 
                        : new Vector2D(-oppTeam.AttackDirection, 0f);
                    opp.TargetPosition = spot + retreatDir * 6.5f;
                    opp.ActionCooldown = 0.50f;
                    opp.BallControlCooldown = 0.80f;
                }
            }

            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, taker, actionName, spot, $"{actionName} restart for {awardTeam.Name}");
            }
        }

        private void HandleGoalScored(int scoringTeamId)
        {
            _restartTeamId = (scoringTeamId == 0) ? 1 : 0;
            _pendingOffside = null;
            _isShotInFlight = false;

            if (scoringTeamId == 0)
            {
                Stats.HomeGoals++;
                Stats.HomeShotsOnTarget++;
                if (Stats.HomeShots < Stats.HomeShotsOnTarget) Stats.HomeShots = Stats.HomeShotsOnTarget;
            }
            else
            {
                Stats.AwayGoals++;
                Stats.AwayShotsOnTarget++;
                if (Stats.AwayShots < Stats.AwayShotsOnTarget) Stats.AwayShots = Stats.AwayShotsOnTarget;
            }

            Team scorerTeam = (scoringTeamId == 0) ? HomeTeam : AwayTeam;
            Team oppTeam = (scoringTeamId == 0) ? AwayTeam : HomeTeam;
            var scorer = Ball.LastToucher ?? scorerTeam.GetStriker();
            var oppGk = oppTeam.Goalkeeper;
            var assister = (_pendingPasser != null && _pendingPasser != scorer && _pendingPasser.TeamId == scorer.TeamId) ? _pendingPasser : null;

            // Trigger contextual celebration director!
            State = MatchState.GoalCelebration;
            Celebration.TriggerCelebration(scorer, scorerTeam, oppTeam, Ball, Stats.HomeGoals, Stats.AwayGoals, Clock.ElapsedSeconds / 60f, Rng);
            Clock.RecordDeadTime(Celebration.Duration + 14.0f);

            _pendingPasser = null;
            _pendingReceiver = null;
            Ball.IntendedReceiver = null;

            string gkInfo = (oppGk != null) ? $" past #{oppGk.Number} {oppGk.Name} ({oppGk.Position.X:F1}m, {oppGk.Position.Y:F1}m)" : "";
            string assistInfo = (assister != null) ? $" (Assisted by #{assister.Number} {assister.Name} ({assister.Position.X:F1}m, {assister.Position.Y:F1}m))" : "";

            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.GoalScored, scoringTeamId,
                $"GOAL! #{scorer.Number} {scorer.Name} ({scorer.Position.X:F1}m, {scorer.Position.Y:F1}m) scores for {scorerTeam.Name}{gkInfo}!{assistInfo} {Celebration.CelebrationNarrative}", Ball.Position, scorer, assister ?? oppGk));
            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, scorer, "GOAL", Ball.Position,
                    $"Goal scored by #{scorer.Number} {scorer.Name} ({scorer.Position.X:F1}m, {scorer.Position.Y:F1}m) for {scorerTeam.Name}! Score: {Stats.HomeGoals} - {Stats.AwayGoals} ({Celebration.CelebrationNarrative})");
            }
        }

        private void HandleOutOfBounds(MatchEventType restartType, Vector2D restartPos, int restartTeamId)
        {
            _restartTeamId = restartTeamId;
            _restartPos = restartPos;
            _pendingOffside = null;
            _isShotInFlight = false;
            _pendingPasser = null;
            _pendingReceiver = null;
            Ball.IntendedReceiver = null;
            Clock.RecordDeadTime(14.0f);

            Team awardTeam = (restartTeamId == 0) ? HomeTeam : AwayTeam;
            Team oppTeam = (restartTeamId == 0) ? AwayTeam : HomeTeam;

            string boundary = (restartType == MatchEventType.ThrowIn) 
                ? (Ball.Position.Y > 0 ? "Touchline (+Y North)" : "Touchline (-Y South)") 
                : (Ball.Position.X > 0 ? "Goal Line (+X East)" : "Goal Line (-X West)");
            var lastToucher = Ball.LastToucher;
            string touchInfo = (lastToucher != null) 
                ? $"#{lastToucher.Number} {lastToucher.Name} ({lastToucher.Position.X:F1}m, {lastToucher.Position.Y:F1}m)" 
                : $"Team {Ball.LastTouchTeamId}";

            bool isDefendingConcededCorner = (restartType == MatchEventType.CornerKick && lastToucher != null && lastToucher.TeamId != restartTeamId && lastToucher.Role != PlayerRole.GK);
            string cornerNotice = "";
            if (isDefendingConcededCorner && lastToucher != null)
            {
                string defTeamLabel = (lastToucher.TeamId == 0) ? "Home/Blue" : "Away/Red";
                cornerNotice = $" [UNFORCED CORNER CONCEDED by {defTeamLabel} #{lastToucher.Number} {lastToucher.Role}]";
                Console.WriteLine($"[CONCEDED CORNER] {defTeamLabel} #{lastToucher.Number} {lastToucher.Name} ({lastToucher.Role}) kicked ball out over own goal line at ({Ball.Position.X:F1}m, {Ball.Position.Y:F1}m, vel: ({Ball.Velocity.X:F1}, {Ball.Velocity.Y:F1})m/s) -> Corner Kick conceded to {awardTeam.Name}!");
            }

            if (restartType != MatchEventType.CornerKick)
            {
                Log.Add(new MatchEvent(Clock.ElapsedSeconds, restartType, restartTeamId,
                    $"OUT OF BOUNDS! Ball crossed {boundary} at ({Ball.Position.X:F1}m, {Ball.Position.Y:F1}m, H: {Ball.Height:F2}m) [vel: ({Ball.Velocity.X:F1}, {Ball.Velocity.Y:F1})m/s, spd: {Ball.Velocity.Length():F1}m/s]. Last touch by {touchInfo}. Restart: {restartType} awarded to {awardTeam.Name} at ({restartPos.X:F1}m, {restartPos.Y:F1}m){cornerNotice}",
                    Ball.Position, lastToucher));
            }

            if (restartType == MatchEventType.ThrowIn || isDefendingConcededCorner)
            {
                if (restartTeamId == 0) Stats.AwayPossessionLosses++;
                else Stats.HomePossessionLosses++;
            }

            if (restartType == MatchEventType.GoalKick)
            {
                Vector2D goalKickSpot = (awardTeam.AttackDirection > 0)
                    ? new Vector2D(-PitchDimensions.HalfLength + 5.5f, (restartPos.Y >= 0 ? 5.0f : -5.0f))
                    : new Vector2D(PitchDimensions.HalfLength - 5.5f, (restartPos.Y >= 0 ? 5.0f : -5.0f));
                Player? gk = (awardTeam.Goalkeeper != null && !awardTeam.Goalkeeper.IsUnavailable)
                    ? awardTeam.Goalkeeper
                    : awardTeam.GetClosestOutfieldPlayer(goalKickSpot);

                Ball.Reset(goalKickSpot);
                _setPieceTaker = gk;
                _restartPos = goalKickSpot;
                _pendingSetPieceType = "GOAL_KICK";
                State = MatchState.SetPiecePending;
                _setPiecePhase = SetPiecePhase.Repositioning;
                _settledHoldTimer = 0f;
                _refereePauseTimer = 0f;
                _refereeRequiredPause = 0.85f;
                _takerRunUpTimer = 0f;
                _stateTimer = 7.5f;

                if (gk != null)
                {
                    gk.TargetPosition = goalKickSpot;
                    gk.BallControlCooldown = 0f;
                }

                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.GoalKick, awardTeam.TeamId,
                    $"GOAL KICK! #{gk?.Number} {gk?.Name} ({goalKickSpot.X:F1}m, {goalKickSpot.Y:F1}m) prepares goal kick restart for {awardTeam.Name}", goalKickSpot, gk));
                if (Logger.EnableActionLogging)
                {
                    Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, gk ?? awardTeam.GetStriker(), "GOAL_KICK", goalKickSpot, $"GoalKick restart for {awardTeam.Name} at ({goalKickSpot.X:F1}m, {goalKickSpot.Y:F1}m)");
                }
            }
            else
            {
                HandleSetPieceRestart(restartPos, restartTeamId, restartType.ToString().ToUpperInvariant());
            }
        }

        private void HandleDropBall(Vector2D dropPos, int beneficiaryTeamId)
        {
            _restartTeamId = beneficiaryTeamId;
            _pendingOffside = null;
            _isShotInFlight = false;
            _pendingPasser = null;
            Ball.Reset(dropPos);

            Team dropTeam = (beneficiaryTeamId == 0) ? HomeTeam : AwayTeam;
            var receiver = dropTeam.GetClosestOutfieldPlayer(dropPos);
            
            State = MatchState.SetPiecePending;
            _stateTimer = 1.5f;
            Clock.RecordDeadTime(10.0f);
            _pendingSetPieceType = "DROP_BALL";
            _setPieceTaker = receiver;
            _restartPos = dropPos;

            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.FreeKick, beneficiaryTeamId,
                $"REF DEFLECTION! IFAB Law 9.1 Drop Ball restarted at ({dropPos.X:F1}m, {dropPos.Y:F1}m) to #{receiver.Number} {receiver.Name} ({receiver.Position.X:F1}m, {receiver.Position.Y:F1}m)", dropPos, receiver));
            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, receiver, "DROP_BALL", dropPos, $"IFAB Law 9.1 Drop Ball awarded to #{receiver.Number} {receiver.Name} ({receiver.Position.X:F1}m, {receiver.Position.Y:F1}m) for {dropTeam.Name}");
            }
        }

    }
}
