namespace Futgol.Engine.AI
{
    using System;
    using System.Collections.Generic;
    using Futgol.Engine.Entities;
    using Futgol.Engine.Math;
    using Futgol.Engine.Pitch;
    public struct PassOption
    {
        public Player TargetPlayer;
        public Vector2D TargetPosition;
        public float PassSpeed;
        public float PassHeight;
        public float Score;
        public bool IsLaneClear;
        public float Risk;
        public float ExpectedThreatDelta;
        public float PitchControlProb;
        public bool IsThroughBall;
        public float InterceptionRiskGate;

        public PassOption(Player target, Vector2D pos, float speed, float height, float score, bool isLaneClear, float risk, float xtDelta = 0f, float pitchControl = 0.5f, bool isThroughBall = false, float irg = 0f)
        {
            TargetPlayer = target;
            TargetPosition = pos;
            PassSpeed = speed;
            PassHeight = height;
            Score = score;
            IsLaneClear = isLaneClear;
            Risk = risk;
            ExpectedThreatDelta = xtDelta;
            PitchControlProb = pitchControl;
            IsThroughBall = isThroughBall;
            InterceptionRiskGate = irg;
        }
    }

    public class PassingEvaluator
    {
        public PassingEvaluator() {}

        public static List<PassOption> EvaluatePassingOptions(Player carrier, Team myTeam, Team oppTeam, Vector2D carrierFacing)
        {
            PassOption[] buffer = new PassOption[16];
            int count = EvaluateAllPasses(carrier, myTeam, oppTeam, new Ball(), buffer);
            var list = new List<PassOption>();
            for (int i = 0; i < count; i++) list.Add(buffer[i]);
            return list;
        }

        public static float CalculateKinematicRunnerArrivalTime(Player runner, Vector2D target)
        {
            Vector2D toTarget = target - runner.Position;
            float runnerDist = toTarget.Length();
            Vector2D targetDir = (runnerDist > 0.001f) ? toTarget / runnerDist : Vector2D.UnitX;
            Vector2D facing = (runner.Facing.LengthSquared() > 0.01f) ? runner.Facing.Normalized() : targetDir;
            float cosTheta = facing.Dot(targetDir);

            float t_turn;
            if (cosTheta >= 0.707f) t_turn = 0.05f;
            else if (cosTheta >= 0.0f) t_turn = 0.18f;
            else if (cosTheta >= -0.707f) t_turn = 0.30f;
            else t_turn = 0.42f;

            float a = (runner.Attributes != null) ? runner.Attributes.GetMaxAcceleration() : 7.0f;
            float decel = (runner.Attributes != null) ? runner.Attributes.GetMaxDeceleration() : 5.8f;
            float v0 = (runnerDist > 0.001f) ? runner.Velocity.Dot(targetDir) : runner.Velocity.Length();
            float v_max = (runner.Attributes != null) ? runner.Attributes.GetMaxSprintSpeed() : 8.5f;
            float t_motion = PlayerAttributes.ComputeMorinArrivalTime(v0, v_max, a, decel, runnerDist);

            return t_turn + t_motion;
        }

        public static float CalculateKinematicDefenderArrivalTime(Player defender, Vector2D target)
        {
            Vector2D defToTarget = target - defender.Position;
            float defDist = defToTarget.Length();
            Vector2D defTargetDir = (defDist > 0.001f) ? defToTarget / defDist : Vector2D.UnitX;
            Vector2D defFacing = (defender.Facing.LengthSquared() > 0.01f) ? defender.Facing.Normalized() : defTargetDir;
            float defCosTheta = defFacing.Dot(defTargetDir);

            float defTurn;
            if (defCosTheta >= 0.707f) defTurn = 0.05f;
            else if (defCosTheta >= 0.0f) defTurn = 0.18f;
            else if (defCosTheta >= -0.707f) defTurn = 0.30f;
            else defTurn = 0.42f;

            float defReaction = 0.35f;
            if (defCosTheta < 0.45f) defReaction += 0.14f;
            if (defCosTheta < -0.15f) defReaction += 0.32f;

            float defA = (defender.Attributes != null) ? defender.Attributes.GetMaxAcceleration() : 7.0f;
            float defDecel = (defender.Attributes != null) ? defender.Attributes.GetMaxDeceleration() : 5.8f;
            float defV0 = (defDist > 0.001f) ? defender.Velocity.Dot(defTargetDir) : defender.Velocity.Length();
            float defVMax = (defender.Attributes != null) ? defender.Attributes.GetMaxSprintSpeed() : 8.5f;
            float defMotion = PlayerAttributes.ComputeMorinArrivalTime(defV0, defVMax, defA, defDecel, defDist);

            return defTurn + defReaction + defMotion;
        }

        public bool EvaluateThroughPass(Player carrier, Player runner, Player defender, Vector2D target, out float arrivalAdvantage)
        {
            float t_runner = CalculateKinematicRunnerArrivalTime(runner, target);
            float t_def = CalculateKinematicDefenderArrivalTime(defender, target);
            arrivalAdvantage = t_def - t_runner;

            // 2.0m Ground Corridor Clearance Check
            float distToSegmentSq = MathUtils.DistanceSquaredPointToSegment(defender.Position, carrier.Position, target, out Vector2D closestOnLane);
            float distToLane = MathF.Sqrt(distToSegmentSq);
            float passDist = carrier.Position.DistanceTo(target);
            float distAlongLane = (closestOnLane - carrier.Position).Length();
            float progressAlongPass = (passDist > 0.01f) ? distAlongLane / passDist : 0f;

            bool groundBlocked = false;
            if (progressAlongPass > 0.05f && progressAlongPass < 0.95f && distToLane < 2.0f)
            {
                groundBlocked = true;
            }

            if (groundBlocked)
            {
                bool hasChipStats = carrier.Attributes.Passing >= 74f && carrier.Attributes.Vision >= 74f && passDist >= 14.0f;
                if (!hasChipStats)
                {
                    return false;
                }
            }

            // Hardened safety margin threshold (0.65s)
            if (arrivalAdvantage < 0.65f)
            {
                return false;
            }

            return true;
        }

