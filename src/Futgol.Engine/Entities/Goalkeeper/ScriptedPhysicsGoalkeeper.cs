namespace Futgol.Engine.Entities.Goalkeeper
{
    using System;
    using System.Runtime.CompilerServices;
    using Futgol.Engine.AI;
    using Futgol.Engine.Core;
    using Futgol.Engine.Math;
    using Futgol.Engine.Pitch;
    public class ScriptedPhysicsGoalkeeper : IGoalkeeperController
    {
        public static readonly ScriptedPhysicsGoalkeeper Instance = new();

        private const float PushOffDurationSeconds = 0.04f;
        private const float MaxTurfSlideSeconds = 0.24f;
        private const float TurfSlidePerTickDrag = 0.76f;
        private const float TurfSlideStopSpeed = 0.75f;
        private const float DiveCommitmentWindowSeconds = 1.08f;
        private const float BodyStepCatchRadius = 0.48f;
        private const int MaxTrajectorySimSteps = 160; // 3.20s at 50 Hz (covers long-range strikes cleanly)

        private enum DivePhase : byte
        {
            None = 0,
            PushOff = 1,
            Airborne = 2,
            TurfSlide = 3
        }

        private sealed class GkDiveState
        {
            public DivePhase Phase;
            public float PhaseTimer;
            public float PushOffDuration;
            public float AirborneDuration;
            public Vector2D DiveDir;
            public Vector2D InterceptPoint;
            public float LaunchSpeed;
            public Vector2D InitialVelocity;

            public float ThreatObservationTime;
            public float RequiredReactionDelay;
            public Vector2D TrackedBallVelDir;
            public float LastBallSpeed;
            public Vector2D LastBallPos;
            public Player? LastShotToucher;
            public bool HasActiveThreat;
        }

        public readonly struct ShotInterceptPrediction
        {
            public readonly bool IsDangerousOnTarget;
            public readonly Vector2D InterceptPoint;
            public readonly float InterceptTime;
            public readonly float InterceptHeight;
            public readonly float GoalLineY;
            public readonly float GoalLineHeight;

            public ShotInterceptPrediction(
                bool isDangerousOnTarget,
                Vector2D interceptPoint,
                float interceptTime,
                float interceptHeight,
                float goalLineY,
                float goalLineHeight)
            {
                IsDangerousOnTarget = isDangerousOnTarget;
                InterceptPoint = interceptPoint;
                InterceptTime = interceptTime;
                InterceptHeight = interceptHeight;
                GoalLineY = goalLineY;
                GoalLineHeight = goalLineHeight;
            }
        }

        private readonly ConditionalWeakTable<Player, GkDiveState> _diveStates = new();

        /// <summary>
        /// Pre-commits the goalkeeper on a penalty kick using anticipatory guesswork
        /// (because 11m ball flight (~365-500ms) is faster than visual reaction + dive (~700-900ms)).
        /// </summary>
        public void CommitPenaltyGuess(
            Player gk,
            Vector2D guessInterceptPoint,
            float launchSpeed,
            bool stayCenter,
            Player? penaltyTaker = null,
            Ball? ball = null)
        {
            if (gk == null) return;
            var state = _diveStates.GetOrCreateValue(gk);
            ResetAllState(state);

            if (stayCenter)
            {
                gk.EnterWallMode();
                state.HasActiveThreat = true;
                state.ThreatObservationTime = 0f;
                state.RequiredReactionDelay = 0.42f;
                state.LastShotToucher = penaltyTaker;
                if (ball != null)
                {
                    float bSpd = ball.Velocity.Length();
                    state.TrackedBallVelDir = bSpd > 1e-4f ? (ball.Velocity / bSpd) : Vector2D.UnitX;
                    state.LastBallSpeed = bSpd;
                    state.LastBallPos = ball.Position;
                }
                return;
            }

            Vector2D diveDelta = guessInterceptPoint - gk.Position;
            Vector2D diveDir = (diveDelta.LengthSquared() > 1e-6f) ? diveDelta.Normalized() : -gk.Facing;
            float clampedSpeed = MathUtils.Clamp(launchSpeed, 7.5f, ComputeMaxDiveSpeed(gk));
            float intensity = MathUtils.Clamp((clampedSpeed - 5.5f) / 6.0f, 0.25f, 1.0f);
            float jumpAirBonus = (gk.Attributes.Jumping / 99f) * 0.06f;
            float airborneDuration = MathUtils.Clamp(0.22f + intensity * 0.16f + jumpAirBonus, 0.24f, 0.42f);

            state.Phase = DivePhase.PushOff;
            state.PhaseTimer = 0f;
            state.PushOffDuration = PushOffDurationSeconds;
            state.AirborneDuration = airborneDuration;
            state.DiveDir = diveDir;
            state.InterceptPoint = guessInterceptPoint;
            state.LaunchSpeed = clampedSpeed;
            state.InitialVelocity = Vector2D.Zero;

            gk.TriggerDive(guessInterceptPoint, clampedSpeed);
            gk.Facing = diveDir;
            gk.DesiredFacing = diveDir;
            gk.TargetPosition = guessInterceptPoint;
        }

        public Vector2D DecidePosition(Player gk, Team team, Team oppTeam, Ball ball, Random rng, PlayerMind mind)
        {
            return TacticalMindEngine.EvaluateTacticalMind(gk, team, oppTeam, ball, rng, mind);
        }

        public Vector2D CalculateSteeringForce(Player gk, Team team, Team oppTeam, Ball ball, PlayerMind mind, bool isShotInFlight)
        {
            if (gk == null) return Vector2D.Zero;

            var state = _diveStates.GetOrCreateValue(gk);
            const float dt = MatchEngine.FixedPhysicsTimestep;

            // Clean catch or ball in possession: immediately clear any dive state
            if (gk.GkHoldingInHands || gk.HasBall)
            {
                ResetAllState(state);
                if (gk.GkStance == GoalkeeperStance.Diving)
                {
                    gk.GkStance = GoalkeeperStance.Mobile;
                }
                return CalculateNormalPositioningSteering(gk, mind);
            }

            // Grounded post-dive recovery: velocity remains locked at zero until ProneRecoveryTimer expires
            if (gk.GkStance == GoalkeeperStance.Prone || gk.ProneRecoveryTimer > 0f)
            {
                ResetAllState(state);
                return Vector2D.Zero;
            }

            // If stance was externally reset (e.g., match restart / Player.Reset), clear stale dive phase
            if (state.Phase != DivePhase.None && gk.GkStance != GoalkeeperStance.Diving)
            {
                state.Phase = DivePhase.None;
                state.PhaseTimer = 0f;
            }

            int ownGoalSide = (team != null && team.AttackDirection != 0)
                ? -team.AttackDirection
                : ((gk.TeamId == 0) ? -1 : 1);

            // Ballistic commitment: once airborne/pushing off, GK cannot reverse direction mid-dive
            if (state.Phase != DivePhase.None)
            {
                AdvanceCommittedDive(gk, state, ball, ownGoalSide, isShotInFlight, dt);
                return Vector2D.Zero;
            }

            float remainingReaction = state.HasActiveThreat
                ? MathF.Max(0f, state.RequiredReactionDelay - state.ThreatObservationTime)
                : 0.16f;

            ShotInterceptPrediction prediction = AnalyzeIncomingShot(
                gk,
                ball,
                ownGoalSide,
                isShotInFlight,
                remainingReaction);

            if (!prediction.IsDangerousOnTarget)
            {
                ResetThreatState(state);
                return CalculateNormalPositioningSteering(gk, mind);
            }

            float ballSpeed = ball.Velocity.Length();
            Vector2D ballVelDir = ballSpeed > 1e-4f ? (ball.Velocity / ballSpeed) : Vector2D.UnitX;

            bool isNewOrDeflectedThreat = !state.HasActiveThreat
                || !ReferenceEquals(ball.LastToucher, state.LastShotToucher)
                || state.TrackedBallVelDir.Dot(ballVelDir) < 0.90f
                || ballSpeed > state.LastBallSpeed + 3.0f
                || ball.Position.DistanceSquaredTo(state.LastBallPos) > 4.0f;

            if (isNewOrDeflectedThreat)
            {
                state.HasActiveThreat = true;
                state.ThreatObservationTime = 0f;
                state.LastShotToucher = ball.LastToucher;
                state.RequiredReactionDelay = ComputeBiologicalReactionDelay(gk, ball);
            }

            state.TrackedBallVelDir = ballVelDir;
            state.LastBallSpeed = ballSpeed;
            state.LastBallPos = ball.Position;
            state.ThreatObservationTime += dt;

            // 1. Biological reaction delay: GK visually tracks and plants feet before reacting
            if (state.ThreatObservationTime < state.RequiredReactionDelay)
            {
                Vector2D toBall = (ball.Position - gk.Position).Normalized();
                if (toBall.LengthSquared() > 0.001f)
                {
                    gk.DesiredFacing = toBall;
                }

                return Vector2D.Zero;
            }

            // 2. Reaction complete: evaluate whether footwork step, patience shuffle, or full dive is warranted
            float distToIntercept = gk.Position.DistanceTo(prediction.InterceptPoint);
            float maxJumpReach = MatchEngine.CalculateGoalkeeperMaxJumpReach(gk);

            // Shot is directed straight at GK's torso/arms: use crisp footwork rather than flopping sideways
            if (distToIntercept <= BodyStepCatchRadius && prediction.InterceptHeight <= maxJumpReach)
            {
                Vector2D toBall = (ball.Position - gk.Position).Normalized();
                if (toBall.LengthSquared() > 0.001f)
                {
                    gk.DesiredFacing = toBall;
                }
                gk.TargetPosition = prediction.InterceptPoint;
                return Steering.Arrive(gk, prediction.InterceptPoint, gk.Attributes.GetMaxSprintSpeed(), slowingRadius: 0.45f);
            }

            // Distant or slower shot still outside the dive flight window: track laterally onto shot line on feet first
            if (prediction.InterceptTime > DiveCommitmentWindowSeconds)
            {
                Vector2D toBall = (ball.Position - gk.Position).Normalized();
                if (toBall.LengthSquared() > 0.001f)
                {
                    gk.DesiredFacing = toBall;
                }
                Vector2D ownGoal = (ownGoalSide < 0) ? PitchDimensions.HomeGoalCenter : PitchDimensions.AwayGoalCenter;
                float preferredDepth = MathUtils.Clamp((ownGoal.X - gk.Position.X) * ownGoalSide, 1.0f, 3.0f);
                float lineY = MathUtils.Clamp(prediction.InterceptPoint.Y, -PitchDimensions.GoalHalfWidth + 0.35f, PitchDimensions.GoalHalfWidth - 0.35f);
                Vector2D lineSetTarget = new Vector2D(ownGoal.X - ownGoalSide * preferredDepth, lineY);
                gk.TargetPosition = lineSetTarget;
                return Steering.Seek(gk, lineSetTarget, gk.Attributes.GetMaxSprintSpeed()) * 3.2f;
            }

            // Point-blank shot already passing out of reach on the current tick: caught flat-footed
            if (prediction.InterceptTime <= 0.02f && distToIntercept > 1.0f)
            {
                return Vector2D.Zero;
            }

            // 3. Commit to weighty ballistic dive along the true 2D shot-intercept vector
            Vector2D diveDelta = prediction.InterceptPoint - gk.Position;
            Vector2D diveDir = (diveDelta.LengthSquared() > 1e-6f) ? diveDelta.Normalized() : gk.Facing;
            if (diveDir.LengthSquared() < 1e-6f)
            {
                diveDir = new Vector2D(-ownGoalSide, 0f);
            }

            float maxDiveSpeed = ComputeMaxDiveSpeed(gk);
            float diveEffort = MathUtils.Clamp(0.68f + (distToIntercept / 3.2f) * 0.32f, 0.68f, 1.0f);
            float launchSpeed = MathUtils.Clamp(maxDiveSpeed * diveEffort, 6.0f, maxDiveSpeed);

            // Weight/inertia penalty when pushing off against existing opposite momentum
            float velAlongDive = gk.Velocity.Dot(diveDir);
            if (velAlongDive < -0.75f)
            {
                float opposingSpeed = -velAlongDive;
                float wrongFootFactor = MathUtils.Clamp(1.0f - (opposingSpeed / 10.0f) * 0.25f, 0.78f, 1.0f);
                launchSpeed *= wrongFootFactor;
            }

            float intensity = MathUtils.Clamp((launchSpeed - 5.5f) / 6.0f, 0.20f, 1.0f);
            float jumpAirBonus = (gk.Attributes.Jumping / 99f) * 0.06f;
            float airborneDuration = MathUtils.Clamp(0.20f + intensity * 0.16f + jumpAirBonus, 0.22f, 0.42f);

            state.Phase = DivePhase.PushOff;
            state.PhaseTimer = 0f;
            state.PushOffDuration = PushOffDurationSeconds;
            state.AirborneDuration = airborneDuration;
            state.DiveDir = diveDir;
            state.InterceptPoint = prediction.InterceptPoint;
            state.LaunchSpeed = launchSpeed;
            state.InitialVelocity = gk.Velocity;

            gk.TriggerDive(prediction.InterceptPoint, launchSpeed);
            gk.Facing = diveDir;
            gk.DesiredFacing = diveDir;
            gk.TargetPosition = prediction.InterceptPoint;

            AdvanceCommittedDive(gk, state, ball, ownGoalSide, isShotInFlight, dt);
            return Vector2D.Zero;
        }

        public static float ComputeMaxDiveSpeed(Player gk)
        {
            float divingNorm = MathUtils.Clamp(gk.Attributes.GkDiving / 99f, 0f, 1f);
            float jumpNorm = MathUtils.Clamp(gk.Attributes.Jumping / 99f, 0f, 1f);
            float heightNorm = MathUtils.Clamp((gk.HeightCm - 170f) / 30f, 0f, 1f);
            float speed = 7.2f + divingNorm * 3.0f + jumpNorm * 0.8f + heightNorm * 0.4f;
            float engineCap = 8.0f + divingNorm * 4.0f;
            return MathF.Min(speed, engineCap);
        }

        public static float ComputeBiologicalReactionDelay(Player gk, Ball ball)
        {
            float reflexScore = (gk.Attributes.GkReflexes * 0.65f)
                + (gk.Attributes.Reactions * 0.20f)
                + (gk.Attributes.Anticipation * 0.15f);
            float baseLatency = MathUtils.Clamp(0.20f - (reflexScore / 99f) * 0.115f, 0.08f, 0.20f);

            float ballSpeed = ball.Velocity.Length();
            float distToBall = gk.Position.DistanceTo(ball.Position);

            // Distant or slower shots allow brief trajectory reading before committing; blistering shots trigger faster urgency
            float distanceMod = MathUtils.Clamp((distToBall - 24.0f) / 16.0f, 0f, 1f) * 0.03f;
            float speedMod = MathUtils.Clamp((22.0f - ballSpeed) / 14.0f, -0.01f, 0.03f);

            // Visual orientation penalty if keeper is not squared up to the shooter/ball
            Vector2D toBall = (ball.Position - gk.Position).Normalized();
            float facingDot = (gk.Facing.LengthSquared() > 0.01f && toBall.LengthSquared() > 0.01f)
                ? gk.Facing.Normalized().Dot(toBall)
                : 1.0f;
            float facingPenalty = (facingDot < 0.65f) ? ((0.65f - facingDot) / 1.65f) * 0.05f : 0f;

            // Set stance readiness bonus vs lateral sprint weight-transfer delay
            float stanceMod = 0f;
            if (gk.GkStance == GoalkeeperStance.WallMode)
            {
                stanceMod = -0.01f;
            }
            else if (gk.Velocity.Length() > 3.0f)
            {
                stanceMod = 0.02f;
            }

            float rawLatency = baseLatency + distanceMod + speedMod + facingPenalty + stanceMod;
            return MathUtils.Clamp(0.104f + (rawLatency - 0.104f) * 0.50f, 0.102f, 0.185f);
        }

        public static ShotInterceptPrediction AnalyzeIncomingShot(
            Player gk,
            Ball ball,
            int ownGoalSide,
            bool isShotInFlight,
            float remainingReaction = 0f)
        {
            if (ball.Owner != null)
            {
                return default;
            }

            float ballSpeed = ball.Velocity.Length();
            float vxTowardsGoal = ball.Velocity.X * ownGoalSide;
            if (vxTowardsGoal <= 1.2f || ballSpeed < 2.2f)
            {
                return default;
            }

            // Without explicit shot-in-flight flag, ignore own-team backpasses (slow enemy balls still simulate goal-mouth danger)
            if (!isShotInFlight && ball.LastTouchTeamId == gk.TeamId)
            {
                return default;
            }

            Vector2D ownGoal = (ownGoalSide < 0) ? PitchDimensions.HomeGoalCenter : PitchDimensions.AwayGoalCenter;
            float goalLineX = ownGoal.X;
            float distToGoalX = (goalLineX - ball.Position.X) * ownGoalSide;
            if (distToGoalX <= 0.15f || distToGoalX > 58.0f)
            {
                return default;
            }

            const float dtSim = MatchEngine.FixedPhysicsTimestep;
            Vector2D simPos = ball.Position;
            Vector2D simVel = ball.Velocity;
            float simH = ball.Height;
            float simVz = ball.VerticalVelocity;
            Vector3D simSpin = ball.Spin3D;
            float simFlightTime = ball.FlightTime;
            float simShotTime = ball.ShotFlightTime;
            bool simKnuckle = false;

            float maxJumpReach = MatchEngine.CalculateGoalkeeperMaxJumpReach(gk);
            float maxDiveSpeed = ComputeMaxDiveSpeed(gk);
            float gkDepthFromGoalLine = MathF.Max(0f, (goalLineX - gk.Position.X) * ownGoalSide);
            float maxInterceptDepthFromGoal = gkDepthFromGoalLine + 2.0f;

            bool hasReachable = false;
            float bestReachableDist = float.MaxValue;
            Vector2D bestReachablePos = Vector2D.Zero;
            float bestReachableTime = 0f;
            float bestReachableHeight = 0f;

            bool hasBestEffort = false;
            float minMissGap = float.MaxValue;
            Vector2D bestEffortPos = Vector2D.Zero;
            float bestEffortTime = 0f;
            float bestEffortHeight = 0f;

            bool reachedGoalLine = false;
            float yAtGoal = 0f;
            float hAtGoal = 0f;
            float tAtGoal = 0f;

            for (int step = 1; step <= MaxTrajectorySimSteps; step++)
            {
                Vector2D prevPos = simPos;
                float prevH = simH;

                if (isShotInFlight)
                {
                    simShotTime += dtSim;
                }

                // Shared ballistics integrator without chaotic knuckleball flutter so knuckleballs still deceive GKs
                Ball.StepPhysics(
                    ref simPos,
                    ref simVel,
                    ref simH,
                    ref simVz,
                    ref simSpin,
                    ref simFlightTime,
                    ref simKnuckle,
                    shotFlightTime: simShotTime,
                    applyKnuckleFlutter: false,
                    isFullMatchStrike: false,
                    dt: dtSim);

                float signedAfter = (simPos.X - goalLineX) * ownGoalSide;
                if (signedAfter >= 0f)
                {
                    float dx = simPos.X - prevPos.X;
                    float alpha = MathF.Abs(dx) > 1e-5f
                        ? MathUtils.Clamp((goalLineX - prevPos.X) / dx, 0f, 1f)
                        : 1f;
                    yAtGoal = prevPos.Y + (simPos.Y - prevPos.Y) * alpha;
                    hAtGoal = prevH + (simH - prevH) * alpha;
                    tAtGoal = (step - 1 + alpha) * dtSim;
                    reachedGoalLine = true;
                    break;
                }

                if (MathF.Abs(simPos.Y) > PitchDimensions.HalfWidth + 1.0f || simVel.LengthSquared() < 0.25f)
                {
                    break;
                }

                float t = step * dtSim;
                float depthFromGoal = (goalLineX - simPos.X) * ownGoalSide;

                if (depthFromGoal >= 0.20f && depthFromGoal <= maxInterceptDepthFromGoal && simH <= maxJumpReach + 0.45f)
                {
                    float dist = gk.Position.DistanceTo(simPos);
                    float availDiveTime = MathF.Max(0f, t - remainingReaction - 0.03f);
                    float travelReach = availDiveTime * maxDiveSpeed * 1.04f + Ball.PhysicalContactRadius * 0.85f;
                    float missGap = dist - travelReach;
                    float targetDepth = MathF.Min(gkDepthFromGoalLine, 2.8f);
                    float reachScore = dist + (distToGoalX > 22.0f ? MathF.Abs(depthFromGoal - targetDepth) * 0.65f : 0f);

                    if (missGap <= 0f)
                    {
                        if (reachScore < bestReachableDist)
                        {
                            hasReachable = true;
                            bestReachableDist = reachScore;
                            bestReachablePos = simPos;
                            bestReachableTime = t;
                            bestReachableHeight = simH;
                        }
                    }
                    else if (missGap < minMissGap)
                    {
                        hasBestEffort = true;
                        minMissGap = missGap;
                        bestEffortPos = simPos;
                        bestEffortTime = t;
                        bestEffortHeight = simH;
                    }
                }
            }

            if (!reachedGoalLine)
            {
                return default;
            }

            float threatMarginY = 0.75f + ((100f - gk.Attributes.GkPositioning) / 100f) * 0.45f;
            float threatMarginH = 0.75f;
            bool isDangerous = MathF.Abs(yAtGoal) <= (PitchDimensions.GoalHalfWidth + threatMarginY)
                && hAtGoal <= (PitchDimensions.GoalHeight + threatMarginH);

            // Slow (< 11 m/s) non-shots only trigger reaction when heading cleanly on-target toward goal mouth
            if (!isShotInFlight && ballSpeed < 11.0f && MathF.Abs(yAtGoal) > PitchDimensions.GoalHalfWidth + 0.45f)
            {
                return default;
            }

            if (!isDangerous)
            {
                return default;
            }

            Vector2D chosenPoint;
            float chosenTime;
            float chosenHeight;

            if (hasReachable)
            {
                chosenPoint = bestReachablePos;
                chosenTime = bestReachableTime;
                chosenHeight = bestReachableHeight;
            }
            else if (hasBestEffort)
            {
                chosenPoint = bestEffortPos;
                chosenTime = bestEffortTime;
                chosenHeight = bestEffortHeight;
            }
            else
            {
                float safeX = goalLineX - ownGoalSide * 0.25f;
                float clampedY = MathUtils.Clamp(yAtGoal, -PitchDimensions.GoalHalfWidth - 0.6f, PitchDimensions.GoalHalfWidth + 0.6f);
                chosenPoint = new Vector2D(safeX, clampedY);
                chosenTime = MathF.Max(dtSim, tAtGoal);
                chosenHeight = hAtGoal;
            }

            return new ShotInterceptPrediction(
                isDangerousOnTarget: true,
                interceptPoint: chosenPoint,
                interceptTime: chosenTime,
                interceptHeight: chosenHeight,
                goalLineY: yAtGoal,
                goalLineHeight: hAtGoal);
        }

        private static void AdvanceCommittedDive(Player gk, GkDiveState state, Ball ball, int ownGoalSide, bool isShotInFlight, float dt)
        {
            gk.Facing = state.DiveDir;
            gk.DesiredFacing = state.DiveDir;
            gk.TargetPosition = state.InterceptPoint;

            switch (state.Phase)
            {
                case DivePhase.PushOff:
                    state.PhaseTimer += dt;
                    float progress = MathUtils.Clamp(state.PhaseTimer / MathF.Max(dt, state.PushOffDuration), 0f, 1f);
                    float easeOut = 1f - (1f - progress) * (1f - progress);
                    Vector2D plantedDrift = state.InitialVelocity * (1f - easeOut) * 0.45f;
                    gk.Velocity = plantedDrift + state.DiveDir * (state.LaunchSpeed * easeOut);

                    if (state.PhaseTimer >= state.PushOffDuration - 1e-4f)
                    {
                        state.Phase = DivePhase.Airborne;
                        state.PhaseTimer = 0f;
                        gk.Velocity = state.DiveDir * state.LaunchSpeed;
                    }
                    break;

                case DivePhase.Airborne:
                    state.PhaseTimer += dt;
                    if (state.PhaseTimer >= state.AirborneDuration ||
                        (state.PhaseTimer >= 0.08f && (state.InterceptPoint - gk.Position).Dot(state.DiveDir) <= 0.45f))
                    {
                        state.Phase = DivePhase.TurfSlide;
                        state.PhaseTimer = 0f;
                    }
                    break;

                case DivePhase.TurfSlide:
                    state.PhaseTimer += dt;
                    float slideDragBase = ((state.InterceptPoint - gk.Position).Dot(state.DiveDir) <= 0.30f)
                        ? 0.48f
                        : TurfSlidePerTickDrag;
                    float turfDrag = MathF.Pow(slideDragBase, dt / 0.02f);
                    gk.Velocity *= turfDrag;

                    float ballToGkX = (gk.Position.X - ball.Position.X) * ownGoalSide;
                    bool shotStillApproaching = isShotInFlight
                        && ball.Owner == null
                        && ballToGkX > 0.0f
                        && (ball.Velocity.X * ownGoalSide > 2.0f)
                        && gk.Position.DistanceTo(state.InterceptPoint) <= 1.25f
                        && state.PhaseTimer < 0.85f;

                    if (gk.Velocity.Length() <= TurfSlideStopSpeed || state.PhaseTimer >= MaxTurfSlideSeconds)
                    {
                        if (shotStillApproaching)
                        {
                            // Hold planted shot-line stance along committed DiveDir until long shot arrives
                            gk.GkStance = GoalkeeperStance.Diving;
                            gk.Velocity = state.DiveDir * 0.12f;
                        }
                        else
                        {
                            gk.EnterProneRecovery();
                            ResetAllState(state);
                        }
                    }
                    break;
            }
        }

        private static Vector2D CalculateNormalPositioningSteering(Player gk, PlayerMind? mind)
        {
            Vector2D desiredPos = mind?.DesiredPosition ?? gk.HomePosition;
            bool isRushingOrSweeping = mind != null && mind.HasIntent(TacticalIntentFlags.GkRushOrSweep);

            float desiredSpeed = isRushingOrSweeping
                ? gk.Attributes.GetMaxSprintSpeed() * 1.15f
                : gk.Attributes.GetMaxSprintSpeed() * 0.90f;

            return isRushingOrSweeping
                ? Steering.Seek(gk, desiredPos, desiredSpeed)
                : Steering.Arrive(gk, desiredPos, desiredSpeed, slowingRadius: 0.8f);
        }

        private static void ResetThreatState(GkDiveState state)
        {
            state.HasActiveThreat = false;
            state.ThreatObservationTime = 0f;
            state.RequiredReactionDelay = 0f;
            state.LastShotToucher = null;
            state.TrackedBallVelDir = Vector2D.Zero;
            state.LastBallSpeed = 0f;
        }

        private static void ResetAllState(GkDiveState state)
        {
            state.Phase = DivePhase.None;
            state.PhaseTimer = 0f;
            state.PushOffDuration = 0f;
            state.AirborneDuration = 0f;
            state.DiveDir = Vector2D.Zero;
            state.InterceptPoint = Vector2D.Zero;
            state.LaunchSpeed = 0f;
            state.InitialVelocity = Vector2D.Zero;
            ResetThreatState(state);
        }
    }
}
