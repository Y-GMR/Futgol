namespace Futgol.Engine.Entities
{
    using System;
    using System.Runtime.CompilerServices;
    public enum GoalkeeperArchetype
    {
        TraditionalShotStopper, // Sits deep on the 6-yard box, prioritizes reflex saves and diving reach
        SweeperKeeper           // High-line commander, rushes out to intercept through balls and passes as 11th outfield player
    }

    public class PlayerAttributes
    {
        // ==========================================
        // 1. PACE PILLAR (Outfield)
        // ==========================================
        public float Acceleration { get; set; } = 75f;
        public float SprintSpeed { get; set; } = 75f;
        public float Pace => (Acceleration * 0.45f) + (SprintSpeed * 0.55f);

        public AcceleRateType AcceleRATE
        {
            get
            {
                if (Agility >= 78f && Acceleration >= 78f && (Agility - Strength) >= 12f)
                    return AcceleRateType.Explosive;
                if (Strength >= 78f && SprintSpeed >= 74f && (Strength - Agility) >= 12f)
                    return AcceleRateType.Lengthy;
                return AcceleRateType.Controlled;
            }
        }

        // ==========================================
        // 2. SHOOTING PILLAR
        // ==========================================
        public float AttackingPositioning { get; set; } = 75f;
        public float Finishing { get; set; } = 72f;
        public float ShotPower { get; set; } = 75f;
        public float LongShots { get; set; } = 72f;
        public float Volleys { get; set; } = 70f;
        public float Penalties { get; set; } = 72f;
        public float ShootingOverall => (Finishing * 0.35f) + (ShotPower * 0.25f) + (LongShots * 0.15f) + (AttackingPositioning * 0.15f) + (Volleys * 0.05f) + (Penalties * 0.05f);

        // ==========================================
        // 3. PASSING PILLAR
        // ==========================================
        public float Vision { get; set; } = 75f;
        public float Crossing { get; set; } = 74f;
        public float FreeKickAccuracy { get; set; } = 70f;
        public float ShortPassing { get; set; } = 76f;
        public float LongPassing { get; set; } = 74f;
        public float Curve { get; set; } = 74f;
        public float PassingOverall => (ShortPassing * 0.35f) + (Vision * 0.25f) + (LongPassing * 0.15f) + (Crossing * 0.15f) + (Curve * 0.05f) + (FreeKickAccuracy * 0.05f);

        // ==========================================
        // 4. DRIBBLING PILLAR
        // ==========================================
        public float Agility { get; set; } = 75f;
        public float Balance { get; set; } = 75f;
        public float Reactions { get; set; } = 76f;
        public float BallControl { get; set; } = 76f;
        public float Dribbling { get; set; } = 75f;
        public float Composure { get; set; } = 75f;
        public float DribblingOverall => (Dribbling * 0.35f) + (BallControl * 0.30f) + (Agility * 0.15f) + (Reactions * 0.12f) + (Balance * 0.08f);

        // ==========================================
        // 5. DEFENDING PILLAR
        // ==========================================
        public float Interceptions { get; set; } = 70f;
        public float HeadingAccuracy { get; set; } = 72f;
        public float DefensiveAwareness { get; set; } = 72f;
        public float StandTackle { get; set; } = 72f;
        public float SlideTackle { get; set; } = 68f;
        public float DefendingOverall => (DefensiveAwareness * 0.30f) + (StandTackle * 0.30f) + (Interceptions * 0.20f) + (HeadingAccuracy * 0.10f) + (SlideTackle * 0.10f);

        // ==========================================
        // 6. PHYSICAL PILLAR
        // ==========================================
        public float Jumping { get; set; } = 72f;
        public float Stamina { get; set; } = 80f;
        public float Strength { get; set; } = 72f;
        public float Aggression { get; set; } = 68f;
        public float PhysicalOverall => (Strength * 0.40f) + (Stamina * 0.35f) + (Jumping * 0.25f);

        // ==========================================
        // 7. GOALKEEPER SPECIFIC 6 PILLARS & ARCHETYPES
        // ==========================================
        public bool IsGoalkeeper { get; set; } = false;
        public float GkDiving { get; set; } = 50f;
        public float GkHandling { get; set; } = 50f;
        public float GkKicking { get; set; } = 50f;
        public float GkReflexes { get; set; } = 50f;
        public float GkPositioning { get; set; } = 50f;
        public float GkAcceleration { get; set; } = 50f;
        public float GkSprintSpeed { get; set; } = 50f;
        public float GkSpeed => (GkAcceleration * 0.45f) + (GkSprintSpeed * 0.55f);
        public float GkSweeping { get; set; } = 50f;

        public GoalkeeperArchetype GkArchetype
        {
            get
            {
                if (HasPlayStyle(PlayStyle.RushOut) || GkSweeping >= 72f)
                    return GoalkeeperArchetype.SweeperKeeper;
                return GoalkeeperArchetype.TraditionalShotStopper;
            }
        }

        // Mental & Flair
        public float WorkRate { get; set; } = 75f;
        public float Decisions { get; set; } = 75f;
        public float Flair { get; set; } = 70f;

        // ==========================================
        // 9. MENTALITY PILLAR (Run-009)
        // ==========================================
        public float PressureResistance { get; set; } = 75f;
        public float Determination { get; set; } = 75f;
        public float BigMatchTemperament { get; set; } = 75f;
        public float MentalityOverall =>
            (Composure * 0.25f) +
            (PressureResistance * 0.25f) +
            (Determination * 0.20f) +
            (BigMatchTemperament * 0.15f) +
            (Aggression * 0.15f);
        public float Mentality => MentalityOverall;

        // Biometrics (Run-009)
        public float HeightCm { get; set; } = 180f;
        public float HeightM => HeightCm / 100.0f;

        // ==========================================
        // 8. PSYCHOLOGICAL & PERSONALITY PILLAR (FM-Style)
        // ==========================================
        public float Ego { get; set; } = 50f;               // 0 (completely deferential) to 99 (supreme individualist)
        public float Humbleness { get; set; } = 50f;       // 0 (self-absorbed) to 99 (servant team-player)
        public float SoloPlayTendency { get; set; } = 50f; // 0 to 99: Propensity to carry/dribble rather than recycle pass
        public float Bravery { get; set; } = 70f;          // 0 to 99: Commitment to 50/50 loose balls, aerial duels, slide challenges
        public float Leadership { get; set; } = 65f;       // 0 to 99: Buffs composure of nearby teammates under press
        public float Anticipation { get; set; } = 72f;      // 0 to 99: Prediction tree rollout horizon and early off-ball breaks
        public float Consistency { get; set; } = 75f;       // 0 to 99: Reduces variance in execution error across halves

        /// <summary>
        /// Dynamic Pass Confidence Threshold driving ego vs. humbleness passing lane arbitration.
        /// </summary>
        public float PassConfidenceThreshold => 0.22f + ((Ego - Humbleness) / 100f) * 0.28f;

        // PlayStyles & PlayStyles+
        public PlayStyle PlayStyles { get; set; } = PlayStyle.None;
        public PlayStyle PlayStylesPlus { get; set; } = PlayStyle.None;

        public PlayerAttributes Clone() => (PlayerAttributes)MemberwiseClone();

        // Backwards compatibility helpers
        public float Passing { get => ShortPassing; set => ShortPassing = value; }
        public float Tackling { get => StandTackle; set => StandTackle = value; }
        public float Heading { get => HeadingAccuracy; set => HeadingAccuracy = value; }
        public float Positioning { get => AttackingPositioning; set => AttackingPositioning = value; }
        public float MaxSprintSpeed
        {
            get => GetMaxSprintSpeed();
            set => SprintSpeed = (value > 0f && value <= 15f)
                ? System.Math.Clamp((value - 5.30f) / 3.55f * 99f, 1f, 99f)
                : value;
        }

        public bool HasPlayStyle(PlayStyle style) => (PlayStyles & style) == style || (PlayStylesPlus & style) == style;
        public bool HasPlayStylePlus(PlayStyle style) => (PlayStylesPlus & style) == style;

        // Kinematic Speed & Acceleration Calculations
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetMaxSprintSpeed()
        {
            float speedStat = IsGoalkeeper ? GkSprintSpeed : SprintSpeed;
            float statNorm = System.Math.Clamp(speedStat / 99f, 0f, 1f);
            if (IsGoalkeeper)
            {
                return 5.30f + statNorm * 2.50f;
            }
            float bonus = HasPlayStyle(PlayStyle.Rapid) ? 0.20f : 0f;
            if (HasPlayStylePlus(PlayStyle.Rapid)) bonus += 0.20f;
            return 5.30f + statNorm * 3.55f + bonus;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetMaxAcceleration()
        {
            // Theoretical initial horizontal acceleration A0 (m/s^2) at v = 0 (PMC13551336: 1st Div 7.37 +- 0.64 m/s^2, 2nd Div 7.12)
            float accStat = IsGoalkeeper ? GkAcceleration : Acceleration;
            float statNorm = System.Math.Clamp(accStat / 99f, 0f, 1f);
            float bonus = HasPlayStyle(PlayStyle.QuickStep) ? 0.35f : 0f;
            if (HasPlayStylePlus(PlayStyle.QuickStep)) bonus += 0.35f;
            return 5.05f + statNorm * 3.10f + bonus;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetMaxDeceleration()
        {
            // Horizontal braking capacity (m/s^2) anchored to match DEC MAX (-5.7 to -6.3 m/s^2, PMC7410317 & PMC9474351)
            float decelNorm = System.Math.Clamp((Agility * 0.35f + Strength * 0.35f + Balance * 0.30f) / 99f, 0f, 1f);
            return 4.40f + decelNorm * 1.90f;
        }

        /// <summary>
        /// Evaluates sprint displacement in t seconds along Morin et al. (2021) linear A-S kinematics:
        /// a(v) = A0 * (1 - v / S0), v(t) = S0 - (S0 - v0) * exp(-t / tau) clamped at vMax.
        /// </summary>
        public static float ComputeMorinDistance(float v0, float vMax, float a0, float t)
        {
            if (t <= 0f || vMax <= 0.01f) return 0f;
            float clampedV0 = System.Math.Clamp(v0, 0f, vMax);
            if (clampedV0 >= vMax - 1e-4f) return vMax * t;

            float s0 = MathF.Max(vMax * 1.18f, vMax + 1.00f);
            float tau = s0 / MathF.Max(1.0f, a0);
            float tSat = -tau * MathF.Log((s0 - vMax) / MathF.Max(0.01f, s0 - clampedV0));

            if (t <= tSat)
            {
                return MathF.Max(0f, (s0 * t) - ((s0 - clampedV0) * tau * (1f - MathF.Exp(-t / tau))));
            }

            float dSat = (s0 * tSat) - ((s0 - clampedV0) * tau * (1f - MathF.Exp(-tSat / tau)));
            return MathF.Max(0f, dSat + vMax * (t - tSat));
        }

        /// <summary>
        /// Evaluates arrival time to cover dist along target axis accounting for initial velocity (including braking if vAlong &lt; 0)
        /// and Morin linear A-S acceleration buildup.
        /// </summary>
        public static float ComputeMorinArrivalTime(float vAlong, float vMax, float a0, float dMax, float dist)
        {
            if (dist <= 0.01f || vMax <= 0.01f) return 0f;

            float tBrake = 0f;
            float effDist = dist;
            float vStart = vAlong;

            if (vStart < 0f)
            {
                float safeDecel = MathF.Max(1.0f, dMax);
                tBrake = (-vStart) / safeDecel;
                effDist += 0.5f * (-vStart) * tBrake;
                vStart = 0f;
            }
            else if (vStart >= vMax - 1e-4f)
            {
                return effDist / vMax;
            }

            float s0 = MathF.Max(vMax * 1.18f, vMax + 1.00f);
            float tau = s0 / MathF.Max(1.0f, a0);
            float tSat = -tau * MathF.Log((s0 - vMax) / MathF.Max(0.01f, s0 - vStart));
            float dSat = (s0 * tSat) - ((s0 - vStart) * tau * (1f - MathF.Exp(-tSat / tau)));

            if (effDist >= dSat)
            {
                return tBrake + tSat + ((effDist - dSat) / vMax);
            }

            float lo = 0f;
            float hi = tSat;
            for (int i = 0; i < 10; i++)
            {
                float mid = 0.5f * (lo + hi);
                float dMid = (s0 * mid) - ((s0 - vStart) * tau * (1f - MathF.Exp(-mid / tau)));
                if (dMid < effDist) lo = mid;
                else hi = mid;
            }
            return tBrake + hi;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetTurnRate()
        {
            float bonus = HasPlayStyle(PlayStyle.Technical) ? 3.0f : 0f;
            return 18.0f + (Agility / 99f) * 16.0f + bonus;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetMaxPassSpeed()
        {
            float passStat = IsGoalkeeper ? GkKicking : ShortPassing;
            float bonus = HasPlayStyle(PlayStyle.PingedPass) ? 3.0f : 0f;
            return 12.0f + (passStat / 99f) * 16.0f + bonus;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetMaxShotSpeed()
        {
            return 18.0f + (ShotPower / 99f) * 16.0f + (HasPlayStyle(PlayStyle.PowerShot) ? 4.0f : 0f);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetMaxCrossSpeed()
        {
            return 14.0f + (Crossing / 99f) * 14.0f + (HasPlayStyle(PlayStyle.WhippedCross) ? 3.5f : 0f);
        }

        /// <summary>
        /// Evaluates the complete 29-attribute matrix to produce the GG Role Rating (e.g. Playmaker++ 99.5, Sweeper Keeper++ 97.9).
        /// </summary>
        public float CalculateRoleRating(PlayerRole role, string roleVariant = "Standard")
        {
            float baseRating;

            if (role == PlayerRole.GK)
            {
                baseRating = roleVariant switch
                {
                    "SweeperKeeper" => (GkReflexes * 0.25f) + (GkSweeping * 0.25f) + (GkSpeed * 0.20f) + (GkDiving * 0.15f) + (GkKicking * 0.15f),
                    "BallPlaying"   => (GkKicking * 0.30f) + (ShortPassing * 0.20f) + (GkHandling * 0.20f) + (GkReflexes * 0.15f) + (Vision * 0.15f),
                    _               => (GkReflexes * 0.30f) + (GkHandling * 0.25f) + (GkPositioning * 0.25f) + (GkDiving * 0.20f)
                };
            }
            else
            {
                baseRating = role switch
                {
                    PlayerRole.ST => (Finishing * 0.30f) + (AttackingPositioning * 0.20f) + (ShotPower * 0.15f) + (Pace * 0.15f) + (HeadingAccuracy * 0.10f) + (Dribbling * 0.10f),
                    PlayerRole.RW or PlayerRole.LW => (Pace * 0.30f) + (Dribbling * 0.25f) + (Crossing * 0.15f) + (Finishing * 0.15f) + (Vision * 0.15f),
                    PlayerRole.CAM => (Vision * 0.25f) + (ShortPassing * 0.25f) + (Dribbling * 0.20f) + (Finishing * 0.15f) + (LongShots * 0.15f),
                    PlayerRole.CM => (ShortPassing * 0.20f) + (Vision * 0.20f) + (Stamina * 0.15f) + (StandTackle * 0.15f) + (Dribbling * 0.15f) + (Pace * 0.15f),
                    PlayerRole.DM => (StandTackle * 0.25f) + (Interceptions * 0.25f) + (DefensiveAwareness * 0.20f) + (Strength * 0.15f) + (ShortPassing * 0.15f),
                    PlayerRole.RB or PlayerRole.LB => (Pace * 0.25f) + (StandTackle * 0.25f) + (Crossing * 0.15f) + (Stamina * 0.15f) + (Interceptions * 0.10f) + (DefensiveAwareness * 0.10f),
                    PlayerRole.CB => (DefensiveAwareness * 0.25f) + (StandTackle * 0.25f) + (Strength * 0.20f) + (HeadingAccuracy * 0.15f) + (Interceptions * 0.15f),
                    _ => 75f
                };
            }

            baseRating = (baseRating * 0.88f) + (MentalityOverall * 0.12f);

            if (PlayStylesPlus != PlayStyle.None) baseRating += 1.5f;
            return MathF.Round(MathF.Min(99.9f, baseRating), 1);
        }
    }
}