        public static int EvaluateAllPasses(Player carrier, Team myTeam, Team oppTeam, Ball ball, PassOption[] outBuffer)
        {
            int optionCount = 0;
            int attackDir = myTeam.AttackDirection;
            Vector2D oppGoal = (attackDir > 0) ? PitchDimensions.AwayGoalCenter : PitchDimensions.HomeGoalCenter;
            var teammates = myTeam.Players;
            var opponents = oppTeam.Players;

            int teamCount = teammates.Count;
            int oppCount = opponents.Count;
            float oppDefLineX = TacticalMindEngine.FindOpponentOffsideLineX(oppTeam, attackDir);

            for (int i = 0; i < teamCount; i++)
            {
                var teammate = teammates[i];
                if (teammate == carrier || teammate.Role == PlayerRole.GK || teammate.IsUnavailable) continue;

                Vector2D start = carrier.Position;

                // Check Offside Legality at moment of pass (human vision perception margin allows marginal offside traps)
                float visionOffsideMargin = 0.45f + ((100f - carrier.Attributes.Vision) / 99f) * 1.05f;
                float offsideDelta = (teammate.Position.X - oppDefLineX) * attackDir;
                bool isReceiverCurrentlyOffside = (teammate.Position.X * attackDir > 0.05f)
                    && ((teammate.Position.X - start.X) * attackDir > 0.05f)
                    && (offsideDelta > visionOffsideMargin);

                // --- PASS OPTION 1: PASS TO FEET / SHORT STRIDE (Accurate lead matching kicked speed & human inertia) ---
                float approxPassDist = start.DistanceTo(teammate.Position);
                float approxPassSpeed = MathF.Max(9.6f, 8.4f + approxPassDist * 0.56f + (carrier.Attributes.Passing / 99f) * 1.8f);
                float approxFlightTime = approxPassDist / MathF.Max(6.5f, approxPassSpeed * MathF.Exp(-0.024f * approxPassDist));
                Vector2D dirToMate = (approxPassDist > 0.1f) ? (teammate.Position - start) / approxPassDist : new Vector2D(attackDir, 0f);
                float mateSpeed = teammate.Velocity.Length();
                float mateFwdAlign = (mateSpeed > 0.5f) ? (teammate.Velocity / mateSpeed).Dot(dirToMate) : 0f;
                float leadFactor;
                if (mateSpeed < 0.8f)
                {
                    leadFactor = 0.08f;
                }
                else if (mateFwdAlign >= -0.10f)
                {
                    // 1-step refined flight-time lead so moving receivers meet passes in stride without trailing behind feet
                    float firstLead = MathUtils.Clamp(approxFlightTime * 0.82f, 0.14f, 1.15f);
                    Vector2D estPos = PitchDimensions.ClampToPitch(teammate.Position + teammate.Velocity * firstLead, 0.8f);
                    float refinedDist = start.DistanceTo(estPos);
                    float refinedSpeed = MathF.Max(9.6f, 8.4f + refinedDist * 0.56f + (carrier.Attributes.Passing / 99f) * 1.8f);
                    float refinedFlightTime = refinedDist / MathF.Max(6.5f, refinedSpeed * MathF.Exp(-0.024f * refinedDist));
                    leadFactor = MathUtils.Clamp(refinedFlightTime * 0.82f, 0.14f, 1.15f);
                }
                else
                {
                    leadFactor = MathUtils.Clamp(approxFlightTime * 0.50f, 0.08f, 0.32f);
                }
                Vector2D targetFeet = teammate.Position + teammate.Velocity * leadFactor;
                targetFeet = PitchDimensions.ClampToPitch(targetFeet, 0.8f);
                float distFeet = start.DistanceTo(targetFeet);

                float minGroundPassDist = (start.DistanceTo(oppGoal) <= 18.0f) ? 3.2f : 4.0f;
                float maxGroundPassDist = (carrier.Attributes.LongPassing >= 78f) ? 31.0f : 27.0f;
                if (distFeet >= minGroundPassDist && distFeet <= maxGroundPassDist)
                {
                    EvaluatePassCandidate(carrier, teammate, start, targetFeet, distFeet, isThroughBall: false, isReceiverCurrentlyOffside,
                        attackDir, oppDefLineX, oppGoal, myTeam, oppTeam, opponents, oppCount, outBuffer, ref optionCount);
                }

                // --- PASS OPTION 2: PENETRATING THROUGH-BALL INTO LEAD SPACE ---
                // Only for onside runners in forward-leaning roles making genuine attacking runs into space
                float forwardDistToTeammate = (teammate.Position.X - start.X) * attackDir;
                bool isForwardAttackingRole = teammate.Role == PlayerRole.ST || teammate.Role == PlayerRole.RW || 
                    teammate.Role == PlayerRole.LW || teammate.Role == PlayerRole.CAM || 
                    (teammate.Role == PlayerRole.CM && forwardDistToTeammate > 6.0f);

                bool isCarrierInDefensiveThird = (start.X * attackDir < -12.0f) &&
                    myTeam.Tactics.Style != Futgol.Engine.Tactics.TacticalStyle.DirectCounter &&
                    myTeam.Tactics.Style != Futgol.Engine.Tactics.TacticalStyle.KickAndRush;
                bool isValidThroughBallZone = !isCarrierInDefensiveThird && (teammate.Position.X * attackDir > -10.0f && forwardDistToTeammate > 4.0f);

                if (!isReceiverCurrentlyOffside && isForwardAttackingRole && isValidThroughBallZone)
                {
                    // Receiver must be moving forward or have clear space ahead
                    float runnerForwardV = teammate.Velocity.X * attackDir;
                    float anticipatedBurst = MathF.Max(0.5f, runnerForwardV > 0f ? runnerForwardV : (teammate.Attributes.Pace / 99f) * 3.5f);
                    
                    float distCarrierToTeammate = start.DistanceTo(teammate.Position);
                    float baseLead = 3.2f + (teammate.Attributes.Pace / 99f) * 4.2f;
                    float depthFactor = MathF.Max(0.82f, MathF.Min(1.22f, distCarrierToTeammate / 22.0f));
                    float leadDist = baseLead * depthFactor + (anticipatedBurst * 0.42f);
                    float maxLeadDist = (distCarrierToTeammate >= 16.0f) ? 13.5f : 10.5f;
                    leadDist = MathF.Min(leadDist, maxLeadDist);

                    // Primary target: straight ahead into space (including diagonal/lateral stride component)
                    Vector2D targetThrough = teammate.Position + new Vector2D(attackDir * leadDist, teammate.Velocity.Y * 0.72f);
                    targetThrough = PitchDimensions.ClampToPitch(targetThrough, 2.0f);
                    float distThrough = start.DistanceTo(targetThrough);

                    float maxTbDist = (myTeam.Tactics.Style == Futgol.Engine.Tactics.TacticalStyle.KickAndRush) ? 30.0f : 26.0f;
                    if (distThrough >= 8.0f && distThrough <= maxTbDist && targetThrough.DistanceTo(oppGoal) >= 13.5f)
                    {
                        EvaluateThroughBallCandidate(carrier, teammate, start, targetThrough, distThrough,
                            attackDir, oppDefLineX, oppGoal, myTeam, oppTeam, opponents, oppCount, outBuffer, ref optionCount);
                    }

                    // Secondary target: diagonal channel run (ST cuts wide, wingers cut inside)
                    float diagY = 0f;
                    if (teammate.Role == PlayerRole.ST)
                    {
                        diagY = (teammate.Position.Y >= 0) ? -5.0f : 5.0f;
                    }
                    else if (teammate.Role == PlayerRole.LW || teammate.Role == PlayerRole.RW)
                    {
                        diagY = (teammate.Role == PlayerRole.LW) ? 4.5f : -4.5f;
                        if (attackDir < 0) diagY = -diagY;
                    }

                    if (MathF.Abs(diagY) > 1.0f)
                    {
                        Vector2D diagTarget = teammate.Position + new Vector2D(attackDir * leadDist * 0.85f, diagY);
                        diagTarget = PitchDimensions.ClampToPitch(diagTarget, 2.0f);
                        float diagDist = start.DistanceTo(diagTarget);

                        if (diagDist >= 8.0f && diagDist <= maxTbDist && diagTarget.DistanceTo(oppGoal) >= 13.5f)
                        {
                            EvaluateThroughBallCandidate(carrier, teammate, start, diagTarget, diagDist,
                                attackDir, oppDefLineX, oppGoal, myTeam, oppTeam, opponents, oppCount, outBuffer, ref optionCount);
                        }
                    }
                }
            }

            // Insertion sort by score descending
            for (int i = 1; i < optionCount; i++)
            {
                var key = outBuffer[i];
                int j = i - 1;
                while (j >= 0 && outBuffer[j].Score < key.Score)
                {
                    outBuffer[j + 1] = outBuffer[j];
                    j--;
                }
                outBuffer[j + 1] = key;
            }

            return optionCount;
        }

