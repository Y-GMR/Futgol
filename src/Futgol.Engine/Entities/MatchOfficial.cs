namespace Futgol.Engine.Entities
{
    using System;
    using Futgol.Engine.Math;
    using Futgol.Engine.Pitch;
    public enum OfficialRole
    {
        Referee,
        Linesman1, // Assistant Referee 1 (Top Touchline, Y = +34m)
        Linesman2, // Assistant Referee 2 (Bottom Touchline, Y = -34m)
        FourthOfficial
    }

    public class MatchOfficial
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public OfficialRole Role { get; set; }
        public Vector2D Position { get; set; }
        public Vector2D Velocity { get; set; }
        public Vector2D Facing { get; set; } = Vector2D.UnitX;
        public Vector2D TargetPosition { get; set; }
        public float MaxSpeed { get; set; } = 4.0f; // Calm, realistic referee jog
        public float MatchStamina { get; set; } = 100f;
        public float BurstStamina { get; set; } = 100f;
        public bool IsSprinting => Velocity.LengthSquared() > 4.5f * 4.5f;

        public MatchOfficial(int id, string name, OfficialRole role, Vector2D startPos)
        {
            Id = id;
            Name = name;
            Role = role;
            Position = startPos;
            TargetPosition = startPos;
            Velocity = Vector2D.Zero;
            MaxSpeed = (role == OfficialRole.Referee) ? 4.10f : 10.2f;
        }

        public void Update(Vector2D ballPos, Vector2D ballVel, Team homeTeam, Team awayTeam, float dt)
        {
            switch (Role)
            {
                case OfficialRole.Referee:
                    UpdateRefereeMovement(ballPos, ballVel, homeTeam, awayTeam, dt);
                    break;
                case OfficialRole.Linesman1:
                    UpdateLinesmanTop(ballPos, homeTeam, awayTeam, dt);
                    break;
                case OfficialRole.Linesman2:
                    UpdateLinesmanBottom(ballPos, homeTeam, awayTeam, dt);
                    break;
                case OfficialRole.FourthOfficial:
                    TargetPosition = new Vector2D(0f, -PitchDimensions.HalfWidth - 1.5f);
                    break;
            }

            // Smooth kinematic steering (assistant referees track offside line at responsive sprint speed)
            Vector2D toTarget = TargetPosition - Position;
            float dist = toTarget.Length();
            bool isLinesman = (Role == OfficialRole.Linesman1 || Role == OfficialRole.Linesman2);

            if (dist > 0.15f)
            {
                float gain = isLinesman ? 4.5f : 1.6f;
                float accelRate = isLinesman ? 8.5f : 2.5f;
                float targetSpeed = MathF.Min(MaxSpeed, dist * gain);
                Vector2D desiredVel = toTarget.Normalized() * targetSpeed;
                Vector2D force = (desiredVel - Velocity) * accelRate;
                Velocity += force * dt;
                Position += Velocity * dt;

                if (isLinesman)
                {
                    // Assistant referee always faces inward toward play while sidestepping/sprinting along touchline
                    Facing = (Role == OfficialRole.Linesman1) ? -Vector2D.UnitY : Vector2D.UnitY;
                }
                else if (Velocity.LengthSquared() > 0.2f)
                {
                    Facing = Velocity.Normalized();
                }
            }
            else
            {
                Velocity *= MathF.Max(0f, 1.0f - dt * 4.0f);
                Position += Velocity * dt;
            }

            // Clamp officials to pitch boundaries
            if (Role == OfficialRole.Referee)
            {
                Position = PitchDimensions.ClampToPitch(Position, margin: 3.5f);
            }
        }

        private void UpdateRefereeMovement(Vector2D ballPos, Vector2D ballVel, Team homeTeam, Team awayTeam, float dt)
        {
            // 0. IMMEDIATE BALL & CARRIER PERSONAL SPACE REPULSION (Never stand within 9.5m of active play)
            float distToBall = Position.DistanceTo(ballPos);
            if (distToBall < 9.5f)
            {
                Vector2D awayFromBall = (Position - ballPos);
                if (awayFromBall.LengthSquared() < 0.01f) awayFromBall = new Vector2D(0f, (ballPos.Y >= 0f) ? -1f : 1f);
                else awayFromBall = awayFromBall.Normalized();

                // Bias escape toward the open weak-side lateral channel and away from goal mouths
                Vector2D escapeDir = (awayFromBall + new Vector2D(-MathF.Sign(ballPos.X) * 0.35f, (ballPos.Y >= 0f) ? -0.45f : 0.45f)).Normalized();
                TargetPosition = PitchDimensions.ClampToPitch(ballPos + escapeDir * 12.5f, 4.0f);
                Velocity = escapeDir * MaxSpeed;
                return;
            }

            // 1. REACTIVE EVASION: Dodge out of the way of incoming moving balls
            float ballSpeedSq = ballVel.LengthSquared();
            if (ballSpeedSq > 6.25f) // ball traveling > 2.5 m/s
            {
                Vector2D futureBall = ballPos + ballVel * 1.15f;
                if (MathUtils.DistancePointToSegment(Position, ballPos, futureBall, out Vector2D closestOnPath) < 5.5f)
                {
                    // Sidestep perpendicularly away from the ball's flight line
                    Vector2D perpDodge = (Position - closestOnPath);
                    if (perpDodge.LengthSquared() < 0.04f)
                    {
                        perpDodge = new Vector2D(-ballVel.Y, ballVel.X).Normalized();
                    }
                    else
                    {
                        perpDodge = perpDodge.Normalized();
                    }

                    TargetPosition = PitchDimensions.ClampToPitch(Position + perpDodge * 6.5f, 4.0f);
                    Velocity = perpDodge * MaxSpeed;
                    return;
                }
            }

            // 2. PROACTIVE PASS & SHOT LANE AVOIDANCE: Stay out of passing lanes and goal shooting cones
            Team attackingTeam = homeTeam.HasPossession ? homeTeam : awayTeam;
            Player? carrier = attackingTeam.BallCarrier;

            if (carrier != null)
            {
                // Avoid standing in the shooting cone between carrier and opponent goal
                Vector2D oppGoal = (attackingTeam.AttackDirection > 0) ? PitchDimensions.AwayGoalCenter : PitchDimensions.HomeGoalCenter;
                if (MathUtils.DistancePointToSegment(Position, carrier.Position, oppGoal, out Vector2D closestGoalRay) < 5.5f)
                {
                    Vector2D dodgeGoalRay = (Position - closestGoalRay);
                    if (dodgeGoalRay.LengthSquared() < 0.04f) dodgeGoalRay = new Vector2D(0f, (carrier.Position.Y >= 0f) ? -1f : 1f);
                    else dodgeGoalRay = dodgeGoalRay.Normalized();
                    TargetPosition = PitchDimensions.ClampToPitch(Position + dodgeGoalRay * 6.5f, 4.0f);
                    Velocity = dodgeGoalRay * (MaxSpeed * 0.90f);
                    return;
                }

                var attPlayers = attackingTeam.Players;
                int attCount = attPlayers.Count;
                for (int t = 0; t < attCount; t++)
                {
                    var tm = attPlayers[t];
                    if (tm == carrier || tm.Role == PlayerRole.GK) continue;

                    if (MathUtils.LineIntersectsCircle(carrier.Position, tm.Position, Position, 4.5f))
                    {
                        Vector2D passDir = (tm.Position - carrier.Position).Normalized();
                        Vector2D laneClearPerp = new Vector2D(-passDir.Y, passDir.X).Normalized();
                        if ((Position - carrier.Position).Dot(laneClearPerp) < 0f) laneClearPerp = -laneClearPerp;
                        TargetPosition = PitchDimensions.ClampToPitch(Position + laneClearPerp * 5.5f, 4.0f);
                        return;
                    }
                }
            }

            // 3. Classic FIFA Diagonal System of Control (DSOC) Patrol (Stay outside 18-yard boxes & wide of play)
            float diagonalY = -ballPos.X * 0.28f;
            float sideOffset = (ballPos.Y >= 0) ? -11.5f : 11.5f;
            float targetX = MathUtils.Clamp(ballPos.X * 0.82f, -PitchDimensions.HalfLength + 16.0f, PitchDimensions.HalfLength - 16.0f);
            float targetY = (diagonalY * 0.35f) + (ballPos.Y * 0.65f) + sideOffset;
            Vector2D idealRefPos = new Vector2D(targetX, targetY);
            idealRefPos = PitchDimensions.ClampToPitch(idealRefPos, margin: 4.5f);

            // Responsive 2.5m deadband: ref stays 14-20m away from the ball on the weak-side diagonal
            if (idealRefPos.DistanceSquaredTo(TargetPosition) > 6.25f)
            {
                TargetPosition = idealRefPos;
            }
        }

        private void UpdateLinesmanTop(Vector2D ballPos, Team homeTeam, Team awayTeam, float dt)
        {
            // AR1 patrols +X half along top touchline, tracking 2nd-deepest defender or ball (whichever is closer to goal), clamped at halfway line
            Team defendingEastTeam = (homeTeam.AttackDirection > 0) ? awayTeam : homeTeam;
            float secondDefX = FindSecondDeepestDefenderX(defendingEastTeam, +1);
            float offsideX = MathF.Max(secondDefX, ballPos.X);

            offsideX = MathUtils.Clamp(offsideX, 0f, PitchDimensions.HalfLength - 0.5f);
            TargetPosition = new Vector2D(offsideX, PitchDimensions.HalfWidth + 0.6f);
        }

        private void UpdateLinesmanBottom(Vector2D ballPos, Team homeTeam, Team awayTeam, float dt)
        {
            // AR2 patrols -X half along bottom touchline, tracking 2nd-deepest defender or ball (whichever is closer to goal), clamped at halfway line
            Team defendingWestTeam = (homeTeam.AttackDirection > 0) ? homeTeam : awayTeam;
            float secondDefX = FindSecondDeepestDefenderX(defendingWestTeam, -1);
            float offsideX = MathF.Min(secondDefX, ballPos.X);

            offsideX = MathUtils.Clamp(offsideX, -PitchDimensions.HalfLength + 0.5f, 0f);
            TargetPosition = new Vector2D(offsideX, -PitchDimensions.HalfWidth - 0.6f);
        }

        private float FindSecondDeepestDefenderX(Team team, int defDirection)
        {
            float deepest = -defDirection * 999f;
            float secondDeepest = -defDirection * 999f;

            var players = team.Players;
            int count = players.Count;

            for (int i = 0; i < count; i++)
            {
                if (players[i].IsUnavailable) continue;
                float x = players[i].Position.X;
                if (defDirection < 0) // Defending left goal (most negative X)
                {
                    if (x < deepest)
                    {
                        secondDeepest = deepest;
                        deepest = x;
                    }
                    else if (x < secondDeepest)
                    {
                        secondDeepest = x;
                    }
                }
                else // Defending right goal (most positive X)
                {
                    if (x > deepest)
                    {
                        secondDeepest = deepest;
                        deepest = x;
                    }
                    else if (x > secondDeepest)
                    {
                        secondDeepest = x;
                    }
                }
            }

            return (MathF.Abs(secondDeepest) > PitchDimensions.HalfLength) ? deepest : secondDeepest;
        }
    }
}
