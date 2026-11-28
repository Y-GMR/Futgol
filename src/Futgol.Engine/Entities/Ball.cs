namespace Futgol.Engine.Entities
{
    using System;
    using System.Runtime.CompilerServices;
    using Futgol.Engine.Math;
    using Futgol.Engine.Pitch;

    public enum KickType : byte
    {
        Carry = 0,
        Ground = 1,
        Loft = 2,
        Curve = 3,
        Knuckle = 4,
        Power = 5
    }

    public class Ball
    {
        public Vector2D Position { get; set; }
        public float Height { get; set; } // Z coordinate in meters (0 = ground)
        public Vector2D Velocity { get; set; }
        public float VerticalVelocity { get; set; }

        public Vector3D Spin3D { get; set; } = Vector3D.Zero;

        // Yaw spin (about Z axis in rad/s, producing lateral curl)
        public float Spin
        {
            get => Spin3D.Z;
            set => Spin3D = new Vector3D(Spin3D.X, Spin3D.Y, value);
        }

        // Pitch spin (about lateral axis in rad/s: topspin < 0 dips downward, backspin > 0 floats upward)
        public float PitchSpin
        {
            get => Spin3D.Y;
            set => Spin3D = new Vector3D(Spin3D.X, value, Spin3D.Z);
        }

        // Roll spin (about forward velocity axis in rad/s)
        public float RollSpin
        {
            get => Spin3D.X;
            set => Spin3D = new Vector3D(value, Spin3D.Y, Spin3D.Z);
        }

        private float _flightTime = 0f;
        public float FlightTime => _flightTime;
        public float ShotFlightTime { get; set; } = 0f;

        public bool IsKnuckleball { get; set; } = false;
        public KickType LastKickType { get; set; } = KickType.Carry;

        // Domain 1: Through-Ball Tracking (Run-008 Stubs)
        public bool IsThroughBall { get; set; } = false;
        public Vector2D ThroughBallTargetSpace { get; set; } = Vector2D.Zero;
        public Vector2D TargetPosition { get => ThroughBallTargetSpace; set => ThroughBallTargetSpace = value; }

        public bool IsKnuckleballActive => (Height > 0f || VerticalVelocity > 0f) && Velocity.Length() >= 20.0f && (MathF.Abs(Spin) <= 0.25f || Spin3D.Length() <= 0.25f || IsKnuckleball);
        public bool IsSupercriticalPowerShot => Velocity.Length() >= 28.0f;
        public bool IsInDragCrisis => Velocity.Length() >= 21.0f;

        public Player? Owner { get; set; }
        public Player? LastToucher { get; set; }
        public int LastTouchTeamId { get; set; } = -1;
        public Player? IntendedReceiver { get; set; }

        public const float Radius = 0.11f;
        public const float PlayerPhysicalRadius = 0.425f;
        public const float PhysicalContactRadius = PlayerPhysicalRadius + Radius; // 0.535f
        public const float GroundFriction = 0.988f;
        public const float AirFriction = 0.988f;
        public const float Gravity = 9.81f;
        public const float Restitution = 0.60f;
        public const float MagnusCoeff = 0.42f;

        public float CurrentAdhesionOffset { get; set; } = PhysicalContactRadius;
        public float AdhesionAngleOffset { get; set; } = 0f;

        // IFAB Law 12 Goalkeeper Handling Context
        public bool IsDeliberateFootPass { get; set; } = false;
        public bool IsDeflectionOrHeader { get; set; } = false;

        public Ball()
        {
            Reset(Vector2D.Zero);
        }

        public void Reset(Vector2D pos)
        {
            Position = pos;
            Height = 0f;
            Velocity = Vector2D.Zero;
            VerticalVelocity = 0f;
            Spin3D = Vector3D.Zero;
            _flightTime = 0f;
            ShotFlightTime = 0f;
            IsKnuckleball = false;
            IsThroughBall = false;
            ThroughBallTargetSpace = Vector2D.Zero;
            Owner = null;
            LastToucher = null;
            LastTouchTeamId = -1;
            IntendedReceiver = null;
            LastKickType = KickType.Carry;
            CurrentAdhesionOffset = PhysicalContactRadius;
            AdhesionAngleOffset = 0f;
            IsDeliberateFootPass = false;
            IsDeflectionOrHeader = false;
        }

        public void SetOwner(Player? player)
        {
            if (Owner != null && Owner != player)
            {
                Owner.HasBall = false;
            }

            Owner = player;
            if (player != null)
            {
                player.HasBall = true;
                LastToucher = player;
                LastTouchTeamId = player.TeamId;
                IntendedReceiver = null;
                Height = 0f;
                VerticalVelocity = 0f;
                Spin3D = Vector3D.Zero;
                _flightTime = 0f;
                ShotFlightTime = 0f;
                IsKnuckleball = false;

                CurrentAdhesionOffset = PhysicalContactRadius;
                AdhesionAngleOffset = 0f;
                IsDeliberateFootPass = false;
                IsDeflectionOrHeader = false;

                // Seat detached or uninitialized ball at player's physical contact boundary (unless in sprint burst knock-ahead)
                if (player.DribblePace != DribblePaceState.SprintBurst && Position.DistanceTo(player.Position) > PhysicalContactRadius * 1.5f)
                {
                    Vector2D facing = player.Facing.LengthSquared() > 0.01f ? player.Facing.Normalized() : Vector2D.UnitX;
                    Position = player.Position + facing * PhysicalContactRadius;
                    Velocity = player.Velocity;
                }
            }
        }

        public void Kick(Vector2D direction, float speed, float verticalSpeed = 0f, Player? kicker = null, float spin = 0f, float pitchSpin = 0f, KickType kickType = KickType.Ground)
        {
            if (Owner != null)
            {
                Owner.HasBall = false;
                Owner = null;
            }

            if (kicker != null)
            {
                kicker.HasBall = false;
                kicker.LastPasserId = -1;
                LastToucher = kicker;
                LastTouchTeamId = kicker.TeamId;
            }

            Vector2D dir = direction.LengthSquared() > 0.001f ? direction.Normalized() : Vector2D.UnitX;
            Velocity = dir * speed;
            VerticalVelocity = verticalSpeed;
            Spin3D = new Vector3D(0f, pitchSpin, spin);
            _flightTime = 0f;
            LastKickType = kickType;
            IsDeliberateFootPass = false;
            IsDeflectionOrHeader = false;
            IsKnuckleball = (kickType == KickType.Knuckle) || (speed >= 20.0f && MathF.Abs(spin) <= 0.25f && MathF.Abs(pitchSpin) <= 0.25f);
        }

        public void Kick(Vector2D direction, float speed, float verticalSpeed, Player? kicker, Vector3D spin3D, KickType kickType = KickType.Ground)
        {
            if (Owner != null)
            {
                Owner.HasBall = false;
                Owner = null;
            }

            if (kicker != null)
            {
                kicker.HasBall = false;
                kicker.LastPasserId = -1;
                LastToucher = kicker;
                LastTouchTeamId = kicker.TeamId;
            }

            Vector2D dir = direction.LengthSquared() > 0.001f ? direction.Normalized() : Vector2D.UnitX;
            Velocity = dir * speed;
            VerticalVelocity = verticalSpeed;
            Spin3D = spin3D;
            _flightTime = 0f;
            LastKickType = kickType;
            IsDeliberateFootPass = false;
            IsDeflectionOrHeader = false;
            IsKnuckleball = (kickType == KickType.Knuckle) || (speed >= 20.0f && spin3D.Length() <= 0.25f);
        }

        public void ApplyTouchImpulse(Vector2D direction, float speed, float spin = 0f, float pitchSpin = 0f)
        {
            Vector2D dir = direction.LengthSquared() > 0.001f ? direction.Normalized() : Vector2D.UnitX;
            Velocity = dir * speed;
            Spin3D = new Vector3D(0f, pitchSpin, spin);
        }

        public void ApplyTouchImpulse(Vector2D direction, float speed, Vector3D spin3D)
        {
            Vector2D dir = direction.LengthSquared() > 0.001f ? direction.Normalized() : Vector2D.UnitX;
            Velocity = dir * speed;
            Spin3D = spin3D;
        }

        public void UpdateOwnedPosition(Player carrier)
        {
            if (carrier.DribblePace == DribblePaceState.SprintBurst)
            {
                Vector2D fwd = (carrier.Velocity.LengthSquared() > 0.1f) ? carrier.Velocity.Normalized() : carrier.Facing;
                if (fwd.LengthSquared() < 0.01f) fwd = Vector2D.UnitX;
                float minOffset = PhysicalContactRadius - 0.05f; // 0.485f
                float controlPenalty = ((100.0f - carrier.Attributes.BallControl) / 99.0f) * 0.05f;
                float sprintTouchOffset = MathUtils.Clamp(minOffset + controlPenalty, 0.485f, PhysicalContactRadius);
                carrier.DribbleTouchOffset = fwd * sprintTouchOffset;
            }
            else if (carrier.DribbleTouchOffset.LengthSquared() < 0.001f)
            {
                Vector2D fwd = (carrier.Velocity.LengthSquared() > 0.1f) ? carrier.Velocity.Normalized() : carrier.Facing;
                if (fwd.LengthSquared() < 0.01f) fwd = Vector2D.UnitX;
                carrier.DribbleTouchOffset = fwd * PhysicalContactRadius;
            }

            Position = carrier.Position + carrier.DribbleTouchOffset;
            Velocity = carrier.Velocity;
            Height = 0.0f;
            VerticalVelocity = 0.0f;
            Spin3D = Vector3D.Zero;
            _flightTime = 0.0f;
            ShotFlightTime = 0.0f;
            IsKnuckleball = false;
        }

        public void Update(float dt)
        {
            if (Owner != null)
            {
                if (Owner.GkHoldingInHands)
                {
                    Position = Owner.Position + Owner.Facing * 0.35f;
                    Velocity = Owner.Velocity;
                    Height = 0.95f;
                    VerticalVelocity = 0f;
                    Spin3D = Vector3D.Zero;
                    _flightTime = 0f;
                    IsKnuckleball = false;
                    return;
                }

                Height = 0f;
                VerticalVelocity = 0f;
                Spin3D = Vector3D.Zero;
                _flightTime = 0f;
                ShotFlightTime = 0f;
                IsKnuckleball = false;

                if (Owner.DribblePace == DribblePaceState.SprintBurst)
                {
                    float distToOwner = Position.DistanceTo(Owner.Position);
                    if (distToOwner > 3.20f)
                    {
                        SetOwner(null);
                        return;
                    }

                    if (distToOwner > PhysicalContactRadius + 0.15f)
                    {
                        float dtGroundFriction = MathF.Pow(GroundFriction, dt / 0.02f);
                        Velocity *= dtGroundFriction;
                        Position += Velocity * dt;
                        return;
                    }

                    UpdateOwnedPosition(Owner);
                    return;
                }
                else
                {
                    // Control Reach Check: Drop ownership if ball is separated beyond 2.60m
                    if (Position.DistanceTo(Owner.Position) > 2.60f)
                    {
                        SetOwner(null);
                        return;
                    }

                    // Task T-001 & T-002: Precise Dribble Circumference Adhesion (0.535m)
                    Vector2D touchDir = (Owner.Velocity.LengthSquared() > 0.1f) ? Owner.Velocity.Normalized() : Owner.Facing;
                    if (Owner.DribbleTouchOffset.LengthSquared() > 0.01f)
                    {
                        touchDir = Owner.DribbleTouchOffset.Normalized();
                    }

                    float stickiness = MathUtils.Clamp((Owner.Attributes.BallControl * 0.50f + Owner.Attributes.Dribbling * 0.35f + Owner.Attributes.Composure * 0.15f) / 100f, 0.40f, 0.98f);

                    if (Owner.Velocity.LengthSquared() > 0.1f && Owner.Facing.LengthSquared() > 0.01f)
                    {
                        float dot = MathUtils.Clamp(Owner.Velocity.Normalized().Dot(Owner.Facing.Normalized()), -1f, 1f);
                        if (dot < 0.866f)
                        {
                            float maxSlip = (1.0f - stickiness) * 0.165f;
                            CurrentAdhesionOffset = MathF.Min(0.70f, CurrentAdhesionOffset + maxSlip);
                        }
                    }

                    float decayRate = 12.0f * stickiness;
                    CurrentAdhesionOffset = MathF.Max(PhysicalContactRadius, CurrentAdhesionOffset - decayRate * dt);

                    Position = Owner.Position + touchDir * CurrentAdhesionOffset;
                    Velocity = Owner.Velocity;
                    Height = 0f;
                    VerticalVelocity = 0f;
                    Spin3D = Vector3D.Zero;
                    _flightTime = 0f;
                    IsKnuckleball = false;

                    return;
                }
            }

            Vector2D position = Position;
            Vector2D velocity = Velocity;
            float height = Height;
            float verticalVelocity = VerticalVelocity;
            Vector3D spin3D = Spin3D;
            bool isKnuckleball = IsKnuckleball;
            bool isFullMatchStrike = LastToucher != null || Height > 0.12f;

            StepPhysics(
                ref position,
                ref velocity,
                ref height,
                ref verticalVelocity,
                ref spin3D,
                ref _flightTime,
                ref isKnuckleball,
                ShotFlightTime,
                applyKnuckleFlutter: true,
                isFullMatchStrike: isFullMatchStrike,
                dt: dt);

            Position = position;
            Velocity = velocity;
            Height = height;
            VerticalVelocity = verticalVelocity;
            Spin3D = spin3D;
            IsKnuckleball = isKnuckleball;
        }

        /// <summary>
        /// Single source of truth for 3D ball aerodynamics, drag crisis, Magnus curl/lift,
        /// optional knuckleball flutter, bounce restitution, and rolling ground friction.
        /// </summary>
        public static void StepPhysics(
            ref Vector2D position,
            ref Vector2D velocity,
            ref float height,
            ref float verticalVelocity,
            ref Vector3D spin3D,
            ref float flightTime,
            ref bool isKnuckleball,
            float shotFlightTime = 0f,
            bool applyKnuckleFlutter = false,
            bool isFullMatchStrike = false,
            float dt = 0.02f)
        {
            float speedSq = velocity.LengthSquared();
            bool isAirborne = height > 0f || verticalVelocity > 0f;
            if (speedSq < 1e-8f && !isAirborne)
            {
                velocity = Vector2D.Zero;
                spin3D = Vector3D.Zero;
                flightTime = 0f;
                isKnuckleball = false;
                return;
            }

            if (isAirborne)
            {
                flightTime += dt;
            }
            else
            {
                flightTime = 0f;
                isKnuckleball = false;
            }

            float speed = MathF.Sqrt(speedSq);
            bool isDefaultStep = MathF.Abs(dt - 0.02f) < 1e-5f;
            float dtRatio = isDefaultStep ? 1.0f : (dt / 0.02f);

            // 1. KNUCKLEBALL FLUTTER (Asymmetric boundary layer vortex shedding)
            // Occurs when airborne at high velocity (>= 20.0 m/s) with low spin (<= 0.25 rad/s)
            bool isKnuckleEligible = isAirborne && (speed >= 20.0f) && (MathF.Abs(spin3D.Z) <= 0.25f || spin3D.Length() <= 0.25f || isKnuckleball);
            if (applyKnuckleFlutter && isKnuckleEligible)
            {
                float flutterPhase = flightTime * 26.0f;
                float flutterLatAmp = isFullMatchStrike ? 4.5f : 1.5f;
                float flutterVertAmp = isFullMatchStrike ? 2.5f : 1.5f;

                float latFactor = MathF.Cos(flutterPhase) * 0.72f - MathF.Cos(flutterPhase * 1.68f + 0.5f) * 0.28f;
                float vertFactor = MathF.Sin(flutterPhase * 1.25f + 0.4f) * 0.70f - MathF.Sin(flutterPhase * 2.15f) * 0.30f;

                Vector2D perp = (speed > 0.01f) ? new Vector2D(-velocity.Y, velocity.X).Normalized() : Vector2D.UnitY;
                velocity += perp * (flutterLatAmp * latFactor) * dt;
                verticalVelocity += (flutterVertAmp * vertFactor) * dt;
            }

            // 2. AERODYNAMIC 3D MAGNUS EFFECT (Curve sidespin curl + vertical dip/lift)
            // A. Lateral curl (sidespin / yaw)
            if (MathF.Abs(spin3D.Z) > 0.05f && speed > 3.0f)
            {
                Vector2D perp = new Vector2D(-velocity.Y, velocity.X).Normalized();
                float magnusScale = isKnuckleEligible ? 0.08f : 0.135f;
                velocity += perp * (spin3D.Z * speed * MagnusCoeff * magnusScale) * dt;
            }

            // B. Vertical dip / lift (pitch spin: topspin dip < 0, backspin lift/float > 0)
            if (isAirborne && MathF.Abs(spin3D.Y) > 0.05f && speed > 3.0f)
            {
                float verticalMagnusAcc = spin3D.Y * speed * MagnusCoeff * 0.14f;
                verticalVelocity += verticalMagnusAcc * dt;
            }

            // C. Aerodynamic spin decay
            if (spin3D.LengthSquared() > 0f && (speed > 1.0f || isAirborne))
            {
                float dtSpinDecay = isDefaultStep ? 0.982f : MathF.Pow(0.982f, dtRatio);
                spin3D = spin3D * dtSpinDecay;
                if (spin3D.LengthSquared() < 1e-6f)
                {
                    spin3D = Vector3D.Zero;
                }
            }

            // 3. KINEMATIC INTEGRATION
            position += velocity * dt;

            // 4. VERTICAL INTEGRATION (Z-axis) & VELOCITY-DEPENDENT DRAG CRISIS (Asai Aerodynamics & Power Shots)
            if (isAirborne)
            {
                verticalVelocity -= Gravity * dt;
                height += verticalVelocity * dt;

                float dynamicAirDrag;
                if (speed >= 28.0f)
                {
                    dynamicAirDrag = 0.9965f;
                }
                else if (speed > 21.0f)
                {
                    dynamicAirDrag = 0.9955f;
                }
                else if (speed > 15.5f)
                {
                    dynamicAirDrag = 0.9942f;
                }
                else
                {
                    // Subcritical low-speed chips experience realistic Re-regime sphere drag (~Cd 0.45)
                    dynamicAirDrag = 0.9890f;
                }

                // Gentle bleed only on prolonged > 1.80s floaters (no harsh 0.972 mortar wall)
                if (flightTime > 1.80f)
                {
                    float mildFlightBleed = MathF.Min(0.0020f, (flightTime - 1.80f) * 0.0015f);
                    dynamicAirDrag = MathF.Max(0.9885f, dynamicAirDrag - mildFlightBleed);
                }

                float dtAirDrag = isDefaultStep ? dynamicAirDrag : MathF.Pow(dynamicAirDrag, dtRatio);
                velocity *= dtAirDrag;

                // Ground bounce
                if (height <= 0f)
                {
                    height = 0f;
                    if (MathF.Abs(verticalVelocity) > 1.2f)
                    {
                        verticalVelocity = -verticalVelocity * Restitution;
                        velocity *= (speed > 25.0f ? 0.94f : 0.82f);
                    }
                    else
                    {
                        verticalVelocity = 0f;
                        flightTime = 0f;
                        isKnuckleball = false;
                    }
                }
            }
            else
            {
                float groundFric = (speed >= 28.0f) ? 0.995f : ((speed > 21.0f) ? 0.993f : GroundFriction);
                if (shotFlightTime > 0.72f)
                {
                    float longGroundPenalty = MathF.Min(0.015f, (shotFlightTime - 0.72f) * 0.020f);
                    groundFric = MathF.Max(0.976f, groundFric - longGroundPenalty);
                }
                float dtGroundFriction = isDefaultStep ? groundFric : MathF.Pow(groundFric, dtRatio);
                velocity *= dtGroundFriction;
                if (spin3D.LengthSquared() > 0f)
                {
                    spin3D = spin3D * dtGroundFriction;
                }
                if (velocity.LengthSquared() < 0.01f)
                {
                    velocity = Vector2D.Zero;
                    spin3D = Vector3D.Zero;
                    flightTime = 0f;
                    isKnuckleball = false;
                }
            }
        }
    }
}

