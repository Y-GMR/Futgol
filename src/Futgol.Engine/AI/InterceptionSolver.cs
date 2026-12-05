namespace Futgol.Engine.AI
{
    using System;
    using Futgol.Engine.Entities;
    using Futgol.Engine.Math;
    using Futgol.Engine.Pitch;
    public static class InterceptionSolver
    {
        public const float PhysicsStepDt = 0.02f;
        private const float MaxInterceptableHeight = 2.0f;
        private const int MaxCachedSteps = 275; // 5.5s at 50 Hz (covers long lofted kicks cleanly)

        private struct CachedBallStep
        {
            public Vector2D Pos;
            public Vector2D Vel;
            public float Height;
            public float VertVel;
            public Vector3D Spin3D;
            public float FlightTime;
            public bool InsidePitch;
            public bool IsAtRest;
        }

        private sealed class TrajectoryCache
        {
            public readonly CachedBallStep[] Steps = new CachedBallStep[MaxCachedSteps + 1];
            public float BallPosX;
            public float BallPosY;
            public float BallVelX;
            public float BallVelY;
            public float BallHeight;
            public float BallVertVel;
            public float SpinX;
            public float SpinY;
            public float SpinZ;
            public float BallFlightTime;
            public bool Initialized;
            public int ComputedSteps;
            public int BreakStep;
            public int RestStep;
            public bool WasInsidePitch;

            public bool Matches(Ball ball)
            {
                return Initialized
                    && BallPosX == ball.Position.X
                    && BallPosY == ball.Position.Y
                    && BallVelX == ball.Velocity.X
                    && BallVelY == ball.Velocity.Y
                    && BallHeight == ball.Height
                    && BallVertVel == ball.VerticalVelocity
                    && SpinX == ball.Spin3D.X
                    && SpinY == ball.Spin3D.Y
                    && SpinZ == ball.Spin3D.Z
                    && BallFlightTime == ball.FlightTime;
            }

            public void Reset(Ball ball)
            {
                Initialized = true;
                BallPosX = ball.Position.X;
                BallPosY = ball.Position.Y;
                BallVelX = ball.Velocity.X;
                BallVelY = ball.Velocity.Y;
                BallHeight = ball.Height;
                BallVertVel = ball.VerticalVelocity;
                SpinX = ball.Spin3D.X;
                SpinY = ball.Spin3D.Y;
                SpinZ = ball.Spin3D.Z;
                BallFlightTime = ball.FlightTime;

                Steps[0] = new CachedBallStep
                {
                    Pos = ball.Position,
                    Vel = ball.Velocity,
                    Height = ball.Height,
                    VertVel = ball.VerticalVelocity,
                    Spin3D = ball.Spin3D,
                    FlightTime = ball.FlightTime,
                    InsidePitch = PitchDimensions.IsInsidePitch(ball.Position, 1.0f),
                    IsAtRest = ball.Velocity == Vector2D.Zero && ball.Height <= 0f && ball.VerticalVelocity == 0f
                };
                ComputedSteps = 0;
                BreakStep = 0;
                RestStep = 0;
                WasInsidePitch = PitchDimensions.IsInsidePitch(ball.Position, 0.5f);
            }

            public void EnsureStep(int targetStep)
            {
                int limit = System.Math.Min(targetStep, MaxCachedSteps);
                while (ComputedSteps < limit && BreakStep == 0 && RestStep == 0)
                {
                    int nextStep = ComputedSteps + 1;
                    CachedBallStep prev = Steps[ComputedSteps];

                    Vector2D pos = prev.Pos;
                    Vector2D vel = prev.Vel;
                    float height = prev.Height;
                    float vertVel = prev.VertVel;
                    Vector3D spin3D = prev.Spin3D;
                    float flightTime = prev.FlightTime;

                    StepBallPhysics(ref pos, ref vel, ref height, ref vertVel, ref spin3D, ref flightTime, PhysicsStepDt);

                    bool insidePitch = PitchDimensions.IsInsidePitch(pos, 1.0f);
                    if (!insidePitch)
                    {
                        bool movingOutward = MathF.Abs(pos.X) > MathF.Abs(prev.Pos.X) || MathF.Abs(pos.Y) > MathF.Abs(prev.Pos.Y);
                        if (WasInsidePitch || movingOutward)
                        {
                            BreakStep = nextStep;
                            Steps[nextStep] = new CachedBallStep
                            {
                                Pos = pos,
                                Vel = vel,
                                Height = height,
                                VertVel = vertVel,
                                Spin3D = spin3D,
                                FlightTime = flightTime,
                                InsidePitch = false,
                                IsAtRest = false
                            };
                            ComputedSteps = nextStep;
                            break;
                        }
                    }
                    else
                    {
                        WasInsidePitch = true;
                    }

                    bool isAtRest = vel == Vector2D.Zero && height <= 0f && vertVel == 0f;
                    if (isAtRest)
                    {
                        RestStep = nextStep;
                    }

                    Steps[nextStep] = new CachedBallStep
                    {
                        Pos = pos,
                        Vel = vel,
                        Height = height,
                        VertVel = vertVel,
                        Spin3D = spin3D,
                        FlightTime = flightTime,
                        InsidePitch = insidePitch,
                        IsAtRest = isAtRest
                    };
                    ComputedSteps = nextStep;
                }
            }
        }

        [ThreadStatic]
        private static TrajectoryCache? t_cache;

        private static TrajectoryCache GetOrPrepareCache(Ball ball)
        {
            var cache = t_cache ??= new TrajectoryCache();
            if (!cache.Matches(ball))
            {
                cache.Reset(ball);
            }
            return cache;
        }

        /// <summary>
        /// Advances a simulated ball state by one step using the exact aerodynamics, drag crisis,
        /// Magnus curl/lift, ground friction, and bounce restitution model from <see cref="Ball.Update"/>.
        /// </summary>
        public static void StepBallPhysics(
            ref Vector2D pos,
            ref Vector2D vel,
            ref float height,
            ref float vertVel,
            ref Vector3D spin3D,
            float dt = PhysicsStepDt)
        {
            float unusedFlightTime = 0f;
            StepBallPhysics(ref pos, ref vel, ref height, ref vertVel, ref spin3D, ref unusedFlightTime, dt);
        }

        public static void StepBallPhysics(
            ref Vector2D pos,
            ref Vector2D vel,
            ref float height,
            ref float vertVel,
            ref Vector3D spin3D,
            ref float flightTime,
            float dt = PhysicsStepDt)
        {
            bool unusedKnuckle = false;
            Ball.StepPhysics(
                ref pos,
                ref vel,
                ref height,
                ref vertVel,
                ref spin3D,
                ref flightTime,
                ref unusedKnuckle,
                shotFlightTime: 0f,
                applyKnuckleFlutter: false,
                isFullMatchStrike: false,
                dt: dt);
        }

        /// <summary>
        /// Predicts the ball state after <paramref name="timeSeconds"/> using 50 Hz physics integration.
        /// </summary>
        public static void PredictBallState(
            Ball ball,
            float timeSeconds,
            out Vector2D position,
            out Vector2D velocity,
            out float height,
            out float verticalVelocity)
        {
            position = ball.Position;
            velocity = ball.Velocity;
            height = ball.Height;
            verticalVelocity = ball.VerticalVelocity;
            Vector3D spin3D = ball.Spin3D;
            float flightTime = ball.FlightTime;

            if (timeSeconds <= 0f)
            {
                return;
            }

            int fullSteps = (int)(timeSeconds / PhysicsStepDt);
            for (int i = 0; i < fullSteps; i++)
            {
                StepBallPhysics(ref position, ref velocity, ref height, ref verticalVelocity, ref spin3D, ref flightTime, PhysicsStepDt);
            }

            float remainder = timeSeconds - (fullSteps * PhysicsStepDt);
            if (remainder > 1e-4f)
            {
                StepBallPhysics(ref position, ref velocity, ref height, ref verticalVelocity, ref spin3D, ref flightTime, remainder);
            }
        }

        /// <summary>
        /// Returns true when an unowned ball last touched by the opponent is rolling/flying out of play
        /// (for our throw-in or goal kick, strictly outside goal mouth) and no opponent can reach it before exit.
        /// </summary>
        public static bool IsSafeToLetBallGoOut(Ball ball, Team myTeam, Team oppTeam)
        {
            if (ball.Owner != null || ball.LastTouchTeamId == myTeam.TeamId || ball.LastTouchTeamId == -1)
            {
                return false;
            }

            if (ball.Velocity.LengthSquared() < 1.2f
                && MathF.Abs(ball.Position.Y) < PitchDimensions.HalfWidth - 2.5f
                && MathF.Abs(ball.Position.X) < PitchDimensions.HalfLength - 2.5f)
            {
                return false;
            }

            Vector2D pos = ball.Position;
            Vector2D vel = ball.Velocity;
            float height = ball.Height;
            float vertVel = ball.VerticalVelocity;
            Vector3D spin3D = ball.Spin3D;
            float flightTime = ball.FlightTime;

            const float stepDt = 0.04f;
            const int maxSteps = 55; // 2.20s boundary lookahead
            bool exitsPitch = false;
            float tExit = 0f;

            for (int s = 1; s <= maxSteps; s++)
            {
                StepBallPhysics(ref pos, ref vel, ref height, ref vertVel, ref spin3D, ref flightTime, stepDt);
                if (MathF.Abs(pos.X) > PitchDimensions.HalfLength || MathF.Abs(pos.Y) > PitchDimensions.HalfWidth)
                {
                    exitsPitch = true;
                    tExit = s * stepDt;
                    break;
                }
                if (vel.LengthSquared() < 0.04f && height <= 0f)
                {
                    return false;
                }
            }

            if (!exitsPitch) return false;

            if (MathF.Abs(pos.X) > PitchDimensions.HalfLength)
            {
                // Never abandon a ball threatening the goal frame or crossing opponent's goal line
                if (MathF.Abs(pos.Y) <= PitchDimensions.GoalWidth * 0.5f + 1.8f) return false;
                if (pos.X * myTeam.AttackDirection > 0f) return false;
            }

            Vector2D midPos = Vector2D.Lerp(ball.Position, pos, 0.55f);
            float tMid = tExit * 0.55f;

            for (int i = 0; i < oppTeam.Players.Count; i++)
            {
                var opp = oppTeam.Players[i];
                if (opp.IsUnavailable || opp.ProneRecoveryTimer > 0f || opp.BallControlCooldown > 0.12f) continue;

                float maxSpd = opp.Attributes.GetMaxSprintSpeed();
                float a0 = opp.Attributes.GetMaxAcceleration();
                float dMax = opp.Attributes.GetMaxDeceleration();

                Vector2D toExit = pos - opp.Position;
                float dExit = toExit.Length();
                float vAlongExit = (dExit > 0.05f) ? opp.Velocity.Dot(toExit / dExit) : 0f;
                float tOppExit = 0.14f + PlayerAttributes.ComputeMorinArrivalTime(vAlongExit, maxSpd, a0, dMax, MathF.Max(0f, dExit - Ball.PhysicalContactRadius));
                if (tOppExit <= tExit - 0.10f) return false;

                Vector2D toMid = midPos - opp.Position;
                float dMid = toMid.Length();
                float vAlongMid = (dMid > 0.05f) ? opp.Velocity.Dot(toMid / dMid) : 0f;
                float tOppMid = 0.14f + PlayerAttributes.ComputeMorinArrivalTime(vAlongMid, maxSpd, a0, dMax, MathF.Max(0f, dMid - Ball.PhysicalContactRadius));
                if (tOppMid <= tMid - 0.08f) return false;
            }

            return true;
        }

        /// <summary>
        /// Predicts where an airborne ball first descends into contestable height (&lt;= <paramref name="maxTargetHeight"/>),
        /// bounces, or comes to rest inside the pitch.
        /// </summary>
        public static bool TryPredictAerialLanding(
            Ball ball,
            out Vector2D landingPos,
            out float landingTime,
            out bool exitsPitch,
            float maxTargetHeight = 1.65f,
            float maxPredictionSeconds = 5.2f)
        {
            landingPos = ball.Position;
            landingTime = 0f;
            exitsPitch = false;

            if (ball.Height <= maxTargetHeight && ball.VerticalVelocity <= 0.6f && ball.Velocity.LengthSquared() < 1.0f)
            {
                return true;
            }

            int maxSteps = System.Math.Clamp((int)MathF.Ceiling(maxPredictionSeconds / PhysicsStepDt), 1, MaxCachedSteps);
            TrajectoryCache cache = GetOrPrepareCache(ball);
            cache.EnsureStep(maxSteps);

            int cachedLimit = System.Math.Min(maxSteps, cache.ComputedSteps);
            int lastInBoundsStep = 0;

            for (int step = 1; step <= cachedLimit; step++)
            {
                if (cache.BreakStep == step)
                {
                    exitsPitch = true;
                    break;
                }

                CachedBallStep s = cache.Steps[step];
                if (!s.InsidePitch)
                {
                    continue;
                }

                lastInBoundsStep = step;
                if ((s.Height <= maxTargetHeight && s.VertVel <= 0f) || s.Height <= 0.12f || s.IsAtRest)
                {
                    landingPos = PitchDimensions.ClampToPitch(s.Pos, 0.5f);
                    landingTime = step * PhysicsStepDt;
                    return true;
                }
            }

            if (lastInBoundsStep > 0)
            {
                landingPos = PitchDimensions.ClampToPitch(cache.Steps[lastInBoundsStep].Pos, 0.5f);
                landingTime = lastInBoundsStep * PhysicsStepDt;
                return !exitsPitch;
            }

            return false;
        }

        /// <summary>
        /// Computes the goalkeeper's earliest valid aerial claim or punch location along the ball's trajectory,
        /// falling back to the true descending landing spot (never chasing a high mid-air instantaneous position).
        /// Outputs both the ball's arrival time at that spot and the goalkeeper's physical Morin arrival ETA.
        /// </summary>
        public static bool TryFindGkAerialClaimPoint(
            Player gk,
            Ball ball,
            out Vector2D claimPos,
            out float ballArrivalTime,
            out float gkEtaToClaimSpot,
            float maxReachHeight = 2.65f,
            float maxHorizonSeconds = 3.2f)
        {
            claimPos = PitchDimensions.ClampToPitch(ball.Position, 0.5f);
            ballArrivalTime = 0f;
            gkEtaToClaimSpot = 0f;

            if (gk == null || gk.IsUnavailable)
            {
                return false;
            }

            float gkMaxSpeed = MathF.Max(4.5f, gk.Attributes.GetMaxSprintSpeed());
            float gkAccel = MathF.Max(5.0f, gk.Attributes.GetMaxAcceleration());
            float gkDecel = MathF.Max(4.5f, gk.Attributes.GetMaxDeceleration());

            if (ball.Height <= maxReachHeight && ball.VerticalVelocity <= 0.6f && ball.Velocity.LengthSquared() < 1.0f)
            {
                float dNow = gk.Position.DistanceTo(claimPos);
                float vAlongNow = (dNow > 0.05f) ? gk.Velocity.Dot((claimPos - gk.Position) / dNow) : 0f;
                gkEtaToClaimSpot = 0.08f + PlayerAttributes.ComputeMorinArrivalTime(vAlongNow, gkMaxSpeed, gkAccel, gkDecel, MathF.Max(0f, dNow - Ball.PhysicalContactRadius));
                return true;
            }

            int maxSteps = System.Math.Clamp((int)MathF.Ceiling(maxHorizonSeconds / PhysicsStepDt), 1, MaxCachedSteps);
            TrajectoryCache cache = GetOrPrepareCache(ball);
            cache.EnsureStep(maxSteps);
            int cachedLimit = System.Math.Min(maxSteps, cache.ComputedSteps);

            Vector2D landingCandidate = claimPos;
            float landingTimeCandidate = 0f;
            bool foundLanding = false;
            int lastInBoundsStep = 0;

            for (int step = 1; step <= cachedLimit; step++)
            {
                if (cache.BreakStep == step) break;

                CachedBallStep s = cache.Steps[step];
                if (!s.InsidePitch) continue;

                lastInBoundsStep = step;
                float t = step * PhysicsStepDt;

                if (s.Height <= maxReachHeight)
                {
                    float d = gk.Position.DistanceTo(s.Pos);
                    float vAlong = (d > 0.05f) ? gk.Velocity.Dot((s.Pos - gk.Position) / d) : 0f;
                    float gkEta = 0.08f + PlayerAttributes.ComputeMorinArrivalTime(vAlong, gkMaxSpeed, gkAccel, gkDecel, MathF.Max(0f, d - Ball.PhysicalContactRadius));
                    if (gkEta <= t + 0.03f)
                    {
                        claimPos = PitchDimensions.ClampToPitch(s.Pos, 0.5f);
                        ballArrivalTime = t;
                        gkEtaToClaimSpot = gkEta;
                        return true;
                    }

                    if (!foundLanding && (s.VertVel <= 0f || s.Height <= 0.25f || s.IsAtRest))
                    {
                        landingCandidate = PitchDimensions.ClampToPitch(s.Pos, 0.5f);
                        landingTimeCandidate = t;
                        foundLanding = true;
                    }
                }
            }

            if (!foundLanding && lastInBoundsStep > 0)
            {
                landingCandidate = PitchDimensions.ClampToPitch(cache.Steps[lastInBoundsStep].Pos, 0.5f);
                landingTimeCandidate = lastInBoundsStep * PhysicsStepDt;
                foundLanding = true;
            }

            if (!foundLanding)
            {
                return false;
            }

            claimPos = landingCandidate;
            ballArrivalTime = landingTimeCandidate;
            float distLand = gk.Position.DistanceTo(claimPos);
            float vAlongLand = (distLand > 0.05f) ? gk.Velocity.Dot((claimPos - gk.Position) / distLand) : 0f;
            gkEtaToClaimSpot = 0.08f + PlayerAttributes.ComputeMorinArrivalTime(vAlongLand, gkMaxSpeed, gkAccel, gkDecel, MathF.Max(0f, distLand - Ball.PhysicalContactRadius));
            return true;
        }

        /// <summary>
        /// Solves for the earliest point and time a player can reach the moving or slowing ball.
        /// </summary>
        public static bool TryFindInterception(Player player, Ball ball, out Vector2D interceptPoint, out float timeToIntercept, float maxPredictionSeconds = 3.5f)
        {
            return TryFindInterceptionCore(
                player,
                ball,
                requireForwardConstraint: false,
                attackDirection: 1,
                minForwardLeadDistance: 0f,
                maxPredictionSeconds: maxPredictionSeconds,
                out interceptPoint,
                out timeToIntercept);
        }

        /// <summary>
        /// Solves for forward candidate points along team's attack direction (Run-008).
        /// Strictly forward-constrained: rejects any candidate behind or level with the sprinting runner.
        /// </summary>
        public static bool TryFindForwardInterception(
            Player player,
            Ball ball,
            int attackDirection,
            out Vector2D interceptPoint,
            out float timeToIntercept,
            float minForwardLeadDistance = 0.50f,
            float maxPredictionSeconds = 3.5f)
        {
            return TryFindInterceptionCore(
                player,
                ball,
                requireForwardConstraint: true,
                attackDirection: attackDirection,
                minForwardLeadDistance: minForwardLeadDistance,
                maxPredictionSeconds: maxPredictionSeconds,
                out interceptPoint,
                out timeToIntercept);
        }

        private static bool TryFindInterceptionCore(
            Player player,
            Ball ball,
            bool requireForwardConstraint,
            int attackDirection,
            float minForwardLeadDistance,
            float maxPredictionSeconds,
            out Vector2D interceptPoint,
            out float timeToIntercept)
        {
            float playerSpeed = MathF.Max(1.0f, player.Attributes.GetMaxSprintSpeed());
            float playerAccel = MathF.Max(1.0f, player.Attributes.GetMaxAcceleration());
            float baseReactionDelay = (100f - player.Attributes.Reactions) / 450f;
            float currentPlayerSpeed = player.Velocity.Length();
            float minReaction = (currentPlayerSpeed > 1.0f) ? (baseReactionDelay * 0.15f) : baseReactionDelay;

            int maxSteps = System.Math.Max(1, (int)MathF.Ceiling(maxPredictionSeconds / PhysicsStepDt));
            TrajectoryCache cache = GetOrPrepareCache(ball);
            cache.EnsureStep(maxSteps);

            int cachedLimit = System.Math.Min(maxSteps, cache.ComputedSteps);
            int lastInBoundsStep = 0;
            bool prevValidCandidate = false;
            const float contactRadiusSq = Ball.PhysicalContactRadius * Ball.PhysicalContactRadius;

            for (int step = 1; step <= cachedLimit; step++)
            {
                if (cache.BreakStep == step)
                {
                    break;
                }

                float t = step * PhysicsStepDt;
                if (t > maxPredictionSeconds + 1e-4f)
                {
                    break;
                }

                CachedBallStep s = cache.Steps[step];
                if (!s.InsidePitch)
                {
                    prevValidCandidate = false;
                    continue;
                }

                lastInBoundsStep = step;

                if (s.Height > MaxInterceptableHeight)
                {
                    prevValidCandidate = false;
                    continue;
                }

                if (requireForwardConstraint)
                {
                    float forwardLead = (s.Pos.X - player.Position.X) * attackDirection;
                    if (forwardLead < minForwardLeadDistance)
                    {
                        prevValidCandidate = false;
                        continue;
                    }
                }

                float distSq = player.Position.DistanceSquaredTo(s.Pos);

                // Immediate physical contact reach check on the imminent tick
                if (step == 1 && distSq <= contactRadiusSq && s.Height <= 1.8f)
                {
                    interceptPoint = s.Pos;
                    timeToIntercept = t;
                    return true;
                }

                // Fast squared-distance prune before evaluating sqrt/kinematic curve
                float upperBoundReach = MathF.Max(0f, t - minReaction) * playerSpeed;
                if (distSq <= upperBoundReach * upperBoundReach)
                {
                    float dist = MathF.Sqrt(distSq);
                    float maxTravelDist = ComputePlayerReachDistanceWithDist(player, s.Pos, dist, t, playerSpeed, playerAccel, baseReactionDelay, currentPlayerSpeed);

                    if (dist <= maxTravelDist)
                    {
                        if (prevValidCandidate)
                        {
                            Vector2D prevPos = cache.Steps[step - 1].Pos;
                            float prevDist = player.Position.DistanceTo(prevPos);
                            float prevMaxTravel = ComputePlayerReachDistanceWithDist(player, prevPos, prevDist, (step - 1) * PhysicsStepDt, playerSpeed, playerAccel, baseReactionDelay, currentPlayerSpeed);
                            float prevGap = prevDist - prevMaxTravel;
                            float curGap = dist - maxTravelDist;
                            float denom = prevGap - curGap;
                            float frac = (denom > 1e-5f) ? MathUtils.Clamp(prevGap / denom, 0f, 1f) : 1f;
                            interceptPoint = Vector2D.Lerp(prevPos, s.Pos, frac);
                            timeToIntercept = MathF.Max(PhysicsStepDt, (step - 1 + frac) * PhysicsStepDt);
                        }
                        else
                        {
                            interceptPoint = s.Pos;
                            timeToIntercept = t;
                        }
                        return true;
                    }
                }

                // Ball has come to rest on the turf; solve exact remaining arrival time analytically
                if (s.IsAtRest)
                {
                    float restTime = SolveArrivalTimeToPoint(
                        player,
                        s.Pos,
                        t,
                        maxPredictionSeconds,
                        playerSpeed,
                        playerAccel,
                        baseReactionDelay,
                        currentPlayerSpeed,
                        out bool withinWindow);

                    interceptPoint = s.Pos;
                    timeToIntercept = restTime;
                    return withinWindow;
                }

                prevValidCandidate = true;
            }

            // Uncached continuation only when maxPredictionSeconds > 3.5s and ball hasn't stopped or exited
            Vector2D lastInBoundsPos = PitchDimensions.ClampToPitch(cache.Steps[lastInBoundsStep].Pos, 0.5f);
            if (maxSteps > MaxCachedSteps && cache.BreakStep == 0 && cache.RestStep == 0)
            {
                CachedBallStep tail = cache.Steps[cachedLimit];
                Vector2D simBallPos = tail.Pos;
                Vector2D simBallVel = tail.Vel;
                float simBallHeight = tail.Height;
                float simBallVertVel = tail.VertVel;
                Vector3D simSpin3D = tail.Spin3D;
                Vector2D prevBallPos = simBallPos;
                bool wasInsidePitch = cache.WasInsidePitch;

                for (int step = cachedLimit + 1; step <= maxSteps; step++)
                {
                    float t = step * PhysicsStepDt;
                    if (t > maxPredictionSeconds + 1e-4f) break;

                    Vector2D stepStartPos = simBallPos;
                    StepBallPhysics(ref simBallPos, ref simBallVel, ref simBallHeight, ref simBallVertVel, ref simSpin3D, PhysicsStepDt);

                    bool insidePitch = PitchDimensions.IsInsidePitch(simBallPos, 1.0f);
                    if (!insidePitch)
                    {
                        bool movingOutward = MathF.Abs(simBallPos.X) > MathF.Abs(stepStartPos.X) || MathF.Abs(simBallPos.Y) > MathF.Abs(stepStartPos.Y);
                        if (wasInsidePitch || movingOutward) break;
                        prevBallPos = simBallPos;
                        prevValidCandidate = false;
                        continue;
                    }

                    wasInsidePitch = true;
                    lastInBoundsPos = PitchDimensions.ClampToPitch(simBallPos, 0.5f);

                    if (simBallHeight > MaxInterceptableHeight ||
                        (requireForwardConstraint && (simBallPos.X - player.Position.X) * attackDirection < minForwardLeadDistance))
                    {
                        prevBallPos = simBallPos;
                        prevValidCandidate = false;
                        continue;
                    }

                    float distSq = player.Position.DistanceSquaredTo(simBallPos);
                    float upperBoundReach = MathF.Max(0f, t - minReaction) * playerSpeed;
                    if (distSq <= upperBoundReach * upperBoundReach)
                    {
                        float dist = MathF.Sqrt(distSq);
                        float maxTravelDist = ComputePlayerReachDistanceWithDist(player, simBallPos, dist, t, playerSpeed, playerAccel, baseReactionDelay, currentPlayerSpeed);
                        if (dist <= maxTravelDist)
                        {
                            if (prevValidCandidate)
                            {
                                float prevDist = player.Position.DistanceTo(prevBallPos);
                                float prevMaxTravel = ComputePlayerReachDistanceWithDist(player, prevBallPos, prevDist, (step - 1) * PhysicsStepDt, playerSpeed, playerAccel, baseReactionDelay, currentPlayerSpeed);
                                float prevGap = prevDist - prevMaxTravel;
                                float curGap = dist - maxTravelDist;
                                float denom = prevGap - curGap;
                                float frac = (denom > 1e-5f) ? MathUtils.Clamp(prevGap / denom, 0f, 1f) : 1f;
                                interceptPoint = Vector2D.Lerp(prevBallPos, simBallPos, frac);
                                timeToIntercept = MathF.Max(PhysicsStepDt, (step - 1 + frac) * PhysicsStepDt);
                            }
                            else
                            {
                                interceptPoint = simBallPos;
                                timeToIntercept = t;
                            }
                            return true;
                        }
                    }

                    if (simBallVel == Vector2D.Zero && simBallHeight <= 0f && simBallVertVel == 0f)
                    {
                        float restTime = SolveArrivalTimeToPoint(
                            player,
                            simBallPos,
                            t,
                            maxPredictionSeconds,
                            playerSpeed,
                            playerAccel,
                            baseReactionDelay,
                            currentPlayerSpeed,
                            out bool withinWindow);

                        interceptPoint = simBallPos;
                        timeToIntercept = restTime;
                        return withinWindow;
                    }

                    prevBallPos = simBallPos;
                    prevValidCandidate = true;
                }
            }

            if (requireForwardConstraint && ball.ThroughBallTargetSpace != Vector2D.Zero)
            {
                interceptPoint = ball.ThroughBallTargetSpace;
            }
            else
            {
                interceptPoint = lastInBoundsPos;
            }

            timeToIntercept = MathF.Max(PhysicsStepDt, player.Position.DistanceTo(interceptPoint) / playerSpeed);
            return false;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private static float ComputePlayerReachDistanceWithDist(
            Player player,
            Vector2D targetPos,
            float dist,
            float t,
            float playerSpeed,
            float playerAccel,
            float baseReactionDelay,
            float currentPlayerSpeed)
        {
            if (dist < 1e-3f)
            {
                return playerSpeed * t;
            }

            Vector2D dir = (targetPos - player.Position) / dist;
            float vAlong = MathUtils.Clamp(player.Velocity.Dot(dir), -playerSpeed, playerSpeed);

            // Reduce reaction delay when the player is already moving and aligned with the intercept path
            float effectiveReaction = baseReactionDelay;
            if (currentPlayerSpeed > 1.0f && vAlong > 0f)
            {
                float alignFactor = MathUtils.Clamp(vAlong / playerSpeed, 0f, 1f);
                effectiveReaction = baseReactionDelay * (1.0f - alignFactor * 0.85f);
            }

            float tMove = t - effectiveReaction;
            if (tMove <= 0f)
            {
                return 0f;
            }

            if (vAlong < 0f)
            {
                float playerDecel = MathF.Max(1.0f, player.Attributes.GetMaxDeceleration());
                float tBrake = (-vAlong) / playerDecel;
                if (tMove <= tBrake)
                {
                    return MathF.Max(0f, (vAlong * tMove) + (0.5f * playerDecel * tMove * tMove));
                }
                float dBack = 0.5f * vAlong * tBrake;
                float tFwd = tMove - tBrake;
                return MathF.Max(0f, dBack + PlayerAttributes.ComputeMorinDistance(0f, playerSpeed, playerAccel, tFwd));
            }

            return PlayerAttributes.ComputeMorinDistance(vAlong, playerSpeed, playerAccel, tMove);
        }

        private static float SolveArrivalTimeToPoint(
            Player player,
            Vector2D point,
            float minT,
            float maxPredictionSeconds,
            float playerSpeed,
            float playerAccel,
            float baseReactionDelay,
            float currentPlayerSpeed,
            out bool withinWindow)
        {
            float dist = player.Position.DistanceTo(point);
            if (dist <= Ball.PhysicalContactRadius)
            {
                withinWindow = minT <= maxPredictionSeconds;
                return minT;
            }

            float maxWindowDist = ComputePlayerReachDistanceWithDist(player, point, dist, maxPredictionSeconds, playerSpeed, playerAccel, baseReactionDelay, currentPlayerSpeed);
            if (dist > maxWindowDist)
            {
                withinWindow = false;
                return MathF.Max(maxPredictionSeconds, dist / playerSpeed);
            }

            float low = minT;
            float high = maxPredictionSeconds;
            for (int iter = 0; iter < 14; iter++)
            {
                float mid = 0.5f * (low + high);
                float reach = ComputePlayerReachDistanceWithDist(player, point, dist, mid, playerSpeed, playerAccel, baseReactionDelay, currentPlayerSpeed);
                if (reach >= dist)
                {
                    high = mid;
                }
                else
                {
                    low = mid;
                }
            }

            withinWindow = true;
            return high;
        }
    }
}
