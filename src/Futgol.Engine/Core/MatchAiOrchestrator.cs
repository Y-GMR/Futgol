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
        private void EnforceInTransitReceiverSpeedFloor()
        {
            if (Ball.IntendedReceiver != null && Ball.Owner == null)
            {
                var receiver = Ball.IntendedReceiver;
                Vector2D targetPos = Ball.TargetPosition != Vector2D.Zero ? Ball.TargetPosition : receiver.Position;
                bool oppClosing = false;
                var oppPlayers = (receiver.TeamId == 0) ? AwayTeam.Players : HomeTeam.Players;
                for (int o = 0; o < oppPlayers.Count; o++)
                {
                    if (MathUtils.DistancePointToSegment(oppPlayers[o].Position, Ball.Position, targetPos) <= 6.0f)
                    {
                        oppClosing = true;
                        break;
                    }
                }
                int attDir = (receiver.TeamId == 0) ? HomeTeam.AttackDirection : AwayTeam.AttackDirection;
                bool isLeadStride = (Ball.TargetPosition == Vector2D.Zero && _pendingPasser == null && (receiver.Velocity.X * attDir > 1.5f));
                float sprintFloor = MathF.Max(6.05f, receiver.Attributes.GetMaxSprintSpeed() * 0.92f);
                if ((oppClosing || isLeadStride) && receiver.Velocity.Length() < sprintFloor)
                {
                    if (Ball.LastTouchTeamId == -1 || Ball.LastTouchTeamId == receiver.TeamId)
                    {
                        receiver.State = PlayerState.ChasingBall;
                        receiver.DribblePace = DribblePaceState.SprintBurst;
                    }
                }
            }
            else if (Ball.IntendedReceiver != null && Ball.Owner == Ball.IntendedReceiver && _pendingPasser == null)
            {
                var receiver = Ball.IntendedReceiver;
                float minCarrierSpeed = receiver.Attributes.GetMaxSprintSpeed() * 0.92f;
                if (receiver.Velocity.Length() >= 3.5f && receiver.Velocity.Length() < minCarrierSpeed)
                {
                    receiver.State = PlayerState.ChasingBall;
                    receiver.DribblePace = DribblePaceState.SprintBurst;
                }
            }

            if (State == MatchState.InPlay)
            {
                for (int i = 0; i < 22; i++)
                {
                    var p = _allPlayers[i];
                    if (p.Role == PlayerRole.GK || p.IsUnavailable) continue;

                    if (p.TargetPosition != Vector2D.Zero && !(p.IsSprintLatched && Ball.IsThroughBall && Ball.IntendedReceiver == p))
                    {
                        Vector2D toTgt = p.TargetPosition - p.Position;
                        if (toTgt.LengthSquared() > 16.0f * 16.0f)
                        {
                            p.TargetPosition = p.Position + toTgt.Normalized() * 16.0f;
                        }
                    }

                    if (Ball.Owner == null && Ball.Height <= 1.80f && p.FollowThroughDuration <= 0f && p.StunDuration <= 0f)
                    {
                        float dBall = p.Position.DistanceTo(Ball.Position);
                        if (dBall <= 3.5f && p.Velocity.Length() < 2.40f)
                        {
                            p.State = PlayerState.ChasingBall;
                            p.DribblePace = DribblePaceState.SprintBurst;
                        }
                    }
                }
            }
        }

        private void UpdateOpportunisticPassInterceptions()
        {
            if (Ball.Owner != null) return;
            if (Ball.Height > 2.0f) return;

            // Determine pass attacking team
            int passTeamId = Ball.LastTouchTeamId;
            if (passTeamId < 0 && Ball.IntendedReceiver != null)
            {
                passTeamId = Ball.IntendedReceiver.TeamId;
            }
            if (passTeamId < 0) passTeamId = 0; // fallback to HomeTeam

            Team myTeam = (passTeamId == 1) ? AwayTeam : HomeTeam;
            Team oppTeam = (passTeamId == 1) ? HomeTeam : AwayTeam;

            if (InterceptionSolver.IsSafeToLetBallGoOut(Ball, myTeam, oppTeam))
            {
                return;
            }

            float ballSpeed = Ball.Velocity.Length();
            bool ballMoving = ballSpeed >= 2.0f;
            Vector2D ballDir = ballMoving ? (Ball.Velocity / ballSpeed) : Vector2D.UnitX;

            Player? receiver = Ball.IntendedReceiver;
            float distReceiver = (receiver != null) ? receiver.Position.DistanceTo(Ball.Position) : float.MaxValue;
            float t_receiver = float.MaxValue;
            if (receiver != null)
            {
                t_receiver = (ballMoving && InterceptionSolver.TryFindInterception(receiver, Ball, out _, out float tRecInt, 3.5f))
                    ? tRecInt
                    : (distReceiver / MathF.Max(1.0f, receiver.Attributes.GetMaxSprintSpeed()));
            }

            // Minimum opponent arrival time onto ball / trajectory
            float t_opp = float.MaxValue;
            for (int j = 0; j < oppTeam.Players.Count; j++)
            {
                var opp = oppTeam.Players[j];
                if (ballMoving && InterceptionSolver.TryFindInterception(opp, Ball, out _, out float tOppInt, 3.0f))
                {
                    if (tOppInt < t_opp) t_opp = tOppInt;
                }
                else
                {
                    float dOpp = opp.Position.DistanceTo(Ball.Position);
                    float tOpp = dOpp / MathF.Max(1.0f, opp.Attributes.GetMaxSprintSpeed());
                    if (tOpp < t_opp) t_opp = tOpp;
                }
            }

            bool ballStillReachingReceiver = (receiver != null) && (!ballMoving || (receiver.Position - Ball.Position).Dot(ballDir) >= -1.2f);

            // Steal Prevention on active passes cleanly reaching receiver
            if (receiver != null && ballSpeed >= 4.0f && ballStillReachingReceiver && distReceiver <= 8.0f && (t_receiver <= t_opp + 0.15f || distReceiver <= 5.5f))
            {
                return;
            }

            Player? bestCandidate = null;
            float minCandidateTime = float.MaxValue;

            for (int i = 0; i < myTeam.Players.Count; i++)
            {
                var p = myTeam.Players[i];
                if (p == receiver || p == _pendingPasser || p == Ball.LastToucher || p.IsUnavailable || p.BallControlCooldown > 0.05f || p.Role == PlayerRole.GK) continue;

                float distInt = p.Position.DistanceTo(Ball.Position);
                // Do not let a distant downstream teammate steal an active pass while the intended receiver is closer and still meeting the ball
                if (receiver != null && ballStillReachingReceiver && distInt > distReceiver - 1.0f) continue;

                float tIntTraj = 0f;
                bool canInterceptMoving = ballMoving && InterceptionSolver.TryFindInterception(p, Ball, out _, out tIntTraj, 2.8f);
                float t_int = canInterceptMoving ? tIntTraj : (distInt / MathF.Max(1.0f, p.Attributes.GetMaxSprintSpeed()));

                // Only allow trajectory steal from intended receiver if candidate is actually forward/on-path of the pass
                bool onBallPath = !ballMoving || (distInt > 0.2f && ((p.Position - Ball.Position) / distInt).Dot(ballDir) > 0.45f);

                bool conditionA = (receiver != null) && (t_opp < t_receiver) && (!ballMoving || canInterceptMoving) && (t_int < t_opp - 0.15f);
                bool conditionB = (ballSpeed < 4.0f) && (distInt < 5.5f) && (receiver == null || distReceiver > 9.5f);
                bool conditionC = (receiver != null) && onBallPath && canInterceptMoving && (t_int < t_receiver - 0.65f) && distInt > 2.5f;

                if (conditionA || conditionB || conditionC)
                {
                    if (t_int < minCandidateTime)
                    {
                        minCandidateTime = t_int;
                        bestCandidate = p;
                    }
                }
            }

            if (bestCandidate != null)
            {
                Player? oldReceiver = Ball.IntendedReceiver;
                Ball.IntendedReceiver = bestCandidate;

                if (oldReceiver != null && oldReceiver != bestCandidate)
                {
                    oldReceiver.IsSprintLatched = false;
                    oldReceiver.SprintLatchTarget = Vector2D.Zero;
                    oldReceiver.State = PlayerState.MovingToPosition;
                }

                bestCandidate.State = PlayerState.ChasingBall;
                bestCandidate.DribblePace = DribblePaceState.SprintBurst;
                bestCandidate.IsMicroShuffling = false;
                bestCandidate.TargetPosition = Ball.Position;
            }
        }

        private void UpdateTeamMindAI(Team team, Team oppTeam, int playerOffset, float dt)
        {
            var players = team.Players;
            int count = players.Count;
            bool shouldRecordMind = MindTelemetry.EnableMindLogging && (CurrentTick % 50 == 0);

            int gkIdx = -1;
            for (int p = 0; p < count; p++)
            {
                if (players[p].Role == PlayerRole.GK)
                {
                    players[p].IsClaimingBoxBall = false;
                    if (!players[p].IsUnavailable) gkIdx = p;
                }
            }

            for (int pass = 0; pass < count; pass++)
            {
                int i = (gkIdx >= 0) ? (pass == 0 ? gkIdx : (pass <= gkIdx ? pass - 1 : pass)) : pass;
                var player = players[i];
                if (player.IsUnavailable) continue;
                var mind = _playerMinds[playerOffset + i];
                mind.EnableVerboseStrings = shouldRecordMind;

                if (player.HasBall && Ball.Owner != player)
                {
                    player.HasBall = false;
                    player.IsShielding = false;
                    if (!player.IsSprintLatched && Ball.IntendedReceiver != player)
                    {
                        player.DribblePace = DribblePaceState.None;
                    }
                }

                // Clear stale off-ball sprint/chase flags unless locked as active pass/through-ball receiver;
                // TacticalMindEngine re-applies SprintBurst / ChasingBall on ticks that genuinely demand sprinting.
                if (!player.HasBall && !player.IsSprintLatched && Ball.IntendedReceiver != player)
                {
                    player.DribblePace = DribblePaceState.None;
                    if (Ball.Owner != null && player.State == PlayerState.ChasingBall)
                    {
                        player.State = PlayerState.MovingToPosition;
                    }
                }

                Vector2D desiredPos;
                bool gkClaimingBoxBall = false;
                if (player.Role == PlayerRole.GK && player.GkController != null)
                {
                    int gkOwnSide = -team.AttackDirection;
                    bool isSweeperOrBold = player.Attributes.GkArchetype == GoalkeeperArchetype.SweeperKeeper
                        || player.Attributes.HasPlayStyle(PlayStyle.RushOut)
                        || player.Attributes.Bravery >= 76f;
                    float maxGkChaseFromGoal = isSweeperOrBold ? 34.0f : 28.0f;
                    Vector2D gkOwnGoal = (gkOwnSide < 0) ? PitchDimensions.HomeGoalCenter : PitchDimensions.AwayGoalCenter;
                    bool ballInOwnBox = PitchDimensions.IsInsidePenaltyArea(Ball.Position, gkOwnSide);
                    float distGkToBall = player.Position.DistanceTo(Ball.Position);
                    float distBallToGoal = Ball.Position.DistanceTo(gkOwnGoal);
                    bool canClaimEnemyOrStress = (ballInOwnBox || distBallToGoal <= maxGkChaseFromGoal)
                        && distGkToBall <= 22.0f
                        && (Ball.LastTouchTeamId != player.TeamId || Ball.IsDeflectionOrHeader || !Ball.IsDeliberateFootPass)
                        && Ball.Velocity.LengthSquared() < 400.0f;
                    bool ballHeadingTowardGoalMouth = (Ball.Velocity.X * gkOwnSide > 1.8f) && MathF.Abs(Ball.Position.Y) <= 12.0f && distBallToGoal < 26.0f;
                    bool isAirborneOrLoftedCross = Ball.Height > 1.35f || MathF.Abs(Ball.VerticalVelocity) > 1.6f || !Ball.IsDeliberateFootPass;
                    bool safeBallGoingOutGk = !ballHeadingTowardGoalMouth && InterceptionSolver.IsSafeToLetBallGoOut(Ball, team, oppTeam);
                    bool gkBeatsBoxAttacker = true;
                    bool directLineShotSweep = false;
                    Vector2D gkClaimTarget = Ball.Position + Ball.Velocity * 0.16f;
                    if (Ball.Owner == null && (canClaimEnemyOrStress || ballHeadingTowardGoalMouth || distGkToBall <= 5.0f))
                    {
                        float gkMoveTime;
                        float ballAtClaimTime = 0f;
                        if (Ball.Velocity.LengthSquared() > 1.0f && isAirborneOrLoftedCross
                            && InterceptionSolver.TryFindGkAerialClaimPoint(player, Ball, out Vector2D aerialClaimSpot, out float ballAtSpotT, out float gkMoveEta, CalculateGoalkeeperMaxJumpReach(player), 3.2f))
                        {
                            gkClaimTarget = aerialClaimSpot;
                            ballAtClaimTime = ballAtSpotT;
                            gkMoveTime = gkMoveEta;
                        }
                        else if (Ball.Velocity.LengthSquared() > 1.0f && InterceptionSolver.TryFindInterception(player, Ball, out Vector2D gkIntPos, out float gkIntT, 2.8f))
                        {
                            gkClaimTarget = gkIntPos;
                            ballAtClaimTime = gkIntT;
                            gkMoveTime = gkIntT;
                        }
                        else if (Ball.Velocity.LengthSquared() > 1.0f && InterceptionSolver.TryPredictAerialLanding(Ball, out Vector2D landPos, out float landT, out _, CalculateGoalkeeperMaxJumpReach(player), 3.2f))
                        {
                            gkClaimTarget = landPos;
                            ballAtClaimTime = landT;
                            float dLand = player.Position.DistanceTo(landPos);
                            gkMoveTime = 0.08f + PlayerAttributes.ComputeMorinArrivalTime(
                                (dLand > 0.05f ? player.Velocity.Dot((landPos - player.Position) / dLand) : 0f),
                                player.Attributes.GetMaxSprintSpeed(),
                                player.Attributes.GetMaxAcceleration(),
                                player.Attributes.GetMaxDeceleration(),
                                MathF.Max(0f, dLand - Ball.PhysicalContactRadius));
                        }
                        else
                        {
                            gkClaimTarget = Ball.Position + Ball.Velocity * 0.14f;
                            gkMoveTime = distGkToBall / MathF.Max(4.5f, player.Attributes.GetMaxSprintSpeed());
                            ballAtClaimTime = gkMoveTime;
                        }

                        float minOppDistAtClaim = 999f;
                        if (distGkToBall > 1.8f)
                        {
                            Vector2D checkPoint = gkClaimTarget;
                            for (int o = 0; o < oppTeam.Players.Count; o++)
                            {
                                var opp = oppTeam.Players[o];
                                if (opp.IsUnavailable || opp.Role == PlayerRole.GK) continue;
                                float dOpp = opp.Position.DistanceTo(checkPoint);
                                if (dOpp < minOppDistAtClaim) minOppDistAtClaim = dOpp;
                                if (dOpp > 20.0f) continue;
                                float oppEta = 0.10f + PlayerAttributes.ComputeMorinArrivalTime(
                                    (dOpp > 0.05f ? opp.Velocity.Dot((checkPoint - opp.Position) / dOpp) : 0f),
                                    opp.Attributes.GetMaxSprintSpeed(),
                                    opp.Attributes.GetMaxAcceleration(),
                                    opp.Attributes.GetMaxDeceleration(),
                                    MathF.Max(0f, dOpp - Ball.PhysicalContactRadius));
                                float gkHandsAdvantage = isAirborneOrLoftedCross ? 0.16f : 0f;
                                bool oppArrivesClearlyEarlier = oppEta + 0.10f < gkMoveTime && (Ball.IntendedReceiver == opp || oppEta <= ballAtClaimTime + 0.45f);
                                bool gkLateToLanding = gkMoveTime > ballAtClaimTime + 0.08f && oppEta <= gkMoveTime + 0.18f - gkHandsAdvantage;
                                if (oppArrivesClearlyEarlier || gkLateToLanding)
                                {
                                    gkBeatsBoxAttacker = false;
                                }
                            }
                        }
                        directLineShotSweep = ballHeadingTowardGoalMouth
                            && MathF.Abs(gkClaimTarget.Y) <= PitchDimensions.GoalHalfWidth + 0.6f
                            && MathF.Abs(gkClaimTarget.X) >= PitchDimensions.HalfLength - 4.2f
                            && minOppDistAtClaim > 2.2f;
                    }
                    bool gkCanChaseLoose = Ball.Owner == null
                        && !safeBallGoingOutGk
                        && (gkBeatsBoxAttacker || directLineShotSweep)
                        && !_isShotInFlight
                        && player.GkStance != GoalkeeperStance.Diving
                        && player.GkStance != GoalkeeperStance.Prone
                        && (distGkToBall <= 4.5f || canClaimEnemyOrStress || directLineShotSweep);
                    if (gkCanChaseLoose)
                    {
                        gkClaimingBoxBall = true;
                        player.IsClaimingBoxBall = ballInOwnBox || distBallToGoal <= 20.5f || distGkToBall <= 6.5f;
                        desiredPos = PitchDimensions.ClampToPitch(gkClaimTarget, 1.0f);
                        player.State = PlayerState.ChasingBall;
                        player.DribblePace = DribblePaceState.SprintBurst;
                        player.IsMicroShuffling = false;
                        mind.AddOption("Sweep & Clear Loose Ball", 0.99f,
                            ballInOwnBox ? "Charging loose box ball to claim or clear" : "Rushing outside box to sweep and clear danger",
                            true, 0.15f, TacticalIntentFlags.GkRushOrSweep | TacticalIntentFlags.UrgentSprint);
                    }
                    else
                    {
                        player.IsClaimingBoxBall = false;
                        desiredPos = player.GkController.DecidePosition(player, team, oppTeam, Ball, Rng, mind);
                    }
                }
                else
                {
                    desiredPos = TacticalMindEngine.EvaluateTacticalMind(player, team, oppTeam, Ball, Rng, mind);
                }

                if (!player.HasBall)
                {
                    bool teamGkClaimed = player.Role != PlayerRole.GK
                        && Ball.Owner == null
                        && team.Goalkeeper != null
                        && team.Goalkeeper.IsClaimingBoxBall
                        && PitchDimensions.IsInsidePenaltyArea(Ball.Position, -team.AttackDirection);

                    if (teamGkClaimed)
                    {
                        player.ReleaseSprintLatch();
                        if (Ball.IntendedReceiver == player) Ball.IntendedReceiver = null;
                        player.TargetPosition = desiredPos;
                        if (player.State == PlayerState.ChasingBall) player.State = PlayerState.MovingToPosition;
                    }
                    else if (player.IsSprintLatched && Ball.IsThroughBall && Ball.IntendedReceiver == player)
                    {
                        player.TargetPosition = player.SprintLatchTarget;
                        Vector2D lookPos = (desiredPos != Vector2D.Zero && Ball.Velocity.LengthSquared() > 0.25f)
                            ? desiredPos
                            : player.SprintLatchTarget;
                        player.DesiredFacing = (lookPos - player.Position).Normalized();
                    }
                    else
                    {
                        player.TargetPosition = desiredPos;
                    }
                    player.LastDecisionLog = !string.IsNullOrEmpty(mind.ThoughtMonologue)
                        ? mind.ThoughtMonologue
                        : (!string.IsNullOrEmpty(mind.PrimaryObjective) ? mind.PrimaryObjective : $"[{team.Tactics.Style}] Active Shape");
                }
                player.LastActionScore = mind.DecisionConfidence;

                if (shouldRecordMind)
                {
                    MindTelemetry.RecordMind(CurrentTick, Clock.ElapsedSeconds, player, mind);
                }

                Vector2D steeringForce = Vector2D.Zero;

                if (player.HasBall)
                {
                    if (Ball.Owner != player)
                    {
                        player.HasBall = false;
                        continue;
                    }

                    player.CarrierHoldTime += dt;

                    // Update Dynamic Pressure Index and Psychological State (T-002)
                    float dpi = CalculatePressureIndex(player, team, oppTeam);
                    player.DynamicPressureIndex = dpi;
                    float crumbleThreshold = ((player.Attributes.Composure * 0.40f) + (player.Attributes.PressureResistance * 0.40f) + (player.Attributes.Determination * 0.20f)) / 100f;

                    bool isClutch = (Clock.ElapsedSeconds >= 4500f) && System.Math.Abs(Stats.HomeGoals - Stats.AwayGoals) <= 1;
                    if (isClutch)
                    {
                        if (player.Attributes.BigMatchTemperament >= 80f)
                        {
                            player.EffectiveComposure = MathF.Min(99f, player.Attributes.Composure + (player.Attributes.BigMatchTemperament - 75f) * 0.35f);
                        }
                        else if (player.Attributes.BigMatchTemperament < 55f)
                        {
                            crumbleThreshold *= 0.82f;
                        }
                    }
                    else
                    {
                        player.EffectiveComposure = player.Attributes.Composure;
                    }

                    var ms = player.MentalityState;
                    ms.DynamicPressureIndex = dpi;
                    if (dpi > crumbleThreshold)
                    {
                        ms.IsCrumbling = true;
                        ms.CrumbleSeverity = System.Math.Clamp(dpi - crumbleThreshold, 0f, 1f);
                        player.PlannedHoldDuration *= MathF.Max(0.20f, 1.0f - ms.CrumbleSeverity * 0.75f);
                    }
                    else
                    {
                        ms.IsCrumbling = false;
                        ms.CrumbleSeverity = 0f;
                    }
                    player.MentalityState = ms;

                    // Emergency Press Reaction: If an opposing presser closes within 3.2m (or sprints into tackle range),
                    // immediately unlock ActionCooldown so the carrier reacts instead of freezing mid-dribble!
                    if (player.ActionCooldown > 0.08f && player.FollowThroughDuration <= 0f && player.DribblePace != DribblePaceState.BurstCut)
                    {
                        var oppsCheck = oppTeam.Players;
                        for (int o = 0; o < oppsCheck.Count; o++)
                        {
                            float dSq = player.Position.DistanceSquaredTo(oppsCheck[o].Position);
                            if (dSq < 1.44f) // 1.2m tackle engagement zone
                            {
                                player.ActionCooldown = MathF.Min(player.ActionCooldown, 0.06f);
                                break;
                            }
                        }
                    }

                    if (player.ActionCooldown <= 0f)
                    {
                        // Check Panic Clearance in defensive third under swarm (T-003)
                        float attDir = (player.TeamId == 0) ? HomeTeam.AttackDirection : AwayTeam.AttackDirection;
                        if (player.Position.X * attDir < -22.0f && dpi > crumbleThreshold + 0.15f)
                        {
                            int oppsWithin35 = 0;
                            float minOppDist = 999f;
                            for (int o = 0; o < oppTeam.Players.Count; o++)
                            {
                                float d = player.Position.DistanceTo(oppTeam.Players[o].Position);
                                if (d < minOppDist) minOppDist = d;
                                if (d <= 3.5f) oppsWithin35++;
                            }

                            if (oppsWithin35 >= 2 || minOppDist <= 1.4f)
                            {
                                IsPanicClearanceActive = true;
                                ExecutePanicClearance(player, team, Ball, Rng);
                                continue;
                            }
                        }
                        IsPanicClearanceActive = false;

                        float originalHoldTime = player.CarrierHoldTime;
                        if (player.Velocity.LengthSquared() > 0.5f && player.CarrierHoldTime < 1.0f && player.Position.LengthSquared() < 12.0f)
                        {
                            // A player in active forward locomotion (> 0.5 m/s) is in dynamic play, not performing a stationary kickoff distribution
                            player.CarrierHoldTime = 1.05f;
                        }
                        var decision = UtilityAI.DecideBallCarrierAction(player, team, oppTeam, Ball, Rng);
                        player.CarrierHoldTime = originalHoldTime;
                        player.LastDecisionLog = !string.IsNullOrEmpty(decision.Reasoning)
                            ? decision.Reasoning
                            : $"{decision.Action} [{team.Tactics.Style}]";

                        bool isKickAction = decision.Action == ActionType.Shoot
                            || decision.Action == ActionType.Cross
                            || decision.Action == ActionType.ThroughBall
                            || decision.Action == ActionType.Pass
                            || decision.Action == ActionType.Clear;
                        bool abortedKickToPivot = false;

                        if (isKickAction)
                        {
                            Vector2D idealKickDelta = decision.TargetPosition - player.Position;
                            if (idealKickDelta.LengthSquared() > 0.04f)
                            {
                                Vector2D idealKickDir = idealKickDelta.Normalized();
                                if (IsOutsideKickCone(player, idealKickDir, decision.Action, decision.Power, out float kickAngleRad))
                                {
                                    float closestOppDist = 99f;
                                    for (int o = 0; o < oppTeam.Players.Count; o++)
                                    {
                                        if (oppTeam.Players[o].IsUnavailable) continue;
                                        float d = oppTeam.Players[o].Position.DistanceTo(player.Position);
                                        if (d < closestOppDist) closestOppDist = d;
                                    }

                                    bool isKickoffTap = player.Position.LengthSquared() < 1.5f
                                        && (Stats.HomePassesAttempted + Stats.AwayPassesAttempted == 0);

                                    bool isActivelyMoving = player.Velocity.LengthSquared() >= 2.25f; // >= 1.5 m/s in stride
                                    float movingKickLimit = (decision.Action == ActionType.Shoot) ? 1.65f : 2.12f; // ~95 deg moving snap-shot, ~121 deg pass/cross in stride
                                    bool needsPivot = isActivelyMoving
                                        ? (kickAngleRad > movingKickLimit && closestOppDist >= 1.50f && !isKickoffTap)
                                        : (closestOppDist >= 1.15f && !isKickoffTap);

                                    if (needsPivot)
                                    {
                                        player.DesiredFacing = idealKickDir;
                                        player.TargetPosition = player.Position + idealKickDir * (isActivelyMoving ? 3.0f : 1.5f);
                                        player.IsShielding = false;
                                        player.DesiredTouchOffset = idealKickDir * Ball.PhysicalContactRadius;
                                        player.ActionCooldown = 0f;
                                        player.LastDecisionLog = isActivelyMoving
                                            ? "Opening hips in stride toward reverse kick angle"
                                            : "Pivoting body into forward kick cone";
                                        if (isActivelyMoving)
                                        {
                                            // Turn in stride rather than slamming brakes to a dead stop
                                            player.DribblePace = DribblePaceState.Cruising;
                                            steeringForce += Steering.Seek(player, player.Position + idealKickDir * 3.0f, player.Attributes.GetMaxSprintSpeed() * 0.65f) * 2.5f;
                                        }
                                        else
                                        {
                                            player.DribblePace = DribblePaceState.ShieldingTouch;
                                            steeringForce += -player.Velocity * 1.5f;
                                        }
                                        abortedKickToPivot = true;
                                    }
                                    else
                                    {
                                        // Execute kick in stride (or under-pressure emergency swing) with natural hip orientation & angle scaling
                                        player.DesiredFacing = idealKickDir;
                                        float angleExcess = MathF.Max(0f, kickAngleRad - 0.90f);
                                        float minPowerFloor = isActivelyMoving ? 0.74f : 0.58f;
                                        float powerScale = MathUtils.Clamp(1.0f - angleExcess * (isActivelyMoving ? 0.22f : 0.35f), minPowerFloor, 0.96f);
                                        decision.Power *= powerScale;
                                    }
                                }
                            }
                        }

                        if (!abortedKickToPivot)
                        {
                            switch (decision.Action)
                            {
                                case ActionType.Shoot:
                                    ExecuteShot(player, decision, oppTeam);
                                    break;
                                case ActionType.Cross:
                                    ExecuteCross(player, decision, oppTeam);
                                    break;
                                case ActionType.ThroughBall:
                                case ActionType.Pass:
                                    ExecutePass(player, decision, oppTeam);
                                    break;
                                case ActionType.Clear:
                                    ExecuteClear(player, decision, oppTeam);
                                    break;
                                case ActionType.Dribble:
                                player.State = PlayerState.Dribbling;
                                player.TargetPosition = decision.TargetPosition;

                                // Detect sharp direction change / 180-degree reversal: brake sharply & orbit ball instead of wide car-arc turning
                                Vector2D toDribbleTarget = player.TargetPosition - player.Position;
                                Vector2D intendedCarryDir = (toDribbleTarget.LengthSquared() > 0.04f) ? toDribbleTarget.Normalized() : player.Facing;
                                float carrySpeedNow = player.Velocity.Length();
                                if (carrySpeedNow > 2.2f && intendedCarryDir.Dot(player.Velocity / carrySpeedNow) < 0.25f)
                                {
                                    player.IsShielding = false;
                                    player.DribblePace = DribblePaceState.CuttingTakeOn;
                                    player.DesiredFacing = intendedCarryDir;
                                    player.DesiredTouchOffset = intendedCarryDir * Ball.PhysicalContactRadius;
                                    steeringForce += -(player.Velocity / carrySpeedNow) * 18.0f + intendedCarryDir * 5.0f;
                                    player.ActionCooldown = 0.06f;
                                    break;
                                }

                                // Find closest opposing defenders in front and across all angles
                                float minOppDistAhead = 999f;
                                Vector2D? closestOppPosAhead = null;
                                float minOppDistAny = 999f;
                                Player? closestOppAny = null;
                                var opps = oppTeam.Players;
                                for (int o = 0; o < opps.Count; o++)
                                {
                                    var opp = opps[o];
                                    float d = player.Position.DistanceTo(opp.Position);
                                    if (d < minOppDistAny)
                                    {
                                        minOppDistAny = d;
                                        closestOppAny = opp;
                                    }
                                    Vector2D toOpp = (opp.Position - player.Position).Normalized();
                                    if (toOpp.Dot(player.Facing) > 0.25f && d < minOppDistAhead)
                                    {
                                        minOppDistAhead = d;
                                        closestOppPosAhead = opp.Position;
                                    }
                                }

                                float maxSpeed = player.Attributes.GetMaxSprintSpeed();
                                float targetSpeed;

                                float currentCarrierSpeed = player.Velocity.Length();
                                bool isSprintingFast = currentCarrierSpeed > 5.8f || player.IsSprinting;
                                bool hasSettled = player.CarrierHoldTime > 0.35f;

                                // Conditional Dribble Move Sets & Pace Modulation Under Match Pressure
                                if (!player.IsBurstExhausted
                                    && player.BurstStamina > (player.DribblePace == DribblePaceState.SprintBurst ? 0.1f : 15.0f)
                                    && minOppDistAhead > 7.0f
                                    && ((isSprintingFast && hasSettled) || Ball.IsThroughBall || player.DribblePace == DribblePaceState.SprintBurst))
                                {
                                    player.IsShielding = false;
                                    player.DribblePace = DribblePaceState.SprintBurst;
                                    targetSpeed = player.GetEffectiveMaxSpeed();
                                    Vector2D fwd = (player.Velocity.LengthSquared() > 0.1f) ? player.Velocity.Normalized() : player.Facing;
                                    if (fwd.LengthSquared() < 0.01f) fwd = Vector2D.UnitX;
                                    float minOffset = Ball.PhysicalContactRadius - 0.05f; // 0.485f
                                    float controlPenalty = ((100.0f - player.Attributes.BallControl) / 99.0f) * 0.05f;
                                    float sprintTouchOffset = MathUtils.Clamp(minOffset + controlPenalty, 0.485f, Ball.PhysicalContactRadius);
                                    player.DesiredFacing = intendedCarryDir;
                                    player.DesiredTouchOffset = fwd * sprintTouchOffset;
                                    steeringForce += Steering.Seek(player, player.TargetPosition, targetSpeed) * 4.5f;
                                    float dribbleCadence = 0.14f;
                                    player.ActionCooldown = dribbleCadence + ((100f - player.Attributes.Composure) / 99f) * 0.06f;
                                }
                                else if (minOppDistAhead >= 4.0f)
                                {
                                    player.IsShielding = false;
                                    player.DribblePace = DribblePaceState.Cruising;
                                    targetSpeed = maxSpeed * player.GetCruisingDribbleSpeedMultiplier();
                                    if (Logger.EnableActionLogging && minOppDistAhead >= 4.0f)
                                    {
                                        Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, player, "COMPOSED_CARRYING", player.Position, "Carrying into open forward space");
                                    }
                                    player.DesiredFacing = intendedCarryDir;
                                    Vector2D carryTouchDir = (player.Velocity.LengthSquared() > 0.25f) ? player.Velocity.Normalized() : player.Facing;
                                    player.DesiredTouchOffset = carryTouchDir * Ball.PhysicalContactRadius;
                                    steeringForce += Steering.Seek(player, player.TargetPosition, targetSpeed) * 2.8f;
                                    float dribbleCadence = 0.12f;
                                    player.ActionCooldown = dribbleCadence + ((100f - player.Attributes.Composure) / 99f) * 0.06f;
                                }
                                else if (minOppDistAny < 2.8f && minOppDistAhead >= 2.0f && closestOppAny != null &&
                                         (player.Attributes.Dribbling >= 65f || player.Attributes.Agility >= 65f))
                                {
                                    player.IsShielding = false;
                                    player.DribblePace = DribblePaceState.BurstCut;
                                    Vector2D defApproach = (closestOppAny.Position - player.Position).Normalized();
                                    Vector2D lat1 = new Vector2D(-defApproach.Y, defApproach.X);
                                    Vector2D lat2 = -lat1;
                                    Vector2D burstDir = ((lat1.X * team.AttackDirection > lat2.X * team.AttackDirection) ? lat1 : lat2).Normalized();
                                    burstDir = Vector2D.Lerp(burstDir, new Vector2D(team.AttackDirection, 0f), 0.40f).Normalized();

                                    // Touchline Infield Deflection Bias (AMB-08):
                                    if (MathF.Abs(player.Position.Y) > 28.0f)
                                    {
                                        float inboundSign = -MathF.Sign(player.Position.Y);
                                        burstDir = new Vector2D(burstDir.X, inboundSign * MathF.Abs(burstDir.Y)).Normalized();
                                        burstDir = Vector2D.Lerp(burstDir, new Vector2D(team.AttackDirection, inboundSign * 0.5f), 0.30f).Normalized();
                                    }

                                    player.TargetPosition = PitchDimensions.ClampToPitch(player.Position + burstDir * 5.5f, 1.5f);
                                    player.DesiredTouchOffset = burstDir * Ball.PhysicalContactRadius;
                                    player.TouchCooldown = 0.28f;
                                    targetSpeed = maxSpeed * 0.91f;
                                    player.ApplyForce(burstDir * 15.0f);
                                    steeringForce += Steering.Seek(player, player.TargetPosition, targetSpeed) * 2.8f;
                                    player.ActionCooldown = 0.24f; // 12-tick lock prevents flapping (AMB-11)
                                }
                                else if (minOppDistAhead < 2.4f && minOppDistAhead >= 1.8f && closestOppPosAhead.HasValue)
                                {
                                    player.IsShielding = false;
                                    player.DribblePace = DribblePaceState.CuttingTakeOn;
                                    targetSpeed = maxSpeed * 0.78f;
                                    float cutDir = (MathF.Abs(player.Position.Y) >= 24.5f)
                                        ? (player.Position.Y > 0f ? -0.82f : 0.82f)
                                        : ((player.Position.Y > closestOppPosAhead.Value.Y) ? 0.75f : -0.75f);
                                    Vector2D lateralCut = new Vector2D(team.AttackDirection * 0.65f, cutDir).Normalized();
                                    player.TargetPosition = PitchDimensions.ClampToPitch(player.Position + lateralCut * 6.5f, 2.0f);
                                    player.DesiredTouchOffset = lateralCut * Ball.PhysicalContactRadius;
                                    player.TouchCooldown = 0.28f;
                                    steeringForce += Steering.Seek(player, player.TargetPosition, targetSpeed) * 2.8f;
                                    float dribbleCadence = 0.14f;
                                    player.ActionCooldown = dribbleCadence + ((100f - player.Attributes.Composure) / 99f) * 0.10f;
                                }
                                else if (minOppDistAhead < 1.8f && minOppDistAny < 1.7f && closestOppAny != null)
                                {
                                    player.DribblePace = DribblePaceState.ShieldingTouch;
                                    player.IsShielding = true;
                                    // Sum weighted repulsion from all pressers within 2.4m so carrier escapes into open space instead of ping-ponging between 2 defenders
                                    Vector2D awaySum = Vector2D.Zero;
                                    int pressersNear = 0;
                                    for (int o = 0; o < opps.Count; o++)
                                    {
                                        Vector2D dVec = player.Position - opps[o].Position;
                                        float d = dVec.Length();
                                        if (d < 2.4f && d > 0.01f)
                                        {
                                            awaySum += dVec * ((2.4f - d) / d);
                                            pressersNear++;
                                        }
                                    }
                                    Vector2D awayFromPresser = (awaySum.LengthSquared() > 0.01f)
                                        ? awaySum.Normalized()
                                        : (player.Position - closestOppAny.Position).Normalized();
                                    if (awayFromPresser.LengthSquared() < 0.01f) awayFromPresser = player.Facing;
                                    if (MathF.Abs(player.Position.Y) >= 27.5f)
                                    {
                                        awayFromPresser = (awayFromPresser + new Vector2D(0f, -MathF.Sign(player.Position.Y) * 0.65f)).Normalized();
                                    }
                                    Vector2D oppGoalPos = (team.AttackDirection > 0) ? PitchDimensions.AwayGoalCenter : PitchDimensions.HomeGoalCenter;
                                    if (player.Position.DistanceTo(oppGoalPos) < 25.0f)
                                    {
                                        Vector2D toGoalDir = (oppGoalPos - player.Position).Normalized();
                                        player.Facing = Vector2D.Lerp(awayFromPresser, toGoalDir, 0.55f).Normalized();
                                    }
                                    else
                                    {
                                        player.Facing = awayFromPresser;
                                    }
                                    player.DesiredTouchOffset = awayFromPresser * Ball.PhysicalContactRadius;
                                    player.TouchCooldown = 0.22f;
                                    player.BodyBalance = MathF.Min(1.0f, player.BodyBalance + 0.12f);
                                    targetSpeed = maxSpeed * 0.52f;
                                    Vector2D shieldTarget = PitchDimensions.ClampToPitch(player.Position + awayFromPresser * 3.0f, 1.5f);
                                    steeringForce += Steering.Seek(player, shieldTarget, targetSpeed) * 2.8f;
                                    player.ActionCooldown = (pressersNear >= 2 && player.CarrierHoldTime > 0.35f)
                                        ? 0.08f
                                        : (0.12f + ((100f - player.Attributes.Composure) / 99f) * 0.08f);
                                }
                                else
                                {
                                    player.IsShielding = false;
                                    player.DribblePace = DribblePaceState.Cruising;
                                    targetSpeed = maxSpeed * player.GetCruisingDribbleSpeedMultiplier();
                                    if (Logger.EnableActionLogging && minOppDistAhead >= 4.0f)
                                    {
                                        Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, player, "COMPOSED_CARRYING", player.Position, "Carrying into open forward space");
                                    }
                                    player.DesiredFacing = intendedCarryDir;
                                    Vector2D carryTouchDir = (player.Velocity.LengthSquared() > 0.25f) ? player.Velocity.Normalized() : player.Facing;
                                    player.DesiredTouchOffset = carryTouchDir * Ball.PhysicalContactRadius;
                                    steeringForce += Steering.Seek(player, player.TargetPosition, targetSpeed) * 2.8f;
                                    float dribbleCadence = 0.12f;
                                    player.ActionCooldown = dribbleCadence + ((100f - player.Attributes.Composure) / 99f) * 0.06f;
                                }
                                break;
                            }
                        }
                    }
                    else
                    {
                        float resumeSpeed = (player.DribblePace == DribblePaceState.SprintBurst) ? player.Attributes.GetMaxSprintSpeed() * 0.98f
                            : (player.DribblePace == DribblePaceState.BurstCut ? player.Attributes.GetMaxSprintSpeed() * 0.96f
                            : (player.DribblePace == DribblePaceState.ShieldingTouch ? player.Attributes.GetMaxSprintSpeed() * 0.52f
                            : (player.DribblePace == DribblePaceState.Scanning ? player.Attributes.GetMaxSprintSpeed() * 0.65f : player.Attributes.GetMaxSprintSpeed() * player.GetCruisingDribbleSpeedMultiplier())));
                        float seekMult = (player.DribblePace == DribblePaceState.SprintBurst) ? 4.5f : 2.5f;
                        steeringForce += Steering.Seek(player, player.TargetPosition, resumeSpeed) * seekMult;
                    }

                    // Carrier Boundary Awareness: prevent unforced dribbling/touch-offs over the touchline or endline
                    if (player.Role != PlayerRole.GK)
                    {
                        float absX = MathF.Abs(player.Position.X);
                        float absY = MathF.Abs(player.Position.Y);
                        bool outY = absY >= 30.2f && (player.Velocity.Y * MathF.Sign(player.Position.Y) > 0.20f || MathF.Abs(player.TargetPosition.Y) > 31.8f);
                        bool outX = absX >= 48.5f && (player.Velocity.X * MathF.Sign(player.Position.X) > 0.20f || MathF.Abs(player.TargetPosition.X) > 50.2f);
                        if (outY || outX)
                        {
                            Vector2D inwardDir = new Vector2D(
                                outX ? -MathF.Sign(player.Position.X) : 0f,
                                outY ? -MathF.Sign(player.Position.Y) : 0f);
                            if (inwardDir.LengthSquared() > 0.01f)
                            {
                                inwardDir = inwardDir.Normalized();
                                if (player.DribblePace == DribblePaceState.SprintBurst)
                                {
                                    player.DribblePace = DribblePaceState.Cruising;
                                }
                                player.TargetPosition = PitchDimensions.ClampToPitch(player.TargetPosition, 2.4f);
                                Vector2D touchDir = (player.DesiredTouchOffset.LengthSquared() > 0.01f) ? player.DesiredTouchOffset.Normalized() : player.Facing;
                                Vector2D safeTouchDir = (touchDir + inwardDir * 1.15f).Normalized();
                                player.DesiredTouchOffset = safeTouchDir * Ball.PhysicalContactRadius;
                                player.DesiredFacing = safeTouchDir;
                                float slowCap = player.Attributes.GetMaxSprintSpeed() * 0.68f;
                                steeringForce += Steering.Seek(player, player.Position + inwardDir * 3.0f, slowCap) * 3.4f;
                            }
                        }
                    }
                }
                else if (player.Role == PlayerRole.GK && !gkClaimingBoxBall)
                {
                    var gkCtrl = player.GkController ?? Futgol.Engine.Entities.Goalkeeper.ScriptedPhysicsGoalkeeper.Instance;
                    steeringForce += gkCtrl.CalculateSteeringForce(player, team, oppTeam, Ball, mind, _isShotInFlight);
                }
                else
                {
                    if (Logger.EnableActionLogging && mind.HasIntent(TacticalIntentFlags.OffsideRecovery) && player.ActionCooldown <= 0f)
                    {
                        Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, player, "OFFSIDE_RETREAT_SPRINT", player.Position, $"Sprinting urgently onside to ({desiredPos.X:F1}m, {desiredPos.Y:F1}m)");
                        player.ActionCooldown = 0.40f;
                    }

                    // Determine whether this player is the closest outfield teammate to the active ball
                    bool isClosestTeammateToBall = true;
                    float myDistToBallSq = player.Position.DistanceSquaredTo(Ball.Position);
                    float closestTeammateToBallSq = myDistToBallSq;
                    Player? closestTeammateToBall = player;
                    for (int t = 0; t < count; t++)
                    {
                        var tm = players[t];
                        if (tm == player || tm.Role == PlayerRole.GK) continue;
                        float dSq = tm.Position.DistanceSquaredTo(Ball.Position);
                        if (dSq < closestTeammateToBallSq - 0.01f || (MathF.Abs(dSq - closestTeammateToBallSq) <= 0.01f && tm.Id < closestTeammateToBall.Id))
                        {
                            closestTeammateToBallSq = dSq;
                            closestTeammateToBall = tm;
                            isClosestTeammateToBall = false;
                        }
                    }

                    bool isPrimaryHunter = isClosestTeammateToBall ||
                                           Ball.IntendedReceiver == player ||
                                           player.State == PlayerState.ChasingBall ||
                                           mind.HasIntent(TacticalIntentFlags.PrimaryHunter);

                    // Prevent 2nd/3rd teammates from stacking directly on top of the primary ball challenger
                    if (!isPrimaryHunter && closestTeammateToBall != null && closestTeammateToBallSq < 2.25f && myDistToBallSq < 9.0f)
                    {
                        Vector2D ownGoalCenter = (team.AttackDirection > 0) ? PitchDimensions.HomeGoalCenter : PitchDimensions.AwayGoalCenter;
                        Vector2D toGoal = (ownGoalCenter - Ball.Position).Normalized();
                        if (toGoal.LengthSquared() < 0.01f) toGoal = new Vector2D(-team.AttackDirection, 0f);
                        Vector2D latAxis = new Vector2D(-toGoal.Y, toGoal.X);
                        float sideSign = (player.Position - closestTeammateToBall.Position).Dot(latAxis);
                        if (MathF.Abs(sideSign) < 0.1f) sideSign = (player.Id < closestTeammateToBall.Id) ? 1.0f : -1.0f;
                        else sideSign = MathF.Sign(sideSign);

                        float pocketGoalDist = (Ball.Owner == null) ? 3.3f : 1.9f;
                        float pocketLatDist = (Ball.Owner == null) ? 2.8f : 1.6f;
                        Vector2D supportPocket = PitchDimensions.ClampToPitch(Ball.Position + toGoal * pocketGoalDist + latAxis * (sideSign * pocketLatDist), 1.0f);
                        if (Ball.Owner == null && supportPocket.DistanceTo(Ball.Position) < 3.90f)
                        {
                            Vector2D awayFromBall = (supportPocket - Ball.Position).Normalized();
                            if (awayFromBall.LengthSquared() < 0.01f) awayFromBall = toGoal;
                            supportPocket = PitchDimensions.ClampToPitch(Ball.Position + awayFromBall * 4.10f, 1.0f);
                        }
                        desiredPos = supportPocket;
                        player.TargetPosition = supportPocket;
                    }

                    bool isUrgentSprint = mind.HasIntent(TacticalIntentFlags.UrgentSprint) ||
                                          player.State == PlayerState.ChasingBall ||
                                          player.DribblePace == DribblePaceState.SprintBurst ||
                                          (Ball.Owner == null && player.Position.DistanceTo(Ball.Position) <= 3.5f);

                    bool isTacticalRun = !isUrgentSprint && mind.HasIntent(TacticalIntentFlags.TacticalRun);

                    bool isAttackingBallOrSpace = mind.HasIntent(TacticalIntentFlags.AttackingBallOrSpace);

                    // Conditional Defending Move Sets: Jockeying and Recovery Tackle
                    bool isJockeyingActive = false;
                    bool oppGkHolding = Ball.Owner != null && Ball.Owner.TeamId != player.TeamId && Ball.Owner.Role == PlayerRole.GK && Ball.Owner.GkHoldingInHands;
                    if (oppGkHolding && Ball.Owner != null)
                    {
                        if (player.DefensiveMove != DefensiveMoveState.None)
                        {
                            player.DefensiveMove = DefensiveMoveState.None;
                            player.DefensiveMoveTimer = 0f;
                        }
                        if (desiredPos.DistanceTo(Ball.Owner.Position) < 6.0f || player.Position.DistanceTo(Ball.Owner.Position) < 5.6f)
                        {
                            Vector2D standOffOwnGoal = (team.AttackDirection > 0) ? PitchDimensions.HomeGoalCenter : PitchDimensions.AwayGoalCenter;
                            Vector2D standOffDir = (player.Position - Ball.Owner.Position).LengthSquared() > 0.04f
                                ? (player.Position - Ball.Owner.Position).Normalized()
                                : (standOffOwnGoal - Ball.Owner.Position).Normalized();
                            if (standOffDir.LengthSquared() < 0.01f) standOffDir = new Vector2D(-team.AttackDirection, 0f);
                            desiredPos = PitchDimensions.ClampToPitch(Ball.Owner.Position + standOffDir * 6.5f, 1.0f);
                        }
                    }
                    else if (Ball.Owner != null && Ball.Owner.TeamId != player.TeamId)
                    {
                        float distToCarrier = player.Position.DistanceTo(Ball.Owner.Position);
                        Vector2D ownGoal = (team.AttackDirection > 0) ? PitchDimensions.HomeGoalCenter : PitchDimensions.AwayGoalCenter;
                        Vector2D carrierToGoal = (ownGoal - Ball.Owner.Position).Normalized();
                        Vector2D carrierToDef = (player.Position - Ball.Owner.Position).Normalized();
                        // Recovering defenders behind the carrier step out to the near shoulder instead of charging straight into their back
                        float rearAlignment = carrierToDef.Dot(Ball.Owner.Facing);
                        if (distToCarrier <= 3.5f && rearAlignment < -0.25f)
                        {
                            Vector2D latShoulder = new Vector2D(-Ball.Owner.Facing.Y, Ball.Owner.Facing.X);
                            float flankSign = (carrierToDef.Dot(latShoulder) >= 0f) ? 1.0f : -1.0f;
                            desiredPos = PitchDimensions.ClampToPitch(Ball.Owner.Position + latShoulder * (flankSign * 0.85f) + carrierToGoal * 0.45f, 0.5f);
                        }

                        bool isPrimaryPresser = isPrimaryHunter || mind.HasIntent(TacticalIntentFlags.FirstDefender) || mind.HasIntent(TacticalIntentFlags.CloseDown);
                        bool isBooked = player.YellowCards >= 1;
                        bool inOwnPenaltyBox = MathF.Abs(player.Position.X) >= 35.8f && MathF.Abs(player.Position.Y) <= 20.16f;
                        bool beatenByCarrier = player.Memory.TryGetEncounter(Ball.Owner.Id, out var defMem)
                            && defMem != null
                            && defMem.GetDuelAdvantageScore() < -0.25f;
                        float distToLiveBall = player.Position.DistanceTo(Ball.Position);
                        float distToOwnGoal = player.Position.DistanceTo(ownGoal);
                        bool carrierExposedMistake = Ball.Owner.DribblePace == DribblePaceState.SprintBurst
                            || Ball.Owner.DribblePace == DribblePaceState.CuttingTakeOn
                            || Ball.Owner.BodyBalance < 0.82f
                            || Ball.Owner.MentalityState.IsCrumbling
                            || Ball.Owner.CarrierHoldTime > 0.48f
                            || Ball.Owner.Velocity.LengthSquared() < 16.0f
                            || distToLiveBall <= 2.05f;
                        bool isEngagingTackle = (!isBooked && !beatenByCarrier && mind.HasIntent(TacticalIntentFlags.CloseDown) && carrierExposedMistake && distToCarrier <= 3.3f)
                            || (distToLiveBall <= 2.00f && !beatenByCarrier)
                            || (distToOwnGoal < 42.0f && distToCarrier <= 2.95f && !beatenByCarrier)
                            || (inOwnPenaltyBox && distToCarrier <= 2.45f);
                        if (isPrimaryPresser && !isEngagingTackle && player.DefensiveMove != DefensiveMoveState.SlideTackle && distToCarrier < 4.2f && carrierToDef.Dot(carrierToGoal) > 0.15f)
                        {
                            // Primary goal-side defender enters agile Jockeying contain mode: mirror carrier's cut momentum without getting circled
                            player.DefensiveMove = DefensiveMoveState.Jockeying;
                            player.DesiredFacing = -carrierToDef;
                            isJockeyingActive = true;
                            float agilityFactor = (player.Attributes.Agility + player.Attributes.DefensiveAwareness) / 198f;
                            float jockeySpeed = MathF.Min(player.Attributes.GetMaxSprintSpeed() * (0.78f + agilityFactor * 0.14f), 6.8f);
                            Vector2D perpG = new Vector2D(-carrierToGoal.Y, carrierToGoal.X);
                            float showOutsideSign = (MathF.Abs(Ball.Owner.Position.Y) > 4.0f)
                                ? -MathF.Sign(Ball.Owner.Position.Y) * MathF.Sign(perpG.Y == 0f ? 1f : perpG.Y)
                                : 0f;
                            Vector2D carrierCutLead = Ball.Owner.Position + Ball.Owner.Velocity * 0.16f;
                            Vector2D shadowPos = carrierCutLead + carrierToGoal * 0.92f + perpG * (showOutsideSign * 0.25f);
                            steeringForce += Steering.Arrive(player, shadowPos, jockeySpeed, slowingRadius: 0.25f);
                        }
                        else if (distToCarrier >= 0.90f && distToCarrier <= 2.05f && player.ActionCooldown <= 0f
                            && player.DefensiveMove != DefensiveMoveState.SlideTackle
                            && carrierToDef.LengthSquared() > 0.01f
                            && carrierToDef.Normalized().Dot(Ball.Owner.Facing) > (isBooked ? 0.10f : -0.20f)
                            && (carrierToDef.Dot(Ball.Owner.Facing) < 0.25f || Ball.Owner.DribblePace == DribblePaceState.SprintBurst))
                        {
                            // Slash 50Hz per-tick slide tackle spam; booked defenders or repeatedly beaten defenders dive in far less
                            float slideProb = (player.Attributes.SlideTackle / 99f) * 0.0055f + (player.Attributes.Aggression / 99f) * 0.0030f;
                            if (isBooked) slideProb *= 0.22f;
                            if (beatenByCarrier) slideProb *= 0.55f;
                            if (Rng.NextDouble() < slideProb)
                            {
                                player.DefensiveMove = DefensiveMoveState.SlideTackle;
                                player.DefensiveMoveTimer = 0.40f;
                            }
                            else if (!isBooked && distToCarrier < 2.10f
                                && carrierToDef.Normalized().Dot(Ball.Owner.Facing) > -0.45f
                                && carrierToDef.Dot(Ball.Owner.Facing) < -0.10f
                                && (player.Attributes.StandTackle > 65 || player.Attributes.SlideTackle > 65))
                            {
                                player.DefensiveMove = DefensiveMoveState.RecoveryTackle;
                                player.DefensiveMoveTimer = 0.20f;
                            }
                        }
                        else if (!isBooked && distToCarrier < 2.2f && carrierToDef.Dot(Ball.Owner.Facing) < -0.30f && (player.Attributes.StandTackle > 60 || player.Attributes.SlideTackle > 60))
                        {
                            // Trailing carrier on recovery run -> Recovery tackle preparation (suppressed when booked)
                            player.DefensiveMove = DefensiveMoveState.RecoveryTackle;
                            player.DefensiveMoveTimer = 0.20f;
                        }
                    }

                    if (!isJockeyingActive && (player.DefensiveMove == DefensiveMoveState.Jockeying ||
                        (player.DefensiveMove == DefensiveMoveState.RecoveryTackle && (Ball.Owner == null || Ball.Owner.TeamId == player.TeamId || player.Position.DistanceTo(Ball.Owner.Position) >= 2.2f))))
                    {
                        player.DefensiveMove = DefensiveMoveState.None;
                    }

                    if (!isJockeyingActive)
                    {
                        bool isInTransitReceiver = (Ball.IntendedReceiver == player && Ball.Owner == null);
                        if (isInTransitReceiver)
                        {
                            player.IsMicroShuffling = false;
                            float sprintSpeed = player.Attributes.GetMaxSprintSpeed();

                            Vector2D targetPos = (desiredPos != Vector2D.Zero)
                                ? desiredPos
                                : player.SprintLatchTarget;

                            float distToDesired = player.Position.DistanceTo(targetPos);
                            float distToBall = player.Position.DistanceTo(Ball.Position);
                            bool closingOnBall = (Ball.Position - player.Position).Dot(Ball.Velocity - player.Velocity) < -0.5f;
                            bool isSlowPassNearby = !Ball.IsThroughBall && Ball.Height <= 1.50f
                                && closingOnBall && Ball.Velocity.LengthSquared() <= 12.25f && distToBall <= 3.0f;
                            if (isSlowPassNearby)
                            {
                                targetPos = PitchDimensions.ClampToPitch(
                                    Ball.Position + Ball.Velocity * MathF.Min(0.08f, distToBall / 15.0f), 1.0f);
                            }
                            else if (distToBall > Ball.PhysicalContactRadius && distToBall < 3.0f && !Ball.IsThroughBall && Ball.Height <= 1.50f && closingOnBall)
                            {
                                // Close-range incoming pass (< 2.2m): step cleanly into arrival corridor rather than chasing distant forward intercept
                                float leadT = MathF.Min(0.08f, (distToBall / MathF.Max(6.0f, Ball.Velocity.Length())) * 0.45f);
                                targetPos = PitchDimensions.ClampToPitch(Ball.Position + Ball.Velocity * leadT, 1.0f);
                            }
                            else if (distToDesired < 0.8f && distToBall > Ball.PhysicalContactRadius
                                && player.Velocity.Length() < 1.5f && Ball.Height <= 1.50f && !Ball.IsThroughBall && distToBall < 6.5f)
                            {
                                // Flat-footed stationary receiver: step decisively onto incoming ground pass instead of yielding to marker
                                Vector2D meetStep = (Ball.Position - player.Position).Normalized();
                                targetPos = PitchDimensions.ClampToPitch(player.Position + meetStep * MathF.Min(2.2f, distToBall * 0.38f), 1.0f);
                            }

                            bool crossingCorridorEarly = !Ball.IsThroughBall && Ball.Height <= 1.50f
                                && distToDesired < 2.8f && distToBall > 1.5f && distToBall < 8.5f
                                && Ball.Velocity.LengthSquared() > 4.0f
                                && (targetPos - Ball.Position).Dot(Ball.Velocity) > 0f
                                && player.Velocity.LengthSquared() > 4.00f
                                && player.Velocity.Normalized().Dot(Ball.Velocity.Normalized()) < 0.72f;
                            if (isSlowPassNearby && distToBall <= 1.8f && player.Velocity.Length() > 4.5f)
                            {
                                steeringForce += Steering.Arrive(player, targetPos, MathF.Min(sprintSpeed, 5.2f), slowingRadius: 1.25f) * 3.5f;
                            }
                            else if (crossingCorridorEarly)
                            {
                                float cushionSpeed = MathUtils.Clamp(sprintSpeed * (distToDesired / 2.2f), 2.95f, sprintSpeed);
                                steeringForce += Steering.Seek(player, targetPos, cushionSpeed) * 6.0f;
                            }
                            else
                            {
                                steeringForce += Steering.Seek(player, targetPos, sprintSpeed) * 6.0f;
                            }

                            bool isSprintingReceiver = player.IsSprintLatched || Ball.IsThroughBall || player.Velocity.Length() >= 2.0f || player.State == PlayerState.ChasingBall;
                            if (isSprintingReceiver)
                            {
                                player.State = PlayerState.ChasingBall;
                                player.DribblePace = DribblePaceState.SprintBurst;
                            }
                        }
                        else if (player.IsSprintLatched && Ball.IsThroughBall && Ball.IntendedReceiver == player)
                        {
                            player.IsMicroShuffling = false;
                            float sprintSpeed = player.Attributes.GetMaxSprintSpeed();
                            Vector2D latchAim = (mind.DesiredPosition != Vector2D.Zero) ? mind.DesiredPosition : player.SprintLatchTarget;
                            steeringForce += Steering.Seek(player, latchAim, sprintSpeed) * 6.0f;
                        }
                        else
                        {
                            // Dual-band proximity hysteresis & micro-shuffling
                            float distToBall = player.Position.DistanceTo(Ball.Position);
                            bool isNearTrajectory = false;
                            if (Ball.Velocity.LengthSquared() > 4.0f)
                            {
                                Vector2D bTrajEnd = Ball.Position + Ball.Velocity * 2.0f;
                                float dTrajSq = MathUtils.DistanceSquaredPointToSegment(player.Position, Ball.Position, bTrajEnd, out _);
                                isNearTrajectory = (dTrajSq <= 4.5f * 4.5f);
                            }

                            bool isIncomingTowardPlayer = Ball.Velocity.LengthSquared() > 2.25f
                                && distToBall <= 14.0f
                                && Ball.Velocity.Normalized().Dot((player.Position - Ball.Position).Normalized()) > 0.35f;
                            bool isSuppressed = player.Role == PlayerRole.GK
                                || player.DefensiveMove == DefensiveMoveState.SlideTackle
                                || player.FollowThroughDuration > 0f
                                || distToBall <= 6.0f
                                || isNearTrajectory
                                || isIncomingTowardPlayer
                                || Ball.IntendedReceiver == player
                                || mind.HasIntent(TacticalIntentFlags.BypassMicroShuffle);

                            Vector2D anchorPos = player.HomePosition;
                            float distToAnchor = player.Position.DistanceTo(anchorPos);
                            if (isSuppressed)
                            {
                                player.IsMicroShuffling = false;
                            }
                            else if (player.IsMicroShuffling)
                            {
                                if (distToAnchor > 1.20f)
                                {
                                    player.IsMicroShuffling = false;
                                }
                            }
                            else
                            {
                                if (distToAnchor <= 0.80f)
                                {
                                    player.IsMicroShuffling = true;
                                    player.TargetPosition = player.HomePosition;
                                }
                            }

                            float activeWalkSpeed = MathUtils.Clamp(1.40f + (player.Attributes.Agility / 99.0f) * 0.50f + (player.Attributes.WorkRate / 99.0f) * 0.30f, 1.40f, 2.20f);

                            if (player.IsMicroShuffling)
                            {
                                float phaseOffset = (player.Id * 1.6180339887f) % (2.0f * MathF.PI);
                                // 2.35 rad/s ellipse orbital frequency keeps footwork naturally in [0.60, 1.15] m/s without velocity snaps
                                float t = (CurrentTick * 0.02f * 2.35f) + phaseOffset;
                                Vector2D toBall = (Ball.Position - player.Position).Normalized();
                                if (toBall.LengthSquared() < 0.01f) toBall = player.Facing;
                                Vector2D perpToBall = new Vector2D(-toBall.Y, toBall.X);
                                
                                float lateralOffset;
                                float forwardOffset;
                                float targetSpeed;

                                if (State == MatchState.InPlay)
                                {
                                    lateralOffset = MathF.Sin(t) * 0.36f;
                                    forwardOffset = MathF.Cos(t) * 0.24f;
                                    targetSpeed = MathUtils.Clamp(0.72f + (player.Attributes.Agility / 99.0f) * 0.28f + (player.Attributes.WorkRate / 99.0f) * 0.14f, 0.72f, 1.14f);
                                }
                                else
                                {
                                    lateralOffset = MathF.Sin(t) * 0.16f;
                                    forwardOffset = MathF.Cos(t) * 0.12f;
                                    targetSpeed = MathUtils.Clamp(0.62f + (player.Attributes.Agility / 99.0f) * 0.22f, 0.65f, 0.85f);
                                }

                                Vector2D shuffleTarget = anchorPos + (perpToBall * lateralOffset) + (toBall * forwardOffset);
                                if (State != MatchState.InPlay && distToAnchor > 0.40f)
                                {
                                    shuffleTarget = anchorPos;
                                }
                                shuffleTarget = PitchDimensions.ClampToPitch(shuffleTarget, 1.0f);

                                // Use smooth proportional Seek force so acceleration ramps naturally without artificial 0.60/1.20 velocity clamping snaps
                                steeringForce += Steering.Seek(player, shuffleTarget, targetSpeed) * 3.5f;

                                if (State != MatchState.InPlay)
                                {
                                    float currentDistFromAnchor = player.Position.DistanceTo(anchorPos);
                                    if (currentDistFromAnchor > 0.45f)
                                    {
                                        player.Position = anchorPos + (player.Position - anchorPos).Normalized() * 0.45f;
                                    }
                                }
                            }
                            else if (isUrgentSprint)
                            {
                                Vector2D pursuitTarget = desiredPos;
                                Vector2D toPursuit = pursuitTarget - player.Position;
                                float distToPursuit = toPursuit.Length();
                                if (distToPursuit < 0.35f && Ball.Owner == null && distToBall > Ball.PhysicalContactRadius)
                                {
                                    if (isPrimaryHunter && (distToBall <= 1.8f || Ball.Velocity.LengthSquared() <= 4.0f))
                                    {
                                        pursuitTarget = Ball.Position;
                                        toPursuit = pursuitTarget - player.Position;
                                        distToPursuit = toPursuit.Length();
                                    }
                                }

                                float maxSprint = player.Attributes.GetMaxSprintSpeed();
                                float desiredSpeed = maxSprint;
                                float seekMult = (player.State == PlayerState.ChasingBall || (Ball.Owner == null && distToBall <= 3.5f)) ? 5.0f : 3.6f;

                                // Energy conservation: only sprint all-out on primary ball chases, close-downs, offside recovery, or urgent GK sweeps
                                bool isCriticalSprint = isPrimaryHunter
                                    || Ball.IntendedReceiver == player
                                    || mind.HasIntent(TacticalIntentFlags.FirstDefender)
                                    || mind.HasIntent(TacticalIntentFlags.OffsideRecovery)
                                    || mind.HasIntent(TacticalIntentFlags.GkRushOrSweep)
                                    || (Ball.Owner == null && distToBall <= 4.5f);
                                if (!isCriticalSprint)
                                {
                                    // Routine support or secondary sprints cruise below the sprint threshold unless exhausted
                                    float conserveCap = (player.BurstStamina < 28f || player.MatchStamina < 42f) ? 0.58f : 0.64f;
                                    desiredSpeed = maxSprint * conserveCap;
                                    if (player.IsBurstExhausted)
                                    {
                                        desiredSpeed = MathF.Min(desiredSpeed, MathF.Min(3.95f, maxSprint * 0.46f));
                                    }
                                }
                                else if (player.IsBurstExhausted)
                                {
                                    desiredSpeed = MathF.Min(desiredSpeed, MathF.Min(5.45f, maxSprint * 0.62f));
                                }
                                if (player.IsMinorInjured && !isPrimaryHunter && Ball.IntendedReceiver != player
                                    && !mind.HasIntent(TacticalIntentFlags.GkRushOrSweep) && !(Ball.Owner == null && distToBall <= 5.0f))
                                {
                                    desiredSpeed = MathF.Min(desiredSpeed, maxSprint * 0.56f);
                                }

                                // Only dampen if actively overshooting past a close slow ball (never throttle initial/aligned approach)
                                if (distToPursuit < 0.45f && distToPursuit > 0.01f && player.Velocity.LengthSquared() > 4.0f
                                    && Ball.Owner == null && Ball.Velocity.LengthSquared() < 2.0f)
                                {
                                    float align = player.Velocity.Normalized().Dot(toPursuit / distToPursuit);
                                    if (align < -0.35f)
                                    {
                                        desiredSpeed = MathF.Max(3.00f, maxSprint * 0.50f);
                                        seekMult = 2.6f;
                                    }
                                }

                                if (Ball.Owner != null && Ball.Owner.TeamId != player.TeamId &&
                                    (mind.HasIntent(TacticalIntentFlags.FirstDefender) || mind.HasIntent(TacticalIntentFlags.CloseDown)) &&
                                    player.Position.DistanceTo(Ball.Owner.Position) <= 4.2f)
                                {
                                    Vector2D smoothedTgt = Steering.SmoothTarget(player, pursuitTarget);
                                    Vector2D toTgt = smoothedTgt - player.Position;
                                    float distTgt = toTgt.Length();
                                    Vector2D dirToTgt = (distTgt > 0.02f) ? (toTgt / distTgt) : player.Facing;
                                    // Match lateral component of carrier motion while closing firmly head-on into 0.535m tackle contact
                                    float carrierAlong = Ball.Owner.Velocity.Dot(dirToTgt);
                                    Vector2D carrierLat = Ball.Owner.Velocity - dirToTgt * carrierAlong;
                                    float baseClosing = (distTgt <= 1.2f) ? MathF.Max(5.2f, maxSprint * 0.80f) : (distTgt <= 2.6f ? maxSprint * 0.88f : maxSprint * 0.95f);
                                    float forwardSpeed = (carrierAlong > 0f) ? MathF.Min(maxSprint, carrierAlong * 0.72f + baseClosing) : baseClosing;
                                    Vector2D interceptVel = (dirToTgt * forwardSpeed) + (carrierLat * 0.75f);
                                    float ivLen = interceptVel.Length();
                                    if (ivLen > maxSprint) interceptVel *= (maxSprint / ivLen);
                                    steeringForce += (interceptVel - player.Velocity) * 5.0f;
                                }
                                else
                                {
                                    steeringForce += Steering.Seek(player, pursuitTarget, desiredSpeed) * seekMult;
                                }
                            }
                            else if (isTacticalRun)
                            {
                                float distToTarget = player.Position.DistanceTo(desiredPos);
                                float maxSprint = player.Attributes.GetMaxSprintSpeed();
                                if (distToTarget > 2.2f)
                                {
                                    // Compose off-ball runs so defenders hold width promptly while preserving energy on routine shifts
                                    bool isDefendingPhase = (Ball.Owner == null || Ball.Owner.TeamId != player.TeamId);
                                    float fatigueConserve = (!isPrimaryHunter && player.IsBurstExhausted)
                                        ? 0.65f
                                        : ((!isPrimaryHunter && (player.MatchStamina < 35f || player.BurstStamina < 24f))
                                            ? 0.76f
                                            : ((!isPrimaryHunter && (player.MatchStamina < 60f || player.BurstStamina < 38f)) ? 0.88f : 1.0f));
                                    float injuryConserve = (!isPrimaryHunter && player.IsMinorInjured) ? 0.72f : 1.0f;
                                    float defPace = (distToTarget > 8.0f) ? 0.63f : 0.56f;
                                    float attPace = (distToTarget > 10.0f) ? 0.62f : 0.54f;
                                    float runSpeed = maxSprint * (isDefendingPhase ? defPace : attPace) * fatigueConserve * injuryConserve;
                                    steeringForce += Steering.Arrive(player, desiredPos, runSpeed, slowingRadius: 2.2f);
                                }
                                else
                                {
                                    float arriveSpeed = MathUtils.Clamp(activeWalkSpeed + (distToTarget / 2.2f) * 1.2f, activeWalkSpeed, maxSprint * 0.62f);
                                    steeringForce += Steering.Arrive(player, desiredPos, arriveSpeed, slowingRadius: 1.4f);
                                }
                            }
                            else
                            {
                                float distToTarget = player.Position.DistanceTo(desiredPos);
                                if (distToTarget > 7.0f)
                                {
                                    float desiredSpeed = player.Attributes.GetMaxSprintSpeed() * 0.48f;
                                    steeringForce += Steering.Arrive(player, desiredPos, desiredSpeed, slowingRadius: 2.0f);
                                }
                                else if (distToTarget > 1.5f)
                                {
                                    float desiredSpeed = MathUtils.Clamp(activeWalkSpeed + (distToTarget / 7.0f) * 0.55f, activeWalkSpeed, 2.15f);
                                    steeringForce += Steering.Arrive(player, desiredPos, desiredSpeed, slowingRadius: 2.0f);
                                }
                                else
                                {
                                    steeringForce += Steering.Arrive(player, desiredPos, activeWalkSpeed, slowingRadius: 0.8f);
                                }
                            }
                        }

                        // Ball-oriented facing & 35-degree defensive half-turn
                        if (player.IsSprintLatched && Ball.IsThroughBall && Ball.IntendedReceiver == player)
                        {
                            player.DesiredFacing = (player.SprintLatchTarget - player.Position).Normalized();
                        }
                        else
                        {
                            Vector2D toBallDir = (Ball.Position - player.Position).Normalized();
                            if (toBallDir.LengthSquared() < 0.01f) toBallDir = player.Facing;

                            bool isDefensiveRole = player.Role == PlayerRole.CB || player.Role == PlayerRole.LB ||
                                                   player.Role == PlayerRole.RB || player.Role == PlayerRole.DM;
                            if (isDefensiveRole)
                            {
                                Vector2D ownGoalDir = new Vector2D(-team.AttackDirection, 0f);
                                player.DesiredFacing = Vector2D.Lerp(toBallDir, ownGoalDir, 0.35f).Normalized();
                            }
                            else
                            {
                                player.DesiredFacing = toBallDir;
                            }
                        }
                    }

                    // Apply teammate spatial separation (always keep body separation active for non-primary players even inside 3.5m of ball)
                    float distBall = player.Position.DistanceTo(Ball.Position);
                    bool isPrimaryBallContester = isPrimaryHunter;
                    float teammateSep;
                    float sepForce;
                    if (player.IsMicroShuffling)
                    {
                        teammateSep = 1.8f;
                        sepForce = 0.0f;
                    }
                    else if (!isPrimaryBallContester && distBall <= 3.5f)
                    {
                        teammateSep = isUrgentSprint ? 2.2f : 3.2f;
                        sepForce = 22.0f;
                    }
                    else if (isPrimaryBallContester && distBall <= 2.5f)
                    {
                        teammateSep = 1.15f;
                        sepForce = 2.0f;
                    }
                    else
                    {
                        teammateSep = isAttackingBallOrSpace ? 2.0f : (isUrgentSprint ? 2.8f : 3.8f);
                        sepForce = (isAttackingBallOrSpace || mind.HasIntent(TacticalIntentFlags.CloseDown)) ? 8.0f : 12.0f;
                    }

                    if (sepForce > 0f)
                    {
                        steeringForce += Steering.Separate(player, players, teammateSep, maxForce: sepForce);
                    }
                }

                // Human peripheral/blind-spot visual breakout latency damps off-ball reaction force outside close ball radius
                if (player.IsInBreakoutLatency() && !player.HasBall && player.Role != PlayerRole.GK
                    && Ball.IntendedReceiver != player && player.Position.DistanceTo(Ball.Position) > 3.5f)
                {
                    steeringForce *= 0.35f;
                }

                player.ApplyForce(steeringForce);
                player.UpdateHeadGaze(Ball.Position, dt);
            }
        }

        private void TriggerTransitionVisualBreakout(int initiatingTeamId, Vector2D focusPos)
        {
            for (int i = 0; i < 22; i++)
            {
                var p = _allPlayers[i];
                if (p.TeamId == initiatingTeamId || p.IsUnavailable || p.Role == PlayerRole.GK || p.IsInBreakoutLatency()) continue;
                float dist = p.Position.DistanceTo(focusPos);
                if (dist <= 3.5f || dist > 32.0f) continue;

                Team myTeam = (p.TeamId == 0) ? HomeTeam : AwayTeam;
                Team oppTeam = (p.TeamId == 0) ? AwayTeam : HomeTeam;
                float vis = TacticalMindEngine.CalculateVisualPerception(p, focusPos, myTeam, oppTeam, Ball, null);
                if (vis < 0.90f)
                {
                    p.TriggerVisualBreakout(isPeripheral: vis < 0.70f);
                }
            }
        }

        /// <summary>
        /// Biomechanical forward kick cone check: full-power strikes / shots require tighter forward pelvic alignment (~51.5 deg),
        /// while controlled passes tolerate slightly wider open-hip inside-foot angles (~66 deg) before requiring a plant-and-pivot.
        /// </summary>
        public static bool IsOutsideKickCone(Player kicker, Vector2D targetDir, ActionType action, float kickPower, out float angleRad)
        {
            Vector2D facingDir = (kicker.Facing.LengthSquared() > 0.01f) ? kicker.Facing.Normalized() : Vector2D.UnitX;
            Vector2D aimDir = (targetDir.LengthSquared() > 0.01f) ? targetDir.Normalized() : facingDir;
            angleRad = MathF.Acos(MathUtils.Clamp(facingDir.Dot(aimDir), -1f, 1f));
            float limitRad = (action == ActionType.Shoot || kickPower >= 23.0f) ? 0.90f : 1.15f;
            return angleRad > limitRad;
        }

        /// <summary>
        /// Computes angular kick dispersion (rad) from technical skill, time available to settle/think,
        /// closing opponent urgency, body balance/momentum, hip facing alignment, and skill-mitigated kick power scatter.
        /// </summary>
        public static float ComputeKickAngularErrorRad(
            Player kicker,
            Team oppTeam,
            Vector2D targetDir,
            float kickSpeed,
            float skillRating,
            float settledHoldTime,
            float baseFloorRad,
            float skillSpreadRad,
            float spin = 0f)
        {
            float baseInaccuracy = MathF.Max(baseFloorRad, ((100f - skillRating) / 100f) * skillSpreadRad);

            float closestDefDist = 99f;
            float minClosingTime = 99f;
            for (int i = 0; i < oppTeam.Players.Count; i++)
            {
                var opp = oppTeam.Players[i];
                if (opp.IsUnavailable) continue;
                Vector2D diff = kicker.Position - opp.Position;
                float d = diff.Length();
                if (d < closestDefDist) closestDefDist = d;

                if (d < 8.5f && d > 0.05f)
                {
                    Vector2D toKicker = diff / d;
                    float closingRate = MathF.Max(1.5f, opp.Velocity.Dot(toKicker) + 2.0f);
                    float eta = MathF.Max(0f, d - 0.65f) / closingRate;
                    if (eta < minClosingTime) minClosingTime = eta;
                }
            }

            float pressurePenalty = (closestDefDist < 3.0f)
                ? ((3.0f - closestDefDist) / 3.0f) * (skillSpreadRad * 0.58f)
                : 0f;
            float balancePenalty = MathF.Max(0f, (0.85f - kicker.BodyBalance) * (skillSpreadRad * 0.62f));

            float speed = kicker.Velocity.Length();
            float alignmentPenalty = 0f;
            if (speed > 2.0f)
            {
                float dotAlign = (kicker.Velocity / speed).Dot(targetDir);
                alignmentPenalty = MathF.Max(0f, (0.75f - dotAlign) * (speed / 8.5f) * (skillSpreadRad * 0.52f));
            }
            float fatiguePenalty = MathF.Max(0f, (0.70f - (kicker.Energy / 100f)) * (skillSpreadRad * 0.32f));
            Vector2D facingNorm = (kicker.Facing.LengthSquared() > 0.01f) ? kicker.Facing.Normalized() : targetDir;
            float facingDot = facingNorm.Dot(targetDir);
            float facingMisalignPenalty = (facingDot < 0.707f) ? ((0.707f - facingDot) * (skillSpreadRad * 0.85f)) : 0f;

            // Preparation window & calm slowdown reward vs snap-kick rush penalty
            float touchRush = (settledHoldTime < 0.35f) ? ((0.35f - settledHoldTime) / 0.35f) * 0.55f : 0f;
            float presserRush = (minClosingTime < 0.70f) ? ((0.70f - minClosingTime) / 0.70f) * 0.45f : 0f;
            float calmDiscount = (settledHoldTime >= 0.45f && minClosingTime >= 0.75f && speed <= 3.6f) ? 0.58f : 1.0f;
            float timeFactor = (1.0f + touchRush + presserRush) * calmDiscount;

            // Higher kick power introduces scatter unless mitigated by elite technical skill + composure
            float powerExcess = System.Math.Clamp((kickSpeed - 14.0f) / 18.0f, 0f, 1f);
            float skillNorm = System.Math.Clamp(((skillRating * 0.72f + kicker.Attributes.Composure * 0.28f) - 55f) / 40f, 0f, 1f);
            float powerFactor = 1.0f + powerExcess * (1.05f - 0.85f * skillNorm);

            float styleModifier = (spin != 0f) ? 0.55f : 1.0f;
            float totalErrorRad = (baseInaccuracy + pressurePenalty + balancePenalty + alignmentPenalty + fatiguePenalty + facingMisalignPenalty)
                * styleModifier * timeFactor * powerFactor;

            if (kicker.MentalityState.IsCrumbling)
            {
                float crumbleThreshold = ((kicker.Attributes.Composure * 0.40f) + (kicker.Attributes.PressureResistance * 0.40f) + (kicker.Attributes.Determination * 0.20f)) / 100f;
                float crumbleSeverity = System.Math.Clamp(kicker.DynamicPressureIndex - crumbleThreshold, 0f, 1f);
                totalErrorRad *= 1.0f + crumbleSeverity * 2.2f;
            }

            return MathF.Min(0.65f, totalErrorRad);
        }

        private Vector2D ApplyKickScatter(Vector2D idealDir, float maxErrorRad, out float pressureBalanceSum)
        {
            pressureBalanceSum = maxErrorRad;
            if (maxErrorRad <= 0.001f) return idealDir;
            float err = (float)(Rng.NextDouble() * 2.0 - 1.0) * maxErrorRad;
            return idealDir.Rotate(err).Normalized();
        }

        private void ExecuteShot(Player shooter, DecisionResult decision, Team oppTeam)
        {
            float settledHoldTime = shooter.CarrierHoldTime;
            shooter.LastPasserId = -1;
            shooter.State = PlayerState.Shooting;
            float shotPower = decision.Power;
            // Physical follow-through duration & balance recovery (1.10s - 1.50s in real biomechanics)
            float balanceMod = (1.20f - (shooter.Attributes.Balance / 100f) * 0.40f);
            shooter.FollowThroughDuration = MathF.Max(1.10f, (shotPower / 28.0f) * balanceMod * 1.30f);
            shooter.BodyBalance = MathF.Max(0.20f, 1.0f - (shotPower / 28.0f) * 0.60f);
            shooter.ActionCooldown = shooter.FollowThroughDuration;
            shooter.BallControlCooldown = shooter.FollowThroughDuration + 0.85f;
            shooter.CarrierHoldTime = 0f;
            shooter.PlannedHoldDuration = 0f;
            shooter.GkHoldingInHands = false;
            shooter.GkHandsHoldTimer = 0f;
            shooter.DribblePace = DribblePaceState.None;
            shooter.DribbleTouchOffset = shooter.Facing * 0.48f;
            shooter.ShotCooldown = 0.85f;
            _isShotInFlight = true;
            _pendingPasser = null;
            _pendingReceiver = null;

            float xg = (decision.ExpectedGoals > 0f) ? decision.ExpectedGoals : MathF.Min(0.75f, decision.Score * 0.15f);

            if (shooter.TeamId == 0)
            {
                Stats.HomeShots++;
                Stats.HomeExpectedGoals += xg;
            }
            else
            {
                Stats.AwayShots++;
                Stats.AwayExpectedGoals += xg;
            }

            int attGoalSide = (shooter.TeamId == 0) ? HomeTeam.AttackDirection : AwayTeam.AttackDirection;
            Vector2D targetGoalPos = (attGoalSide > 0) ? PitchDimensions.AwayGoalCenter : PitchDimensions.HomeGoalCenter;

            Vector2D idealDir = (decision.TargetPosition - shooter.Position).Normalized();

            float totalErrorRad = ComputeKickAngularErrorRad(
                shooter, oppTeam, idealDir, decision.Power, shooter.Attributes.Finishing,
                settledHoldTime, baseFloorRad: 0.018f, skillSpreadRad: 0.105f, spin: decision.Spin) * 1.15f;
            totalErrorRad = MathF.Min(0.65f, totalErrorRad);
            Vector2D shotDir = ApplyKickScatter(idealDir, totalErrorRad * 0.75f, out _);

            // Height lift when rushed / off-balance
            float heightLift = MathF.Min(0.06f, totalErrorRad * 0.35f) * (float)Rng.NextDouble();
            float shotHeight = decision.Height + heightLift;
            float distShotToGoal = shooter.Position.DistanceTo(targetGoalPos);

            // Classify aerodynamic shot archetype: Knuckleball, Banana Curve, or Dipping Power Shot
            KickType shotKickType = KickType.Ground;
            float shotPowerFinal = decision.Power;
            float shotSpinFinal = decision.Spin;
            float shotPitchSpin = 0f;

            if (distShotToGoal >= 13.0f && MathF.Abs(shotSpinFinal) <= 0.22f)
            {
                shotKickType = KickType.Knuckle;
                shotPowerFinal = MathF.Max(26.2f, shotPowerFinal);
                shotHeight = MathF.Max(1.65f, shotHeight);
                shotSpinFinal = 0.05f;
                shotPitchSpin = 0.0f;
            }
            else if (MathF.Abs(shotSpinFinal) >= 4.0f)
            {
                shotKickType = KickType.Curve;
                shotHeight = MathF.Max(1.25f, shotHeight);
                shotPitchSpin = -3.2f; // Topspin dip at the end of the banana arc
            }
            else if (distShotToGoal >= 11.5f && (shotPowerFinal >= 25.0f || shooter.Attributes.ShotPower >= 76f || shooter.Attributes.HasPlayStyle(PlayStyle.PowerShot)))
            {
                shotKickType = KickType.Power;
                shotPowerFinal = MathF.Max(28.8f, shotPowerFinal);
                shotHeight = MathF.Max(1.80f, shotHeight);
                shotPitchSpin = -5.2f; // Rising laser strike that dips viciously under the crossbar
            }

            Ball.Kick(shotDir, shotPowerFinal, shotHeight, shooter, spin: shotSpinFinal, pitchSpin: shotPitchSpin, kickType: shotKickType);
            // IFAB Law 11: Record offside attackers at instant of shot so rebounds off GK save/post/block penalize gaining an advantage
            _pendingOffside = OffsideChecker.SnapshotOffsidePositions(shooter, oppTeam, Ball.Position, (shooter.TeamId == 0) ? HomeTeam : AwayTeam);

            string styleTag = shotKickType == KickType.Knuckle ? " [KNUCKLEBALL]" :
                              (shotKickType == KickType.Curve || decision.IsMiracle ? " [CURVE SHOT]" :
                              (shotKickType == KickType.Power ? " [POWER SHOT]" : ""));
            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.ShotOnTarget, shooter.TeamId,
                $"SHOT! #{shooter.Number} {shooter.Name} ({shooter.Position.X:F1}m, {shooter.Position.Y:F1}m) strikes at goal ({decision.TargetPosition.X:F1}m, {decision.TargetPosition.Y:F1}m)!{styleTag} (xG: {xg:F2})",
                shooter.Position, shooter));
            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, shooter, "SHOOT", decision.TargetPosition, $"{decision.Reasoning} from ({shooter.Position.X:F1}m, {shooter.Position.Y:F1}m)", xg);
            }
        }

        private void ExecuteCross(Player crosser, DecisionResult decision, Team oppTeam)
        {
            float settledHoldTime = crosser.CarrierHoldTime;
            crosser.LastPasserId = -1;
            crosser.State = PlayerState.Passing;
            crosser.ActionCooldown = 0.35f;
            crosser.BallControlCooldown = 0.45f;
            crosser.CarrierHoldTime = 0f;
            crosser.PlannedHoldDuration = 0f;
            crosser.GkHoldingInHands = false;
            crosser.GkHandsHoldTimer = 0f;
            crosser.DribblePace = DribblePaceState.None;
            crosser.DribbleTouchOffset = crosser.Facing * 0.48f;
            _isShotInFlight = false;
            _pendingPasser = crosser;
            _pendingReceiver = decision.TargetPlayer;

            if (crosser.TeamId == 0) Stats.HomePassesAttempted++;
            else Stats.AwayPassesAttempted++;

            if (decision.TargetPlayer != null)
            {
                decision.TargetPlayer.LastPasserId = crosser.Id;
                Ball.IntendedReceiver = decision.TargetPlayer;
                Ball.TargetPosition = decision.TargetPosition;
                decision.TargetPlayer.TargetPosition = decision.TargetPosition;
                _pendingOffside = OffsideChecker.CheckPassInstant(crosser, decision.TargetPlayer, oppTeam, Ball.Position, (crosser.TeamId == 0) ? HomeTeam : AwayTeam);
            }

            Vector2D rawCrossDelta = decision.TargetPosition - crosser.Position;
            float crossDist = MathF.Max(1.0f, rawCrossDelta.Length());
            Vector2D directCrossDir = rawCrossDelta / crossDist;
            // Compensate aim vector for aerodynamic Magnus curl during flight so whipped/lofted crosses bend ONTO the target instead of drifting wide
            Vector2D compensatedTarget = decision.TargetPosition;
            if (MathF.Abs(decision.Spin) > 0.1f && decision.Power > 5.0f)
            {
                float estFlight = MathUtils.Clamp(crossDist / (decision.Power * 0.79f), 0.35f, 2.2f);
                // Spin decays at 0.982^tick (~0.48 effective average) while speed averages ~0.79x initial launch
                float lateralCurlOffset = 0.5f * decision.Spin * (decision.Power * 0.79f) * Ball.MagnusCoeff * 0.135f * 0.55f * estFlight * estFlight;
                Vector2D perpDir = new Vector2D(-directCrossDir.Y, directCrossDir.X);
                compensatedTarget = decision.TargetPosition - perpDir * lateralCurlOffset;
            }
            Vector2D idealCrossDir = (compensatedTarget - crosser.Position).Normalized();
            float crossErrRad = ComputeKickAngularErrorRad(
                crosser, oppTeam, idealCrossDir, decision.Power, crosser.Attributes.Crossing,
                settledHoldTime, baseFloorRad: 0.008f, skillSpreadRad: 0.036f, spin: decision.Spin);
            Vector2D crossDir = ApplyKickScatter(idealCrossDir, crossErrRad, out _);
            float crossPitchSpin = decision.CrossType switch
            {
                CrossTypology.LoftedFarPost => 1.5f,
                CrossTypology.WhippedCurving => -1.2f,
                _ => 0f
            };
            KickType crossKickType = decision.CrossType switch
            {
                CrossTypology.LoftedFarPost => KickType.Loft,
                CrossTypology.WhippedCurving => KickType.Curve,
                _ => KickType.Ground
            };
            Ball.Kick(crossDir, decision.Power, decision.Height, crosser, spin: decision.Spin, pitchSpin: crossPitchSpin, kickType: crossKickType);
            Ball.IsDeliberateFootPass = true;
            TriggerTransitionVisualBreakout(crosser.TeamId, crosser.Position);

            string receiverStr = (decision.TargetPlayer != null)
                ? $"#{decision.TargetPlayer.Number} {decision.TargetPlayer.Name} ({decision.TargetPlayer.Position.X:F1}m, {decision.TargetPlayer.Position.Y:F1}m)"
                : $"box ({decision.TargetPosition.X:F1}m, {decision.TargetPosition.Y:F1}m)";

            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.PassCompleted, crosser.TeamId,
                $"CROSS! #{crosser.Number} {crosser.Name} ({crosser.Position.X:F1}m, {crosser.Position.Y:F1}m) delivers whipped cross to {receiverStr}",
                crosser.Position, crosser, decision.TargetPlayer));
            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, crosser, "CROSS", decision.TargetPosition,
                    $"Cross from ({crosser.Position.X:F1}m, {crosser.Position.Y:F1}m) into box to {receiverStr}", decision.Score);
            }
        }

        private void ExecutePass(Player passer, DecisionResult decision, Team oppTeam)
        {
            float settledHoldTime = passer.CarrierHoldTime;
            passer.LastPasserId = -1;
            passer.State = PlayerState.Passing;
            passer.ActionCooldown = 0.35f;
            passer.BallControlCooldown = 0.45f;
            passer.CarrierHoldTime = 0f;
            passer.PlannedHoldDuration = 0f;
            passer.GkHoldingInHands = false;
            passer.GkHandsHoldTimer = 0f;
            passer.DribblePace = DribblePaceState.None;
            passer.DribbleTouchOffset = passer.Facing * 0.48f;
            _isShotInFlight = false;
            _shotFlightTime = 0f;
            _pendingPasser = passer;
            _pendingReceiver = decision.TargetPlayer;

            if (decision.Action == ActionType.ThroughBall)
            {
                Ball.IsThroughBall = true;
                Ball.ThroughBallTargetSpace = decision.TargetPosition;
                if (decision.TargetPlayer != null)
                {
                    decision.TargetPlayer.IsSprintLatched = true;
                    decision.TargetPlayer.SprintLatchTarget = decision.TargetPosition;
                    decision.TargetPlayer.State = PlayerState.ChasingBall;
                    decision.TargetPlayer.DribblePace = DribblePaceState.SprintBurst;
                    decision.TargetPlayer.IsMicroShuffling = false;
                    float rDist = decision.TargetPlayer.Position.DistanceTo(decision.TargetPosition);
                    float rSpeed = MathF.Max(6.0f, decision.TargetPlayer.Attributes.GetMaxSprintSpeed());
                    float tRunner = (rDist / rSpeed) + 0.12f;
                    decision.TargetPlayer.SprintLatchTimer = MathF.Max(2.2f, tRunner + 1.15f);
                }
            }
            else
            {
                Ball.IsThroughBall = false;
                Ball.ThroughBallTargetSpace = Vector2D.Zero;
            }

            if (passer.TeamId == 0) Stats.HomePassesAttempted++;
            else Stats.AwayPassesAttempted++;

            if (decision.TargetPlayer != null)
            {
                decision.TargetPlayer.LastPasserId = passer.Id;
                decision.TargetPlayer.BallControlCooldown = 0f;
                decision.TargetPlayer.ActionCooldown = 0f;
                Ball.IntendedReceiver = decision.TargetPlayer;
                Ball.TargetPosition = decision.TargetPosition;
                _pendingOffside = OffsideChecker.CheckPassInstant(passer, decision.TargetPlayer, oppTeam, Ball.Position, (passer.TeamId == 0) ? HomeTeam : AwayTeam);
            }

            Vector2D passDir = (decision.TargetPosition - passer.Position).Normalized();
            float passSkill = (passer.Position.DistanceTo(decision.TargetPosition) >= 22.0f)
                ? passer.Attributes.LongPassing
                : passer.Attributes.ShortPassing;
            float passErrRad = ComputeKickAngularErrorRad(
                passer, oppTeam, passDir, decision.Power, passSkill,
                settledHoldTime, baseFloorRad: 0.004f, skillSpreadRad: 0.022f, spin: decision.Spin);
            passDir = ApplyKickScatter(passDir, passErrRad, out _);
            Ball.Kick(passDir, decision.Power, decision.Height, passer, spin: decision.Spin);
            Ball.IsDeliberateFootPass = true;
            TriggerTransitionVisualBreakout(passer.TeamId, passer.Position);

            if (decision.TargetPlayer != null)
            {
                decision.TargetPlayer.TargetPosition = decision.TargetPosition;
            }

            MatchEventType passEvt = (decision.Action == ActionType.ThroughBall) ? MatchEventType.ThroughBallCompleted : MatchEventType.PassCompleted;
            string passVerb = (decision.Action == ActionType.ThroughBall) ? "threads through ball to" : "passes to";
            float passDist = passer.Position.DistanceTo(decision.TargetPosition);
            string receiverStr = (decision.TargetPlayer != null)
                ? $"#{decision.TargetPlayer.Number} {decision.TargetPlayer.Name} ({decision.TargetPlayer.Position.X:F1}m, {decision.TargetPlayer.Position.Y:F1}m)"
                : $"space ({decision.TargetPosition.X:F1}m, {decision.TargetPosition.Y:F1}m)";
            string trajType = decision.Height > 1.0f ? $"Loft(H:{decision.Height:F1}m)" : "Ground";

            Log.Add(new MatchEvent(Clock.ElapsedSeconds, passEvt, passer.TeamId,
                $"PASS [{trajType}]! #{passer.Number} {passer.Name} ({passer.Position.X:F1}m, {passer.Position.Y:F1}m) {passVerb} {receiverStr} [Dist: {passDist:F1}m, Speed: {decision.Power:F1}m/s]",
                passer.Position, passer, decision.TargetPlayer));

            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, passer, decision.Action.ToString().ToUpperInvariant(),
                    decision.TargetPosition, $"Pass from ({passer.Position.X:F1}m, {passer.Position.Y:F1}m) to {receiverStr} (Score: {decision.Score:F2})", decision.Score);
            }
        }

        private void ExecuteClear(Player defender, DecisionResult decision, Team oppTeam)
        {
            float settledHoldTime = defender.CarrierHoldTime;
            defender.LastPasserId = -1;
            defender.State = PlayerState.Passing;
            defender.ActionCooldown = 0.35f;
            defender.BallControlCooldown = 0.80f;
            defender.CarrierHoldTime = 0f;
            defender.PlannedHoldDuration = 0f;
            defender.GkHoldingInHands = false;
            defender.GkHandsHoldTimer = 0f;
            defender.DribblePace = DribblePaceState.None;
            defender.DribbleTouchOffset = defender.Facing * 0.48f;
            _isShotInFlight = false;
            _pendingPasser = null;

            Vector2D idealClearDir = (decision.TargetPosition - defender.Position).Normalized();
            float clearErrRad = ComputeKickAngularErrorRad(
                defender, oppTeam, idealClearDir, decision.Power, defender.Attributes.LongPassing,
                settledHoldTime, baseFloorRad: 0.018f, skillSpreadRad: 0.075f);
            Vector2D clearDir = ApplyKickScatter(idealClearDir, clearErrRad, out _);
            Ball.Kick(clearDir, decision.Power, decision.Height, defender);

            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.TackleWon, defender.TeamId,
                $"CLEARANCE! #{defender.Number} {defender.Name} ({defender.Position.X:F1}m, {defender.Position.Y:F1}m) clears ball towards ({decision.TargetPosition.X:F1}m, {decision.TargetPosition.Y:F1}m)",
                defender.Position, defender));
            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, defender, "CLEAR", decision.TargetPosition, $"Clearance from ({defender.Position.X:F1}m, {defender.Position.Y:F1}m)");
            }
        }

        public void ExecutePanicClearance(Player defender, Team carrierTeam, Ball ball, System.Random rng)
        {
            float attDir = carrierTeam.AttackDirection;
            float touchlineY = (defender.Position.Y >= 0f) ? 27.5f : -27.5f;
            Vector2D targetPos = new Vector2D(defender.Position.X + attDir * 35.0f, touchlineY);
            Vector2D clearDir = (targetPos - defender.Position).Normalized();
            float power = 24.5f + (float)rng.NextDouble() * 3.4f; // 24.5 to 27.9 m/s
            float vertSpeed = 11.8f + (float)rng.NextDouble() * 2.0f; // Driven clearance arc within test envelope

            defender.LastPasserId = -1;
            defender.State = PlayerState.Passing;
            defender.ActionCooldown = 0.40f;
            defender.BallControlCooldown = 0.85f;
            defender.CarrierHoldTime = 0f;
            defender.PlannedHoldDuration = 0f;
            defender.GkHoldingInHands = false;
            defender.GkHandsHoldTimer = 0f;
            defender.DribblePace = DribblePaceState.None;
            defender.DribbleTouchOffset = defender.Facing * 0.48f;
            _isShotInFlight = false;
            _pendingPasser = null;

            ball.Kick(clearDir, power, vertSpeed, defender);

            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.TackleWon, defender.TeamId,
                $"PANIC CLEARANCE! #{defender.Number} {defender.Name} ({defender.Position.X:F1}m, {defender.Position.Y:F1}m) clears ball towards touchline under swarm [spd: {power:F1}m/s, Vz: {vertSpeed:F1}m/s]",
                defender.Position, defender));
            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, defender, "PANIC_CLEAR", targetPos, $"Panic clearance from ({defender.Position.X:F1}m, {defender.Position.Y:F1}m)");
            }
        }

    }
}
