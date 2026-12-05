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
        public bool CanGoalkeeperHandleBall(Player gk, Ball ball, Team oppTeam, out bool isHighStress)
        {
            isHighStress = false;
            if (gk == null || gk.Role != PlayerRole.GK || gk.IsUnavailable || gk.GkStance == GoalkeeperStance.Prone || gk.ProneRecoveryTimer > 0f)
            {
                return false;
            }

            int ownGoalSide = (gk.AttackDirection != 0) ? -gk.AttackDirection : ((gk.TeamId == 0) ? -1 : 1);
            bool insideOwnBox = PitchDimensions.IsInsidePenaltyArea(gk.Position, ownGoalSide)
                && PitchDimensions.IsInsidePenaltyArea(ball.Position, ownGoalSide)
                && MathF.Abs(gk.Position.X) >= 36.1f
                && MathF.Abs(gk.Position.Y) <= 20.10f;
            if (!insideOwnBox)
            {
                return false;
            }

            float ballSpeedSq = ball.Velocity.LengthSquared();
            bool nearGoalMouth = MathF.Abs(ball.Position.X) >= 44.0f && MathF.Abs(ball.Position.Y) <= 11.0f;
            bool oppPressingBox = false;
            if (oppTeam != null)
            {
                for (int o = 0; o < oppTeam.Players.Count; o++)
                {
                    var opp = oppTeam.Players[o];
                    if (opp.IsUnavailable) continue;
                    if (opp.Position.DistanceSquaredTo(ball.Position) <= 42.25f // <= 6.5m
                        || opp.Position.DistanceSquaredTo(gk.Position) <= 30.25f) // <= 5.5m
                    {
                        oppPressingBox = true;
                        break;
                    }
                }
            }

            isHighStress = _isShotInFlight || oppPressingBox || nearGoalMouth || ballSpeedSq >= 20.25f || ball.Height > 0.85f;

            // IFAB Law 12: GK may legally handle inside own penalty area whenever last touched by an opponent (or neutral)
            if (ball.LastTouchTeamId != gk.TeamId)
            {
                return true;
            }

            // IFAB Law 12: Teammate header or uncontrolled deflection may be caught in hands
            if (ball.IsDeflectionOrHeader)
            {
                return true;
            }

            // IFAB Law 12 Back-Pass Rule: Deliberate foot pass or throw-in by a teammate cannot be handled
            if (ball.IsDeliberateFootPass)
            {
                return false;
            }

            // Unclassified loose teammate touch in a high-stress box scramble may be gathered safely
            return isHighStress;
        }

        private void HandleBallContests(float dt)
        {
            // 1. DEFENDER 6-YARD BOX PANIC CLEARANCE (Stops cheap tap-in rebounds)
            if (Ball.Owner == null && !_isShotInFlight && Ball.Height < 1.5f)
            {
                for (int t = 0; t < 2; t++)
                {
                    Team defTeam = (t == 0) ? HomeTeam : AwayTeam;
                    int defSide = (defTeam.AttackDirection > 0) ? -1 : 1;
                    Vector2D ownGoal = (defSide < 0) ? PitchDimensions.HomeGoalCenter : PitchDimensions.AwayGoalCenter;

                    if (Ball.Position.DistanceSquaredTo(ownGoal) < 64.0f) // Within 8m of own goal (6-yard box panic clearance)
                    {
                        var defs = defTeam.Players;
                        for (int i = 0; i < defs.Count; i++)
                        {
                            var def = defs[i];
                            if (def.Role == PlayerRole.GK || def.IsUnavailable || def.BallControlCooldown > 0f) continue;

                            const float playerPhysicalRadius = 0.425f;
                            float clearanceReach = playerPhysicalRadius + Ball.Radius; // 0.535m
                            if (def.Position.DistanceSquaredTo(Ball.Position) <= clearanceReach * clearanceReach)
                            {
                                Vector2D clearDir = new Vector2D(defTeam.AttackDirection, (float)Rng.NextDouble() * 2f - 1f).Normalized();
                                Ball.Kick(clearDir, 29.0f + (float)Rng.NextDouble() * 6.0f, 6.5f, def);
                                _pendingOffside = null; // Deliberate clearance resets offside
                                _isShotInFlight = false;
                                def.BallControlCooldown = 0.90f;
                                def.ActionCooldown = 0.45f;

                                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.TackleWon, def.TeamId,
                                    $"PANIC CLEARANCE! #{def.Number} {def.Name} ({def.Position.X:F1}m, {def.Position.Y:F1}m) smashes loose ball out of the 6-yard box!", def.Position, def));
                                return;
                            }
                        }
                    }
                }
            }

            // 2. AERIAL DUELS & CROSS CONTESTS (Multi-Player Physical Resolution)
            if (Ball.Owner == null && !_isShotInFlight && Ball.Height > 1.35f && Ball.Height < 4.2f)
            {
                Player? bestAerialWinner = null;
                float highestAerialPower = -1f;
                _aerialContestersScratch.Clear();
                var contesters = _aerialContestersScratch;

                for (int i = 0; i < 22; i++)
                {
                    var player = _allPlayers[i];
                    if (player.IsUnavailable || player.BallControlCooldown > 0f || player.GkStance == GoalkeeperStance.Prone || player.ProneRecoveryTimer > 0f) continue;
                    Team tmTeam = (player.TeamId == 0) ? HomeTeam : AwayTeam;
                    var teamGk = tmTeam.Goalkeeper;
                    if (player.Role != PlayerRole.GK && teamGk != null && teamGk.IsClaimingBoxBall
                        && PitchDimensions.IsInsidePenaltyArea(Ball.Position, -tmTeam.AttackDirection)
                        && teamGk.Position.DistanceSquaredTo(Ball.Position) <= 81.0f)
                    {
                        continue; // Keeper's ball: teammates yield the aerial challenge inside the box
                    }

                    float distSq = player.Position.DistanceSquaredTo(Ball.Position);
                    if (distSq < 25.0f) // 5.0m radius around aerial landing
                    {
                        float standingHeadHeight = player.HeightCm / 100.0f;
                        float verticalLeap = (player.Attributes.Jumping / 99.0f) * 0.75f + (player.Attributes.HasPlayStyle(PlayStyle.Aerial) ? 0.20f : 0.0f);
                        float totalAerialReach = standingHeadHeight + verticalLeap;
                        float reachMargin = (player.Role == PlayerRole.GK) ? 0.30f : 0.08f;

                        if (totalAerialReach + reachMargin >= Ball.Height)
                        {
                            contesters.Add(player);

                            float horizDist = MathF.Sqrt(distSq);
                            float proximityScore = 1.0f / (1.0f + horizDist * 1.5f);
                            float aerialPower = (proximityScore * 35.0f) +
                                                (standingHeadHeight * 22.0f) +
                                                (player.Attributes.HeadingAccuracy * 0.20f) +
                                                (player.Attributes.Jumping * 0.15f) +
                                                (player.Attributes.Strength * 0.10f) +
                                                (player.Attributes.HasPlayStyle(PlayStyle.Aerial) ? 16.0f : 0.0f);

                            float totalPower = aerialPower + ((float)Rng.NextDouble() * 4.0f - 2.0f);

                            if (totalPower > highestAerialPower)
                            {
                                highestAerialPower = totalPower;
                                bestAerialWinner = player;
                            }
                        }
                    }
                }

                if (bestAerialWinner != null)
                {
                    var player = bestAerialWinner;
                    float headContactReach = 1.45f + (player.Attributes.HasPlayStyle(PlayStyle.Aerial) ? 0.35f : 0f);
                    if (player.Position.DistanceSquaredTo(Ball.Position) > headContactReach * headContactReach)
                    {
                        // Approaching landing zone; ball still in flight
                        return;
                    }

                    // IFAB Law 11: Offside check on aerial crosses and lofted through-balls
                    if (_pendingOffside != null && _pendingOffside.IsPlayerOffside(player))
                    {
                        HandleOffsideWhistle(player);
                        return;
                    }
                    _pendingOffside = null;

                    // Physical jostling & body displacement on all nearby losers
                    for (int c = 0; c < contesters.Count; c++)
                    {
                        var loser = contesters[c];
                        if (loser == player) continue;

                        Vector2D pushAway = (loser.Position - player.Position).Normalized();
                        if (pushAway.LengthSquared() < 0.1f) pushAway = new Vector2D(0.5f, 0.5f);
                        loser.BodyBalance = MathF.Max(0.20f, loser.BodyBalance - 0.35f);
                        loser.Velocity += pushAway * 2.2f;
                        loser.BallControlCooldown = 0.40f;
                    }

                    bool hasOpponentNearby = false;
                    bool hasCloseContestingOpp = false;
                    bool isInFrontOfAllOpponents = true;
                    Vector2D toIncomingBall = (Ball.Velocity.LengthSquared() > 1.0f)
                        ? -Ball.Velocity.Normalized()
                        : ((Ball.Position - player.Position).LengthSquared() > 0.01f ? (Ball.Position - player.Position).Normalized() : player.Facing);
                    float winnerBallDist = player.Position.DistanceTo(Ball.Position);

                    for (int c = 0; c < contesters.Count; c++)
                    {
                        var other = contesters[c];
                        if (other.TeamId != player.TeamId)
                        {
                            hasOpponentNearby = true;
                            float oppBallDist = other.Position.DistanceTo(Ball.Position);
                            Vector2D playerToOpp = other.Position - player.Position;
                            float dOpp = playerToOpp.Length();
                            if (oppBallDist <= 2.35f || dOpp <= 2.35f)
                            {
                                hasCloseContestingOpp = true;
                                Vector2D playerToOppDir = (dOpp > 0.01f) ? (playerToOpp / dOpp) : Vector2D.Zero;
                                float behindIncomingDot = (-playerToOppDir).Dot(toIncomingBall);
                                float behindFacingDot = playerToOppDir.Dot(player.Facing);
                                bool oppTrailing = (winnerBallDist + 0.12f <= oppBallDist) || behindIncomingDot > 0.18f || behindFacingDot < -0.22f;
                                if (!oppTrailing)
                                {
                                    isInFrontOfAllOpponents = false;
                                }
                            }
                        }
                    }
                    bool hasFrontControlAdvantage = !hasCloseContestingOpp || isInFrontOfAllOpponents;
                    bool isContestedDuel = hasOpponentNearby || (contesters.Count >= 2);
                    if (isContestedDuel)
                    {
                        if (player.TeamId == 0) Stats.HomeAerialDuelsWon++;
                        else Stats.AwayAerialDuelsWon++;
                    }

                    Team playerTeam = (player.TeamId == 0) ? HomeTeam : AwayTeam;
                    Team duelOppTeam = (player.TeamId == 0) ? AwayTeam : HomeTeam;
                    int attackDir = playerTeam.AttackDirection;
                    Vector2D oppGoal = (attackDir > 0) ? PitchDimensions.AwayGoalCenter : PitchDimensions.HomeGoalCenter;
                    float distToGoalSq = player.Position.DistanceSquaredTo(oppGoal);
                    Vector2D toOppGoal = (oppGoal - player.Position).Normalized();
                    float facingGoal = player.Facing.Dot(toOppGoal);

                    bool inOppPenaltyBox = PitchDimensions.IsInsidePenaltyArea(player.Position, attackDir);
                    bool isAttackingHeader = player.Role != PlayerRole.GK
                        && player.ShotCooldown <= 0f
                        && ((inOppPenaltyBox && facingGoal > 0.08f) || (distToGoalSq < 210.0f && facingGoal > 0.30f));

                    if (isAttackingHeader)
                    {
                        if (_pendingPasser != null && _pendingPasser.TeamId == player.TeamId)
                        {
                            if (player.TeamId == 0) Stats.HomePassesCompleted++;
                            else Stats.AwayPassesCompleted++;
                        }
                        _pendingPasser = null;
                        _pendingReceiver = null;
                        Ball.IntendedReceiver = null;

                        player.ShotCooldown = 2.0f;
                        // Head toward open corner of goal away from opposing GK
                        float cornerY = (duelOppTeam.Goalkeeper != null && duelOppTeam.Goalkeeper.Position.Y > 0.3f) ? -2.4f : 2.4f;
                        float headAccNorm = MathUtils.Clamp(player.Attributes.Heading / 99f, 0.3f, 1f);
                        float aimScatter = ((float)Rng.NextDouble() * 2f - 1f) * (1.0f - headAccNorm) * 1.4f;
                        Vector2D goalAimTarget = new Vector2D(oppGoal.X, MathUtils.Clamp(cornerY + aimScatter, -3.2f, 3.2f));
                        Vector2D headerDir = (goalAimTarget - player.Position).Normalized();
                        float headerPower = 10.5f + headAccNorm * 5.0f;
                        Ball.Height = MathF.Min(Ball.Height, 1.55f);
                        Ball.Kick(headerDir, headerPower, 0.25f, player);
                        _isShotInFlight = true;

                        player.ActionCooldown = 0.8f;
                        player.BallControlCooldown = 1.4f;

                        float xg = MathUtils.Clamp(0.14f * headAccNorm * (inOppPenaltyBox ? 1.25f : 0.85f), 0.06f, 0.28f);
                        if (player.TeamId == 0)
                        {
                            Stats.HomeShots++;
                            Stats.HomeExpectedGoals += xg;
                        }
                        else
                        {
                            Stats.AwayShots++;
                            Stats.AwayExpectedGoals += xg;
                        }

                        Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.ShotOnTarget, player.TeamId,
                            $"HEADER! #{player.Number} {player.Name} ({player.Position.X:F1}m, {player.Position.Y:F1}m) leaps and heads cross towards goal ({goalAimTarget.X:F1}m, {goalAimTarget.Y:F1}m)! (xG: {xg:F2})", player.Position, player));
                        if (Logger.EnableActionLogging)
                        {
                            Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, player, "HEADER_SHOT", goalAimTarget, $"Leaping header from ({player.Position.X:F1}m, {player.Position.Y:F1}m)", xg);
                        }
                        return;
                    }
                    else
                    {
                        // Check if player can cushion/control the aerial ball down to feet or nod to a teammate.
                        // Unpressured / front-position / shielding players let descending mid-height balls drop to chest height instead of heading blindly.
                        Team gkOppTeam = (player.TeamId == 0) ? AwayTeam : HomeTeam;
                        bool aerialStress = false;
                        bool gkCatchesAerial = (player.Role == PlayerRole.GK)
                            && CanGoalkeeperHandleBall(player, Ball, gkOppTeam, out aerialStress)
                            && (Ball.LastTouchTeamId != player.TeamId || aerialStress || Ball.IsDeflectionOrHeader);
                        float maxCushionHeight = gkCatchesAerial ? 2.55f : MathF.Min(1.78f, (player.HeightCm / 100.0f) * 0.96f);
                        bool hasClearAdvantageOrShield = hasFrontControlAdvantage || player.IsShielding || contesters.Count == 1;
                        float waitVerticalThreshold = !hasCloseContestingOpp ? 0.6f : -0.45f;
                        if (!gkCatchesAerial && Ball.Height > maxCushionHeight && Ball.Height <= 2.22f
                            && Ball.VerticalVelocity <= waitVerticalThreshold && hasClearAdvantageOrShield)
                        {
                            // Wait ~0.08-0.14s for descending ball to enter chest-control window when player holds control
                            return;
                        }
                        bool heightAllowsCushion = Ball.Height <= maxCushionHeight;
                        bool canCushion = heightAllowsCushion
                            && (gkCatchesAerial
                                || _consecutiveAerialHeaders >= 1
                                || hasFrontControlAdvantage
                                || contesters.Count == 1
                                || player.IsShielding
                                || (player.Attributes.BallControl >= 55f && (float)Rng.NextDouble() < (player.Attributes.Composure / 105.0f)));

                        if (gkCatchesAerial)
                        {
                            bool closeOppChallenge = false;
                            float contestSq = (Ball.Height >= 1.50f) ? 12.25f : 7.0f;
                            for (int o = 0; o < gkOppTeam.Players.Count; o++)
                            {
                                var opp = gkOppTeam.Players[o];
                                if (opp.IsUnavailable || opp.Role == PlayerRole.GK) continue;
                                if (opp.Position.DistanceSquaredTo(Ball.Position) <= contestSq || opp.Position.DistanceSquaredTo(player.Position) <= contestSq)
                                {
                                    closeOppChallenge = true;
                                    break;
                                }
                            }
                            if (Ball.Height >= 1.15f && (closeOppChallenge || Ball.Height >= 2.20f || (aerialStress && Ball.Velocity.LengthSquared() >= 185.0f)))
                            {
                                ExecuteGoalkeeperPunch(player, Ball.Position, -attackDir, Ball.LastTouchTeamId != -1 && Ball.LastTouchTeamId != player.TeamId, Ball.LastToucher);
                                return;
                            }
                        }

                        if (canCushion)
                        {
                            // Cushion aerial ball down to feet (or GK aerial claim in hands inside own penalty box)

                            Ball.SetOwner(player);
                            Ball.Height = gkCatchesAerial ? 0.95f : 0f;
                            Ball.VerticalVelocity = 0f;
                            _isShotInFlight = false;
                            _consecutiveAerialHeaders = 0;

                            if (gkCatchesAerial)
                            {
                                player.GkHoldingInHands = true;
                                player.GkHandsHoldTimer = 0f;
                                player.GkStance = GoalkeeperStance.Mobile;
                                player.WallModeExitTimer = 0f;
                                player.WallModeDwellTimer = 0f;
                                player.Velocity = Vector2D.Zero;
                            }

                            player.ActionCooldown = 0.35f;
                            player.BallControlCooldown = 0.0f;
                            player.CarrierHoldTime = 0f;
                            player.TouchCooldown = 0.20f;
                            if (_pendingPasser != null && _pendingPasser.TeamId == player.TeamId)
                            {
                                player.LastPasserId = _pendingPasser.Id;
                                player.ChallengeCooldown = MathF.Max(player.ChallengeCooldown, 1.55f);
                                if (player.TeamId == 0) Stats.HomePassesCompleted++;
                                else Stats.AwayPassesCompleted++;
                            }
                            else
                            {
                                player.LastPasserId = -1;
                                player.ChallengeCooldown = 0.50f;
                            }
                            _pendingPasser = null;
                            _pendingReceiver = null;
                            Ball.IntendedReceiver = null;
                            player.DribblePace = (player.IsSprintLatched || Ball.IsThroughBall) ? DribblePaceState.SprintBurst : DribblePaceState.Cruising;
                            player.Facing = new Vector2D(attackDir, 0f);
                            player.DribbleTouchOffset = player.Facing * Ball.PhysicalContactRadius;
                            player.DesiredTouchOffset = player.DribbleTouchOffset;
                            Ball.Position = player.Position + player.DribbleTouchOffset;
                            Ball.Velocity = player.Velocity;

                            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.TackleWon, player.TeamId,
                                $"AERIAL CUSHION! #{player.Number} {player.Name} ({player.Position.X:F1}m, {player.Position.Y:F1}m) controls aerial ball down to feet [contesters: {contesters.Count}]", player.Position, player));
                            if (Logger.EnableActionLogging)
                            {
                                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, player, "AERIAL_TRAP", player.Position, $"Cushioned aerial ball to ground control at ({player.Position.X:F1}m, {player.Position.Y:F1}m)");
                            }
                            return;
                        }
                        else
                        {
                            // Defensive Header Clearance or Directed Teammate Nod
                            Player? openTeammate = null;
                            float bestTmScore = float.NegativeInfinity;
                            float bestTmDist = 0f;
                            var teammates = playerTeam.Players;
                            var opps = duelOppTeam.Players;
                            for (int t = 0; t < teammates.Count; t++)
                            {
                                var tm = teammates[t];
                                if (tm == player || tm.IsUnavailable || tm.Role == PlayerRole.GK) continue;
                                float d = player.Position.DistanceTo(tm.Position);
                                if (d < 3.5f || d > 25.0f) continue;

                                float tmNearestOpp = 999f;
                                float laneNearestOpp = 999f;
                                Vector2D passVec = (tm.Position - player.Position) / d;
                                for (int o = 0; o < opps.Count; o++)
                                {
                                    var opp = opps[o];
                                    if (opp.IsUnavailable) continue;
                                    float dOpp = opp.Position.DistanceTo(tm.Position);
                                    if (dOpp < tmNearestOpp) tmNearestOpp = dOpp;
                                    float dLane = MathUtils.DistancePointToSegment(opp.Position, player.Position, tm.Position, out Vector2D laneCp);
                                    float along = (laneCp - player.Position).Dot(passVec);
                                    // Ignore the co-jumping opponent standing beside the header at origin; check downstream header lane (> 1.8m)
                                    if (along > 1.8f && dLane < laneNearestOpp) laneNearestOpp = dLane;
                                }
                                // Skip tightly marked teammates or blocked header lanes so aerial duels retain possession
                                if (tmNearestOpp < 2.0f || laneNearestOpp < 1.55f) continue;

                                float progressBonus = ((tm.Position.X - player.Position.X) * attackDir) * 0.25f;
                                float facingBonus = ((tm.Position - player.Position) / d).Dot(player.Facing) * 1.8f;
                                float score = MathF.Min(tmNearestOpp, 8.0f) * 1.5f + MathF.Min(laneNearestOpp, 5.0f) * 1.0f + progressBonus + facingBonus;
                                if (score > bestTmScore)
                                {
                                    bestTmScore = score;
                                    openTeammate = tm;
                                    bestTmDist = d;
                                }
                            }

                            Vector2D headerDir;
                            float headerSpeed;
                            float headerLoft;
                            float nodSuccessChance = hasCloseContestingOpp ? (0.88f + (player.Attributes.HeadingAccuracy / 99f) * 0.10f) : 0.99f;

                            if (openTeammate != null && (float)Rng.NextDouble() < nodSuccessChance)
                            {
                                // Directed header pass calibrated to travel reliably onto the open teammate
                                Vector2D leadPos = (bestTmDist >= 6.0f)
                                    ? PitchDimensions.ClampToPitch(openTeammate.Position + openTeammate.Velocity * 0.15f, 1.0f)
                                    : PitchDimensions.ClampToPitch(openTeammate.Position + openTeammate.Velocity * 0.10f, 1.0f);
                                headerDir = (leadPos - player.Position).Normalized();
                                float targetDist = player.Position.DistanceTo(leadPos);
                                headerSpeed = MathUtils.Clamp(6.4f + targetDist * 0.54f, 7.8f, 15.8f);
                                headerLoft = (targetDist > 11.0f) ? 2.1f : -0.45f;
                                if (bestTmDist >= 5.5f)
                                {
                                    Ball.IntendedReceiver = openTeammate;
                                    Ball.TargetPosition = leadPos;
                                    _pendingReceiver = openTeammate;
                                    _pendingPasser = player;
                                    if (player.TeamId == 0) Stats.HomePassesAttempted++;
                                    else Stats.AwayPassesAttempted++;
                                }
                                else
                                {
                                    Ball.IntendedReceiver = null;
                                    _pendingReceiver = openTeammate;
                                    _pendingPasser = player;
                                }
                                openTeammate.BallControlCooldown = 0f;
                            }
                            else
                            {
                                // Smart clearance: choose the ray into open space furthest from opponents and away from own goal
                                Vector2D baseFwd = new Vector2D(attackDir, 0f);
                                Vector2D bestClearDir = new Vector2D(attackDir * 0.88f, (MathF.Abs(player.Position.Y) > 1.5f ? MathF.Sign(player.Position.Y) : 1f) * 0.48f).Normalized();
                                float bestRayScore = float.NegativeInfinity;
                                for (int r = -3; r <= 3; r++)
                                {
                                    Vector2D candDir = baseFwd.Rotate(r * 0.36f); // +-62 deg fan upfield/flanks
                                    Vector2D probe = PitchDimensions.ClampToPitch(player.Position + candDir * 14.0f, 1.5f);
                                    float minOppRay = 999f;
                                    for (int o = 0; o < opps.Count; o++)
                                    {
                                        if (opps[o].IsUnavailable) continue;
                                        float dProbe = opps[o].Position.DistanceTo(probe);
                                        if (dProbe < minOppRay) minOppRay = dProbe;
                                    }
                                    float wideBonus = MathF.Abs(candDir.Y) * 1.4f + (candDir.X * attackDir) * 2.0f;
                                    float rayScore = MathF.Min(minOppRay, 10.0f) + wideBonus;
                                    if (rayScore > bestRayScore)
                                    {
                                        bestRayScore = rayScore;
                                        bestClearDir = candDir;
                                    }
                                }
                                headerDir = bestClearDir;
                                headerSpeed = 11.0f + (player.Attributes.Heading / 99f) * 3.5f;
                                headerLoft = 0.8f;
                                _pendingPasser = null;
                                _pendingReceiver = null;
                                Ball.IntendedReceiver = null;
                            }

                            bool breakVolleyLoop = (_consecutiveAerialHeaders >= 1) && !heightAllowsCushion;
                            if (breakVolleyLoop)
                            {
                                headerSpeed = MathF.Min(headerSpeed, 5.2f);
                                headerLoft = -2.4f;
                            }

                            Ball.Height = MathF.Min(Ball.Height, 1.2f);
                            Ball.Kick(headerDir, headerSpeed, headerLoft, player);
                            Ball.IsDeflectionOrHeader = true;
                            Ball.IsDeliberateFootPass = false;
                            _isShotInFlight = false;
                            _consecutiveAerialHeaders = breakVolleyLoop ? 0 : (_consecutiveAerialHeaders + 1);

                            player.ActionCooldown = 0.30f;
                            player.BallControlCooldown = 0.45f;

                            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.TackleWon, player.TeamId,
                                $"AERIAL HEADER! #{player.Number} {player.Name} ({player.Position.X:F1}m, {player.Position.Y:F1}m) wins header duel [spd: {headerSpeed:F1}m/s, loft: {headerLoft:F2}m/s, contesters: {contesters.Count}, dir: ({headerDir.X:F2}, {headerDir.Y:F2}), consec: {_consecutiveAerialHeaders}]", player.Position, player, openTeammate));
                            if (Logger.EnableActionLogging)
                            {
                                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, player, "HEADER_CLEAR", player.Position, $"Header clearance to ({headerDir.X:F2}, {headerDir.Y:F2}) at {headerSpeed:F1}m/s, loft {headerLoft:F2}m/s");
                            }
                            return;
                        }
                    }
                }
                return;
            }

            // 3. DEFENDER DIRECT SHOT BLOCKING
            if (_isShotInFlight && Ball.Owner == null && Ball.Height < 1.4f)
            {
                int shooterTeamId = Ball.LastTouchTeamId;
                Team shooterTeam = (shooterTeamId == 0) ? HomeTeam : AwayTeam;
                Vector2D targetGoal = (shooterTeam.AttackDirection > 0) ? PitchDimensions.AwayGoalCenter : PitchDimensions.HomeGoalCenter;
                Vector2D prevBallPos = Ball.Position - Ball.Velocity * dt;

                for (int i = 0; i < 22; i++)
                {
                    var def = _allPlayers[i];
                    if (def.IsUnavailable || def.TeamId == shooterTeamId || def.Role == PlayerRole.GK) continue;
                    if (def.BallControlCooldown > 0f) continue;

                    float distToSegment = MathUtils.DistancePointToSegment(def.Position, prevBallPos, Ball.Position, out _);
                    float blockRadius = 0.65f + (def.Attributes.DefensiveAwareness / 99f) * 0.25f;
                    if (def.Attributes.HasPlayStyle(PlayStyle.Block)) blockRadius += 0.20f;

                    // Defender must be positioned and oriented facing the incoming shot to make a deliberate block
                    Vector2D defToBall = (Ball.Position - def.Position).Normalized();
                    bool isFacingShot = def.Facing.Dot(defToBall) > -0.2f;

                    if (isFacingShot && distToSegment <= blockRadius)
                    {
                        // Genuine block execution check based on defender reactions and agility
                        float blockChance = 0.20f + (def.Attributes.DefensiveAwareness / 99f) * 0.18f;
                        if (def.Attributes.HasPlayStyle(PlayStyle.Block)) blockChance += 0.12f;
                        if (Rng.NextDouble() >= blockChance) continue;

                        var shooter = Ball.LastToucher;
                        _isShotInFlight = false;
                        Ball.SetOwner(null);

                        Vector2D blockDeflectDir = new Vector2D(-Ball.Velocity.X * 0.3f, (float)Rng.NextDouble() * 4.0f - 2.0f).Normalized();
                        float deflectSpeed = 4.5f + (float)Rng.NextDouble() * 3.5f;
                        Ball.Kick(blockDeflectDir, deflectSpeed, 0.1f, def);
                        Ball.IsDeflectionOrHeader = true;
                        Ball.IsDeliberateFootPass = false;
                        // Shot block is NOT a deliberate play under IFAB Law 11 â€” keep _pendingOffside active for rebound offside!
                        Ball.IntendedReceiver = null;

                        def.ActionCooldown = 0.40f;
                        def.BallControlCooldown = 0.55f;

                        if (def.TeamId == 0) Stats.HomeShotsBlocked++;
                        else Stats.AwayShotsBlocked++;

                        string shooterStr = (shooter != null) ? $" from #{shooter.Number} {shooter.Name} ({shooter.Position.X:F1}m, {shooter.Position.Y:F1}m)" : "";
                        Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.ShotBlocked, def.TeamId,
                            $"BLOCKED! #{def.Number} {def.Name} ({def.Position.X:F1}m, {def.Position.Y:F1}m) blocks shot{shooterStr}!", def.Position, def, shooter));
                        return;
                    }
                }
            }

            // 4. GROUND BALL CONTESTS & PHYSICAL 50-50 DUELS
            if (Ball.Height > 1.35f) return;

            if (Ball.Owner != null && Ball.Owner.DribblePace == DribblePaceState.SprintBurst && Ball.Owner.ChallengeCooldown <= 0f && !(Ball.Owner.Role == PlayerRole.GK && Ball.Owner.GkHoldingInHands))
            {
                var carrier = Ball.Owner;
                float distToCarrier = Ball.Position.DistanceTo(carrier.Position);
                if (distToCarrier > Ball.PhysicalContactRadius + 0.10f)
                {
                    for (int i = 0; i < 22; i++)
                    {
                        var p = _allPlayers[i];
                        if (p.IsUnavailable || p.TeamId == carrier.TeamId || p.ActionCooldown > 0f) continue;

                        float distToBall = p.Position.DistanceTo(Ball.Position);
                        if (distToBall <= Ball.PhysicalContactRadius)
                        {
                            // Defender intercepts the detached ball cleanly!
                            Ball.SetOwner(p);
                            p.LastPasserId = -1;
                            p.ChallengeCooldown = 1.55f;
                            p.DribblePace = DribblePaceState.Cruising;
                            p.DribbleTouchOffset = p.Facing * Ball.PhysicalContactRadius;
                            p.DesiredTouchOffset = p.DribbleTouchOffset;
                            p.ActionCooldown = 0.20f;
                            carrier.BallControlCooldown = 0.45f;
                            carrier.BodyBalance = MathF.Max(0.20f, carrier.BodyBalance - 0.25f);

                            if (p.TeamId == 0) { Stats.HomeTacklesWon++; Stats.AwayPossessionLosses++; }
                            else { Stats.AwayTacklesWon++; Stats.HomePossessionLosses++; }

                            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.TackleWon, p.TeamId,
                                $"STANDING TACKLE! #{p.Number} {p.Name} dispossesses sprinting #{carrier.Number} {carrier.Name}",
                                p.Position, p, carrier));

                            return;
                        }
                    }
                }
            }

            if (Ball.Owner == null)
            {
                Player? bestGroundWinner = null;
                float highestGroundPower = -1f;
                _groundContestersScratch.Clear();
                var groundContesters = _groundContestersScratch;

                Vector2D ballPrevPos = Ball.Position - Ball.Velocity * dt;

                for (int i = 0; i < 22; i++)
                {
                    var player = _allPlayers[i];
                    if (player.IsUnavailable || player.BallControlCooldown > 0f || player.GkStance == GoalkeeperStance.Prone || player.ProneRecoveryTimer > 0f) continue;
                    Team tmTeam = (player.TeamId == 0) ? HomeTeam : AwayTeam;
                    var teamGk = tmTeam.Goalkeeper;
                    if (player.Role != PlayerRole.GK && teamGk != null && teamGk.IsClaimingBoxBall
                        && PitchDimensions.IsInsidePenaltyArea(Ball.Position, -tmTeam.AttackDirection)
                        && teamGk.Position.DistanceSquaredTo(Ball.Position) <= 81.0f)
                    {
                        continue; // Keeper's ball: teammates yield the aerial challenge inside the box
                    }
                    if (_isShotInFlight && Ball.Velocity.LengthSquared() > 16.0f) continue;
                    if (_isShotInFlight && player.TeamId == Ball.LastTouchTeamId && Ball.Velocity.LengthSquared() > 2.0f) continue;
                    if (_pendingPasser != null && player.Position.DistanceSquaredTo(_pendingPasser.Position) < 2.25f && player.TeamId == _pendingPasser.TeamId) continue;

                    Vector2D prevRel = ballPrevPos - (player.Position - player.Velocity * dt);
                    Vector2D currRel = Ball.Position - player.Position;
                    float distSq = MathUtils.DistanceSquaredPointToSegment(Vector2D.Zero, prevRel, currRel, out _);
                    const float playerPhysicalRadius = 0.425f;
                    float geometricContactRadius = playerPhysicalRadius + Ball.Radius; // 0.535m

                    if (distSq <= geometricContactRadius * geometricContactRadius)
                    {
                        groundContesters.Add(player);

                        float horizDist = MathF.Sqrt(distSq);
                        float proximityScore = 1.0f / (1.0f + horizDist * 3.5f);
                        float physicality = (player.Attributes.Strength * 0.35f) + 
                                            (player.Attributes.StandTackle * 0.25f) + 
                                            (player.Attributes.Balance * 0.20f) + 
                                            (player.Attributes.Reactions * 0.20f);

                        if (player.Attributes.HasPlayStyle(PlayStyle.Bruiser)) physicality += 15f;
                        if (player.Attributes.HasPlayStyle(PlayStyle.PressProven)) physicality += 15f;

                        float totalPower = (proximityScore * 55.0f) + (physicality * 0.45f) + ((float)Rng.NextDouble() * 6.0f - 3.0f);

                        // Intended receiver priority bonus to prevent teammate self-interceptions
                        if (Ball.IntendedReceiver != null)
                        {
                            if (player == Ball.IntendedReceiver)
                            {
                                totalPower += 35.0f;
                            }
                            else if (player.TeamId == Ball.LastTouchTeamId)
                            {
                                totalPower -= 35.0f; // Teammate yields corridor to intended receiver
                            }
                        }

                        if (totalPower > highestGroundPower)
                        {
                            highestGroundPower = totalPower;
                            bestGroundWinner = player;
                        }
                    }
                }

                if (bestGroundWinner != null)
                {
                    var player = bestGroundWinner;

                    if (_pendingOffside != null && _pendingOffside.IsPlayerOffside(player))
                    {
                        HandleOffsideWhistle(player);
                        return;
                    }

                    // High-Speed Ball & Chaotic Duel Deflection Check (AC-5.1, AC-5.2)
                    float incomingBallSpeed = Ball.Velocity.Length();
                    bool isLowSpeed = incomingBallSpeed < 13.5f;

                    int nearbyOpponentsInDuel = 0;
                    for (int c = 0; c < groundContesters.Count; c++)
                    {
                        if (groundContesters[c].TeamId != player.TeamId)
                        {
                            nearbyOpponentsInDuel++;
                        }
                    }
                    bool isChaoticDuel = nearbyOpponentsInDuel >= 2 || (groundContesters.Count >= 3);

                    // Evaluate GK legal hand catch BEFORE SetOwner clears Ball.LastTouchTeamId / deflection flags!
                    Team playerOppTeam = (player.TeamId == 0) ? AwayTeam : HomeTeam;
                    bool gkCanCatchGround = (player.Role == PlayerRole.GK)
                        && CanGoalkeeperHandleBall(player, Ball, playerOppTeam, out bool gkGroundHighStress)
                        && (Ball.LastTouchTeamId != player.TeamId || gkGroundHighStress || Ball.IsDeflectionOrHeader);

                    if ((isLowSpeed && !isChaoticDuel) || gkCanCatchGround)
                    {
                        // Deliberate reception / trap or GK clean claim resets offside (IFAB Law 11)
                        if (player != Ball.LastToucher || Ball.Velocity.LengthSquared() < 4.0f)
                        {
                            _pendingOffside = null;
                        }

                        // Clean Pass Trap Cushioning (Task T-004) or GK Hand Gather
                        Ball.SetOwner(player);
                        _isShotInFlight = false;
                        if (gkCanCatchGround)
                        {
                            player.GkHoldingInHands = true;
                            player.GkHandsHoldTimer = 0f;
                            player.GkStance = GoalkeeperStance.Mobile;
                            player.WallModeExitTimer = 0f;
                            player.WallModeDwellTimer = 0f;
                            Ball.Position = player.Position + player.Facing * 0.35f;
                            Ball.Height = 0.95f;
                            Ball.Velocity = Vector2D.Zero;
                            player.Velocity *= 0.25f;
                        }
                        else
                        {
                            Ball.Position = player.Position + player.Facing * Ball.PhysicalContactRadius;
                            Ball.Velocity = player.Velocity;
                        }
                        player.DribblePace = (player.IsSprintLatched || Ball.IsThroughBall) ? DribblePaceState.SprintBurst : DribblePaceState.Cruising;
                        player.CarrierHoldTime = 0f;
                        player.TouchCooldown = 0.14f;
                        player.ActionCooldown = 0.12f;
                        player.PlannedHoldDuration = 0.25f;
                        player.DribbleTouchOffset = player.Facing * Ball.PhysicalContactRadius;
                        player.DesiredTouchOffset = player.DribbleTouchOffset;

                        // Push losing contesters away physically so they do not stack on top of the trap winner
                        for (int c = 0; c < groundContesters.Count; c++)
                        {
                            var loser = groundContesters[c];
                            if (loser == player) continue;
                            Vector2D pushAway = (loser.Position - player.Position).Normalized();
                            if (pushAway.LengthSquared() < 0.01f) pushAway = (loser.Id < player.Id) ? Vector2D.UnitY : -Vector2D.UnitY;
                            loser.Velocity = pushAway * 2.2f;
                            loser.BodyBalance = MathF.Max(0.25f, loser.BodyBalance - 0.25f);
                            loser.BallControlCooldown = 0.40f;
                        }

                        if (_pendingPasser != null)
                        {
                            ResolvePassMemoryAndBreakout(player, playerOppTeam, isAerialTrap: false);
                        }
                        else
                        {
                            player.LastPasserId = -1;
                        }

                        if (Logger.EnableActionLogging)
                        {
                            Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, player, "CLEAN_PASS_TRAP", player.Position, $"Cleanly cushioned pass at {incomingBallSpeed:F1} m/s");
                        }

                        return;
                    }

                    bool isExpectedTeammatePass = (player == Ball.IntendedReceiver && player.TeamId == Ball.LastTouchTeamId && !isChaoticDuel);
                    bool isHighSpeedArrival = isExpectedTeammatePass ? (incomingBallSpeed >= 22.5f) : (incomingBallSpeed >= 13.5f);
                    if (isHighSpeedArrival || isChaoticDuel)
                    {
                        float controlRating = player.Attributes.BallControl;
                        float composureRating = player.Attributes.Composure;
                        float firstTouchBonus = player.Attributes.HasPlayStyle(PlayStyle.FirstTouch) ? 20f : 0f;
                        float speedThreshold = isExpectedTeammatePass ? 22.5f : 13.5f;
                        float speedPenalty = isHighSpeedArrival ? (incomingBallSpeed - speedThreshold) * 3.5f : 0f;
                        float chaosPenalty = isChaoticDuel ? 18.0f : 0f;

                        float trapChance = MathUtils.Clamp((controlRating * 0.45f + composureRating * 0.35f + firstTouchBonus - speedPenalty - chaosPenalty) / 100f, 0.12f, 0.88f);
                        bool trapSucceeded = Rng.NextDouble() < trapChance;

                        if (!trapSucceeded)
                        {
                            // Body deflection / Ricochet: Ball fails to be cleanly trapped in chaos or high speed!
                            Vector2D incident = (Ball.Velocity.LengthSquared() > 0.1f) ? Ball.Velocity.Normalized() : player.Facing;
                            Vector2D toBall = Ball.Position - player.Position;
                            Vector2D normal = (toBall.LengthSquared() > 0.001f) ? toBall.Normalized() : player.Facing;
                            Vector2D reflect = incident - normal * (2f * incident.Dot(normal));
                            Vector2D scatter = new Vector2D((float)Rng.NextDouble() * 0.6f - 0.3f, (float)Rng.NextDouble() * 0.6f - 0.3f);
                            Vector2D ricochetDir = (reflect + scatter).Normalized();

                            if (isChaoticDuel && incomingBallSpeed < 6.0f && groundContesters.Count >= 2)
                            {
                                Vector2D crowdCentroid = Vector2D.Zero;
                                for (int c = 0; c < groundContesters.Count; c++) crowdCentroid += groundContesters[c].Position;
                                crowdCentroid /= groundContesters.Count;
                                Vector2D escapeDir = (Ball.Position - crowdCentroid).Normalized();
                                if (escapeDir.LengthSquared() > 0.01f)
                                {
                                    ricochetDir = (ricochetDir * 0.35f + escapeDir * 0.65f).Normalized();
                                }
                            }

                            float ricochetSpeed = isChaoticDuel ? MathF.Max(5.5f, incomingBallSpeed * 0.50f) : MathF.Max(4.5f, incomingBallSpeed * 0.45f);
                            Ball.Velocity = ricochetDir * ricochetSpeed;
                            Ball.Height = MathF.Max(0.12f, Ball.Height * 0.5f + (float)Rng.NextDouble() * 0.35f);
                            Ball.LastToucher = player;
                            Ball.LastTouchTeamId = player.TeamId;
                            Ball.IsDeflectionOrHeader = true;
                            Ball.IsDeliberateFootPass = false;
                            Ball.IntendedReceiver = null;
                            Ball.SetOwner(null);
                            _isShotInFlight = false;
                            // Uncontrolled ricochet deflection does NOT reset _pendingOffside under IFAB Law 11!

                            player.BallControlCooldown = 0.35f;
                            player.BodyBalance = MathF.Max(0.30f, player.BodyBalance - 0.25f);

                            for (int c = 0; c < groundContesters.Count; c++)
                            {
                                var loser = groundContesters[c];
                                if (loser == player) continue;
                                if (isChaoticDuel)
                                {
                                    Vector2D pushAway = (loser.Position - Ball.Position).Normalized();
                                    if (pushAway.LengthSquared() < 0.01f) pushAway = (loser.Id < player.Id) ? Vector2D.UnitY : -Vector2D.UnitY;
                                    loser.Velocity = pushAway * 1.8f;
                                }
                                loser.BodyBalance = MathF.Max(0.25f, loser.BodyBalance - 0.20f);
                                loser.BallControlCooldown = 0.35f;
                            }

                            if (Logger.EnableActionLogging)
                            {
                                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, player, "RICOCHET_DEFLECTION", player.Position,
                                    $"Ball ricocheted off body at {incomingBallSpeed:F1} m/s (chaos: {isChaoticDuel})");
                            }

                            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.TackleWon, player.TeamId,
                                $"DEFLECTION! Ball ricochets off #{player.Number} {player.Name} ({player.Position.X:F1}m, {player.Position.Y:F1}m) at {incomingBallSpeed:F1} m/s into loose play!",
                                player.Position, player));

                            return; // Ricochet occurred, player does not get ownership
                        }
                    }

                    // Push losing contesters away physically
                    for (int c = 0; c < groundContesters.Count; c++)
                    {
                        var loser = groundContesters[c];
                        if (loser == player) continue;
                        Vector2D pushAway = (loser.Position - player.Position).Normalized();
                        if (pushAway.LengthSquared() < 0.01f) pushAway = (loser.Id < player.Id) ? Vector2D.UnitY : -Vector2D.UnitY;
                        loser.Velocity = pushAway * 2.2f;
                        loser.BodyBalance = MathF.Max(0.25f, loser.BodyBalance - 0.25f);
                        loser.BallControlCooldown = 0.40f;
                    }

                    // Deliberate controlled reception clears offside under IFAB Law 11
                    if (player != Ball.LastToucher || Ball.Velocity.LengthSquared() < 4.0f)
                    {
                        _pendingOffside = null;
                    }

                    Ball.SetOwner(player);
                    _isShotInFlight = false;
                    if (player.IsSprintLatched) player.DribblePace = DribblePaceState.SprintBurst;

                    int attDir = (player.TeamId == 0) ? HomeTeam.AttackDirection : AwayTeam.AttackDirection;
                    Vector2D targetGoal = (attDir > 0) ? PitchDimensions.AwayGoalCenter : PitchDimensions.HomeGoalCenter;
                    float distToGoal = player.Position.DistanceTo(targetGoal);
                    float composureFactor = ((100f - player.Attributes.Composure) / 99f) * 0.14f;
                    float firstTouchMod = player.Attributes.HasPlayStyle(PlayStyle.FirstTouch) ? 0.08f : 0f;

                    // Check nearest opponent presser distance on reception
                    Team oppTeamForTrap = (player.TeamId == 0) ? AwayTeam : HomeTeam;
                    float minOppDistOnTrap = 999f;
                    for (int o = 0; o < oppTeamForTrap.Players.Count; o++)
                    {
                        float d = player.Position.DistanceTo(oppTeamForTrap.Players[o].Position);
                        if (d < minOppDistOnTrap) minOppDistOnTrap = d;
                    }
                    bool isPressedOnTrap = minOppDistOnTrap < 4.5f;

                    float baseCooldown;
                    float holdBase;

                    if (distToGoal < 16.0f)
                    {
                        // Penalty box danger zone: instant snap reaction for first-time shot or snap finish
                        baseCooldown = isPressedOnTrap ? 0.08f : 0.12f;
                        player.ActionCooldown = MathF.Max(0.06f, baseCooldown + composureFactor * 0.5f - firstTouchMod);
                        holdBase = 0.15f;
                        player.PlannedHoldDuration = holdBase + (float)Rng.NextDouble() * 0.25f;
                    }
                    else if (distToGoal < 26.0f || isPressedOnTrap)
                    {
                        // Final third entry or receiving under press: quick touch and release
                        baseCooldown = isPressedOnTrap ? 0.12f : 0.20f;
                        player.ActionCooldown = MathF.Max(0.08f, baseCooldown + composureFactor * 0.6f - firstTouchMod);
                        holdBase = isPressedOnTrap ? 0.20f : 0.35f;
                        player.PlannedHoldDuration = holdBase + (float)Rng.NextDouble() * 0.45f;
                    }
                    else
                    {
                        // Unpressed midfield and defensive build-up: responsive scan without freezing
                        baseCooldown = 0.28f;
                        player.ActionCooldown = MathF.Max(0.16f, baseCooldown + composureFactor - firstTouchMod);
                        holdBase = (player.Role == PlayerRole.RW || player.Role == PlayerRole.LW || player.Role == PlayerRole.CAM || player.Attributes.HasPlayStyle(PlayStyle.Technical)) ? 0.50f : 0.32f;
                        player.PlannedHoldDuration = holdBase + (float)Rng.NextDouble() * 0.35f;
                    }

                    player.CarrierHoldTime = 0f;
                    player.ChallengeCooldown = 0.35f;
                    player.DribblePace = (player.IsSprintLatched || Ball.IsThroughBall) ? DribblePaceState.SprintBurst : DribblePaceState.Cruising;

                    Vector2D forwardTouchDir = new Vector2D(attDir, (float)Rng.NextDouble() * 0.4f - 0.2f).Normalized();
                    player.TargetPosition = PitchDimensions.ClampToPitch(player.Position + forwardTouchDir * 12.0f, 1.5f);
                    player.Facing = forwardTouchDir;

                    float crumbleThreshold = ((player.Attributes.Composure * 0.40f) + (player.Attributes.PressureResistance * 0.40f) + (player.Attributes.Determination * 0.20f)) / 100f;
                    if (isPressedOnTrap && player.DynamicPressureIndex > crumbleThreshold)
                    {
                        float crumbleSeverity = System.Math.Clamp(player.DynamicPressureIndex - crumbleThreshold, 0f, 1f);
                        float touchDispersion = crumbleSeverity * 0.32f * (1.0f - (player.Attributes.BallControl / 99f));
                        Vector2D lateralAxis = new Vector2D(-forwardTouchDir.Y, forwardTouchDir.X);
                        float lateralSign = ((float)Rng.NextDouble() < 0.5f) ? -1.0f : 1.0f;
                        Vector2D offset = forwardTouchDir * (Ball.PhysicalContactRadius - touchDispersion * 0.5f) + lateralAxis * (touchDispersion * lateralSign);
                        if (offset.Length() > Ball.PhysicalContactRadius)
                        {
                            offset = offset.Normalized() * Ball.PhysicalContactRadius;
                        }
                        player.DribbleTouchOffset = offset;
                        player.DesiredTouchOffset = offset;
                        Ball.Position = player.Position + offset;
                    }
                    else
                    {
                        player.DribbleTouchOffset = forwardTouchDir * Ball.PhysicalContactRadius;
                        player.DesiredTouchOffset = player.DribbleTouchOffset;
                        Ball.Position = player.Position + player.Facing * Ball.PhysicalContactRadius;
                    }
                    Ball.Velocity = player.Velocity;

                    if (_pendingPasser != null)
                    {
                        Team receiverOppTeam = (player.TeamId == 0) ? AwayTeam : HomeTeam;
                        ResolvePassMemoryAndBreakout(player, receiverOppTeam, isAerialTrap: true);
                    }
                    else
                    {
                        player.LastPasserId = -1;
                    }

                    if (Logger.EnableActionLogging)
                    {
                        Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, player, "RECEIVE_BALL", player.Position,
                            $"Player won possession of loose ball");
                    }
                }
            }
            else
            {
                // Tackling against active ball carrier (evaluate closest eligible challengers in order so multi-defender crowds resolve cleanly)
                Player owner = Ball.Owner;
                if (!(owner.Role == PlayerRole.GK && owner.GkHoldingInHands) && owner.ChallengeCooldown <= 0f)
                {
                    const float maxContactReach = Ball.PhysicalContactRadius; // 0.535m
                    const float maxContactReachSq = maxContactReach * maxContactReach;
                    const float bodyCrashReach = Ball.PlayerPhysicalRadius * 2.0f - 0.01f; // 0.84m body collision zone
                    const float bodyCrashReachSq = bodyCrashReach * bodyCrashReach;
                    const float doubleTeamRadiusSq = 1.35f * 1.35f;

                    _challengersScratch.Clear();
                    var challengers = _challengersScratch;
                    int nearbyChallengers = 0;

                    for (int i = 0; i < 22; i++)
                    {
                        var p = _allPlayers[i];
                        if (p.IsUnavailable || p.TeamId == owner.TeamId) continue;

                        float dSqOwner = p.Position.DistanceSquaredTo(owner.Position);
                        if (dSqOwner <= doubleTeamRadiusSq && p.TackleStunDuration <= 0f && p.ProneRecoveryTimer <= 0f)
                        {
                            nearbyChallengers++;
                        }

                        if (p.ActionCooldown > 0f) continue;

                        float dSqBall = p.Position.DistanceSquaredTo(Ball.Position);

                        Vector2D cToP = p.Position - owner.Position;
                        float fDot = (cToP.LengthSquared() > 0.0001f) ? cToP.Normalized().Dot(owner.Facing) : -1.0f;
                        bool isBehind = fDot < -0.35f;

                        Vector2D relVel = p.Velocity - owner.Velocity;
                        float closingSpeed = (cToP.LengthSquared() > 0.0001f) ? -(relVel.Dot(cToP.Normalized())) : 0f;

                        bool wantsToSlide = (p.DefensiveMove == DefensiveMoveState.SlideTackle);

                        // Strict Zero-Forcefield Contact Check:
                        // Ball touch strictly requires <= 0.535m; reckless body collisions inside 0.84m (PlayerRadius*2) trigger Law 12 foul adjudication
                        bool canReachBall = (dSqBall <= maxContactReachSq);
                        bool isLaw12BodyCollision = (dSqOwner <= maxContactReachSq && isBehind)
                            || (dSqOwner <= bodyCrashReachSq && (wantsToSlide || (closingSpeed > 2.2f && isBehind)));

                        if (canReachBall || isLaw12BodyCollision)
                        {
                            challengers.Add((p, dSqBall, wantsToSlide, dSqOwner, closingSpeed));
                        }
                    }

                    if (challengers.Count > 1)
                    {
                        challengers.Sort((a, b) => a.DistSqBall.CompareTo(b.DistSqBall));
                    }

                    for (int cIdx = 0; cIdx < challengers.Count; cIdx++)
                    {
                        var tackler = challengers[cIdx].Player;
                        bool isSlideTackle = challengers[cIdx].IsSlide;
                        float dSqOwner = challengers[cIdx].DistSqOwner;
                        float closingSpeed = challengers[cIdx].ClosingSpeed;

                        // 1. Torso / Body Occlusion Check:
                        Vector2D carrierToTackler = tackler.Position - owner.Position;
                        float forwardDot = (carrierToTackler.LengthSquared() > 0.0001f) ? carrierToTackler.Normalized().Dot(owner.Facing) : -1.0f;
                        bool isBehindCarrier = forwardDot < -0.35f;

                        Vector2D carrierSideAxis = new Vector2D(-owner.Facing.Y, owner.Facing.X);
                        float lateralOffset = MathF.Abs(carrierToTackler.Dot(carrierSideAxis));

                        Vector2D carrierToBall = Ball.Position - owner.Position;
                        float ballForwardDot = carrierToBall.Dot(owner.Facing);

                        bool isTorsoOccluded = isBehindCarrier && (lateralOffset < 0.22f) && (ballForwardDot > 0.08f);
                        bool isSlideCrash = isSlideTackle && isBehindCarrier && (lateralOffset < 0.30f);
                        bool isBodyOccluded = isTorsoOccluded || isSlideCrash;

                        if (isBodyOccluded)
                        {
                            // Defender crashes through carrier's torso without touching ball: 100% whistled FOUL (not a valid ball play)
                            HandleFoulCommitted(tackler, owner, isSlideCrash ? "SLIDE_CRASH" : "TORSO_OCCLUDED_FOUL",
                                isSlide: isSlideCrash, isFromBehind: isBehindCarrier, closingSpeed: closingSpeed, attemptedBall: false);
                            tackler.ActionCooldown = 1.60f;
                            return;
                        }

                        // Strict <= 0.535m physical reach required to touch ball; overlapping carrier body outside ball reach fouls recklessly
                        float distToBall = tackler.Position.DistanceTo(Ball.Position);
                        if (distToBall > Ball.PhysicalContactRadius)
                        {
                            if (dSqOwner <= bodyCrashReachSq)
                            {
                                float foulChance = isSlideTackle ? 0.28f
                                    : (isBehindCarrier && lateralOffset < 0.30f && closingSpeed > 2.2f ? 0.14f
                                    : (closingSpeed > 3.2f ? 0.04f + (tackler.Attributes.Aggression / 99f) * 0.04f : 0f));
                                if (tackler.YellowCards >= 1 && !isSlideTackle) foulChance *= 0.70f;
                                if (foulChance > 0f && Rng.NextDouble() < foulChance)
                                {
                                    bool attemptedBallPlay = isSlideTackle || !isBehindCarrier;
                                    HandleFoulCommitted(tackler, owner, isSlideTackle ? "LATE_SLIDE_FOUL" : "MISTIMED_BODY_CHECK",
                                        isSlide: isSlideTackle, isFromBehind: isBehindCarrier, closingSpeed: closingSpeed, attemptedBall: attemptedBallPlay);
                                    tackler.ActionCooldown = 1.50f;
                                    return;
                                }
                            }
                            owner.Memory.RecordDuelOutcome(tackler.Id, wonDuel: true);
                            tackler.Memory.RecordDuelOutcome(owner.Id, wonDuel: false);
                            tackler.ActionCooldown = 0.20f;
                            tackler.Velocity *= 0.45f;
                            continue;
                        }

                        // Physical Shielding Stability & Dispossession Resistance (AC-2.3), modulated under multi-defender double-team
                        if (owner.IsShielding || owner.DribblePace == DribblePaceState.ShieldingTouch)
                        {
                            float shieldingStability = CalculateShieldingStability(owner);
                            float doubleTeamFactor = (nearbyChallengers >= 2) ? 0.68f : 1.0f;
                            float challengerPower = CalculateChallengerTacklePower(tackler);
                            if ((shieldingStability * doubleTeamFactor) >= challengerPower)
                            {
                                owner.Memory.RecordDuelOutcome(tackler.Id, wonDuel: true);
                                tackler.Memory.RecordDuelOutcome(owner.Id, wonDuel: false);
                                tackler.BodyBalance = MathF.Max(0.30f, tackler.BodyBalance - 0.25f);
                                tackler.ActionCooldown = 0.65f;
                                Vector2D bounceDir = (tackler.Position - owner.Position).Normalized();
                                if (bounceDir.LengthSquared() < 0.01f) bounceDir = -tackler.Facing;
                                tackler.Velocity = bounceDir * 2.4f;
                                continue;
                            }
                        }

                        // Kinetic Inertia & Realistic Tackle Vulnerability (AC-4.3)
                        bool isOwnerSprinting = owner.DribblePace == DribblePaceState.SprintBurst || owner.Velocity.Length() > 6.0f;
                        float inertiaTackleMod = isOwnerSprinting ? (1.0f + (owner.Velocity.Length() / 9.0f) * 0.30f) : 1.0f;

                        // 2. Clean Physical Contact Dispossession (Zero RNG Roll):
                        bool isFrontOrSide = (carrierToTackler.LengthSquared() > 0.0001f) && (carrierToTackler.Normalized().Dot(owner.Facing) > -0.20f);
                        float cautionFactor = (tackler.YellowCards >= 1) ? 0.95f : 1.0f;
                        float effectiveTackle = tackler.Attributes.StandTackle * inertiaTackleMod * cautionFactor;
                        bool canTakeCleanPossession = !isSlideTackle && (effectiveTackle >= 75f) && (tackler.BodyBalance >= 0.70f) && isFrontOrSide;

                        if (canTakeCleanPossession)
                        {
                            owner.Memory.RecordDuelOutcome(tackler.Id, wonDuel: false);
                            tackler.Memory.RecordDuelOutcome(owner.Id, wonDuel: true);
                            // Clean Standing Takeaway
                            Ball.SetOwner(tackler);
                            TriggerTransitionVisualBreakout(tackler.TeamId, tackler.Position);
                            tackler.LastPasserId = -1;
                            Ball.Position = tackler.Position + tackler.Facing * Ball.PhysicalContactRadius;
                            Ball.Velocity = tackler.Velocity;
                            _isShotInFlight = false;

                            tackler.DribblePace = DribblePaceState.Cruising;
                            tackler.DribbleTouchOffset = tackler.Facing * Ball.PhysicalContactRadius;
                            tackler.ActionCooldown = 0.50f;
                            tackler.BallControlCooldown = 0.0f;
                            tackler.ChallengeCooldown = 2.40f;

                            owner.BallControlCooldown = 0.65f;
                            owner.ActionCooldown = 1.10f;
                            owner.ChallengeCooldown = 1.25f;
                            if (owner.Position.DistanceTo(tackler.Position) < 0.90f)
                            {
                                Vector2D awayDir = (owner.Position - tackler.Position).Normalized();
                                if (awayDir.LengthSquared() < 0.01f) awayDir = -tackler.Facing;
                                owner.Velocity = awayDir * 2.0f;
                            }
                            else
                            {
                                owner.Velocity *= 0.35f;
                            }
                            owner.BodyBalance = isOwnerSprinting ? MathF.Max(0.20f, owner.BodyBalance - 0.40f) : MathF.Max(0.20f, owner.BodyBalance - 0.35f);

                            if (tackler.TeamId == 0)
                            {
                                Stats.HomeTacklesWon++;
                                Stats.AwayPossessionLosses++;
                            }
                            else
                            {
                                Stats.AwayTacklesWon++;
                                Stats.HomePossessionLosses++;
                            }

                            Team tacklerTeam = (tackler.TeamId == 0) ? HomeTeam : AwayTeam;
                            Team ownerTeam = (owner.TeamId == 0) ? HomeTeam : AwayTeam;
                            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.TackleWon, tackler.TeamId,
                                $"STANDING TACKLE! {tacklerTeam.Name} #{tackler.Number} {tackler.Name} ({tackler.Position.X:F1}m, {tackler.Position.Y:F1}m) cleanly dispossesses {ownerTeam.Name} #{owner.Number} {owner.Name} ({owner.Position.X:F1}m, {owner.Position.Y:F1}m)",
                                tackler.Position, tackler, owner));

                            if (Logger.EnableActionLogging)
                            {
                                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, tackler, "TACKLE_WON", tackler.Position,
                                    $"Cleanly dispossessed #{owner.Number} ({owner.Position.X:F1}m, {owner.Position.Y:F1}m)");
                            }
                            return;
                        }
                        else
                        {
                            owner.Memory.RecordDuelOutcome(tackler.Id, wonDuel: false);
                            tackler.Memory.RecordDuelOutcome(owner.Id, wonDuel: true);
                            // Ball Poke Dispossession (Slide tackles, contested balance, lower tackle rating)
                            Ball.SetOwner(null);
                            TriggerTransitionVisualBreakout(tackler.TeamId, tackler.Position);
                            _isShotInFlight = false;

                            float tacklerSkill = isSlideTackle ? tackler.Attributes.SlideTackle : tackler.Attributes.StandTackle;
                            float pokeSpeed = 3.5f + (tacklerSkill / 99f) * 2.5f;
                            Vector2D pokeDir = (tackler.Velocity.LengthSquared() > 0.1f) 
                                ? tackler.Velocity.Normalized() 
                                : (tackler.Facing.LengthSquared() > 0.1f ? tackler.Facing : (Ball.Position - tackler.Position).Normalized());
                            Ball.Kick(pokeDir, pokeSpeed, 0.15f, kicker: tackler);

                            tackler.ActionCooldown = isSlideTackle ? 1.35f : 0.85f;
                            if (isSlideTackle)
                            {
                                tackler.BallControlCooldown = 0.70f;
                                tackler.DefensiveMove = DefensiveMoveState.SlideTackle;
                                tackler.DefensiveMoveTimer = 0.55f;
                            }

                            owner.BallControlCooldown = 0.45f;
                            owner.ActionCooldown = 0.90f;
                            owner.ChallengeCooldown = 1.10f;
                            owner.BodyBalance = MathF.Max(0.15f, owner.BodyBalance - 0.35f);
                            if (owner.Position.DistanceTo(tackler.Position) < 0.90f)
                            {
                                Vector2D sepDir = (owner.Position - tackler.Position).Normalized();
                                if (sepDir.LengthSquared() < 0.01f) sepDir = -tackler.Facing;
                                owner.Velocity = sepDir * 1.6f;
                            }

                            if (tackler.TeamId == 0)
                            {
                                Stats.HomeTacklesWon++;
                                Stats.AwayPossessionLosses++;
                            }
                            else
                            {
                                Stats.AwayTacklesWon++;
                                Stats.HomePossessionLosses++;
                            }

                            string tackleTypeStr = isSlideTackle ? "SLIDING TACKLE" : "POKE TACKLE";
                            Team tacklerTeam = (tackler.TeamId == 0) ? HomeTeam : AwayTeam;
                            Team ownerTeam = (owner.TeamId == 0) ? HomeTeam : AwayTeam;
                            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.TackleWon, tackler.TeamId,
                                $"{tackleTypeStr}! {tacklerTeam.Name} #{tackler.Number} {tackler.Name} ({tackler.Position.X:F1}m, {tackler.Position.Y:F1}m) pokes ball away from {ownerTeam.Name} #{owner.Number} {owner.Name} ({owner.Position.X:F1}m, {owner.Position.Y:F1}m)",
                                tackler.Position, tackler, owner));

                            if (Logger.EnableActionLogging)
                            {
                                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, tackler, "TACKLE_POKE", tackler.Position,
                                    $"Poked ball away from #{owner.Number} ({owner.Position.X:F1}m, {owner.Position.Y:F1}m)");
                            }
                            return;
                        }
                    }
                }
            }
        }

        private void ResolvePassMemoryAndBreakout(Player receiver, Team oppTeam, bool isAerialTrap)
        {
            if (_pendingPasser == null) return;

            if (_pendingPasser.TeamId == receiver.TeamId)
            {
                receiver.LastPasserId = _pendingPasser.Id;
                receiver.ChallengeCooldown = MathF.Max(receiver.ChallengeCooldown, isAerialTrap ? 0.40f : 0.38f);
                if (receiver.TeamId == 0) Stats.HomePassesCompleted++;
                else Stats.AwayPassesCompleted++;

                Player? nearestOpp = null;
                float minOppDistSq = 4.5f * 4.5f;
                for (int o = 0; o < oppTeam.Players.Count; o++)
                {
                    var op = oppTeam.Players[o];
                    if (op.IsUnavailable) continue;
                    float dSq = op.Position.DistanceSquaredTo(receiver.Position);
                    if (dSq < minOppDistSq)
                    {
                        minOppDistSq = dSq;
                        nearestOpp = op;
                    }
                }
                if (nearestOpp != null)
                {
                    _pendingPasser.Memory.RecordPassOutcome(nearestOpp.Id, completed: true);
                }

                float passDist = receiver.Position.DistanceTo(_pendingPasser.Position);
                Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.PassCompleted, receiver.TeamId,
                    $"PASS RECEIVED! #{receiver.Number} {receiver.Name} ({receiver.Position.X:F1}m, {receiver.Position.Y:F1}m) controls pass from #{_pendingPasser.Number} {_pendingPasser.Name} ({_pendingPasser.Position.X:F1}m, {_pendingPasser.Position.Y:F1}m) [dist: {passDist:F1}m]",
                    receiver.Position, receiver, _pendingPasser));
            }
            else
            {
                receiver.LastPasserId = -1;
                _pendingPasser.Memory.RecordPassOutcome(receiver.Id, completed: false);
                receiver.Memory.RecordPassOutcome(_pendingPasser.Id, completed: true);
                TriggerTransitionVisualBreakout(receiver.TeamId, receiver.Position);

                if (receiver.Position.DistanceTo(_pendingPasser.Position) > 6.5f)
                {
                    if (receiver.TeamId == 0)
                    {
                        Stats.HomeInterceptions++;
                        Stats.AwayPossessionLosses++;
                    }
                    else
                    {
                        Stats.AwayInterceptions++;
                        Stats.HomePossessionLosses++;
                    }

                    Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.PassIntercepted, receiver.TeamId,
                        $"INTERCEPTION! #{receiver.Number} {receiver.Name} ({receiver.Position.X:F1}m, {receiver.Position.Y:F1}m) cuts out the pass from #{_pendingPasser.Number} {_pendingPasser.Name} ({_pendingPasser.Position.X:F1}m, {_pendingPasser.Position.Y:F1}m)!",
                        receiver.Position, receiver, _pendingPasser));
                }
            }

            _pendingPasser = null;
            _pendingReceiver = null;
            Ball.IntendedReceiver = null;
        }

        private void HandleOutfieldBallDeflections(float dt)
        {
            if (Ball.Owner != null || Ball.Height > 1.85f || Ball.Velocity.LengthSquared() < 16.0f) return;

            float ballSpeed = Ball.Velocity.Length();
            Vector2D ballDir = Ball.Velocity / ballSpeed;
            Vector2D ballPrevPos = Ball.Position - Ball.Velocity * dt;

            for (int i = 0; i < 22; i++)
            {
                var player = _allPlayers[i];
                if (player.IsUnavailable) continue;
                if (player == Ball.LastToucher || player == _pendingPasser || player == Ball.IntendedReceiver || player == _pendingReceiver) continue;
                if (!_isShotInFlight && player.TeamId == Ball.LastTouchTeamId) continue;
                int gkOwnSide = (player.AttackDirection != 0) ? -player.AttackDirection : ((player.TeamId == 0) ? -1 : 1);
                if (player.Role == PlayerRole.GK && Ball.Position.DistanceSquaredTo(new Vector2D(gkOwnSide * PitchDimensions.HalfLength, 0f)) < 256.0f) continue;

                // Continuous Swept Collision against physical player body cylinder
                float distToSegmentSq = MathUtils.DistanceSquaredPointToSegment(player.Position, ballPrevPos, Ball.Position, out Vector2D closestPointOnSegment);
                float bodyRadius = 0.45f;

                if (distToSegmentSq <= bodyRadius * bodyRadius)
                {
                    Vector2D normal = (closestPointOnSegment - player.Position).Normalized();
                    if (normal.LengthSquared() < 0.01f) normal = -ballDir;

                    Vector2D reflected = Vector2D.Reflect(Ball.Velocity, normal);
                    float damping = 0.45f + (float)Rng.NextDouble() * 0.15f;
                    Vector2D scatter = new Vector2D((float)Rng.NextDouble() * 1.6f - 0.8f, (float)Rng.NextDouble() * 1.6f - 0.8f);

                    Ball.Position = closestPointOnSegment;
                    Ball.Velocity = (reflected * damping) + scatter;
                    Ball.Height = MathF.Min(Ball.Height, 0.4f);
                    Ball.VerticalVelocity = MathF.Max(0.5f, Ball.VerticalVelocity * 0.5f);

                    Ball.LastToucher = player;
                    Ball.LastTouchTeamId = player.TeamId;
                    Ball.IsDeflectionOrHeader = true;
                    Ball.IsDeliberateFootPass = false;
                    _pendingPasser = null;
                    _pendingReceiver = null;
                    Ball.IntendedReceiver = null;
                    // Uncontrolled body deflection does NOT reset _pendingOffside under IFAB Law 11!

                    if (_isShotInFlight)
                    {
                        _isShotInFlight = false;
                        if (player.TeamId == 0) Stats.HomeShotsBlocked++;
                        else Stats.AwayShotsBlocked++;

                        Team blockerTeam = (player.TeamId == 0) ? HomeTeam : AwayTeam;
                        Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.ShotBlocked, player.TeamId,
                            $"SHOT BLOCKED! {blockerTeam.Name} #{player.Number} {player.Name} ({player.Position.X:F1}m, {player.Position.Y:F1}m) deflects shot with body block!",
                            player.Position, player));

                        if (Logger.EnableActionLogging)
                        {
                            Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, player, "SHOT_BLOCK", player.Position,
                                $"Body block deflection by #{player.Number} ({player.Position.X:F1}m, {player.Position.Y:F1}m)");
                            Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, player, "RICOCHET_DEFLECTION", player.Position,
                                $"Ball ricocheted off body at {ballSpeed:F1} m/s");
                        }
                    }
                    else
                    {
                        if (Logger.EnableActionLogging)
                        {
                            Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, player, "RICOCHET_DEFLECTION", player.Position,
                                $"Ball ricocheted off body at {ballSpeed:F1} m/s");
                        }
                    }

                    player.BallControlCooldown = 0.35f;
                    player.ActionCooldown = 0.25f;
                    break;
                }
            }
        }

        private void UpdateGoalkeeperStances(float dt)
        {
            for (int t = 0; t < 2; t++)
            {
                Team team = (t == 0) ? HomeTeam : AwayTeam;
                Player? gk = team.Goalkeeper;
                if (gk == null || gk.GkHoldingInHands || gk.GkStance == GoalkeeperStance.Diving || gk.GkStance == GoalkeeperStance.Prone) continue;

                int ownGoalSide = -team.AttackDirection;
                Vector2D myGoalCenter = (ownGoalSide < 0) ? PitchDimensions.HomeGoalCenter : PitchDimensions.AwayGoalCenter;

                float ballDistToGoal = Ball.Position.DistanceTo(myGoalCenter);
                bool isInDefensiveHalf = (ownGoalSide < 0) ? (gk.Position.X < 0) : (gk.Position.X > 0);
                float gkSpeed = gk.Velocity.Length();

                if (isInDefensiveHalf && ballDistToGoal <= 25.0f && gkSpeed < 0.35f)
                {
                    gk.WallModeDwellTimer += dt;
                    if (gk.WallModeDwellTimer >= 0.25f && gk.GkStance == GoalkeeperStance.Mobile)
                    {
                        gk.GkStance = GoalkeeperStance.WallMode;
                    }
                }
                else if (gkSpeed >= 0.35f || ballDistToGoal > 28.0f)
                {
                    if (gk.GkStance == GoalkeeperStance.WallMode)
                    {
                        gk.GkStance = GoalkeeperStance.Mobile;
                        gk.WallModeExitTimer = 0.60f;
                        gk.WallModeDwellTimer = 0f;
                    }
                    else
                    {
                        gk.WallModeDwellTimer = 0f;
                    }
                }
            }
        }

        private void HandleGoalkeeperSaves(float dt)
        {
            if (Ball.Owner != null) return;
            float ballSpeedSq = Ball.Velocity.LengthSquared();
            if (_isShotInFlight && ballSpeedSq < 4.0f) return;

            for (int t = 0; t < 2; t++)
            {
                Team team = (t == 0) ? HomeTeam : AwayTeam;
                Team oppTeam = (t == 0) ? AwayTeam : HomeTeam;
                Player? gk = team.Goalkeeper;
                if (gk == null || gk.IsUnavailable || gk.GkHoldingInHands || gk.FollowThroughDuration > 0f || gk.ActionCooldown > 0f) continue;

                // 1. Prone goalkeeper check: passive body deflection vs chips (AC-3.4)
                if (gk.GkStance == GoalkeeperStance.Prone)
                {
                    if (!_isShotInFlight) continue;
                    float proneDist = gk.Position.DistanceTo(Ball.Position);
                    if (proneDist <= Ball.PhysicalContactRadius)
                    {
                        if (Ball.Height <= 0.35f)
                        {
                            // Elastic deflection off torso (deliberate save/deflection keeps _pendingOffside active)
                            Ball.Velocity = -Ball.Velocity * 0.40f;
                            Ball.SetOwner(null);
                            Ball.IsDeflectionOrHeader = true;
                            Ball.IsDeliberateFootPass = false;
                            Ball.IntendedReceiver = null;
                            _isShotInFlight = false;
                            gk.BallControlCooldown = 1.0f;
                            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.GoalkeeperSave, gk.TeamId,
                                $"DEFLECTED! Ball strikes prone keeper #{gk.Number} {gk.Name} body and rebounds!", gk.Position, gk));
                            return;
                        }
                        // Chipped/aerial shots (Ball.Height > 0.35m) sail cleanly over prone keeper into net
                    }
                    continue; // Grounded GK cannot perform active saves
                }

                int ownGoalSide = -team.AttackDirection;
                Vector2D ownGoal = (ownGoalSide < 0) ? PitchDimensions.HomeGoalCenter : PitchDimensions.AwayGoalCenter;

                // Non-shot path: GK may catch enemy-touched balls or high-stress box balls inside own 18-yard penalty area (IFAB Law 12)
                if (!_isShotInFlight)
                {
                    if (!CanGoalkeeperHandleBall(gk, Ball, oppTeam, out bool nonShotHighStress)) continue;
                    if (Ball.LastTouchTeamId == gk.TeamId && !nonShotHighStress && !Ball.IsDeflectionOrHeader) continue;

                    Vector2D prevPosNonShot = Ball.Position - Ball.Velocity * dt;
                    float distSegSqNonShot = MathUtils.DistanceSquaredPointToSegment(gk.Position, prevPosNonShot, Ball.Position, out Vector2D closestNonShot);
                    float maxReachNonShot = CalculateGoalkeeperMaxJumpReach(gk);
                    if (distSegSqNonShot <= Ball.PhysicalContactRadius * Ball.PhysicalContactRadius && Ball.Height <= maxReachNonShot)
                    {
                        var toucher = Ball.LastToucher;
                        bool wasEnemy = (Ball.LastTouchTeamId != -1 && Ball.LastTouchTeamId != gk.TeamId);

                        // Check nearby opposing challengers to decide between two-handed Claim vs decisive Flank Punch
                        bool closeOppChallenger = false;
                        float punchOppRangeSq = (Ball.Height >= 1.50f) ? 12.25f : 7.0f;
                        for (int o = 0; o < oppTeam.Players.Count; o++)
                        {
                            var opp = oppTeam.Players[o];
                            if (opp.IsUnavailable || opp.Role == PlayerRole.GK) continue;
                            if (opp.Position.DistanceSquaredTo(Ball.Position) <= punchOppRangeSq || opp.Position.DistanceSquaredTo(gk.Position) <= punchOppRangeSq)
                            {
                                closeOppChallenger = true;
                                break;
                            }
                        }
                        bool shouldPunchAerial = Ball.Height >= 1.15f
                            && (closeOppChallenger || Ball.Height >= 2.20f || (nonShotHighStress && Ball.Velocity.LengthSquared() >= 185.0f));

                        _pendingOffside = null;
                        _pendingPasser = null;
                        _pendingReceiver = null;
                        Ball.IntendedReceiver = null;

                        if (shouldPunchAerial)
                        {
                            ExecuteGoalkeeperPunch(gk, closestNonShot, ownGoalSide, wasEnemy, toucher);
                            return;
                        }

                        Ball.Position = closestNonShot;
                        Ball.SetOwner(gk);
                        gk.HasBall = true;
                        gk.GkHoldingInHands = true;
                        gk.GkHandsHoldTimer = 0f;
                        gk.GkStance = GoalkeeperStance.Mobile;
                        gk.WallModeExitTimer = 0f;
                        gk.WallModeDwellTimer = 0f;
                        Ball.Position = gk.Position + gk.Facing * 0.35f;
                        Ball.Height = 0.95f;
                        Ball.Velocity = Vector2D.Zero;
                        gk.Velocity *= 0.25f;

                        if (wasEnemy && toucher != null)
                        {
                            if (gk.TeamId == 0) { Stats.HomeInterceptions++; Stats.AwayPossessionLosses++; }
                            else { Stats.AwayInterceptions++; Stats.HomePossessionLosses++; }
                        }

                        string claimCtx = wasEnemy ? "claims enemy ball cleanly in hands" : "gathers loose box ball under pressure";
                        Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.GoalkeeperSave, gk.TeamId,
                            $"GK CLAIM! #{gk.Number} {gk.Name} ({gk.Position.X:F1}m, {gk.Position.Y:F1}m) {claimCtx}!", gk.Position, gk, toucher));
                        return;
                    }
                    continue;
                }

                bool isShotFlyingTowardsGoal = (Ball.Velocity.X * ownGoalSide > 0.5f);
                if (!isShotFlyingTowardsGoal) continue;

                // Phase B: Swept Circle Hitbox Contact Resolution (<= 0.535m zero-forcefield radius across dt step)
                Vector2D ballPrevPos = Ball.Position - Ball.Velocity * dt;
                float distToSegSq = MathUtils.DistanceSquaredPointToSegment(gk.Position, ballPrevPos, Ball.Position, out Vector2D closestOnSeg);
                float maxJumpReach = CalculateGoalkeeperMaxJumpReach(gk);
                float lateralArmSpan = CalculateGoalkeeperLateralArmSpan(gk);

                if (distToSegSq <= Ball.PhysicalContactRadius * Ball.PhysicalContactRadius && Ball.Height <= maxJumpReach)
                {
                    float contactDist = MathF.Sqrt(distToSegSq);
                    Ball.Position = closestOnSeg;
                    var shooter = Ball.LastToucher;
                    string shooterStr = (shooter != null && shooter != gk) ? $" from #{shooter.Number} {shooter.Name} ({shooter.Position.X:F1}m, {shooter.Position.Y:F1}m)" : "";

                    if (_isShotInFlight)
                    {
                        if (team.TeamId == 0)
                        {
                            Stats.AwayShotsOnTarget++;
                            if (Stats.AwayShots < Stats.AwayShotsOnTarget) Stats.AwayShots = Stats.AwayShotsOnTarget;
                        }
                        else
                        {
                            Stats.HomeShotsOnTarget++;
                            if (Stats.HomeShots < Stats.HomeShotsOnTarget) Stats.HomeShots = Stats.HomeShotsOnTarget;
                        }
                    }

                    float shotSpeed = Ball.Velocity.Length();
                    float lateralReach = MathF.Abs(closestOnSeg.Y - gk.Position.Y);
                    bool isLongShotFlight = (_shotFlightTime >= 0.48f) || (shooter != null && gk.Position.DistanceTo(shooter.Position) >= 16.5f);
                    float maxCatchSpeed = isLongShotFlight ? 26.5f : 19.5f;
                    bool isSlowEnemyBallCatch = (shotSpeed <= 13.5f) && !Ball.IsKnuckleball && (gk.Attributes.GkHandling >= 50f);
                    bool isCleanCatch = isSlowEnemyBallCatch
                        || ((shotSpeed <= maxCatchSpeed)
                            && (lateralReach <= lateralArmSpan * (isLongShotFlight ? 0.98f : 0.88f))
                            && (contactDist <= 0.45f || isLongShotFlight)
                            && (gk.Attributes.GkHandling >= 60f)
                            && (!Ball.IsKnuckleball || isLongShotFlight));

                    if (isCleanCatch)
                    {
                        Ball.SetOwner(gk);
                        gk.HasBall = true;
                        gk.GkHoldingInHands = true;
                        gk.GkHandsHoldTimer = 0f;
                        gk.GkStance = GoalkeeperStance.Mobile;
                        gk.WallModeExitTimer = 0f;
                        gk.WallModeDwellTimer = 0f;
                        Ball.Position = gk.Position + gk.Facing * (Ball.PlayerPhysicalRadius + Ball.Radius);
                        Ball.Velocity = Vector2D.Zero;
                        gk.Velocity = Vector2D.Zero;
                        _isShotInFlight = false;

                        Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.GoalkeeperSave, gk.TeamId,
                            $"SAVE! #{gk.Number} {gk.Name} ({gk.Position.X:F1}m, {gk.Position.Y:F1}m) catches shot{shooterStr} and holds.", gk.Position, gk, shooter));
                        return;
                    }

                    // Breakthrough Check: scorcher off outer rim/fingertips or upper crossbar corner can slip past GK hands
                    Vector2D contactNormal = (closestOnSeg - gk.Position).Normalized();
                    if (contactNormal.LengthSquared() < 0.01f) contactNormal = -Ball.Velocity.Normalized();
                    Vector2D relVel = Ball.Velocity - gk.Velocity;
                    float relImpactSpeed = relVel.Length();
                    float rimRatio = MathUtils.Clamp((contactDist - 0.24f) / (Ball.PhysicalContactRadius - 0.24f), 0f, 1f);
                    float heightEdgeRatio = MathUtils.Clamp((Ball.Height - (maxJumpReach * 0.60f)) / MathF.Max(0.25f, maxJumpReach * 0.40f), 0f, 1f);
                    float powerFactor = MathUtils.Clamp((relImpactSpeed - 18.0f) / 14.0f, 0f, 1f);
                    float aeroTrickery = Ball.IsKnuckleball ? 0.14f : (MathF.Abs(Ball.Spin) > 4.0f ? 0.08f : 0f);
                    float gkCompetence = (gk.Attributes.GkReflexes * 0.45f + gk.Attributes.GkHandling * 0.35f + gk.Attributes.Strength * 0.20f) / 100f;

                    float breakthroughProb = ((rimRatio * 0.16f) + (powerFactor * 0.10f) + (heightEdgeRatio * 0.09f) + aeroTrickery * 0.55f) * (1.12f - gkCompetence * 0.68f);
                    if (isLongShotFlight)
                    {
                        breakthroughProb = 0f; // Long shots lost pace and give GK full hand-set stability inside 0.535m hitbox
                    }
                    if (contactDist < 0.32f || shotSpeed < 24.5f) breakthroughProb = 0f;
                    breakthroughProb = MathUtils.Clamp(breakthroughProb, 0f, 0.22f);

                    if (breakthroughProb > 0.01f && Rng.NextDouble() < breakthroughProb)
                    {
                        // Shot clips goalkeeper fingertips and carries through towards goal with partial deflection
                        Vector2D deflectDir = (Ball.Velocity.Normalized() + contactNormal * 0.18f).Normalized();
                        Ball.Velocity = deflectDir * (shotSpeed * 0.78f);
                        Ball.Position = closestOnSeg + Ball.Velocity.Normalized() * 0.18f;
                        gk.ActionCooldown = 0.25f;
                        gk.EnterProneRecovery();
                        Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.GoalkeeperSave, gk.TeamId,
                            $"FINGERTIP TOUCH! #{gk.Number} {gk.Name} gets a touch{shooterStr}, but the pace carries it past!", gk.Position, gk, shooter));
                        return;
                    }

                    // Pure Physics Hitbox Circle Parry: reflect relative velocity off contact normal + GK dive momentum + ball spin deflection
                    int awayFromGoalDir = -ownGoalSide;
                    Vector2D parriedVel = ComputeGoalkeeperParryVelocity(gk, Ball.Velocity, Ball.Spin3D, contactNormal, closestOnSeg, ownGoalSide);

                    Vector2D sepNormal = (parriedVel.LengthSquared() > 0.01f) ? parriedVel.Normalized() : contactNormal;
                    Ball.Position = gk.Position + sepNormal * (Ball.PhysicalContactRadius + 0.04f);
                    Ball.Velocity = parriedVel;
                    Ball.Height = MathF.Max(0.15f, Ball.Height * 0.85f);
                    Ball.VerticalVelocity = MathF.Max(Ball.VerticalVelocity * 0.35f, Ball.Spin3D.Y * 0.18f);
                    Ball.Spin3D = Ball.Spin3D * 0.45f;
                    Ball.SetOwner(null);
                    Ball.IsDeflectionOrHeader = true;
                    Ball.IsDeliberateFootPass = false;
                    Ball.IntendedReceiver = null;
                    _isShotInFlight = false;
                    // IFAB Law 11: Deliberate GK save/parry does NOT reset _pendingOffside!

                    gk.EnterProneRecovery();

                    Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.GoalkeeperSave, gk.TeamId,
                        $"PARRIED! #{gk.Number} {gk.Name} ({gk.Position.X:F1}m, {gk.Position.Y:F1}m) deflects shot physically off gloves{shooterStr}!", gk.Position, gk, shooter));
                    return;
                }
            }
        }

        public static Vector2D ComputeGoalkeeperParryVelocity(
            Player gk,
            Vector2D ballVelocity,
            Vector3D ballSpin3D,
            Vector2D contactNormal,
            Vector2D closestOnSeg,
            int ownGoalSide)
        {
            float shotSpeed = ballVelocity.Length();
            Vector2D relVel = ballVelocity - gk.Velocity;
            float restitution = 0.40f + ((100f - gk.Attributes.GkHandling) / 99f) * 0.24f;
            Vector2D reflectedRel = Vector2D.Reflect(relVel, contactNormal) * restitution;
            bool isActiveLateralDive = MathF.Abs(gk.Velocity.Y) > 1.8f;
            if (isActiveLateralDive && reflectedRel.Y * gk.Velocity.Y < 0f)
            {
                reflectedRel = new Vector2D(reflectedRel.X, reflectedRel.Y * 0.22f);
            }

            float gkMomentumTransfer = isActiveLateralDive ? 0.95f : 0.60f;
            Vector2D parriedVel = reflectedRel + (gk.Velocity * gkMomentumTransfer);

            int awayFromGoalDir = -ownGoalSide;
            float spinImpulseY = -ballSpin3D.Z * awayFromGoalDir * 0.48f;
            parriedVel = new Vector2D(parriedVel.X, parriedVel.Y + spinImpulseY);

            if (parriedVel.X * awayFromGoalDir < 2.2f)
            {
                float outX = awayFromGoalDir * MathF.Max(2.2f, MathF.Abs(parriedVel.X) * 0.45f);
                float sideSign = isActiveLateralDive
                    ? MathF.Sign(gk.Velocity.Y)
                    : ((MathF.Abs(parriedVel.Y) > 0.25f) ? MathF.Sign(parriedVel.Y) : ((closestOnSeg.Y >= gk.Position.Y) ? 1f : -1f));
                float outY = sideSign * MathF.Max(MathF.Abs(parriedVel.Y), MathF.Max(6.8f, shotSpeed * 0.42f));
                parriedVel = new Vector2D(outX, outY);
            }
            else if (parriedVel.Dot(contactNormal) < 1.2f)
            {
                parriedVel += contactNormal * (1.5f - parriedVel.Dot(contactNormal));
                if (isActiveLateralDive && parriedVel.Y * gk.Velocity.Y < 0f)
                {
                    parriedVel = new Vector2D(parriedVel.X, gk.Velocity.Y * 0.85f + spinImpulseY * 0.5f);
                }
            }
            float maxParrySpeed = MathF.Max(5.5f, shotSpeed * 0.74f);
            if (parriedVel.Length() > maxParrySpeed)
            {
                parriedVel = parriedVel.Normalized() * maxParrySpeed;
            }
            return parriedVel;
        }

        private void ExecuteGoalkeeperPunch(Player gk, Vector2D contactPos, int ownGoalSide, bool wasEnemy, Player? toucher)
        {
            float wideSide = MathF.Abs(gk.Position.Y) > 1.5f
                ? MathF.Sign(gk.Position.Y)
                : (Ball.Position.Y >= 0f ? 1.0f : -1.0f);
            Vector2D punchDir = new Vector2D(-ownGoalSide * 0.84f, wideSide * 0.54f).Normalized();
            float punchSpeed = 16.5f + (gk.Attributes.Strength / 99f) * 5.0f;

            _pendingOffside = null;
            _pendingPasser = null;
            _pendingReceiver = null;
            Ball.IntendedReceiver = null;

            Ball.Position = contactPos + punchDir * 0.15f;
            Ball.Height = MathF.Max(1.40f, Ball.Height);
            Ball.Kick(punchDir, punchSpeed, 5.2f, gk);
            Ball.IsDeflectionOrHeader = true;
            Ball.IsDeliberateFootPass = false;
            _isShotInFlight = false;
            gk.ActionCooldown = 0.45f;
            gk.BallControlCooldown = 0.65f;
            gk.IsClaimingBoxBall = false;
            gk.GkHoldingInHands = false;
            gk.HasBall = false;

            if (wasEnemy && toucher != null)
            {
                if (gk.TeamId == 0) { Stats.HomeInterceptions++; Stats.AwayPossessionLosses++; }
                else { Stats.AwayInterceptions++; Stats.HomePossessionLosses++; }
            }

            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.GoalkeeperSave, gk.TeamId,
                $"GK PUNCH! #{gk.Number} {gk.Name} ({gk.Position.X:F1}m, {gk.Position.Y:F1}m) punches aerial cross clear to the flank!", gk.Position, gk, toucher));
        }
    }
}