        /// <summary>
        /// Through-ball specific evaluation.
        /// </summary>
        private static void EvaluateThroughBallCandidate(Player carrier, Player teammate, Vector2D start, Vector2D target, float passDist,
            int attackDir, float oppDefLineX, Vector2D oppGoal,
            Team myTeam, Team oppTeam, System.Collections.Generic.List<Player> opponents, int oppCount,
            PassOption[] outBuffer, ref int optionCount)
        {
            if (optionCount >= outBuffer.Length) return;

            // Runner must have adequate separation from nearest defender at pass launch (AC-2.2 / T-007)
            float minRunnerToOppDist = 999f;
            for (int j = 0; j < oppCount; j++)
            {
                float d = teammate.Position.DistanceTo(opponents[j].Position);
                if (d < minRunnerToOppDist) minRunnerToOppDist = d;
            }
            float requiredSeparation = (teammate.Attributes.HasPlayStyle(PlayStyle.QuickStep) || teammate.Attributes.HasPlayStyle(PlayStyle.Rapid)) ? 1.20f : 1.50f;
            if (minRunnerToOppDist < requiredSeparation)
            {
                return; // Runner is too tightly marked (< 1.50m)
            }

            // Through-balls are driven and weighted — arrival synchronized with runner stride & controllable arrival pace
            float runnerDist = teammate.Position.DistanceTo(target);
            float runnerMaxSpd = MathF.Max(6.0f, teammate.Attributes.GetMaxSprintSpeed());
            float t_runner = (runnerDist / runnerMaxSpd) + 0.12f;
            float N = MathF.Max(1f, t_runner / 0.02f);
            float frictionDecayAtArrival = MathF.Pow(Ball.GroundFriction, N);
            float geomSum = 1.666667f * (1.0f - frictionDecayAtArrival);
            float idealPassSpeed = passDist / MathF.Max(0.15f, geomSum);
            // Weight ball so arrival velocity remains controllable (no frictionless * 1.12 blast past receiver)
            float maxControllableArrivalSpd = MathF.Max(13.8f, runnerMaxSpd + 5.0f);
            float maxSpeedForControl = maxControllableArrivalSpd / MathF.Max(0.22f, frictionDecayAtArrival);
            float skillWeightFactor = (carrier.Attributes.Passing >= 80f && carrier.Attributes.Vision >= 80f)
                ? 1.0f
                : 1.035f;
            float weightedSpeed = MathF.Min(idealPassSpeed * skillWeightFactor, maxSpeedForControl);
            float minPassSpeed = MathUtils.Clamp(passDist * 0.72f + 2.5f, 8.0f, 12.0f);
            float maxPassSpeed = MathF.Min(28.0f, carrier.Attributes.GetMaxPassSpeed());
            float passSpeed = MathUtils.Clamp(weightedSpeed, minPassSpeed, maxPassSpeed);

            // 1. Through-Ball Corridor Clearance & Dynamic Arrival Check
            bool laneClear = true;
            float minOppDistToLaneSq = 999999f;
            bool groundBlocked = false;
            Player? blockingDefender = null;
            float blockingDistAlongLane = 0f;

            for (int j = 0; j < oppCount; j++)
            {
                var opp = opponents[j];
                float distToSegmentSq = MathUtils.DistanceSquaredPointToSegment(opp.Position, start, target, out Vector2D closestOnLane);
                if (distToSegmentSq < minOppDistToLaneSq) minOppDistToLaneSq = distToSegmentSq;

                float distToLane = MathF.Sqrt(distToSegmentSq);
                float distAlongLane = (closestOnLane - start).Length();
                float progressAlongPass = distAlongLane / passDist;

                // Only check opponents in the middle 90% of the pass corridor
                if (progressAlongPass > 0.05f && progressAlongPass < 0.95f)
                {
                    if (distToLane < 2.0f)
                    {
                        groundBlocked = true;
                        blockingDefender = opp;
                        blockingDistAlongLane = distAlongLane;
                    }
                    else
                    {
                        float tBall = distAlongLane / passSpeed;
                        float reachDist = MathF.Max(0f, distToLane - 0.70f);
                        float oppMaxSpeed = opp.Attributes.GetMaxSprintSpeed();
                        float oppAccel = opp.Attributes.GetMaxAcceleration();
                        float oppDecel = opp.Attributes.GetMaxDeceleration();
                        Vector2D oppToLane = (distToLane > 0.05f) ? (closestOnLane - opp.Position) / distToLane : opp.Facing;
                        float oppFacingDot = opp.Facing.Dot(oppToLane);
                        float oppVAlong = opp.Velocity.Dot(oppToLane);
                        float blindSpotDelay = (oppFacingDot < -0.15f && distToLane > 2.0f) ? 0.32f : (oppFacingDot < 0.45f ? 0.14f : 0f);
                        float tOpp = 0.14f + blindSpotDelay + PlayerAttributes.ComputeMorinArrivalTime(oppVAlong, oppMaxSpeed, oppAccel, oppDecel, reachDist);

                        if (tOpp <= tBall + 0.35f)
                        {
                            groundBlocked = true;
                            blockingDefender = opp;
                            blockingDistAlongLane = distAlongLane;
                        }
                    }
                }
            }

            float tbHeight = 0f;
            bool isLoftedChip = false;
            if (groundBlocked)
            {
                // Lofted Chip Pass (AC-5.3): Require elite Passing & Vision (>= 78) and clear space over intermediate blockers
                float distToDest = (blockingDefender != null) ? target.DistanceTo(blockingDefender.Position) : 0f;
                bool hasChipStats = (carrier.Attributes.Passing >= 78f && carrier.Attributes.Vision >= 78f);
                bool canLoftOver = passDist >= 16.0f && passDist <= 32.0f && hasChipStats && blockingDistAlongLane > 3.5f && distToDest > 4.5f;

                if (canLoftOver)
                {
                    laneClear = true;
                    isLoftedChip = true;
                    float chipFlightTime = passDist / MathF.Max(18.0f, passSpeed * 1.10f);
                    tbHeight = MathUtils.Clamp(0.5f * Ball.Gravity * chipFlightTime * 0.65f, 3.2f, 5.8f);
                }
                else
                {
                    laneClear = false;
                }
            }

            // 2. Lead Space Physics: Runner vs Closest Defender arrival time (accounting for defender Blind Spot reaction delay)
            float closestDefToTargetDist = 999f;
            Player? closestDef = null;
            for (int j = 0; j < oppCount; j++)
            {
                float d = opponents[j].Position.DistanceTo(target);
                if (d < closestDefToTargetDist)
                {
                    closestDefToTargetDist = d;
                    closestDef = opponents[j];
                }
            }

            // Runner's time to reach lead space (3-phase kinematic model)
            float runnerTimeToTarget = CalculateKinematicRunnerArrivalTime(teammate, target);

            // Closest defender's time to reach lead space (kinematic model with turn & reaction latency)
            float defTimeToTarget = (closestDef != null) ? CalculateKinematicDefenderArrivalTime(closestDef, target) : 99f;
            float arrivalAdvantage = defTimeToTarget - runnerTimeToTarget;

            // Require positive arrival advantage: through ball must favor the attacking runner (0.65s safety margin)
            if (arrivalAdvantage < 0.65f)
            {
                return; // Discard invalid through balls where defenders beat runner to the ball
            }

            float pitchControlProb = PitchControlEvaluator.CalculatePitchControl(target, myTeam, oppTeam);

            // 3. Expected Threat (xT) Progression & Forward Penetration
            float xtDelta = ExpectedThreatGrid.GetThreatDelta(start, target, attackDir);
            float forwardProgress = (target.X - start.X) * attackDir;
            float progressBonus = MathF.Max(0f, forwardProgress * 0.02f);
            float xtScoreFactor = MathF.Max(0.60f, 1.0f + (xtDelta * 2.5f) + progressBonus);

            // 4. Goal proximity bonus
            float receiverDistToGoal = target.DistanceTo(oppGoal);
            float goalProximityBonus = (receiverDistToGoal < 16.0f) ? 1.25f : (receiverDistToGoal < 26.0f ? 1.12f : 1.0f);

            // 5. Calculate Through-Ball Score (calibrated to compete fairly with passes to feet)
            float minOppDistToLane = MathF.Sqrt(minOppDistToLaneSq);
            float laneScore = MathF.Max(0f, MathF.Min(1f, minOppDistToLane / 3.0f));
            float arrivalScore = MathF.Max(0f, MathF.Min(1f, arrivalAdvantage / 1.2f));
            float openness = MathF.Max(0f, MathF.Min(1f, closestDefToTargetDist / 5.0f));
            float skillFactor = carrier.Attributes.Passing / 99f;

            float tbDistReliability = MathF.Exp(-MathF.Max(0f, passDist - 18.0f) * 0.045f);
            float totalScore = (arrivalScore * 0.30f + laneScore * 0.30f + openness * 0.20f + pitchControlProb * 0.20f) * skillFactor * xtScoreFactor * goalProximityBonus * 0.625f * tbDistReliability;
            if (isLoftedChip) totalScore *= 0.55f;

            // Line-breaking reward when genuinely breaking behind opponent defense
            float lineBreakBonus = 1.0f;
            if (carrier.Attributes.HasPlayStyle(PlayStyle.IncisivePass)) lineBreakBonus += 0.12f;
            if ((target.X * attackDir) > (oppDefLineX * attackDir)) lineBreakBonus += 0.15f;
            totalScore *= lineBreakBonus;

            // Penalize through-balls that do not make meaningful forward progress
            if (forwardProgress < 4.0f)
            {
                totalScore *= 0.10f;
            }

            // Through-balls require substantial expected threat delta to beat passes to feet (T-008 / 20-design.md)
            if (xtDelta < 0.15f)
            {
                totalScore *= 0.55f;
            }
            if (teammate.IsMinorInjured)
            {
                totalScore *= 0.68f; // Avoid forcing a knocked/limping teammate into high-speed through-ball races
            }

            // Formal Interception Risk Gate (IRG) (AC-5.1)
            int corridorOppCount = 0;
            for (int j = 0; j < oppCount; j++)
            {
                float distToSegmentSq = MathUtils.DistanceSquaredPointToSegment(opponents[j].Position, start, target, out Vector2D closestOnLane);
                float distToLane = MathF.Sqrt(distToSegmentSq);
                float distAlongLane = (closestOnLane - start).Length();
                float progress = distAlongLane / passDist;
                if (progress > 0.05f && progress < 0.95f && distToLane < 1.5f)
                {
                    corridorOppCount++;
                }
            }
            float laneOpponentDensity = (corridorOppCount == 0) ? 0.0f : ((corridorOppCount == 1) ? 0.45f : 0.90f);

            int boxDefCount = 0;
            for (int j = 0; j < oppCount; j++)
            {
                if (opponents[j].Position.DistanceTo(target) < 4.5f)
                {
                    boxDefCount++;
                }
            }
            float irg = CalculateInterceptionRiskGate(corridorOppCount, boxDefCount, arrivalAdvantage);

            if (irg > 0.60f)
            {
                return; // Strict rejection
            }
            if (irg > 0.35f)
            {
                totalScore *= MathF.Exp(-(irg - 0.35f) * 5.0f);
            }

            if (!laneClear)
            {
                return;
            }

            float risk = 1.0f - (laneScore * 0.4f + pitchControlProb * 0.3f + arrivalScore * 0.3f);
            outBuffer[optionCount++] = new PassOption(teammate, target, passSpeed, tbHeight, totalScore, laneClear, risk, xtDelta, pitchControlProb, isThroughBall: true);
        }

