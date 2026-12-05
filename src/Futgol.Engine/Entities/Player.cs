namespace Futgol.Engine.Entities
{
    using System;
    using Futgol.Engine.AI;
    using Futgol.Engine.Math;
    using Futgol.Engine.Pitch;
    public enum DribblePaceState
    {
        None,
        Settling,        // Taking first touch, controlled pace (~50% speed)
        Scanning,        // Tempo pause / La Pausa, slowing down to scan (~45% speed)
        Cruising,        // Driving forward into space (~75% speed)
        SprintBurst,     // Explosive knock-on sprint into open space (~105% speed)
        CuttingTakeOn,   // Sharp lateral feint/cut around a closing defender (~80% speed)
        ShieldingTouch,  // Tight shielding touch when pressured (~50% speed, body shields ball)
        BurstCut         // Sudden burst change of direction away from oncoming tackle/press (~95% speed)
    }

    public enum TeamId { Home = 0, Away = 1 }
    public enum PlayerPosition { Striker, Defender, Midfielder, Goalkeeper, Forward, Winger }

    public enum DefensiveMoveState
    {
        None,
        Jockeying,        // Controlled defensive jockey stance matching carrier movement
        SlideTackle,      // Committed sliding tackle along the grass
        RecoveryTackle    // Controlled recovery tackle from behind or flank on trailing run
    }

    public enum GoalkeeperStance : byte
    {
        Mobile = 0,    // Lateral shuffle, base save rate 35% - 65%
        WallMode = 1,  // Planted set stance, base save rate 88% - 95%, 0.60s exit delay
        Diving = 2,    // Explosive kinematic burst (8.0 - 12.0 m/s)
        Prone = 3      // Grounded post-dive recovery (1.00s delay, Speed = 0, passive body rebound)
    }

    public class Player
    {
        public int Id { get; set; }
        public int Number { get; set; }
        public string Name { get; set; }
        private PlayerRole _role;
        public PlayerRole Role
        {
            get => _role;
            set
            {
                _role = value;
                if (_attributes != null) _attributes.IsGoalkeeper = (_role == PlayerRole.GK);
                if (BaseAttributes != null) BaseAttributes.IsGoalkeeper = (_role == PlayerRole.GK);
            }
        }
        public int TeamId { get; set; }
        private PlayerAttributes _attributes = null!;
        public PlayerAttributes Attributes
        {
            get => _attributes;
            set
            {
                _attributes = value ?? new PlayerAttributes();
                _attributes.IsGoalkeeper = (_role == PlayerRole.GK);
            }
        }
        public PlayerAttributes BaseAttributes { get; private set; }
        public string PerMinuteTacticalModSummary { get; set; } = "Baseline (Min 0')";

        // Kinematics & Momentum
        public Vector2D Position { get; set; }
        public Vector2D Velocity { get; set; }
        public Vector2D Acceleration { get; set; }
        public Vector2D Facing { get; set; }
        public Vector2D? DesiredFacing { get; set; } = null;
        private float _heightCm = 180f;
        public float Mass { get; set; } = 75f; // kg
        public float HeightCm
        {
            get => _heightCm;
            set
            {
                _heightCm = value;
                if (Attributes != null) Attributes.HeightCm = value;
            }
        }
        public float HeightM => HeightCm / 100.0f;
        public float BodyLeverageIndex => CalculateBodyLeverageIndex(this);

        public static float CalculateBodyLeverageIndex(Player p)
        {
            float heightLeverage = (p.HeightCm - 160.0f) * 0.35f;
            float strengthLeverage = p.Attributes.Strength * 0.40f;
            float massLeverage = p.Mass * 0.25f;
            float bruiserBonus = p.Attributes.HasPlayStyle(PlayStyle.Bruiser) ? 12.0f : 0.0f;
            return heightLeverage + strengthLeverage + massLeverage + bruiserBonus;
        }

        // Domain 1: Psychological & Pressure State
        public MentalityState MentalityState { get; set; }
        public float DynamicPressureIndex
        {
            get => MentalityState.DynamicPressureIndex;
            set
            {
                var m = MentalityState;
                m.DynamicPressureIndex = value;
                MentalityState = m;
            }
        }
        public float PressureIndex
        {
            get => MentalityState.DynamicPressureIndex;
            set
            {
                var m = MentalityState;
                m.DynamicPressureIndex = value;
                MentalityState = m;
            }
        }
        public float EffectiveComposure { get; set; } = 75f;

        // Domain 3: Dynamic Set-Piece Roles
        public SetPieceAttackingRole SetPieceAttackingRole { get; set; } = SetPieceAttackingRole.None;
        public SetPieceDefendingRole SetPieceDefendingRole { get; set; } = SetPieceDefendingRole.None;

        // Tactical & AI
        public Vector2D HomePosition { get; set; }
        public Vector2D TargetPosition { get; set; }
        public PlayerState State { get; set; } = PlayerState.Idle;
        public bool HasBall { get; set; } = false;
        public bool IsShielding { get; set; } = false;
        public float Energy { get; set; } = 100f; // Combined Stamina Indicator (0-100)
        public float BurstStamina { get; set; } = 100f; // Anaerobic Sprint Battery (0-100, drains in 4-6s all-out sprint)
        public bool IsBurstExhausted { get; set; } = false; // Locks out anaerobic sprinting until BurstStamina recovers >= 15%
        public float MatchStamina { get; set; } = 100f; // 90-Minute Aerobic Endurance (0-100, degrades slowly across 90 min)
        public bool IsSprinting => Velocity.LengthSquared() > 5.8f * 5.8f;
        public float BallControlCooldown { get; set; } = 0f;
        public float ActionCooldown { get; set; } = 0f;

        // Dynamic Dribbling, Pace Modulation & Touches
        public DribblePaceState DribblePace { get; set; } = DribblePaceState.None;
        public DefensiveMoveState DefensiveMove { get; set; } = DefensiveMoveState.None;
        public float DefensiveMoveTimer { get; set; } = 0f;
        public float CarrierHoldTime { get; set; } = 0f;
        public float PlannedHoldDuration { get; set; } = 0f;
        public float TouchCooldown { get; set; } = 0f;
        public Vector2D DribbleTouchOffset { get; set; } = Vector2D.Zero;
        public Vector2D DesiredTouchOffset { get; set; } = Vector2D.Zero;
        public Vector2D HeadGazeDir { get; set; } = Vector2D.Zero;
        public int LastPasserId { get; set; } = -1;
        public bool GkHoldingInHands { get; set; } = false;
        public float GkHandsHoldTimer { get; set; } = 0f;
        public bool GkOutsideBoxHandballPending { get; set; } = false;
        public bool IsClaimingBoxBall { get; set; } = false;
        public int AttackDirection { get; set; } = 0;

        // IFAB Law 12 Disciplinary & Injury State (persisted across half-time; never cleared by positional Reset)
        public int YellowCards { get; set; } = 0;
        public int RedCards { get; set; } = 0;
        public bool IsSentOff { get; set; } = false;
        public bool IsInjured { get; set; } = false;
        public bool IsMinorInjured { get; set; } = false;
        public string InjuryType { get; set; } = string.Empty;
        public bool IsUnavailable => IsSentOff || IsInjured;
        public bool IsExertingWhileFatigued { get; private set; } = false;
        public bool IsLastStepOpposingMomentum { get; private set; } = false;
        public int FoulsCommitted { get; set; } = 0;
        public float FollowThroughDuration { get; set; } = 0f; // Physical follow-through recovery after high-power kick/tackle
        public float TackleStunDuration { get; set; } = 0f;
        public float StunDuration { get => TackleStunDuration; set => TackleStunDuration = value; }
        public float ChallengeCooldown { get; set; } = 0f; // Challenge engagement window against this carrier
        public float ShotCooldown { get; set; } = 0f; // Post-shot awareness cooldown (prevents rapid-fire rebound shots)
        public float BodyBalance { get; set; } = 1.0f; // 0.0 (off balance / recovering) to 1.0 (fully balanced on feet)

        // Domain 1: Sprint Latch State Machine (Run-008 Stubs)
        public bool IsSprintLatched { get; set; } = false;
        public Vector2D SprintLatchTarget { get; set; } = Vector2D.Zero;
        public float SprintLatchTimer { get; set; } = 0f;

        public void ReleaseSprintLatch()
        {
            IsSprintLatched = false;
            SprintLatchTarget = Vector2D.Zero;
            SprintLatchTimer = 0f;
        }

        // Domain 2: Active Off-Ball Alertness & Micro-Shuffling (Run-008 Stubs)
        public bool IsMicroShuffling { get; set; } = false;
        public float MicroScanTimer { get; set; } = 0f;
        public float MicroScanAngleOffset { get; set; } = 0f;

        // Goalkeeper Kinematic Finite State Machine (FSM)
        public GoalkeeperStance GkStance { get; set; } = GoalkeeperStance.Mobile;
        public float WallModeExitTimer { get; set; } = 0f;
        public float ProneRecoveryTimer { get; set; } = 0f;
        public float WallModeDwellTimer { get; set; } = 0f;

        public void EnterWallMode()
        {
            GkStance = GoalkeeperStance.WallMode;
            WallModeDwellTimer = 0f;
            WallModeExitTimer = 0f;
        }

        public void ExitWallMode()
        {
            GkStance = GoalkeeperStance.Mobile;
            WallModeExitTimer = 0.60f;
            WallModeDwellTimer = 0f;
        }

        public void TriggerDive(Vector2D interceptPoint, float maxDiveSpeed)
        {
            GkStance = GoalkeeperStance.Diving;
            TargetPosition = interceptPoint;
            WallModeExitTimer = 0f;
            WallModeDwellTimer = 0f;
        }

        public void EnterProneRecovery()
        {
            GkStance = GoalkeeperStance.Prone;
            ProneRecoveryTimer = 1.00f;
            Velocity = Vector2D.Zero;
            Acceleration = Vector2D.Zero;
            WallModeExitTimer = 0f;
            WallModeDwellTimer = 0f;
        }

        // Coordinate Logging & Positional Context
        public string PosFormatted => $"#{Number} {Name} ({Position.X:F1}m, {Position.Y:F1}m)";
        public string PosRoleFormatted => $"#{Number} {Role} ({Position.X:F1}m, {Position.Y:F1}m)";

        // Cognition & Memory
        public TacticalMemory Memory { get; set; }
        public Futgol.Engine.Entities.Goalkeeper.IGoalkeeperController? GkController { get; set; }

        // Debug & Inspection Telemetry
        public string LastDecisionLog { get; set; } = string.Empty;
        public float LastActionScore { get; set; } = 0f;

        // Domain 2: Visual Breakout Latency Dynamics
        public float VisualBreakoutLatencyTimer { get; set; } = 0f;

        public void TriggerVisualBreakout(bool isPeripheral)
        {
            float baseLatency = 0.16f + ((100.0f - Attributes.Reactions) / 99.0f) * 0.14f;
            if (isPeripheral) baseLatency += 0.08f;
            VisualBreakoutLatencyTimer = baseLatency;
        }

        public void UpdateBreakoutTimer(float dt)
        {
            VisualBreakoutLatencyTimer = MathF.Max(0f, VisualBreakoutLatencyTimer - dt);
        }

        public bool IsInBreakoutLatency() => VisualBreakoutLatencyTimer > 0f;

        public Player() : this(1, 1, "Player", PlayerRole.CM, 0) {}

        public Player(string name, TeamId teamId, PlayerPosition position) : this(1, 1, name, position == PlayerPosition.Striker ? PlayerRole.ST : (position == PlayerPosition.Defender ? PlayerRole.CB : (position == PlayerPosition.Winger ? PlayerRole.LW : PlayerRole.CM)), (int)teamId) {}

        public Player(int id, int number, string name, PlayerRole role, int teamId, PlayerAttributes? attributes = null)
        {
            Id = id;
            Number = number;
            Name = name;
            Role = role;
            TeamId = teamId;
            Attributes = attributes ?? new PlayerAttributes();
            BaseAttributes = Attributes.Clone();
            Memory = new TacticalMemory(this);
            Position = Vector2D.Zero;
            Velocity = Vector2D.Zero;
            Acceleration = Vector2D.Zero;
            Facing = Vector2D.UnitX;
            HomePosition = Vector2D.Zero;
            TargetPosition = Vector2D.Zero;

            _heightCm = (Attributes.HeightCm > 0f) ? Attributes.HeightCm : 180f;
            Attributes.HeightCm = _heightCm;
            Mass = System.Math.Clamp((_heightCm - 100.0f) + (Attributes.Strength - 70.0f) * 0.25f, 64.0f, 98.0f);
            EffectiveComposure = Attributes.Composure;
        }

        public void Reset(Vector2D position, Vector2D facing)
        {
            Position = position;
            Velocity = Vector2D.Zero;
            Acceleration = Vector2D.Zero;
            Facing = facing;
            HomePosition = position;
            TargetPosition = position;
            HasBall = false;
            IsShielding = false;
            State = PlayerState.Idle;
            DribblePace = DribblePaceState.None;
            DefensiveMove = DefensiveMoveState.None;
            DefensiveMoveTimer = 0f;
            LastPasserId = -1;
            CarrierHoldTime = 0f;
            PlannedHoldDuration = 0f;
            TouchCooldown = 0f;
            DribbleTouchOffset = Vector2D.Zero;
            DesiredTouchOffset = Vector2D.Zero;
            HeadGazeDir = facing;
            IsClaimingBoxBall = false;
            BallControlCooldown = 0f;
            ActionCooldown = 0f;
            FollowThroughDuration = 0f;
            ChallengeCooldown = 0f;
            ShotCooldown = 0f;
            BodyBalance = 1.0f;
            IsSprintLatched = false;
            SprintLatchTarget = Vector2D.Zero;
            SprintLatchTimer = 0f;
            IsMicroShuffling = false;
            MicroScanTimer = 0f;
            MicroScanAngleOffset = 0f;
            BurstStamina = MathF.Min(MatchStamina, BurstStamina + 15f);
            IsBurstExhausted = false;
            Energy = MathF.Min(BurstStamina, MatchStamina);
            VisualBreakoutLatencyTimer = 0f;
            GkStance = GoalkeeperStance.Mobile;
            ProneRecoveryTimer = 0f;
            WallModeExitTimer = 0f;
            WallModeDwellTimer = 0f;
            GkHoldingInHands = false;
            GkHandsHoldTimer = 0f;
            GkOutsideBoxHandballPending = false;
        }

        public void ApplyHalfTimeRecovery()
        {
            MatchStamina = MathF.Min(100f, MatchStamina + 18.0f);
            BurstStamina = MatchStamina;
            IsBurstExhausted = false;
            Energy = MatchStamina;
            BodyBalance = 1.0f;
        }

        public void ApplyForce(Vector2D force)
        {
            Acceleration += force;
        }

        /// <summary>
        /// Computes the authoritative cruising dribble speed multiplier based on the player's Dribbling attribute.
        /// Scales linearly from 0.85 (at 0 Dribbling) to 0.97 (at 99 Dribbling).
        /// Replaces the legacy 70%-80% formula and static 0.82f multiplier.
        /// </summary>
        public float GetCruisingDribbleSpeedMultiplier()
        {
            float dribbleStat = System.Math.Clamp(Attributes.Dribbling, 0f, 99f);
            return 0.85f + (dribbleStat / 99.0f) * 0.12f;
        }

        public float GetEffectiveMaxSpeed()
        {
            float baseMax = Attributes.GetMaxSprintSpeed();
            if (Role != PlayerRole.GK && (IsBurstExhausted || BurstStamina <= 0.1f))
            {
                return MathF.Min(baseMax * 0.62f, 5.45f);
            }
            if (DribblePace != DribblePaceState.SprintBurst) return baseMax;
            float sprintDribbleMult = 0.945f + ((Attributes.Dribbling * 0.50f + Attributes.BallControl * 0.50f) / 99.0f) * 0.032f;
            if (Attributes.HasPlayStyle(PlayStyle.Rapid)) sprintDribbleMult += 0.015f;
            if (Attributes.HasPlayStylePlus(PlayStyle.Rapid)) sprintDribbleMult += 0.015f;
            return baseMax * MathF.Min(0.985f, sprintDribbleMult);
        }

        public float GetSprintStaminaDrainRate()
        {
            float baseDrain = 20.0f + ((100.0f - Attributes.Stamina) / 99.0f) * 10.0f;
            return (DribblePace == DribblePaceState.SprintBurst) ? baseDrain * 1.15f : baseDrain;
        }

        /// <summary>
        /// Computes instantaneous non-contact exhaustion injury hazard (events/sec).
        /// Scales strictly monotonically as MatchStamina and BurstStamina deplete under high sprint/reversal load.
        /// </summary>
        public float ComputeExhaustionInjuryHazardPerSecond()
        {
            if (Role == PlayerRole.GK || IsUnavailable || !IsExertingWhileFatigued || MatchStamina >= 60f)
            {
                return 0f;
            }

            float fatigueRatio = System.Math.Clamp((60f - MatchStamina) / 60f, 0f, 1f);
            float burstDepletion = (BurstStamina < 15f) ? (1.0f + ((15f - BurstStamina) / 15f) * 1.4f) : 1.0f;
            float reinjuryEscalation = IsMinorInjured ? 2.4f : 1.0f;
            float durability = (1.35f - (Attributes.Stamina / 99f) * 0.65f) * (Attributes.HasPlayStyle(PlayStyle.Relentless) ? 0.70f : 1.0f);
            float codLoad = IsLastStepOpposingMomentum ? 1.65f : 1.0f;
            return 0.00009f * (fatigueRatio * fatigueRatio) * burstDepletion * reinjuryEscalation * durability * codLoad;
        }

        public void UpdateKinematics(float dt, float matchEnduranceScale = 1.0f)
        {
            if (IsUnavailable)
            {
                Velocity = Vector2D.Zero;
                Acceleration = Vector2D.Zero;
                HasBall = false;
                GkHoldingInHands = false;
                IsSprintLatched = false;
                IsMicroShuffling = false;
                IsExertingWhileFatigued = false;
                IsLastStepOpposingMomentum = false;
                State = PlayerState.Idle;
                return;
            }

            // Grounded prone recovery locks velocity to zero for 1.0s (AC-2.3)
            if (ProneRecoveryTimer > 0f)
            {
                ProneRecoveryTimer = MathF.Max(0f, ProneRecoveryTimer - dt);
                Velocity = Vector2D.Zero;
                Acceleration = Vector2D.Zero;
                if (ProneRecoveryTimer <= 0.001f)
                {
                    ProneRecoveryTimer = 0f;
                    GkStance = GoalkeeperStance.Mobile;
                }
                return;
            }

            // Wall Mode inertial exit delay clamps speed to walking pace <= 1.50 m/s (AC-2.2)
            if (WallModeExitTimer > 0f)
            {
                if (State == PlayerState.ChasingBall || DribblePace == DribblePaceState.SprintBurst)
                {
                    WallModeExitTimer = 0f;
                }
                else
                {
                    WallModeExitTimer = MathF.Max(0f, WallModeExitTimer - dt);
                    if (GkStance != GoalkeeperStance.Diving && Velocity.Length() > 1.50f)
                    {
                        Velocity = Velocity.Normalized() * 1.50f;
                    }
                }
            }

            // Cooldown and balance recovery ticks
            if (TouchCooldown > 0f) TouchCooldown = MathF.Max(0f, TouchCooldown - dt);
            if (BallControlCooldown > 0f) BallControlCooldown = MathF.Max(0f, BallControlCooldown - dt);
            if (ActionCooldown > 0f) ActionCooldown = MathF.Max(0f, ActionCooldown - dt);
            if (FollowThroughDuration > 0f) FollowThroughDuration = MathF.Max(0f, FollowThroughDuration - dt);
            if (ChallengeCooldown > 0f) ChallengeCooldown = MathF.Max(0f, ChallengeCooldown - dt);
            if (ShotCooldown > 0f) ShotCooldown = MathF.Max(0f, ShotCooldown - dt);
            UpdateBreakoutTimer(dt);

            // Periodic head-on-a-swivel micro-scan during off-ball scanning (including GK box awareness)
            MicroScanTimer += dt;
            if (Role == PlayerRole.GK && !HasBall && GkStance != GoalkeeperStance.Diving && GkStance != GoalkeeperStance.Prone && !IsSprinting)
            {
                float scanSkill = (Attributes.Vision * 0.50f + Attributes.Anticipation * 0.50f) / 99f;
                float scanPeriod = 1.85f - scanSkill * 0.60f;
                float cyclePos = (MicroScanTimer % scanPeriod) / scanPeriod;
                int cycleIdx = (int)(MicroScanTimer / scanPeriod);
                float side = (cycleIdx % 2 == 0) ? 1f : -1f;
                float maxAngle = 0.34f + (Attributes.Vision / 99f) * 0.21f;
                MicroScanAngleOffset = side * maxAngle * MathF.Sin(cyclePos * MathF.PI);
            }
            else if (!HasBall && Role != PlayerRole.GK && State != PlayerState.ChasingBall && !IsSprinting)
            {
                float scanSkill = (Attributes.Vision * 0.5f + Attributes.Anticipation * 0.5f) / 99f;
                float scanPeriod = 2.60f - scanSkill * 1.10f;
                float cyclePos = (MicroScanTimer % scanPeriod) / scanPeriod;
                if (cyclePos < 0.28f)
                {
                    int cycleIdx = (int)(MicroScanTimer / scanPeriod);
                    float side = (cycleIdx % 2 == 0) ? 1f : -1f;
                    float maxAngle = 0.52f + (Attributes.Vision / 99f) * 0.30f;
                    MicroScanAngleOffset = side * maxAngle * MathF.Sin((cyclePos / 0.28f) * MathF.PI);
                }
                else
                {
                    MicroScanAngleOffset *= MathF.Max(0f, 1f - dt * 10f);
                }
            }
            else
            {
                MicroScanAngleOffset *= MathF.Max(0f, 1f - dt * 12f);
            }
            if (DefensiveMoveTimer > 0f)
            {
                DefensiveMoveTimer = MathF.Max(0f, DefensiveMoveTimer - dt);
                if (DefensiveMoveTimer <= 0f && DefensiveMove != DefensiveMoveState.Jockeying)
                {
                    DefensiveMove = DefensiveMoveState.None;
                }
            }
            else if (DefensiveMove == DefensiveMoveState.RecoveryTackle)
            {
                DefensiveMove = DefensiveMoveState.None;
            }
            if ((DefensiveMove == DefensiveMoveState.Jockeying || DefensiveMove == DefensiveMoveState.RecoveryTackle) &&
                (HasBall || State == PlayerState.ChasingBall || DribblePace == DribblePaceState.SprintBurst || IsSprintLatched))
            {
                DefensiveMove = DefensiveMoveState.None;
            }
            if (BodyBalance < 1.0f) BodyBalance = MathF.Min(1.0f, BodyBalance + (Attributes.Balance / 100f) * dt * 1.45f);

            if (GkHoldingInHands)
            {
                GkHandsHoldTimer += dt;
                int ownBoxSide = (AttackDirection != 0) ? -AttackDirection : ((TeamId == 0) ? -1 : 1);
                bool insidePenaltyArea = PitchDimensions.IsInsidePenaltyArea(Position, ownBoxSide);
                if (!insidePenaltyArea)
                {
                    // IFAB Law 12: carrying the ball in hands outside the 18-yard box triggers a foul + sanction
                    GkHoldingInHands = false;
                    HasBall = false;
                    GkOutsideBoxHandballPending = true;
                }
                else if (GkHandsHoldTimer > 5.8f)
                {
                    GkHoldingInHands = false; // drop to feet (enforces IFAB Law 12 6-second rule inside box)
                }
            }

            // 1. FIFA DUAL-POOL STAMINA MECHANICS (Per-Player Dynamic Energy & Endurance)
            float currentSpeed = Velocity.Length();
            float maxPossibleSpeed = Attributes.GetMaxSprintSpeed();
            bool isHighIntensitySprint = currentSpeed > maxPossibleSpeed * 0.70f;

            float relentlessDamping = Attributes.HasPlayStyle(PlayStyle.Relentless) ? 0.50f : 1.0f;
            float staminaStatFactor = (100f - Attributes.Stamina) / 99f; // 0.0 (beast) to 1.0 (unfit)

            if (Role == PlayerRole.GK)
            {
                // Goalkeepers do not drain match stamina while standing/patrolling the box
                if (isHighIntensitySprint)
                {
                    BurstStamina = MathF.Max(0f, BurstStamina - 20.0f * dt);
                }
                else
                {
                    BurstStamina = MathF.Min(100f, BurstStamina + 25.0f * dt);
                }
                MatchStamina = 100f; // GK maintains 100% match endurance
            }
            else
            {
                float accelLenSq = Acceleration.LengthSquared();
                float alignDot = 1.0f;
                bool isOpposingMomentum = false;
                // Reversing momentum at high effort triggers eccentric braking + propulsive re-acceleration cost
                // (Harper PMC9474351, Hader PMC4773143, Zamparo/Osgnach PMC7766422: ~1.7-2.0x straight sprint cost).
                // Strictly requires >~87 deg directional opposition and forceful acceleration (> 3.7 m/s^2) so normal match curves do not bleed BurstStamina.
                if (Role != PlayerRole.GK && currentSpeed > 2.20f && accelLenSq > 14.0f)
                {
                    Vector2D velDir = Velocity / currentSpeed;
                    Vector2D steerDir = Acceleration / MathF.Sqrt(accelLenSq);
                    alignDot = MathUtils.Clamp(velDir.Dot(steerDir), -1f, 1f);
                    isOpposingMomentum = alignDot < 0.05f;
                }

                float exertionSpeedGate = maxPossibleSpeed * (IsMinorInjured ? 0.50f : 0.65f);
                bool isHighEffortSprint = currentSpeed > exertionSpeedGate
                    || (DribblePace == DribblePaceState.SprintBurst && (currentSpeed > 1.2f || accelLenSq > 1.0f))
                    || (Role != PlayerRole.GK && currentSpeed > 5.20f && accelLenSq > 14.0f && alignDot < 0.15f);
                bool isRedlineExhaustedChase = (IsBurstExhausted || BurstStamina <= 0.1f)
                    && (State == PlayerState.ChasingBall || DribblePace == DribblePaceState.SprintBurst)
                    && (currentSpeed > 2.8f || accelLenSq > 6.0f);
                float aerobicScale = (matchEnduranceScale > 1.01f) ? (matchEnduranceScale * 3.6f) : 1.0f;
                float lateMatchPacing = (matchEnduranceScale > 1.01f)
                    ? ((MatchStamina < 42f) ? 0.01f : ((MatchStamina < 50f) ? 0.05f : ((MatchStamina < 60f) ? 0.30f : 1.0f)))
                    : 1.0f;
                if (isHighEffortSprint || isRedlineExhaustedChase) // High-Intensity Sprint & maximal sprint/reversal effort
                {
                    if (BurstStamina > 0f)
                    {
                        // Burst energy drains over ~8-9s of continuous off-ball max effort (ball-carrying sprint dribble drains faster)
                        float burstDrain = (11.5f + staminaStatFactor * 6.5f) * relentlessDamping;
                        if (HasBall && (DribblePace == DribblePaceState.SprintBurst || currentSpeed > maxPossibleSpeed * 0.65f))
                        {
                            burstDrain *= 1.65f;
                        }
                        BurstStamina = MathF.Max(0f, BurstStamina - burstDrain * dt);
                    }

                    // High-intensity sprints chip away at the overall MatchStamina cap
                    float matchDrain = (0.16f + staminaStatFactor * 0.21f) * relentlessDamping * matchEnduranceScale * lateMatchPacing;
                    MatchStamina = MathF.Max(0f, MatchStamina - matchDrain * dt);
                }
                else if (currentSpeed < 2.5f && !isOpposingMomentum && accelLenSq < 9.0f) // Walking / Catching breath / Static marking (not reversing/pushing hard)
                {
                    // Steady burst recovery when walking or standing (~6-8s for full recovery)
                    float burstRecovery = (13.0f + (Attributes.Stamina / 99f) * 8.0f) * (Attributes.HasPlayStyle(PlayStyle.Relentless) ? 1.35f : 1.0f);
                    if (Attributes.BigMatchTemperament >= 80f)
                    {
                        burstRecovery *= 1.12f;
                    }
                    BurstStamina = MathF.Min(MatchStamina, BurstStamina + burstRecovery * dt);

                    // Aerobic match stamina baseline drain during low-intensity walking
                    float baselineDrain = (0.009f + staminaStatFactor * 0.006f) * relentlessDamping * aerobicScale * lateMatchPacing;
                    MatchStamina = MathF.Max(0f, MatchStamina - baselineDrain * dt);
                }
                else // Tactical Jogging / Striding pace (2.5m/s - 65% sprint)
                {
                    if (currentSpeed < 4.2f && !isOpposingMomentum)
                    {
                        // Light aerobic jog restores PCr/burst reserves cleanly
                        BurstStamina = MathF.Min(MatchStamina, BurstStamina + 6.0f * dt);
                    }
                    else if (currentSpeed <= 5.55f && !isOpposingMomentum)
                    {
                        // Sub-sprint aerobic striding gently replenishes burst battery instead of trapping exhausted players at 0%
                        BurstStamina = MathF.Min(MatchStamina, BurstStamina + 2.5f * dt);
                    }
                    else
                    {
                        float jogDrain = (0.7f + staminaStatFactor * 1.0f) * relentlessDamping;
                        BurstStamina = MathF.Max(0f, BurstStamina - jogDrain * dt);
                    }

                    float speedFraction = System.Math.Clamp((currentSpeed - 2.5f) / MathF.Max(1.0f, maxPossibleSpeed * 0.65f - 2.5f), 0f, 1f);
                    float matchJogDrain = (0.012f + speedFraction * 0.012f + staminaStatFactor * 0.010f) * relentlessDamping * aerobicScale * lateMatchPacing;
                    MatchStamina = MathF.Max(0f, MatchStamina - matchJogDrain * dt);
                }

                // Proportional metabolic & eccentric neuromuscular fatigue penalty for forceful directional reversals
                // Micro-shuffling is handled in the `if (IsMicroShuffling)` branch above so positioning footwork stays aerobically neutral.
                if (isOpposingMomentum)
                {
                    float opposition = (0.05f - alignDot) / 1.05f;
                    float intensity = (alignDot < -0.25f)
                        ? MathUtils.Clamp(0.42f + (currentSpeed - 1.50f) / 7.50f, 0.42f, 1.15f)
                        : MathUtils.Clamp((currentSpeed - 1.50f) / 5.30f, 0.18f, 1.15f);
                    float codPenaltyFactor = opposition * opposition * intensity;
                    float codBurstDrain = codPenaltyFactor * (44.0f + staminaStatFactor * 16.0f) * relentlessDamping;
                    float codMatchDrain = codPenaltyFactor * (0.06f + staminaStatFactor * 0.05f) * relentlessDamping * matchEnduranceScale * lateMatchPacing;
                    BurstStamina = MathF.Max(0f, BurstStamina - codBurstDrain * dt);
                    MatchStamina = MathF.Max(0f, MatchStamina - codMatchDrain * dt);
                }

                IsLastStepOpposingMomentum = isOpposingMomentum;
                IsExertingWhileFatigued = (MatchStamina < 60f) && (isHighEffortSprint || isOpposingMomentum || isRedlineExhaustedChase);
            }

            if (Role != PlayerRole.GK)
            {
                if (BurstStamina <= 0.1f)
                {
                    IsBurstExhausted = true;
                }
                else if (IsBurstExhausted && BurstStamina >= 15.0f)
                {
                    IsBurstExhausted = false;
                }
            }
            else
            {
                IsBurstExhausted = false;
            }

            Energy = BurstStamina;

            // Minor injuries/knocks restrict player away from explosive SprintBurst and damp top speed
            if (IsMinorInjured && DribblePace == DribblePaceState.SprintBurst)
            {
                DribblePace = DribblePaceState.Cruising;
            }

            // Dynamic fatigue & minor-injury penalty on kinematics
            bool burstLocked = Role != PlayerRole.GK && (IsBurstExhausted || BurstStamina <= 0.1f);
            float burstMultiplier = burstLocked
                ? 0.62f
                : ((BurstStamina >= 15f) ? 1.0f : (0.82f + 0.18f * (BurstStamina / 15f)));
            float matchMultiplier = 0.78f + 0.22f * (MatchStamina / 100f);
            float injurySpeedFactor = IsMinorInjured ? 0.80f : 1.0f;
            float staminaSpeedMultiplier = burstMultiplier * matchMultiplier * injurySpeedFactor;

            float balanceRecoveryFactor = 0.55f + 0.45f * BodyBalance;
            float followThroughPenalty = (FollowThroughDuration > 0f) ? 0.50f : 1.0f;
            float maxSpeed = maxPossibleSpeed * staminaSpeedMultiplier * balanceRecoveryFactor * followThroughPenalty;
            float staminaAccFactor = (State == PlayerState.ChasingBall)
                ? (0.94f + 0.06f * (BurstStamina / 100f))
                : ((IsSprintLatched || DribblePace == DribblePaceState.SprintBurst)
                    ? (0.84f + 0.16f * (BurstStamina / 100f))
                    : (0.72f + 0.28f * (BurstStamina / 100f)));
            float maxAcc = Attributes.GetMaxAcceleration() * staminaAccFactor * balanceRecoveryFactor * followThroughPenalty * injurySpeedFactor;

            if (burstLocked)
            {
                if (DribblePace == DribblePaceState.SprintBurst)
                {
                    DribblePace = DribblePaceState.Cruising;
                }
                float exhaustedCap = MathF.Min(5.45f, maxPossibleSpeed * 0.62f) * matchMultiplier * injurySpeedFactor * followThroughPenalty;
                maxSpeed = MathF.Min(maxSpeed, exhaustedCap);
                maxAcc *= 0.72f;
            }

            if (IsMicroShuffling)
            {
                maxSpeed = MathF.Min(maxSpeed, 2.20f);
            }

            if (GkStance == GoalkeeperStance.Diving)
            {
                maxSpeed = MathF.Max(maxSpeed, 8.0f + (Attributes.GkDiving / 99f) * 4.0f);
                maxAcc = MathF.Max(maxAcc, 25.0f + (Attributes.GkDiving / 99f) * 15.0f);
            }

            // 2. AcceleRATE ARCHETYPE KINEMATICS & DRIBBLING PACE DYNAMICS
            switch (Attributes.AcceleRATE)
            {
                case AcceleRateType.Explosive:
                    // Explosive: sharper initial push-off at low speed, slight taper near top speed
                    if (currentSpeed < maxSpeed * 0.45f) maxAcc *= 1.07f;
                    else if (currentSpeed > maxSpeed * 0.70f) maxAcc *= 0.95f;
                    break;
                case AcceleRateType.Lengthy:
                    // Lengthy: steadier start, stronger top-end sustain
                    if (currentSpeed < maxSpeed * 0.40f) maxAcc *= 0.94f;
                    else if (currentSpeed > maxSpeed * 0.60f) maxSpeed *= 1.03f;
                    break;
            }

            if (HasBall)
            {
                Vector2D desiredTouch;
                if (DribblePace == DribblePaceState.SprintBurst)
                {
                    // Controlled sprint dribble: 94.5% - 98.5% max sprint speed (slight dribble penalty relative to unencumbered sprinters)
                    float sprintDribbleMult = 0.945f + ((Attributes.Dribbling * 0.50f + Attributes.BallControl * 0.50f) / 99.0f) * 0.032f;
                    if (Attributes.HasPlayStyle(PlayStyle.Rapid)) sprintDribbleMult += 0.015f;
                    if (Attributes.HasPlayStylePlus(PlayStyle.Rapid)) sprintDribbleMult += 0.015f;
                    sprintDribbleMult = MathF.Min(0.985f, sprintDribbleMult);
                    maxSpeed *= sprintDribbleMult;

                    Vector2D fwd = (DesiredTouchOffset.LengthSquared() > 0.01f)
                        ? DesiredTouchOffset.Normalized()
                        : ((Velocity.LengthSquared() > 0.1f) ? Velocity.Normalized() : Facing);
                    float sprintTouchOffset = Ball.PhysicalContactRadius - 0.05f + ((100f - Attributes.BallControl) / 99f) * 0.05f;
                    sprintTouchOffset = System.Math.Clamp(sprintTouchOffset, 0.485f, Ball.PhysicalContactRadius);
                    desiredTouch = fwd * sprintTouchOffset;
                }
                else if (IsShielding || DribblePace == DribblePaceState.ShieldingTouch)
                {
                    // Tight shielding touch under pressure: controlled pace (~52% speed), ball held tight to body
                    maxSpeed *= 0.52f;
                    Vector2D shieldDir = (DesiredTouchOffset.LengthSquared() > 0.01f)
                        ? DesiredTouchOffset.Normalized()
                        : ((DribbleTouchOffset.LengthSquared() > 0.01f) ? DribbleTouchOffset.Normalized() : Facing);
                    desiredTouch = shieldDir * Ball.PhysicalContactRadius;
                }
                else if (DribblePace == DribblePaceState.BurstCut)
                {
                    // Sudden burst change of direction: explosive pace (~96% speed), quick lateral/diagonal deflection
                    maxSpeed *= 0.96f;
                    Vector2D cutDir = (DesiredTouchOffset.LengthSquared() > 0.01f)
                        ? DesiredTouchOffset.Normalized()
                        : ((DribbleTouchOffset.LengthSquared() > 0.01f) ? DribbleTouchOffset.Normalized() : Facing);
                    desiredTouch = cutDir * Ball.PhysicalContactRadius;
                }
                else
                {
                    // Controlled cruising dribble: 85% - 97% max sprint speed
                    maxSpeed *= GetCruisingDribbleSpeedMultiplier();
                    Vector2D fwd = (DesiredTouchOffset.LengthSquared() > 0.01f)
                        ? DesiredTouchOffset.Normalized()
                        : ((Velocity.LengthSquared() > 0.1f) ? Velocity.Normalized() : Facing);
                    desiredTouch = fwd * Ball.PhysicalContactRadius;
                }

                // Smoothly orbit ball around carrier circumference instead of teleporting side-to-side across body
                if (DribbleTouchOffset.LengthSquared() < 0.01f)
                {
                    DribbleTouchOffset = desiredTouch;
                }
                else
                {
                    float curLen = DribbleTouchOffset.Length();
                    float tgtLen = desiredTouch.Length();
                    Vector2D curDir = DribbleTouchOffset / curLen;
                    Vector2D tgtDir = (tgtLen > 0.01f) ? (desiredTouch / tgtLen) : curDir;
                    float curAng = MathF.Atan2(curDir.Y, curDir.X);
                    float tgtAng = MathF.Atan2(tgtDir.Y, tgtDir.X);
                    float angDiff = MathUtils.NormalizeAngle(tgtAng - curAng);
                    float orbitSkill = (Attributes.Dribbling * 0.50f + Attributes.Agility * 0.50f) / 99f;
                    float maxOrbitStep = (11.0f + orbitSkill * 4.5f) * dt;
                    float step = MathUtils.Clamp(angDiff, -maxOrbitStep, maxOrbitStep);
                    float newAng = curAng + step;
                    float blendedLen = MathF.Min(curLen + (tgtLen - curLen) * MathF.Min(1.0f, 14.0f * dt), Ball.PhysicalContactRadius - 0.0002f);
                    DribbleTouchOffset = new Vector2D(MathF.Cos(newAng), MathF.Sin(newAng)) * blendedLen;
                }
            }
            else
            {
                // Defensive move kinematics: jockeying agility, sliding deceleration, recovery hook
                if (DefensiveMove == DefensiveMoveState.Jockeying)
                {
                    maxSpeed = MathF.Min(maxSpeed, 4.2f);
                    maxAcc *= 1.25f;
                    BodyBalance = MathF.Min(1.0f, BodyBalance + dt * 1.5f);
                }
                else if (DefensiveMove == DefensiveMoveState.SlideTackle)
                {
                    float slideDrag = MathF.Pow(0.88f, dt / 0.02f);
                    Velocity *= slideDrag;
                }
                else if (DefensiveMove == DefensiveMoveState.RecoveryTackle)
                {
                    maxAcc *= 1.15f;
                }
            }

            // 3. HUMAN BIOMECHANICAL OMNIDIRECTIONAL FOOTWORK (x+, x-, y+, y-) & A-S PROPULSION / BRAKING
            float speedNow = Velocity.Length();
            float staminaBrakeFactor = (0.78f + 0.22f * (BurstStamina / 100f)) * balanceRecoveryFactor * followThroughPenalty;
            float maxDecel = Attributes.GetMaxDeceleration() * staminaBrakeFactor;
            float agilityNorm = System.Math.Clamp((Attributes.Agility * 0.55f + Attributes.Balance * 0.45f) / 99f, 0f, 1f);
            float highSpeedLatCap = 8.40f + agilityNorm * 3.40f;
            float lowSpeedPlantBonus = 7.20f * (1.0f - System.Math.Clamp((speedNow - 2.6f) / 5.4f, 0f, 1f));
            float maxLatAccel = (highSpeedLatCap + lowSpeedPlantBonus) * staminaBrakeFactor;
            bool isHardBrakingPlant = false;

            if (GkStance == GoalkeeperStance.Diving)
            {
                Acceleration = Acceleration.ClampMagnitude(maxAcc);
            }
            else if (Acceleration.LengthSquared() > 0.04f)
            {
                if (speedNow <= 0.05f || (speedNow <= 0.15f && Acceleration.Dot(Velocity) >= 0f))
                {
                    // Standing push-off (or accelerating from near-rest): omnidirectional A0 horizontal step-off in any 2D direction
                    Acceleration = Acceleration.ClampMagnitude(maxAcc);
                }
                else
                {
                    Vector2D vHat = Velocity / speedNow;
                    float accAlong = Acceleration.Dot(vHat);
                    Vector2D accLatVec = Acceleration - vHat * accAlong;
                    float accLatMag = accLatVec.Length();

                    // Morin A-S linear decay on forward propulsion; Harper/LaLiga eccentric braking cap on decel
                    float s0 = MathF.Max(maxSpeed * 1.18f, maxSpeed + 1.00f);
                    float forwardCap = maxAcc * MathF.Max(0.10f, 1.0f - (speedNow / s0));
                    bool carrierSharpBrakeWrap = false;
                    if (HasBall && TargetPosition != Vector2D.Zero && speedNow > 1.8f)
                    {
                        Vector2D toTgt = TargetPosition - Position;
                        if (toTgt.LengthSquared() > 0.12f)
                        {
                            Vector2D tgtDir = toTgt.Normalized();
                            if (vHat.Dot(tgtDir) < 0.25f)
                            {
                                carrierSharpBrakeWrap = true;
                            }
                            if (DribbleTouchOffset.LengthSquared() > 0.01f)
                            {
                                float curBallAng = MathF.Atan2(DribbleTouchOffset.Y, DribbleTouchOffset.X);
                                float tgtBallAng = MathF.Atan2(tgtDir.Y, tgtDir.X);
                                if (MathF.Abs(MathUtils.NormalizeAngle(tgtBallAng - curBallAng)) > 0.70f && speedNow < 3.6f)
                                {
                                    // Hold acceleration briefly until orbital wrap carries ball onto new exit foot
                                    forwardCap *= 0.28f;
                                }
                            }
                        }
                    }
                    if (DesiredFacing.HasValue
                        && State != PlayerState.ChasingBall
                        && !IsSprintLatched
                        && DribblePace != DribblePaceState.SprintBurst
                        && Facing.LengthSquared() > 0.01f)
                    {
                        float moveFaceDot = Facing.Normalized().Dot(vHat);
                        if (moveFaceDot < -0.20f)
                        {
                            // Free lateral/diagonal stepping; mild biomechanical throttle only on near-reverse backpedal
                            forwardCap *= (0.86f + 0.14f * ((1f + moveFaceDot) / 0.80f));
                        }
                    }

                    float clampedAlong = (accAlong >= 0f)
                        ? MathF.Min(accAlong, forwardCap)
                        : MathF.Max(accAlong, -(carrierSharpBrakeWrap ? maxDecel * 1.15f : maxDecel));
                    isHardBrakingPlant = (clampedAlong < -1.0f);

                    float activeLatCap = (speedNow <= 6.20f) ? MathF.Max(maxLatAccel, maxAcc * 1.65f) : maxLatAccel;
                    float clampedLatMag = MathF.Min(accLatMag, activeLatCap);
                    if (carrierSharpBrakeWrap)
                    {
                        // Decel-chop in place instead of driving a wide car-like U-turn arc while holding the ball
                        clampedLatMag *= 0.22f;
                    }
                    else if (accAlong < -maxDecel && accLatMag > 1e-4f)
                    {
                        // Preserve braking direction ratio on near-180 reversals instead of saturating lateral force into a wide car U-turn
                        float brakeRatio = MathF.Max(0.12f, maxDecel / (-accAlong));
                        clampedLatMag = MathF.Min(clampedLatMag, accLatMag * brakeRatio);
                    }
                    Vector2D clampedLat = (accLatMag > 1e-5f) ? (accLatVec * (clampedLatMag / accLatMag)) : Vector2D.Zero;

                    if (speedNow > 6.20f)
                    {
                        if (clampedAlong >= 0f)
                        {
                            // At full forward sprint propulsion, share cleat traction between push and lateral carve
                            float normLong = clampedAlong / MathF.Max(0.25f, forwardCap);
                            float normLat = clampedLatMag / MathF.Max(0.25f, maxLatAccel);
                            float coneSq = (normLong * normLong) + (normLat * normLat);
                            if (coneSq > 1.0f)
                            {
                                float invScale = 1.0f / MathF.Sqrt(coneSq);
                                clampedAlong *= invScale;
                                clampedLat *= invScale;
                            }
                        }
                        else
                        {
                            // Human cut-step braking: plant foot to brake forward momentum cleanly without vehicle arc
                            clampedLat *= 0.85f;
                        }
                    }

                    Acceleration = (vHat * clampedAlong) + clampedLat;
                }
            }
            else
            {
                // Natural human unforced braking deceleration (<= 0.72 * maxDecel, ~3.8-4.5 m/s^2)
                if (speedNow > 0.001f && DribblePace != DribblePaceState.SprintBurst && !IsSprintLatched)
                {
                    float coastDecel = MathF.Min(speedNow / dt, maxDecel * 0.72f);
                    Acceleration = -(Velocity / speedNow) * coastDecel;
                }
                else
                {
                    Acceleration = Vector2D.Zero;
                }
            }

            Velocity += Acceleration * dt;
            if (DesiredFacing.HasValue
                && State != PlayerState.ChasingBall
                && !IsSprintLatched
                && DribblePace != DribblePaceState.SprintBurst)
            {
                float moveSpeedPost = Velocity.Length();
                if (moveSpeedPost > 0.25f && Facing.LengthSquared() > 0.01f)
                {
                    float faceDot = Facing.Normalized().Dot(Velocity / moveSpeedPost);
                    float directionalFactor = (faceDot >= 0f)
                        ? (0.94f + 0.06f * faceDot)
                        : (0.86f + 0.08f * (1f + faceDot));
                    maxSpeed = MathF.Min(maxSpeed, maxSpeed * directionalFactor);
                }
            }
            Velocity = Velocity.ClampMagnitude(maxSpeed);
            if (WallModeExitTimer > 0f && GkStance != GoalkeeperStance.Diving && State != PlayerState.ChasingBall && DribblePace != DribblePaceState.SprintBurst && Velocity.Length() > 1.50f)
            {
                Velocity = Velocity.Normalized() * 1.50f;
            }
            if (IsMicroShuffling && Velocity.Length() > 1.20f)
            {
                Velocity = Velocity.Normalized() * 1.20f;
            }

            Position += Velocity * dt;
            // Genuine momentum carries players up to touchline runoff (-2.2m past chalk) instead of hitting an invisible wall inside bounds
            Position = PitchDimensions.ClampToPitch(Position, -2.2f);
            if (!HasBall && !PitchDimensions.IsInsidePitch(Position, 0.25f))
            {
                Velocity *= MathF.Pow(0.92f, dt / 0.02f);
            }

            Acceleration = Vector2D.Zero;

            // 4. AGILE ANGULAR TURNING (Fast, snappy head & body re-orientation)
            Vector2D desiredFacing = DesiredFacing ?? (Velocity.LengthSquared() > 0.1f ? Velocity.Normalized() : Facing);
            if (desiredFacing.LengthSquared() > 0.01f)
            {
                float currentAngle = MathF.Atan2(Facing.Y, Facing.X);
                float targetAngle = MathF.Atan2(desiredFacing.Y, desiredFacing.X);
                float angleDiff = MathUtils.NormalizeAngle(targetAngle - currentAngle);

                float maxTurnThisTick = Attributes.GetTurnRate() * dt;
                if (Velocity.Length() > 6.5f && !isHardBrakingPlant)
                {
                    maxTurnThisTick *= 0.65f;
                }
                else if (isHardBrakingPlant)
                {
                    maxTurnThisTick *= 1.25f;
                }
                float turnStep = MathF.Max(-maxTurnThisTick, MathF.Min(maxTurnThisTick, angleDiff));

                float newAngle = currentAngle + turnStep;
                Facing = new Vector2D(MathF.Cos(newAngle), MathF.Sin(newAngle));
            }
            DesiredFacing = null;
        }

        public void UpdateHeadGaze(Vector2D ballPos, float dt)
        {
            Vector2D facing = (Facing.LengthSquared() > 0.01f) ? Facing.Normalized() : Vector2D.UnitX;
            if (HeadGazeDir.LengthSquared() < 0.01f) HeadGazeDir = facing;

            float visionSkill = MathUtils.Clamp((Attributes.Vision * 0.55f + Attributes.DefensiveAwareness * 0.45f) / 99f, 0f, 1f);
            Vector2D deltaBall = ballPos - Position;
            float distToBall = deltaBall.Length();
            float ballProximityTunnel = (distToBall < 12.0f) ? (1.0f - distToBall / 12.0f) * 0.45f : 0f;
            float sprintTunnel = IsSprinting ? 0.30f : 0f;
            float tunnelVision = MathUtils.Clamp((ballProximityTunnel + sprintTunnel) * (1.20f - visionSkill * 0.45f), 0f, 0.75f);

            Vector2D targetHead = facing;
            if (distToBall > 0.1f)
            {
                Vector2D toBall = deltaBall / distToBall;
                float ballDot = facing.Dot(toBall);
                float dotSmooth = MathUtils.Clamp((ballDot + 0.45f) / 0.70f, 0f, 1f);
                float ballGazePull = 0.05f + dotSmooth * (0.20f + tunnelVision * 0.15f);
                targetHead = (facing * (1.0f - ballGazePull) + toBall * ballGazePull).Normalized();
                if (targetHead.LengthSquared() < 0.01f) targetHead = facing;
            }
            if (MathF.Abs(MicroScanAngleOffset) > 0.005f)
            {
                targetHead = targetHead.Rotate(MicroScanAngleOffset).Normalized();
            }

            float curAng = MathF.Atan2(HeadGazeDir.Y, HeadGazeDir.X);
            float tgtAng = MathF.Atan2(targetHead.Y, targetHead.X);
            float diff = MathUtils.NormalizeAngle(tgtAng - curAng);
            float maxNeckStep = (4.0f + visionSkill * 2.5f) * dt;
            float step = MathUtils.Clamp(diff, -maxNeckStep, maxNeckStep);
            float newAng = curAng + step;
            HeadGazeDir = new Vector2D(MathF.Cos(newAng), MathF.Sin(newAng));
        }
    }
}
