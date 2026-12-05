namespace Futgol.Engine.AI
{
    using System;
    using Futgol.Engine.Core;
    using Futgol.Engine.Entities;
    using Futgol.Engine.Math;
    using Futgol.Engine.Pitch;
    using Futgol.Engine.Tactics;
    public static class UtilityAI
    {
        public static void EvaluatePlayerActions(Player player, Team myTeam, Team oppTeam, Ball ball, Random rng, PlayerMind mind)
        {
            if (ball.Owner == player)
            {
                var decision = DecideBallCarrierAction(player, myTeam, oppTeam, ball, rng);
                mind.SetDecisionObjective(decision.Reasoning);
            }
        }

        [ThreadStatic]
        private static PassOption[]? t_passBuffer;
        private static PassOption[] PassBuffer => t_passBuffer ??= new PassOption[11];

        public static DecisionResult DecideBallCarrierAction(Player carrier, Team myTeam, Team oppTeam, Ball ball, Random rng)
        {
            int attackDir = myTeam.AttackDirection;
            Vector2D oppGoal = (attackDir > 0) ? PitchDimensions.AwayGoalCenter : PitchDimensions.HomeGoalCenter;
            Vector2D ownGoal = (attackDir > 0) ? PitchDimensions.HomeGoalCenter : PitchDimensions.AwayGoalCenter;

            float distToGoal = carrier.Position.DistanceTo(oppGoal);
            float distToOwnGoal = carrier.Position.DistanceTo(ownGoal);
            Vector2D toGoal = (oppGoal - carrier.Position).Normalized();
            var opps = oppTeam.Players;
            int oppCount = opps.Count;

            // Evaluate attacking body orientation without mutating physical carrier.Facing (which deadlocks backward/infield kick-cone pivots)
            Vector2D evalFacing = carrier.Facing;
            if ((carrier.Position.X * attackDir) > 10.0f)
            {
                float turnWeight = (distToGoal <= 27.0f) ? 0.82f : 0.55f;
                evalFacing = Vector2D.Lerp(carrier.Facing, toGoal, turnWeight).Normalized();
            }

            float facingGoal = evalFacing.Dot(toGoal);

            float closestPresserDist = 999f;
            float closestFrontPresserDist = 999f;
            float minClosingTime = 999f;
            for (int i = 0; i < oppCount; i++)
            {
                var opp = opps[i];
                float d = opp.Position.DistanceTo(carrier.Position);
                if (d < closestPresserDist) closestPresserDist = d;

                Vector2D toOpp = opp.Position - carrier.Position;
                if (toOpp.Dot(carrier.Facing) >= -0.2f && d < closestFrontPresserDist)
                {
                    closestFrontPresserDist = d;
                }

                if (d > 0.1f && d < 7.5f)
                {
                    Vector2D oppToCarrier = (carrier.Position - opp.Position) / d;
                    Vector2D relVel = opp.Velocity - carrier.Velocity;
                    float closingSpeed = relVel.Dot(oppToCarrier);
                    if (closingSpeed > 1.2f)
                    {
                        float tClose = MathF.Max(0.05f, (d - 0.9f) / closingSpeed);
                        if (tClose < minClosingTime) minClosingTime = tClose;
                    }
                }
            }

            // 1. KICKOFF ROUTINE: Clean backward midfield distribution
            if (carrier.Position.LengthSquared() < 12.0f && carrier.Role == PlayerRole.ST && carrier.CarrierHoldTime < 1.0f)
            {
                Player? bestBackpass = null;
                float bestScore = -1f;

                for (int t = 0; t < myTeam.Players.Count; t++)
                {
                    var tm = myTeam.Players[t];
                    if (tm == carrier || tm.Role == PlayerRole.GK) continue;
                    float backwardX = (tm.Position.X - carrier.Position.X) * attackDir;
                    if (backwardX < -2.0f && backwardX > -28.0f)
                    {
                        float dist = carrier.Position.DistanceTo(tm.Position);
                        float score = 100f - dist;
                        if (tm.Role == PlayerRole.CM || tm.Role == PlayerRole.DM) score += 60f;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestBackpass = tm;
                        }
                    }
                }

                if (bestBackpass != null)
                {
                    return new DecisionResult
                    {
                        Action = ActionType.Pass,
                        Score = 0.99f,
                        TargetPlayer = bestBackpass,
                        TargetPosition = bestBackpass.Position,
                        Power = 15.0f,
                        Height = 0f,
                        Reasoning = $"Kickoff: Clean backward distribution to #{bestBackpass.Number} {bestBackpass.Name}"
                    };
                }
            }

            // 1b. GOALKEEPER COMPOSURE & TACTICAL DISTRIBUTION (BUILDING OUT FROM THE BACK)
            if (carrier.Role == PlayerRole.GK)
            {
                int gkOwnSide = -myTeam.AttackDirection;
                bool insideOwnBox = PitchDimensions.IsInsidePenaltyArea(carrier.Position, gkOwnSide);

                // Urgent Sweeper / Edge-of-Box Clearance: outside box or pressed hard at feet -> clear upfield immediately
                if (!carrier.GkHoldingInHands && (!insideOwnBox || closestPresserDist < 8.5f || (distToOwnGoal >= 13.5f && closestPresserDist < 12.5f)))
                {
                    float touchBiasY = (carrier.Position.Y >= 0f) ? 18.5f : -18.5f;
                    var outlet = myTeam.GetStriker();
                    Vector2D clearTarget = (outlet != null && (outlet.Position.X - carrier.Position.X) * attackDir > 10.0f)
                        ? new Vector2D(outlet.Position.X + attackDir * 5.0f, MathUtils.Clamp(outlet.Position.Y, -24.0f, 24.0f))
                        : new Vector2D(carrier.Position.X + attackDir * 36.0f, touchBiasY);
                    return new DecisionResult
                    {
                        Action = ActionType.Clear,
                        Score = 0.99f,
                        TargetPosition = clearTarget,
                        Power = MathUtils.Clamp(26.5f + (carrier.Attributes.ShotPower / 99f) * 3.5f, 26.5f, 30.0f),
                        Height = 13.8f,
                        Reasoning = insideOwnBox ? "GK: Urgent defensive clearance under press" : "GK: Sweeping outside-box clearance upfield"
                    };
                }

                // If GK has ball at feet inside open box, carry forward briefly into space to draw press!
                if (!carrier.GkHoldingInHands)
                {
                    float currentBoxDepth = MathF.Abs(carrier.Position.X - ownGoal.X);
                    if (closestPresserDist > 10.0f && currentBoxDepth < 15.0f)
                    {
                        float carryStep = MathF.Min(5.0f, 16.5f - currentBoxDepth);
                        Vector2D carryTarget = carrier.Position + new Vector2D(attackDir * carryStep, 0f);
                        return new DecisionResult
                        {
                            Action = ActionType.Dribble,
                            Score = 0.88f,
                            TargetPosition = carryTarget,
                            Power = carrier.Attributes.GetMaxSprintSpeed() * 0.75f,
                            Reasoning = "GK: Composed space-carrying forward inside penalty box"
                        };
                    }
                }

                // If GK has ball in hands, calm scan before distributing unless a wide-open transition lane exists
                bool holdingPatienceWindow = carrier.GkHoldingInHands && carrier.GkHandsHoldTimer < 4.5f;
                if (carrier.GkHoldingInHands && carrier.CarrierHoldTime < 0.75f && closestPresserDist > 4.2f)
                {
                    Vector2D safeScanPos = (closestPresserDist < 7.5f)
                        ? carrier.Position
                        : (carrier.Position + new Vector2D(attackDir * 1.2f, 0f));
                    // Stay strictly >= 2.2m inside the 18-yard penalty area while holding the ball in hands
                    float safeBoxInnerX = (gkOwnSide < 0) ? -38.2f : 38.2f;
                    float clampedBoxX = (gkOwnSide < 0)
                        ? MathUtils.Clamp(safeScanPos.X, -51.5f, safeBoxInnerX)
                        : MathUtils.Clamp(safeScanPos.X, safeBoxInnerX, 51.5f);
                    float clampedBoxY = MathUtils.Clamp(safeScanPos.Y, -17.5f, 17.5f);
                    return new DecisionResult
                    {
                        Action = ActionType.Dribble,
                        Score = 0.95f,
                        TargetPosition = new Vector2D(clampedBoxX, clampedBoxY),
                        Reasoning = "GK: Surveying pitch calmly in hands inside box before distributing"
                    };
                }

                // Evaluate short roll/pass, medium throw (in hands), and long punt on safety-first Risk vs Reward EV
                Player? bestDistTarget = null;
                float bestDistEv = -1f;
                float bestOptionSafety = 0f;
                float chosenPower = 16f;
                float chosenHeight = 0f;
                string distMethodLabel = "Composed distribution";

                bool prefersShort = myTeam.Tactics.Style == TacticalStyle.TikiTaka || myTeam.Tactics.Style == TacticalStyle.JogoBonito;
                bool prefersLong = myTeam.Tactics.Style == TacticalStyle.KickAndRush || myTeam.Tactics.Style == TacticalStyle.DirectCounter;

                for (int t = 0; t < myTeam.Players.Count; t++)
                {
                    var tm = myTeam.Players[t];
                    if (tm == carrier || tm.Role == PlayerRole.GK || tm.IsUnavailable) continue;

                    float dist = carrier.Position.DistanceTo(tm.Position);
                    if (dist < 5.0f || dist > 62.0f) continue;

                    Vector2D laneDir = (tm.Position - carrier.Position) / dist;
                    float minOppDistToLane = 999f;
                    bool launchConeBlocked = false;
                    float effectiveMarkerDist = 999f;

                    for (int o = 0; o < oppTeam.Players.Count; o++)
                    {
                        var opp = oppTeam.Players[o];
                        if (opp.IsUnavailable) continue;

                        float dSeg = MathF.Sqrt(MathUtils.DistanceSquaredPointToSegment(opp.Position, carrier.Position, tm.Position, out Vector2D proj));
                        if (dSeg < minOppDistToLane) minOppDistToLane = dSeg;

                        float dAlongLaunch = (proj - carrier.Position).Dot(laneDir);
                        if (dAlongLaunch > 0f && dAlongLaunch <= 7.0f && dSeg < 2.8f)
                        {
                            launchConeBlocked = true;
                        }

                        float rawMd = opp.Position.DistanceTo(tm.Position);
                        float oppClosing = (rawMd > 0.1f) ? MathF.Max(0f, opp.Velocity.Dot((tm.Position - opp.Position) / rawMd)) : 0f;
                        float estTravel = dist / 16.0f;
                        float dynMd = rawMd - oppClosing * MathF.Min(0.65f, estTravel * 0.45f);
                        if (dynMd < effectiveMarkerDist) effectiveMarkerDist = dynMd;
                    }

                    bool groundLaneClear = !launchConeBlocked && minOppDistToLane >= 2.8f;
                    bool throwLaneClear = !launchConeBlocked && minOppDistToLane >= 2.2f;
                    float jitter = 1.0f + ((float)rng.NextDouble() * 0.08f - 0.04f);

                    // Mode 1: Short Roll / Ground Build-Up (5m - 25m)
                    if (dist <= 25.0f && groundLaneClear && effectiveMarkerDist >= 4.2f)
                    {
                        float safety = MathUtils.Clamp(0.76f + (effectiveMarkerDist - 4.2f) * 0.042f + (minOppDistToLane - 2.8f) * 0.035f, 0.76f, 0.98f);
                        float progressionSpace = MathUtils.Clamp((effectiveMarkerDist - 4.2f) / 10.0f, 0f, 0.14f);
                        float territory = MathUtils.Clamp(0.50f + (dist / 25.0f) * 0.16f + progressionSpace, 0.50f, 0.78f);
                        float roleBonus = (tm.Role == PlayerRole.CB || tm.Role == PlayerRole.LB || tm.Role == PlayerRole.RB || tm.Role == PlayerRole.DM) ? 1.06f : 1.0f;
                        float styleMod = prefersShort ? 1.15f : (prefersLong ? 0.86f : 1.0f);
                        float ev = safety * (0.55f + 0.45f * territory) * roleBonus * styleMod * jitter;

                        if (ev > bestDistEv)
                        {
                            bestDistEv = ev;
                            bestOptionSafety = safety;
                            bestDistTarget = tm;
                            chosenPower = MathUtils.Clamp(dist * 0.82f + 4.2f, 9.5f, 15.5f);
                            chosenHeight = 0f;
                            distMethodLabel = carrier.GkHoldingInHands ? "GK: Safe short throw/roll" : "GK: Safe short ground pass";
                        }
                    }

                    // Mode 2: Medium Overhead Throw (14m - 34m, when holding in hands, requires clear launch corridor)
                    if (carrier.GkHoldingInHands && dist >= 14.0f && dist <= 34.0f && throwLaneClear && effectiveMarkerDist >= 4.2f)
                    {
                        float safety = MathUtils.Clamp(0.66f + (effectiveMarkerDist - 4.2f) * 0.045f + (minOppDistToLane - 2.2f) * 0.03f, 0.66f, 0.92f);
                        float territory = MathUtils.Clamp(0.58f + ((dist - 14.0f) / 20.0f) * 0.20f, 0.58f, 0.78f);
                        float roleBonus = (tm.Role == PlayerRole.LB || tm.Role == PlayerRole.RB || tm.Role == PlayerRole.LW || tm.Role == PlayerRole.RW || tm.Role == PlayerRole.CM) ? 1.06f : 1.0f;
                        float styleMod = prefersShort ? 1.04f : 1.0f;
                        float ev = safety * (0.55f + 0.45f * territory) * roleBonus * styleMod * jitter;

                        if (ev > bestDistEv)
                        {
                            bestDistEv = ev;
                            bestOptionSafety = safety;
                            bestDistTarget = tm;
                            chosenPower = MathUtils.Clamp(11.0f + dist * 0.28f, 13.5f, 19.5f);
                            chosenHeight = MathUtils.Clamp(2.2f + dist * 0.08f, 2.4f, 4.4f);
                            distMethodLabel = "GK: Medium thrown outlet";
                        }
                    }

                    // Mode 3: Long Drop-Kick / Punt (26m - 62m): penalized accurately when landing zone is outnumbered by opponent CBs
                    float reqLongMarker = holdingPatienceWindow ? 4.4f : 2.8f;
                    if (dist >= 26.0f && effectiveMarkerDist >= reqLongMarker && !launchConeBlocked)
                    {
                        int oppNearLanding = 0;
                        for (int o = 0; o < oppTeam.Players.Count; o++)
                        {
                            var opp = oppTeam.Players[o];
                            if (!opp.IsUnavailable && opp.Role != PlayerRole.GK && opp.Position.DistanceSquaredTo(tm.Position) <= 42.25f) // <= 6.5m
                            {
                                oppNearLanding++;
                            }
                        }
                        float aerialEdge = MathUtils.Clamp((tm.Attributes.Heading + tm.Attributes.Strength + tm.Attributes.Jumping) / 297f, 0f, 1f);
                        float crowdFactor = (oppNearLanding >= 2) ? 0.70f : ((oppNearLanding == 1 && effectiveMarkerDist < 5.5f) ? 0.88f : 1.0f);
                        float safety = MathUtils.Clamp((0.46f + (effectiveMarkerDist - reqLongMarker) * 0.04f + aerialEdge * 0.14f) * crowdFactor, 0.34f, 0.76f);
                        float territory = MathUtils.Clamp(0.66f + ((dist - 26.0f) / 36.0f) * 0.20f, 0.66f, 0.86f);
                        float roleBonus = (tm.Role == PlayerRole.ST || tm.Role == PlayerRole.LW || tm.Role == PlayerRole.RW || tm.Role == PlayerRole.CAM) ? 1.04f : 0.96f;
                        float styleMod = prefersLong ? 1.18f : (prefersShort ? 0.82f : 1.0f);
                        float ev = safety * (0.55f + 0.45f * territory) * roleBonus * styleMod * jitter;

                        if (ev > bestDistEv)
                        {
                            bestDistEv = ev;
                            bestOptionSafety = safety;
                            bestDistTarget = tm;
                            chosenPower = MathUtils.Clamp(21.0f + dist * 0.12f, 23.5f, 28.5f);
                            chosenHeight = MathUtils.Clamp(8.5f + dist * 0.10f, 9.5f, 14.0f);
                            distMethodLabel = "GK: Long distribution";
                        }
                    }
                }

                // While inside Law 12 6-second hold window, refuse unsafe passes and wait for teammates to shake markers
                if (holdingPatienceWindow && (bestDistTarget == null || bestOptionSafety < 0.66f))
                {
                    return new DecisionResult
                    {
                        Action = ActionType.Dribble,
                        Score = 0.94f,
                        TargetPosition = carrier.Position + new Vector2D(attackDir * 0.8f, 0f),
                        Reasoning = "GK: Holding calmly in hands — teammates closely marked, waiting for open outlet"
                    };
                }

                if (bestDistTarget != null)
                {
                    return new DecisionResult
                    {
                        Action = ActionType.Pass,
                        Score = 0.98f,
                        TargetPlayer = bestDistTarget,
                        TargetPosition = bestDistTarget.Position,
                        Power = chosenPower,
                        Height = chosenHeight,
                        Reasoning = $"{distMethodLabel} to #{bestDistTarget.Number} {bestDistTarget.Name} ({bestDistTarget.Role})"
                    };
                }

                // Approaching Law 12 6-second limit with no safe outlet: clear deep upfield away from danger
                Vector2D launchTarget = new Vector2D(attackDir * 32.0f, (float)rng.NextDouble() * 20.0f - 10.0f);
                return new DecisionResult
                {
                    Action = ActionType.Clear,
                    Score = 0.90f,
                    TargetPosition = launchTarget,
                    Power = 26.5f + (float)rng.NextDouble() * 2.5f,
                    Height = 14.5f,
                    Reasoning = "GK Safe Long Launch: Clearing ball deep upfield inside Law 12 limit"
                };
            }

            // 1c. PRESSURE PANIC & COMPOSURE ERROR CHECK (FirstTouch+ & PressProven+ immunity)
            bool isUnderHeavyPressure = closestPresserDist < 1.8f;
            bool hasFirstTouchPlus = carrier.Attributes.HasPlayStyle(PlayStyle.FirstTouch) || carrier.Attributes.HasPlayStyle(PlayStyle.PressProven);
            float panicProbability = (isUnderHeavyPressure && !hasFirstTouchPlus) 
                ? MathF.Max(0.04f, (100f - carrier.Attributes.Composure) / 100f * 0.35f) 
                : 0f;
            bool isPanicking = (rng.NextDouble() < panicProbability);

            // 1d. THROW-IN TOUCHLINE DELIVERY: Cannot dribble along boundary lines; must throw into play!
            bool isTouchlineThrow = MathF.Abs(carrier.Position.Y) >= PitchDimensions.HalfWidth - 1.2f;
            if (isTouchlineThrow)
            {
                Player? bestThrowTarget = null;
                float bestThrowScore = -1f;

                for (int t = 0; t < myTeam.Players.Count; t++)
                {
                    var tm = myTeam.Players[t];
                    if (tm == carrier || tm.Role == PlayerRole.GK) continue;

                    // Target must be clearly inside the pitch
                    if (MathF.Abs(tm.Position.Y) > PitchDimensions.HalfWidth - 2.5f) continue;

                    float dist = carrier.Position.DistanceTo(tm.Position);
                    if (dist > 3.5f && dist < 26.0f)
                    {
                        float markerDist = 999f;
                        for (int o = 0; o < oppCount; o++)
                        {
                            float md = opps[o].Position.DistanceTo(tm.Position);
                            if (md < markerDist) markerDist = md;
                        }

                        float forwardBonus = (tm.Position.X - carrier.Position.X) * attackDir;
                        float throwScore = 100f - dist + markerDist * 8.0f + forwardBonus * 1.5f;
                        if (throwScore > bestThrowScore)
                        {
                            bestThrowScore = throwScore;
                            bestThrowTarget = tm;
                        }
                    }
                }

                if (bestThrowTarget != null)
                {
                    float dist = carrier.Position.DistanceTo(bestThrowTarget.Position);
                    return new DecisionResult
                    {
                        Action = ActionType.Pass,
                        Score = 0.99f,
                        TargetPlayer = bestThrowTarget,
                        TargetPosition = bestThrowTarget.Position,
                        Power = MathF.Max(8.0f, MathF.Min(14.0f, 6.0f + dist * 0.40f)),
                        Height = 0.25f,
                        Reasoning = $"Throw-in delivery to #{bestThrowTarget.Number} {bestThrowTarget.Name}"
                    };
                }
            }

            // 3. DEFENSIVE THIRD EMERGENCY CLEARANCE (Catenaccio & KickAndRush trigger earlier under pressure)
            float clearanceRadius = (myTeam.Tactics.Style == TacticalStyle.Catenaccio) ? 26.0f : 22.0f;
            float clearancePressDist = (myTeam.Tactics.Style == TacticalStyle.Catenaccio) ? 4.2f : 3.2f;
            if (distToOwnGoal < clearanceRadius && closestPresserDist < clearancePressDist)
            {
                var striker = myTeam.GetStriker();
                float targetX = (myTeam.Tactics.Style == TacticalStyle.Catenaccio || myTeam.Tactics.Style == TacticalStyle.KickAndRush)
                    ? striker.Position.X + attackDir * 6.0f
                    : attackDir * (25.0f + (float)rng.NextDouble() * 20.0f);
                float targetY = (myTeam.Tactics.Style == TacticalStyle.Catenaccio || myTeam.Tactics.Style == TacticalStyle.KickAndRush)
                    ? striker.Position.Y
                    : ((float)rng.NextDouble() * 50.0f - 25.0f);
                return new DecisionResult
                {
                    Action = ActionType.Clear,
                    Score = 0.98f,
                    TargetPosition = new Vector2D(targetX, targetY),
                    Power = 26.0f,
                    Height = 13.5f,
                    Reasoning = (myTeam.Tactics.Style == TacticalStyle.Catenaccio)
                        ? "Catenaccio disciplined clearance toward counter striker"
                        : "Clearing ball out of danger in defensive box"
                };
            }

            // 4. EVALUATE SHOOTING (RL Policy + 1v1 Breakaway Intelligence + PlayStyles)
            // Default corner placement even if angleSpan is acute so close-range tap-ins aim inside the open post
            float defaultOpenSign = (carrier.Position.Y > 0.5f) ? -1f : ((carrier.Position.Y < -0.5f) ? 1f : ((oppTeam.Goalkeeper?.Position.Y ?? 0f) >= 0f ? -1f : 1f));
            float shotScore = 0f;
            Vector2D shotTarget = new Vector2D(oppGoal.X, defaultOpenSign * (PitchDimensions.GoalHalfWidth * 0.80f));
            float expectedGoals = 0f;
            float trueCarrierXg = 0f;
            float shotSpin = (defaultOpenSign * attackDir) * 1.4f;
            float shotAngleSpan = 0f;
            bool isMiracleShot = false;


            bool canShoot = carrier.FollowThroughDuration <= 0f && carrier.BodyBalance > 0.40f && carrier.ShotCooldown <= 0f;

            expectedGoals = EstimateShotExpectedGoals(carrier, carrier.Position, oppTeam, oppGoal, attackDir, out shotAngleSpan, out int blockers);
            float carrierDistToOppGoal = (oppGoal.X - carrier.Position.X) * attackDir;

            // Real-world: shots taken from within width of penalty box (|Y| < 18.5m)
            bool hasPowerShot = carrier.Attributes.HasPlayStyle(PlayStyle.PowerShot);
            bool hasFinesseShot = carrier.Attributes.HasPlayStyle(PlayStyle.FinesseShot);
            float maxShootingRange = hasPowerShot ? 32.0f : (hasFinesseShot ? 30.5f : 27.5f);
            if (myTeam.Tactics.Style == TacticalStyle.KickAndRush || myTeam.Tactics.Style == TacticalStyle.JogoBonito)
            {
                maxShootingRange += 1.5f;
            }

            if (canShoot && distToGoal < maxShootingRange && MathF.Abs(carrier.Position.Y) < 18.5f && (distToGoal < 8.0f || facingGoal > 0.18f))
            {
                float angleSpan = shotAngleSpan;

                // Reject impossible acute angle shots (e.g. from near the byline or deep corners)
                if (angleSpan > 0.18f)
                {
                    trueCarrierXg = expectedGoals;

                    float goalFacingFactor = MathF.Max(0f, facingGoal);
                    float balanceFactor = carrier.BodyBalance;

                    // Continuous Shot Utility: balanced against high-percentage passes (central high-angle looks carry strong threat)
                    float centralGoalBoost = (angleSpan >= 0.34f && distToGoal <= 20.5f) ? 3.85f : 3.40f;
                    shotScore = expectedGoals * centralGoalBoost * goalFacingFactor * balanceFactor;

                    var oppGk = oppTeam.Goalkeeper;

                    // Compute Goalkeeper's projected coverage on the goal line along the shooter-to-GK ray
                    float gkPosY = oppGk?.Position.Y ?? 0f;
                    float gkRayY = gkPosY;
                    if (oppGk != null)
                    {
                        float dxShooterToGk = (oppGk.Position.X - carrier.Position.X) * attackDir;
                        float dxShooterToGoal = (oppGoal.X - carrier.Position.X) * attackDir;
                        if (dxShooterToGk > 0.5f && dxShooterToGoal > dxShooterToGk)
                        {
                            float rayScale = dxShooterToGoal / dxShooterToGk;
                            gkRayY = carrier.Position.Y + (oppGk.Position.Y - carrier.Position.Y) * rayScale;
                        }
                    }
                    float gkCoverY = MathUtils.Clamp((gkRayY * 0.65f) + (gkPosY * 0.35f) + ((oppGk?.Velocity.Y ?? 0f) * 0.18f), -PitchDimensions.GoalHalfWidth, PitchDimensions.GoalHalfWidth);

                    // Evaluate open window to left corner (-GoalHalfWidth) vs right corner (+GoalHalfWidth)
                    float cornerRatio = 0.78f + (float)rng.NextDouble() * 0.10f; // 2.85m - 3.22m inside 3.66m post
                    float cornerYMag = PitchDimensions.GoalHalfWidth * cornerRatio;
                    Vector2D leftCornerTarget = new Vector2D(oppGoal.X, -cornerYMag);
                    Vector2D rightCornerTarget = new Vector2D(oppGoal.X, cornerYMag);

                    float leftOpenGap = gkCoverY - (-PitchDimensions.GoalHalfWidth);
                    float rightOpenGap = PitchDimensions.GoalHalfWidth - gkCoverY;

                    // Penalize corners blocked by outfield defenders or GK body cylinder
                    for (int b = 0; b < oppCount; b++)
                    {
                        var def = opps[b];
                        if (def.Role == PlayerRole.GK) continue;
                        if (MathUtils.DistancePointToSegment(def.Position, carrier.Position, leftCornerTarget, out _) < 1.15f)
                            leftOpenGap -= 2.2f;
                        if (MathUtils.DistancePointToSegment(def.Position, carrier.Position, rightCornerTarget, out _) < 1.15f)
                            rightOpenGap -= 2.2f;
                    }
                    if (oppGk != null)
                    {
                        float gkDistLeft = MathUtils.DistancePointToSegment(oppGk.Position, carrier.Position, leftCornerTarget, out _);
                        float gkDistRight = MathUtils.DistancePointToSegment(oppGk.Position, carrier.Position, rightCornerTarget, out _);
                        if (gkDistLeft < 1.50f) leftOpenGap -= (1.50f - gkDistLeft) * 2.5f;
                        if (gkDistRight < 1.50f) rightOpenGap -= (1.50f - gkDistRight) * 2.5f;
                    }

                    // Select the unprotected edge/corner of the goal away from the GK
                    float openSideSign;
                    if (MathF.Abs(rightOpenGap - leftOpenGap) > 0.35f)
                    {
                        openSideSign = (rightOpenGap > leftOpenGap) ? 1f : -1f;
                    }
                    else
                    {
                        // GK is balanced: aim for far post across goal (or opposite GK's Y offset)
                        openSideSign = (MathF.Abs(carrier.Position.Y) > 1.5f) ? -MathF.Sign(carrier.Position.Y) : ((gkCoverY >= 0f) ? -1f : 1f);
                    }

                    // Aerodynamic Shot Archetype Selection: Knuckleball, Banana Curve, or Power Strike
                    bool hasFinesse = carrier.Attributes.HasPlayStyle(PlayStyle.FinesseShot) || carrier.Attributes.HasPlayStyle(PlayStyle.Trivela) || carrier.Attributes.Curve > 78f;
                    bool hasKnuckleOrPower = carrier.Attributes.HasPlayStyle(PlayStyle.PowerShot) || carrier.Attributes.ShotPower >= 75f || carrier.Attributes.FreeKickAccuracy >= 76f;
                    double shotRoll = rng.NextDouble();

                    if (hasKnuckleOrPower && distToGoal >= 13.5f && shotRoll < 0.32)
                    {
                        // Knuckleball Strike: near-zero spin triggers dramatic S-curve boundary-layer vortex flutter
                        float targetY = openSideSign * (PitchDimensions.GoalHalfWidth * 0.65f);
                        shotTarget = new Vector2D(oppGoal.X, targetY);
                        shotSpin = 0.04f * openSideSign;
                        if (rng.NextDouble() < 0.04 && carrier.Attributes.Flair > 80f)
                        {
                            isMiracleShot = true;
                            shotScore += 0.35f;
                        }
                    }
                    else if ((hasFinesse || MathF.Abs(carrier.Position.Y) > 4.5f || shotRoll < 0.68) && distToGoal >= 10.5f)
                    {
                        // Pronounced Banana Curve Shot: aim wider/offset and bend sharply into the corner
                        float curveMult = carrier.Attributes.HasPlayStylePlus(PlayStyle.FinesseShot) ? 1.25f : 1.0f;
                        shotSpin = (openSideSign * attackDir) * (5.2f + (carrier.Attributes.Curve / 99f) * 3.6f) * curveMult;
                        float aimCompensationY = -openSideSign * MathF.Min(2.1f, distToGoal * 0.095f);
                        float targetY = openSideSign * (PitchDimensions.GoalHalfWidth * 0.84f) + aimCompensationY;
                        shotTarget = new Vector2D(oppGoal.X, targetY);

                        if (rng.NextDouble() < 0.03 && carrier.Attributes.Flair > 85f)
                        {
                            isMiracleShot = true;
                            shotScore += 0.35f;
                        }
                    }
                    else
                    {
                        // Driven Power Strike / Clinical Corner Placement with visible curl
                        float targetY = openSideSign * cornerYMag;
                        shotTarget = new Vector2D(oppGoal.X, targetY);
                        shotSpin = (openSideSign * attackDir) * (2.6f + (carrier.Attributes.Curve / 99f) * 2.2f);
                    }
                }
            }

            // Domain 3: Attacker Box Penetration & Golden Corridor (AC-3.1, AC-3.2, AC-3.3)
            bool isClinicalBoxFinish = canShoot && distToGoal >= 10.0f && distToGoal <= 14.0f && MathF.Abs(carrier.Position.Y) < 14.0f && facingGoal > 0.30f && shotAngleSpan >= 0.34f;
            if (isClinicalBoxFinish)
            {
                expectedGoals = MathF.Max(0.20f, expectedGoals);
                shotScore = MathF.Max(0.85f, CalculateClinicalBoxShotScore(carrier, distToGoal, facingGoal, expectedGoals));
            }

            bool hasOpenGrassAhead = HasOpenGrassAhead(carrier, oppTeam, oppGoal, out float minOppDistAhead);

            bool isDefenderClosingInFront = false;
            for (int i = 0; i < oppCount; i++)
            {
                var opp = opps[i];
                if (opp.Role == PlayerRole.GK) continue;
                Vector2D toOpp = opp.Position - carrier.Position;
                float dist = toOpp.Length();
                if (dist <= 5.5f && toOpp.Normalized().Dot(toGoal) > 0.35f)
                {
                    isDefenderClosingInFront = true;
                    break;
                }
            }

            bool hasSpecialistShooting = (carrier.Attributes.HasPlayStyle(PlayStyle.PowerShot) || carrier.Attributes.HasPlayStyle(PlayStyle.FinesseShot)) && carrier.Attributes.Composure >= 76f;
            bool isLongShotAuthorized = (isDefenderClosingInFront && distToGoal <= 23.5f && !hasOpenGrassAhead)
                || (blockers <= 1 && MathF.Abs(carrier.Position.Y) <= 11.0f && shotAngleSpan >= 0.30f && distToGoal <= 21.5f && closestPresserDist <= 4.5f)
                || (!hasOpenGrassAhead && distToGoal <= 23.0f && hasSpecialistShooting && carrier.Attributes.LongShots >= 76f)
                || (!hasOpenGrassAhead && distToGoal > 23.0f && hasSpecialistShooting && carrier.Attributes.LongShots >= 84f);

            bool isAttackingPenetrationZone = (carrier.Position.X * attackDir > 0f) || (distToGoal <= 34.0f);
            bool isPrematureLongShotSuppressed = isAttackingPenetrationZone && (hasOpenGrassAhead || distToGoal > 20.5f) && distToGoal > 17.2f && !isLongShotAuthorized;
            if (isPrematureLongShotSuppressed)
            {
                shotScore *= 0.08f; // Strong suppression of low-xG outside-box potshots when able to advance or combine
            }

            // 5. EVALUATE PASSING & THROUGH BALLS (RL Policy + IncisivePass+ / TikiTaka+)
            int passCount = PassingEvaluator.EvaluateAllPasses(carrier, myTeam, oppTeam, ball, PassBuffer);
            bool hasPass = (passCount > 0);
            PassOption bestPass = hasPass ? PassBuffer[0] : default;
            float passScore = hasPass ? bestPass.Score : 0f;

            // In-the-box backpass suppression: keep cutbacks & patient recycles alive from tight/wide low-xG angles
            bool isTightOrWideAngle = shotAngleSpan < 0.34f || MathF.Abs(carrier.Position.Y) > 10.5f;
            if (distToGoal < 16.5f && hasPass)
            {
                bool isBackward = (bestPass.TargetPosition.X - carrier.Position.X) * attackDir < -0.5f;
                bool isTeammateCloserToGoal = bestPass.TargetPosition.DistanceTo(oppGoal) < distToGoal - 1.5f;
                bool isWideCutback = (MathF.Abs(carrier.Position.Y) > 8.5f && carrier.Position.X * attackDir > 38.0f && MathF.Abs(bestPass.TargetPosition.Y) < 10.5f);

                if (isWideCutback)
                {
                    passScore *= 1.30f; // Prioritize square/cutback to box teammates from wide channels
                }
                else if (isTightOrWideAngle && isBackward)
                {
                    passScore *= 0.85f; // Preserve patient backward recycle from poor shooting angles
                }
                else if (isBackward)
                {
                    passScore *= 0.15f; // Strongly suppress backward passes inside central shooting range
                }
                else if (!isTeammateCloserToGoal && distToGoal < 11.5f && !isTightOrWideAngle)
                {
                    passScore *= 0.35f; // Strikers centrally 11m out only pass if teammate is wide-open closer to goal
                }
            }

            // Close-to-goal pass xG vs carrier shot xG arbitration
            PassOption bestXgPass = default;
            float bestPassExpectedGoals = 0f;
            if (distToGoal <= 20.5f && hasPass)
            {
                for (int pIdx = 0; pIdx < passCount; pIdx++)
                {
                    var opt = PassBuffer[pIdx];
                    if (!opt.IsLaneClear || opt.TargetPlayer == null || opt.Score < 0.20f) continue;
                    if (opt.TargetPosition.DistanceTo(oppGoal) > 18.0f || MathF.Abs(opt.TargetPosition.Y) > 13.5f) continue;

                    float tmClosestOpp = 999f;
                    for (int o = 0; o < oppCount; o++)
                    {
                        float d = opps[o].Position.DistanceTo(opt.TargetPosition);
                        if (d < tmClosestOpp) tmClosestOpp = d;
                    }
                    float reqSep = opt.IsThroughBall ? 1.2f : 1.5f;
                    if (tmClosestOpp < reqSep) continue;

                    float tmXg = EstimateShotExpectedGoals(opt.TargetPlayer, opt.TargetPosition, oppTeam, oppGoal, attackDir, out float tmAngleSpan, out _);
                    if (tmAngleSpan < 0.24f || tmXg < 0.14f) continue;

                    float passSuccessProb = MathUtils.Clamp(1.0f - (opt.Risk * 0.50f), 0.58f, 0.94f);
                    float passXg = tmXg * passSuccessProb;
                    if (passXg > bestPassExpectedGoals)
                    {
                        bestPassExpectedGoals = passXg;
                        bestXgPass = opt;
                    }
                }
            }
            float egoXgMargin = 0.03f + MathUtils.Clamp((carrier.Attributes.Ego - carrier.Attributes.Humbleness) / 200f, -0.015f, 0.045f);
            bool shouldSquareForHigherXg = bestXgPass.TargetPlayer != null
                && (bestPassExpectedGoals > trueCarrierXg + egoXgMargin)
                && (bestPassExpectedGoals >= trueCarrierXg * 1.22f);

            if (myTeam.Tactics.Style == TacticalStyle.TikiTaka || carrier.Attributes.HasPlayStyle(PlayStyle.TikiTaka))
            {
                passScore *= 1.28f;
            }
            else if (myTeam.Tactics.Style == TacticalStyle.DirectCounter || myTeam.Tactics.Style == TacticalStyle.Catenaccio)
            {
                if (hasPass && (bestPass.TargetPosition.X - carrier.Position.X) * attackDir > 8.0f)
                {
                    passScore *= 1.25f;
                }
            }
            else if (myTeam.Tactics.Style == TacticalStyle.KickAndRush)
            {
                if (hasPass && carrier.Position.DistanceTo(bestPass.TargetPosition) > 18.0f && (bestPass.TargetPosition.X - carrier.Position.X) * attackDir > 10.0f)
                {
                    passScore *= 1.32f;
                }
            }

            bool isThroughBall = hasPass && bestPass.IsThroughBall;
            float passSpin = 0f;
            if (hasPass && bestPass.TargetPlayer != null && isThroughBall)
            {
                float incisiveBoost = carrier.Attributes.HasPlayStyle(PlayStyle.IncisivePass) ? 1.12f : 1.0f;
                if (myTeam.Tactics.Style == TacticalStyle.DirectCounter || myTeam.Tactics.Style == TacticalStyle.JogoBonito)
                {
                    incisiveBoost *= 1.08f;
                }
                passScore *= incisiveBoost;

                if (carrier.Attributes.HasPlayStyle(PlayStyle.IncisivePass) || carrier.Attributes.HasPlayStyle(PlayStyle.Trivela) || myTeam.Tactics.Style == TacticalStyle.JogoBonito || carrier.Attributes.Curve >= 72f)
                {
                    passSpin = (carrier.Position.Y > bestPass.TargetPosition.Y) ? 4.4f : -4.4f;
                }
            }

            // 6. EVALUATE CROSSING (Flank Channels & Box Runner Tracking - AC-5.4)
            DecisionResult? crossOption = null;
            int flankAttackersInBox = 0;
            bool isInFlankChannel = ((carrier.Position.X * attackDir >= 27.5f && (distToGoal > 22.0f || MathF.Abs(carrier.Position.Y) > 15.5f)) && MathF.Abs(carrier.Position.Y) >= 13.5f) ||
                (myTeam.Tactics.Style == TacticalStyle.KickAndRush && carrier.Position.X * attackDir >= 24.0f && MathF.Abs(carrier.Position.Y) >= 13.5f);

            if (isInFlankChannel)
            {
                Player? bestTargetInBox = null;
                CrossTypology bestTypology = CrossTypology.None;
                float bestTargetScore = -1f;
                Vector2D bestCrossTarget = Vector2D.Zero;
                float bestPower = 17.5f;
                float bestHeight = 2.4f;
                float bestSpin = 0f;

                var myPlayers = myTeam.Players;
                int count = myPlayers.Count;
                int attackersInBox = 0;
                int defendersInBox = 0;
                for (int i = 0; i < count; i++)
                {
                    var mp = myPlayers[i];
                    if (mp != carrier && mp.Role != PlayerRole.GK && !mp.IsUnavailable
                        && ((mp.Position.X * attackDir >= 35.0f && MathF.Abs(mp.Position.Y) <= 16.5f)
                            || (mp.Position.X * attackDir >= 33.0f && mp.Velocity.X * attackDir >= 2.2f && MathF.Abs(mp.Position.Y) <= 14.5f)))
                        attackersInBox++;
                }
                flankAttackersInBox = attackersInBox;
                for (int o = 0; o < oppCount; o++)
                {
                    var op = opps[o];
                    if (op.Role != PlayerRole.GK && !op.IsUnavailable && op.Position.X * attackDir >= 34.5f && MathF.Abs(op.Position.Y) <= 18.0f)
                        defendersInBox++;
                }

                float bestTargetSeparation = 0f;
                for (int i = 0; i < count && attackersInBox > 0; i++)
                {
                    var tm = myPlayers[i];
                    if (tm == carrier || tm.Role == PlayerRole.GK || tm.Role == PlayerRole.CB || tm.Role == PlayerRole.LB || tm.Role == PlayerRole.RB) continue;
                    if ((tm.Position.X - carrier.Position.X) * attackDir <= -3.5f) continue; // Do not cross backwards out of the box

                    bool isInBox = (tm.Position.X * attackDir >= 35.5f && MathF.Abs(tm.Position.Y) <= 15.0f)
                        || (tm.Position.X * attackDir >= 33.5f && tm.Velocity.X * attackDir >= 2.2f && MathF.Abs(tm.Position.Y) <= 13.5f);

                    if (isInBox)
                    {
                        float crossDist = carrier.Position.DistanceTo(tm.Position);
                        float tmClosestOpp = 999f;
                        bool nearCrosserBlocked = false;
                        bool lowLaneBlocked = false;
                        for (int o = 0; o < oppCount; o++)
                        {
                            float d = opps[o].Position.DistanceTo(tm.Position);
                            if (d < tmClosestOpp) tmClosestOpp = d;
                            if (opps[o].Role != PlayerRole.GK)
                            {
                                float laneDist = MathUtils.DistancePointToSegment(opps[o].Position, carrier.Position, tm.Position, out Vector2D laneClosest);
                                float along = laneClosest.DistanceTo(carrier.Position);
                                // Immediate defender right in front of crosser blocks any cross; mid/far corridor defenders block driven balls & interceptable lanes
                                if (along >= 0.8f && along <= 4.2f && laneDist < 1.25f)
                                {
                                    nearCrosserBlocked = true;
                                }
                                else if (along > 4.2f && along < crossDist - 1.5f && laneDist < 1.65f)
                                {
                                    lowLaneBlocked = true;
                                }
                            }
                        }

                        // Allow wing-to-box crosses only when box runner has genuine separation (prevents automatic 1v3 possession loss)
                        bool hasAerialSuperiority = tm.HeightCm >= 186.0f || tm.Attributes.HasPlayStyle(PlayStyle.Aerial) || tm.Attributes.HeadingAccuracy >= 78f;
                        float requiredSep = (myTeam.Tactics.Style == TacticalStyle.KickAndRush || myTeam.Tactics.Style == TacticalStyle.WingPlay)
                            ? (hasAerialSuperiority ? 1.50f : 1.75f)
                            : (hasAerialSuperiority ? 1.65f : 2.05f);
                        bool allowCross = !nearCrosserBlocked && ((carrier.Position.X * attackDir >= 32.0f && crossDist <= 36.0f && tmClosestOpp >= requiredSep)
                            || (crossDist <= 30.0f && tmClosestOpp >= requiredSep + 0.35f));
                        if (!allowCross) continue;

                        // Identify 3 typologies: Driven Low, Lofted Far-Post Lob, Whipped Curving Arc
                        bool isNearPost = (tm.Position.Y * carrier.Position.Y > 0f) && (MathF.Abs(tm.Position.Y) > 4.0f);
                        bool isFarPost = (tm.Position.Y * carrier.Position.Y < -1.0f);
                        bool useLoftedLob = isFarPost
                            || lowLaneBlocked
                            || (!isNearPost && defendersInBox >= 2)
                            || (tm.HeightCm >= 184.0f || tm.Attributes.HeadingAccuracy >= 74f || tm.Attributes.HasPlayStyle(PlayStyle.Aerial));

                        CrossTypology typology;
                        float power;
                        float height;
                        float spin;
                        Vector2D targetPos;
                        float targetUtility;

                        if (isNearPost && !lowLaneBlocked && tm.Velocity.Length() > 4.0f)
                        {
                            typology = CrossTypology.DrivenLow;
                            power = 22.0f;
                            height = 0.50f;
                            spin = 0f;
                            Vector2D fwd = tm.Velocity.LengthSquared() > 0.1f ? tm.Velocity.Normalized() : tm.Facing;
                            targetPos = tm.Position + fwd * 2.0f;
                            targetUtility = tm.Attributes.Finishing * 0.50f + tm.Attributes.Pace * 0.50f;
                        }
                        else if (useLoftedLob)
                        {
                            typology = CrossTypology.LoftedFarPost;
                            // Account for subcritical air drag (~0.77 avg speed factor) & backspin float lift (+1.5 pitchSpin)
                            power = MathUtils.Clamp(13.8f + crossDist * 0.24f, 15.5f, 22.0f);
                            float estT = MathUtils.Clamp(crossDist / (power * 0.77f), 1.05f, 2.05f);
                            height = MathUtils.Clamp((1.65f + 0.45f * Ball.Gravity * estT * estT) / estT, 7.6f, 11.2f);
                            spin = (carrier.Position.Y > 0) ? -2.8f : 2.8f;
                            targetPos = PitchDimensions.ClampToPitch(
                                tm.Position + tm.Velocity * MathUtils.Clamp(estT * 0.65f, 0.35f, 1.05f), 2.5f);
                            targetUtility = (tm.HeightCm / 100f) * 30f + tm.Attributes.HeadingAccuracy * 0.40f + tm.Attributes.Jumping * 0.30f + (tm.Attributes.HasPlayStyle(PlayStyle.Aerial) ? 15f : 0f);
                        }
                        else
                        {
                            typology = CrossTypology.WhippedCurving;
                            power = MathUtils.Clamp(16.8f + crossDist * 0.22f, 18.2f, 23.5f);
                            float estT = MathUtils.Clamp(crossDist / (power * 0.81f), 0.90f, 1.70f);
                            height = MathUtils.Clamp((1.55f + 0.52f * Ball.Gravity * estT * estT) / estT, 6.6f, 9.5f);
                            spin = (carrier.Position.Y > 0) ? -4.8f : 4.8f;
                            targetPos = PitchDimensions.ClampToPitch(
                                tm.Position + tm.Velocity * MathUtils.Clamp(estT * 0.65f, 0.35f, 1.05f), 2.5f);
                            targetUtility = tm.Attributes.HeadingAccuracy * 0.50f + tm.Attributes.AttackingPositioning * 0.50f + (tmClosestOpp * 3.5f);
                        }

                        // Skip serving crosses straight into the opposing goalkeeper's claim/punch perimeter
                        var oppGkCross = oppTeam.Goalkeeper;
                        if (oppGkCross != null && !oppGkCross.IsUnavailable)
                        {
                            float gkToTarget = oppGkCross.Position.DistanceTo(targetPos);
                            float tmToTarget = tm.Position.DistanceTo(targetPos);
                            if (gkToTarget <= 5.2f && gkToTarget + 1.0f < tmToTarget && height <= 8.5f)
                            {
                                continue;
                            }
                        }

                        if (targetUtility > bestTargetScore)
                        {
                            bestTargetScore = targetUtility;
                            bestTargetInBox = tm;
                            bestTargetSeparation = tmClosestOpp;
                            bestTypology = typology;
                            bestCrossTarget = targetPos;
                            bestPower = power;
                            bestHeight = height;
                            bestSpin = spin;
                        }
                    }
                }

                if (attackersInBox > 0 && bestTargetInBox != null && !(canShoot && distToGoal <= 16.0f && MathF.Abs(carrier.Position.Y) <= 12.0f && shotScore >= 0.12f && facingGoal > 0.30f))
                {
                    float crossTacticBoost = (myTeam.Tactics.Style == TacticalStyle.KickAndRush || myTeam.Tactics.Style == TacticalStyle.WingPlay) ? 1.24f : 1.0f;
                    bool isBoxHardToPenetrate = (defendersInBox >= 3 && attackersInBox <= 1 && bestTargetSeparation < 3.5f)
                        || (defendersInBox >= 2 && attackersInBox <= 1 && bestTargetSeparation < 2.8f);
                    float senderSpaceBonus = (closestPresserDist >= 3.2f) ? 0.10f : ((closestPresserDist >= 2.0f) ? 0.05f : 0f);
                    float depthBonus = MathUtils.Clamp((carrier.Position.X * attackDir - 30.0f) / 18.0f, 0f, 1f) * 0.12f;
                    float boxRatioBonus = (attackersInBox >= 2 && attackersInBox * 2 >= defendersInBox) ? 0.08f : 0f;
                    float rawCrossScore = (0.56f + senderSpaceBonus + depthBonus + boxRatioBonus) * (0.72f + 0.28f * (carrier.Attributes.Crossing / 99f)) * crossTacticBoost;
                    float finalCrossScore = isBoxHardToPenetrate ? (rawCrossScore * 0.48f) : rawCrossScore;

                    crossOption = new DecisionResult
                    {
                        Action = ActionType.Cross,
                        Score = finalCrossScore,
                        TargetPosition = PitchDimensions.ClampToPitch(bestCrossTarget, 1.5f),
                        TargetPlayer = bestTargetInBox,
                        Power = bestPower,
                        Height = bestHeight,
                        Spin = bestSpin,
                        CrossType = bestTypology,
                        Reasoning = $"[{bestTypology}] cross to #{bestTargetInBox.Number} {bestTargetInBox.Name} in the box"
                    };
                }
            }
            bool isFlankWithNoBoxCross = isInFlankChannel && (crossOption == null || crossOption.Score <= 0.54f);

            // 7. EVALUATE DRIBBLING & 1v1 TAKE-ONS (Technical+ / Trickster+) WITH TOUCHLINE/BYLINE FUNNEL GUARD
            float dribbleScore = 0f;
            Vector2D bestDribbleDir = new Vector2D(attackDir, 0f);
            float bestDribbleSpace = float.NegativeInfinity;
            float absCarrierY = MathF.Abs(carrier.Position.Y);
            float absCarrierX = MathF.Abs(carrier.Position.X);
            bool hasCloseBoundaryThreat = closestPresserDist <= 3.0f;
            bool nearTouchline = absCarrierY >= 24.5f;
            bool nearEndLine = absCarrierX >= 45.5f;
            bool nearByline = (carrier.Position.X * attackDir >= 44.5f) && absCarrierY >= 12.0f;
            float rayMarginFloor = hasCloseBoundaryThreat ? 1.1f : 2.1f;

            for (int i = -6; i <= 6; i++)
            {
                float angleOffset = i * (MathF.PI / 8f); // +-135 deg in 22.5 deg steps to allow lateral/back escapes when trapped
                Vector2D baseDir = toGoal;
                Vector2D probeDir = baseDir.Rotate(angleOffset);
                Vector2D probeTarget = carrier.Position + probeDir * 7.0f;

                if (!PitchDimensions.IsInsidePitch(probeTarget, 0.6f))
                {
                    continue;
                }

                float minOppDist = 999f;
                float minCorridorOpp = 999f;
                Vector2D corridorEnd = carrier.Position + probeDir * 5.0f;
                for (int j = 0; j < oppCount; j++)
                {
                    float d = opps[j].Position.DistanceTo(probeTarget);
                    if (d < minOppDist) minOppDist = d;

                    if (opps[j].Role != PlayerRole.GK)
                    {
                        float dSeg = MathUtils.DistancePointToSegment(opps[j].Position, carrier.Position, corridorEnd, out Vector2D cp);
                        float along = (cp - carrier.Position).Dot(probeDir);
                        if (along >= 0.5f && along <= 5.0f && dSeg < minCorridorOpp)
                        {
                            minCorridorOpp = dSeg;
                        }
                    }
                }

                float forwardGain = probeDir.Dot(new Vector2D(attackDir, 0f));
                float progressTerm = (forwardGain >= 0f) ? (forwardGain * 3.4f) : (-MathF.Abs(forwardGain) * 1.4f);
                float corridorPenalty = (minCorridorOpp < 1.8f) ? -4.5f : 0f;
                float scoreForRay = (MathF.Min(minOppDist, 10.5f) * 0.80f) + progressTerm + corridorPenalty;

                if (nearTouchline)
                {
                    float absProbeY = MathF.Abs(probeTarget.Y);
                    if (absProbeY > absCarrierY)
                    {
                        scoreForRay -= (absProbeY - 24.5f) * (hasCloseBoundaryThreat ? 1.15f : 1.55f);
                    }
                    float inwardBias = probeDir.Y * (-MathF.Sign(carrier.Position.Y));
                    if (inwardBias > 0.15f)
                    {
                        scoreForRay += inwardBias * (hasCloseBoundaryThreat ? 2.4f : 3.4f);
                    }
                }
                if (nearEndLine)
                {
                    float absProbeX = MathF.Abs(probeTarget.X);
                    if (absProbeX > absCarrierX)
                    {
                        scoreForRay -= (absProbeX - 45.5f) * 1.65f;
                    }
                    float inwardX = probeDir.X * (-MathF.Sign(carrier.Position.X));
                    if (inwardX > 0.20f)
                    {
                        scoreForRay += inwardX * 2.8f;
                    }
                }
                if (nearByline && probeDir.X * attackDir > 0.35f)
                {
                    scoreForRay -= 2.8f; // Avoid running headfirst into goal line outside box
                }
                if (isFlankWithNoBoxCross)
                {
                    float cutInside = probeDir.Y * (-MathF.Sign(carrier.Position.Y));
                    if (cutInside > 0.25f)
                    {
                        scoreForRay += cutInside * 2.2f;
                    }
                    if (carrier.Position.X * attackDir >= 38.0f && probeDir.X * attackDir > 0.45f && MathF.Abs(probeTarget.Y) >= absCarrierY - 1.0f)
                    {
                        scoreForRay -= 2.6f; // Avoid driving blind into empty corner flag when nobody is in box
                    }
                }
                if (!PitchDimensions.IsInsidePitch(probeTarget, rayMarginFloor))
                {
                    scoreForRay -= hasCloseBoundaryThreat ? 2.8f : 5.8f;
                }

                if (scoreForRay > bestDribbleSpace)
                {
                    bestDribbleSpace = scoreForRay;
                    bestDribbleDir = probeDir;
                }
            }
            if (float.IsNegativeInfinity(bestDribbleSpace))
            {
                bestDribbleDir = (Vector2D.Zero - carrier.Position).LengthSquared() > 0.1f
                    ? (Vector2D.Zero - carrier.Position).Normalized()
                    : new Vector2D(attackDir, 0f);
                bestDribbleSpace = 0f;
            }

            // Kickoff Instinct: If at center circle right after kickoff, pass backwards to midfield pivot
            if (carrier.Position.LengthSquared() < 9.0f && carrier.Role == PlayerRole.ST && carrier.CarrierHoldTime < 0.4f && carrier.Velocity.LengthSquared() < 0.5f && hasPass)
            {
                passScore += 0.60f;
            }

            float dribbleSkill = carrier.Attributes.Dribbling / 99f;
            float dribblePlayStyleMultiplier = carrier.Attributes.HasPlayStyle(PlayStyle.Technical) ? 1.25f : 1.0f;
            if (myTeam.Tactics.Style == TacticalStyle.JogoBonito)
            {
                dribblePlayStyleMultiplier *= 1.32f;
            }
            dribbleScore = MathF.Max(0f, MathF.Min(0.85f, bestDribbleSpace / 8.0f)) * dribbleSkill * dribblePlayStyleMultiplier;
            if ((closestFrontPresserDist > 5.0f || minOppDistAhead >= 4.0f) && bestDribbleSpace > 4.5f)
            {
                // Open space carrying incentive (kept below clean progressive passes so tempo flows smoothly)
                dribbleScore = MathF.Max(dribbleScore, 0.48f * dribbleSkill * dribblePlayStyleMultiplier);
            }
            if (closestFrontPresserDist < 2.8f && minOppDistAhead >= 2.0f && (carrier.Attributes.Dribbling >= 65f || carrier.Attributes.Agility >= 65f))
            {
                // BurstCut take-on incentive: beat closing defender
                dribbleScore = MathF.Max(dribbleScore, 0.53f * dribbleSkill * dribblePlayStyleMultiplier);
            }

            // 8. FINAL DECISION SELECTION (NATURAL COMPETITIVE UTILITY ARBITRATION)
            
            // 8a. 1v1 Breakaway Finishes & Contextual Curler Highlights (never blind 30m potshots)
            if (isMiracleShot && !isPrematureLongShotSuppressed && blockers <= 1 && distToGoal <= 23.5f)
            {
                string desc = $"[FINESSE SHOT+] Curled shot at top corner (xG: {expectedGoals:F2})";
                return new DecisionResult
                {
                    Action = ActionType.Shoot,
                    Score = MathF.Max(0.92f, shotScore),
                    ExpectedGoals = expectedGoals,
                    TargetPosition = shotTarget,
                    Power = carrier.Attributes.GetMaxShotSpeed(),
                    Height = 1.8f,
                    Spin = shotSpin,
                    IsMiracle = true,
                    Reasoning = desc
                };
            }

            // 1v1 Breakaway Situation: Clean 1v1 against GK having broken clean through on goal
            bool noDefendersAhead = true;
            for (int o = 0; o < oppCount; o++)
            {
                var op = opps[o];
                if (op.Role == PlayerRole.GK) continue;
                if ((op.Position.X - carrier.Position.X) * attackDir > -1.0f && MathF.Abs(op.Position.Y - carrier.Position.Y) < 10.0f)
                {
                    noDefendersAhead = false;
                    break;
                }
            }

            bool is1v1Breakaway = (carrier.Role == PlayerRole.ST || carrier.Role == PlayerRole.RW || carrier.Role == PlayerRole.LW || carrier.Role == PlayerRole.CAM) 
                && noDefendersAhead && distToGoal < 16.0f && facingGoal > 0.40f && shotAngleSpan >= 0.34f
                && (carrier.Position.X * attackDir > 20.0f);

            if (is1v1Breakaway)
            {
                // Strikers in 1v1 never pass backwards into midfield!
                if (hasPass)
                {
                    bool isBackward = (bestPass.TargetPosition.X * attackDir < carrier.Position.X * attackDir);
                    if (isBackward) passScore = 0.0f;
                }

                // Dynamic 1v1 choice: Take-On Dribble vs Finesse Placed Finish
                float takeOnSkill = (carrier.Attributes.Dribbling * 0.35f) + (carrier.Attributes.Agility * 0.35f) + (carrier.Attributes.Pace * 0.30f);
                if (carrier.Attributes.HasPlayStyle(PlayStyle.Trickster)) takeOnSkill += 15f;
                if (carrier.Attributes.HasPlayStyle(PlayStyle.Technical)) takeOnSkill += 12f;
                if (carrier.Attributes.HasPlayStyle(PlayStyle.Rapid)) takeOnSkill += 10f;

                float evadeSign = (carrier.Position.Y >= 0) ? -1.0f : 1.0f;
                var gk1v1 = oppTeam.Goalkeeper;
                float distGk1v1 = (gk1v1 != null && !gk1v1.IsUnavailable) ? gk1v1.Position.DistanceTo(carrier.Position) : 99f;
                if (gk1v1 != null && !gk1v1.IsUnavailable)
                {
                    // Choose side around GK that opens the cleaner angle to empty goal
                    float dyFromGk = carrier.Position.Y - gk1v1.Position.Y;
                    evadeSign = (MathF.Abs(dyFromGk) > 0.35f) ? MathF.Sign(dyFromGk) : (carrier.Position.Y >= 0f ? -1.0f : 1.0f);
                }
                Vector2D knockPastDir = new Vector2D(attackDir * 0.85f, evadeSign * 0.52f).Normalized();
                bool mustAdvanceCloserIn1v1 = distToGoal > 14.0f && distGk1v1 > 4.6f && blockers == 0 && expectedGoals < 0.36f;
                bool canJukeRushingGk = gk1v1 != null && !gk1v1.IsUnavailable && distGk1v1 <= 5.4f && distToGoal > 6.5f && distToGoal <= 14.5f
                    && (carrier.Attributes.Dribbling >= 70f || carrier.Attributes.Agility >= 72f)
                    && MathF.Abs(carrier.Position.Y) < 11.5f;
                bool preferDribbleTakeOn = mustAdvanceCloserIn1v1
                    || canJukeRushingGk
                    || (carrier.Attributes.Dribbling > carrier.Attributes.Finishing + 8f && distToGoal > 13.5f && facingGoal < 0.72f);

                if (shouldSquareForHigherXg && bestXgPass.TargetPlayer != null)
                {
                    return new DecisionResult
                    {
                        Action = bestXgPass.IsThroughBall ? ActionType.ThroughBall : ActionType.Pass,
                        Score = MathF.Max(0.94f, bestXgPass.Score),
                        TargetPosition = bestXgPass.TargetPosition,
                        TargetPlayer = bestXgPass.TargetPlayer,
                        Power = MathF.Max(11.0f, MathF.Min(23.0f, bestXgPass.PassSpeed)),
                        Height = bestXgPass.PassHeight,
                        Reasoning = $"Higher-xG square pass in 2v1 to #{bestXgPass.TargetPlayer.Number} {bestXgPass.TargetPlayer.Name} (Pass xG: {bestPassExpectedGoals:F2} > Shot xG: {trueCarrierXg:F2})"
                    };
                }

                if (!preferDribbleTakeOn && canShoot && shotScore > 0.14f)
                {
                    float cornerSide = (shotTarget.Y >= 0f) ? 1.0f : -1.0f;
                    float finesseCurve = (cornerSide * attackDir) * 2.4f;
                    string desc = $"[1v1 FINESSE] Curled finish past goalkeeper (xG: {MathF.Max(0.42f, expectedGoals):F2})";
                    return new DecisionResult
                    {
                        Action = ActionType.Shoot,
                        Score = MathF.Max(0.92f, shotScore),
                        ExpectedGoals = MathF.Max(0.42f, expectedGoals),
                        TargetPosition = shotTarget,
                        Power = carrier.Attributes.GetMaxShotSpeed() * 0.94f,
                        Height = 0.25f + (float)rng.NextDouble() * 0.35f,
                        Spin = finesseCurve,
                        Reasoning = desc
                    };
                }
                else
                {
                    Vector2D breakawayTarget = mustAdvanceCloserIn1v1
                        ? Vector2D.Lerp(carrier.Position, oppGoal + new Vector2D(-attackDir * 9.5f, evadeSign * 2.0f), 0.75f)
                        : (carrier.Position + knockPastDir * (canJukeRushingGk ? 6.5f : 14.0f));
                    return new DecisionResult
                    {
                        Action = ActionType.Dribble,
                        Score = MathF.Max(0.86f, 0.90f * (takeOnSkill / 99f)),
                        TargetPosition = PitchDimensions.ClampToPitch(breakawayTarget, 1.5f),
                        Power = carrier.Attributes.GetMaxSprintSpeed(),
                        Reasoning = canJukeRushingGk
                            ? "1v1 GK Juke: Knocking ball wide around advancing goalkeeper"
                            : "1v1 Advance: Driving closer inside box for high-xG 1v1 finish"
                    };
                }
            }

            // 8b. Immediate Tackling Danger / Panic Kick
            bool isOffBalancePanicking = carrier.BodyBalance < 0.25f;
            if (isOffBalancePanicking && hasPass && bestPass.Score > 0.25f)
            {
                return new DecisionResult
                {
                    Action = isThroughBall ? ActionType.ThroughBall : ActionType.Pass,
                    Score = bestPass.Score,
                    TargetPosition = bestPass.TargetPosition,
                    TargetPlayer = bestPass.TargetPlayer,
                    Power = bestPass.PassSpeed,
                    Height = bestPass.PassHeight,
                    Reasoning = "Off-balance panic release under pressure"
                };
            }

            // 8c. Crossing from wide flank areas when teammates are positioned in the box
            if (crossOption != null && crossOption.Score > 0.54f && MathF.Abs(carrier.Position.Y) >= 13.5f && distToGoal > 11.0f)
            {
                float crossPassRatio = (flankAttackersInBox >= 2 || myTeam.Tactics.Style == TacticalStyle.WingPlay || myTeam.Tactics.Style == TacticalStyle.KickAndRush) ? 0.86f : 1.02f;
                if (crossOption.Score >= shotScore && crossOption.Score >= passScore * crossPassRatio)
                {
                    return crossOption;
                }
            }

            // 8d. Instinctive Goal Shooting vs Advancing Closer / Juking Keeper in Open Box
            var boxGk = oppTeam.Goalkeeper;
            float distBoxGkToCarrier = (boxGk != null && !boxGk.IsUnavailable) ? boxGk.Position.DistanceTo(carrier.Position) : 99f;
            bool canAdvanceCloserInBox = distToGoal > 14.0f && distToGoal <= 17.5f
                && MathF.Abs(carrier.Position.Y) < 13.5f
                && closestFrontPresserDist > 3.0f
                && blockers <= 1
                && (hasOpenGrassAhead || bestDribbleSpace > 3.2f)
                && distBoxGkToCarrier > 4.6f
                && expectedGoals < 0.32f;

            bool isShooterRole = (carrier.Role != PlayerRole.GK && carrier.Role != PlayerRole.CB);
            bool isTapIn = canShoot && distToGoal < 6.5f && facingGoal > 0.15f && shotAngleSpan >= 0.24f;
            isClinicalBoxFinish = canShoot && !canAdvanceCloserInBox && distToGoal <= 14.8f && MathF.Abs(carrier.Position.Y) < 14.5f && facingGoal > 0.14f && shotAngleSpan >= 0.34f && (blockers <= 2 || distToGoal < 11.5f);
            if (isClinicalBoxFinish)
            {
                expectedGoals = MathF.Max(0.20f, expectedGoals);
                shotScore = MathF.Max(0.85f, shotScore * 1.50f);
            }

            bool isBoxStrike = !isPrematureLongShotSuppressed && !canAdvanceCloserInBox && canShoot && distToGoal <= 18.2f && MathF.Abs(carrier.Position.Y) < 16.5f && facingGoal > -0.25f && blockers <= 3
                && ((distToGoal <= 13.5f && shotScore > 0.035f && (shotScore >= passScore * 0.38f || !hasPass))
                    || (shotScore >= 0.08f && (shotScore >= passScore * 0.44f || distToGoal < 17.5f || !hasPass)))
                && ((MathF.Abs(carrier.Position.Y) <= 14.0f) || shotScore >= (crossOption?.Score ?? 0f) * 0.42f);
            bool isUrgentBoxSnap = canShoot && !canAdvanceCloserInBox && facingGoal > -0.10f
                && ((!isPrematureLongShotSuppressed && distToGoal <= 19.0f && (closestPresserDist <= 4.5f || minClosingTime < 0.90f) && blockers <= 3 && shotScore > 0.04f)
                    || (distToGoal <= 18.8f && closestPresserDist <= 3.6f && MathF.Abs(carrier.Position.Y) <= 13.5f && blockers <= 2 && shotScore >= 0.09f)
                    || (!isPrematureLongShotSuppressed && distToGoal <= 21.0f && isDefenderClosingInFront && !hasOpenGrassAhead && blockers <= 2 && shotScore > 0.04f))
                && ((MathF.Abs(carrier.Position.Y) <= 14.5f) || shotScore >= (crossOption?.Score ?? 0f) * 0.40f);
            bool isShotSuperior = !isPrematureLongShotSuppressed && !canAdvanceCloserInBox && canShoot && facingGoal > -0.05f && blockers <= 2
                && ((distToGoal <= 16.8f && shotScore >= 0.08f && shotScore >= passScore * 0.40f)
                    || (distToGoal <= 19.8f && !hasOpenGrassAhead && shotScore >= 0.12f && shotScore >= passScore * 0.50f))
                && shotScore >= (crossOption?.Score ?? 0f) * 0.40f;
            bool isEdgeOfBoxStrike = !isPrematureLongShotSuppressed && !canAdvanceCloserInBox && canShoot && !hasOpenGrassAhead && distToGoal <= maxShootingRange
                && MathF.Abs(carrier.Position.Y) <= 15.0f && facingGoal > 0.15f
                && ((distToGoal <= 20.5f && blockers <= 2 && (!hasPass || passScore < 0.72f) && shotScore >= 0.11f && carrier.Attributes.LongShots >= 62f)
                    || (distToGoal > 20.5f && distToGoal <= 23.5f && blockers <= 1 && (!hasPass || passScore < 0.56f) && shotScore >= 0.22f && carrier.Attributes.LongShots >= 72f)
                    || (distToGoal > 23.5f && blockers <= 1 && (!hasPass || passScore < 0.52f) && hasSpecialistShooting && carrier.Attributes.LongShots >= 82f && shotScore >= 0.30f));

            // Shoot from edge of box instead of backward recycle or dead-end shielding when forward lanes are shut
            bool onlyBackwardOrWeakOutlet = !hasPass || passScore < 0.38f
                || (shotScore >= 0.14f && blockers <= 2 && bestPass.TargetPosition.X * attackDir < carrier.Position.X * attackDir - 3.0f);
            bool noOutletBoxSnapshot = canShoot && !canAdvanceCloserInBox && distToGoal <= 22.2f && MathF.Abs(carrier.Position.Y) <= 14.5f
                && facingGoal > 0.16f && blockers <= 3
                && onlyBackwardOrWeakOutlet
                && (closestPresserDist <= 3.6f || !hasOpenGrassAhead);

            bool hasViableAlternativeToHardAngleShot = (hasPass && bestPass.IsLaneClear && bestPass.Score >= 0.34f)
                || (crossOption != null && crossOption.Score >= 0.50f);
            bool isWideHardAngle = shotAngleSpan < 0.28f || (MathF.Abs(carrier.Position.Y) > 10.5f && shotAngleSpan < 0.36f);
            bool isLowXgHardAngle = (expectedGoals < 0.055f || isWideHardAngle) && !isTapIn;
            if (isPrematureLongShotSuppressed || (isLowXgHardAngle && hasViableAlternativeToHardAngleShot))
            {
                isShotSuperior = false;
                isEdgeOfBoxStrike = false;
                isBoxStrike = false;
                if (isLowXgHardAngle && hasViableAlternativeToHardAngleShot)
                {
                    isUrgentBoxSnap = false;
                    noOutletBoxSnapshot = false;
                }
            }

            if (shouldSquareForHigherXg && bestXgPass.TargetPlayer != null)
            {
                return new DecisionResult
                {
                    Action = bestXgPass.IsThroughBall ? ActionType.ThroughBall : ActionType.Pass,
                    Score = MathF.Max(0.90f, bestXgPass.Score),
                    TargetPosition = bestXgPass.TargetPosition,
                    TargetPlayer = bestXgPass.TargetPlayer,
                    Power = MathF.Max(11.0f, MathF.Min(23.0f, bestXgPass.PassSpeed)),
                    Height = bestXgPass.PassHeight,
                    Reasoning = $"Higher-xG square pass to #{bestXgPass.TargetPlayer.Number} {bestXgPass.TargetPlayer.Name} (Pass xG: {bestPassExpectedGoals:F2} > Shot xG: {trueCarrierXg:F2})"
                };
            }

            if (isClinicalBoxFinish || isTapIn || isShotSuperior || isBoxStrike || isUrgentBoxSnap || isEdgeOfBoxStrike || noOutletBoxSnapshot)
            {
                string desc = (distToGoal < 7.0f) ? $"Point-blank finish on goal (xG: {expectedGoals:F2})" :
                              (distToGoal <= 14.0f) ? $"Clinical box finish on goal (xG: {expectedGoals:F2})" :
                              $"Strike at goal (xG: {expectedGoals:F2})";
                return new DecisionResult
                {
                    Action = ActionType.Shoot,
                    Score = (isTapIn || isClinicalBoxFinish) ? MathF.Max(0.85f, shotScore) : shotScore,
                    ExpectedGoals = expectedGoals,
                    TargetPosition = shotTarget,
                    Power = carrier.Attributes.GetMaxShotSpeed(),
                    Height = (distToGoal < 6.0f) ? 0.15f + (float)rng.NextDouble() * 0.25f : 0.30f + (float)rng.NextDouble() * 0.45f,
                    Spin = shotSpin,
                    IsMiracle = false,
                    Reasoning = desc
                };
            }

            // Domain 3: Drive closer into central box (9-11m) when outer box or approach grass is open without close presser
            if ((isPrematureLongShotSuppressed && hasOpenGrassAhead && closestPresserDist > 3.2f && distToGoal <= 34.0f) || canAdvanceCloserInBox)
            {
                // Passing priority: release to better-placed central/box teammate or infield cutback rather than dribbling into byline trap
                bool isInfieldBoxLayoff = bestPass.Score > 0.54f
                    && bestPass.TargetPosition.X * attackDir >= 26.0f
                    && MathF.Abs(bestPass.TargetPosition.Y) < MathF.Abs(carrier.Position.Y) - 3.5f;
                if (hasPass && bestPass.IsLaneClear && bestPass.TargetPlayer != null &&
                    ((bestPass.Score > 0.45f && bestPass.TargetPosition.DistanceTo(oppGoal) < distToGoal - 2.0f) || isInfieldBoxLayoff))
                {
                    return new DecisionResult
                    {
                        Action = isThroughBall ? ActionType.ThroughBall : ActionType.Pass,
                        Score = bestPass.Score,
                        TargetPosition = bestPass.TargetPosition,
                        TargetPlayer = bestPass.TargetPlayer,
                        Power = bestPass.PassSpeed,
                        Height = bestPass.PassHeight,
                        Spin = passSpin,
                        Reasoning = $"Box penetration pass: laying off to open teammate #{bestPass.TargetPlayer.Number}"
                    };
                }

                Vector2D boxTarget = new Vector2D(
                    oppGoal.X - attackDir * 10.0f, // Advance inside 10m closer to keeper / juke range
                    MathUtils.Clamp(carrier.Position.Y * 0.55f, -5.5f, 5.5f)
                );
                return new DecisionResult
                {
                    Action = ActionType.Dribble,
                    Score = 0.88f,
                    TargetPosition = boxTarget,
                    Power = carrier.Attributes.GetMaxSprintSpeed() * 0.95f,
                    Reasoning = "Attacker box penetration: driving past 18-yard line closer to goalkeeper"
                };
            }

            // 8e. Pass and Through-Ball Selection
            hasOpenGrassAhead = (closestFrontPresserDist > 4.0f && minClosingTime > 0.90f && bestDribbleSpace > 4.5f && distToGoal > 14.0f);
            bool isKickoffPass = (carrier.Position.LengthSquared() < 9.0f && carrier.Role == PlayerRole.ST && carrier.CarrierHoldTime < 0.4f && carrier.Velocity.LengthSquared() < 0.5f);
            bool isPenetrativeThroughBall = (hasPass && isThroughBall && bestPass.IsLaneClear && bestPass.Score > 0.42f);
            bool isUnderTacklePressure = (closestFrontPresserDist < 3.2f || (closestPresserDist < 1.2f && minClosingTime < 0.65f));

            bool isPassOptionCrowded = false;
            if (hasPass && !isThroughBall && bestPass.TargetPlayer != null)
            {
                var oppsList = oppTeam.Players;
                int oppsCount = oppsList.Count;
                for (int o = 0; o < oppsCount; o++)
                {
                    if (oppsList[o].Position.DistanceSquaredTo(bestPass.TargetPlayer.Position) < 2.5f)
                    {
                        isPassOptionCrowded = true;
                        break;
                    }
                }
            }

            float dribbleSpeed = carrier.Attributes.GetMaxSprintSpeed() * 0.88f;

            bool isDangerZone = distToGoal < 14.5f;
            bool isPassBackwardInBox = isDangerZone && !isTightOrWideAngle && hasPass && ((bestPass.TargetPosition.X - carrier.Position.X) * attackDir < -0.5f);

            // Dynamic Pass Confidence Threshold (Requirement R1: PassConfidenceThreshold = 0.22f + ((Ego - Humbleness) / 100f) * 0.28f)
            float passConfidenceThreshold = carrier.Attributes.PassConfidenceThreshold;

            // Forward-Looking 2-Ply Prediction Tree evaluation on best pass:
            if (hasPass && bestPass.TargetPlayer != null)
            {
                float projectedPassUtility = EvaluateProjectedPass(carrier, bestPass, oppTeam, oppGoal, attackDir);
                float foresight = ((carrier.Attributes.Decisions * 0.52f) + (carrier.Attributes.Anticipation * 0.48f)) / 99f;
                float passGamma = 0.20f + foresight * 0.30f;
                passScore = (passScore * (1f - passGamma)) + (projectedPassUtility * passGamma);
            }

            // Forward-Looking 2-Ply Prediction Tree evaluation on solo dribble:
            float projectedDribbleUtility = EvaluateProjectedDribble(carrier, bestDribbleDir, dribbleSpeed, oppTeam, oppGoal, attackDir);
            float mentalForesight = ((carrier.Attributes.Decisions * 0.52f) + (carrier.Attributes.Anticipation * 0.48f)) / 99f;
            float dribbleGamma = 0.18f + mentalForesight * 0.28f;
            dribbleScore = (dribbleScore * (1f - dribbleGamma)) + (projectedDribbleUtility * dribbleGamma);

            // Solo Play Tendency & Ego modulation on dribble utility:
            float soloMultiplier = 1.0f + (carrier.Attributes.SoloPlayTendency / 100f) * 0.12f + (carrier.Attributes.Ego / 100f) * 0.08f;
            float egoDribbleScore = dribbleScore * soloMultiplier;

            // Episodic TacticalMemory encounter bias vs nearest pressing defender
            Player? closestMemoryOpp = null;
            float closestMemoryOppDistSq = 4.5f * 4.5f;
            for (int o = 0; o < oppCount; o++)
            {
                var op = opps[o];
                if (op.IsUnavailable) continue;
                float dSq = carrier.Position.DistanceSquaredTo(op.Position);
                if (dSq < closestMemoryOppDistSq)
                {
                    closestMemoryOppDistSq = dSq;
                    closestMemoryOpp = op;
                }
            }
            if (closestMemoryOpp != null && carrier.Memory.TryGetEncounter(closestMemoryOpp.Id, out var duelMem) && duelMem != null
                && (duelMem.SuccessfulDribbles + duelMem.TackledCount) > 0)
            {
                float duelBias = duelMem.GetDuelAdvantageScore();
                dribbleScore *= (1.0f + duelBias * 0.22f);
                egoDribbleScore *= (1.0f + duelBias * 0.22f);
                if (hasPass)
                {
                    passScore = MathF.Max(0f, passScore - duelBias * 0.08f);
                }
            }

            // Wing Touchline & Corner Funnel Outlet: release/combine early before defender closes passing lanes against the line
            bool canBurstCut = closestFrontPresserDist < 2.8f && closestFrontPresserDist >= 1.6f && minOppDistAhead >= 2.0f
                && (carrier.Attributes.Ego >= 70f || carrier.Attributes.Dribbling >= 82f)
                && (carrier.Attributes.Dribbling >= 65f || carrier.Attributes.Agility >= 65f);
            bool isPinnedNearBoundary = absCarrierY >= 26.5f || (carrier.Position.X * attackDir >= 46.5f && absCarrierY >= 14.0f);
            if (isPinnedNearBoundary && !canBurstCut && hasPass && bestPass.IsLaneClear)
            {
                passScore *= (absCarrierY >= 28.5f) ? 1.32f : 1.18f;
            }
            if (isPinnedNearBoundary && !canBurstCut)
            {
                float touchlinePenalty = (absCarrierY >= 28.5f) ? 0.62f : 0.78f;
                dribbleScore *= touchlinePenalty;
                egoDribbleScore *= touchlinePenalty;
            }

            bool isPassConfidenceMet = bestPass.Score >= passConfidenceThreshold && bestPass.Score >= 0.28f;
            bool isPassSafeAndClear = hasPass && bestPass.IsLaneClear && (!isPassOptionCrowded || isThroughBall) && bestPass.Score >= 0.28f && !isPassBackwardInBox;
            bool shouldPass = !isPassBackwardInBox && (isKickoffPass || (isPenetrativeThroughBall && isPassConfidenceMet) || (isPassSafeAndClear && (isPassConfidenceMet || (isPinnedNearBoundary && !canBurstCut && closestPresserDist < 5.5f && passScore >= 0.42f)) && (isUnderTacklePressure || bestPass.Score > passConfidenceThreshold || !hasOpenGrassAhead || isPinnedNearBoundary)));
            float passForwardDist = hasPass ? ((bestPass.TargetPosition.X - carrier.Position.X) * attackDir) : 0f;
            if (hasOpenGrassAhead && bestPass.Score < 0.44f && passForwardDist < 1.5f && !isPinnedNearBoundary)
            {
                shouldPass = false; // Carry forward into open space rather than low-conviction sideways/back pass
            }
            if (canBurstCut && (!hasPass || (bestPass.Score < 0.58f && passForwardDist < 6.0f)))
            {
                shouldPass = false;
            }
            bool isAcuteLowXgRelease = distToGoal <= 23.0f && (carrier.Position.X * attackDir >= 32.0f)
                && isTightOrWideAngle && isLowXgHardAngle && hasPass && bestPass.IsLaneClear && bestPass.Score >= 0.30f;
            bool canCutInsideCleanly = bestDribbleDir.Y * (-MathF.Sign(carrier.Position.Y)) > 0.22f
                && bestDribbleSpace >= 4.8f && closestFrontPresserDist > 3.6f && carrier.Position.X * attackDir < 43.0f;
            bool flankNoCrossRecycle = isFlankWithNoBoxCross && !canCutInsideCleanly && hasPass && bestPass.IsLaneClear && bestPass.Score >= 0.30f
                && (closestPresserDist <= 5.5f || carrier.Position.X * attackDir >= 36.5f || carrier.CarrierHoldTime >= 0.35f);
            if (isAcuteLowXgRelease || flankNoCrossRecycle)
            {
                shouldPass = true;
                isPassConfidenceMet = true;
            }

            // Ego vs Humbleness Solo Play AI Arbitration (Requirement R1):
            float egoFactor = carrier.Attributes.Ego / 99f;
            float humbleFactor = carrier.Attributes.Humbleness / 99f;
            bool hasSoloMentality = (egoFactor > 0.52f || carrier.Attributes.SoloPlayTendency > 52f);

            bool cannotFindConfidentPass = (!hasPass || !shouldPass || !isPassConfidenceMet);
            if (cannotFindConfidentPass && !isKickoffPass)
            {
                shouldPass = false; // Ego/individualist rejects unconvincing pass and chooses solo play

                // Option 1: Solo Strike from inside/edge of box (blocked from outside-box spam)
                if (hasSoloMentality && canShoot && !isPrematureLongShotSuppressed && facingGoal > 0.35f && blockers <= 1
                    && (distToGoal <= 17.5f || (distToGoal <= 22.0f && !hasOpenGrassAhead && carrier.Attributes.LongShots >= 78f)))
                {
                    float egoShotBonus = (carrier.Attributes.Ego / 99f) * 0.10f;
                    if (shotScore + egoShotBonus > 0.24f)
                    {
                        return new DecisionResult
                        {
                            Action = ActionType.Shoot,
                            Score = MathF.Max(0.78f, shotScore + egoShotBonus),
                            ExpectedGoals = expectedGoals,
                            TargetPosition = shotTarget,
                            Power = carrier.Attributes.GetMaxShotSpeed(),
                            Height = (distToGoal < 7.0f) ? 0.20f + (float)rng.NextDouble() * 0.20f : 0.32f + (float)rng.NextDouble() * 0.38f,
                            Spin = shotSpin,
                            IsMiracle = false,
                            Reasoning = $"Solo strike: High ego individualist strike at goal (Ego: {carrier.Attributes.Ego:F0}, xG: {expectedGoals:F2})"
                        };
                    }
                }

                // Option 2: Active Ball Hold-Up & Physical Shielding (Target man hold-up play with back to goal under tight challenge)
                bool isImmediateContact = (bestDribbleSpace <= 1.5f && closestPresserDist < 1.0f);
                bool isHoldUpRole = (carrier.Role == PlayerRole.ST || carrier.Attributes.Strength > 76f);
                if (isImmediateContact && isHoldUpRole && (egoFactor > 0.55f || carrier.Attributes.Bravery > 72f))
                {
                    carrier.IsShielding = (carrier.Attributes.Strength > 82f || carrier.Attributes.HasPlayStyle(PlayStyle.PressProven));
                    Vector2D awayFromPresser = -carrier.Facing;
                    float minD = 999f;
                    for (int o = 0; o < oppTeam.Players.Count; o++)
                    {
                        float od = carrier.Position.DistanceTo(oppTeam.Players[o].Position);
                        if (od < minD)
                        {
                            minD = od;
                            awayFromPresser = (carrier.Position - oppTeam.Players[o].Position).Normalized();
                        }
                    }

                    Vector2D holdTarget = PitchDimensions.ClampToPitch(carrier.Position + awayFromPresser * 0.40f, 1.5f);
                    return new DecisionResult
                    {
                        Action = ActionType.Dribble,
                        Score = 0.76f,
                        TargetPosition = holdTarget,
                        Power = carrier.Attributes.GetMaxSprintSpeed() * 0.55f,
                        Reasoning = $"Solo hold-up: Shielding possession under pressure (Ego: {carrier.Attributes.Ego:F0}, Bravery: {carrier.Attributes.Bravery:F0})"
                    };
                }

                // Option 3: Humble / Unselfish deference to open teammates if safe recycling lane exists
                if (humbleFactor > 0.55f && hasPass && bestPass.IsLaneClear && !isPassOptionCrowded && bestPass.Score >= 0.14f)
                {
                    shouldPass = true;
                }
            }

            if ((!isPassSafeAndClear || (isPassOptionCrowded && !isThroughBall)) && !isUnderTacklePressure && bestDribbleSpace < 1.2f && closestPresserDist < 1.5f && carrier.Role == PlayerRole.ST)
            {
                carrier.IsShielding = true;
            }
            else
            {
                carrier.IsShielding = false;
            }

            // Natural Ball Carrier Cadence modulated by player Ego and composure:
            // High ego players dwell on the ball slightly longer (0.08s - 0.28s) looking for openings or solo take-ons
            float egoDwell = 1.0f + (carrier.Attributes.Ego / 100f) * 0.30f;
            float scanThreshold = MathF.Max(0.08f, MathF.Min(0.28f, (closestPresserDist / 6.0f) * 0.18f * (carrier.Attributes.Composure / 90f) * egoDwell));
            bool isEarlyScanningPhase = (distToGoal >= 42.0f && carrier.CarrierHoldTime < scanThreshold && closestPresserDist > 3.8f && minClosingTime > 0.80f && !isPenetrativeThroughBall && !isKickoffPass && !isUnderTacklePressure);

            bool wantsToSoloDribble = hasSoloMentality && (egoDribbleScore > passScore * 0.95f);
            bool nearBoundaryRecycle = (absCarrierY >= 31.2f || absCarrierX >= 49.5f
                || flankNoCrossRecycle
                || (carrier.Position.X * attackDir >= 32.0f && crossOption != null && crossOption.Score <= 0.54f && !hasOpenGrassAhead));
            bool mustEmergencyPass = ((closestFrontPresserDist <= 3.2f && !canBurstCut)
                || (!hasOpenGrassAhead && closestPresserDist <= 3.2f && !canBurstCut)
                || (closestPresserDist < 1.0f && minClosingTime < 0.30f))
                && hasPass && bestPass.IsLaneClear && bestPass.Score >= 0.32f;
            bool shouldExecutePass = hasPass && (shouldPass || (nearBoundaryRecycle && bestPass.Score >= 0.30f)) && bestPass.IsLaneClear && bestPass.Score >= 0.28f && !isEarlyScanningPhase && (!wantsToSoloDribble || nearBoundaryRecycle || mustEmergencyPass || isKickoffPass || isAcuteLowXgRelease);

            if (isUnderTacklePressure && (!hasPass || bestPass.Score < 0.28f || !bestPass.IsLaneClear))
            {
                // Under tackle pressure without a clear viable pass: DO NOT throw away possession into defenders!
                if (carrier.Position.X * attackDir < -15.0f)
                {
                    // Defensive third: Safety-first emergency clearance
                    Vector2D clearDir = new Vector2D(attackDir, (float)rng.NextDouble() * 0.8f - 0.4f).Normalized();
                    return new DecisionResult
                    {
                        Action = ActionType.Clear,
                        Score = 0.86f,
                        TargetPosition = carrier.Position + clearDir * 35.0f,
                        Power = MathF.Max(24.5f, carrier.Attributes.GetMaxShotSpeed() * 0.85f),
                        Height = 13.0f,
                        Reasoning = "Emergency clearance: Relieving pressure in defensive third with no safe pass"
                    };
                }
                else
                {
                    // Midfield / Attacking third: Carry away from nearest opponent to retain possession
                    Vector2D awayFromPresser = -carrier.Facing;
                    float minD = 999f;
                    for (int o = 0; o < oppTeam.Players.Count; o++)
                    {
                        float od = carrier.Position.DistanceTo(oppTeam.Players[o].Position);
                        if (od < minD)
                        {
                            minD = od;
                            awayFromPresser = (carrier.Position - oppTeam.Players[o].Position).Normalized();
                        }
                    }
                    Vector2D holdTarget = PitchDimensions.ClampToPitch(carrier.Position + awayFromPresser * 2.0f, 1.5f);
                    carrier.IsShielding = false;
                    carrier.DribblePace = DribblePaceState.ShieldingTouch;
                    return new DecisionResult
                    {
                        Action = ActionType.Dribble,
                        Score = 0.82f,
                        TargetPosition = holdTarget,
                        Power = carrier.Attributes.GetMaxSprintSpeed() * 0.65f,
                        Reasoning = "Possession Shielding: Evasion under pressure (pass lanes obstructed)"
                    };
                }
            }

            if (shouldExecutePass && (passScore >= egoDribbleScore * 0.78f || isUnderTacklePressure || isKickoffPass || !hasOpenGrassAhead || isAcuteLowXgRelease || flankNoCrossRecycle || mustEmergencyPass))
            {
                float passError = (100f - carrier.Attributes.ShortPassing) / 99f * 0.20f;
                if (isPanicking) passError *= 2.5f;

                Vector2D noise = new Vector2D(((float)rng.NextDouble() * 2f - 1f) * passError, ((float)rng.NextDouble() * 2f - 1f) * passError);

                ActionType finalPassAction = isThroughBall ? ActionType.ThroughBall : ActionType.Pass;
                string passTypeDesc = isThroughBall ? "Penetrating through ball" : "Pass";
                float passSpeed = MathF.Max(9.5f, MathF.Min(26.5f, bestPass.PassSpeed));

                return new DecisionResult
                {
                    Action = finalPassAction,
                    Score = passScore,
                    TargetPosition = bestPass.TargetPosition + noise,
                    TargetPlayer = bestPass.TargetPlayer,
                    Power = passSpeed,
                    Height = bestPass.PassHeight,
                    Spin = passSpin,
                    Reasoning = isPanicking 
                        ? $"Rushed pressured pass to #{bestPass.TargetPlayer?.Number} under challenge!" 
                        : $"{passTypeDesc} to #{bestPass.TargetPlayer?.Number} {bestPass.TargetPlayer?.Name} (Score: {passScore:F2})"
                };
            }

            // 8e. Default: DRIVE & DRIBBLE FORWARD INTO SPACE
            dribbleSpeed = carrier.Attributes.GetMaxSprintSpeed() * 0.88f;
            Vector2D driveTarget;
            bool isBoxEntryDrive = (distToGoal < 24.0f && MathF.Abs(carrier.Position.Y) < 16.0f && closestFrontPresserDist > 3.5f);
            if (isBoxEntryDrive)
            {
                Vector2D spotCheck = oppGoal + new Vector2D(-attackDir * 11.0f, 0f);
                Vector2D toSpotDir = (spotCheck - carrier.Position);
                if (toSpotDir.LengthSquared() > 0.25f)
                {
                    Vector2D normSpot = toSpotDir.Normalized();
                    for (int o = 0; o < oppCount; o++)
                    {
                        if (opps[o].Role == PlayerRole.GK) continue;
                        if (MathUtils.DistancePointToSegment(opps[o].Position, carrier.Position, spotCheck, out Vector2D cp) < 1.8f
                            && (cp - carrier.Position).Dot(normSpot) > 0.6f)
                        {
                            isBoxEntryDrive = false;
                            break;
                        }
                    }
                }
            }

            if (isBoxEntryDrive)
            {
                Vector2D penaltySpot = oppGoal + new Vector2D(-attackDir * 11.0f, 0f);
                if (distToGoal > 11.0f)
                {
                    driveTarget = Vector2D.Lerp(carrier.Position, penaltySpot, 0.60f);
                }
                else
                {
                    // Inside the box: create shooting angle into half-space pocket rather than running straight into GK hands
                    float halfSpaceY = MathF.Sign(carrier.Position.Y) * MathF.Min(6.0f, MathF.Abs(carrier.Position.Y) + 1.5f);
                    Vector2D pocketTarget = oppGoal + new Vector2D(-attackDir * 7.5f, halfSpaceY);
                    driveTarget = Vector2D.Lerp(carrier.Position, pocketTarget, 0.50f);
                }
            }
            else
            {
                driveTarget = carrier.Position + bestDribbleDir * 10.0f;
            }

            if (driveTarget.DistanceSquaredTo(carrier.Position) < 2.0f)
            {
                driveTarget = carrier.Position + toGoal * 4.5f;
            }

            float driveSafeMargin = hasCloseBoundaryThreat ? 1.8f : 2.6f;
            if (MathF.Abs(carrier.Position.Y) >= 29.8f || MathF.Abs(carrier.Position.X) >= 48.2f)
            {
                dribbleSpeed = MathF.Min(dribbleSpeed, carrier.Attributes.GetMaxSprintSpeed() * 0.72f);
            }

            carrier.IsShielding = false;
            return new DecisionResult
            {
                Action = ActionType.Dribble,
                Score = MathF.Max(0.70f, egoDribbleScore),
                TargetPosition = PitchDimensions.ClampToPitch(driveTarget, driveSafeMargin),
                Power = dribbleSpeed,
                Reasoning = isBoxEntryDrive ? "Penetrating into 18-yard box towards goalmouth" : "Driving forward with ball into open space"
            };
        }

        // ==========================================
        // FORWARD-LOOKING PREDICTION TREES & PROJECTED EVALUATIONS
        // ==========================================

        /// <summary>
        /// Evaluates projected action outcomes across forward plies based on player foresight, decisions, and anticipation.
        /// Interface contract matching PROJECT.md.
        /// </summary>
        public static float EvaluateProjectedAction(Player carrier, MatchState state, int plyDepth)
        {
            if (carrier == null) return 0f;
            if (state != MatchState.InPlay && state != MatchState.KickOff) return 0f;

            float decisionsNorm = carrier.Attributes.Decisions / 99f;
            float anticipationNorm = carrier.Attributes.Anticipation / 99f;
            float foresight = (decisionsNorm * 0.55f) + (anticipationNorm * 0.45f);

            // Depth scaling: 2-ply projection discount factor (gamma)
            float gamma = MathF.Min(0.85f, 0.35f + foresight * 0.35f);
            float depthFactor = MathF.Pow(gamma, MathF.Max(1, plyDepth - 1));

            // Pitch location utility
            float distToCenter = carrier.Position.Length();
            float pitchUtility = MathF.Max(0.20f, 1.0f - (distToCenter / 68f));

            return MathF.Round(pitchUtility * (0.60f + foresight * 0.40f) * depthFactor, 3);
        }

        /// <summary>
        /// Evaluates 2-ply projected action outcome for a specific candidate DecisionResult.
        /// </summary>
        public static float EvaluateProjectedAction(Player carrier, DecisionResult candidate, Team myTeam, Team oppTeam, Ball ball, int plyDepth = 2)
        {
            if (carrier == null || candidate == null) return 0f;

            int attackDir = myTeam.AttackDirection;
            Vector2D oppGoal = (attackDir > 0) ? PitchDimensions.AwayGoalCenter : PitchDimensions.HomeGoalCenter;

            float foresight = ((carrier.Attributes.Decisions * 0.52f) + (carrier.Attributes.Anticipation * 0.48f)) / 99f;
            float gamma = MathF.Min(0.70f, 0.25f + foresight * 0.35f);

            float projectedUtility;
            switch (candidate.Action)
            {
                case ActionType.Pass:
                case ActionType.ThroughBall:
                    PassOption opt = new PassOption(candidate.TargetPlayer!, candidate.TargetPosition, candidate.Power, candidate.Height, candidate.Score, true, 0f, 0f, 0.5f, candidate.Action == ActionType.ThroughBall);
                    projectedUtility = EvaluateProjectedPass(carrier, opt, oppTeam, oppGoal, attackDir);
                    break;
                case ActionType.Dribble:
                    Vector2D dDir = (candidate.TargetPosition - carrier.Position);
                    if (dDir.LengthSquared() > 0.01f) dDir = dDir.Normalized();
                    else dDir = carrier.Facing;
                    projectedUtility = EvaluateProjectedDribble(carrier, dDir, candidate.Power, oppTeam, oppGoal, attackDir);
                    break;
                case ActionType.Shoot:
                    float distToGoal = carrier.Position.DistanceTo(oppGoal);
                    projectedUtility = MathF.Max(0.2f, candidate.ExpectedGoals * 1.5f + (1.0f - distToGoal / 35.0f) * 0.3f);
                    break;
                default:
                    projectedUtility = candidate.Score;
                    break;
            }

            return MathF.Round(candidate.Score * (1f - gamma) + projectedUtility * gamma, 3);
        }

        private static float EvaluateProjectedPass(Player carrier, PassOption pass, Team oppTeam, Vector2D oppGoal, int attackDir)
        {
            if (pass.TargetPlayer == null) return 0f;

            float passDist = carrier.Position.DistanceTo(pass.TargetPosition);
            float passSpeed = MathF.Max(10f, pass.PassSpeed);
            float tArrival = MathF.Max(0.15f, MathF.Min(2.5f, passDist / passSpeed));

            // Ply 2: Opponent positions at arrival time
            float minOppDistAtArrival = 999f;
            var opps = oppTeam.Players;
            int oppCount = opps.Count;
            for (int i = 0; i < oppCount; i++)
            {
                var opp = opps[i];
                Vector2D projOppPos = opp.Position + opp.Velocity * tArrival;
                float d = projOppPos.DistanceTo(pass.TargetPosition);
                if (d < minOppDistAtArrival) minOppDistAtArrival = d;
            }

            // Space score at arrival (punish trap passes into crowded space)
            float spaceScore = MathF.Min(1.0f, minOppDistAtArrival / 5.5f);

            // Goal threat at target position
            float distToGoal = pass.TargetPosition.DistanceTo(oppGoal);
            float threatScore = MathF.Max(0f, 1.0f - (distToGoal / 50.0f));

            // Progression score along attack axis
            float forwardDelta = (pass.TargetPosition.X - carrier.Position.X) * attackDir;
            float progressionScore = MathF.Max(0f, MathF.Min(1.0f, forwardDelta / 20.0f));

            return (spaceScore * 0.45f) + (threatScore * 0.35f) + (progressionScore * 0.20f);
        }

        private static float EvaluateProjectedDribble(Player carrier, Vector2D dribbleDir, float dribbleSpeed, Team oppTeam, Vector2D oppGoal, int attackDir)
        {
            float tHorizon = 0.45f;
            Vector2D projCarrierPos = carrier.Position + dribbleDir * (dribbleSpeed * tHorizon);

            if (!PitchDimensions.IsInsidePitch(projCarrierPos, 1.5f))
            {
                return 0.1f;
            }

            // Ply 2: Opponent positions after carrier carries 0.45s
            float minOppDistAtPly2 = 999f;
            var opps = oppTeam.Players;
            int oppCount = opps.Count;
            int beatenOpponents = 0;

            for (int i = 0; i < oppCount; i++)
            {
                var opp = opps[i];
                Vector2D projOppPos = opp.Position + opp.Velocity * tHorizon;
                float d = projCarrierPos.DistanceTo(projOppPos);
                if (d < minOppDistAtPly2) minOppDistAtPly2 = d;

                float initialOppDistToGoal = opp.Position.DistanceTo(oppGoal);
                float initialCarrierDistToGoal = carrier.Position.DistanceTo(oppGoal);
                float projCarrierDistToGoal = projCarrierPos.DistanceTo(oppGoal);
                if (initialOppDistToGoal < initialCarrierDistToGoal && projCarrierDistToGoal < projOppPos.DistanceTo(oppGoal))
                {
                    beatenOpponents++;
                }
            }

            float spaceScore = MathF.Min(1.0f, minOppDistAtPly2 / 5.0f);
            float goalAdvancement = (carrier.Position.DistanceTo(oppGoal) - projCarrierPos.DistanceTo(oppGoal));
            float advancementScore = MathF.Max(0f, MathF.Min(1.0f, goalAdvancement / 4.0f));
            float beatBonus = MathF.Min(0.30f, beatenOpponents * 0.15f);

            return MathF.Min(1.0f, (spaceScore * 0.40f) + (advancementScore * 0.40f) + beatBonus + 0.10f);
        }

        public static bool HasOpenGrassAhead(Player carrier, Team oppTeam, Vector2D oppGoal, out float minOppDistAhead)
        {
            minOppDistAhead = float.MaxValue;
            Vector2D toGoalDir = (oppGoal - carrier.Position).Normalized();
            bool hasOpenGrass = true;

            var opps = oppTeam.Players;
            int count = opps.Count;
            for (int i = 0; i < count; i++)
            {
                var opp = opps[i];
                if (opp.Role == PlayerRole.GK) continue;

                Vector2D toOpp = opp.Position - carrier.Position;
                float distToOpp = toOpp.Length();
                if (distToOpp < 0.1f) continue;

                float forwardDot = toOpp.Normalized().Dot(toGoalDir);
                // Inside forward 60-degree cone (cos(30 deg) ~= 0.866)
                if (forwardDot > 0.866f && distToOpp <= 5.0f)
                {
                    hasOpenGrass = false;
                    if (distToOpp < minOppDistAhead) minOppDistAhead = distToOpp;
                }
            }

            return hasOpenGrass;
        }

        public static float CalculateClinicalBoxShotScore(Player carrier, float distToGoal, float facingGoal, float expectedGoals)
        {
            return MathF.Max(0.85f, expectedGoals * 3.4f * MathF.Max(0.3f, facingGoal) * 1.50f);
        }

        private static float EstimateShotExpectedGoals(Player shooter, Vector2D shootPos, Team oppTeam, Vector2D oppGoal, int attackDir, out float angleSpan, out int blockers)
        {
            float distToGoal = shootPos.DistanceTo(oppGoal);
            Vector2D post1 = oppGoal + new Vector2D(0f, -PitchDimensions.GoalHalfWidth);
            Vector2D post2 = oppGoal + new Vector2D(0f, PitchDimensions.GoalHalfWidth);

            Vector2D v1 = (post1 - shootPos).Normalized();
            Vector2D v2 = (post2 - shootPos).Normalized();
            float dotVal = MathF.Max(-1f, MathF.Min(1f, v1.Dot(v2)));
            angleSpan = MathF.Acos(dotVal);

            blockers = 0;
            var opps = oppTeam.Players;
            int oppCount = opps.Count;
            for (int i = 0; i < oppCount; i++)
            {
                var opp = opps[i];
                if (opp.IsUnavailable || opp.Role == PlayerRole.GK) continue;

                bool inDirectCone = MathUtils.LineIntersectsCircle(shootPos, oppGoal, opp.Position, 1.6f);
                float distToOpp = shootPos.DistanceTo(opp.Position);
                bool isCloseFrontPresser = distToOpp < 2.0f && (opp.Position - shootPos).Dot(oppGoal - shootPos) > 0f;
                if (inDirectCone || isCloseFrontPresser)
                {
                    blockers++;
                }
            }

            if (angleSpan <= 0.18f)
            {
                return 0.02f;
            }

            float distDecay = MathF.Exp(-0.125f * MathF.Max(0f, distToGoal - 4.0f));
            float angleFactor = MathUtils.Clamp(MathF.Pow(angleSpan / 0.52f, 1.15f), 0.05f, 1.0f);
            float blockerFactor = MathF.Pow(0.78f, blockers);

            float finishing = shooter.Attributes?.Finishing ?? 75f;
            float xg = distDecay * angleFactor * blockerFactor * (0.15f + (finishing / 99f) * 0.55f);

            var oppGk = oppTeam.Goalkeeper;
            if (oppGk != null && !oppGk.IsUnavailable)
            {
                float gkDistToShooter = oppGk.Position.DistanceTo(shootPos);
                float gkDistToRay = MathUtils.DistancePointToSegment(oppGk.Position, shootPos, oppGoal, out _);
                bool gkAhead = (oppGk.Position.X - shootPos.X) * attackDir > -0.2f;
                if (gkAhead && gkDistToShooter <= 5.0f && gkDistToRay <= 1.35f)
                {
                    xg *= MathUtils.Clamp(0.45f + (gkDistToShooter / 5.0f) * 0.45f, 0.45f, 0.90f);
                }
                if (oppGk.Position.DistanceTo(oppGoal) > 2.2f && gkDistToRay > 2.2f)
                {
                    xg *= 1.35f;
                }
            }

            return MathUtils.Clamp(xg, 0.02f, 0.85f);
        }
    }
}