        /// <summary>
        /// Regular pass to feet evaluation (unchanged core logic).
        /// </summary>
        private static void EvaluatePassCandidate(Player carrier, Player teammate, Vector2D start, Vector2D target, float passDist,
            bool isThroughBall, bool isReceiverCurrentlyOffside, int attackDir, float oppDefLineX, Vector2D oppGoal,
            Team myTeam, Team oppTeam, System.Collections.Generic.List<Player> opponents, int oppCount,
            PassOption[] outBuffer, ref int optionCount)
        {
            if (optionCount >= outBuffer.Length) return;

            float passSpeed = MathF.Max(9.6f, MathF.Min(carrier.Attributes.GetMaxPassSpeed(), 8.4f + passDist * 0.56f + (carrier.Attributes.Passing / 99f) * 1.8f));

            // 1. Dynamic Interception Physics & Passing Corridor Clearance
            bool laneClear = true;
            float minOppDistToLaneSq = 999999f;

            for (int j = 0; j < oppCount; j++)
            {
                var opp = opponents[j];
                float distToSegmentSq = MathUtils.DistanceSquaredPointToSegment(opp.Position, start, target, out Vector2D closestOnLane);
                if (distToSegmentSq < minOppDistToLaneSq) minOppDistToLaneSq = distToSegmentSq;

                float distToLane = MathF.Sqrt(distToSegmentSq);
                float distAlongLane = (closestOnLane - start).Length();
                float progressAlongPass = distAlongLane / passDist;

                if (progressAlongPass > 0.04f && progressAlongPass < 0.95f)
                {
                    if (distToLane < 2.0f)
                    {
                        laneClear = false;
                    }
                    else
                    {
                        float effectiveLaneSpeed = MathF.Max(6.0f, passSpeed * MathF.Exp(-0.022f * distAlongLane));
                        float tBall = distAlongLane / effectiveLaneSpeed;
                        float reachDist = MathF.Max(0f, distToLane - 0.70f);
                        float oppMaxSpeed = opp.Attributes.GetMaxSprintSpeed();
                        float oppAccel = opp.Attributes.GetMaxAcceleration();
                        float oppDecel = opp.Attributes.GetMaxDeceleration();
                        Vector2D oppToLane = (distToLane > 0.05f) ? (closestOnLane - opp.Position) / distToLane : opp.Facing;
                        float oppFacingDot = opp.Facing.Dot(oppToLane);
                        float oppVAlong = opp.Velocity.Dot(oppToLane);
                        float blindSpotDelay = (oppFacingDot < -0.15f && distToLane > 2.2f) ? 0.30f : (oppFacingDot < 0.45f ? 0.12f : 0f);
                        float tOpp = 0.12f + blindSpotDelay + PlayerAttributes.ComputeMorinArrivalTime(oppVAlong, oppMaxSpeed, oppAccel, oppDecel, reachDist);

                        float safetyMargin = (passDist > 16.0f) ? 0.36f : 0.24f;
                        if (tOpp <= tBall + safetyMargin)
                        {
                            laneClear = false;
                        }
                    }
                }
            }

            // 2. Measure receiver openness & Spearman Pitch Control
            float closestMarkerDistSq = 999999f;
            Player? closestMarker = null;
            for (int j = 0; j < oppCount; j++)
            {
                float dSq = opponents[j].Position.DistanceSquaredTo(target);
                if (dSq < closestMarkerDistSq)
                {
                    closestMarkerDistSq = dSq;
                    closestMarker = opponents[j];
                }
            }
            float closestMarkerDist = MathF.Sqrt(closestMarkerDistSq);
            float minOppDistToLane = MathF.Sqrt(minOppDistToLaneSq);

            float pitchControlProb = PitchControlEvaluator.CalculatePitchControl(target, myTeam, oppTeam);

            // 3. Expected Threat (xT) Progression & Forward Penetration
            float xtDelta = ExpectedThreatGrid.GetThreatDelta(start, target, attackDir);
            float forwardProgress = (target.X - start.X) * attackDir;
            
            // Forward progression incentive: reward forward vertical passes into midfield and attack
            float progressBonus = MathF.Min(0.58f, MathF.Max(0f, forwardProgress * 0.042f));
            float xtScoreFactor = MathF.Max(0.70f, MathF.Min(1.90f, 1.0f + (xtDelta * 2.6f) + progressBonus));

            // Progressive passing preference: when lane is clear forward into open space, give positive intent bonus
            if (forwardProgress > 3.0f && laneClear && closestMarkerDist > 2.0f)
            {
                xtScoreFactor *= 1.25f;
            }

            // Distance reliability: penalize unrealistically long laser passes across crowded pitch (adjusted by team Directness & TacticalStyle)
            var tStyle = myTeam.Tactics.Style;
            float distPenaltyRate = tStyle switch
            {
                Futgol.Engine.Tactics.TacticalStyle.KickAndRush => 0.018f,
                Futgol.Engine.Tactics.TacticalStyle.DirectCounter => 0.024f,
                Futgol.Engine.Tactics.TacticalStyle.TikiTaka => 0.056f,
                _ => 0.038f
            };
            float distReliability = MathF.Exp(-MathF.Max(0f, passDist - 14.0f) * distPenaltyRate);
            if (teammate.IsMinorInjured && passDist > 14.0f)
            {
                distReliability *= 0.88f; // Prefer shorter feet options over long balls to a limping teammate
            }
            if (tStyle == Futgol.Engine.Tactics.TacticalStyle.TikiTaka && passDist >= 6.0f && passDist <= 18.0f)
            {
                distReliability *= 1.22f; // Tiki-Taka short triangle preference
            }
            else if ((tStyle == Futgol.Engine.Tactics.TacticalStyle.KickAndRush || tStyle == Futgol.Engine.Tactics.TacticalStyle.DirectCounter) && passDist >= 20.0f && (target.X - start.X) * attackDir > 12.0f)
            {
                distReliability *= 1.30f; // Direct vertical launch preference
            }

            // 4. Possession Retention & Lateral Circulation Value
            float receiverDistToGoal = target.DistanceTo(oppGoal);
            float carrierDistToGoal = start.DistanceTo(oppGoal);
            
            bool isLateralPass = MathF.Abs(forwardProgress) < 5.0f;
            bool isBackwardPass = forwardProgress < -1.0f;
            bool isInDefensiveHalf = (start.X * attackDir) < 0f;
            bool isInMiddleThird = MathF.Abs(start.X * attackDir) < 17.5f;

            if (tStyle == Futgol.Engine.Tactics.TacticalStyle.Catenaccio || tStyle == Futgol.Engine.Tactics.TacticalStyle.DirectCounter)
            {
                // Catenaccio & Counter Attack: favor vertical outlets into forwards/midfield without discarding safe open short resets
                if (forwardProgress > 8.0f) distReliability *= 1.45f;
                else if (forwardProgress < 3.0f) distReliability *= 0.68f;
            }
            else if (tStyle == Futgol.Engine.Tactics.TacticalStyle.KickAndRush)
            {
                // Kick & Rush: favor forward balls (> 10m forward progress) without blind low-percentage desperation
                if (forwardProgress > 10.0f) distReliability *= 1.50f;
                else if (forwardProgress < 3.0f) distReliability *= 0.72f;
            }
            else if (tStyle == Futgol.Engine.Tactics.TacticalStyle.TikiTaka)
            {
                // Tiki-Taka: crisp forward & progressive triangle combinations (avoid stagnant own-half sideways loops)
                if (passDist <= 22.0f && closestMarkerDist > 2.0f)
                {
                    distReliability *= (forwardProgress >= 2.0f) ? 1.38f : 1.05f;
                }
            }
            
            float carrierMarkerDist = 99f;
            for (int j = 0; j < oppCount; j++)
            {
                float d = opponents[j].Position.DistanceTo(start);
                if (d < carrierMarkerDist) carrierMarkerDist = d;
            }

            float retentionBonus = 1.0f;
            if (isLateralPass && closestMarkerDist > 3.5f && laneClear && carrierMarkerDist < 3.5f)
            {
                // Lateral escape switch under pressure
                retentionBonus = 1.15f;
            }
            else if (isLateralPass && closestMarkerDist > 3.5f && laneClear && (start.X * attackDir) > 5.0f)
            {
                // Unpressed lateral circulation in attacking half stays neutral so forward box entries beat passive recycling
                retentionBonus = 0.94f;
            }
            else if (isBackwardPass && carrierMarkerDist < 2.5f && closestMarkerDist > 4.5f)
            {
                // Safe backward reset boost under press (AC-5.2)
                retentionBonus = 1.25f;
            }
            else if (isLateralPass && closestMarkerDist > 2.5f)
            {
                // Lateral passes in own half stay neutral so progressive passes win when open
                retentionBonus = 0.85f;
            }
            else if (isBackwardPass && isInDefensiveHalf)
            {
                // In own half: backward pass is only desirable if under press or no forward option
                retentionBonus = (closestMarkerDist > 4.0f) ? 0.65f : 0.85f;
            }
            else if (isBackwardPass && isInMiddleThird)
            {
                // In midfield: safe reset to feet under open space is rewarded
                retentionBonus = (closestMarkerDist >= 3.0f && laneClear) ? 1.15f : 0.60f;
            }
            else if (isBackwardPass && !isInDefensiveHalf && !isInMiddleThird)
            {
                // In attacking third / penalty box, keep cutbacks & patient wing recycles alive while penalizing central striker retreats
                bool isWideRecycle = MathF.Abs(carrier.Position.Y) >= 10.5f && laneClear && closestMarkerDist >= 2.8f;
                retentionBonus = isWideRecycle ? 0.85f : ((carrier.Role == PlayerRole.ST) ? 0.15f : 0.35f);
            }
            if (carrierMarkerDist < 4.0f && laneClear && closestMarkerDist >= 2.8f && passDist <= 19.0f)
            {
                // Pressed carrier getaway outlet to an unmarked nearby supporter
                retentionBonus = MathF.Max(retentionBonus, 1.24f);
            }
            
            // Forward lookahead: only significant for genuinely dangerous final-third penetration
            float lookaheadThreat = 1.0f;
            if (receiverDistToGoal < 16.0f && forwardProgress > 4.0f)
                lookaheadThreat = 1.20f;
            else if (receiverDistToGoal < 28.0f && forwardProgress > 6.0f)
                lookaheadThreat = 1.08f;
            
            // Wide channel delivery bonus (crosses from byline)
            if (MathF.Abs(target.Y) > 16.0f && (target.X * attackDir) > 22.0f && forwardProgress > 3.0f)
            {
                lookaheadThreat += 0.10f;
            }

            // 5. Calculate Pass Score
            float opennessScore = MathF.Max(0f, MathF.Min(1f, closestMarkerDist / 5.5f));
            float laneScore = MathF.Max(0f, MathF.Min(1f, minOppDistToLane / 3.2f));
            float skillFactor = carrier.Attributes.Passing / 99f;

            float totalScore = (opennessScore * 0.25f + laneScore * 0.35f + pitchControlProb * 0.25f + 0.15f) * skillFactor * xtScoreFactor * lookaheadThreat * distReliability * retentionBonus;
            if (!isThroughBall && passDist <= 18.5f && laneClear && closestMarkerDist >= 2.2f)
            {
                totalScore *= 1.18f; // Favor high-percentage 6m-18.5m triangle buildup passes
            }
            if (passDist > 20.0f)
            {
                totalScore *= MathF.Exp(-(passDist - 20.0f) * 0.055f); // Downweight risky long passes vs quick triangles
            }

            // Pass choice rebalancing bonuses (T-008):
            if (!isThroughBall)
            {
                float bonus = 1.0f;
                // Unmarked pass to feet bonus: +30% (x1.30)
                if (closestMarkerDist >= 2.5f && laneClear)
                {
                    bonus = MathF.Max(bonus, 1.30f);
                }

                // Short combination triangle (6m-16m) with forward progress > 0: +25% (x1.25)
                if (passDist >= 6.0f && passDist <= 16.0f && forwardProgress > 0f)
                {
                    bonus = MathF.Max(bonus, 1.25f);
                }

                // Lateral circulation: under press or in attacking half when |forwardProgress| < 5.0f and marker >= 3.0f
                if (MathF.Abs(forwardProgress) < 5.0f && closestMarkerDist >= 3.0f && (carrierMarkerDist < 3.5f || (start.X * attackDir) > 5.0f))
                {
                    bonus = MathF.Max(bonus, 1.15f);
                }

                // Backward reset under press: forwardProgress < -1.0m and carrierMarkerDist < 2.5f and closestMarkerDist >= 4.5f: +25% (x1.25)
                if (forwardProgress < -1.0f && carrierMarkerDist < 2.5f && closestMarkerDist >= 4.5f)
                {
                    bonus = MathF.Max(bonus, 1.25f);
                }

                // Pressed getaway outlet boost (< 4.0m presser, clear lane, open receiver <= 19m): +24% (x1.24)
                if (carrierMarkerDist < 4.0f && laneClear && closestMarkerDist >= 2.8f && passDist <= 19.0f)
                {
                    bonus = MathF.Max(bonus, 1.24f);
                }

                totalScore *= bonus;
                totalScore = MathF.Min(totalScore, 0.90f);
            }

            // Final-third penetration into Zone-14 / central shooting pockets & box square combinations
            if (laneClear && (start.X * attackDir > 12.0f) && forwardProgress > 1.5f)
            {
                bool isBoxPocketTarget = receiverDistToGoal < 15.0f && MathF.Abs(target.Y) < 12.5f && closestMarkerDist >= 1.8f;
                totalScore *= isBoxPocketTarget ? 1.38f : ((MathF.Abs(target.Y) < 13.5f) ? 1.24f : 1.12f);
            }

            // Weak-side switch in attacking half when ball side is congested (opens opposite channel to drive closer)
            bool isWeakSideSwitch = laneClear && (start.X * attackDir > 0f) && (target.Y * carrier.Position.Y < 0f)
                && MathF.Abs(target.Y - carrier.Position.Y) >= 15.0f && closestMarkerDist >= 3.8f && forwardProgress >= -3.0f;
            if (isWeakSideSwitch && (carrierMarkerDist < 4.5f || receiverDistToGoal < carrierDistToGoal + 3.0f))
            {
                totalScore *= 1.24f;
            }

            // Attacking third: penalize aimless backpasses out of central shooting pockets, reward square cutbacks, box layoffs, pressed getaways & wide recycles
            if (forwardProgress < -0.5f && ((start.X * attackDir > 18.0f) || carrierDistToGoal < 28.0f))
            {
                bool isAttackingCutback = (MathF.Abs(carrier.Position.Y) > 7.0f && teammate.Position.DistanceTo(oppGoal) < 16.5f && MathF.Abs(teammate.Position.Y) < 11.5f && laneClear);
                bool isBoxSquareLayoff = receiverDistToGoal <= 15.0f && carrierDistToGoal <= 17.0f && laneClear && closestMarkerDist >= 1.8f;
                bool isPressedGetawayOutlet = carrierMarkerDist < 3.8f && laneClear && closestMarkerDist >= 2.8f && forwardProgress >= -14.0f;
                if (isAttackingCutback || isBoxSquareLayoff)
                {
                    totalScore *= 1.52f;
                }
                else if (isPressedGetawayOutlet)
                {
                    totalScore *= 0.92f;
                }
                else if (forwardProgress < -4.0f || carrierDistToGoal < 26.0f)
                {
                    bool isWideWingRecycle = MathF.Abs(carrier.Position.Y) >= 13.5f && start.X * attackDir >= 27.5f && laneClear && closestMarkerDist >= 2.5f;
                    bool allowPatientRecycle = (MathF.Abs(carrier.Position.Y) >= 10.5f || carrierMarkerDist < 3.6f)
                        && forwardProgress >= -16.0f
                        && closestMarkerDist >= 2.8f;
                    totalScore *= isWideWingRecycle ? 0.95f : (allowPatientRecycle ? 0.78f : 0.08f); // Allow patient wing recycle away from acute angle / dead ends
                }
                else
                {
                    totalScore *= (MathF.Abs(carrier.Position.Y) >= 10.5f ? 0.80f : 0.45f);
                }
            }

            // Prevent instant return pass (ping-pong) on quick backward/lateral passes
            if (teammate.Id == carrier.LastPasserId && carrier.CarrierHoldTime < 2.2f)
            {
                if (forwardProgress < 4.0f)
                {
                    totalScore *= (forwardProgress < 0.5f) ? 0.12f : 0.20f;
                }
            }

            // Progressive forward pass reward: encourage vertical penetration into midfield & attack
            if (laneClear && forwardProgress >= 3.5f)
            {
                float progBoost = MathF.Min(1.45f, 1.15f + forwardProgress * 0.03f);
                totalScore *= progBoost;
            }
            else if (isInDefensiveHalf && forwardProgress < 1.0f)
            {
                // Discourage infinite defensive-half back-and-forth recycling
                totalScore *= 0.72f;
            }

            if (closestMarker != null && closestMarkerDist <= 4.5f
                && carrier.Memory.TryGetEncounter(closestMarker.Id, out var passMem) && passMem != null
                && (passMem.CompletedPassesAround + passMem.InterceptionsAgainst) > 0)
            {
                totalScore *= (1.0f + passMem.GetPassSuccessBias() * 0.14f);
            }

            bool isAheadOfBallAndHalf = (teammate.Position.X * attackDir > 0.05f) && ((teammate.Position.X - start.X) * attackDir > 0.05f);
            if (isReceiverCurrentlyOffside || (isAheadOfBallAndHalf && (teammate.Position.X - oppDefLineX) * attackDir > -0.35f))
            {
                return;
            }

            bool isLongDirectBall = (tStyle == Futgol.Engine.Tactics.TacticalStyle.KickAndRush && passDist > 24.0f && forwardProgress > 14.0f && closestMarkerDist >= 2.5f && minOppDistToLane >= 1.5f);
            bool canLoftOver = passDist >= 26.0f && !laneClear
                && carrier.Attributes.LongPassing >= 80f
                && carrierMarkerDist >= 3.0f
                && closestMarkerDist >= 4.5f
                && minOppDistToLane >= 2.2f;

            if (!laneClear && !isLongDirectBall && !canLoftOver)
            {
                return; // Strictly reject blocked pass into defenders
            }

            float effectivePassSpeed = (canLoftOver || isLongDirectBall)
                ? MathF.Min(carrier.Attributes.GetMaxPassSpeed(), passSpeed + 3.5f)
                : passSpeed;
            float passHeight = (canLoftOver || isLongDirectBall)
                ? MathUtils.Clamp(0.5f * Ball.Gravity * (passDist / MathF.Max(20.0f, effectivePassSpeed * 0.92f)) * 0.65f, 3.6f, 7.8f)
                : 0f;
            passSpeed = effectivePassSpeed;
            if (canLoftOver)
            {
                laneClear = true;
                totalScore *= 0.78f; // Aerial switches carry flight-time interception risk vs ground passes
            }

            bool checkShortTightMark = passDist > 7.5f && closestMarkerDist < 2.9f;
            if (closestMarker != null && !canLoftOver && !isLongDirectBall && (checkShortTightMark || (passDist > 12.5f && closestMarkerDist < 4.8f)))
            {
                float estBallTime = passDist / MathF.Max(7.0f, passSpeed * MathF.Exp(-0.020f * passDist));
                float markerDistToTarget = MathF.Max(0f, closestMarkerDist - 0.65f);
                Vector2D markerDir = (closestMarkerDist > 0.05f) ? (target - closestMarker.Position) / closestMarkerDist : closestMarker.Facing;
                float markerTime = 0.20f + PlayerAttributes.ComputeMorinArrivalTime(
                    closestMarker.Velocity.Dot(markerDir),
                    closestMarker.Attributes.GetMaxSprintSpeed(),
                    closestMarker.Attributes.GetMaxAcceleration(),
                    closestMarker.Attributes.GetMaxDeceleration(),
                    markerDistToTarget);

                float recDist = teammate.Position.DistanceTo(target);
                Vector2D recDir = (recDist > 0.05f) ? (target - teammate.Position) / recDist : teammate.Facing;
                float recTime = PlayerAttributes.ComputeMorinArrivalTime(
                    teammate.Velocity.Dot(recDir),
                    teammate.Attributes.GetMaxSprintSpeed(),
                    teammate.Attributes.GetMaxAcceleration(),
                    teammate.Attributes.GetMaxDeceleration(),
                    MathF.Max(0f, recDist - 0.50f));

                if (markerTime < MathF.Max(estBallTime, recTime) + 0.12f)
                {
                    return; // Closing marker arrives at target before receiver/ball under Morin A-S acceleration
                }
            }

            if (closestMarkerDist < 2.1f || (closestMarkerDist < 2.8f && passDist > 12.0f))
            {
                totalScore *= 0.04f;
            }
            else if (closestMarkerDist < 3.4f && passDist > 15.0f)
            {
                totalScore *= 0.12f; // Discourage long passes into marked receivers
            }

            if (!canLoftOver && !isLongDirectBall)
            {
                float mateSpdSq = teammate.Velocity.LengthSquared();
                if (mateSpdSq > 14.44f) // > 3.8 m/s runner: avoid firing fixed-feet passes where human braking inertia shifts target
                {
                    Vector2D passUnit = (target - start) / passDist;
                    float align = teammate.Velocity.Normalized().Dot(passUnit);
                    if (align < 0.45f)
                    {
                        totalScore *= (mateSpdSq > 25.0f ? 0.08f : 0.16f);
                    }
                    else if (mateSpdSq > 30.25f) // > 5.5 m/s sprint: pass-to-feet overshoots/underruns unless converted to ThroughBall
                    {
                        totalScore *= 0.15f;
                    }
                    else if (mateSpdSq > 20.25f && passDist > 10.5f)
                    {
                        totalScore *= 0.28f; // Prefer calm build-up targets or ThroughBall into space
                    }
                }
                if (passDist > 22.5f)
                {
                    totalScore *= 0.45f;
                }
                else if (passDist > 18.5f)
                {
                    totalScore *= 0.72f;
                }
            }

            if (totalScore < 0.12f)
            {
                return; // Discard low-percentage pass options
            }

            float risk = 1.0f - (laneScore * 0.5f + pitchControlProb * 0.5f);
            outBuffer[optionCount++] = new PassOption(teammate, target, passSpeed, passHeight, totalScore, laneClear || isLongDirectBall, risk, xtDelta, pitchControlProb, isThroughBall: false);
        }

        public static float CalculateInterceptionRiskGate(int corridorOpponents, int boxDefenders, float arrivalAdvantage)
        {
            float laneOpponentDensity = (corridorOpponents == 0) ? 0.0f : ((corridorOpponents == 1) ? 0.45f : 0.90f);
            float targetBoxCongestion = MathF.Min(1.0f, boxDefenders * 0.35f);
            float arrivalAdvantageScore = System.Math.Clamp(0.5f + arrivalAdvantage * 0.5f, 0.0f, 1.0f);
            float irg = (laneOpponentDensity * 0.45f) + (targetBoxCongestion * 0.35f) + ((1.0f - arrivalAdvantageScore) * 0.20f);
            return System.Math.Clamp(irg, 0.0f, 1.0f);
        }
    }
}