namespace Futgol.Engine.Math
{
    using System;
    using System.Runtime.CompilerServices;
    using Futgol.Engine.Math;
    using Futgol.Engine.Pitch;
    public readonly struct Vector3D : IEquatable<Vector3D>
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Z;

        public static readonly Vector3D Zero = new(0f, 0f, 0f);
        public static readonly Vector3D UnitX = new(1f, 0f, 0f);
        public static readonly Vector3D UnitY = new(0f, 1f, 0f);
        public static readonly Vector3D UnitZ = new(0f, 0f, 1f);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector3D(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3D operator +(Vector3D a, Vector3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3D operator -(Vector3D a, Vector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3D operator -(Vector3D v) => new(-v.X, -v.Y, -v.Z);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3D operator *(Vector3D v, float s) => new(v.X * s, v.Y * s, v.Z * s);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3D operator *(float s, Vector3D v) => new(v.X * s, v.Y * s, v.Z * s);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3D operator /(Vector3D v, float s)
        {
            float inv = 1f / s;
            return new Vector3D(v.X * inv, v.Y * inv, v.Z * inv);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool operator ==(Vector3D a, Vector3D b) =>
            MathF.Abs(a.X - b.X) < 1e-5f && MathF.Abs(a.Y - b.Y) < 1e-5f && MathF.Abs(a.Z - b.Z) < 1e-5f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool operator !=(Vector3D a, Vector3D b) => !(a == b);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Length() => MathF.Sqrt(X * X + Y * Y + Z * Z);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float LengthSquared() => X * X + Y * Y + Z * Z;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector3D Normalized()
        {
            float len = Length();
            return len > 1e-6f ? this / len : Zero;
        }

        public bool Equals(Vector3D other) => this == other;
        public override bool Equals(object? obj) => obj is Vector3D other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);
        public override string ToString() => $"({X:F2}, {Y:F2}, {Z:F2})";
    }
}
