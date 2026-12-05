namespace Futgol.Engine.AI
{
    using System;
    using System.Collections.Generic;
    using Futgol.Engine.Entities;
    using Futgol.Engine.Math;
    using Futgol.Engine.Pitch;
    using Futgol.Engine.Tactics;
    public static class TacticalMindEngine
    {
        public static Vector2D EvaluateTacticalMind(Player player, Team myTeam, Team oppTeam, Ball ball, Random rng, PlayerMind mind)
        {
            mind.ClearOptions();

            int attackDir = myTeam.AttackDirection;
            Vector2D oppGoal = new(attackDir * PitchDimensions.HalfLength, 0f);
            Vector2D ownGoal = new(-attackDir * PitchDimensions.HalfLength, 0f);

            bool myTeamHasBall = (ball.Owner != null && ball.Owner.TeamId == player.TeamId);
            bool oppTeamHasBall = (ball.Owner != null && ball.Owner.TeamId != player.TeamId);
            Player? carrier = ball.Owner;
            Player? oppCarrier = oppTeamHasBall ? ball.Owner : null;

            // ==========================================
            // 1. ACTIVE BALL CARRIER
            // ==========================================
            if (carrier == player)
            {
                mind.TacticalRoleDescription = "Primary Ball Controller";
                mind.AddOption("Execute Carrier Utility Action", 0.99f, "Direct ball manipulation: Dribble / Pass / Shoot / Clear", true, 0.05f);
                mind.DesiredPosition = player.TargetPosition;
                return player.TargetPosition;
            }

            // ==========================================
            // 2. GOALKEEPER ZONAL MIND
            // ==========================================
            if (player.Role == PlayerRole.GK)
            {
                int gkOwnSide = -myTeam.AttackDirection;
                float distToBallGk = player.Position.DistanceTo(ball.Position);
                bool safeBallGoingOut = InterceptionSolver.IsSafeToLetBallGoOut(ball, myTeam, oppTeam);
                bool canClaimBoxEnemyOrLoose = PitchDimensions.IsInsidePenaltyArea(ball.Position, gkOwnSide)
                    && distToBallGk <= 14.5f
                    && (ball.LastTouchTeamId != player.TeamId || ball.IsDeflectionOrHeader || !ball.IsDeliberateFootPass)
                    && ball.Velocity.LengthSquared() < 256.0f;
                if (ball.Owner == null && !safeBallGoingOut && (distToBallGk <= 3.5f || canClaimBoxEnemyOrLoose) && ball.Height <= 3.20f)
                {
                    Vector2D target = ball.Position;
                    float gkMoveTime = distToBallGk / MathF.Max(4.5f, player.Attributes.GetMaxSprintSpeed());
                    float ballAtTargetT = gkMoveTime;
                    bool isAerial = ball.Height > 1.35f || MathF.Abs(ball.VerticalVelocity) > 1.6f || !ball.IsDeliberateFootPass;
                    if (ball.Velocity.LengthSquared() > 1.0f && isAerial
                        && InterceptionSolver.TryFindGkAerialClaimPoint(player, ball, out Vector2D aerialSpot, out float aerialBallT, out float gkAerialEta, 2.70f, 3.0f))
                    {
                        target = aerialSpot;
                        ballAtTargetT = aerialBallT;
                        gkMoveTime = gkAerialEta;
                    }
                    else if (ball.Velocity.LengthSquared() > 1.0f && InterceptionSolver.TryFindInterception(player, ball, out Vector2D gkIntTarget, out float gkIntT, 2.5f))
                    {
                        target = gkIntTarget;
                        ballAtTargetT = gkIntT;
                        gkMoveTime = gkIntT;
                    }
                    else if (ball.Velocity.LengthSquared() > 1.0f && InterceptionSolver.TryPredictAerialLanding(ball, out Vector2D gkLandPos, out float gkLandT, out _, 2.65f, 3.0f))
                    {
                        target = gkLandPos;
                        ballAtTargetT = gkLandT;
                        float dLand = player.Position.DistanceTo(gkLandPos);
                        gkMoveTime = 0.08f + PlayerAttributes.ComputeMorinArrivalTime(
                            (dLand > 0.05f ? player.Velocity.Dot((gkLandPos - player.Position) / dLand) : 0f),
                            player.Attributes.GetMaxSprintSpeed(),
                            player.Attributes.GetMaxAcceleration(),
                            player.Attributes.GetMaxDeceleration(),
                            MathF.Max(0f, dLand - Ball.PhysicalContactRadius));
                    }

                    bool gkWinsBoxClaim = distToBallGk <= 3.5f && ball.Height <= 2.35f;
                    if (!gkWinsBoxClaim)
                    {
                        gkWinsBoxClaim = true;
                        for (int o = 0; o < oppTeam.Players.Count; o++)
                        {
                            var opp = oppTeam.Players[o];
                            if (opp.IsUnavailable || opp.Role == PlayerRole.GK) continue;
                            float dOpp = opp.Position.DistanceTo(target);
                            if (dOpp > 18.0f) continue;
                            float oppEta = 0.10f + PlayerAttributes.ComputeMorinArrivalTime(
                                (dOpp > 0.05f ? opp.Velocity.Dot((target - opp.Position) / dOpp) : 0f),
                                opp.Attributes.GetMaxSprintSpeed(),
                                opp.Attributes.GetMaxAcceleration(),
                                opp.Attributes.GetMaxDeceleration(),
                                MathF.Max(0f, dOpp - Ball.PhysicalContactRadius));
                            float handsEdge = isAerial ? 0.16f : 0f;
                            bool oppEarlier = oppEta + 0.10f < gkMoveTime && (ball.IntendedReceiver == opp || oppEta <= ballAtTargetT + 0.45f);
                            bool gkLate = gkMoveTime > ballAtTargetT + 0.08f && oppEta <= gkMoveTime + 0.18f - handsEdge;
                            if (oppEarlier || gkLate)
                            {
                                gkWinsBoxClaim = false;
                                break;
                            }
                        }
                    }

                    if (gkWinsBoxClaim)
                    {
                        player.State = PlayerState.ChasingBall;
                        player.DribblePace = DribblePaceState.SprintBurst;
                        player.IsMicroShuffling = false;

                        target = PitchDimensions.ClampToPitch(target, 1.0f);
                        mind.TacticalRoleDescription = "Goalkeeper Loose Ball Claim";
                        mind.AddOption("Chase Loose Ball", 0.99f, "Sprinting to secure loose ball", true, 0.10f, TacticalIntentFlags.PrimaryHunter | TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.AttackingBallOrSpace | TacticalIntentFlags.BypassMicroShuffle);
                        mind.DesiredPosition = target;
                        player.DesiredFacing = (ball.Position - player.Position).Normalized();
                        return target;
                    }
                }

                int ownGoalSide = -myTeam.AttackDirection;
                bool isSweeper = player.Attributes.GkArchetype == GoalkeeperArchetype.SweeperKeeper;

                if (player.HasBall)
                {
                    if (player.GkHoldingInHands)
                    {
                        // Hold steady or step gently well inside 18-yard box; never walk into nearby retreating opponents
                        bool oppCloseFront = false;
                        for (int o = 0; o < oppTeam.Players.Count; o++)
                        {
                            var opp = oppTeam.Players[o];
                            if (!opp.IsUnavailable && opp.Position.DistanceSquaredTo(player.Position) <= 56.25f) // <= 7.5m
                            {
                                oppCloseFront = true;
                                break;
                            }
                        }
                        Vector2D scanPos = oppCloseFront
                            ? player.Position
                            : ownGoal + new Vector2D(-ownGoalSide * 11.5f, MathUtils.Clamp(player.Position.Y, -15.0f, 15.0f));
                        mind.TacticalRoleDescription = "Goalkeeper Scanning In Hands (IFAB 6-Second Rule)";
                        mind.AddOption("In-Hands Scan", 0.99f, "Surveying pitch for open distribution lane", true, 0.20f);
                        mind.DesiredPosition = scanPos;
                        return scanPos;
                    }
                    else
                    {
                        // Ball at feet: can dribble or prepare high kick
                        Vector2D stepOutPos = ownGoal + new Vector2D(-ownGoalSide * 14.0f, 0f);
                        mind.TacticalRoleDescription = "Goalkeeper Live Ball At Feet (Outfield Play)";
                        mind.AddOption("Outfield Play", 0.92f, "Scanning or carrying ball forward", true, 0.15f);
                        mind.DesiredPosition = stepOutPos;
                        return stepOutPos;
                    }
                }

                float ballDistFromGoalXNow = (ball.Position.X - ownGoal.X) * (-ownGoalSide);
                bool teamPassOrClearInFlight = (ball.Owner == null)
                    && (ball.LastTouchTeamId == player.TeamId)
                    && (ball.Velocity.X * ownGoalSide < 4.5f || ballDistFromGoalXNow >= 45.0f);
                bool harmlessBallInEnemyHalf = (ball.Owner == null)
                    && (ballDistFromGoalXNow >= 56.0f)
                    && (ball.Velocity.X * ownGoalSide < 3.0f);

                if (myTeamHasBall || teamPassOrClearInFlight || harmlessBallInEnemyHalf)
                {
                    // Sweeper-Keeper High Line: step outside the penalty box when the team pushes up or controls enemy territory,
                    // staying safely behind the deepest outfield defender to sweep balls over the top without yo-yoing back on every pass.
                    float deepestDefenderDist = 45.0f;
                    for (int t = 0; t < myTeam.Players.Count; t++)
                    {
                        var tm = myTeam.Players[t];
                        if (tm.IsUnavailable || tm.Role == PlayerRole.GK) continue;
                        float distFromGoalX = (tm.Position.X - ownGoal.X) * (-ownGoalSide);
                        if (distFromGoalX < deepestDefenderDist)
                        {
                            deepestDefenderDist = distFromGoalX;
                        }
                    }

                    float maxGkAdvance = isSweeper ? 25.0f : 20.5f;
                    float ballDistFromGoalX = MathF.Max(0f, ballDistFromGoalXNow);
                    float pushRatio = MathUtils.Clamp((ballDistFromGoalX - 24.0f) / 56.0f, 0f, 1f);
                    float targetAdvance = 4.5f + pushRatio * (maxGkAdvance - 4.5f);
                    float safeBehindBackline = MathF.Max(4.5f, deepestDefenderDist - 6.5f);
                    float advanceDist = MathF.Min(maxGkAdvance, MathF.Min(targetAdvance, safeBehindBackline));

                    float lateralOffset = MathUtils.Clamp(ball.Position.Y * 0.12f, -8.0f, 8.0f);
                    Vector2D highLinePos = PitchDimensions.ClampToPitch(
                        ownGoal + new Vector2D(-ownGoalSide * advanceDist, lateralOffset), 2.0f);

                    bool outsideBox = advanceDist > 16.5f;
                    mind.TacticalRoleDescription = outsideBox ? "Sweeper Keeper (High Line)" : "Goalkeeper (High Line Support)";
                    mind.AddOption("High Line Support", 0.90f,
                        outsideBox
                            ? "Holding a high position outside the penalty area to sweep long balls"
                            : "Stepping up inside the penalty area to support possession and sweep clearances",
                        true, 0.15f);
                    mind.DesiredPosition = highLinePos;
                    return highLinePos;
                }
                else
                {
                    float distCarrierToOwnGoal = (oppCarrier != null) ? oppCarrier.Position.DistanceTo(ownGoal) : 999f;
                    float distBallToOwnGoal = ball.Position.DistanceTo(ownGoal);

                    // 0. LOOSE BALL / THROUGH-BALL INTERCEPTION & SWEEP CLEARANCE (Bold when GK beats attackers or ball threatens goal)
                    Player? imminentBoxShooter = null;
                    float minOppArrivalTime = float.MaxValue;
                    bool isSweeperOrAggressive = isSweeper || player.Attributes.HasPlayStyle(PlayStyle.RushOut) || player.Attributes.Bravery >= 76f;
                    float maxSweepRadius = isSweeperOrAggressive ? 34.0f : 28.0f;
                    if (ball.Owner == null && !safeBallGoingOut && distBallToOwnGoal < maxSweepRadius)
                    {
                        bool isAerialCross = ball.Height > 1.35f || MathF.Abs(ball.VerticalVelocity) > 1.6f || !ball.IsDeliberateFootPass;
                        bool hasIntercept = false;
                        Vector2D interceptPos = ball.Position;
                        float interceptTime = 999f;
                        float ballArriveT = 999f;
                        if (isAerialCross && ball.Velocity.LengthSquared() > 1.0f
                            && InterceptionSolver.TryFindGkAerialClaimPoint(player, ball, out Vector2D aerialPos, out float aerialBallT, out float gkMoveT, 2.70f, 3.0f))
                        {
                            hasIntercept = true;
                            interceptPos = aerialPos;
                            ballArriveT = aerialBallT;
                            interceptTime = gkMoveT;
                        }
                        else if (InterceptionSolver.TryFindInterception(player, ball, out Vector2D groundPos, out float groundT) && groundT < 2.8f)
                        {
                            hasIntercept = true;
                            interceptPos = groundPos;
                            ballArriveT = groundT;
                            interceptTime = groundT;
                        }
                        Vector2D racePoint = hasIntercept
                            ? interceptPos
                            : ((ball.TargetPosition != Vector2D.Zero && ball.IntendedReceiver != null && ball.IntendedReceiver.TeamId != player.TeamId)
                                ? ball.TargetPosition
                                : ball.Position);

                        float minOppDistAtRace = 999f;
                        for (int o = 0; o < oppTeam.Players.Count; o++)
                        {
                            var opp = oppTeam.Players[o];
                            if (opp.IsUnavailable || opp.Role == PlayerRole.GK) continue;
                            float dOppGoal = opp.Position.DistanceTo(ownGoal);
                            if (dOppGoal > maxSweepRadius + 4.0f && opp != ball.IntendedReceiver) continue;

                            float dRace = opp.Position.DistanceTo(racePoint);
                            if (dRace < minOppDistAtRace) minOppDistAtRace = dRace;
                            float vAlongRace = (dRace > 0.05f) ? opp.Velocity.Dot((racePoint - opp.Position) / dRace) : 0f;
                            float oppArrival = 0.10f + PlayerAttributes.ComputeMorinArrivalTime(
                                vAlongRace,
                                opp.Attributes.GetMaxSprintSpeed(),
                                opp.Attributes.GetMaxAcceleration(),
                                opp.Attributes.GetMaxDeceleration(),
                                MathF.Max(0f, dRace - Ball.PhysicalContactRadius));

                            if (opp == ball.IntendedReceiver)
                            {
                                oppArrival = MathF.Max(0f, oppArrival - 0.14f);
                            }

                            if (oppArrival < minOppArrivalTime)
                            {
                                minOppArrivalTime = oppArrival;
                                imminentBoxShooter = opp;
                            }
                        }

                        if (hasIntercept)
                        {
                            float distToIntercept = player.Position.DistanceTo(interceptPos);
                            bool withinSweepZone = interceptPos.DistanceTo(ownGoal) < maxSweepRadius && player.Position.DistanceTo(ownGoal) < maxSweepRadius;
                            bool unchallengedNetShot = (ball.Velocity.X * ownGoalSide > 1.8f)
                                && MathF.Abs(interceptPos.Y) <= PitchDimensions.GoalHalfWidth + 0.6f
                                && MathF.Abs(interceptPos.X) >= PitchDimensions.HalfLength - 4.2f
                                && minOppDistAtRace > 2.2f;
                            bool gkBeatsAllOpponents = (interceptTime <= minOppArrivalTime + (isAerialCross ? 0.12f : -0.18f))
                                && (interceptTime <= ballArriveT + 0.08f || interceptTime + 0.16f < minOppArrivalTime);
                            bool canInterceptSafely = (distToIntercept < 28.0f) && withinSweepZone && (gkBeatsAllOpponents || unchallengedNetShot);

                            if (canInterceptSafely)
                            {
                                interceptPos = PitchDimensions.ClampToPitch(interceptPos, 1.0f);
                                bool isOutsideBox = !PitchDimensions.IsInsidePenaltyArea(interceptPos, ownGoalSide);
                                mind.TacticalRoleDescription = isOutsideBox ? "Sweeper Keeper Outside-Box Clearance Rush" : "Goalkeeper Trajectory Intercept & Smother";
                                string sweepLog = isOutsideBox
                                    ? "Rushing outside box to sweep and clear loose ball ahead of attackers"
                                    : "Taking direct route to intercept or clear ball ahead of attackers";
                                mind.AddOption("Intercept & Clear Ball", 0.99f, sweepLog, true, 0.20f, TacticalIntentFlags.GkRushOrSweep | TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.TacticalRun | TacticalIntentFlags.BypassMicroShuffle);
                                mind.DesiredPosition = interceptPos;
                                player.DesiredFacing = (ball.Position - player.Position).Normalized();
                                return interceptPos;
                            }
                        }
                    }

                    // 1. 1v1 BREAKAWAY ANGLE NARROWING & RISK-AWARE SHOT-STOPPING SET
                    Player? threatActor = oppCarrier ?? ((ball.Owner == null && minOppArrivalTime < 2.2f) ? imminentBoxShooter : null);
                    float distThreatToOwnGoal = (threatActor != null) ? threatActor.Position.DistanceTo(ownGoal) : 999f;

                    if (threatActor != null && distThreatToOwnGoal < 30.0f)
                    {
                        Vector2D shooterFocalPos = threatActor.Position;
                        if (oppCarrier == null && ball.TargetPosition != Vector2D.Zero && ball.TargetPosition.DistanceTo(threatActor.Position) < 6.0f)
                        {
                            shooterFocalPos = Vector2D.Lerp(threatActor.Position, ball.TargetPosition, 0.50f);
                        }

                        // Assess multi-attacker cutback / square-pass / containment threat before stepping out to close the angle
                        int openSupportCount = 0;
                        Player? topSupportThreat = null;
                        float bestSupThreatScore = -1f;
                        bool isContainedByDefender = false;
                        Vector2D threatToGoalDir = (ownGoal - shooterFocalPos).Normalized();

                        for (int o = 0; o < oppTeam.Players.Count; o++)
                        {
                            var sup = oppTeam.Players[o];
                            if (sup.IsUnavailable || sup.Role == PlayerRole.GK || sup == threatActor) continue;
                            float supGoalDist = sup.Position.DistanceTo(ownGoal);
                            if (supGoalDist > 24.0f) continue;

                            float closestDefToSup = 999f;
                            for (int d = 0; d < myTeam.Players.Count; d++)
                            {
                                var def = myTeam.Players[d];
                                if (def.IsUnavailable || def.Role == PlayerRole.GK) continue;
                                float dd = def.Position.DistanceTo(sup.Position);
                                if (dd < closestDefToSup) closestDefToSup = dd;
                            }

                            float minDefToPassLane = 999f;
                            for (int d = 0; d < myTeam.Players.Count; d++)
                            {
                                var def = myTeam.Players[d];
                                if (def.IsUnavailable || def.Role == PlayerRole.GK) continue;
                                float dl = MathUtils.DistancePointToSegment(def.Position, shooterFocalPos, sup.Position, out _);
                                if (dl < minDefToPassLane) minDefToPassLane = dl;
                            }

                            bool closerOrLevel = supGoalDist <= distThreatToOwnGoal + 4.5f;
                            if (closestDefToSup >= 2.6f && minDefToPassLane >= 1.5f && closerOrLevel)
                            {
                                openSupportCount++;
                                float supScore = (26.0f - supGoalDist) + closestDefToSup * 2.0f;
                                if (supScore > bestSupThreatScore)
                                {
                                    bestSupThreatScore = supScore;
                                    topSupportThreat = sup;
                                }
                            }
                        }
                        bool hasOpenSupportThreat = openSupportCount >= 1;

                        for (int d = 0; d < myTeam.Players.Count; d++)
                        {
                            var def = myTeam.Players[d];
                            if (def.IsUnavailable || def.Role == PlayerRole.GK) continue;
                            Vector2D rel = def.Position - shooterFocalPos;
                            if (rel.Length() <= 3.6f && rel.Dot(threatToGoalDir) > 0.45f)
                            {
                                isContainedByDefender = true;
                                break;
                            }
                        }

                        // Shade bisector subtly toward unmarked cutback runner in 2v1/multi-attacker danger while covering near post
                        Vector2D angleFocalPos = shooterFocalPos;
                        if (hasOpenSupportThreat && topSupportThreat != null)
                        {
                            float shadeWeight = (openSupportCount >= 2) ? 0.24f : 0.18f;
                            angleFocalPos = Vector2D.Lerp(shooterFocalPos, topSupportThreat.Position, shadeWeight);
                        }

                        Vector2D post1 = ownGoal + new Vector2D(0f, -PitchDimensions.GoalHalfWidth);
                        Vector2D post2 = ownGoal + new Vector2D(0f, PitchDimensions.GoalHalfWidth);
                        Vector2D bisectorDir = ((angleFocalPos - post1).Normalized() + (angleFocalPos - post2).Normalized()).Normalized();
                        if (bisectorDir.LengthSquared() < 0.1f) bisectorDir = (angleFocalPos - ownGoal).Normalized();

                        float focalDist = shooterFocalPos.DistanceTo(ownGoal);
                        bool lowRiskCloseAngle = oppCarrier != null && openSupportCount == 0 && !isContainedByDefender && focalDist >= 10.5f;
                        float setDistance;
                        if (lowRiskCloseAngle)
                        {
                            // Low square-pass risk & uncontained 1v1: step assertively out along bisector to close shooting angle
                            float braveryFactor = (player.Attributes.Bravery + player.Attributes.GkPositioning) / 198f;
                            float rushScale = 0.72f + braveryFactor * 0.30f + (isSweeperOrAggressive ? 0.08f : 0f);
                            float rawAdvance = (focalDist <= 16.5f)
                                ? (3.8f + (focalDist - 10.5f) * 0.22f)
                                : (4.8f + (focalDist - 16.5f) * 0.34f);
                            setDistance = MathUtils.Clamp(rawAdvance * rushScale, 3.8f, 9.8f);
                            if (focalDist <= 16.5f)
                            {
                                setDistance = MathF.Min(setDistance, 5.25f);
                            }
                        }
                        else
                        {
                            // High risk (open cutback runner / 2v1, box scramble, or pass in transit): hold deeper set position to react across goal
                            float maxAdvance = hasOpenSupportThreat
                                ? (openSupportCount >= 2 ? 2.25f : 2.55f)
                                : ((oppCarrier != null) ? (isSweeper ? 3.9f : 3.2f) : 3.0f);
                            setDistance = MathUtils.Clamp(1.65f + (26.0f - focalDist) * 0.055f, 1.60f, maxAdvance);
                        }

                        Vector2D rushPos = ownGoal + bisectorDir * setDistance;
                        rushPos = PitchDimensions.ClampToPenaltyArea(rushPos, ownGoalSide);

                        string roleName = lowRiskCloseAngle
                            ? "Goalkeeper Aggressive Angle Close (Low Risk)"
                            : ((oppCarrier != null) ? (isSweeper ? "Sweeper Keeper (1v1 Angle Set)" : "Shot Stopper (1v1 Set Position)") : "Box Shooter Anticipation Set");
                        string optionLabel = lowRiskCloseAngle ? "Close Shooting Angle" : ((oppCarrier != null) ? "1v1 Angle Set & Guard" : "Anticipate Box Shooter Set Position");
                        string rationale = lowRiskCloseAngle
                            ? $"Closing shooting angle ({setDistance:F1}m off line) on isolated attacker at {focalDist:F1}m"
                            : (hasOpenSupportThreat ? "Holding conservative set angle due to unmarked square-pass threat" : "Holding set position on goal-mouth bisector against imminent shooter");
                        TacticalIntentFlags setFlags = (lowRiskCloseAngle && setDistance >= 5.0f)
                            ? (TacticalIntentFlags.GkRushOrSweep | TacticalIntentFlags.TacticalRun)
                            : TacticalIntentFlags.None;
                        mind.TacticalRoleDescription = roleName;
                        mind.AddOption(optionLabel, 0.96f, rationale, true, 0.15f, setFlags);
                        mind.DesiredPosition = rushPos;
                        player.DesiredFacing = (shooterFocalPos - player.Position).Normalized();
                        return rushPos;
                    }
                    else
                    {
                        // 2. SETTLED SHOT-STOPPING ANGLE BISECTOR (Dynamic positioning between ball and goal posts)
                        Vector2D post1 = ownGoal + new Vector2D(0f, -PitchDimensions.GoalHalfWidth);
                        Vector2D post2 = ownGoal + new Vector2D(0f, PitchDimensions.GoalHalfWidth);
                        Vector2D bisectorDir = ((ball.Position - post1).Normalized() + (ball.Position - post2).Normalized()).Normalized();
                        if (bisectorDir.LengthSquared() < 0.1f) bisectorDir = (ball.Position - ownGoal).Normalized();

                        // Advance smoothly behind defensive line when ball is harmlessly deep in opponent half, otherwise hold 2.4-4.1m bisector
                        float guardDist = (distBallToOwnGoal > 56.0f && ball.Velocity.X * ownGoalSide < 3.0f)
                            ? MathF.Min(9.5f, 3.8f + (distBallToOwnGoal - 56.0f) * 0.14f)
                            : (2.4f + MathF.Min(1.7f, MathF.Max(0f, (35.0f - distBallToOwnGoal) * 0.075f)));
                        Vector2D guardPos = ownGoal + bisectorDir * guardDist;
                        guardPos = PitchDimensions.ClampToPenaltyArea(guardPos, ownGoalSide);

                        mind.TacticalRoleDescription = "Shot Angle Positioning";
                        mind.AddOption("Shot Angle Positioning", 0.88f, "Positioning on shot line to cover near and far posts", true, 0.10f);
                        mind.DesiredPosition = guardPos;
                        player.DesiredFacing = (ball.Position - player.Position).Normalized();
                        return guardPos;
                    }
                }
            }

            // ==========================================
            // 3. LOOSE BALL / PASS IN TRANSIT RECOVERY & INTENDED RECEIVER MIND
            // ==========================================
            if (ball.Owner == null)
            {
                // 0. INTENDED PASS RECEIVER: ALWAYS ATTACK AND MEET THE INCOMING PASS (CUT OFF ENEMIES, NEVER BACK AWAY!)
                if (ball.IntendedReceiver == player && (ball.LastTouchTeamId == -1 || ball.LastTouchTeamId == player.TeamId))
                {
                    player.IsMicroShuffling = false;

                    Vector2D attackVec = new Vector2D(attackDir, 0f);
                    bool ballMoving = ball.Velocity.LengthSquared() > 1.0f;
                    Vector2D ballDir = ballMoving
                        ? ball.Velocity.Normalized()
                        : ((player.Position - ball.Position).LengthSquared() > 0.25f ? (player.Position - ball.Position).Normalized() : attackVec);

                    float liveRayLen = ballMoving
                        ? MathUtils.Clamp(ball.Velocity.Length() * 2.4f, 12.0f, 38.0f)
                        : MathF.Max(8.0f, player.Position.DistanceTo(ball.Position) + 4.0f);
                    Vector2D livePassEnd = PitchDimensions.ClampToPitch(ball.Position + ballDir * liveRayLen, 0.5f);

                    bool isForwardLeadPass = ball.IsThroughBall
                        || (ball.TargetPosition == Vector2D.Zero && player.Velocity.Dot(attackVec) > 1.5f && (player.Position.X - ball.Position.X) * attackDir > 1.0f);

                    bool isAirbornePass = ball.Height > 1.25f || MathF.Abs(ball.VerticalVelocity) > 1.8f;
                    float receiverMaxReachH = MathUtils.Clamp((player.HeightCm / 100f) + 0.35f, 1.80f, 2.35f);
                    float distReceiverToBall = player.Position.DistanceTo(ball.Position);
                    bool ballNotMovingAway = (ball.Position - player.Position).Dot(ball.Velocity) <= 0.5f;
                    bool isSlowGroundPassClose = !ball.IsThroughBall && ball.Height <= 1.50f
                        && ballNotMovingAway
                        && ball.Velocity.LengthSquared() <= 20.25f && distReceiverToBall <= 6.5f;
                    Vector2D nominalTarget = ball.Position;
                    if (player.IsSprintLatched && ball.IsThroughBall && !ballMoving && player.SprintLatchTarget != Vector2D.Zero)
                    {
                        nominalTarget = player.SprintLatchTarget;
                    }
                    else if (isSlowGroundPassClose)
                    {
                        nominalTarget = ball.Position + ball.Velocity * MathF.Min(0.18f, distReceiverToBall / 14.0f);
                    }
                    else if (isAirbornePass && InterceptionSolver.TryPredictAerialLanding(ball, out Vector2D aerialLanding, out float _, out bool _, maxTargetHeight: receiverMaxReachH, maxPredictionSeconds: 5.2f))
                    {
                        nominalTarget = PitchDimensions.ClampToPitch(aerialLanding, 0.8f);
                    }
                    else if (isForwardLeadPass)
                    {
                        // Lead pass or through ball into forward space: drive onto intercept along live flight path
                        Vector2D fallbackIntercept = Vector2D.Zero;
                        if (InterceptionSolver.TryFindForwardInterception(player, ball, attackDir, out Vector2D targetIntercept, out float _, maxPredictionSeconds: 5.5f))
                        {
                            nominalTarget = targetIntercept;
                        }
                        else if (InterceptionSolver.TryFindInterception(player, ball, out fallbackIntercept, out float fallbackTime, maxPredictionSeconds: 5.5f) && fallbackTime < 5.5f)
                        {
                            // Pass fell slightly short/level with runner: never overshoot away from the ball
                            nominalTarget = fallbackIntercept;
                        }
                        else if (ballMoving && fallbackIntercept != Vector2D.Zero)
                        {
                            nominalTarget = fallbackIntercept;
                        }
                        else if (ball.ThroughBallTargetSpace != Vector2D.Zero && ball.ThroughBallTargetSpace.DistanceTo(ball.Position) < 4.0f)
                        {
                            nominalTarget = ball.ThroughBallTargetSpace;
                        }
                        else
                        {
                            InterceptionSolver.PredictBallState(ball, 0.55f, out nominalTarget, out _, out _, out _);
                        }

                        if (ball.IsThroughBall)
                        {
                            player.State = PlayerState.ChasingBall;
                            player.DribblePace = DribblePaceState.SprintBurst;
                        }
                    }
                    else
                    {
                        Vector2D targetIntercept = Vector2D.Zero;
                        if (InterceptionSolver.TryFindInterception(player, ball, out targetIntercept, out float interceptTime, maxPredictionSeconds: 5.0f) && interceptTime < 5.0f)
                        {
                            nominalTarget = targetIntercept;
                            if (ballMoving)
                            {
                                MathUtils.DistancePointToSegment(player.Position, ball.Position, livePassEnd, out Vector2D closestOnLiveRay);
                                float lateralToLane = player.Position.DistanceTo(closestOnLiveRay);
                                float corridorAlong = (closestOnLiveRay - ball.Position).Dot(ballDir);
                                float jumpBeyondCorridor = (targetIntercept - closestOnLiveRay).Dot(ballDir);
                                if (corridorAlong > 0.5f && lateralToLane <= 2.4f && jumpBeyondCorridor > 1.8f)
                                {
                                    float ballSpdAlong = MathF.Max(4.0f, ball.Velocity.Length() * MathF.Exp(-0.022f * corridorAlong));
                                    float tBallAtClosest = corridorAlong / ballSpdAlong;
                                    float tRecAtClosest = lateralToLane / MathF.Max(4.5f, player.Attributes.GetMaxSprintSpeed());
                                    if (tBallAtClosest >= tRecAtClosest - 0.08f)
                                    {
                                        // Receiver is right alongside the incoming corridor and arrives in time: step cleanly onto ball path
                                        nominalTarget = closestOnLiveRay;
                                    }
                                }
                            }
                        }
                        else if (ballMoving && ball.Velocity.LengthSquared() > 16.0f && targetIntercept != Vector2D.Zero)
                        {
                            nominalTarget = targetIntercept;
                        }
                        else if (ballMoving)
                        {
                            // Step perpendicular onto the live pass corridor instead of chasing the trailing ball position
                            MathUtils.DistancePointToSegment(player.Position, ball.Position, livePassEnd, out Vector2D closestOnLiveRay);
                            nominalTarget = closestOnLiveRay;
                        }
                        else
                        {
                            nominalTarget = ball.Position;
                        }
                    }

                    // Dynamic Closing Threat Detection along ACTUAL live ball trajectory
                    Vector2D passEnd = ballMoving ? livePassEnd : nominalTarget;
                    if (!ballMoving && ball.TargetPosition != Vector2D.Zero && (ball.TargetPosition - ball.Position).LengthSquared() > 1.0f)
                    {
                        passEnd = ball.TargetPosition;
                    }

                    bool isTargetedGroundPass = !ball.IsThroughBall && ball.TargetPosition != Vector2D.Zero;
                    Vector2D raySeg = passEnd - ball.Position;
                    Vector2D rayDir = raySeg.LengthSquared() > 0.25f ? raySeg.Normalized() : ballDir;
                    float receiverEndProj = MathF.Max(MathF.Max((nominalTarget - ball.Position).Dot(rayDir), (player.Position - ball.Position).Dot(rayDir)), 4.0f);

                    bool threatActive = false;
                    float minTDef = float.MaxValue;
                    float t_rec_for_threat = 0f;
                    Vector2D threatInterceptPoint = nominalTarget;

                    foreach (var opp in oppTeam.Players)
                    {
                        if (isAirbornePass) break; // Airborne crosses fly above blockers; track true landing zone cleanly without upstream yank
                        if (opp.Role == PlayerRole.GK) continue;

                        float distOppToTraj = MathUtils.DistancePointToSegment(opp.Position, ball.Position, passEnd, out Vector2D closestOnTraj);
                        if (distOppToTraj <= 6.25f)
                        {
                            float alongProj = (closestOnTraj - ball.Position).Dot(rayDir);
                            float maxThreatProj = isTargetedGroundPass
                                ? MathF.Max(receiverEndProj + 2.0f, (ball.TargetPosition - ball.Position).Dot(rayDir) + 2.0f)
                                : (receiverEndProj + 8.5f);
                            if (ballMoving && alongProj > maxThreatProj)
                            {
                                continue; // Defender is downstream beyond the receiver's catch point
                            }

                            float ballSpd = ball.Velocity.Length();
                            float estBallAtOpp = ballMoving ? (alongProj / MathF.Max(5.5f, ballSpd * MathF.Exp(-0.022f * MathF.Max(0f, alongProj)))) : 999f;

                            Vector2D toTraj = closestOnTraj - opp.Position;
                            Vector2D toTrajNorm = (toTraj.LengthSquared() > 0.01f) ? toTraj.Normalized() : opp.Facing;
                            float oppFacingDot = (opp.Facing.LengthSquared() > 0.01f) ? opp.Facing.Dot(toTrajNorm) : 0f;
                            float oppReaction = (oppFacingDot < 0.20f) ? 0.25f : 0.10f;
                            float oppSpeed = MathF.Max(1.0f, opp.Attributes.GetMaxSprintSpeed());
                            float reachDist = MathF.Max(0f, distOppToTraj - 0.70f);
                            float oppVAlong = opp.Velocity.Dot(toTrajNorm);
                            float t_def = isTargetedGroundPass
                                ? (oppReaction + PlayerAttributes.ComputeMorinArrivalTime(
                                    oppVAlong, oppSpeed, opp.Attributes.GetMaxAcceleration(), opp.Attributes.GetMaxDeceleration(), reachDist))
                                : (oppReaction + (reachDist / oppSpeed));

                            // Ignore defenders who cannot plausibly reach the ball corridor before the ball clears them
                            float maxBallSlack = isTargetedGroundPass
                                ? ((alongProj < 3.5f) ? 0.05f : 0.12f)
                                : ((alongProj < 3.5f) ? 0.08f : 0.35f);
                            if (ballMoving && player.Position.DistanceTo(ball.Position) > 3.5f && (alongProj < 1.2f || t_def > estBallAtOpp + maxBallSlack))
                            {
                                continue;
                            }

                            Vector2D recToTraj = closestOnTraj - player.Position;
                            float distRecToTraj = recToTraj.Length();
                            float recSpeed = MathF.Max(5.0f, player.Attributes.GetMaxSprintSpeed());
                            float recReachDist = MathF.Max(0f, distRecToTraj - Ball.PhysicalContactRadius);
                            float recVAlong = (distRecToTraj > 0.05f) ? player.Velocity.Dot(recToTraj / distRecToTraj) : player.Velocity.Length();
                            float t_rec = isTargetedGroundPass
                                ? (0.08f + PlayerAttributes.ComputeMorinArrivalTime(
                                    recVAlong, recSpeed, player.Attributes.GetMaxAcceleration(), player.Attributes.GetMaxDeceleration(), recReachDist))
                                : (distRecToTraj / recSpeed);

                            float threatMargin = isTargetedGroundPass ? 0.22f : 0.55f;
                            if (t_def <= t_rec + threatMargin)
                            {
                                threatActive = true;
                                if (t_def < minTDef)
                                {
                                    minTDef = t_def;
                                    t_rec_for_threat = t_rec;
                                    threatInterceptPoint = closestOnTraj;
                                }
                            }
                        }
                    }

                    // Threat-Aware Cut-Off Formulation: attack the earliest point UPSTREAM of enemy intercept, never backing behind defender!
                    Vector2D meetPos = nominalTarget;
                    if (threatActive)
                    {
                        player.State = PlayerState.ChasingBall;
                        player.DribblePace = DribblePaceState.SprintBurst;
                        if (ball.Velocity.LengthSquared() >= 0.04f && player.Position.DistanceTo(ball.Position) > Ball.PhysicalContactRadius)
                        {
                            player.IsSprintLatched = true;
                        }

                        float threatProj = MathF.Max(0.55f, (threatInterceptPoint - ball.Position).Dot(rayDir));
                        float nominalProj = MathF.Max(0.55f, (nominalTarget - ball.Position).Dot(rayDir));
                        float playerProj = (player.Position - ball.Position).Dot(rayDir);

                        bool hasDirectIntercept = InterceptionSolver.TryFindInterception(player, ball, out Vector2D threatDirectIntercept, out float threatDirectTime)
                            && threatDirectTime < 3.2f;
                        float directProj = hasDirectIntercept ? (threatDirectIntercept - ball.Position).Dot(rayDir) : float.MaxValue;

                        // Accept direct physics intercept ONLY if it beats the defender upstream or wins clearly on time
                        if (hasDirectIntercept && (directProj <= threatProj - 0.50f || threatDirectTime <= minTDef - 0.12f))
                        {
                            meetPos = threatDirectIntercept;
                        }
                        else
                        {
                            // Cut across IN FRONT of the defender toward the ball without yanking receiver 5m off target
                            float safeCutLead = MathUtils.Clamp(0.95f + MathF.Max(0f, t_rec_for_threat - minTDef) * 1.8f, 0.95f, 2.5f);
                            float refUpstreamProj = MathF.Min(nominalProj, threatProj);
                            float upstreamProj = MathF.Max(0.55f, refUpstreamProj - safeCutLead);

                            // If receiver is currently downstream of threat, charge upstream onto [0.55m .. threatProj - 0.8m];
                            // avoid backing behind nominal/upstream past what wins the lane
                            if (playerProj < upstreamProj && playerProj >= 0.35f)
                            {
                                upstreamProj = MathF.Min(threatProj - 0.70f, playerProj + MathF.Max(0.5f, (threatProj - playerProj) * 0.45f));
                            }
                            upstreamProj = MathF.Max(0.55f, MathF.Min(upstreamProj, threatProj - 0.55f));
                            meetPos = PitchDimensions.ClampToPitch(ball.Position + rayDir * upstreamProj, 1.0f);
                        }

                        // Ensure forward-pass safety margin against trailing defenders without pushing receiver downstream past the threat
                        if (nominalTarget.X * attackDir > 5.0f &&
                            (nominalTarget.X - meetPos.X) * attackDir < 2.0f &&
                            (ball.Position.X - player.Position.X) * attackDir < -1.5f)
                        {
                            float cappedProj = MathF.Min(
                                MathF.Max(0.55f, nominalProj - 2.25f),
                                MathF.Max(0.55f, threatProj - 0.65f));
                            Vector2D pulledPos = ball.Position + rayDir * cappedProj;
                            // Only pull toward the ball (never move receiver further away from ball when they are already closer than nominal - 2.25m)
                            if (pulledPos.DistanceSquaredTo(ball.Position) <= player.Position.DistanceSquaredTo(ball.Position) + 4.0f)
                            {
                                meetPos = pulledPos;
                            }
                        }

                        meetPos = PitchDimensions.ClampToPitch(meetPos, 1.0f);

                        if (!ball.IsThroughBall || ball.ThroughBallTargetSpace == Vector2D.Zero)
                        {
                            player.SprintLatchTarget = meetPos;
                            player.TargetPosition = meetPos;
                        }
                    }
                    else
                    {
                        meetPos = nominalTarget;
                    }

                    // Proactive 35-degree body shielding and facing (AC-3.1 / Section 6.2)
                    Vector2D toBall = (ball.Position - player.Position).Normalized();
                    if (toBall.LengthSquared() < 0.01f) toBall = player.Facing;

                    Player? nearestDef = null;
                    float minDefDist = 3.0f;
                    foreach (var opp in oppTeam.Players)
                    {
                        if (opp.Role == PlayerRole.GK) continue;
                        float d = player.Position.DistanceTo(opp.Position);
                        if (d < minDefDist)
                        {
                            minDefDist = d;
                            nearestDef = opp;
                        }
                    }

                    if (nearestDef != null)
                    {
                        Vector2D toDef = (nearestDef.Position - player.Position).Normalized();
                        if (toDef.LengthSquared() > 0.01f)
                        {
                            player.DesiredFacing = Vector2D.Lerp(toBall, -toDef, 0.35f).Normalized();
                        }
                        else
                        {
                            player.DesiredFacing = toBall;
                        }
                    }
                    else
                    {
                        player.DesiredFacing = isForwardLeadPass ? (meetPos - player.Position).Normalized() : toBall;
                    }

                    meetPos = PitchDimensions.ClampToPitch(meetPos, 1.0f);
                    mind.TacticalRoleDescription = "Active Pass Receiver";
                    mind.AddOption("Meet Incoming Pass", 0.99f, "Sprinting forward to meet incoming pass before opponent challenges", true, 0.10f, TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.AttackingBallOrSpace | TacticalIntentFlags.BypassMicroShuffle);
                    mind.DesiredPosition = meetPos;
                    return meetPos;
                }

                // URGENT OFFSIDE RECOVERY IN LOOSE PLAY: Any outfielder caught ahead of ball + 2nd-last defender once play has a touch must sprint back onside!
                float playerDepth = player.Position.X * attackDir;
                float ballDepth = ball.Position.X * attackDir;
                float distToBallSq = player.Position.DistanceSquaredTo(ball.Position);
                if (player.Role != PlayerRole.GK && ball.LastTouchTeamId != -1 && ball.IntendedReceiver != player && distToBallSq > 6.25f && playerDepth > 0.05f && playerDepth > ballDepth + 0.05f)
                {
                    float oppDefLineX = FindOpponentOffsideLineX(oppTeam, attackDir);
                    float offsideDelta = playerDepth - (oppDefLineX * attackDir);
                    if (offsideDelta > -0.10f)
                    {
                        Vector2D retreatTarget = new Vector2D(oppDefLineX - (attackDir * 2.25f), player.Position.Y);
                        retreatTarget = PitchDimensions.ClampToPitch(retreatTarget, 1.5f);
                        TacticalIntentFlags offsideFlags = (offsideDelta > 0.35f)
                            ? (TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.OffsideRecovery | TacticalIntentFlags.TacticalRun)
                            : (TacticalIntentFlags.OffsideRecovery | TacticalIntentFlags.TacticalRun);
                        mind.TacticalRoleDescription = "Offside Recovery Sprinter";
                        mind.AddOption("Offside Recovery Sprint", 0.99f, "Sprinting urgently back onside behind opponent defensive line", true, 0.05f, offsideFlags);
                        mind.DesiredPosition = retreatTarget;
                        player.DesiredFacing = new Vector2D(-attackDir, 0f);
                        return retreatTarget;
                    }
                }

                float distToBall = MathF.Sqrt(player.Position.DistanceSquaredTo(ball.Position));
                float distToTrajectory = float.MaxValue;
                if (ball.Velocity.LengthSquared() > 2.25f)
                {
                    Vector2D trajEnd = ball.Position + ball.Velocity * 2.0f;
                    float trajDistSq = MathUtils.DistanceSquaredPointToSegment(player.Position, ball.Position, trajEnd, out _);
                    distToTrajectory = MathF.Sqrt(trajDistSq);
                }

                bool isBallMoving = ball.Velocity.LengthSquared() > 0.25f;
                bool isIncomingTowardPlayer = isBallMoving && distToBall <= 14.0f &&
                    ball.Velocity.Normalized().Dot((player.Position - ball.Position).Normalized()) > 0.35f;
                bool isNearBallZone = distToBall <= 6.0f
                    || (ball.Velocity.LengthSquared() > 2.25f && distToTrajectory <= 6.0f)
                    || isIncomingTowardPlayer;
                if (isNearBallZone)
                {
                    player.IsMicroShuffling = false;
                }

                // Rank ALL outfield teammates deterministically by effective pursuit / intercept time
                // so only ONE primary hunter attacks the ball while secondary defenders stagger into containment.
                int myPlayerCount = myTeam.Players.Count;
                var rankedTeammates = GetOrComputeLooseBallRanking(myTeam, oppTeam, ball);

                int rank = -1;
                for (int i = 0; i < rankedTeammates.Count; i++)
                {
                    if (rankedTeammates[i].Player == player)
                    {
                        rank = i;
                        break;
                    }
                }
                if (rank < 0) rank = rankedTeammates.Count;
                Player? primaryHunter = (rankedTeammates.Count > 0) ? rankedTeammates[0].Player : null;

                float ballDepthInAttack = ball.Position.X * attackDir;
                bool isOpponentThreateningBall = (ball.LastTouchTeamId != player.TeamId && ball.LastTouchTeamId != -1) &&
                    (ballDepthInAttack < -2.0f || ball.Velocity.X * attackDir < -2.0f ||
                    (ball.ThroughBallTargetSpace != Vector2D.Zero && ball.ThroughBallTargetSpace.X * attackDir < 0f));

                // Break micro-shuffling lock for primary hunter on moving balls or threatening opponent through-balls
                if ((rank == 0 && isBallMoving && distToBall <= 18.0f) ||
                    (isOpponentThreateningBall && ball.Velocity.LengthSquared() > 2.0f && distToBall <= 26.0f))
                {
                    player.IsMicroShuffling = false;
                }

                // Goalkeeper priority gate inside defending penalty box (only yield if GK safely beats any opponent)
                Player? gk = null;
                for (int i = 0; i < myPlayerCount; i++)
                {
                    if (myTeam.Players[i].Role == PlayerRole.GK) { gk = myTeam.Players[i]; break; }
                }
                bool isDefendingBox = (player.Position.X * attackDir < -(PitchDimensions.HalfLength - 16.5f)) && MathF.Abs(player.Position.Y) <= 20.16f;
                float gkDistBall = (gk != null) ? gk.Position.DistanceTo(ball.Position) : 999f;
                float minOppBallDist = 999f;
                for (int o = 0; o < oppTeam.Players.Count; o++)
                {
                    float od = oppTeam.Players[o].Position.DistanceTo(ball.Position);
                    if (od < minOppBallDist) minOppBallDist = od;
                }
                bool gkCanGather = gk != null && (gk.IsClaimingBoxBall || (isDefendingBox && gkDistBall <= 7.5f && (gkDistBall + 1.2f < distToBall) && (minOppBallDist > gkDistBall + 1.5f)));
                bool keeperCalledBoxBall = gk != null
                    && player.Role != PlayerRole.GK
                    && (gk.IsClaimingBoxBall || gkCanGather)
                    && PitchDimensions.IsInsidePenaltyArea(ball.Position, -attackDir)
                    && (ball.LastTouchTeamId != player.TeamId || ball.IsDeflectionOrHeader || !ball.IsDeliberateFootPass);

                if (keeperCalledBoxBall && (isNearBallZone || distToBall <= 10.5f || PitchDimensions.IsInsidePenaltyArea(player.Position, -attackDir)))
                {
                    player.ReleaseSprintLatch();
                    float screenLatSign = (player.HomePosition.Y >= 0f) ? 1.0f : -1.0f;
                    // Clear GK's path and hold goal-side screening position outside the immediate claim corridor
                    Vector2D awayFromBall = (player.Position - ball.Position).LengthSquared() > 0.25f
                        ? (player.Position - ball.Position).Normalized()
                        : new Vector2D(attackDir, screenLatSign).Normalized();
                    Vector2D screenBase = (distToBall < 4.5f)
                        ? ball.Position + awayFromBall * 4.5f
                        : Vector2D.Lerp(ball.Position, ownGoal, 0.45f) + new Vector2D(0f, screenLatSign * System.Math.Max(1.8f, rank * 1.4f));
                    Vector2D screenPos = PitchDimensions.ClampToPitch(screenBase, 1.5f);
                    mind.TacticalRoleDescription = "Keeper's Ball Yield & Screen";
                    mind.AddOption("Yield to Keeper Claim", 0.96f, "Clearing box space and screening attackers while GK claims ball", true, 0.12f, TacticalIntentFlags.BypassMicroShuffle);
                    mind.DesiredPosition = screenPos;
                    player.DesiredFacing = (ball.Position - player.Position).Normalized();
                    return screenPos;
                }

                // Opportunistic & Primary Loose-Ball Claim:
                // Never ignore a nearby free ball when healthy on-side teammate is closer or primary hunter is incapacitated/overshooting
                bool primaryIncapacitated = primaryHunter == null
                    || primaryHunter.BallControlCooldown > 0.05f
                    || primaryHunter.FollowThroughDuration > 0f
                    || primaryHunter.StunDuration > 0f
                    || primaryHunter.Position.DistanceTo(ball.Position) > distToBall + 0.35f
                    || (primaryHunter.Velocity.LengthSquared() > 4.0f && primaryHunter.Velocity.Normalized().Dot((ball.Position - primaryHunter.Position).Normalized()) < -0.15f);
                bool oppThreatensImmediate = minOppBallDist <= 4.0f && (primaryHunter == null || primaryHunter.Position.DistanceTo(ball.Position) > 1.8f);
                bool safeBallGoingOut = InterceptionSolver.IsSafeToLetBallGoOut(ball, myTeam, oppTeam);
                bool isIncomingLooseRoll = ball.Velocity.LengthSquared() > 0.64f
                    && distToBall <= 4.5f
                    && isIncomingTowardPlayer
                    && distToTrajectory <= 1.4f
                    && (primaryHunter == null || primaryHunter.Position.DistanceTo(ball.Position) > distToBall - 0.5f);
                bool ballForPlayerOrStalled = (ball.IntendedReceiver == null || ball.IntendedReceiver == player)
                    || (ball.Velocity.LengthSquared() <= 16.0f && ball.LastTouchTeamId == player.TeamId
                        && (primaryHunter == null || primaryHunter.Position.DistanceTo(ball.Position) > distToBall - 0.15f));
                bool canOpportunisticClaim = !safeBallGoingOut
                    && player.Role != PlayerRole.GK
                    && player.BallControlCooldown <= 0.03f
                    && player.FollowThroughDuration <= 0f
                    && player.StunDuration <= 0f
                    && distToBall <= 4.2f
                    && ballForPlayerOrStalled
                    && (rank == 0
                        || isIncomingLooseRoll
                        || (rank <= 2 && distToBall <= 3.8f && (primaryIncapacitated || oppThreatensImmediate)));

                // 0. AERIAL LANDING ZONE CONTEST: Both teams converge on the predicted landing coordinate to battle for headers/control
                bool isBallAirborne = ball.Height > 0.95f || ball.VerticalVelocity > 1.8f;
                if (!safeBallGoingOut && player.Role != PlayerRole.GK && isBallAirborne &&
                    InterceptionSolver.TryPredictAerialLanding(ball, out Vector2D aerialSpot, out float aerialTime, out bool aerialExits, maxTargetHeight: 1.65f, maxPredictionSeconds: 5.2f) &&
                    !aerialExits)
                {
                    float myLandingDistSq = player.Position.DistanceSquaredTo(aerialSpot);
                    bool isClosestToLanding = myLandingDistSq <= 36.0f * 36.0f;
                    if (isClosestToLanding)
                    {
                        for (int i = 0; i < myPlayerCount; i++)
                        {
                            var tm = myTeam.Players[i];
                            if (tm == player || tm.IsUnavailable || tm.Role == PlayerRole.GK) continue;
                            if (tm.BallControlCooldown > 0.08f || tm.FollowThroughDuration > 0f || tm.StunDuration > 0f || tm.ProneRecoveryTimer > 0f) continue;
                            float tmDistSq = tm.Position.DistanceSquaredTo(aerialSpot);
                            if (tmDistSq + 0.35f < myLandingDistSq)
                            {
                                isClosestToLanding = false;
                                break;
                            }
                        }
                    }

                    if (isClosestToLanding)
                    {
                        bool urgentAerialSprint = (aerialSpot.DistanceTo(player.Position) <= 14.0f) || (aerialTime <= 2.2f) || isOpponentThreateningBall;
                        player.State = urgentAerialSprint ? PlayerState.ChasingBall : PlayerState.MovingToPosition;
                        player.DribblePace = urgentAerialSprint ? DribblePaceState.SprintBurst : DribblePaceState.Cruising;
                        player.IsMicroShuffling = false;
                        // Defending side takes slight goal-side shoulder leverage at the landing spot; attacking side attacks the exact drop point
                        Vector2D duelOffset = (ball.LastTouchTeamId != player.TeamId && ball.LastTouchTeamId != -1)
                            ? ((ownGoal - aerialSpot).LengthSquared() > 1.0f ? (ownGoal - aerialSpot).Normalized() * 0.30f : Vector2D.Zero)
                            : Vector2D.Zero;
                        Vector2D contestPos = PitchDimensions.ClampToPitch(aerialSpot + duelOffset, 0.6f);
                        mind.TacticalRoleDescription = "Aerial Landing Contester";
                        mind.AddOption("Contest Aerial Landing Spot", 0.99f, $"Fighting for predicted drop zone ({aerialSpot.X:F1}m, {aerialSpot.Y:F1}m) in {aerialTime:F2}s", true, 0.10f,
                            urgentAerialSprint
                                ? (TacticalIntentFlags.PrimaryHunter | TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.AttackingBallOrSpace | TacticalIntentFlags.BypassMicroShuffle)
                                : (TacticalIntentFlags.PrimaryHunter | TacticalIntentFlags.TacticalRun | TacticalIntentFlags.BypassMicroShuffle));
                        mind.DesiredPosition = contestPos;
                        player.DesiredFacing = (aerialSpot - player.Position).LengthSquared() > 0.25f
                            ? (aerialSpot - player.Position).Normalized()
                            : (ball.Position - player.Position).Normalized();
                        return contestPos;
                    }
                }

                if (canOpportunisticClaim && ball.Owner == null && ball.Height <= 1.80f)
                {
                    player.State = PlayerState.ChasingBall;
                    player.DribblePace = DribblePaceState.SprintBurst;
                    player.IsMicroShuffling = false;

                    Vector2D baseTarget;
                    if (distToBall <= 3.6f && ball.Velocity.LengthSquared() <= 9.0f)
                    {
                        baseTarget = ball.Position + ball.Velocity * 0.08f;
                    }
                    else if (ball.Velocity.LengthSquared() > 1.0f)
                    {
                        bool found = InterceptionSolver.TryFindInterception(player, ball, out Vector2D interceptPoint, out float timeToIntercept, maxPredictionSeconds: 4.8f);
                        if ((found && timeToIntercept < 4.8f) || (ball.Velocity.LengthSquared() > 9.0f && interceptPoint != Vector2D.Zero))
                        {
                            baseTarget = interceptPoint;
                        }
                        else
                        {
                            float predT = MathUtils.Clamp(distToBall / MathF.Max(5.0f, player.Attributes.GetMaxSprintSpeed()), 0.25f, 1.35f);
                            InterceptionSolver.PredictBallState(ball, predT, out baseTarget, out _, out _, out _);
                        }
                    }
                    else
                    {
                        baseTarget = ball.Position + ball.Velocity * 0.20f;
                    }

                    Vector2D combinedTarget = PitchDimensions.ClampToPitch(baseTarget, 0.5f);
                    mind.TacticalRoleDescription = "Loose Ball Challenger";
                    mind.AddOption("Chase Loose Ball", 0.99f, "Sprinting to win loose ball", true, 0.10f, TacticalIntentFlags.PrimaryHunter | TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.AttackingBallOrSpace | TacticalIntentFlags.BypassMicroShuffle);
                    mind.DesiredPosition = combinedTarget;
                    player.DesiredFacing = (ball.Position - player.Position).Normalized();
                    return combinedTarget;
                }

                // Primary moving-ball interceptor (ONLY rank 0 attacks the direct trajectory, gated by vision beyond 6.5m)
                if (!safeBallGoingOut && rank == 0 && ball.Velocity.LengthSquared() > 2.0f &&
                    InterceptionSolver.TryFindInterception(player, ball, out Vector2D directIntercept, out float tDirIntercept, maxPredictionSeconds: 4.8f) &&
                    tDirIntercept < 4.8f)
                {
                    bool canSeeMovingBall = (ball.LastTouchTeamId == player.TeamId) || distToBall < 6.5f ||
                        CalculateVisualPerception(player, ball.Position, myTeam, oppTeam, ball, null) > 0.10f ||
                        CalculateVisualPerception(player, directIntercept, myTeam, oppTeam, ball, null) > 0.10f;

                    if (canSeeMovingBall)
                    {
                        player.State = PlayerState.ChasingBall;
                        player.DribblePace = DribblePaceState.SprintBurst;
                        player.IsMicroShuffling = false;
                        directIntercept = PitchDimensions.ClampToPitch(directIntercept, 1.0f);
                        mind.TacticalRoleDescription = "Trajectory Interceptor / Receiver";
                        mind.AddOption("Meet Ball on Intercept Trajectory", 0.98f, "Sprinting to intercept moving ball", true, 0.10f, TacticalIntentFlags.PrimaryHunter | TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.TacticalRun | TacticalIntentFlags.BypassMicroShuffle);
                        mind.DesiredPosition = directIntercept;
                        player.DesiredFacing = (ball.Position - player.Position).Normalized();
                        return directIntercept;
                    }
                }

                // Secondary containment (rank >= 1) ONLY when primary hunter is clearly already closer and healthy;
                // never sprint backwards away from an incapacitated/distant hunter
                bool primaryHealthyCloser = !primaryIncapacitated && !oppThreatensImmediate;
                if (player.Role != PlayerRole.GK && (isNearBallZone || (rank == 1 && distToBall <= 7.5f)) && rank >= 1 && (primaryHealthyCloser || distToBall <= 3.8f))
                {
                    if (distToBall <= 2.2f)
                    {
                        // Explosively step clear out of the <=2.2m ball corridor onto containment ring (prevents proximity-idle stalls)
                        player.DribblePace = DribblePaceState.SprintBurst;
                    }
                    Vector2D ballToGoalDir = (ownGoal - ball.Position).Normalized();
                    if (ballToGoalDir.LengthSquared() < 0.01f) ballToGoalDir = new Vector2D(-attackDir, 0f);
                    Vector2D perpDir = new Vector2D(-ballToGoalDir.Y, ballToGoalDir.X);
                    float sideSign = (primaryHunter != null && (player.Position - primaryHunter.Position).Dot(perpDir) >= 0f) ? 1.0f : -1.0f;
                    if (rank > 1 && rank % 2 == 0) sideSign = -sideSign;
                    float radialRing = 4.1f + MathF.Min(2.4f, (rank - 1) * 0.8f);
                    float lateralOffset = 2.5f + MathF.Min(2.0f, (rank - 1) * 0.7f);

                    Vector2D containTarget = ball.Position + ballToGoalDir * radialRing + perpDir * (sideSign * lateralOffset);
                    if (primaryHunter != null && containTarget.DistanceTo(primaryHunter.Position) < 2.6f)
                    {
                        Vector2D awayFromHunter = (containTarget - primaryHunter.Position).Normalized();
                        if (awayFromHunter.LengthSquared() < 0.01f) awayFromHunter = ballToGoalDir;
                        containTarget = primaryHunter.Position + awayFromHunter * 2.8f;
                    }

                    Vector2D target = PitchDimensions.ClampToPitch(containTarget, 1.5f);
                    if (target.DistanceTo(ball.Position) < 3.90f)
                    {
                        Vector2D escapeDir = (target - ball.Position).Normalized();
                        if (escapeDir.LengthSquared() < 0.01f) escapeDir = ballToGoalDir;
                        target = PitchDimensions.ClampToPitch(ball.Position + escapeDir * 4.10f, 1.0f);
                    }
                    TacticalIntentFlags containFlags = (distToBall <= 2.2f)
                        ? (TacticalIntentFlags.BypassMicroShuffle | TacticalIntentFlags.UrgentSprint)
                        : (TacticalIntentFlags.BypassMicroShuffle | TacticalIntentFlags.TacticalRun);
                    mind.TacticalRoleDescription = "Loose Ball Containment";
                    mind.AddOption("Loose Ball Containment", 0.88f, "Providing staggered secondary containment behind loose ball duel", true, 0.10f, containFlags);
                    mind.DesiredPosition = target;
                    player.DesiredFacing = (ball.Position - player.Position).Normalized();
                    return target;
                }

                // Shape-Holding Alertness: Hold tactical anchor beyond 6.0m when ball isn't incoming/actively moving to primary hunter
                if ((rank > 0 || !isBallMoving) && !isNearBallZone && !isOpponentThreateningBall && player.IsMicroShuffling && distToBall > 6.0f)
                {
                    mind.TacticalRoleDescription = "Formation Anchor";
                    mind.AddOption("Hold Tactical Anchor", 0.90f, "Holding defensive shape around formation anchor", true, 0.10f);
                    mind.DesiredPosition = player.HomePosition;
                    return player.HomePosition;
                }

                Player? secondClosestTeammate = (rankedTeammates.Count > 1) ? rankedTeammates[1].Player : null;

                // 1. PRIMARY HUNTER BEYOND 6.0m: Closest teammate secures ball within 15.0m (or up to 38m on fast/through balls)
                bool isFastOrThroughBall = ball.Velocity.LengthSquared() > 9.0f || ball.IsThroughBall;
                if (!safeBallGoingOut && rank == 0 && (distToBall <= 15.0f || (isBallMoving && distToBall <= (isFastOrThroughBall ? 38.0f : 26.0f))))
                {
                    bool urgentLooseContest = (distToBall <= 12.0f) || (minOppBallDist <= distToBall + 4.5f) || (ball.Velocity.LengthSquared() > 9.0f) || isOpponentThreateningBall;
                    player.State = urgentLooseContest ? PlayerState.ChasingBall : PlayerState.MovingToPosition;
                    player.DribblePace = urgentLooseContest ? DribblePaceState.SprintBurst : DribblePaceState.Cruising;
                    player.IsMicroShuffling = false;
                    TacticalIntentFlags hunterFlags = urgentLooseContest
                        ? (TacticalIntentFlags.PrimaryHunter | TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.TacticalRun | TacticalIntentFlags.BypassMicroShuffle)
                        : (TacticalIntentFlags.PrimaryHunter | TacticalIntentFlags.TacticalRun | TacticalIntentFlags.BypassMicroShuffle);
                    if (ball.Velocity.LengthSquared() > 1.0f)
                    {
                        bool hasIntercept = InterceptionSolver.TryFindInterception(player, ball, out Vector2D interceptPoint, out float timeToIntercept, maxPredictionSeconds: 4.8f);
                        Vector2D bestTrajPoint;
                        if (hasIntercept && timeToIntercept < 4.8f)
                        {
                            bestTrajPoint = interceptPoint;
                        }
                        else if (ball.Velocity.LengthSquared() > 9.0f && interceptPoint != Vector2D.Zero)
                        {
                            bestTrajPoint = interceptPoint;
                        }
                        else
                        {
                            float predT = MathUtils.Clamp(distToBall / MathF.Max(5.0f, player.Attributes.GetMaxSprintSpeed()), 0.25f, 1.35f);
                            InterceptionSolver.PredictBallState(ball, predT, out bestTrajPoint, out _, out _, out _);
                        }
                        bestTrajPoint = PitchDimensions.ClampToPitch(bestTrajPoint, 1.0f);
                        mind.TacticalRoleDescription = "Trajectory Interceptor / Receiver";
                        mind.AddOption("Meet Ball on Intercept Trajectory", 0.98f, "Moving to intercept moving ball", true, 0.10f, hunterFlags);
                        mind.DesiredPosition = bestTrajPoint;
                        return bestTrajPoint;
                    }

                    Vector2D leadLoose = ball.Position + ball.Velocity * 0.25f;
                    leadLoose = PitchDimensions.ClampToPitch(leadLoose, 1.0f);
                    mind.TacticalRoleDescription = "Loose Ball Hunter";
                    mind.AddOption("Chase Loose Ball", 0.95f, "Moving to collect loose ball path", true, 0.15f, urgentLooseContest
                        ? (TacticalIntentFlags.PrimaryHunter | TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.AttackingBallOrSpace | TacticalIntentFlags.BypassMicroShuffle)
                        : (TacticalIntentFlags.PrimaryHunter | TacticalIntentFlags.TacticalRun | TacticalIntentFlags.BypassMicroShuffle));
                    mind.DesiredPosition = leadLoose;
                    return leadLoose;
                }

                // 1B. PASS TRAJECTORY CUT-OFF (Gated by true raycast perception):
                // Primary interceptor cuts off opponent pass/through-ball in flight without stacking on teammates!
                if (!safeBallGoingOut && ball.LastTouchTeamId != player.TeamId && ball.Velocity.LengthSquared() > 6.0f && player.Role != PlayerRole.GK)
                {
                    float maxInterceptRange = isOpponentThreateningBall ? 28.0f : 19.0f;
                    float maxInterceptTime = isOpponentThreateningBall ? 4.5f : 3.2f;
                    if (rank == 0 &&
                        InterceptionSolver.TryFindInterception(player, ball, out Vector2D passIntercept, out float passInterceptTime, maxInterceptTime) &&
                        passInterceptTime < maxInterceptTime && player.Position.DistanceTo(passIntercept) < maxInterceptRange)
                    {
                        float visionOnBall = CalculateVisualPerception(player, ball.Position, myTeam, oppTeam, ball, null);
                        float visionOnIntercept = CalculateVisualPerception(player, passIntercept, myTeam, oppTeam, ball, null);
                        if (visionOnBall > 0.15f || visionOnIntercept > 0.15f || distToBall < 4.5f)
                        {
                            player.State = PlayerState.ChasingBall;
                            player.DribblePace = DribblePaceState.SprintBurst;
                            player.IsMicroShuffling = false;
                            passIntercept = PitchDimensions.ClampToPitch(passIntercept, 1.0f);
                            mind.TacticalRoleDescription = "Pass Lane Interceptor";
                            mind.AddOption("Intercept Pass Trajectory", 0.96f, "Anticipating and cutting off pass trajectory in flight", true, 0.15f, TacticalIntentFlags.PrimaryHunter | TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.TacticalRun | TacticalIntentFlags.BypassMicroShuffle);
                            mind.DesiredPosition = passIntercept;
                            player.DesiredFacing = (passIntercept - player.Position).Normalized();
                            return passIntercept;
                        }
                    }
                }

                // 1C. LOOSE-PLAY BREAKAWAY RUNNER TRACKING:
                // When an opponent plays a through-ball or loose ball into space, defenders who aren't the primary ball hunter
                // break formation lock to track sprinting opponent attackers threatening goal!
                if (ball.LastTouchTeamId != player.TeamId &&
                    (player.Role == PlayerRole.CB || player.Role == PlayerRole.LB || player.Role == PlayerRole.RB || player.Role == PlayerRole.DM))
                {
                    Player? breakRunner = null;
                    float bestRunnerThreat = float.MaxValue;
                    for (int o = 0; o < oppTeam.Players.Count; o++)
                    {
                        var opp = oppTeam.Players[o];
                        if (opp.Role == PlayerRole.GK) continue;
                        bool oppSprintingToGoal = (opp.Velocity.X * attackDir < -2.2f) || opp.IsSprintLatched || opp == ball.IntendedReceiver;
                        float distOppGoal = opp.Position.DistanceTo(ownGoal);
                        float distToOpp = player.Position.DistanceTo(opp.Position);
                        if ((oppSprintingToGoal || distOppGoal < 30.0f) && distToOpp < 20.0f)
                        {
                            float vis = CalculateVisualPerception(player, opp.Position, myTeam, oppTeam, ball, opp);
                            if (vis > 0.0f && distToOpp < bestRunnerThreat)
                            {
                                bestRunnerThreat = distToOpp;
                                breakRunner = opp;
                            }
                        }
                    }

                    if (breakRunner != null)
                    {
                        Vector2D predRunner = breakRunner.Position + breakRunner.Velocity * 0.55f;
                        Vector2D toGoal = (ownGoal - predRunner).Normalized();
                        Vector2D markTarget = PitchDimensions.ClampToPitch(predRunner + toGoal * 1.55f, 1.5f);
                        mind.TacticalRoleDescription = "Breakaway Runner Interceptor";
                        mind.AddOption($"Breakaway Goal-Side Mark #{breakRunner.Number}", 0.95f,
                            $"Breaking formation to track and cut off #{breakRunner.Number} {breakRunner.Name} during loose-ball transition", true, 0.15f, TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.TacticalRun);
                        mind.DesiredPosition = markTarget;
                        player.DesiredFacing = (ball.Position - player.Position).Normalized();
                        return markTarget;
                    }
                }

                // 2. DEFENSIVE HALF EMERGENCY RECOVERY (Staggered by rank to prevent crowding)
                bool isLooseInOwnDefensiveHalf = (ballDepthInAttack < -6.0f) && (ball.IntendedReceiver == null || ball.LastTouchTeamId != player.TeamId);
                if (isLooseInOwnDefensiveHalf && rank <= 1 && (player.Role == PlayerRole.CB || player.Role == PlayerRole.LB || player.Role == PlayerRole.RB || player.Role == PlayerRole.DM || player.Role == PlayerRole.CM))
                {
                    if (distToBall < 24.0f)
                    {
                        Vector2D emergencyTarget;
                        Vector2D boxIntercept = Vector2D.Zero;
                        if (rank == 0 && InterceptionSolver.TryFindInterception(player, ball, out boxIntercept, out float boxTime, maxPredictionSeconds: 4.5f) && boxTime < 4.5f)
                        {
                            emergencyTarget = boxIntercept;
                        }
                        else if (rank == 0)
                        {
                            Vector2D predictedBall = (ball.Velocity.LengthSquared() > 9.0f && boxIntercept != Vector2D.Zero)
                                ? boxIntercept
                                : (ball.Position + ball.Velocity * 0.55f);
                            emergencyTarget = Vector2D.Lerp(predictedBall, ownGoal, 0.15f);
                        }
                        else
                        {
                            // Rank 1 provides goal-side cover behind rank 0 with lateral offset
                            Vector2D predictedBall = ball.Position + ball.Velocity * 0.55f;
                            Vector2D toGoalDir = (ownGoal - predictedBall).Normalized();
                            Vector2D perp = new Vector2D(-toGoalDir.Y, toGoalDir.X);
                            float sideSign = (primaryHunter != null && (player.Position - primaryHunter.Position).Dot(perp) >= 0f) ? 1.0f : -1.0f;
                            emergencyTarget = predictedBall + toGoalDir * 4.2f + perp * (sideSign * 2.5f);
                        }
                        emergencyTarget = PitchDimensions.ClampToPitch(emergencyTarget, 1.5f);

                        mind.TacticalRoleDescription = "Emergency Loose Ball Recovery";
                        mind.AddOption("Emergency Defensive Box Recovery", 0.94f, "Cutting off loose ball trajectory inside defensive danger zone", true, 0.15f, TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.TacticalRun);
                        mind.DesiredPosition = emergencyTarget;
                        player.DesiredFacing = (emergencyTarget - player.Position).Normalized();
                        return emergencyTarget;
                    }
                }

                // 3B. SECOND-BALL MIDFIELD SUPPORT: Supporting midfielder compresses at 7-10m when ball is in midfield range
                if (secondClosestTeammate == player && distToBall <= 20.0f && (player.Role == PlayerRole.CM || player.Role == PlayerRole.DM || player.Role == PlayerRole.CAM))
                {
                    Vector2D supportPos = ball.Position + new Vector2D(-attackDir * 7.5f, (player.Position.Y > ball.Position.Y ? 4.5f : -4.5f));
                    supportPos = PitchDimensions.ClampToPitch(supportPos, 2.0f);
                    mind.TacticalRoleDescription = "Second-Ball Midfield Screen";
                    mind.AddOption("Hold Second Ball Zone", 0.84f, "Positioning behind loose ball contest to win second balls", true, 0.12f);
                    mind.DesiredPosition = supportPos;
                    return supportPos;
                }

                // 4. FORWARDS (ST, RW, LW): MAINTAIN FORWARD ATTACKING DEPTH & PASSING OUTLETS!
                if (player.Role == PlayerRole.ST || player.Role == PlayerRole.RW || player.Role == PlayerRole.LW)
                {
                    float predDefLineX = FindPredictiveSafeOnsideLineX(oppTeam, attackDir);
                    float skillTightness = (player.Attributes.AttackingPositioning + player.Attributes.Anticipation) / 198f;
                    float baseBuffer = 2.20f - skillTightness * 0.80f;
                    float momentumBuffer = MathF.Max(0f, player.Velocity.X * attackDir) * 0.42f;
                    float safeDepth = MathF.Max(0f, (predDefLineX * attackDir) - (baseBuffer + momentumBuffer));
                    float channelY = player.HomePosition.Y;
                    Vector2D forwardTarget = new Vector2D(safeDepth * attackDir, channelY);
                    forwardTarget = PitchDimensions.ClampToPitch(forwardTarget, 2.0f);

                    mind.TacticalRoleDescription = "Forward Passing Outlet (Transition Run)";
                    mind.AddOption("Hold Forward Channel Outlet", 0.88f, "Holding forward attacking width to receive through-ball on turnover", true, 0.10f);
                    mind.DesiredPosition = forwardTarget;
                    return forwardTarget;
                }

                // 5. REST DEFENSE LINE: Defenders maintain compact backline shape
                Vector2D restDefAnchor = player.HomePosition;
                mind.TacticalRoleDescription = "Defensive Cover";
                mind.AddOption("Maintain Rest Defense Shape", 0.80f, "Holding defensive shape to cover counter-attacks", true, 0.10f, TacticalIntentFlags.BypassMicroShuffle);
                mind.DesiredPosition = restDefAnchor;
                return restDefAnchor;
            }

            // ==========================================
            // 4. ATTACKING OFF-BALL RUNS & PITCH CONTROL SPACE EXPLOITATION
            // ==========================================
            if (myTeamHasBall && carrier != null)
            {
                mind.TacticalRoleDescription = GetAttackingRoleName(player.Role);
                Vector2D baseAnchor = player.HomePosition;
                float distToCarrierSq = player.Position.DistanceSquaredTo(carrier.Position);

                // URGENT OFFSIDE RECOVERY: Outfield attackers actually caught offside (in opp half AND ahead of ball + 2nd-last defender) retreat onside cleanly
                float oppDefLineX = FindOpponentOffsideLineX(oppTeam, attackDir);
                float offsideDelta = (player.Position.X - oppDefLineX) * attackDir;
                bool isAheadOfBallAndHalf = (player.Position.X * attackDir > 0.05f) && ((player.Position.X - ball.Position.X) * attackDir > 0.05f);
                if (isAheadOfBallAndHalf && offsideDelta > -0.10f)
                {
                    Vector2D retreatTarget = new Vector2D(oppDefLineX - (attackDir * 2.20f), player.Position.Y);
                    retreatTarget = PitchDimensions.ClampToPitch(retreatTarget, 1.5f);
                    TacticalIntentFlags offsideFlags = (offsideDelta > 0.35f)
                        ? (TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.OffsideRecovery | TacticalIntentFlags.TacticalRun)
                        : (TacticalIntentFlags.OffsideRecovery | TacticalIntentFlags.TacticalRun);
                    mind.TacticalRoleDescription = "Offside Recovery Sprinter";
                    mind.AddOption("Offside Recovery Sprint", 0.99f, "Sprinting urgently back onside behind opponent defensive line", true, 0.05f, offsideFlags);
                    mind.DesiredPosition = retreatTarget;
                    player.DesiredFacing = new Vector2D(-attackDir, 0f);
                    return retreatTarget;
                }

                // --- GETAWAY PASS SUPPORT WHEN TEAMMATE IS PRESSED ---
                if (player.Role != PlayerRole.GK && carrier.Role != PlayerRole.GK)
                {
                    float carrierPresserDist = 999f;
                    Vector2D nearestPresserPos = carrier.Position + new Vector2D(attackDir, 0f);
                    int pressersWithin5m = 0;
                    var oppsGetaway = oppTeam.Players;
                    int oppGetawayCount = oppsGetaway.Count;
                    for (int j = 0; j < oppGetawayCount; j++)
                    {
                        var op = oppsGetaway[j];
                        if (op.IsUnavailable || op.Role == PlayerRole.GK) continue;
                        float d = op.Position.DistanceTo(carrier.Position);
                        if (d < carrierPresserDist)
                        {
                            carrierPresserDist = d;
                            nearestPresserPos = op.Position;
                        }
                        if (d <= 5.5f) pressersWithin5m++;
                    }

                    bool isCarrierPressed = (carrierPresserDist <= 3.9f || (pressersWithin5m >= 2 && carrierPresserDist <= 5.2f))
                        && (carrier.CarrierHoldTime >= 0.08f || carrierPresserDist <= 3.6f);
                    if (isCarrierPressed)
                    {
                        Player? supporter1 = null;
                        Player? supporter2 = null;
                        float bestSupScore1 = float.MaxValue;
                        float bestSupScore2 = float.MaxValue;
                        float carrierAttDepth = carrier.Position.X * attackDir;
                        var mates = myTeam.Players;
                        for (int m = 0; m < mates.Count; m++)
                        {
                            var tm = mates[m];
                            if (tm == carrier || tm.IsUnavailable || tm.Role == PlayerRole.GK) continue;
                            if (tm.Role == PlayerRole.ST && carrierAttDepth >= 12.0f) continue;
                            if ((tm.Role == PlayerRole.LW || tm.Role == PlayerRole.RW) && carrierAttDepth >= 20.0f) continue;
                            float dCarrier = tm.Position.DistanceTo(carrier.Position);
                            if (dCarrier > 28.0f) continue;

                            float roleBias = (tm.Role == PlayerRole.CM || tm.Role == PlayerRole.DM || tm.Role == PlayerRole.CAM || tm.Role == PlayerRole.LB || tm.Role == PlayerRole.RB)
                                ? -2.5f
                                : 0f;
                            float rankScore = dCarrier + roleBias;
                            if (rankScore < bestSupScore1)
                            {
                                bestSupScore2 = bestSupScore1;
                                supporter2 = supporter1;
                                bestSupScore1 = rankScore;
                                supporter1 = tm;
                            }
                            else if (rankScore < bestSupScore2)
                            {
                                bestSupScore2 = rankScore;
                                supporter2 = tm;
                            }
                        }

                        if (player == supporter1 || player == supporter2)
                        {
                            float predGetawayLineX = FindPredictiveSafeOnsideLineX(oppTeam, attackDir);
                            float safeGetawayOnsideDepth = MathF.Max(0f, MathF.Max((predGetawayLineX * attackDir) - 1.85f, (ball.Position.X * attackDir) - 0.50f));

                            bool allowHoldWindow = carrierAttDepth < 24.0f
                                || player.Role == PlayerRole.DM
                                || player.Role == PlayerRole.CM
                                || player.Role == PlayerRole.LB
                                || player.Role == PlayerRole.RB;
                            float curDistToCarrier = player.Position.DistanceTo(carrier.Position);
                            if (allowHoldWindow && curDistToCarrier >= 10.0f && curDistToCarrier <= 17.5f && player.Position.X * attackDir <= safeGetawayOnsideDepth)
                            {
                                Vector2D curDir = (player.Position - carrier.Position) / curDistToCarrier;
                                float curLaneClear = 999f;
                                float curMarkerDist = 999f;
                                for (int j = 0; j < oppGetawayCount; j++)
                                {
                                    var op = oppsGetaway[j];
                                    if (op.IsUnavailable || op.Role == PlayerRole.GK) continue;
                                    float dm = player.Position.DistanceTo(op.Position);
                                    if (dm < curMarkerDist) curMarkerDist = dm;

                                    float seg = MathUtils.DistancePointToSegment(op.Position, carrier.Position, player.Position, out Vector2D cp);
                                    float proj = (cp - carrier.Position).Dot(curDir);
                                    if (proj > 0.8f && proj < curDistToCarrier - 0.8f && seg < curLaneClear)
                                    {
                                        curLaneClear = seg;
                                    }
                                }
                                if (curLaneClear >= 2.0f && curMarkerDist >= 3.2f)
                                {
                                    mind.TacticalRoleDescription = "Getaway Pass Support";
                                    mind.AddOption("Hold Open Getaway Window", 0.95f, "Holding clean 10-17.5m getaway passing angle without crowding carrier", true, 0.15f);
                                    mind.DesiredPosition = player.Position;
                                    player.DesiredFacing = (carrier.Position - player.Position).Normalized();
                                    return player.Position;
                                }
                            }

                            Vector2D awayVec = carrier.Position - nearestPresserPos;
                            Vector2D awayFromPresser = (awayVec.LengthSquared() > 0.01f) ? awayVec.Normalized() : new Vector2D(-attackDir, 0f);
                            Vector2D perpEscape = new Vector2D(-awayFromPresser.Y, awayFromPresser.X);
                            float sup1PerpDot = (supporter1 != null) ? (supporter1.Position - carrier.Position).Dot(perpEscape) : 1.0f;
                            float sup1HalfSign = (MathF.Abs(sup1PerpDot) > 0.1f) ? MathF.Sign(sup1PerpDot) : 1.0f;
                            float preferredHalfSign = (player == supporter1) ? sup1HalfSign : -sup1HalfSign;

                            float[] angles = { 0f, 0.85f, -0.85f, 1.45f, -1.45f };
                            float[] radii = { 11.5f, 15.0f };

                            Vector2D bestGap = Vector2D.Zero;
                            float bestGapScore = float.NegativeInfinity;

                            for (int passIdx = 0; passIdx < 12; passIdx++)
                            {
                                Vector2D rawCand;
                                if (passIdx < 10)
                                {
                                    float r = radii[passIdx / 5];
                                    float ang = angles[passIdx % 5];
                                    rawCand = carrier.Position + awayFromPresser.Rotate(ang) * r;
                                }
                                else
                                {
                                    float sideSign = (passIdx == 10) ? 0.69f : -0.69f;
                                    rawCand = carrier.Position + new Vector2D(-attackDir * 0.72f, sideSign) * 13.0f;
                                }

                                Vector2D cand = PitchDimensions.ClampToPitch(rawCand, 2.2f);
                                if (cand.X * attackDir > safeGetawayOnsideDepth)
                                {
                                    cand = new Vector2D(safeGetawayOnsideDepth * attackDir, cand.Y);
                                }

                                float candDist = carrier.Position.DistanceTo(cand);
                                if (candDist < 9.0f) continue;

                                Vector2D candDir = (cand - carrier.Position) / candDist;
                                float minLaneClearance = 999f;
                                float minMarkerDist = 999f;
                                for (int j = 0; j < oppGetawayCount; j++)
                                {
                                    var op = oppsGetaway[j];
                                    if (op.IsUnavailable || op.Role == PlayerRole.GK) continue;
                                    float dMark = cand.DistanceTo(op.Position);
                                    if (dMark < minMarkerDist) minMarkerDist = dMark;

                                    float segDist = MathUtils.DistancePointToSegment(op.Position, carrier.Position, cand, out Vector2D cp);
                                    float proj = (cp - carrier.Position).Dot(candDir);
                                    if (proj > 0.8f && proj < candDist - 0.8f && segDist < minLaneClearance)
                                    {
                                        minLaneClearance = segDist;
                                    }
                                }

                                if (minLaneClearance < 1.55f) continue;

                                float clumpPenalty = 0f;
                                for (int m = 0; m < mates.Count; m++)
                                {
                                    var tm = mates[m];
                                    if (tm == player || tm == carrier || tm.IsUnavailable || tm.Role == PlayerRole.GK) continue;
                                    if (tm.Position.DistanceTo(cand) < 7.5f)
                                    {
                                        clumpPenalty = 4.0f;
                                        break;
                                    }
                                }
                                float candSide = (cand - carrier.Position).Dot(perpEscape);
                                float laneSideBonus = (MathF.Abs(candSide) > 0.8f)
                                    ? ((candSide * preferredHalfSign > 0f) ? 3.2f : -2.8f)
                                    : ((player == supporter2) ? -1.4f : 0.4f);

                                float idealSpacingBonus = (candDist >= 11.0f && candDist <= 16.0f) ? 1.4f : 0f;
                                float fwdEdgeBonus = (cand.X * attackDir > carrier.Position.X * attackDir - 3.0f) ? 0.6f : 0f;
                                float score = MathF.Min(minLaneClearance, 4.5f) * 2.4f
                                    + MathF.Min(minMarkerDist, 6.0f) * 1.15f
                                    - cand.DistanceTo(player.Position) * 0.14f
                                    + idealSpacingBonus
                                    + fwdEdgeBonus
                                    + laneSideBonus
                                    - clumpPenalty;

                                if (score > bestGapScore)
                                {
                                    bestGapScore = score;
                                    bestGap = cand;
                                }
                            }

                            if (bestGapScore > 2.0f)
                            {
                                bool urgentGap = carrierPresserDist <= 3.8f && player.Position.DistanceTo(bestGap) > 4.0f && !player.IsBurstExhausted;
                                TacticalIntentFlags gapFlags = urgentGap
                                    ? (TacticalIntentFlags.TacticalRun | TacticalIntentFlags.UrgentSprint)
                                    : TacticalIntentFlags.TacticalRun;
                                mind.TacticalRoleDescription = "Getaway Pass Support";
                                mind.AddOption("Close In for Getaway Pass", 0.96f, "Closing into open 11.5-15m gap to give pressed teammate a getaway pass", true, 0.10f, gapFlags);
                                mind.DesiredPosition = bestGap;
                                player.DesiredFacing = (carrier.Position - player.Position).Normalized();
                                return bestGap;
                            }
                        }
                    }
                }

                // --- DYNAMIC PASSING TRIANGLE LANE-SEEKING & DEFENDER SHADOW CLEARING (T-004) ---
                if (player.Role != PlayerRole.GK && carrier.Role != PlayerRole.GK)
                {
                    float distToCarrier = MathF.Sqrt(distToCarrierSq);
                    if (distToCarrier >= 6.0f && distToCarrier <= 32.0f)
                    {
                        Vector2D passVector = player.Position - carrier.Position;
                        float passDist = distToCarrier;
                        Vector2D passDir = passVector / passDist;

                        bool isLaneOccluded = false;
                        var oppsList = oppTeam.Players;
                        int oppCount = oppsList.Count;
                        for (int j = 0; j < oppCount; j++)
                        {
                            var opp = oppsList[j];
                            if (opp.Role == PlayerRole.GK) continue;
                            float dSq = MathUtils.DistanceSquaredPointToSegment(opp.Position, carrier.Position, player.Position, out Vector2D closestPoint);
                            if (dSq < 2.25f) // 1.5m defender cover shadow radius
                            {
                                float proj = (closestPoint - carrier.Position).Dot(passDir);
                                if (proj > 1.0f && proj < passDist - 1.0f)
                                {
                                    isLaneOccluded = true;
                                    break;
                                }
                            }
                        }

                        if (isLaneOccluded)
                        {
                            Vector2D normal = new Vector2D(-passDir.Y, passDir.X);
                            if (normal.LengthSquared() < 0.01f) normal = new Vector2D(0, 1);

                            Vector2D anchor = (player.HomePosition != Vector2D.Zero) ? player.HomePosition : player.Position;
                            float predLaneLineX = FindPredictiveSafeOnsideLineX(oppTeam, attackDir);
                            float skillTight = (player.Attributes.AttackingPositioning + player.Attributes.Anticipation) / 198f;
                            float safeAttOnsideX = (predLaneLineX * attackDir) - (1.85f - skillTight * 0.70f);

                            Vector2D[] rawCands =
                            {
                                anchor + normal * 4.5f,
                                anchor - normal * 4.5f,
                                anchor + normal * 6.8f,
                                anchor - normal * 6.8f,
                                (distToCarrier > 11.0f) ? (player.Position - passDir * 5.0f + normal * 2.4f) : (player.Position + normal * 4.2f),
                                (distToCarrier > 11.0f) ? (player.Position - passDir * 5.0f - normal * 2.4f) : (player.Position - normal * 4.2f)
                            };

                            Vector2D chosenPos = PitchDimensions.ClampToPitch(rawCands[0], 1.5f);
                            float bestOpenScore = float.MinValue;
                            for (int cIdx = 0; cIdx < rawCands.Length; cIdx++)
                            {
                                Vector2D cand = PitchDimensions.ClampToPitch(rawCands[cIdx], 1.5f);
                                // Never drift offside in opponent half while seeking an open passing lane
                                if (cand.X * attackDir > MathF.Max(0f, safeAttOnsideX))
                                {
                                    cand = new Vector2D(MathF.Max(0f, safeAttOnsideX) * attackDir, cand.Y);
                                }
                                if (cand.DistanceTo(anchor) > 11.5f) continue;

                                float candDist = carrier.Position.DistanceTo(cand);
                                if (candDist < 4.5f) continue;
                                Vector2D candDir = (cand - carrier.Position) / candDist;

                                float minLaneClearance = 999f;
                                float minMarkerDist = 999f;
                                for (int j = 0; j < oppCount; j++)
                                {
                                    var opp = oppsList[j];
                                    if (opp.Role == PlayerRole.GK) continue;
                                    float dMark = cand.DistanceTo(opp.Position);
                                    if (dMark < minMarkerDist) minMarkerDist = dMark;

                                    float segDist = MathUtils.DistancePointToSegment(opp.Position, carrier.Position, cand, out Vector2D cp);
                                    float proj = (cp - carrier.Position).Dot(candDir);
                                    if (proj > 1.0f && proj < candDist - 0.8f && segDist < minLaneClearance)
                                    {
                                        minLaneClearance = segDist;
                                    }
                                }

                                float score = MathF.Min(minLaneClearance, 4.5f) * 2.0f + MathF.Min(minMarkerDist, 6.0f) * 0.9f - cand.DistanceTo(player.Position) * 0.08f;
                                if (score > bestOpenScore)
                                {
                                    bestOpenScore = score;
                                    chosenPos = cand;
                                }
                            }

                            mind.TacticalRoleDescription = "Passing Triangle Lane-Seeker";
                            mind.AddOption("Clear Defender Cover Shadow", 0.94f, "Moving around defender or checking short to open passing lane", true, 0.15f, TacticalIntentFlags.TacticalRun);
                            mind.DesiredPosition = chosenPos;
                            player.DesiredFacing = (carrier.Position - player.Position).Normalized();
                            return chosenPos;
                        }
                    }
                }

                // --- BUILD-OUT-FROM-THE-BACK (GK IN POSSESSION) ---
                if (carrier.Role == PlayerRole.GK)
                {
                    // Helper: peel away from nearest marking opponent so GK hold patience opens passing lanes
                    Vector2D PeelFromNearestMarker(Vector2D baseOutlet)
                    {
                        float minOppSq = 25.0f; // within 5m
                        Player? nearestOpp = null;
                        for (int o = 0; o < oppTeam.Players.Count; o++)
                        {
                            var op = oppTeam.Players[o];
                            if (op.IsUnavailable) continue;
                            float dSq = op.Position.DistanceSquaredTo(baseOutlet);
                            if (dSq < minOppSq)
                            {
                                minOppSq = dSq;
                                nearestOpp = op;
                            }
                        }
                        if (nearestOpp != null)
                        {
                            Vector2D away = baseOutlet - nearestOpp.Position;
                            Vector2D peelDir = (away.LengthSquared() > 0.04f) ? away.Normalized() : new Vector2D(0f, (baseOutlet.Y >= 0f ? 1f : -1f));
                            return PitchDimensions.ClampToPitch(baseOutlet + peelDir * 3.8f, 2.0f);
                        }
                        return baseOutlet;
                    }

                    if (player.Role == PlayerRole.CB)
                    {
                        float side = (player.HomePosition.Y >= 0f) ? 15.0f : -15.0f;
                        Vector2D cbSplit = PeelFromNearestMarker(PitchDimensions.ClampToPitch(ownGoal + new Vector2D(attackDir * 12.0f, side), 2.0f));
                        mind.AddOption("GK Build-Up Split Outlet", 0.95f, "Splitting wide to box edge to receive short GK pass", true, 0.15f);
                        mind.DesiredPosition = cbSplit;
                        player.DesiredFacing = (carrier.Position - player.Position).Normalized();
                        return cbSplit;
                    }
                    else if (player.Role == PlayerRole.LB || player.Role == PlayerRole.RB)
                    {
                        float side = ((player.Role == PlayerRole.RB) ? 25.0f : -25.0f) * attackDir;
                        Vector2D fbOutlet = PeelFromNearestMarker(PitchDimensions.ClampToPitch(ownGoal + new Vector2D(attackDir * 18.0f, side), 2.0f));
                        mind.AddOption("GK Build-Up Flank Outlet", 0.92f, "Holding wide touchline outlet for GK distribution", true, 0.15f);
                        mind.DesiredPosition = fbOutlet;
                        player.DesiredFacing = (carrier.Position - player.Position).Normalized();
                        return fbOutlet;
                    }
                    else if (player.Role == PlayerRole.DM || player.Role == PlayerRole.CM)
                    {
                        float pivotY = (player.Role == PlayerRole.DM) ? 0f : ((player.HomePosition.Y >= 0f) ? 8.0f : -8.0f);
                        Vector2D dmLob = PeelFromNearestMarker(PitchDimensions.ClampToPitch(ownGoal + new Vector2D(attackDir * 17.5f, pivotY), 2.0f));
                        mind.AddOption("GK Central Pivot", 0.90f, "Dropping into D-box corridor to open central GK outlet", true, 0.15f);
                        mind.DesiredPosition = dmLob;
                        player.DesiredFacing = (carrier.Position - player.Position).Normalized();
                        return dmLob;
                    }
                }

                // Overlapping Fullbacks & Attacker Off-Ball Runs (proactively stay onside against stepping backline)
                float predLineX = FindPredictiveSafeOnsideLineX(oppTeam, attackDir);
                float offsideSkillTightness = (player.Attributes.AttackingPositioning + player.Attributes.Anticipation) / 198f;
                float baseOnsideBuffer = 2.20f - offsideSkillTightness * 0.80f;
                float fwdMomentumBuffer = MathF.Max(0f, player.Velocity.X * attackDir) * 0.42f;
                float safeOnsideDepth = MathF.Max(0f, MathF.Max((predLineX * attackDir) - (baseOnsideBuffer + fwdMomentumBuffer), (ball.Position.X * attackDir) - 0.50f));
                if ((player.Role == PlayerRole.LB || player.Role == PlayerRole.RB || player.Attributes.HasPlayStyle(PlayStyle.Rapid)) 
                    && distToCarrierSq < 676.0f && carrier.Position.X * attackDir > 0.0f
                    && player.MatchStamina >= 25f && player.BurstStamina >= 18f)
                {
                    float flankY = (player.Role == PlayerRole.RB) ? 26.0f : -26.0f;
                    float overlapDepth = MathF.Min((carrier.Position.X * attackDir) + 12.0f, safeOnsideDepth);
                    Vector2D overlapSpot = new(overlapDepth * attackDir, flankY);
                    overlapSpot = PitchDimensions.ClampToPitch(overlapSpot, 2.0f);

                    float threat = ExpectedThreatGrid.GetThreat(overlapSpot, attackDir);
                    if (threat > 0.18f)
                    {
                        mind.AddOption("Overlapping Flank Sprint", 0.88f, "Underlapping / Overlapping into final third flank crossing zone", true, 0.25f, TacticalIntentFlags.TacticalRun);
                        mind.DesiredPosition = overlapSpot;
                        return overlapSpot;
                    }
                }

                // Strikers / Wingers / CAM / Wide Midfielders: Zonal Structure + Timed Onside Shoulder Runs (PMC8805357)
                if (player.Role == PlayerRole.ST || player.Role == PlayerRole.RW || player.Role == PlayerRole.LW || player.Role == PlayerRole.CAM || player.Role == PlayerRole.RM || player.Role == PlayerRole.LM)
                {
                    bool isFlankAttack = MathF.Abs(carrier.Position.Y) > 13.0f && carrier.Position.X * attackDir > 12.0f;
                    bool carrierInAttackingHalf = (carrier.Position.X * attackDir) > 0.0f;
                    float carrierDistToPlayer = carrier.Position.DistanceTo(player.Position);
                    float carrierDistToGoal = carrier.Position.DistanceTo(oppGoal);

                    bool isFastTransitionTactic = myTeam.Tactics.Style == TacticalStyle.DirectCounter ||
                                                  myTeam.Tactics.Style == TacticalStyle.KickAndRush ||
                                                  myTeam.Tactics.Style == TacticalStyle.JogoBonito;
                    bool shouldMakeDepthRun = ((carrierInAttackingHalf && carrier.Position.X * attackDir > -8.0f) || (isFastTransitionTactic && carrier.Position.X * attackDir > -16.0f)) &&
                        carrierDistToPlayer > 5.5f && carrierDistToPlayer < 48.0f;

                    float homeDepth = player.HomePosition.X * attackDir;
                    float homeY = player.HomePosition.Y;
                    float targetDepth;
                    float targetY;

                    bool isFlankCrossingPhase = MathF.Abs(carrier.Position.Y) >= 13.5f && carrier.Position.X * attackDir >= 24.0f;
                    float ballSideSign = (carrier.Position.Y >= 0f) ? 1f : -1f;
                    if (player.Role == PlayerRole.ST)
                    {
                        bool isRightStriker = homeY >= 0;
                        float strikerChannelY = MathF.Abs(homeY) > 1.5f ? homeY : (isRightStriker ? 5.5f : -5.5f);

                        if (isFlankCrossingPhase)
                        {
                            // Structured cross arrival: attack near-post / central 6-yard corridor (never drifting wide out of goalposts)
                            float nearOrCentralY = (MathF.Abs(homeY) > 1.5f && homeY * ballSideSign < 0f)
                                ? (-ballSideSign * 2.4f) // Weak-side twin striker holds penalty-spot pocket
                                : (ballSideSign * 3.2f); // Primary striker darts across near-post corridor
                            targetDepth = MathF.Min(safeOnsideDepth, PitchDimensions.HalfLength - (homeY * ballSideSign < 0f ? 10.2f : 7.2f));
                            targetY = nearOrCentralY;
                        }
                        else if (shouldMakeDepthRun)
                        {
                            targetDepth = MathF.Min(safeOnsideDepth - (isRightStriker ? 0.20f : 0.70f), MathF.Max(homeDepth + 4.0f, safeOnsideDepth - 1.2f));
                            targetY = isFlankAttack ? MathUtils.Clamp(carrier.Position.Y * 0.12f + (isRightStriker ? 3.5f : -3.5f), -10.5f, 10.5f) : strikerChannelY;
                        }
                        else
                        {
                            // Stay connected to midfield build-up in zonal slot (within safe onside guard)
                            targetDepth = MathF.Min(safeOnsideDepth - 1.0f, MathF.Max(homeDepth + 2.0f, safeOnsideDepth - 4.5f));
                            targetY = strikerChannelY;
                        }
                    }
                    else if (player.Role == PlayerRole.LW || player.Role == PlayerRole.LM)
                    {
                        float wideSign = (homeY < 0f || (homeY == 0f && attackDir > 0)) ? -1f : 1f;
                        if (isFlankCrossingPhase && (carrier.Position.Y * wideSign) < 0f)
                        {
                            // Weak-side winger attacks back post inside the 6-yard goalposts (~5.2m Y, NOT 14.5m out wide!)
                            targetY = wideSign * 5.2f;
                            targetDepth = MathF.Min(safeOnsideDepth, PitchDimensions.HalfLength - 6.8f);
                        }
                        else if (isFlankAttack && (carrier.Position.Y * wideSign) < 0f && carrier.Position.X * attackDir > 14.0f)
                        {
                            targetY = wideSign * 8.5f;
                            targetDepth = safeOnsideDepth - 0.90f;
                        }
                        else if (shouldMakeDepthRun && (player.Role == PlayerRole.LW || carrier.Position.X * attackDir > 12.0f))
                        {
                            targetDepth = MathF.Min(safeOnsideDepth - 0.35f, MathF.Max(homeDepth + 2.5f, safeOnsideDepth - 2.2f));
                            targetY = homeY * 0.60f + (wideSign * 13.0f) * 0.40f;
                        }
                        else
                        {
                            float laneSupport = MathF.Max(homeDepth + 2.0f, (carrier.Position.X * attackDir) + (player.Role == PlayerRole.LM ? 1.5f : 5.0f));
                            targetDepth = MathF.Min(safeOnsideDepth - (player.Role == PlayerRole.LM ? 4.0f : 2.0f), laneSupport);
                            targetY = homeY;
                        }
                    }
                    else if (player.Role == PlayerRole.RW || player.Role == PlayerRole.RM)
                    {
                        float wideSign = (homeY >= 0f) ? 1f : -1f;
                        if (isFlankCrossingPhase && (carrier.Position.Y * wideSign) < 0f)
                        {
                            // Weak-side winger attacks back post inside the 6-yard goalposts (~5.2m Y)
                            targetY = wideSign * 5.2f;
                            targetDepth = MathF.Min(safeOnsideDepth, PitchDimensions.HalfLength - 6.8f);
                        }
                        else if (isFlankAttack && (carrier.Position.Y * wideSign) < 0f && carrier.Position.X * attackDir > 14.0f)
                        {
                            targetY = wideSign * 8.5f;
                            targetDepth = safeOnsideDepth - 0.90f;
                        }
                        else if (shouldMakeDepthRun && (player.Role == PlayerRole.RW || carrier.Position.X * attackDir > 12.0f))
                        {
                            targetDepth = MathF.Min(safeOnsideDepth - 0.35f, MathF.Max(homeDepth + 2.5f, safeOnsideDepth - 2.2f));
                            targetY = homeY * 0.60f + (wideSign * 13.0f) * 0.40f;
                        }
                        else
                        {
                            float laneSupport = MathF.Max(homeDepth + 2.0f, (carrier.Position.X * attackDir) + (player.Role == PlayerRole.RM ? 1.5f : 5.0f));
                            targetDepth = MathF.Min(safeOnsideDepth - (player.Role == PlayerRole.RM ? 4.0f : 2.0f), laneSupport);
                            targetY = homeY;
                        }
                    }
                    else // CAM
                    {
                        if (isFlankCrossingPhase)
                        {
                            // Penalty-spot / late cutback arrival for CAM
                            targetDepth = MathF.Min(safeOnsideDepth, PitchDimensions.HalfLength - 11.8f);
                            targetY = -ballSideSign * 1.4f;
                        }
                        else if (shouldMakeDepthRun && carrierDistToPlayer > 11.0f)
                        {
                            float depthAdvance = 2.0f + (player.Attributes.Pace / 99f) * 3.5f;
                            targetDepth = MathF.Min(safeOnsideDepth - MathF.Max(0.8f, 3.8f - depthAdvance * 0.35f), homeDepth + 5.5f);
                            targetY = homeY * 0.65f + (isFlankAttack ? (carrier.Position.Y * 0.15f) : ((ball.Position.Y >= 0) ? 7.5f : -7.5f)) * 0.35f;
                        }
                        else
                        {
                            float camSupport = MathF.Max(homeDepth + 2.0f, (carrier.Position.X * attackDir) + 3.5f);
                            targetDepth = MathF.Min(safeOnsideDepth - 4.5f, camSupport);
                            targetY = homeY;
                        }
                    }

                    // Never exceed safe onside wall (unless behind own halfway line where offside does not apply)
                    targetDepth = MathF.Min(targetDepth, safeOnsideDepth);
                    float runDepthX = targetDepth * attackDir;

                    // OBSO-Driven Zonal Pocket Refinement tethered to player's tactical HomePosition sector
                    Vector2D bestTarget = PitchDimensions.ClampToPitch(new Vector2D(runDepthX, targetY), 2.0f);
                    if (carrierInAttackingHalf && !isFlankCrossingPhase)
                    {
                        float boxSupportDepth = (carrierDistToGoal < 26.0f && player.Role != PlayerRole.LM && player.Role != PlayerRole.RM)
                            ? MathF.Min(safeOnsideDepth, PitchDimensions.HalfLength - 9.5f)
                            : targetDepth;
                        float bestObso = -1f;
                        float[] latOffsets = { 0f, -3.5f, 3.5f, -5.5f, 5.5f };
                        float[] depthChoices = { targetDepth, targetDepth, targetDepth, boxSupportDepth, MathF.Max(-15.0f, targetDepth - 2.5f) };
                        float maxZoneDrift = shouldMakeDepthRun ? 17.5f : 8.5f;

                        for (int c = 0; c < 5; c++)
                        {
                            float dClamped = MathF.Min(depthChoices[c], safeOnsideDepth);
                            Vector2D cand = PitchDimensions.ClampToPitch(new Vector2D(dClamped * attackDir, targetY + latOffsets[c]), 2.0f);
                            if (c > 0 && cand.DistanceTo(player.HomePosition) > maxZoneDrift) continue;

                            float xt = ExpectedThreatGrid.GetThreat(cand, attackDir);
                            float pc = PitchControlEvaluator.CalculatePitchControl(cand, myTeam, oppTeam);

                            bool laneBlocked = false;
                            var oppsList = oppTeam.Players;
                            for (int oi = 0; oi < oppsList.Count; oi++)
                            {
                                var opp = oppsList[oi];
                                if (opp.Role == PlayerRole.GK) continue;
                                if (MathUtils.DistanceSquaredPointToSegment(opp.Position, carrier.Position, cand, out Vector2D cp) < 2.25f)
                                {
                                    float proj = (cp - carrier.Position).Dot((cand - carrier.Position).Normalized());
                                    if (proj > 1.2f && proj < carrier.Position.DistanceTo(cand) - 1.0f)
                                    {
                                        laneBlocked = true;
                                        break;
                                    }
                                }
                            }

                            float spacingFactor = 1.0f;
                            for (int ti = 0; ti < myTeam.Players.Count; ti++)
                            {
                                var tm = myTeam.Players[ti];
                                if (tm == player || tm == carrier || tm.Role == PlayerRole.GK) continue;
                                if (tm.Position.DistanceSquaredTo(cand) < 36.0f)
                                {
                                    spacingFactor = 0.62f;
                                    break;
                                }
                            }

                            float boxPenBonus = (cand.DistanceTo(oppGoal) < 18.0f && MathF.Abs(cand.Y) < 16.0f) ? 1.28f : 1.0f;
                            float obso = (0.04f + xt) * (0.25f + 0.75f * pc) * (laneBlocked ? 0.58f : 1.15f) * spacingFactor * boxPenBonus;
                            if (c == 0) obso *= 1.05f; // Strong preference for holding zonal formation slot unless lane demands adjustment

                            if (obso > bestObso)
                            {
                                bestObso = obso;
                                bestTarget = cand;
                            }
                        }
                    }

                    Vector2D runTarget = bestTarget;

                    string runDesc = shouldMakeDepthRun ? "Timed Depth Run Behind Defensive Line" : "Holding Onside Zonal Channel";
                    mind.AddOption(runDesc, 0.94f, shouldMakeDepthRun ? "Making an onside shoulder run into high-OBSO space within zone" : "Holding zonal attacking shape ready to combine", true, 0.25f, shouldMakeDepthRun ? (TacticalIntentFlags.TacticalRun | TacticalIntentFlags.AttackingBallOrSpace) : TacticalIntentFlags.None);
                    mind.DesiredPosition = runTarget;
                    return runTarget;
                }

                // Attacking Midfield Positional Support (CM dynamic forward push & passing triangles)
                if (player.Role == PlayerRole.CM)
                {
                    bool isBallSide = (player.HomePosition.Y * carrier.Position.Y >= 0);
                    float maxCmAdvance = oppDefLineX - (attackDir * 2.5f);
                    bool pushAhead = !isBallSide && (carrier.Position.X * attackDir > -18.0f);
                    float rawCmDepthX = pushAhead
                        ? carrier.Position.X + (attackDir * 5.0f)
                        : carrier.Position.X - (attackDir * 9.0f);
                    float cmDepthX = (attackDir > 0) ? MathF.Min(rawCmDepthX, maxCmAdvance) : MathF.Max(rawCmDepthX, maxCmAdvance);
                    float cmY = isBallSide ? (carrier.Position.Y * 0.55f) : ((carrier.Position.Y >= 0) ? -9.5f : 9.5f);
                    Vector2D cmSupport = PitchDimensions.ClampToPitch(new Vector2D(cmDepthX, cmY), 2.0f);

                    mind.AddOption(pushAhead ? "CM Forward Half-Space Run" : "Midfield Passing Triangle Support", 0.85f,
                        pushAhead ? "Pushing ahead of carrier into Zone-14 / half-space to link attack" : "Positioning in passing triangle to support ball carrier",
                        true, 0.15f, pushAhead ? TacticalIntentFlags.TacticalRun : TacticalIntentFlags.None);
                    mind.DesiredPosition = cmSupport;
                    return cmSupport;
                }

                // Defensive rest-defense synchronization
                if (player.Role == PlayerRole.CB || player.Role == PlayerRole.DM)
                {
                    mind.AddOption("Maintain High Line Rest-Defense", 0.82f, "Pushing up to halfway line to lock opponent in their half and counter-press second balls", true, 0.15f);
                    mind.DesiredPosition = baseAnchor;
                    return baseAnchor;
                }

                mind.AddOption("Zonal Attacking Support", 0.75f, "Holding tactical attacking width to stretch opposing defensive block", true, 0.20f);
                mind.DesiredPosition = baseAnchor;
                return baseAnchor;
            }

            // ==========================================
            // 5. DEFENSIVE HIERARCHY: 1ST DEFENDER (PRESSER) VS 2ND DEFENDER (COVER) VS SYNCHRONIZED OFFSIDE TRAP
            // ==========================================
            mind.TacticalRoleDescription = GetDefendingRoleName(player.Role);

            if (oppCarrier != null)
            {
                // 1. Identify 1st Defender (closest goal-side outfield presser) and 2nd Defender (staggered diagonal cover)
                Player? firstDefender = null;
                Player? secondDefender = null;
                float firstDistSq = float.MaxValue;
                float secondDistSq = float.MaxValue;
                int myCount = myTeam.Players.Count;

                Vector2D toOwnGoal = (ownGoal - oppCarrier.Position).Normalized();
                if (toOwnGoal.LengthSquared() < 0.01f) toOwnGoal = new Vector2D(-attackDir, 0f);

                // IFAB Law 12: Opponents must NOT crowd, jockey, or challenge a GK legally holding the ball in hands.
                // Screen short outlet lanes at a respectful >= 6.0m buffer and force GK to distribute long or wait.
                if (oppCarrier.Role == PlayerRole.GK && oppCarrier.GkHoldingInHands)
                {
                    Player? primaryScreener = null;
                    Player? secondaryScreener = null;
                    float s1Sq = float.MaxValue;
                    float s2Sq = float.MaxValue;
                    for (int i = 0; i < myCount; i++)
                    {
                        var tm = myTeam.Players[i];
                        if (tm.IsUnavailable || tm.Role == PlayerRole.GK) continue;
                        float dSq = tm.Position.DistanceSquaredTo(oppCarrier.Position);
                        if (dSq < s1Sq)
                        {
                            s2Sq = s1Sq;
                            secondaryScreener = primaryScreener;
                            s1Sq = dSq;
                            primaryScreener = tm;
                        }
                        else if (dSq < s2Sq)
                        {
                            s2Sq = dSq;
                            secondaryScreener = tm;
                        }
                    }

                    Vector2D perpGk = new Vector2D(-toOwnGoal.Y, toOwnGoal.X);
                    float sideFlip = (oppCarrier.Position.Y * perpGk.Y >= 0f) ? -1.0f : 1.0f;
                    if (player == primaryScreener)
                    {
                        Vector2D screenPos = PitchDimensions.ClampToPitch(oppCarrier.Position + toOwnGoal * 7.2f, 1.0f);
                        if (screenPos.DistanceTo(oppCarrier.Position) < 6.0f)
                        {
                            screenPos = PitchDimensions.ClampToPitch(oppCarrier.Position + toOwnGoal * 6.5f, 1.0f);
                        }
                        mind.AddOption("GK Holding: Respect Law 12 & Screen Outlet", 0.96f,
                            "Holding respectful Law 12 stand-off while cutting off GK central roll lane", true, 0.15f,
                            TacticalIntentFlags.TacticalRun | TacticalIntentFlags.FirstDefender | TacticalIntentFlags.BypassMicroShuffle);
                        mind.DesiredPosition = screenPos;
                        player.DesiredFacing = (oppCarrier.Position - player.Position).Normalized();
                        return screenPos;
                    }
                    if (player == secondaryScreener)
                    {
                        Vector2D screenPos = PitchDimensions.ClampToPitch(oppCarrier.Position + toOwnGoal * 7.6f + perpGk * (sideFlip * 4.5f), 1.0f);
                        mind.AddOption("GK Holding: Screen Flank Outlet", 0.90f,
                            "Holding distance outside box and covering GK flank distribution lane", true, 0.15f,
                            TacticalIntentFlags.TacticalRun | TacticalIntentFlags.BypassMicroShuffle);
                        mind.DesiredPosition = screenPos;
                        player.DesiredFacing = (oppCarrier.Position - player.Position).Normalized();
                        return screenPos;
                    }

                    // Any nearby attacker retreating from a contested box claim clears outside >= 6.5m immediately
                    if (player.Position.DistanceTo(oppCarrier.Position) < 6.5f)
                    {
                        Vector2D retreatDir = (player.Position - oppCarrier.Position).LengthSquared() > 0.05f
                            ? (player.Position - oppCarrier.Position + toOwnGoal).Normalized()
                            : toOwnGoal;
                        Vector2D clearPos = PitchDimensions.ClampToPitch(oppCarrier.Position + retreatDir * 7.0f, 1.0f);
                        mind.AddOption("GK Holding: Clear Box Buffer", 0.92f,
                            "Clearing penalty box stand-off zone while opposing GK holds ball in hands", true, 0.15f,
                            TacticalIntentFlags.TacticalRun | TacticalIntentFlags.BypassMicroShuffle);
                        mind.DesiredPosition = clearPos;
                        player.DesiredFacing = (oppCarrier.Position - player.Position).Normalized();
                        return clearPos;
                    }
                }

                for (int i = 0; i < myCount; i++)
                {
                    var tm = myTeam.Players[i];
                    if (tm.IsUnavailable || tm.Role == PlayerRole.GK) continue;

                    float effectiveDistSq = CalculateEffectiveCarrierDistanceSq(tm, oppCarrier, toOwnGoal);
                    if (effectiveDistSq < firstDistSq)
                    {
                        secondDistSq = firstDistSq;
                        secondDefender = firstDefender;
                        firstDistSq = effectiveDistSq;
                        firstDefender = tm;
                    }
                    else if (effectiveDistSq < secondDistSq)
                    {
                        secondDistSq = effectiveDistSq;
                        secondDefender = tm;
                    }
                }

                // Emergency Cover Switch-Off: if primary presser is beaten/trailing and carrier drives toward goal uncontained,
                // force the best-positioned goal-side defender to abandon man-marking and intercept the breakaway corridor immediately
                float breakawayGoalDist = oppCarrier.Position.DistanceTo(ownGoal);
                bool carrierDrivingGoal = oppCarrier.Velocity.Dot(toOwnGoal) > 2.0f && breakawayGoalDist < 44.0f;
                bool primaryBeatenOrAbsent = firstDefender == null
                    || ((firstDefender.Position - oppCarrier.Position).Dot(toOwnGoal) < -0.35f && firstDefender.Position.DistanceTo(oppCarrier.Position) > 1.8f);
                bool anyGoalSideTightContainer = false;
                for (int i = 0; i < myCount; i++)
                {
                    var tm = myTeam.Players[i];
                    if (tm.IsUnavailable || tm.Role == PlayerRole.GK) continue;
                    Vector2D rel = tm.Position - oppCarrier.Position;
                    if (rel.Length() <= 4.5f && rel.Dot(toOwnGoal) > 0.4f)
                    {
                        anyGoalSideTightContainer = true;
                        break;
                    }
                }
                bool isCarrierUncontainedBreakaway = !(oppCarrier.Role == PlayerRole.GK && oppCarrier.GkHoldingInHands)
                    && carrierDrivingGoal && primaryBeatenOrAbsent && !anyGoalSideTightContainer;
                Player? emergencyInterceptor = null;
                Vector2D emergencyCutoffSpot = oppCarrier.Position;
                if (isCarrierUncontainedBreakaway)
                {
                    emergencyCutoffSpot = PitchDimensions.ClampToPitch(
                        Vector2D.Lerp(oppCarrier.Position + oppCarrier.Velocity * 0.55f, ownGoal, 0.28f), 1.0f);
                    float bestEmergEta = float.MaxValue;
                    for (int i = 0; i < myCount; i++)
                    {
                        var tm = myTeam.Players[i];
                        if (tm.IsUnavailable || tm.Role == PlayerRole.GK || tm == firstDefender) continue;
                        if ((tm.Position - oppCarrier.Position).Dot(toOwnGoal) <= 0.8f) continue;

                        float dSpot = tm.Position.DistanceTo(emergencyCutoffSpot);
                        float vAlong = (dSpot > 0.05f) ? tm.Velocity.Dot((emergencyCutoffSpot - tm.Position) / dSpot) : 0f;
                        float eta = PlayerAttributes.ComputeMorinArrivalTime(
                            vAlong, tm.Attributes.GetMaxSprintSpeed(), tm.Attributes.GetMaxAcceleration(),
                            tm.Attributes.GetMaxDeceleration(), MathF.Max(0f, dSpot - Ball.PhysicalContactRadius));
                        bool isDefensiveRole = tm.Role == PlayerRole.CB || tm.Role == PlayerRole.LB || tm.Role == PlayerRole.RB || tm.Role == PlayerRole.DM || tm.Role == PlayerRole.CM;
                        float roleBonus = isDefensiveRole ? -0.30f : 0.45f;
                        if (eta + roleBonus < bestEmergEta)
                        {
                            bestEmergEta = eta + roleBonus;
                            emergencyInterceptor = tm;
                        }
                    }
                }

                if (emergencyInterceptor == player)
                {
                    mind.AddOption("Emergency Breakaway Intercept", 0.99f,
                        "Abandoning man mark to cut off uncontested attacker driving toward goal", true, 0.15f,
                        TacticalIntentFlags.PrimaryHunter | TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.CloseDown | TacticalIntentFlags.FirstDefender | TacticalIntentFlags.BypassMicroShuffle);
                    mind.DesiredPosition = emergencyCutoffSpot;
                    player.DesiredFacing = (emergencyCutoffSpot - player.Position).Normalized();
                    return emergencyCutoffSpot;
                }

                // --- ROLE A: 1ST DEFENDER (CONTAIN, DELAY, CLOSE ANGLES & COMMIT ON CLEAR OPENING) ---
                if (firstDefender == player && !(oppCarrier.Role == PlayerRole.GK && oppCarrier.GkHoldingInHands))
                {
                    float distToCarrier = player.Position.DistanceTo(oppCarrier.Position);
                    Vector2D carrierToDef = player.Position - oppCarrier.Position;
                    float goalSideAlign = (carrierToDef.LengthSquared() > 0.01f) ? carrierToDef.Normalized().Dot(toOwnGoal) : 1.0f;

                    float myMaxSpd = MathF.Max(4.5f, player.Attributes.GetMaxSprintSpeed());
                    float closeTime = MathUtils.Clamp(distToCarrier / myMaxSpd, 0.12f, 1.15f);
                    float carrierSpdSq = oppCarrier.Velocity.LengthSquared();
                    Vector2D predictedCarrierPos = oppCarrier.Position + oppCarrier.Velocity * (closeTime * 0.72f);

                    float distToBallPos = player.Position.DistanceTo(ball.Position);
                    // Clear tackle opening: heavy sprint touch, off-balance/cut/shield, hesitated hold (>0.65s), ball exposed within step-in reach (<=1.95m), or defending danger zone (<32m)
                    bool carrierExposedOrMistake = oppCarrier.DribblePace == DribblePaceState.SprintBurst
                        || oppCarrier.DribblePace == DribblePaceState.CuttingTakeOn
                        || oppCarrier.DribblePace == DribblePaceState.ShieldingTouch
                        || oppCarrier.BodyBalance < 0.82f
                        || oppCarrier.MentalityState.IsCrumbling
                        || oppCarrier.CarrierHoldTime > 0.48f
                        || oppCarrier.Velocity.LengthSquared() < 16.0f
                        || distToBallPos <= 2.05f;
                    bool boxTackleTrigger = (breakawayGoalDist < 36.0f && distToCarrier <= 2.85f && goalSideAlign > 0.12f);
                    bool highPressTrigger = (player.Role == PlayerRole.ST || player.Role == PlayerRole.LW || player.Role == PlayerRole.RW)
                        && (oppCarrier.Position.X * attackDir > 18.0f)
                        && distToCarrier <= 6.0f;
                    bool shouldCommitTackle = (carrierExposedOrMistake && distToCarrier <= 3.1f)
                        || boxTackleTrigger
                        || (highPressTrigger && oppCarrier.Facing.Dot(toOwnGoal) < 0.25f);

                    // Show carrier outside: stand on goal-side line biased slightly toward pitch center (|Y| -> 0) to shut central shooting/pass lanes
                    Vector2D perpGoal = new Vector2D(-toOwnGoal.Y, toOwnGoal.X);
                    float insideBiasSign = (MathF.Abs(oppCarrier.Position.Y) > 4.0f)
                        ? -MathF.Sign(oppCarrier.Position.Y) * MathF.Sign(perpGoal.Y == 0f ? 1f : perpGoal.Y)
                        : 0f;

                    Vector2D pressTarget;
                    if (shouldCommitTackle)
                    {
                        if (distToCarrier <= 3.2f)
                        {
                            Vector2D carrierFacing = (oppCarrier.Facing.LengthSquared() > 0.01f) ? oppCarrier.Facing.Normalized() : -toOwnGoal;
                            float behindDot = (carrierToDef.LengthSquared() > 0.01f) ? carrierToDef.Normalized().Dot(carrierFacing) : 0f;
                            Vector2D sideAxis = new Vector2D(-carrierFacing.Y, carrierFacing.X);
                            float latOffset = carrierToDef.Dot(sideAxis);
                            if (behindDot < -0.15f && MathF.Abs(latOffset) < 0.65f)
                            {
                                // Behind/trailing a turning carrier: slice infield onto goal-side recovery shoulder instead of getting circled
                                float flankSign = (toOwnGoal.Dot(sideAxis) >= 0f) ? 1.0f : ((latOffset >= 0f) ? 1.0f : -1.0f);
                                pressTarget = oppCarrier.Position + oppCarrier.Velocity * 0.14f + sideAxis * (flankSign * 0.85f) + toOwnGoal * 0.65f;
                            }
                            else if (goalSideAlign > 0.35f && distToBallPos <= 1.35f && oppCarrier.BodyBalance < 0.90f)
                            {
                                pressTarget = ball.Position + oppCarrier.Velocity * 0.08f;
                            }
                            else
                            {
                                // Anchor goal-side of carrier's body + velocity lead so circular spins don't lure defender past center of mass
                                pressTarget = oppCarrier.Position + oppCarrier.Velocity * 0.14f + toOwnGoal * 0.42f;
                            }
                        }
                        else
                        {
                            pressTarget = predictedCarrierPos + toOwnGoal * 0.45f;
                        }
                    }
                    else if (carrierSpdSq > 0.25f && goalSideAlign < 0.35f)
                    {
                        // Trailing/beside carrier: sprint onto goal-side recovery angle instead of diving behind back
                        float cutOffDepth = MathUtils.Clamp(distToCarrier * 0.32f, 1.00f, 2.35f);
                        pressTarget = predictedCarrierPos + toOwnGoal * cutOffDepth;
                    }
                    else
                    {
                        // Disciplined containment stand-off (1.45m - 1.85m goal-side) tracking carrier's lateral cut velocity
                        float containDist = (breakawayGoalDist < 24.0f) ? 1.45f : 1.85f;
                        float leadLeadT = MathUtils.Clamp(distToCarrier * 0.075f, 0.08f, 0.24f);
                        Vector2D baseFocal = (distToCarrier > 3.8f) ? predictedCarrierPos : (oppCarrier.Position + oppCarrier.Velocity * leadLeadT);
                        pressTarget = baseFocal + toOwnGoal * containDist + perpGoal * (insideBiasSign * 0.40f);
                    }

                    pressTarget = PitchDimensions.ClampToPitch(pressTarget, 0.5f);

                    bool carrierInOppHalf = (oppCarrier.Position.X * attackDir) > 0.0f;
                    bool isShadowContain = !shouldCommitTackle && (goalSideAlign > 0.20f || carrierInOppHalf);
                    TacticalIntentFlags pressFlags = shouldCommitTackle
                        ? (TacticalIntentFlags.PrimaryHunter | TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.CloseDown | TacticalIntentFlags.FirstDefender | TacticalIntentFlags.BypassMicroShuffle)
                        : (isShadowContain
                            ? (TacticalIntentFlags.TacticalRun | TacticalIntentFlags.FirstDefender | TacticalIntentFlags.BypassMicroShuffle)
                            : (TacticalIntentFlags.PrimaryHunter | TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.FirstDefender | TacticalIntentFlags.BypassMicroShuffle));

                    mind.AddOption(
                        shouldCommitTackle ? "1st Defender: Close Down & Tackle" : "1st Defender: Press, Contain & Close Angle",
                        0.98f,
                        shouldCommitTackle ? "Attacking exposed ball/mistake on goal-side angle" : "Delaying carrier goal-side, shutting central lane, waiting for mistake",
                        true, 0.15f, pressFlags);
                    mind.DesiredPosition = pressTarget;
                    player.DesiredFacing = (oppCarrier.Position - player.Position).Normalized();
                    return pressTarget;
                }

                // --- ROLE B: 2ND DEFENDER (STAGGERED DIAGONAL COVER SHADOW & PASSING LANE INTERCEPTOR) ---
                // Only skip if 2nd defender is a CB and carrier is wide on the flank (|Y| >= 14m) unless carrier is an uncontained box breakaway
                if (secondDefender == player && !(oppCarrier.Role == PlayerRole.GK && oppCarrier.GkHoldingInHands) && (player.Role != PlayerRole.CB || MathF.Abs(oppCarrier.Position.Y) < 14.0f || (isCarrierUncontainedBreakaway && breakawayGoalDist < 28.0f)))
                {
                    Vector2D perpToGoal = new Vector2D(-toOwnGoal.Y, toOwnGoal.X);
                    float firstDefLat = (firstDefender != null) ? (firstDefender.Position - oppCarrier.Position).Dot(perpToGoal) : 0f;
                    // Cover on the opposite lateral flank from the 1st defender (biasing toward central goal corridor if centered)
                    float coverSideSign = (MathF.Abs(firstDefLat) > 0.25f)
                        ? -MathF.Sign(firstDefLat)
                        : ((oppCarrier.Position.Y * perpToGoal.Y >= 0f) ? -1.0f : 1.0f);

                    Vector2D coverTarget = oppCarrier.Position + toOwnGoal * 3.9f + perpToGoal * (coverSideSign * 1.8f);
                    if (firstDefender != null && coverTarget.DistanceTo(firstDefender.Position) < 2.6f)
                    {
                        Vector2D awayFromFirst = (coverTarget - firstDefender.Position).Normalized();
                        if (awayFromFirst.LengthSquared() < 0.01f) awayFromFirst = (toOwnGoal + perpToGoal * coverSideSign).Normalized();
                        coverTarget = firstDefender.Position + awayFromFirst * 2.7f;
                        // Keep cover buffer within [3.3m, 5.2m] of carrier
                        Vector2D fromCarrier = coverTarget - oppCarrier.Position;
                        float dFromCarrier = fromCarrier.Length();
                        if (dFromCarrier > 5.2f) coverTarget = oppCarrier.Position + (fromCarrier / dFromCarrier) * 5.0f;
                        else if (dFromCarrier < 3.3f && dFromCarrier > 0.01f) coverTarget = oppCarrier.Position + (fromCarrier / dFromCarrier) * 3.5f;
                    }
                    coverTarget = PitchDimensions.ClampToPitch(coverTarget, 1.0f);

                    mind.AddOption("2nd Defender: Cover Shadow & Support", 0.90f, "Staggered diagonal cover 3.9m goal-side to avoid crowding 1st defender and cut off dribble cuts", true, 0.10f, TacticalIntentFlags.TacticalRun);
                    mind.DesiredPosition = coverTarget;
                    player.DesiredFacing = (oppCarrier.Position - player.Position).Normalized();
                    return coverTarget;
                }

                // Helper to clamp settled non-threat rest defense outfield players to within <= 6.0m of their tactical anchor (AC-4.3).
                // Dynamically bypassed whenever a player breaks formation to track an attacking threat or intercept a breakaway.
                Vector2D ClampRestDefenseAnchor(Vector2D targetPos)
                {
                    Vector2D anchor = player.HomePosition;
                    Vector2D delta = targetPos - anchor;
                    if (delta.Length() > 5.90f)
                    {
                        targetPos = anchor + delta.Normalized() * 5.90f;
                    }
                    mind.DesiredPosition = targetPos;
                    return targetPos;
                }

                // --- ROLE C: SYNCHRONIZED BACKLINE DEFENSIVE UNIT & DYNAMIC CRESCENT SHAPE ---
                if (player.Role == PlayerRole.CB || player.Role == PlayerRole.LB || player.Role == PlayerRole.RB)
                {
                    float ballXAttack = ball.Position.X * attackDir;
                    
                    // Continuous Smooth Backline Depth Curve (eliminating rigid piecewise coordinate cuts)
                    float normBallProgress = (ballXAttack + PitchDimensions.HalfLength) / PitchDimensions.Length;
                    float deepBoxDepth = (myTeam.Tactics.Style == TacticalStyle.Catenaccio) ? -42.5f : -39.5f;
                    float highLineDepth = (myTeam.Tactics.Style == TacticalStyle.Catenaccio) ? -22.0f :
                                          (myTeam.Tactics.Style == TacticalStyle.DirectCounter) ? -14.0f : -6.5f;
                    float tacticalPressBias = (myTeam.Tactics.PressingLine - 0.50f) * 8.0f;

                    float smoothT = 1.0f / (1.0f + MathF.Exp(-4.8f * (normBallProgress - 0.46f)));
                    float baseOffsetFromMidfield = deepBoxDepth + (highLineDepth - deepBoxDepth) * smoothT + tacticalPressBias;

                    if (ballXAttack < -10.0f)
                    {
                        baseOffsetFromMidfield = MathF.Min(baseOffsetFromMidfield, ballXAttack - 3.0f);
                    }
                    baseOffsetFromMidfield = MathF.Max(-42.5f, MathF.Min(-3.5f, baseOffsetFromMidfield));

                    // SMART CONDITIONAL OFFSIDE TRAP VS BREAKTHROUGH RISK GUARD (PMC11130910, PMC6985566):
                    // Negative oppCarrier.Velocity.X * attackDir means opponent is advancing toward OUR goal; positive means regressing.
                    bool oppMovingForwardToUs = (oppCarrier.Velocity.X * attackDir < -0.7f);
                    bool oppCarrierRegressing = (oppCarrier.Velocity.X * attackDir > 0.35f)
                        || (oppCarrier.Facing.X * attackDir > 0.35f && oppCarrier.Velocity.X * attackDir > -0.35f);
                    float presserDist = firstDefender != null ? firstDefender.Position.DistanceTo(oppCarrier.Position) : 99f;
                    bool carrierTightlyPressed = presserDist <= 3.6f;

                    float backMinX = float.MaxValue, backMaxX = float.MinValue;
                    int backCount = 0;
                    for (int b = 0; b < myCount; b++)
                    {
                        var bp = myTeam.Players[b];
                        if (bp.IsUnavailable) continue;
                        if (bp.Role == PlayerRole.CB || bp.Role == PlayerRole.LB || bp.Role == PlayerRole.RB)
                        {
                            float bx = bp.Position.X * attackDir;
                            if (bx < backMinX) backMinX = bx;
                            if (bx > backMaxX) backMaxX = bx;
                            backCount++;
                        }
                    }
                    bool isBacklineCohesive = (backCount >= 3) && ((backMaxX - backMinX) <= 7.5f) && (MathF.Abs(backMinX - baseOffsetFromMidfield) <= 7.5f);

                    bool hasBreakingShoulderThreat = false;
                    for (int o = 0; o < oppTeam.Players.Count; o++)
                    {
                        var oppAtt = oppTeam.Players[o];
                        if (oppAtt.IsUnavailable || oppAtt.Role == PlayerRole.GK || oppAtt == oppCarrier) continue;
                        float attX = oppAtt.Position.X * attackDir;
                        float relToLine = attX - baseOffsetFromMidfield;
                        bool oppSprintingBehind = (oppAtt.Velocity.X * attackDir < -1.8f) || oppAtt.IsSprintLatched;
                        // Only treat as live breakthrough if carrier isn't stalled/tightly pressed (or attacker hasn't already stepped offside in front)
                        bool alreadyCaughtOffside = (attX < backMinX - 0.35f) && (!oppMovingForwardToUs || carrierTightlyPressed);
                        if (!alreadyCaughtOffside && relToLine <= 6.5f && relToLine >= -4.0f && oppSprintingBehind)
                        {
                            hasBreakingShoulderThreat = true;
                            break;
                        }
                    }

                    bool highLinePressTrigger = (myTeam.Tactics.Style == TacticalStyle.Gegenpress
                        || myTeam.Tactics.Style == TacticalStyle.HighPress
                        || myTeam.Tactics.Style == TacticalStyle.TikiTaka
                        || myTeam.Tactics.PressingLine >= 0.56f)
                        && (presserDist <= 4.6f && oppCarrier.Velocity.X * attackDir > -1.0f);
                    bool highBreakthroughRisk = (oppMovingForwardToUs && !(carrierTightlyPressed && oppCarrier.Velocity.X * attackDir > -1.2f))
                        || hasBreakingShoulderThreat
                        || !isBacklineCohesive;
                    bool offsideTrapTriggered = false;

                    if (highBreakthroughRisk && oppCarrier.Velocity.X * attackDir < -0.7f)
                    {
                        // Opponent attacking at pace or runner bursting shoulder: DROP smoothly to deny behind-line breakthrough!
                        float dropSpeed = MathF.Max(1.2f, MathF.Abs(oppCarrier.Velocity.X * attackDir));
                        float retreatCushion = MathF.Min(6.0f, 1.5f + dropSpeed * 0.85f);
                        baseOffsetFromMidfield -= retreatCushion;
                    }
                    else if (!highBreakthroughRisk && (oppCarrierRegressing || carrierTightlyPressed || highLinePressTrigger)
                        && ballXAttack > -18.0f && ballXAttack < 24.0f && myTeam.Tactics.Style != TacticalStyle.ParkTheBus)
                    {
                        // Coordinated offside trap step-up: push flat backline together to catch runners offside
                        float trapStep = 3.0f + myTeam.Tactics.PressingLine * 2.2f;
                        baseOffsetFromMidfield += trapStep;
                        offsideTrapTriggered = true;
                    }

                    baseOffsetFromMidfield = MathF.Max(-41.5f, MathF.Min(-3.5f, baseOffsetFromMidfield));

                    float syncDefLineX = baseOffsetFromMidfield * attackDir;
                    float minLineX = (attackDir > 0) ? -PitchDimensions.HalfLength + 12.0f : -PitchDimensions.HalfLength + 5.0f;
                    float maxLineX = (attackDir > 0) ? PitchDimensions.HalfLength - 5.0f : PitchDimensions.HalfLength - 12.0f;
                    syncDefLineX = MathF.Max(minLineX, MathF.Min(maxLineX, syncDefLineX));

                    // DYNAMIC DEFENSIVE CRESCENT & DIAGONAL COVER SHAPE (Flattened into straight horizontal wall when offside trap springs)
                    float lateralBallY = ball.Position.Y;
                    float defY;
                    float defDepthX = syncDefLineX;

                    if (player.Role == PlayerRole.LB)
                    {
                        bool isNearSide = (attackDir > 0) ? (lateralBallY < 0) : (lateralBallY > 0);
                        if (isNearSide)
                        {
                            defY = (attackDir > 0) ? MathF.Max(-27.5f, MathF.Min(-13.5f, lateralBallY * 0.90f)) : MathF.Min(27.5f, MathF.Max(13.5f, lateralBallY * 0.90f));
                            if (!offsideTrapTriggered) defDepthX += (attackDir * 2.0f);
                        }
                        else
                        {
                            defY = (attackDir > 0) ? -12.5f : 12.5f; // Maintain horizontal back-four width against weak-side switches
                            if (!offsideTrapTriggered) defDepthX -= (attackDir * 1.0f);
                        }
                    }
                    else if (player.Role == PlayerRole.RB)
                    {
                        bool isNearSide = (attackDir > 0) ? (lateralBallY > 0) : (lateralBallY < 0);
                        if (isNearSide)
                        {
                            defY = (attackDir > 0) ? MathF.Min(27.5f, MathF.Max(13.5f, lateralBallY * 0.90f)) : MathF.Max(-27.5f, MathF.Min(-13.5f, lateralBallY * 0.90f));
                            if (!offsideTrapTriggered) defDepthX += (attackDir * 2.0f);
                        }
                        else
                        {
                            defY = (attackDir > 0) ? 12.5f : -12.5f;
                            if (!offsideTrapTriggered) defDepthX -= (attackDir * 1.0f);
                        }
                    }
                    else // Center Backs
                    {
                        if (myTeam.Tactics.Style == TacticalStyle.Catenaccio && player.Number == 4 && !offsideTrapTriggered)
                        {
                            defY = player.HomePosition.Y * 0.85f + lateralBallY * 0.15f;
                            defDepthX -= (attackDir * 2.0f);
                        }
                        else
                        {
                            // Preserve distinct formation slot Y for each CB so CBs maintain healthy horizontal spacing
                            defY = MathF.Abs(player.HomePosition.Y) >= 4.5f
                                ? player.HomePosition.Y
                                : ((player.Number % 2 == 0) ? 6.0f : -6.0f);
                        }
                    }

                    // Check for Goal-Side Zonal-Sector Man-to-Man Marking without shattering offside trap or backline formation (PMC8805357)
                    Player? dangerousRunner = null;
                    float bestRunnerPerception = 0f;
                    bool bestRunnerIsBreaking = false;
                    float minRunnerDist = 999f;
                    for (int o = 0; o < oppTeam.Players.Count; o++)
                    {
                        var opp = oppTeam.Players[o];
                        if (opp.Role == PlayerRole.GK || opp == oppCarrier) continue;

                        bool inSector = false;
                        if (player.Role == PlayerRole.CB)
                        {
                            bool sameSideAsHome = (opp.Position.Y * player.HomePosition.Y >= -3.5f);
                            inSector = MathF.Abs(opp.Position.Y) <= 15.0f && (sameSideAsHome || MathF.Abs(opp.Position.Y - player.HomePosition.Y) <= 13.5f);
                        }
                        else if (player.Role == PlayerRole.LB)
                        {
                            inSector = (attackDir > 0 ? opp.Position.Y <= -5.0f : opp.Position.Y >= 5.0f);
                        }
                        else if (player.Role == PlayerRole.RB)
                        {
                            inSector = (attackDir > 0 ? opp.Position.Y >= 5.0f : opp.Position.Y <= -5.0f);
                        }

                        bool isOppBreakingTowardGoal = (opp.Velocity.X * attackDir < -1.8f) || opp.IsSprintLatched;
                        bool isBehindOrLevelWithLine = (opp.Position.X - syncDefLineX) * attackDir <= 2.2f;
                        bool isNearDefLine = (opp.Position.X * attackDir < baseOffsetFromMidfield + 8.0f);
                        float distOppToOwnGoal = opp.Position.DistanceTo(ownGoal);
                        bool isDangerousGoalThreat = distOppToOwnGoal < 23.0f && inSector;
                        bool isBreakingAttacker = inSector && (isOppBreakingTowardGoal || isBehindOrLevelWithLine || isDangerousGoalThreat);

                        float maxTrackingDist = isBreakingAttacker ? 15.0f : 9.0f;

                        if (inSector && (isNearDefLine || isBreakingAttacker))
                        {
                            float d = player.Position.DistanceTo(opp.Position);
                            if (d < maxTrackingDist && d < minRunnerDist)
                            {
                                float visionQuality = CalculateVisualPerception(player, opp.Position, myTeam, oppTeam, ball, opp);
                                if (visionQuality > 0.0f)
                                {
                                    minRunnerDist = d;
                                    dangerousRunner = opp;
                                    bestRunnerPerception = visionQuality;
                                    bestRunnerIsBreaking = isOppBreakingTowardGoal || isDangerousGoalThreat;
                                }
                            }
                        }
                    }

                    if (dangerousRunner != null && !offsideTrapTriggered)
                    {
                        float leadTime = (bestRunnerPerception >= 0.80f) ? 0.60f : 0.25f;
                        Vector2D predictedRunnerPos = dangerousRunner.Position + dangerousRunner.Velocity * leadTime;
                        Vector2D toGoal = (ownGoal - predictedRunnerPos).Normalized();
                        Vector2D toCarrierVec = oppCarrier.Position - predictedRunnerPos;
                        float distCarrierToRunner = toCarrierVec.Length();
                        Vector2D toCarrierNorm = (distCarrierToRunner > 0.5f) ? (toCarrierVec / distCarrierToRunner) : toGoal;

                        bool isBoxThreat = dangerousRunner.Position.DistanceTo(ownGoal) < 22.0f;
                        // Prefer blocking the passing lane whenever runner is outside direct scoring range & lane coverage is viable;
                        // switch to tight man-to-man marking when lane coverage cannot protect goal (box threat, breakaway sprint, or short cross distance)
                        bool canScreenPassingLane = !bestRunnerIsBreaking && !isBoxThreat && distCarrierToRunner >= 7.0f;
                        Vector2D tightMarkPos;
                        if (!canScreenPassingLane)
                        {
                            // Tight Man-to-Man Goal-Side Marking
                            Vector2D coverDir = (toGoal * 0.74f + toCarrierNorm * 0.26f).Normalized();
                            tightMarkPos = PitchDimensions.ClampToPitch(predictedRunnerPos + coverDir * 1.45f, 1.5f);

                            string markLabel = bestRunnerIsBreaking
                                ? $"Man-Mark Breakaway Runner #{dangerousRunner.Number}"
                                : $"Man-Mark Box Threat #{dangerousRunner.Number}";
                            mind.AddOption(markLabel, 0.96f,
                                $"Lane coverage insufficient; tightly man-marking #{dangerousRunner.Number} {dangerousRunner.Name} goal-side", true, 0.15f, bestRunnerIsBreaking ? (TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.TacticalRun) : TacticalIntentFlags.TacticalRun);
                            mind.DesiredPosition = tightMarkPos;
                            player.DesiredFacing = (oppCarrier.Position - player.Position).Normalized();
                            return tightMarkPos;
                        }

                        // Screen likely passing lane between carrier and attacker while keeping backline shape
                        float laneShadeDist = MathUtils.Clamp(distCarrierToRunner * 0.28f, 2.5f, 4.6f);
                        Vector2D passLaneDir = (toCarrierNorm * 0.74f + toGoal * 0.26f).Normalized();
                        tightMarkPos = PitchDimensions.ClampToPitch(predictedRunnerPos + passLaneDir * laneShadeDist, 1.5f);

                        float maxStepForward = 3.2f;
                        float maxStepBehind = 3.2f;
                        float minDefX = (attackDir > 0) ? (syncDefLineX - maxStepBehind) : (syncDefLineX - maxStepForward);
                        float maxDefX = (attackDir > 0) ? (syncDefLineX + maxStepForward) : (syncDefLineX + maxStepBehind);
                        float clampedX = MathF.Max(minDefX, MathF.Min(maxDefX, tightMarkPos.X));
                        float pitchLimitMinX = (attackDir > 0) ? -PitchDimensions.HalfLength + 8.0f : -PitchDimensions.HalfLength + 4.0f;
                        float pitchLimitMaxX = (attackDir > 0) ? PitchDimensions.HalfLength - 4.0f : PitchDimensions.HalfLength - 8.0f;
                        clampedX = MathF.Max(pitchLimitMinX, MathF.Min(pitchLimitMaxX, clampedX));
                        tightMarkPos = new Vector2D(clampedX, tightMarkPos.Y);

                        mind.AddOption($"Pass-Lane Screen #{dangerousRunner.Number}", 0.95f, $"Positioning in passing lane toward #{dangerousRunner.Number} {dangerousRunner.Name}", true, 0.15f, TacticalIntentFlags.TacticalRun);
                        mind.DesiredPosition = tightMarkPos;
                        player.DesiredFacing = (oppCarrier.Position - player.Position).Normalized();
                        return ClampRestDefenseAnchor(tightMarkPos);
                    }

                    Vector2D defPos = new Vector2D(defDepthX, defY);
                    defPos = PitchDimensions.ClampToPitch(defPos, 2.0f);

                    if (offsideTrapTriggered)
                    {
                        mind.AddOption("Offside Trap Step-Up", 0.96f,
                            $"Stepping up in flat line to {syncDefLineX:F1}m to catch attackers offside",
                            true, 0.12f, TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.TacticalRun);
                    }
                    else
                    {
                        mind.AddOption("Synchronized Backline Box Shield", 0.93f, "Holding compact synchronized defensive shell to seal 18-yard box", true, 0.15f);
                    }
                    mind.DesiredPosition = defPos;
                    player.DesiredFacing = (oppCarrier.Position - player.Position).Normalized();

                    bool isDefendingOwnHalf = (ballXAttack < -4.0f) || (oppCarrier.Velocity.X * attackDir < -1.5f);
                    return isDefendingOwnHalf ? defPos : ClampRestDefenseAnchor(defPos);
                }

                // Check for Defensive Recovery Sprint: ONLY triggered for beaten defenders or true goal-side box emergencies so shape doesn't shatter
                float distCarrierToOwnGoal = oppCarrier.Position.DistanceTo(ownGoal);
                bool isCarrierDrivingAtGoal = oppCarrier.Velocity.X * attackDir < -2.0f;
                bool isDefensiveTransition = isCarrierDrivingAtGoal && (distCarrierToOwnGoal < 42.0f);
                bool isDefenderBeaten = (player.Position.X - oppCarrier.Position.X) * attackDir > 1.5f;
                bool isOnCarrierFlank = MathF.Abs(oppCarrier.Position.Y - player.HomePosition.Y) < 18.0f || distCarrierToOwnGoal < 30.0f;
                bool isEligibleRecoverer = (player.Role == PlayerRole.DM || (player.Role == PlayerRole.CM && distCarrierToOwnGoal < 34.0f) || ((player.Role == PlayerRole.CB || player.Role == PlayerRole.LB || player.Role == PlayerRole.RB) && (isDefenderBeaten || distCarrierToOwnGoal < 30.0f)));

                if (isDefensiveTransition && isOnCarrierFlank && isEligibleRecoverer)
                {
                    float carrierVision = CalculateVisualPerception(player, oppCarrier.Position, myTeam, oppTeam, ball, oppCarrier);
                    float leadFactor = (carrierVision >= 0.80f) ? 0.85f : (carrierVision > 0f ? 0.45f : 0.20f);
                    Vector2D predictedBreakaway = oppCarrier.Position + oppCarrier.Velocity * leadFactor;
                    Vector2D recoveryBase = Vector2D.Lerp(predictedBreakaway, ownGoal, 0.42f);

                    // Stagger recovery lanes laterally by role/side so multiple recovering defenders do not converge on one point
                    float laneOffsetY = player.Role switch
                    {
                        PlayerRole.LB => (attackDir > 0) ? -6.5f : 6.5f,
                        PlayerRole.RB => (attackDir > 0) ? 6.5f : -6.5f,
                        PlayerRole.CB => (player.Number % 2 == 0) ? 3.2f : -3.2f,
                        _ => (player.HomePosition.Y >= 0f) ? 4.0f : -4.0f
                    };
                    Vector2D recoveryTarget = new Vector2D(recoveryBase.X, recoveryBase.Y * 0.65f + laneOffsetY * 0.55f);
                    if (firstDefender != null && recoveryTarget.DistanceTo(firstDefender.Position) < 2.8f)
                    {
                        Vector2D away = (recoveryTarget - firstDefender.Position).Normalized();
                        if (away.LengthSquared() < 0.01f) away = toOwnGoal;
                        recoveryTarget = firstDefender.Position + away * 3.0f;
                    }
                    recoveryTarget = PitchDimensions.ClampToPitch(recoveryTarget, 1.0f);

                    mind.AddOption("Defensive Recovery Sprint", 0.96f, "Breaking formation lock to sprint on staggered inside diagonal and cut off carrier breakaway", true, 0.15f, TacticalIntentFlags.TacticalRun);
                    mind.DesiredPosition = recoveryTarget;
                    player.DesiredFacing = (recoveryTarget - player.Position).Normalized();
                    return recoveryTarget;
                }

                // --- ROLE D: FORWARDS & WIDE MIDFIELDERS DEFENDING (ST, LW, RW, CAM, RM, LM) MID-BLOCK & ONSIDE SCREENING ---
                if (player.Role == PlayerRole.ST || player.Role == PlayerRole.LW || player.Role == PlayerRole.RW || player.Role == PlayerRole.CAM || player.Role == PlayerRole.RM || player.Role == PlayerRole.LM)
                {
                    float oppDefLineX = FindOpponentOffsideLineX(oppTeam, attackDir);
                    // Stay at least 3.0m strictly ONSIDE of the opponent's deepest defender
                    float maxOnsideX = oppDefLineX - (attackDir * 3.0f);
                    float curOffsideExcess = (player.Position.X - oppDefLineX) * attackDir;
                    if (player.Position.X * attackDir > 0.05f && (player.Position.X - ball.Position.X) * attackDir > 0.10f && curOffsideExcess > 0.15f)
                    {
                        Vector2D urgentOnside = PitchDimensions.ClampToPitch(new Vector2D(maxOnsideX, player.Position.Y), 1.5f);
                        mind.AddOption("Defending Offside Recovery", 0.95f, "Retreating urgently behind opponent offside line on turnover", true, 0.08f,
                            TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.OffsideRecovery | TacticalIntentFlags.TacticalRun);
                        mind.DesiredPosition = urgentOnside;
                        player.DesiredFacing = new Vector2D(-attackDir, 0f);
                        return urgentOnside;
                    }

                    // Strikers stay near transition zone (primary striker at -12m, second striker drops to -22m in 4-4-2 to screen midfield)
                    bool isSecondStriker = (player.Role == PlayerRole.ST && player.HomePosition.Y < 0) || (player.Role == PlayerRole.CAM && player.HomePosition.Y < 0);
                    float minFwdDepthX = (attackDir > 0) ? (isSecondStriker ? -22.0f : -12.0f) : (isSecondStriker ? 22.0f : 12.0f);
                    float safeX;
                    if (player.Role == PlayerRole.ST)
                    {
                        safeX = (attackDir > 0) ? MathF.Max(minFwdDepthX, MathF.Min(player.HomePosition.X, maxOnsideX))
                                                : MathF.Min(minFwdDepthX, MathF.Max(player.HomePosition.X, maxOnsideX));
                    }
                    else
                    {
                        float wingMidDepthX = (attackDir > 0) ? -26.0f : 26.0f;
                        safeX = (attackDir > 0) ? MathF.Max(wingMidDepthX, MathF.Min(player.HomePosition.X, maxOnsideX))
                                                : MathF.Min(wingMidDepthX, MathF.Max(player.HomePosition.X, maxOnsideX));
                    }

                    // Position in assigned channel to screen passing lanes (wide midfielders tuck into half-spaces to deny central corridor)
                    float tuckRatio = (player.Role == PlayerRole.RM || player.Role == PlayerRole.LM) ? 0.55f : 0.85f;
                    float channelY = player.HomePosition.Y * tuckRatio + (ball.Position.Y * 0.25f);
                    Vector2D screenPos = new Vector2D(safeX, channelY);
                    screenPos = PitchDimensions.ClampToPitch(screenPos, 2.0f);

                    mind.AddOption("Mid-Block Pressing Screen", 0.88f, "Holding onside mid-block screen in assigned channel to cut passing lanes", true, 0.08f);
                    mind.DesiredPosition = screenPos;
                    player.DesiredFacing = (oppCarrier.Position - player.Position).Normalized();
                    return ClampRestDefenseAnchor(screenPos);
                }

                // Midfield Screen (DM, CM): Track late midfield runners in Zone 14
                // AND form compact edge-of-box shield when ball enters defensive third
                if (player.Role == PlayerRole.DM || player.Role == PlayerRole.CM)
                {
                    Player? midRunner = null;
                    float minMidDist = 999f;
                    bool midRunnerBreaking = false;
                    for (int o = 0; o < oppTeam.Players.Count; o++)
                    {
                        var opp = oppTeam.Players[o];
                        if (opp == oppCarrier || opp.Role == PlayerRole.GK) continue;
                        bool isThreateningRunner = opp.Role == PlayerRole.CAM || opp.Role == PlayerRole.CM || opp.Role == PlayerRole.ST ||
                            (opp.Velocity.X * attackDir < -2.0f) || opp.Position.DistanceTo(ownGoal) < 32.0f;
                        if (isThreateningRunner)
                        {
                            float d = player.Position.DistanceTo(opp.Position);
                            float maxTrack = (opp.Position.DistanceTo(ownGoal) < 32.0f) ? 14.5f : 11.0f;
                            if (d < maxTrack && d < minMidDist && CalculateVisualPerception(player, opp.Position, myTeam, oppTeam, ball, opp) > 0.0f)
                            {
                                minMidDist = d;
                                midRunner = opp;
                                midRunnerBreaking = (opp.Velocity.X * attackDir < -1.8f) || (opp.Position.DistanceTo(ownGoal) < 30.0f);
                            }
                        }
                    }

                    if (midRunner != null && (midRunnerBreaking || ball.Position.X * attackDir >= -4.0f))
                    {
                        Vector2D predictedMidRunner = midRunner.Position + midRunner.Velocity * 0.50f;
                        Vector2D toGoal = (ownGoal - predictedMidRunner).Normalized();
                        Vector2D toCarrier = oppCarrier.Position - predictedMidRunner;
                        float distCarrierToMid = toCarrier.Length();
                        Vector2D toCarrierNorm = (distCarrierToMid > 0.5f) ? (toCarrier / distCarrierToMid) : toGoal;

                        Vector2D trackPos;
                        if (midRunnerBreaking)
                        {
                            Vector2D shadeDir = (toGoal * 0.72f + toCarrierNorm * 0.28f).Normalized();
                            trackPos = PitchDimensions.ClampToPitch(predictedMidRunner + shadeDir * 1.65f, 2.0f);
                        }
                        else
                        {
                            // Mid-block midfielders sit directly on the forward passing line instead of 1.60m man-to-man hugging
                            float laneDist = MathUtils.Clamp(distCarrierToMid * 0.28f, 2.6f, 4.4f);
                            Vector2D laneDir = (toCarrierNorm * 0.74f + toGoal * 0.26f).Normalized();
                            trackPos = PitchDimensions.ClampToPitch(predictedMidRunner + laneDir * laneDist, 2.0f);
                        }

                        string optName = midRunnerBreaking
                            ? $"Breakaway Mark Midfield Runner #{midRunner.Number}"
                            : $"Cut Passing Lane #{midRunner.Number}";
                        mind.AddOption(optName, 0.94f, $"Positioning in passing lane / Zone 14 corridor for #{midRunner.Number} {midRunner.Name}", true, 0.12f, midRunnerBreaking ? (TacticalIntentFlags.UrgentSprint | TacticalIntentFlags.TacticalRun) : TacticalIntentFlags.None);
                        mind.DesiredPosition = trackPos;
                        player.DesiredFacing = (oppCarrier.Position - player.Position).Normalized();
                        return midRunnerBreaking ? trackPos : ClampRestDefenseAnchor(trackPos);
                    }

                    float ballXDefense = ball.Position.X * attackDir;
                    
                    // COMPACT DYNAMIC MIDFIELD SHIELD: When ball is in our defensive half,
                    // DMs and CMs drop to form an active protective screen 5.5m goal-side of the ball
                    // and bias onto active forward passing corridors to deny vertical passes
                    if (ballXDefense < -4.0f)
                    {
                        float minBoxEdgeX = -PitchDimensions.HalfLength + 18.5f;
                        float rawScreenX = ball.Position.X - (attackDir * 5.5f);
                        float shieldDepthX = (attackDir > 0)
                            ? MathF.Max(minBoxEdgeX, MathF.Min(-4.0f, rawScreenX))
                            : MathF.Min(-minBoxEdgeX, MathF.Max(4.0f, rawScreenX));

                        bool teamHasDM = false;
                        for (int m = 0; m < myTeam.Players.Count; m++)
                        {
                            if (myTeam.Players[m].Role == PlayerRole.DM) { teamHasDM = true; break; }
                        }

                        float shieldY;
                        if (player.Role == PlayerRole.DM)
                        {
                            shieldY = (player.HomePosition.Y > 2.0f) ? 3.5f : ((player.HomePosition.Y < -2.0f) ? -3.5f : 0.0f);
                        }
                        else if (!teamHasDM)
                        {
                            bool isBallSideCM = (player.HomePosition.Y * ball.Position.Y >= 0);
                            if (isBallSideCM)
                            {
                                shieldY = MathF.Max(-7.0f, MathF.Min(7.0f, ball.Position.Y * 0.45f));
                            }
                            else
                            {
                                shieldY = 0.0f;
                            }
                        }
                        else
                        {
                            bool isBallSideCM = (player.HomePosition.Y * ball.Position.Y >= 0);
                            if (isBallSideCM)
                            {
                                shieldY = ball.Position.Y * 0.55f;
                                shieldY = MathF.Max(-14.0f, MathF.Min(14.0f, shieldY));
                            }
                            else
                            {
                                shieldY = (ball.Position.Y >= 0) ? -9.0f : 9.0f;
                            }
                        }
                        
                        Vector2D shieldPos = PitchDimensions.ClampToPitch(new Vector2D(shieldDepthX, shieldY), 2.0f);

                        // Snap onto closest forward opponent passing line near this shield zone
                        float bestLaneDist = 5.5f;
                        Vector2D bestLaneSpot = shieldPos;
                        for (int o = 0; o < oppTeam.Players.Count; o++)
                        {
                            var oppTgt = oppTeam.Players[o];
                            if (oppTgt == oppCarrier || oppTgt.Role == PlayerRole.GK) continue;
                            if ((oppTgt.Position.X - oppCarrier.Position.X) * attackDir > 1.5f) continue; // backwards pass
                            float segDist = MathUtils.DistancePointToSegment(shieldPos, oppCarrier.Position, oppTgt.Position, out Vector2D laneProj);
                            if (segDist < bestLaneDist && laneProj.DistanceTo(oppCarrier.Position) > 3.0f)
                            {
                                bestLaneDist = segDist;
                                bestLaneSpot = laneProj;
                            }
                        }
                        if (bestLaneDist < 5.5f)
                        {
                            shieldPos = PitchDimensions.ClampToPitch(Vector2D.Lerp(shieldPos, bestLaneSpot, 0.55f), 2.0f);
                        }

                        mind.AddOption("Edge-of-Box Compact Shield", 0.94f, "Forming staggered defensive wall and blocking forward passing lanes at 18-yard line", true, 0.12f);
                        mind.DesiredPosition = shieldPos;
                        player.DesiredFacing = (oppCarrier.Position - player.Position).Normalized();
                        return shieldPos;
                    }
                }

                // Otherwise hold disciplined tactical home anchor (Midfield Screen)
                Vector2D baseAnchor = player.HomePosition;
                mind.AddOption("Zonal Defending Station", 0.80f, "Holding compact defensive block and midfield screen", true, 0.05f);
                mind.DesiredPosition = baseAnchor;
                player.DesiredFacing = (ball.Position - player.Position).Normalized();
                return ClampRestDefenseAnchor(baseAnchor);
            }

            mind.TacticalRoleDescription = "Holding Tactical Station";
            mind.DesiredPosition = player.HomePosition;
            return player.HomePosition;
        }

        private static string GetAttackingRoleName(PlayerRole role) => role switch
        {
            PlayerRole.ST => "Poacher & Penalty Box Finisher",
            PlayerRole.LW => "Inverted Winger & Flank Isolator",
            PlayerRole.RW => "Wide Playmaker & Cutting Threat",
            PlayerRole.LM => "Wide Midfielder (Flank Carrier)",
            PlayerRole.RM => "Wide Midfielder (Flank Carrier)",
            PlayerRole.CAM => "Advanced Playmaker & Pocket Exploiter",
            PlayerRole.CM => "Box-to-Box Midfielder (Attacking Pivot)",
            PlayerRole.DM => "Deep-Lying Anchor & Rest Defense",
            PlayerRole.LB => "Overlapping Fullback",
            PlayerRole.RB => "Overlapping Fullback",
            PlayerRole.CB => "Ball-Playing Center Back (High Line)",
            _ => "Attacking Support"
        };

        private static string GetDefendingRoleName(PlayerRole role) => role switch
        {
            PlayerRole.ST => "High Press / Passing Lane Harasser",
            PlayerRole.LW => "Flank Pressing Screen",
            PlayerRole.RW => "Flank Pressing Screen",
            PlayerRole.LM => "Wide Midfield Screen & Track Back",
            PlayerRole.RM => "Wide Midfield Screen & Track Back",
            PlayerRole.CAM => "Central Midfield Screen",
            PlayerRole.CM => "Central Pressing Pivot & Ball Winner",
            PlayerRole.DM => "Shielding Anchor & Lane Destroyer",
            PlayerRole.LB => "Flank Containment & Touchline Guard",
            PlayerRole.RB => "Flank Containment & Touchline Guard",
            PlayerRole.CB => "Center Back Sweeper & Box Dominator",
            _ => "Defensive Cover"
        };

        public static float FindPredictiveSafeOnsideLineX(Team oppTeam, int attackDir, float lookaheadSec = 0.55f)
        {
            float currentLineX = FindOpponentOffsideLineX(oppTeam, attackDir);
            float deepestPredX = (attackDir > 0) ? -999f : 999f;
            float secondDeepestPredX = deepestPredX;

            var players = oppTeam.Players;
            int count = players.Count;

            for (int i = 0; i < count; i++)
            {
                if (players[i].IsUnavailable) continue;
                float x = players[i].Position.X;
                if (players[i].Position.LengthSquared() < 0.01f)
                {
                    if (players[i].HomePosition.LengthSquared() > 0.01f)
                    {
                        x = players[i].HomePosition.X;
                    }
                    else if (oppTeam.Formation != null && i < oppTeam.Formation.Positions.Count)
                    {
                        var fp = oppTeam.Formation.Positions[i];
                        x = (oppTeam.AttackDirection * fp.NormalizedX) * (PitchDimensions.HalfLength - 5.0f);
                    }
                }

                // Project defender forward only when stepping up toward midfield (away from own goal)
                float stepUpVel = players[i].Velocity.X * (-attackDir);
                float predX = (stepUpVel > 0.35f) ? (x + players[i].Velocity.X * lookaheadSec) : x;

                if (attackDir > 0)
                {
                    if (predX > deepestPredX) { secondDeepestPredX = deepestPredX; deepestPredX = predX; }
                    else if (predX > secondDeepestPredX) { secondDeepestPredX = predX; }
                }
                else
                {
                    if (predX < deepestPredX) { secondDeepestPredX = deepestPredX; deepestPredX = predX; }
                    else if (predX < secondDeepestPredX) { secondDeepestPredX = predX; }
                }
            }

            float predLine = (secondDeepestPredX == ((attackDir > 0) ? -999f : 999f)) ? deepestPredX : secondDeepestPredX;
            predLine = (attackDir > 0) ? MathF.Max(0f, predLine) : MathF.Min(0f, predLine);

            // Return the more conservative (closer to midfield) offside boundary
            return (attackDir > 0) ? MathF.Min(currentLineX, predLine) : MathF.Max(currentLineX, predLine);
        }

        public static float FindOpponentOffsideLineX(Team oppTeam, int attackDir)
        {
            float deepestX = (attackDir > 0) ? -999f : 999f;
            float secondDeepestX = deepestX;

            var players = oppTeam.Players;
            int count = players.Count;

            for (int i = 0; i < count; i++)
            {
                if (players[i].IsUnavailable) continue;
                float x = players[i].Position.X;
                if (players[i].Position.LengthSquared() < 0.01f)
                {
                    if (players[i].HomePosition.LengthSquared() > 0.01f)
                    {
                        x = players[i].HomePosition.X;
                    }
                    else if (oppTeam.Formation != null && i < oppTeam.Formation.Positions.Count)
                    {
                        var fp = oppTeam.Formation.Positions[i];
                        x = (oppTeam.AttackDirection * fp.NormalizedX) * (PitchDimensions.HalfLength - 5.0f);
                    }
                }
                if (attackDir > 0)
                {
                    if (x > deepestX)
                    {
                        secondDeepestX = deepestX;
                        deepestX = x;
                    }
                    else if (x > secondDeepestX)
                    {
                        secondDeepestX = x;
                    }
                }
                else
                {
                    if (x < deepestX)
                    {
                        secondDeepestX = deepestX;
                        deepestX = x;
                    }
                    else if (x < secondDeepestX)
                    {
                        secondDeepestX = x;
                    }
                }
            }

            float line = (secondDeepestX == ((attackDir > 0) ? -999f : 999f)) ? deepestX : secondDeepestX;
            return (attackDir > 0) ? MathF.Max(0f, line) : MathF.Min(0f, line);
        }

        private sealed class LooseBallRankCache
        {
            public Team? Team;
            public Team? OppTeam;
            public Player? IntendedReceiver;
            public Vector2D BallPos;
            public Vector2D BallVel;
            public float BallHeight;
            public int LastTouchTeamId;
            public int Count;
            public int OppCount;
            public readonly Vector2D[] Positions = new Vector2D[16];
            public readonly Vector2D[] Velocities = new Vector2D[16];
            public readonly Vector2D[] Facings = new Vector2D[16];
            public readonly float[] Cooldowns = new float[16];
            public readonly PlayerState[] States = new PlayerState[16];
            public readonly Vector2D[] OppPositions = new Vector2D[16];
            public readonly List<(Player Player, float Time)> Ranked = new(12);
        }

        [ThreadStatic]
        private static LooseBallRankCache? t_looseBallRankCache;

        private static List<(Player Player, float Time)> GetOrComputeLooseBallRanking(Team myTeam, Team oppTeam, Ball ball)
        {
            var cache = t_looseBallRankCache ??= new LooseBallRankCache();
            int count = myTeam.Players.Count;
            var opps = oppTeam.Players;
            int oppCount = opps.Count;

            bool hit = ReferenceEquals(cache.Team, myTeam)
                && ReferenceEquals(cache.OppTeam, oppTeam)
                && ReferenceEquals(cache.IntendedReceiver, ball.IntendedReceiver)
                && cache.Count == count
                && cache.OppCount == oppCount
                && count <= cache.Positions.Length
                && oppCount <= cache.OppPositions.Length
                && cache.BallPos == ball.Position
                && cache.BallVel == ball.Velocity
                && cache.BallHeight == ball.Height
                && cache.LastTouchTeamId == ball.LastTouchTeamId;

            if (hit)
            {
                for (int i = 0; i < count; i++)
                {
                    var tm = myTeam.Players[i];
                    if (cache.Positions[i] != tm.Position
                        || cache.Velocities[i] != tm.Velocity
                        || cache.Facings[i] != tm.Facing
                        || cache.Cooldowns[i] != tm.BallControlCooldown
                        || cache.States[i] != tm.State)
                    {
                        hit = false;
                        break;
                    }
                }
            }

            if (hit)
            {
                for (int o = 0; o < oppCount; o++)
                {
                    if (cache.OppPositions[o] != opps[o].Position)
                    {
                        hit = false;
                        break;
                    }
                }
            }

            if (hit)
            {
                return cache.Ranked;
            }

            cache.Team = myTeam;
            cache.OppTeam = oppTeam;
            cache.IntendedReceiver = ball.IntendedReceiver;
            cache.Count = count;
            cache.OppCount = oppCount;
            cache.BallPos = ball.Position;
            cache.BallVel = ball.Velocity;
            cache.BallHeight = ball.Height;
            cache.LastTouchTeamId = ball.LastTouchTeamId;
            for (int o = 0; o < oppCount && o < cache.OppPositions.Length; o++)
            {
                cache.OppPositions[o] = opps[o].Position;
            }
            cache.Ranked.Clear();

            for (int i = 0; i < count; i++)
            {
                var tm = myTeam.Players[i];
                if (i < cache.Positions.Length)
                {
                    cache.Positions[i] = tm.Position;
                    cache.Velocities[i] = tm.Velocity;
                    cache.Facings[i] = tm.Facing;
                    cache.Cooldowns[i] = tm.BallControlCooldown;
                    cache.States[i] = tm.State;
                }

                if (tm.IsUnavailable || tm.Role == PlayerRole.GK) continue;

                float tmDist = tm.Position.DistanceTo(ball.Position);
                float tmSpeed = MathF.Max(1.0f, tm.Attributes.GetMaxSprintSpeed());
                float pursuitTime;
                if (ball.Velocity.LengthSquared() > 1.0f && tmDist <= 27.5f && InterceptionSolver.TryFindInterception(tm, ball, out _, out float tInt, 3.2f))
                {
                    pursuitTime = tInt;
                }
                else
                {
                    Vector2D toBallDir = (tmDist > 0.05f) ? ((ball.Position - tm.Position) / tmDist) : tm.Facing;
                    pursuitTime = PlayerAttributes.ComputeMorinArrivalTime(
                        tm.Velocity.Dot(toBallDir),
                        tmSpeed,
                        tm.Attributes.GetMaxAcceleration(),
                        tm.Attributes.GetMaxDeceleration(),
                        tmDist);
                }

                if (tm.BallControlCooldown > 0.05f)
                {
                    bool isDeliberateOwnPass = ball.IsDeliberateFootPass && ball.LastTouchTeamId == tm.TeamId;
                    pursuitTime += tm.BallControlCooldown * (isDeliberateOwnPass ? 4.5f : 1.25f)
                        + (isDeliberateOwnPass && tmDist < 8.0f ? 1.50f : 0f);
                }

                // If this teammate is the designated pass receiver for an in-flight friendly pass,
                // lock them as rank 0 so other teammates do not also chase and stack on the receiver!
                if (ball.IntendedReceiver == tm && ball.Velocity.LengthSquared() > 0.02f)
                {
                    pursuitTime -= 10.0f;
                }
                else if (tm.State == PlayerState.ChasingBall && tm.BallControlCooldown <= 0.05f)
                {
                    // Continuity hysteresis: prevent rank 0 / rank 1 flip-flopping that causes split-second step-backs
                    pursuitTime -= 0.22f;
                }

                // Perception-gated reaction priority: teammates who can actually see an opponent-touched ball react faster
                if (ball.LastTouchTeamId != tm.TeamId && tmDist > 4.0f && tmDist <= 27.5f)
                {
                    float tmVision = CalculateVisualPerception(tm, ball.Position, myTeam, oppTeam, ball, null);
                    if (tmVision <= 0.0f) pursuitTime += 0.85f;
                    else if (tmVision < 0.75f) pursuitTime += 0.18f;
                }

                cache.Ranked.Add((tm, pursuitTime));
            }

            cache.Ranked.Sort((a, b) =>
            {
                int cmp = a.Time.CompareTo(b.Time);
                return (cmp != 0) ? cmp : a.Player.Id.CompareTo(b.Player.Id);
            });

            return cache.Ranked;
        }

        private static float CalculateEffectiveCarrierDistanceSq(Player defender, Player oppCarrier, Vector2D toOwnGoal)
        {
            float dSq = defender.Position.DistanceSquaredTo(oppCarrier.Position);
            float effectiveDistSq = dSq;

            Vector2D toDefender = defender.Position - oppCarrier.Position;
            if (toDefender.LengthSquared() > 0.04f)
            {
                float goalSideDot = toDefender.Normalized().Dot(toOwnGoal);
                if (goalSideDot > 0.20f)
                {
                    effectiveDistSq *= 0.45f; // Prioritize goal-side defenders to close down
                }
                else if (goalSideDot < -0.10f)
                {
                    bool carrierFasterOrAhead = (oppCarrier.Velocity.Dot(toOwnGoal) > 2.2f)
                        && (defender.Attributes.GetMaxSprintSpeed() <= oppCarrier.Velocity.Length() + 0.45f);
                    effectiveDistSq *= carrierFasterOrAhead ? 5.5f : 2.25f; // Beaten trailing defenders yield strongly to goal-side teammates
                }
            }

            if (defender.ActionCooldown > 0.30f || defender.BodyBalance < 0.55f)
            {
                effectiveDistSq *= 1.80f;
            }

            // Discourage Center Backs from breaking central defensive shape to chase wide touchline carriers when FB/DM is available
            if (defender.Role == PlayerRole.CB && MathF.Abs(oppCarrier.Position.Y) > 16.5f && dSq > 49.0f)
            {
                effectiveDistSq *= 1.90f;
            }

            return effectiveDistSq;
        }

        /// <summary>
        /// Computes realistic human visual perception parameters for a player:
        /// - Gaze direction (weighted between body Facing and ball-watching pull)
        /// - Foveal Focus Cone half-angle (46-58 degrees, narrowed under Tunnel Vision)
        /// - Peripheral Vision Cone half-angle (72-95 degrees human horizontal FOV, narrowed under Tunnel Vision)
        /// - Peripheral max range (infinite / pitch-wide)
        /// - Rear Blind Spot physical proximity sense (1.85m - 2.40m)
        /// </summary>
        public static void GetVisionParameters(
            Player observer,
            Ball ball,
            out Vector2D gazeDir,
            out float focusHalfAngleRad,
            out float peripheralHalfAngleRad,
            out float maxPeripheralRange,
            out float blindSpotProximityRadius)
        {
            float visionSkill = MathUtils.Clamp((observer.Attributes.Vision * 0.55f + observer.Attributes.DefensiveAwareness * 0.45f) / 99f, 0f, 1f);
            float distToBall = (ball != null) ? observer.Position.DistanceTo(ball.Position) : 30.0f;

            // Tunnel Vision factor (0.0 = calm wide scan, 0.75 = heavy ball-watching / high-speed sprint tunnel vision)
            float ballProximityTunnel = (ball != null && distToBall < 12.0f) ? (1.0f - distToBall / 12.0f) * 0.45f : 0f;
            float sprintTunnel = observer.IsSprinting ? 0.30f : 0f;
            float tunnelVision = MathUtils.Clamp((ballProximityTunnel + sprintTunnel) * (1.20f - visionSkill * 0.45f), 0f, 0.75f);

            // Gaze direction: prefer smoothly slewed UpdateHeadGaze state when active; deterministic continuous fallback for stateless queries
            Vector2D facing = (observer.Facing.LengthSquared() > 0.01f) ? observer.Facing.Normalized() : Vector2D.UnitX;
            if (observer.HeadGazeDir.LengthSquared() > 0.01f)
            {
                gazeDir = observer.HeadGazeDir.Normalized();
            }
            else
            {
                gazeDir = facing;
                if (ball != null)
                {
                    Vector2D toBall = (distToBall > 0.1f) ? (ball.Position - observer.Position) / distToBall : facing;
                    float ballDot = facing.Dot(toBall);
                    float dotSmooth = MathUtils.Clamp((ballDot + 0.45f) / 0.70f, 0f, 1f);
                    float ballGazePull = 0.05f + dotSmooth * (0.20f + tunnelVision * 0.15f);
                    gazeDir = (facing * (1.0f - ballGazePull) + toBall * ballGazePull).Normalized();
                    if (gazeDir.LengthSquared() < 0.01f) gazeDir = facing;
                }
                if (MathF.Abs(observer.MicroScanAngleOffset) > 0.005f)
                {
                    gazeDir = gazeDir.Rotate(observer.MicroScanAngleOffset).Normalized();
                }
            }

            // Central Foveal Focus Cone: ~46-58 deg half-angle (~92-116 deg human binocular span)
            float baseFocusDeg = MathUtils.Clamp(46.0f + visionSkill * 12.0f - tunnelVision * 10.0f, 35.0f, 60.0f);
            focusHalfAngleRad = baseFocusDeg * MathUtils.Deg2Rad;

            // Human Peripheral Vision Cone: ~72-95 deg half-angle (+ up to 8 deg during active micro-scan)
            float scanPeripheralBonus = MathF.Min(8.0f, MathF.Abs(observer.MicroScanAngleOffset) * 10.0f);
            float basePeripheralDeg = MathUtils.Clamp(84.0f + visionSkill * 11.0f + scanPeripheralBonus - tunnelVision * 10.0f, 72.0f, 102.0f);
            peripheralHalfAngleRad = basePeripheralDeg * MathUtils.Deg2Rad;

            // Infinite pitch-wide range (human cone stays human-sized angularly without arbitrary 15m range cutoff)
            maxPeripheralRange = float.PositiveInfinity;

            // Physical hearing / touch proximity radius in rear blind spot
            blindSpotProximityRadius = 1.85f + visionSkill * 0.55f;
        }

        /// <summary>
        /// Evaluates whether a target position is within the observer's Focus Cone (1.0),
        /// Peripheral Vision Cone (0.40 - 0.75), or immediate physical proximity (0.35),
        /// or hidden inside the observer's Rear Blind Spot / occluded by intermediate player bodies (0.0).
        /// </summary>
        public static float CalculateDistanceAttenuation(float distance)
        {
            return 1.0f / (1.0f + (distance / 45.0f));
        }

        private static bool EvaluateSingleOccluder(
            Vector2D observerPos,
            Vector2D rayDir,
            float rayLen,
            float startMargin,
            float endMargin,
            float observerEyeHeight,
            float targetHeight,
            Player occluder,
            Player observer,
            Player? targetPlayer,
            ref float totalOcclusion)
        {
            const float PlayerRadiusSq = 0.425f * 0.425f;      // 0.180625f
            const float FullOcclusionCoreSq = 0.280f * 0.280f; // 0.078400f

            if (occluder == observer || occluder == targetPlayer) return true;

            Vector2D v = occluder.Position - observerPos;
            float proj = v.Dot(rayDir);

            if (proj <= startMargin || proj >= rayLen - endMargin) return true;

            if (targetHeight > 0.01f)
            {
                float rayHeightAtOccluder = observerEyeHeight + (targetHeight - observerEyeHeight) * (proj / rayLen);
                if (rayHeightAtOccluder > occluder.HeightM + 0.05f) return true;
            }

            Vector2D perp = v - rayDir * proj;
            float dPerpSq = perp.LengthSquared();

            if (dPerpSq <= FullOcclusionCoreSq)
            {
                totalOcclusion = 0.0f;
                return false; // Solid core torso occlusion: 100% blocked
            }
            if (dPerpSq <= PlayerRadiusSq)
            {
                totalOcclusion *= 0.35f; // Partial grazing shoulder occlusion
                if (totalOcclusion < 0.05f)
                {
                    totalOcclusion = 0.0f;
                    return false;
                }
            }

            return true;
        }

        public static float CalculateRaycastOcclusion(
            Vector2D observerPos,
            Vector2D targetPos,
            IReadOnlyList<Player> allPlayers,
            Player observer,
            Player? targetPlayer = null)
        {
            return CalculateRaycastOcclusion(observerPos, targetPos, allPlayers, observer, targetPlayer, targetHeight: 0f);
        }

        public static float CalculateRaycastOcclusion(
            Vector2D observerPos,
            Vector2D targetPos,
            IReadOnlyList<Player> allPlayers,
            Player observer,
            Player? targetPlayer,
            float targetHeight)
        {
            Vector2D ray = targetPos - observerPos;
            float rayLen = ray.Length();
            if (rayLen < 0.10f) return 1.0f;

            Vector2D rayDir = ray / rayLen;
            float totalOcclusion = 1.0f;
            float startMargin = 0.15f;
            float endMargin = (targetPlayer != null) ? 0.15f : Ball.Radius;
            float observerEyeHeight = MathF.Max(1.40f, observer.HeightM - 0.12f);

            int count = allPlayers.Count;
            for (int i = 0; i < count; i++)
            {
                if (!EvaluateSingleOccluder(observerPos, rayDir, rayLen, startMargin, endMargin,
                    observerEyeHeight, targetHeight, allPlayers[i], observer, targetPlayer, ref totalOcclusion))
                {
                    return 0.0f;
                }
            }

            return totalOcclusion;
        }

        private static float CalculateRaycastOcclusion(
            Vector2D observerPos,
            Vector2D targetPos,
            Team? myTeam,
            Team? oppTeam,
            Player observer,
            Player? targetPlayer,
            float targetHeight)
        {
            Vector2D ray = targetPos - observerPos;
            float rayLen = ray.Length();
            if (rayLen < 0.10f) return 1.0f;

            Vector2D rayDir = ray / rayLen;
            float totalOcclusion = 1.0f;
            float startMargin = 0.15f;
            float endMargin = (targetPlayer != null) ? 0.15f : Ball.Radius;
            float observerEyeHeight = MathF.Max(1.40f, observer.HeightM - 0.12f);

            if (myTeam != null)
            {
                var players = myTeam.Players;
                for (int i = 0; i < players.Count; i++)
                {
                    if (!EvaluateSingleOccluder(observerPos, rayDir, rayLen, startMargin, endMargin,
                        observerEyeHeight, targetHeight, players[i], observer, targetPlayer, ref totalOcclusion))
                    {
                        return 0.0f;
                    }
                }
            }

            if (oppTeam != null)
            {
                var players = oppTeam.Players;
                for (int i = 0; i < players.Count; i++)
                {
                    if (!EvaluateSingleOccluder(observerPos, rayDir, rayLen, startMargin, endMargin,
                        observerEyeHeight, targetHeight, players[i], observer, targetPlayer, ref totalOcclusion))
                    {
                        return 0.0f;
                    }
                }
            }

            return totalOcclusion;
        }

        private static float EvaluateConeFactor(Player observer, Vector2D targetPos, Ball? ball, out float dist)
        {
            Vector2D toTarget = targetPos - observer.Position;
            dist = toTarget.Length();

            GetVisionParameters(observer, ball!, out Vector2D gazeDir, out float focusHalfAngleRad, out float peripheralHalfAngleRad, out _, out float blindSpotProximityRadius);

            Vector2D dirToTarget = (dist > 0.01f) ? toTarget / dist : gazeDir;
            float dot = gazeDir.Dot(dirToTarget);
            float cosFocus = MathF.Cos(focusHalfAngleRad);
            float cosPeripheral = MathF.Cos(peripheralHalfAngleRad);

            if (dot >= cosFocus)
            {
                return 1.0f;
            }
            if (dot >= cosPeripheral)
            {
                float span = MathF.Max(0.01f, cosFocus - cosPeripheral);
                return 0.40f + ((dot - cosPeripheral) / span) * 0.35f;
            }

            return (dist <= blindSpotProximityRadius) ? 0.35f : 0.0f;
        }

        public static float CalculateVisualPerception(
            Player observer,
            Vector2D targetPos,
            IReadOnlyList<Player> allPlayers,
            Ball? ball,
            Player? targetPlayer = null)
        {
            if (targetPlayer == null && ball != null && ball.Owner == observer && (targetPos - ball.Position).LengthSquared() < 0.04f)
            {
                return 1.0f;
            }

            float baseConeFactor = EvaluateConeFactor(observer, targetPos, ball, out _);
            if (baseConeFactor <= 0.0f) return 0.0f;

            if (allPlayers != null && allPlayers.Count > 0)
            {
                float targetHeight = (targetPlayer == null && ball != null && (targetPos - ball.Position).LengthSquared() < 0.04f) ? ball.Height : 0f;
                float occlusion = CalculateRaycastOcclusion(observer.Position, targetPos, allPlayers, observer, targetPlayer, targetHeight);
                return baseConeFactor * occlusion;
            }

            return baseConeFactor;
        }

        public static float CalculateVisualPerception(
            Player observer,
            Vector2D targetPos,
            Team? myTeam,
            Team? oppTeam,
            Ball? ball,
            Player? targetPlayer = null)
        {
            if (targetPlayer == null && ball != null && ball.Owner == observer && (targetPos - ball.Position).LengthSquared() < 0.04f)
            {
                return 1.0f;
            }

            float baseConeFactor = EvaluateConeFactor(observer, targetPos, ball, out _);
            if (baseConeFactor <= 0.0f) return 0.0f;

            if (myTeam != null || oppTeam != null)
            {
                float targetHeight = (targetPlayer == null && ball != null && (targetPos - ball.Position).LengthSquared() < 0.04f) ? ball.Height : 0f;
                float occlusion = CalculateRaycastOcclusion(observer.Position, targetPos, myTeam, oppTeam, observer, targetPlayer, targetHeight);
                return baseConeFactor * occlusion;
            }

            return baseConeFactor;
        }

        public static float CalculateVisualPerception(Player observer, Vector2D targetPos, Ball ball)
        {
            return CalculateVisualPerception(observer, targetPos, Array.Empty<Player>(), ball, null);
        }

        public static void AssignDefensiveRoles(Team defendingTeam, Player oppCarrier, Vector2D ownGoal, ref int active1stDefId, ref int active2ndDefId, ref int dwellTicks)
        {
            Vector2D toOwnGoal = (ownGoal - oppCarrier.Position).Normalized();
            if (toOwnGoal.LengthSquared() < 0.01f) toOwnGoal = Vector2D.UnitX;
            var players = defendingTeam.Players;
            int count = players.Count;

            // 1. Check immediate 2.50m danger radius step-in contest (AC-4.4)
            // Select ONLY the best goal-side danger defender to press (never stack multiple defenders into PressingCarrier)
            Player? dangerDefender = null;
            float minDangerEffSq = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var tm = players[i];
                if (tm.IsUnavailable || tm.Role == PlayerRole.GK) continue;
                float d = tm.Position.DistanceTo(oppCarrier.Position);
                if (d <= 2.50f)
                {
                    float effSq = CalculateEffectiveCarrierDistanceSq(tm, oppCarrier, toOwnGoal);
                    if (effSq < minDangerEffSq)
                    {
                        minDangerEffSq = effSq;
                        dangerDefender = tm;
                    }
                }
            }

            int current1stId = active1stDefId;
            if (dangerDefender != null)
            {
                active1stDefId = dangerDefender.Id;
                dwellTicks = 0;
            }
            else
            {
                // Find best candidate and calculate effective distances with goal-side weighting
                Player? active1stDef = null;
                if (current1stId != -1)
                {
                    for (int i = 0; i < count; i++)
                    {
                        if (players[i].Id == current1stId && players[i].Role != PlayerRole.GK)
                        {
                            active1stDef = players[i];
                            break;
                        }
                    }
                }
                float activeEffectiveDist = (active1stDef != null)
                    ? MathF.Sqrt(CalculateEffectiveCarrierDistanceSq(active1stDef, oppCarrier, toOwnGoal))
                    : float.MaxValue;

                Player? bestCandidate = null;
                float bestEffDist = float.MaxValue;

                for (int i = 0; i < count; i++)
                {
                    var tm = players[i];
                    if (tm.IsUnavailable || tm.Role == PlayerRole.GK) continue;

                    float eff = MathF.Sqrt(CalculateEffectiveCarrierDistanceSq(tm, oppCarrier, toOwnGoal));
                    if (eff < bestEffDist)
                    {
                        bestEffDist = eff;
                        bestCandidate = tm;
                    }
                }

                if (active1stDef == null)
                {
                    if (bestCandidate != null)
                    {
                        active1stDefId = bestCandidate.Id;
                        dwellTicks = 0;
                    }
                }
                else
                {
                    // Hysteresis: challenger must beat active 1st defender by > 1.20m OR dwell timer >= 15 ticks expired
                    if (bestCandidate != null && bestCandidate.Id != active1stDefId)
                    {
                        if (bestEffDist < activeEffectiveDist - 1.20f || dwellTicks >= 15)
                        {
                            active1stDefId = bestCandidate.Id;
                            dwellTicks = 0;
                        }
                        else
                        {
                            dwellTicks++;
                        }
                    }
                    else
                    {
                        dwellTicks++;
                    }
                }
            }

            // Ensure ONLY the designated 1st defender holds PressingCarrier state
            for (int i = 0; i < count; i++)
            {
                var tm = players[i];
                if (tm.IsUnavailable || tm.Role == PlayerRole.GK) continue;
                if (tm.Id == active1stDefId && tm.Position.DistanceTo(oppCarrier.Position) <= 2.50f)
                {
                    tm.State = PlayerState.PressingCarrier;
                }
                else if (tm.State == PlayerState.PressingCarrier)
                {
                    tm.State = PlayerState.MovingToPosition;
                }
            }

            // 2. Assign 2nd Defender (Secondary Cover)
            Player? bestSecond = null;
            float bestSecondDist = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var tm = players[i];
                if (tm.Role == PlayerRole.GK || tm.Id == active1stDefId) continue;

                float eff = MathF.Sqrt(CalculateEffectiveCarrierDistanceSq(tm, oppCarrier, toOwnGoal));
                if (eff < bestSecondDist)
                {
                    bestSecondDist = eff;
                    bestSecond = tm;
                }
            }

            active2ndDefId = bestSecond?.Id ?? -1;
        }

        public static bool IsInDangerRadius(Player defender, Player oppCarrier, float dangerRadius = 2.50f)
        {
            return defender.Position.DistanceTo(oppCarrier.Position) <= dangerRadius;
        }
    }
}
