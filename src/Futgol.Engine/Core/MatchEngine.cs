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
    public partial class MatchEngine : IDisposable
    {
        public const float FixedPhysicsTimestep = 0.02f; // 50 Hz True Physics Simulation Rate
        public const float PhysicalContactReach = 0.535f; // Strict PlayerRadius (0.425m) + Ball.Radius (0.11m)
        public Team HomeTeam { get; }
        public Team AwayTeam { get; }
        public Ball Ball { get; set; }
        public MatchClock Clock { get; }
        public MatchState State { get; set; }
        public MatchStats Stats { get; }
        public MatchLog Log { get; }
        public MatchTelemetryLogger Logger { get; }
        public PlayerMindTelemetry MindTelemetry { get; }
        public Random Rng { get; private set; }
        private Random _injuryRng = new Random(0x5A17D15A);
        public int CurrentTick { get; private set; } = 0;

        public MatchOfficial[] Officials { get; } = new MatchOfficial[3];
        public MatchOfficial Referee => Officials[0];
        public CelebrationDirector Celebration { get; } = new();

        private float _stateTimer = 0f;
        private float _settledHoldTimer = 0f;
        private float _resetSettledHoldTimer = 0f;
        private enum SetPiecePhase
        {
            Repositioning,         // Phase 1: Players jog/walk into tactical positions
            RefereeVerification,   // Phase 2: Mandatory 2.0s - 3.5s referee verification pause
            WhistleAndRunUp        // Phase 3: Whistle signal / taker run-up execution
        }
        private SetPiecePhase _setPiecePhase = SetPiecePhase.Repositioning;
        private float _refereePauseTimer = 0f;
        private float _refereeRequiredPause = 2.5f;
        private float _takerRunUpTimer = 0f;
        private int _restartTeamId = 0;
        private Vector2D _restartPos = Vector2D.Zero;
        private OffsideCheckResult? _pendingOffside = null;
        private bool _isShotInFlight = false;
        private float _shotFlightTime = 0f;
        private float _passFlightTime = 0f;
        private Player? _pendingPasser = null;
        private Player? _pendingReceiver = null;
        private Player? _setPieceTaker = null;
        private string _pendingSetPieceType = "FREE_KICK";
        private int _consecutiveAerialHeaders = 0;
        private float _carrierSmoothedProximity = 0f;
        private float _refereeTouchCooldown = 0f;

        private readonly Player[] _allPlayers = new Player[22];
        private readonly PlayerMind[] _playerMinds = new PlayerMind[22];
        private readonly List<Player> _aerialContestersScratch = new(8);
        private readonly List<Player> _groundContestersScratch = new(6);
        private readonly List<(Player Player, float DistSqBall, bool IsSlide, float DistSqOwner, float ClosingSpeed)> _challengersScratch = new(6);

        public void Dispose()
        {
            MindTelemetry.Dispose();
        }


        public IReadOnlyList<Player> AllPlayers => _allPlayers;
        public IReadOnlyList<PlayerMind> PlayerMinds => _playerMinds;
        public Player? SetPieceTaker => _setPieceTaker;
        public void SetPendingOffside(OffsideCheckResult result)
        {
            _pendingOffside = result;
            _passFlightTime = 0f;
        }

        public PlayerMind GetMind(Player player)
        {
            for (int i = 0; i < 22; i++)
            {
                if (_allPlayers[i] == player) return _playerMinds[i];
            }
            return new PlayerMind(player);
        }

        public float CalculateDefenderSpread(Team team)
        {
            float pairwiseDistSum = 0f;
            int pairs = 0;
            var defPlayers = team.Players;
            for (int i = 0; i < 11; i++)
            {
                if (defPlayers[i].Role == PlayerRole.GK) continue;
                for (int j = i + 1; j < 11; j++)
                {
                    if (defPlayers[j].Role == PlayerRole.GK) continue;
                    pairwiseDistSum += defPlayers[i].Position.DistanceTo(defPlayers[j].Position);
                    pairs++;
                }
            }
            return pairs > 0 ? (pairwiseDistSum / pairs) : 15.0f;
        }

        public float PressureIndex => (_allPlayers != null && Ball.Owner != null) ? Ball.Owner.DynamicPressureIndex : 0f;

        public float CalculatePressureIndex(Player carrier, Team carrierTeam, Team oppTeam)
        {
            float rawProximity = 0f;
            for (int i = 0; i < oppTeam.Players.Count; i++)
            {
                var opp = oppTeam.Players[i];
                float dist = carrier.Position.DistanceTo(opp.Position);
                if (dist < 5.0f)
                {
                    float normDist = dist / 5.0f;
                    float weight = (1.0f - normDist) * (1.0f - normDist); // Quadratic falloff
                    float oppQuality = (opp.Attributes.DefendingOverall / 100f) * 0.60f + (opp.Attributes.Aggression / 100f) * 0.40f;
                    rawProximity += weight * oppQuality;
                }
            }
            float instantProximity = MathF.Min(1.0f, rawProximity);
            if (_carrierSmoothedProximity == 0f) _carrierSmoothedProximity = instantProximity;
            else _carrierSmoothedProximity += 0.15f * (instantProximity - _carrierSmoothedProximity);

            float matchTension = CalculateMatchTension();
            float fatiguePenalty = System.Math.Clamp((100f - carrier.Energy) / 80f, 0.0f, 1.0f);

            float dpi = System.Math.Clamp((_carrierSmoothedProximity * 0.50f) + (matchTension * 0.30f) + (fatiguePenalty * 0.20f), 0.0f, 1.0f);
            return dpi;
        }

        public float CalculateMatchTension()
        {
            float elapsedRatio = System.Math.Clamp(Clock.ElapsedSeconds / 5400f, 0.0f, 1.0f); // 90 min match
            int goalMargin = System.Math.Abs(Stats.HomeGoals - Stats.AwayGoals);
            float scorelineFactor = (goalMargin == 0) ? 1.0f : ((goalMargin == 1) ? 0.75f : ((goalMargin == 2) ? 0.35f : 0.10f));
            float matchTension = (elapsedRatio > 0.65f)
                ? MathF.Min(1.0f, 0.25f + 0.75f * ((elapsedRatio - 0.65f) / 0.35f) * scorelineFactor)
                : (elapsedRatio * 0.25f * scorelineFactor);
            return matchTension;
        }

        public static float EvaluateStaticPressureIndex(float pressingProximityScore, float matchTensionScore, float fatiguePenalty)
        {
            return System.Math.Clamp((pressingProximityScore * 0.50f) + (matchTensionScore * 0.30f) + (fatiguePenalty * 0.20f), 0.0f, 1.0f);
        }

        public MatchEngine() : this(
            TeamFactory.CreateTeam(0, TeamFactory.DefaultHomeName, TeamFactory.DefaultHomeShortName, TeamFactory.DefaultHomePrimaryColorRgba, TeamFactory.DefaultHomeSecondaryColorRgba, 1, FormationRegistry.Create433(), TeamTactics.CreateBalanced()),
            TeamFactory.CreateTeam(1, TeamFactory.DefaultAwayName, TeamFactory.DefaultAwayShortName, TeamFactory.DefaultAwayPrimaryColorRgba, TeamFactory.DefaultAwaySecondaryColorRgba, -1, FormationRegistry.Create433(), TeamTactics.CreateBalanced()),
            1337)
        {
            HomeTeam.EnableDynamicTacticalSwitching = false;
            AwayTeam.EnableDynamicTacticalSwitching = false;
        }

        public void InitializeMatch()
        {
            State = MatchState.InPlay;
            ResetInPlayState();
            Ball.SetOwner(null);
            for (int i = 0; i < 22; i++)
            {
                _allPlayers[i].Position = _allPlayers[i].HomePosition;
                _allPlayers[i].TargetPosition = _allPlayers[i].HomePosition;
                _allPlayers[i].Velocity = Vector2D.Zero;
                _allPlayers[i].Acceleration = Vector2D.Zero;
            }
        }

        public void InitializeTestMatch()
        {
            State = MatchState.InPlay;
            ResetInPlayState();
            Ball.SetOwner(null);
            HomeTeam.Players.Clear();
            AwayTeam.Players.Clear();
            for (int i = 0; i < 22; i++)
            {
                _allPlayers[i] = new Player(i + 1, i + 1, $"Dummy {i + 1}", PlayerRole.CM, i < 11 ? 0 : 1)
                {
                    Position = new Vector2D(999f, 999f),
                    TargetPosition = new Vector2D(999f, 999f),
                    Velocity = Vector2D.Zero,
                    Acceleration = Vector2D.Zero
                };
                _playerMinds[i] = new PlayerMind(_allPlayers[i]);
            }
        }

        public void InitializeFullMatchSimulation(int seed = 1337)
        {
            Rng = new Random(seed);
            _injuryRng = new Random(seed ^ 0x5A17D15A);
            InitializeMatch();
        }

        public void RegisterActiveBall(Ball ball)
        {
            if (ball != null)
            {
                Ball = ball;
            }
        }

        public void RegisterPlayer(Player player)
        {
            if (player != null)
            {
                if (player.TeamId == 0)
                {
                    if (!HomeTeam.Players.Contains(player)) HomeTeam.AddPlayer(player);
                    int idx = HomeTeam.Players.IndexOf(player);
                    if (idx >= 0 && idx < 11)
                    {
                        _allPlayers[idx] = player;
                        _playerMinds[idx] = new PlayerMind(player);
                    }
                }
                else
                {
                    if (!AwayTeam.Players.Contains(player)) AwayTeam.AddPlayer(player);
                    int idx = AwayTeam.Players.IndexOf(player);
                    if (idx >= 0 && idx < 11)
                    {
                        _allPlayers[11 + idx] = player;
                        _playerMinds[11 + idx] = new PlayerMind(player);
                    }
                }
            }
        }

        public void UpdateStep(float dt)
        {
            Tick(dt);
        }
        public bool IsMatchEnded => State == MatchState.FullTime;
        public IEnumerable<Player> GetAllPlayers()
        {
            for (int i = 0; i < HomeTeam.Players.Count; i++) yield return HomeTeam.Players[i];
            for (int i = 0; i < AwayTeam.Players.Count; i++) yield return AwayTeam.Players[i];
        }
        public IEnumerable<Player> GetOpposingPlayers(int teamId) => teamId == 0 ? AwayTeam.Players : HomeTeam.Players;
        public IEnumerable<Player> GetOpposingPlayers(TeamId teamId) => GetOpposingPlayers((int)teamId);

        public void Update(float dt) => Tick(dt);
        public MatchTelemetryLogger TelemetryLogger => Logger;

        public MatchEngine(
            Team homeTeam,
            Team awayTeam,
            int? seed = null,
            float physicalHalfMinutes = 6.0f,
            bool unwarped = false)
        {
            HomeTeam = homeTeam;
            AwayTeam = awayTeam;
            Ball = new Ball();
            Clock = new MatchClock(physicalHalfMinutes, unwarped);
            State = MatchState.PreMatch;
            Stats = new MatchStats();
            Log = new MatchLog();
            Logger = new MatchTelemetryLogger();
            MindTelemetry = new PlayerMindTelemetry();
            Rng = seed.HasValue ? new Random(seed.Value) : new Random();
            _injuryRng = seed.HasValue ? new Random(seed.Value ^ 0x5A17D15A) : new Random();

            for (int i = 0; i < 11; i++)
            {
                _allPlayers[i] = HomeTeam.Players[i];
                _playerMinds[i] = new PlayerMind(_allPlayers[i]);
                if (_allPlayers[i].Role == PlayerRole.GK)
                {
                    _allPlayers[i].GkController = Futgol.Engine.Entities.Goalkeeper.ScriptedPhysicsGoalkeeper.Instance;
                }

                _allPlayers[11 + i] = AwayTeam.Players[i];
                _playerMinds[11 + i] = new PlayerMind(_allPlayers[11 + i]);
                if (_allPlayers[11 + i].Role == PlayerRole.GK)
                {
                    _allPlayers[11 + i].GkController = Futgol.Engine.Entities.Goalkeeper.ScriptedPhysicsGoalkeeper.Instance;
                }
            }

            // Match Officials (Referee + 2 Linesmen)
            Officials[0] = new MatchOfficial(0, "Michael Oliver (Referee)", OfficialRole.Referee, new Vector2D(-5f, 8f));
            Officials[1] = new MatchOfficial(1, "Stuart Burt (AR1)", OfficialRole.Linesman1, new Vector2D(0f, PitchDimensions.HalfWidth + 0.8f));
            Officials[2] = new MatchOfficial(2, "Dan Cook (AR2)", OfficialRole.Linesman2, new Vector2D(0f, -PitchDimensions.HalfWidth - 0.8f));

            // Initial Match Kickoff Placement
            HomeTeam.Formation.ApplyTacticalAnchors(HomeTeam, Vector2D.Zero, true);
            AwayTeam.Formation.ApplyTacticalAnchors(AwayTeam, Vector2D.Zero, false);

            for (int i = 0; i < 11; i++)
            {
                var hp = HomeTeam.Players[i];
                Vector2D tacticalHome = hp.HomePosition;
                Vector2D pos = (hp.Role == PlayerRole.GK) ? new Vector2D(-PitchDimensions.HalfLength + 2.5f, 0f) : hp.HomePosition;
                if (hp.Role != PlayerRole.GK && pos.X > -0.5f) pos = new Vector2D(-0.8f, pos.Y);
                hp.Reset(pos, Vector2D.UnitX);
                hp.HomePosition = tacticalHome;

                var ap = AwayTeam.Players[i];
                Vector2D aTacticalHome = ap.HomePosition;
                Vector2D apos = (ap.Role == PlayerRole.GK) ? new Vector2D(PitchDimensions.HalfLength - 2.5f, 0f) : ap.HomePosition;
                if (ap.Role != PlayerRole.GK && apos.X < 0.5f) apos = new Vector2D(0.8f, apos.Y);
                ap.Reset(apos, -Vector2D.UnitX);
                ap.HomePosition = aTacticalHome;
            }

            if (HomeTeam.Goalkeeper != null)
            {
                HomeTeam.Goalkeeper.Position = new Vector2D(-PitchDimensions.HalfLength + 2.5f, 0.0f);
                HomeTeam.Goalkeeper.HomePosition = HomeTeam.Goalkeeper.Position;
                HomeTeam.Goalkeeper.Facing = Vector2D.UnitX;
                HomeTeam.Goalkeeper.Velocity = Vector2D.Zero;
                HomeTeam.Goalkeeper.Acceleration = Vector2D.Zero;
            }

            if (AwayTeam.Goalkeeper != null)
            {
                AwayTeam.Goalkeeper.Position = new Vector2D(PitchDimensions.HalfLength - 2.5f, 0.0f);
                AwayTeam.Goalkeeper.HomePosition = AwayTeam.Goalkeeper.Position;
                AwayTeam.Goalkeeper.Facing = -Vector2D.UnitX;
                AwayTeam.Goalkeeper.Velocity = Vector2D.Zero;
                AwayTeam.Goalkeeper.Acceleration = Vector2D.Zero;
            }

            SetupKickOff(0);
            HomeTeam.AdaptAttributesForMinute(0, 0);
            AwayTeam.AdaptAttributesForMinute(0, 0);
        }

        public void ResetInPlayState()
        {
            _stateTimer = 0f;
            _pendingOffside = null;
            _isShotInFlight = false;
            _shotFlightTime = 0f;
            _passFlightTime = 0f;
            _pendingPasser = null;
            _pendingReceiver = null;
            _refereeTouchCooldown = 0f;
        }

        public void SetupKickOff(int kickingTeamId)
        {
            State = MatchState.KickOff;
            _stateTimer = 0f;
            _resetSettledHoldTimer = 0f;
            _pendingOffside = null;
            _isShotInFlight = false;
            _shotFlightTime = 0f;
            _passFlightTime = 0f;
            _pendingPasser = null;
            Ball.Reset(Vector2D.Zero);

            HomeTeam.Formation.ApplyTacticalAnchors(HomeTeam, Vector2D.Zero, kickingTeamId == 0);
            AwayTeam.Formation.ApplyTacticalAnchors(AwayTeam, Vector2D.Zero, kickingTeamId == 1);

            Team kickingTeam = (kickingTeamId == 0) ? HomeTeam : AwayTeam;
            Team defendingTeam = (kickingTeamId == 0) ? AwayTeam : HomeTeam;

            // Striker Placement Contract (AC-1.2, AMB-03):
            var striker = kickingTeam.GetStriker();
            striker.Position = new Vector2D(-kickingTeam.AttackDirection * 0.45f, 0.0f);
            striker.TargetPosition = striker.Position;
            striker.Facing = new Vector2D(kickingTeam.AttackDirection, 0.0f);
            striker.Velocity = Vector2D.Zero;
            striker.Acceleration = Vector2D.Zero;
            striker.ActionCooldown = 0.35f;

            // Defending Team Law 8 Clamping (AMB-09):
            for (int i = 0; i < defendingTeam.Players.Count; i++)
            {
                var defPlayer = defendingTeam.Players[i];
                if (defPlayer.Role == PlayerRole.GK || defPlayer.IsUnavailable) continue;

                if (defPlayer.Position.X * defendingTeam.AttackDirection > -0.5f)
                {
                    defPlayer.Position = new Vector2D(-defendingTeam.AttackDirection * 0.8f, defPlayer.Position.Y);
                    defPlayer.TargetPosition = defPlayer.Position;
                    defPlayer.Velocity = Vector2D.Zero;
                }

                // Defending players must be in own half and outside 9.15m center circle
                if (defPlayer.Position.Length() < PitchDimensions.CenterCircleRadius + 0.5f)
                {
                    Vector2D outDir = defPlayer.Position.LengthSquared() > 0.01f ? defPlayer.Position.Normalized() : new Vector2D(-defendingTeam.AttackDirection, 0f);
                    if (outDir.X * defendingTeam.AttackDirection > 0f)
                    {
                        outDir = new Vector2D(-outDir.X, outDir.Y);
                    }
                    defPlayer.Position = outDir * (PitchDimensions.CenterCircleRadius + 0.6f);
                    defPlayer.TargetPosition = defPlayer.Position;
                    defPlayer.Velocity = Vector2D.Zero;
                }

                if (defPlayer.Position.X * defendingTeam.AttackDirection > -0.5f)
                {
                    defPlayer.Position = new Vector2D(-defendingTeam.AttackDirection * 0.8f, defPlayer.Position.Y);
                    defPlayer.TargetPosition = defPlayer.Position;
                    defPlayer.Velocity = Vector2D.Zero;
                }
            }

            // Teammate Halfway Line Clamping:
            for (int i = 0; i < kickingTeam.Players.Count; i++)
            {
                var teammate = kickingTeam.Players[i];
                if (teammate == striker || teammate.Role == PlayerRole.GK || teammate.IsUnavailable) continue;
                if (teammate.Position.X * kickingTeam.AttackDirection > -0.5f)
                {
                    teammate.Position = new Vector2D(-kickingTeam.AttackDirection * 0.8f, teammate.Position.Y);
                    teammate.TargetPosition = teammate.Position;
                    teammate.Velocity = Vector2D.Zero;
                }
            }

            Ball.SetOwner(striker);

            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.KickOff, kickingTeamId, 
                $"KICK-OFF! {kickingTeam.Name} #{striker.Number} {striker.Name} ({striker.Position.X:F1}m, {striker.Position.Y:F1}m) kicks off", Vector2D.Zero, striker));
            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, striker, "KICK_OFF", striker.Position, $"{kickingTeam.Name} kicks off");
            }
            if (Logger.EnableAnomalyTracking)
            {
                Logger.SyncPlayerPositions(_allPlayers);
            }
            State = MatchState.InPlay;
        }

        private static void ClearDeadBallSprintState(Player p)
        {
            p.DribblePace = DribblePaceState.None;
            p.IsSprintLatched = false;
            if (p.State == PlayerState.ChasingBall)
            {
                p.State = PlayerState.MovingToPosition;
            }
        }

        private static bool HasReadyThrowInOption(Team awardTeam, Team oppTeam, Player taker, Vector2D restartPos)
        {
            for (int t = 0; t < awardTeam.Players.Count; t++)
            {
                var tm = awardTeam.Players[t];
                if (tm == taker || tm.Role == PlayerRole.GK || tm.IsUnavailable) continue;
                if (MathF.Abs(tm.Position.Y) > PitchDimensions.HalfWidth - 3.5f) continue;

                float dist = restartPos.DistanceTo(tm.Position);
                if (dist < 3.5f || dist > 18.5f) continue;

                bool laneClear = true;
                for (int o = 0; o < oppTeam.Players.Count; o++)
                {
                    if (oppTeam.Players[o].IsUnavailable) continue;
                    if (MathUtils.DistanceSquaredPointToSegment(oppTeam.Players[o].Position, restartPos, tm.Position, out _) < 3.61f)
                    {
                        laneClear = false;
                        break;
                    }
                }
                if (!laneClear) continue;

                float markerDist = 999f;
                for (int o = 0; o < oppTeam.Players.Count; o++)
                {
                    if (oppTeam.Players[o].IsUnavailable) continue;
                    float md = oppTeam.Players[o].Position.DistanceTo(tm.Position);
                    if (md < markerDist) markerDist = md;
                }
                if (markerDist >= 3.0f)
                {
                    return true;
                }
            }
            return false;
        }

        public void Tick(float dt)
        {
            if (State == MatchState.FullTime) return;
            CurrentTick++;

            // 1. GOAL CELEBRATION STATE
            if (State == MatchState.GoalCelebration)
            {
                Clock.Tick(dt, isDeadTime: true);
                HomeTeam.Formation.ApplyTacticalAnchors(HomeTeam, Vector2D.Zero, _restartTeamId == 0);
                AwayTeam.Formation.ApplyTacticalAnchors(AwayTeam, Vector2D.Zero, _restartTeamId == 1);
                Celebration.Update(dt, Ball);

                // Conceding team players and goalkeepers immediately jog calmly back to their own half starting anchors
                Team oppTeam = (_restartTeamId == 0) ? HomeTeam : AwayTeam;
                for (int i = 0; i < 22; i++)
                {
                    var p = _allPlayers[i];
                    if (p.IsUnavailable) continue;
                    ClearDeadBallSprintState(p);
                    if (p.Role == PlayerRole.GK)
                    {
                        Team pTeam = (p.TeamId == 0) ? HomeTeam : AwayTeam;
                        float gkSideX = (-pTeam.AttackDirection * PitchDimensions.HalfLength) + (pTeam.AttackDirection * 2.5f);
                        Vector2D gkAnchor = new Vector2D(gkSideX, 0f);
                        float gkDist = p.Position.DistanceTo(gkAnchor);
                        float gkSpeed = gkDist > 5.0f ? 6.5f : 2.5f;
                        p.ApplyForce(Steering.Arrive(p, gkAnchor, gkSpeed, slowingRadius: 1.5f));
                        p.UpdateKinematics(dt);
                    }
                    else if (p.TeamId == oppTeam.TeamId)
                    {
                        Vector2D retreatTarget = p.HomePosition;
                        if (oppTeam.AttackDirection > 0 && retreatTarget.X > -0.8f) retreatTarget = new Vector2D(-0.8f, retreatTarget.Y);
                        if (oppTeam.AttackDirection < 0 && retreatTarget.X < 0.8f) retreatTarget = new Vector2D(0.8f, retreatTarget.Y);

                        float retreatDist = p.Position.DistanceTo(retreatTarget);
                        float retreatSpeed = (retreatDist > 14.0f) ? 4.2f : (retreatDist > 6.0f ? 2.8f : 1.6f);
                        p.ApplyForce(Steering.Arrive(p, retreatTarget, retreatSpeed, slowingRadius: 1.8f));
                        p.ApplyForce(Steering.Separate(p, oppTeam.Players, minDistance: 2.5f, maxForce: 10.0f));
                        p.UpdateKinematics(dt);
                    }
                }

                // Move officials back towards center circle (not lingering in goal mouth)
                for (int o = 0; o < 3; o++) Officials[o].Update(Vector2D.Zero, Vector2D.Zero, HomeTeam, AwayTeam, dt);

                if (Logger.EnableAnomalyTracking)
                {
                    Logger.AuditTick(CurrentTick, Clock.ElapsedSeconds, _allPlayers, Ball, State, HomeTeam, AwayTeam, dt, isDeadTime: true);
                }

                if (!Celebration.IsActive)
                {
                    State = MatchState.ResettingToPositions;
                    _stateTimer = 24.0f; // Full organic return window so ALL 22 players physically reach kickoff shape before kick-off
                    _resetSettledHoldTimer = 0f;
                    Ball.Reset(Vector2D.Zero);
                }
                return;
            }

            // 2. RESETTING TO POSITIONS (All 22 Players Return + 2.0s Settled Formation Check Before Kick-Off)
            if (State == MatchState.ResettingToPositions)
            {
                Clock.Tick(dt, isDeadTime: true);
                _stateTimer -= dt;

                HomeTeam.Formation.ApplyTacticalAnchors(HomeTeam, Vector2D.Zero, _restartTeamId == 0);
                AwayTeam.Formation.ApplyTacticalAnchors(AwayTeam, Vector2D.Zero, _restartTeamId == 1);

                Team kickingTeam = (_restartTeamId == 0) ? HomeTeam : AwayTeam;
                var kickingStriker = kickingTeam.GetStriker();

                bool allInPosition = true;
                for (int i = 0; i < 22; i++)
                {
                    var p = _allPlayers[i];
                    if (p.IsUnavailable) continue;
                    ClearDeadBallSprintState(p);
                    Vector2D targetPos = p.HomePosition;
                    bool isKickingTeam = (p.TeamId == _restartTeamId);
                    int pAttackDir = (p.TeamId == 0) ? HomeTeam.AttackDirection : AwayTeam.AttackDirection;

                    if (p.Role == PlayerRole.GK)
                    {
                        float gkSideX = (-pAttackDir * PitchDimensions.HalfLength) + (pAttackDir * 2.5f);
                        targetPos = new Vector2D(gkSideX, 0f);
                    }
                    else if (p == kickingStriker)
                    {
                        targetPos = new Vector2D(-pAttackDir * 0.45f, 0f);
                    }
                    else if (!isKickingTeam)
                    {
                        // Defending player: clamp to own half FIRST, then push strictly behind 9.15m center circle (IFAB Law 8)
                        if (targetPos.X * pAttackDir > -1.0f)
                        {
                            targetPos = new Vector2D(-pAttackDir * 1.0f, targetPos.Y);
                        }
                        float minCircleClearance = PitchDimensions.CenterCircleRadius + 1.15f;
                        if (targetPos.Length() < minCircleClearance)
                        {
                            float backX = MathF.Abs(targetPos.Y) < minCircleClearance
                                ? MathF.Sqrt(MathF.Max(1.0f, minCircleClearance * minCircleClearance - targetPos.Y * targetPos.Y))
                                : 1.0f;
                            targetPos = new Vector2D(-pAttackDir * MathF.Max(1.0f, backX), targetPos.Y);
                        }
                    }
                    else
                    {
                        // Kicking team teammate: MUST be in own half
                        if (targetPos.X * pAttackDir > -1.0f) targetPos = new Vector2D(-pAttackDir * 1.0f, targetPos.Y);
                    }

                    p.TargetPosition = targetPos;
                    p.DesiredFacing = (Vector2D.Zero - targetPos).LengthSquared() > 0.01f
                        ? (Vector2D.Zero - targetPos).Normalized()
                        : new Vector2D(pAttackDir, 0f);

                    float dist = p.Position.DistanceTo(targetPos);
                    if (dist > 1.65f)
                    {
                        allInPosition = false;
                        float walkSpeed = (p.Role == PlayerRole.GK)
                            ? (dist > 4.0f ? 5.2f : 2.5f)
                            : ((dist > 14.0f) ? 4.0f : (dist > 6.0f ? 2.9f : 1.75f));
                        p.ApplyForce(Steering.Arrive(p, targetPos, walkSpeed, slowingRadius: 1.5f));
                        p.ApplyForce(Steering.Separate(p, _allPlayers, minDistance: 2.0f, maxForce: 10.0f));
                    }
                    else
                    {
                        // Calm settled hold at kickoff position while referee verifies all 22 players
                        p.ApplyForce(Steering.Arrive(p, targetPos, 1.1f, slowingRadius: 0.8f));
                    }
                    p.UpdateKinematics(dt);
                }

                // Referee positions at center circle edge
                Officials[0].Update(Vector2D.Zero, Vector2D.Zero, HomeTeam, AwayTeam, dt);
                Officials[1].Update(Vector2D.Zero, Vector2D.Zero, HomeTeam, AwayTeam, dt);
                Officials[2].Update(Vector2D.Zero, Vector2D.Zero, HomeTeam, AwayTeam, dt);

                if (allInPosition)
                {
                    _resetSettledHoldTimer += dt;
                }
                else
                {
                    _resetSettledHoldTimer = 0f;
                }

                if (Logger.EnableAnomalyTracking)
                {
                    Logger.AuditTick(CurrentTick, Clock.ElapsedSeconds, _allPlayers, Ball, State, HomeTeam, AwayTeam, dt, isDeadTime: true);
                }

                if ((allInPosition && _resetSettledHoldTimer >= 2.0f) || _stateTimer <= 0f)
                {
                    SetupKickOff(_restartTeamId);
                }
                return;
            }

            // 3. SET PIECE / GOAL KICK / OFFSIDE FREE KICK / THROW IN PENDING (Walk-to-Spot & Tactical Repositioning)
            if (State == MatchState.SetPiecePending)
            {
                Clock.Tick(dt, isDeadTime: true);
                _stateTimer -= dt;

                Team awardTeam = (_restartTeamId == 0) ? HomeTeam : AwayTeam;
                Team oppTeam = (_restartTeamId == 0) ? AwayTeam : HomeTeam;
                bool isCorner = _pendingSetPieceType.Contains("CORNER");
                bool isPenalty = _pendingSetPieceType.Contains("PENALTY");
                bool isGoalKick = _pendingSetPieceType.Contains("GOAL_KICK");
                bool isThrowIn = !isCorner && !isPenalty && !isGoalKick && _pendingSetPieceType.Contains("THROW");
                bool isDirectFreeKick = (_pendingSetPieceType == "FREE_KICK" || _pendingSetPieceType == "FOUL");

                // For offside free kicks, award team anchors are advanced 12m upfield to push the whole team high
                Vector2D anchorPos = _restartPos;
                if (_pendingSetPieceType == "OFFSIDE_FREE_KICK")
                {
                    anchorPos = _restartPos + new Vector2D(awardTeam.AttackDirection * 12.0f, 0f);
                }

                awardTeam.Formation.ApplyTacticalAnchors(awardTeam, anchorPos, true);
                oppTeam.Formation.ApplyTacticalAnchors(oppTeam, _restartPos, false);

                Player? taker = _setPieceTaker ?? (isGoalKick ? awardTeam.Goalkeeper : (isPenalty ? awardTeam.GetStriker() : awardTeam.GetClosestOutfieldPlayer(_restartPos)));
                Vector2D clampedRestartSpot = PitchDimensions.ClampToPitch(_restartPos, 0.55f);

                // Taker hustles directly to the dead ball spot and plants feet before restart can commence (unblocked by teammates)
                if (taker != null)
                {
                    Vector2D takerTargetSpot = isThrowIn 
                        ? new Vector2D(MathUtils.Clamp(_restartPos.X, -PitchDimensions.HalfLength + 1.5f, PitchDimensions.HalfLength - 1.5f), (_restartPos.Y > 0) ? PitchDimensions.HalfWidth - 0.55f : -PitchDimensions.HalfWidth + 0.55f)
                        : clampedRestartSpot;
                    taker.TargetPosition = takerTargetSpot;
                    taker.Facing = isThrowIn 
                        ? new Vector2D(awardTeam.AttackDirection * 0.35f, (_restartPos.Y > 0) ? -1.0f : 1.0f).Normalized()
                        : ((awardTeam.AttackDirection > 0) ? Vector2D.UnitX : -Vector2D.UnitX);
                    float distToSpot = taker.Position.DistanceTo(takerTargetSpot);
                    bool keepHustle = (_setPiecePhase != SetPiecePhase.RefereeVerification) && distToSpot > 1.2f;
                    if (keepHustle)
                    {
                        taker.State = PlayerState.ChasingBall;
                        taker.DribblePace = DribblePaceState.SprintBurst;
                        taker.IsSprintLatched = true;
                    }
                    else
                    {
                        ClearDeadBallSprintState(taker);
                    }
                    float takerSpeed = (_setPiecePhase == SetPiecePhase.RefereeVerification)
                        ? 0f
                        : (isThrowIn
                            ? ((distToSpot > 2.5f) ? 8.8f : 6.0f)
                            : ((distToSpot > 3.5f) ? 7.8f : (distToSpot > 1.2f ? 4.4f : 2.1f)));
                    taker.ApplyForce(Steering.Arrive(taker, takerTargetSpot, takerSpeed, slowingRadius: isThrowIn ? 0.20f : 0.65f));
                    if (distToSpot > 2.5f)
                    {
                        taker.ApplyForce(Steering.Separate(taker, oppTeam.Players, minDistance: 1.4f, maxForce: 6.0f));
                    }
                    taker.UpdateKinematics(dt);
                }

                // Check-run teammate targets & opponent markers/wall for Throw-Ins and Free Kicks
                Player? checkTeammate1 = null;
                Player? checkTeammate2 = null;
                Player? checkTeammate3 = null;
                Player? oppMarker1 = null;
                Player? oppMarker2 = null;
                Player? oppMarker3 = null;

                if (isThrowIn || isDirectFreeKick)
                {
                    float minD1 = 999f, minD2 = 999f, minD3 = 999f;
                    for (int i = 0; i < awardTeam.Players.Count; i++)
                    {
                        var tm = awardTeam.Players[i];
                        if (tm == taker || tm.Role == PlayerRole.GK || tm.IsUnavailable) continue;
                        float rawDist = tm.Position.DistanceTo(_restartPos);
                        // For throw-ins, prefer teammates whose tactical flank matches the touchline so opposite wingers aren't dragged across the pitch
                        float sameFlankBias = (isThrowIn && _restartPos.Y * tm.HomePosition.Y > 0.5f) ? -6.5f : 0f;
                        float d = rawDist + sameFlankBias;
                        if (d < minD1)
                        {
                            minD3 = minD2; checkTeammate3 = checkTeammate2;
                            minD2 = minD1; checkTeammate2 = checkTeammate1;
                            minD1 = d; checkTeammate1 = tm;
                        }
                        else if (d < minD2)
                        {
                            minD3 = minD2; checkTeammate3 = checkTeammate2;
                            minD2 = d; checkTeammate2 = tm;
                        }
                        else if (d < minD3)
                        {
                            minD3 = d; checkTeammate3 = tm;
                        }
                    }

                    float minOpp1 = 999f, minOpp2 = 999f, minOpp3 = 999f;
                    for (int i = 0; i < oppTeam.Players.Count; i++)
                    {
                        var op = oppTeam.Players[i];
                        if (op.Role == PlayerRole.GK || op.IsUnavailable) continue;
                        float d = op.Position.DistanceTo(_restartPos);
                        if (d < minOpp1)
                        {
                            minOpp3 = minOpp2; oppMarker3 = oppMarker2;
                            minOpp2 = minOpp1; oppMarker2 = oppMarker1;
                            minOpp1 = d; oppMarker1 = op;
                        }
                        else if (d < minOpp2)
                        {
                            minOpp3 = minOpp2; oppMarker3 = oppMarker2;
                            minOpp2 = d; oppMarker2 = op;
                        }
                        else if (d < minOpp3)
                        {
                            minOpp3 = d; oppMarker3 = op;
                        }
                    }
                }

                // Pre-compute Throw-In favorable passing pockets (dynamic space-peel away from lagging marker during RefereeVerification)
                float throwTouchlineSign = (_restartPos.Y > 0) ? 1.0f : -1.0f;
                float throwPeelWave = (_setPiecePhase == SetPiecePhase.RefereeVerification)
                    ? MathF.Sin((_refereePauseTimer * 4.2f) + 0.4f) * 1.4f
                    : 0f;
                Vector2D throwOpt1Base = PitchDimensions.ClampToPitch(
                    new Vector2D(_restartPos.X + awardTeam.AttackDirection * 4.5f, _restartPos.Y - throwTouchlineSign * 3.8f), 1.5f);
                Vector2D throwOpt2Base = PitchDimensions.ClampToPitch(
                    new Vector2D(_restartPos.X + awardTeam.AttackDirection * 12.5f, _restartPos.Y - throwTouchlineSign * 4.2f), 1.5f);
                Vector2D throwOpt3Base = PitchDimensions.ClampToPitch(
                    new Vector2D(_restartPos.X - awardTeam.AttackDirection * 4.0f, _restartPos.Y - throwTouchlineSign * 9.0f), 1.5f);
                Vector2D throwOpt1 = PitchDimensions.ClampToPitch(
                    throwOpt1Base + new Vector2D(awardTeam.AttackDirection * throwPeelWave, 0f), 1.5f);
                Vector2D throwOpt2 = PitchDimensions.ClampToPitch(
                    throwOpt2Base - new Vector2D(awardTeam.AttackDirection * (throwPeelWave * 0.8f), 0f), 1.5f);
                Vector2D throwOpt3 = PitchDimensions.ClampToPitch(
                    throwOpt3Base - new Vector2D(awardTeam.AttackDirection * (throwPeelWave * 0.6f), 0f), 1.5f);

                bool allSettled = true;

                if (isCorner && taker != null)
                {
                    AssignCornerRoles(awardTeam, oppTeam, taker, _restartPos);
                }

                float oppDefLineX = TacticalMindEngine.FindOpponentOffsideLineX(oppTeam, awardTeam.AttackDirection);
                // On free kicks, defenders must hold goal-side of the ball so attackers can line up legally onside relative to max(ball, 2nd-last defender)
                float effectiveSetPieceLineProj = MathF.Max(_restartPos.X * awardTeam.AttackDirection, oppDefLineX * awardTeam.AttackDirection);
                float maxLegalOnsideX = (effectiveSetPieceLineProj - 1.5f) * awardTeam.AttackDirection;
                Vector2D oppGoalCenter = (awardTeam.AttackDirection > 0) ? PitchDimensions.AwayGoalCenter : PitchDimensions.HomeGoalCenter;
                Vector2D ownGoalCenter = (awardTeam.AttackDirection > 0) ? PitchDimensions.HomeGoalCenter : PitchDimensions.AwayGoalCenter;

                // Other players take up dedicated get-ready stations before restart can commence
                for (int i = 0; i < 22; i++)
                {
                    var p = _allPlayers[i];
                    if (p == taker || p.IsUnavailable) continue;

                    Vector2D targetPos = p.HomePosition;

                    // IFAB Law 11 & Set-piece legality: No attacking player may start in an offside position at restart!
                    if (!isCorner && !isThrowIn && !isPenalty && p.TeamId == awardTeam.TeamId && (p.Role == PlayerRole.ST || p.Role == PlayerRole.LW || p.Role == PlayerRole.RW || p.Role == PlayerRole.CAM || p.Role == PlayerRole.CM))
                    {
                        if (awardTeam.AttackDirection > 0)
                        {
                            if (targetPos.X > maxLegalOnsideX) targetPos = new Vector2D(maxLegalOnsideX, targetPos.Y);
                        }
                        else
                        {
                            if (targetPos.X < maxLegalOnsideX) targetPos = new Vector2D(maxLegalOnsideX, targetPos.Y);
                        }
                    }

                    if (isPenalty)
                    {
                        if (p == oppTeam.Goalkeeper)
                        {
                            // Defending GK stands squarely on the goal line between the posts
                            targetPos = new Vector2D(oppGoalCenter.X - awardTeam.AttackDirection * 0.55f, 0f);
                        }
                        else
                        {
                            // All other 20 players must stand outside the 18-yard penalty area AND outside the 9.15m penalty arc
                            float safeOutsideBoxX = oppGoalCenter.X - awardTeam.AttackDirection * 18.5f;
                            float spreadY = MathUtils.Clamp(p.HomePosition.Y * 0.65f, -19.0f, 19.0f);
                            if (MathF.Abs(spreadY) < 9.5f) safeOutsideBoxX -= awardTeam.AttackDirection * 3.5f; // Clear of penalty arc
                            float playerX = (awardTeam.AttackDirection > 0) ? MathF.Min(p.HomePosition.X, safeOutsideBoxX) : MathF.Max(p.HomePosition.X, safeOutsideBoxX);
                            targetPos = PitchDimensions.ClampToPitch(new Vector2D(playerX, spreadY), 2.0f);
                        }
                    }
                    else if (isGoalKick)
                    {
                        if (p.TeamId == awardTeam.TeamId)
                        {
                            // Balanced Full-Pitch Goal Kick Spread (Law 16): always presents BOTH short build-out outlets AND wide/forward long targets!
                            if (p.Role == PlayerRole.CB)
                            {
                                float side = (p.HomePosition.Y >= 0f) ? 14.5f : -14.5f;
                                targetPos = ownGoalCenter + new Vector2D(awardTeam.AttackDirection * 10.5f, side);
                            }
                            else if (p.Role == PlayerRole.LB || p.Role == PlayerRole.RB)
                            {
                                float side = ((p.Role == PlayerRole.RB) ? 21.5f : -21.5f) * awardTeam.AttackDirection;
                                targetPos = ownGoalCenter + new Vector2D(awardTeam.AttackDirection * 27.0f, side);
                            }
                            else if (p.Role == PlayerRole.DM)
                            {
                                float dmSide = (p.HomePosition.Y >= 0f) ? 4.5f : -4.5f;
                                targetPos = ownGoalCenter + new Vector2D(awardTeam.AttackDirection * 18.5f, dmSide);
                            }
                            else if (p.Role == PlayerRole.CM)
                            {
                                float cmSide = (p.HomePosition.Y >= 0f) ? 8.5f : -8.5f;
                                targetPos = ownGoalCenter + new Vector2D(awardTeam.AttackDirection * 30.0f, cmSide);
                            }
                            else if (p.Role == PlayerRole.CAM)
                            {
                                targetPos = ownGoalCenter + new Vector2D(awardTeam.AttackDirection * 41.0f, MathUtils.Clamp(p.HomePosition.Y * 0.35f, -7.0f, 7.0f));
                            }
                            else if (p.Role == PlayerRole.LW || p.Role == PlayerRole.RW || p.Role == PlayerRole.LM || p.Role == PlayerRole.RM)
                            {
                                float wingSide = ((p.Role == PlayerRole.RW || p.Role == PlayerRole.RM) ? 19.5f : -19.5f) * awardTeam.AttackDirection;
                                targetPos = new Vector2D(awardTeam.AttackDirection * 2.0f, wingSide);
                            }
                            else if (p.Role == PlayerRole.ST)
                            {
                                targetPos = new Vector2D(awardTeam.AttackDirection * 12.0f, MathUtils.Clamp(p.HomePosition.Y * 0.35f, -6.5f, 6.5f));
                            }
                            targetPos = PitchDimensions.ClampToPitch(targetPos, 2.0f);
                        }
                        else
                        {
                            // IFAB Law 16: Opponents must remain outside the penalty area until the ball is in play, staggered to create genuine short vs long GK choices
                            float minOppX = ownGoalCenter.X + awardTeam.AttackDirection * 19.0f;
                            if (awardTeam.AttackDirection > 0 && targetPos.X < minOppX) targetPos = new Vector2D(minOppX, targetPos.Y);
                            else if (awardTeam.AttackDirection < 0 && targetPos.X > minOppX) targetPos = new Vector2D(minOppX, targetPos.Y);
                        }
                    }
                    else if (isThrowIn)
                    {
                        if (p.TeamId == awardTeam.TeamId)
                        {
                            if (p == checkTeammate1)
                            {
                                // Option 1: Short Touchline Check (dynamic peel if tightly marked)
                                targetPos = throwOpt1;
                            }
                            else if (p == checkTeammate2)
                            {
                                // Option 2: Down-the-Line Flank Burst
                                targetPos = throwOpt2;
                            }
                            else if (p == checkTeammate3)
                            {
                                // Option 3: Infield 45-Degree Drop
                                targetPos = throwOpt3;
                            }
                            else if (p.Role != PlayerRole.GK)
                            {
                                // Shift remaining outfield teammates slightly toward ball-side flank to support throw-in options
                                float shiftY = MathUtils.Clamp(targetPos.Y + throwTouchlineSign * 3.5f, -PitchDimensions.HalfWidth + 3.0f, PitchDimensions.HalfWidth - 3.0f);
                                targetPos = PitchDimensions.ClampToPitch(new Vector2D(targetPos.X, shiftY), 2.0f);
                            }
                        }
                        else
                        {
                            if (p == oppMarker1 && checkTeammate1 != null)
                            {
                                targetPos = PitchDimensions.ClampToPitch(throwOpt1Base + new Vector2D(awardTeam.AttackDirection * (1.2f + throwPeelWave * 0.25f), -throwTouchlineSign * 0.8f), 1.5f);
                            }
                            else if (p == oppMarker2 && checkTeammate2 != null)
                            {
                                targetPos = PitchDimensions.ClampToPitch(throwOpt2Base + new Vector2D(awardTeam.AttackDirection * (1.2f - throwPeelWave * 0.2f), -throwTouchlineSign * 0.8f), 1.5f);
                            }
                            else if (p == oppMarker3 && checkTeammate3 != null)
                            {
                                targetPos = PitchDimensions.ClampToPitch(throwOpt3Base + new Vector2D(awardTeam.AttackDirection * (1.2f - throwPeelWave * 0.15f), -throwTouchlineSign * 0.8f), 1.5f);
                            }
                        }
                    }
                    else if (isDirectFreeKick)
                    {
                        float distFkToGoal = _restartPos.DistanceTo(oppGoalCenter);
                        if (p.TeamId == awardTeam.TeamId)
                        {
                            if (distFkToGoal > 28.0f)
                            {
                                // Midfield / defensive free kick: 2 teammates provide clear short/medium passing angles
                                if (p == checkTeammate1)
                                {
                                    targetPos = PitchDimensions.ClampToPitch(_restartPos + new Vector2D(awardTeam.AttackDirection * 9.5f, (_restartPos.Y >= 0 ? -7.5f : 7.5f)), 2.5f);
                                }
                                else if (p == checkTeammate2)
                                {
                                    targetPos = PitchDimensions.ClampToPitch(_restartPos + new Vector2D(awardTeam.AttackDirection * 12.5f, (_restartPos.Y >= 0 ? 6.5f : -6.5f)), 2.5f);
                                }
                            }
                            else
                            {
                                // Attacking free kick: attackers line up onside on the edge of the penalty area to attack the cross/rebound
                                if (p.Role == PlayerRole.ST || p.Role == PlayerRole.CAM || p.Role == PlayerRole.LW || p.Role == PlayerRole.RW)
                                {
                                    float lineX = (awardTeam.AttackDirection > 0) ? MathF.Min(maxLegalOnsideX, 39.5f) : MathF.Max(maxLegalOnsideX, -39.5f);
                                    float boxY = MathUtils.Clamp(p.HomePosition.Y * 0.45f, -9.5f, 9.5f);
                                    targetPos = new Vector2D(lineX, boxY);
                                }
                            }
                        }
                        else if (distFkToGoal <= 34.0f && (p == oppMarker1 || p == oppMarker2))
                        {
                            // Defensive 2-Man Wall: positioned 9.3m from ball directly on the line to goal!
                            Vector2D toGoalDir = (oppGoalCenter - _restartPos).Normalized();
                            Vector2D wallPerp = new Vector2D(-toGoalDir.Y, toGoalDir.X);
                            float wallOffset = (p == oppMarker1) ? -0.55f : 0.55f;
                            targetPos = PitchDimensions.ClampToPitch(_restartPos + toGoalDir * 9.35f + wallPerp * wallOffset, 1.5f);
                        }
                    }
                    else if (isCorner && p.Role != PlayerRole.GK)
                    {
                        float goalX = (awardTeam.AttackDirection > 0) ? PitchDimensions.HalfLength : -PitchDimensions.HalfLength;
                        float attackDir = awardTeam.AttackDirection;
                        float cornerSign = MathF.Sign(_restartPos.Y == 0 ? 1f : _restartPos.Y);

                        Vector2D nearPostPos = new Vector2D(goalX - attackDir * 5.5f, cornerSign * 4.2f);
                        Vector2D farPostPos = new Vector2D(goalX - attackDir * 7.5f, -cornerSign * 5.0f);
                        Vector2D disruptorPos = new Vector2D(goalX - attackDir * 11.0f, 0.0f);
                        Vector2D cutbackPos = new Vector2D(goalX - attackDir * 19.0f, MathUtils.Clamp(p.HomePosition.Y * 0.30f, -6.0f, 6.0f));

                        if (p.TeamId == awardTeam.TeamId)
                        {
                            switch (p.SetPieceAttackingRole)
                            {
                                case SetPieceAttackingRole.NearPostRunner:
                                    targetPos = nearPostPos;
                                    break;
                                case SetPieceAttackingRole.FarPostTarget:
                                    targetPos = farPostPos;
                                    break;
                                case SetPieceAttackingRole.PenaltySpotDisruptor:
                                    targetPos = disruptorPos;
                                    break;
                                case SetPieceAttackingRole.CutbackLurker:
                                    targetPos = cutbackPos;
                                    break;
                                case SetPieceAttackingRole.ShortCornerSupport:
                                    targetPos = new Vector2D(_restartPos.X - attackDir * 6.5f, _restartPos.Y - cornerSign * 6.5f);
                                    break;
                                case SetPieceAttackingRole.RestDefenseAnchor:
                                    targetPos = new Vector2D(0.0f, (p.Role == PlayerRole.RB ? 18.0f : -18.0f));
                                    break;
                                default:
                                    targetPos = new Vector2D(goalX - attackDir * 14.0f, MathUtils.Clamp(p.HomePosition.Y * 0.30f, -8.0f, 8.0f));
                                    break;
                            }
                        }
                        else
                        {
                            switch (p.SetPieceDefendingRole)
                            {
                                case SetPieceDefendingRole.NearPostGuard:
                                    targetPos = new Vector2D(goalX - attackDir * 3.5f, cornerSign * 2.2f);
                                    break;
                                case SetPieceDefendingRole.Central6YardAnchor:
                                    targetPos = new Vector2D(goalX - attackDir * 4.5f, 0.0f);
                                    break;
                                case SetPieceDefendingRole.ManToManAerialMarker:
                                    int mIdx = p.Number % 3;
                                    Vector2D markedTarget = (mIdx == 0) ? nearPostPos : ((mIdx == 1) ? farPostPos : disruptorPos);
                                    targetPos = markedTarget + new Vector2D(attackDir * 0.85f, 0.0f);
                                    break;
                                case SetPieceDefendingRole.EdgeOfBoxPatroller:
                                    targetPos = cutbackPos + new Vector2D(attackDir * 1.5f, 0.0f);
                                    break;
                                case SetPieceDefendingRole.CounterAttackOutlet:
                                    targetPos = new Vector2D(goalX - attackDir * 25.0f, 0.0f);
                                    break;
                                default:
                                    targetPos = new Vector2D(goalX - attackDir * 8.5f, MathUtils.Clamp(p.HomePosition.Y * 0.30f, -6.0f, 6.0f));
                                    break;
                            }
                        }
                    }

                    // Opponents distance & goal-side rules (IFAB Law 15: 2.0m on Throw-Ins; Law 13: >= 9.15m & backline goal-side on Free Kicks/Corners)
                    if (!isPenalty && !isGoalKick && p.TeamId == oppTeam.TeamId)
                    {
                        // Prevent defenders on Free Kicks from camping behind the kicker to manufacture an artificial offside line past the ball
                        if (isDirectFreeKick || _pendingSetPieceType == "OFFSIDE_FREE_KICK")
                        {
                            bool isDefLineRole = (p.Role == PlayerRole.CB || p.Role == PlayerRole.LB || p.Role == PlayerRole.RB || p.Role == PlayerRole.DM);
                            float restartDepthAtt = _restartPos.X * awardTeam.AttackDirection;
                            if (isDefLineRole && restartDepthAtt < PitchDimensions.HalfLength - 11.0f)
                            {
                                float goalSideLimitX = _restartPos.X + awardTeam.AttackDirection * 9.5f;
                                if (awardTeam.AttackDirection > 0 && targetPos.X < goalSideLimitX)
                                {
                                    targetPos = new Vector2D(MathF.Min(PitchDimensions.HalfLength - 3.0f, goalSideLimitX), targetPos.Y);
                                }
                                else if (awardTeam.AttackDirection < 0 && targetPos.X > goalSideLimitX)
                                {
                                    targetPos = new Vector2D(MathF.Max(-PitchDimensions.HalfLength + 3.0f, goalSideLimitX), targetPos.Y);
                                }
                            }
                        }

                        float minLegalDist = isThrowIn ? 2.5f : 9.15f;
                        float distToBall = targetPos.DistanceTo(_restartPos);
                        if (distToBall < minLegalDist)
                        {
                            Vector2D retreatDir = (targetPos - _restartPos).Normalized();
                            if (retreatDir.LengthSquared() < 0.01f) retreatDir = new Vector2D(-oppTeam.AttackDirection, 0f);
                            targetPos = PitchDimensions.ClampToPitch(_restartPos + retreatDir * (minLegalDist + 0.5f), 1.0f);
                        }
                    }

                    p.TargetPosition = targetPos;
                    float distToAnchor = p.Position.DistanceTo(targetPos);
                    float settleTolerance = 2.5f;
                    bool isThrowInParticipant = isThrowIn && (p == checkTeammate1 || p == checkTeammate2 || p == checkTeammate3);
                    if (isThrowIn)
                    {
                        if (isThrowInParticipant && distToAnchor > settleTolerance) allSettled = false;
                        if (p.TeamId == oppTeam.TeamId && p.Position.DistanceTo(_restartPos) < 2.0f) allSettled = false;
                    }
                    else
                    {
                        if (distToAnchor > settleTolerance) allSettled = false;
                    }

                    if (p != taker)
                    {
                        ClearDeadBallSprintState(p);
                    }
                    // Keep all non-taker players continuously moving into favorable positions throughout BOTH Repositioning and RefereeVerification (no statue freeze!)
                    float walkSpeed;
                    if (_setPiecePhase == SetPiecePhase.RefereeVerification)
                    {
                        walkSpeed = isThrowIn
                            ? ((distToAnchor > 10.0f) ? 5.5f : (distToAnchor > 4.5f ? 4.2f : (distToAnchor > 1.5f ? 2.6f : 1.65f)))
                            : ((distToAnchor > 10.0f) ? 4.6f : (distToAnchor > 3.5f ? 3.1f : (distToAnchor > 1.2f ? 1.85f : 1.25f)));
                    }
                    else
                    {
                        walkSpeed = isThrowIn && distToAnchor > 8.0f
                            ? 5.5f
                            : ((distToAnchor > 15.0f) ? 4.8f : (distToAnchor > 6.0f ? 3.8f : (distToAnchor > 2.5f ? 2.2f : 1.35f)));
                    }
                    p.DesiredFacing = (_restartPos - p.Position).LengthSquared() > 0.01f
                        ? (_restartPos - p.Position).Normalized()
                        : p.Facing;
                    p.ApplyForce(Steering.Arrive(p, targetPos, walkSpeed, slowingRadius: 1.4f));
                    p.ApplyForce(Steering.Separate(p, _allPlayers, minDistance: 2.5f, maxForce: 12.0f));
                    p.UpdateKinematics(dt);
                }

                // Officials update
                for (int o = 0; o < 3; o++) Officials[o].Update(Ball.Position, Vector2D.Zero, HomeTeam, AwayTeam, dt);

                Vector2D checkTakerSpot = isThrowIn 
                    ? new Vector2D(MathUtils.Clamp(_restartPos.X, -PitchDimensions.HalfLength + 1.5f, PitchDimensions.HalfLength - 1.5f), (_restartPos.Y > 0) ? PitchDimensions.HalfWidth - 0.55f : -PitchDimensions.HalfWidth + 0.55f)
                    : clampedRestartSpot;
                // Require the actual designated taker to physically arrive right next to the ball/touchline spot (no ghost set pieces!)
                bool takerReady = (taker != null && taker.Position.DistanceSquaredTo(checkTakerSpot) <= (isThrowIn ? 1.25f : 0.72f));

                switch (_setPiecePhase)
                {
                    case SetPiecePhase.Repositioning:
                        // Phase 1: Players jog/walk into tactical positions; throw-ins proceed early ONLY if a ready unmarked option exists, else wait patiently
                        bool quickBeneficialThrow = isThrowIn && takerReady && HasReadyThrowInOption(awardTeam, oppTeam, taker!, _restartPos);
                        bool throwInCanProceed = isThrowIn && takerReady && (quickBeneficialThrow || allSettled || _stateTimer <= 1.8f);
                        if ((takerReady && allSettled) || throwInCanProceed || (takerReady && _stateTimer <= 0.5f))
                        {
                            _settledHoldTimer += dt;
                            if (_settledHoldTimer >= 0.15f)
                            {
                                _setPiecePhase = SetPiecePhase.RefereeVerification;
                                _refereePauseTimer = 0f;
                            }
                        }
                        else
                        {
                            _settledHoldTimer = 0f;
                        }
                        break;

                    case SetPiecePhase.RefereeVerification:
                        // Phase 2: Referee verification pause while taker sets ball/feet; outfield players remain free to adjust into favorable lanes
                        _refereePauseTimer += dt;

                        if (taker != null) taker.Velocity = Vector2D.Zero;

                        if (isDirectFreeKick)
                        {
                            Vector2D wallCheckSpot = _restartPos + ((oppGoalCenter - _restartPos).Normalized() * 4.6f);
                            Officials[0].TargetPosition = wallCheckSpot;
                        }
                        else if (isPenalty)
                        {
                            Officials[0].TargetPosition = new Vector2D(oppGoalCenter.X - awardTeam.AttackDirection * 4.0f, 3.5f);
                        }
                        else if (isCorner)
                        {
                            Officials[0].TargetPosition = new Vector2D(_restartPos.X - awardTeam.AttackDirection * 7.5f, _restartPos.Y * 0.70f);
                        }
                        else if (isThrowIn)
                        {
                            Officials[0].TargetPosition = new Vector2D(_restartPos.X, _restartPos.Y * 0.75f);
                        }

                        if (_refereePauseTimer >= _refereeRequiredPause)
                        {
                            _setPiecePhase = SetPiecePhase.WhistleAndRunUp;
                            _takerRunUpTimer = 0f;

                            // Phase 3: Whistle signal
                            if (Logger.EnableActionLogging && taker != null)
                            {
                                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, taker, "WHISTLE_SIGNAL", _restartPos, $"Referee blows whistle for {_pendingSetPieceType}");
                            }
                        }
                        break;

                    case SetPiecePhase.WhistleAndRunUp:
                        // Phase 3: Taker physically approaches ball/touchline up to playable reach before release
                        _takerRunUpTimer += dt;
                        bool takerCloseToRelease = (taker != null && taker.Position.DistanceSquaredTo(checkTakerSpot) <= (isThrowIn ? 1.25f : 0.72f));
                        if (taker != null && (!takerCloseToRelease || (!isThrowIn && _takerRunUpTimer < 0.25f)))
                        {
                            float runUpSpeed = takerCloseToRelease ? 3.8f : 8.2f;
                            taker.ApplyForce(Steering.Seek(taker, checkTakerSpot, runUpSpeed));
                            taker.UpdateKinematics(dt);
                            if (Logger.EnableAnomalyTracking)
                            {
                                Logger.AuditTick(CurrentTick, Clock.ElapsedSeconds, _allPlayers, Ball, State, HomeTeam, AwayTeam, dt, isDeadTime: true);
                            }
                            return;
                        }

                        _setPiecePhase = SetPiecePhase.Repositioning;
                        _settledHoldTimer = 0f;
                        _refereePauseTimer = 0f;
                        _takerRunUpTimer = 0f;
                        if (taker != null) ClearDeadBallSprintState(taker);

                        if (isThrowIn && taker != null)
                        {
                            ExecuteThrowIn(taker, awardTeam, oppTeam);
                        }
                        else if (isPenalty && taker != null)
                        {
                            ExecutePenaltyKick(taker, awardTeam, oppTeam);
                        }
                        else if (isGoalKick && taker != null)
                        {
                            ExecuteGoalKick(taker, awardTeam, oppTeam);
                        }
                        else if (_pendingSetPieceType == "OFFSIDE_FREE_KICK" && taker != null)
                        {
                            ExecuteOffsideFreeKick(taker, awardTeam, oppTeam);
                        }
                        else if (isDirectFreeKick && taker != null)
                        {
                            ExecuteDirectFreeKick(taker, awardTeam, oppTeam);
                        }
                        else if (isCorner && taker != null)
                        {
                            ExecuteCornerKick(taker, awardTeam, oppTeam);
                        }
                        else
                        {
                            State = MatchState.InPlay;
                            if (taker != null)
                            {
                                Ball.SetOwner(taker);
                                taker.ActionCooldown = 0.35f;
                                taker.BallControlCooldown = 0.0f;
                            }
                        }
                        if (Logger.EnableAnomalyTracking)
                        {
                            Logger.AuditTick(CurrentTick, Clock.ElapsedSeconds, _allPlayers, Ball, State, HomeTeam, AwayTeam, dt, isDeadTime: true);
                        }
                        EnforceInTransitReceiverSpeedFloor();
                        return;
                }

                // Do NOT trigger a ghost restart when _stateTimer hits 0 if taker still hasn't physically arrived at the spot!
                if (_stateTimer <= 0f && (takerReady || _stateTimer <= -10.0f))
                {
                    if (taker != null && !takerReady)
                    {
                        // Last-resort direct arrival step if blocked across long pitch
                        taker.Position = checkTakerSpot;
                    }
                    _setPiecePhase = SetPiecePhase.Repositioning;
                    _settledHoldTimer = 0f;
                    _refereePauseTimer = 0f;
                    _takerRunUpTimer = 0f;
                    if (taker != null) ClearDeadBallSprintState(taker);

                    if (isThrowIn && taker != null) ExecuteThrowIn(taker, awardTeam, oppTeam);
                    else if (isPenalty && taker != null) ExecutePenaltyKick(taker, awardTeam, oppTeam);
                    else if (isGoalKick && taker != null) ExecuteGoalKick(taker, awardTeam, oppTeam);
                    else if (_pendingSetPieceType == "OFFSIDE_FREE_KICK" && taker != null) ExecuteOffsideFreeKick(taker, awardTeam, oppTeam);
                    else if (isDirectFreeKick && taker != null) ExecuteDirectFreeKick(taker, awardTeam, oppTeam);
                    else if (isCorner && taker != null) ExecuteCornerKick(taker, awardTeam, oppTeam);
                    else
                    {
                        State = MatchState.InPlay;
                        if (taker != null)
                        {
                            Ball.SetOwner(taker);
                            taker.ActionCooldown = 0.35f;
                            taker.BallControlCooldown = 0.0f;
                        }
                    }
                    if (Logger.EnableAnomalyTracking)
                    {
                        Logger.AuditTick(CurrentTick, Clock.ElapsedSeconds, _allPlayers, Ball, State, HomeTeam, AwayTeam, dt, isDeadTime: true);
                    }
                    EnforceInTransitReceiverSpeedFloor();
                    return;
                }
                if (Logger.EnableAnomalyTracking)
                {
                    Logger.AuditTick(CurrentTick, Clock.ElapsedSeconds, _allPlayers, Ball, State, HomeTeam, AwayTeam, dt, isDeadTime: true);
                }
                EnforceInTransitReceiverSpeedFloor();
                return;
            }

            // Standard in-play timer
            if (_stateTimer > 0f)
            {
                _stateTimer -= dt;
                if (_stateTimer <= 0f)
                {
                    State = MatchState.InPlay;
                }
            }

            Clock.Tick(dt, isDeadTime: false);
            int curMatchMin = (int)(Clock.ElapsedSeconds / 60f);
            if (curMatchMin != HomeTeam.LastAdaptedMinute)
            {
                int homeDiff = Stats.HomeGoals - Stats.AwayGoals;
                int prevHomeSwitches = HomeTeam.DynamicTacticalSwitchesCount;
                int prevAwaySwitches = AwayTeam.DynamicTacticalSwitchesCount;

                HomeTeam.AdaptAttributesForMinute(curMatchMin, homeDiff, Stats.HomePossessionPercent, AwayTeam.Tactics.Style);
                AwayTeam.AdaptAttributesForMinute(curMatchMin, -homeDiff, Stats.AwayPossessionPercent, HomeTeam.Tactics.Style);

                if (HomeTeam.DynamicTacticalSwitchesCount > prevHomeSwitches)
                {
                    Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.KickOff, 0,
                        $"TACTICAL SHIFT! {HomeTeam.LastTacticalShiftLog}", Vector2D.Zero, HomeTeam.GetStriker()));
                }
                if (AwayTeam.DynamicTacticalSwitchesCount > prevAwaySwitches)
                {
                    Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.KickOff, 1,
                        $"TACTICAL SHIFT! {AwayTeam.LastTacticalShiftLog}", Vector2D.Zero, AwayTeam.GetStriker()));
                }
            }
            if (_isShotInFlight)
            {
                _shotFlightTime += dt;
                Ball.ShotFlightTime = _shotFlightTime;
            }
            else
            {
                _shotFlightTime = 0f;
                Ball.ShotFlightTime = 0f;
            }

            if (Ball.Owner == null && _pendingOffside != null)
            {
                _passFlightTime += dt;
            }
            else
            {
                _passFlightTime = 0f;
            }

            // 6-condition release loop for sprint-latched runners
            for (int i = 0; i < 22; i++)
            {
                var p = _allPlayers[i];
                if (p.IsSprintLatched)
                {
                    bool shouldRelease = false;
                    p.SprintLatchTimer -= dt;

                    if (State != MatchState.InPlay)
                    {
                        shouldRelease = true;
                    }
                    else if (p.Position.DistanceTo(Ball.Position) <= Ball.PhysicalContactRadius)
                    {
                        shouldRelease = true;
                        if (Ball.IsThroughBall)
                        {
                            p.DribblePace = DribblePaceState.SprintBurst;
                        }
                    }
                    else if (Ball.LastTouchTeamId != -1 && Ball.LastTouchTeamId != p.TeamId)
                    {
                        shouldRelease = true;
                    }
                    else if (!PitchDimensions.IsInsidePitch(Ball.Position, 0.50f))
                    {
                        shouldRelease = true;
                    }
                    else if (Ball.Velocity.LengthSquared() < 0.04f)
                    {
                        shouldRelease = true;
                    }
                    else if (Ball.Owner != null && Ball.Owner != p)
                    {
                        shouldRelease = true;
                    }
                    else if (p.SprintLatchTimer <= 0f)
                    {
                        if (Ball.IntendedReceiver == p && Ball.Owner == null && Ball.Velocity.LengthSquared() > 0.5f)
                        {
                            // In-transit pass receiver: bypass timer expiry while ball is in flight
                        }
                        else
                        {
                            shouldRelease = true;
                        }
                    }

                    if (shouldRelease)
                    {
                        p.ReleaseSprintLatch();
                    }
                }
            }

            Ball.Update(dt);
            if (Ball.Height <= 0.05f)
            {
                _consecutiveAerialHeaders = 0;
            }
            if (_refereeTouchCooldown > 0f)
            {
                _refereeTouchCooldown = MathF.Max(0f, _refereeTouchCooldown - dt);
            }

            // Update Match Officials and check IFAB Law 9 referee-ball contact
            for (int o = 0; o < 3; o++)
            {
                Officials[o].Update(Ball.Position, Ball.Velocity, HomeTeam, AwayTeam, dt);
            }
            if (HandleRefereeBallCollision())
            {
                return;
            }

            // Physical Outfield Player Body Deflections & Shot Blocking
            HandleOutfieldBallDeflections(dt);

            // Update Goalkeeper Kinematic FSM stances (Wall Mode dwell & exit delay)
            UpdateGoalkeeperStances(dt);

            // Goalkeeper diving and shot-stopping intercept check (MUST run before CheckGoal!)
            HandleGoalkeeperSaves(dt);

            // Goal check
            if (MatchRules.CheckGoal(Ball, HomeTeam.AttackDirection, AwayTeam.AttackDirection, out int scoringTeamId))
            {
                for (int i = 0; i < 22; i++)
                {
                    _allPlayers[i].UpdateKinematics(dt);
                }
                HandleGoalScored(scoringTeamId);
                return;
            }

            // Out of bounds check
            if (MatchRules.CheckOutOfBounds(Ball, HomeTeam.AttackDirection, AwayTeam.AttackDirection, out MatchEventType restartType, out Vector2D restartPos, out int restartTeamId))
            {
                for (int i = 0; i < 22; i++)
                {
                    _allPlayers[i].UpdateKinematics(dt);
                }
                HandleOutOfBounds(restartType, restartPos, restartTeamId);
                return;
            }

            // In-Play Possession Time Accumulation (only during active control or active passing)
            if (Ball.Owner != null)
            {
                if (Ball.Owner.TeamId == 0) Stats.HomePossessionSeconds += dt;
                else if (Ball.Owner.TeamId == 1) Stats.AwayPossessionSeconds += dt;
            }
            else if (_pendingPasser != null)
            {
                if (Ball.Velocity.LengthSquared() < 0.04f)
                {
                    _pendingPasser = null;
                    _pendingReceiver = null;
                    Ball.IntendedReceiver = null;
                }
                else
                {
                    if (_pendingPasser.TeamId == 0) Stats.HomePossessionSeconds += dt;
                    else if (_pendingPasser.TeamId == 1) Stats.AwayPossessionSeconds += dt;
                }
            }

            int? currentPossessionTeamId = (Ball.Owner != null) 
                ? Ball.Owner.TeamId 
                : (_pendingPasser != null ? _pendingPasser.TeamId : (int?)null);

            bool homeHasBall = (currentPossessionTeamId == 0);
            bool awayHasBall = (currentPossessionTeamId == 1);
            HomeTeam.Formation.ApplyTacticalAnchors(HomeTeam, Ball.Position, homeHasBall, dt, AwayTeam);
            AwayTeam.Formation.ApplyTacticalAnchors(AwayTeam, Ball.Position, awayHasBall, dt, HomeTeam);

            UpdateOpportunisticPassInterceptions();
            if (CheckClearIntentOffsideInFlight())
            {
                return;
            }
            UpdateTeamMindAI(HomeTeam, AwayTeam, 0, dt);
            UpdateTeamMindAI(AwayTeam, HomeTeam, 11, dt);

            Vector2D? ownerPosBeforeKinematics = (Ball.Owner != null && !Ball.Owner.GkHoldingInHands && Ball.Owner.DribblePace != DribblePaceState.SprintBurst)
                ? Ball.Owner.Position
                : null;

            float matchEnduranceScale = 1.0f + MathF.Max(0f, Clock.ClockSpeedMultiplier - 1.0f) * 0.058f;
            for (int i = 0; i < 22; i++)
            {
                _allPlayers[i].UpdateKinematics(dt, matchEnduranceScale);
            }

            if (EvaluateExhaustionInjuries(dt))
            {
                return;
            }

            if (Ball.Owner != null && ownerPosBeforeKinematics.HasValue && !Ball.Owner.GkHoldingInHands && Ball.Owner.DribblePace != DribblePaceState.SprintBurst)
            {
                Ball.Position += Ball.Owner.Position - ownerPosBeforeKinematics.Value;
            }

            for (int i = 0; i < 22; i++)
            {
                var gkCheck = _allPlayers[i];
                if (gkCheck.Role != PlayerRole.GK || gkCheck.IsUnavailable) continue;
                int gkBoxSide = (gkCheck.AttackDirection != 0) ? -gkCheck.AttackDirection : ((gkCheck.TeamId == 0) ? -1 : 1);
                bool bodyOutsideBox = !PitchDimensions.IsInsidePenaltyArea(gkCheck.Position, gkBoxSide);
                bool carriedBallOutside = gkCheck.GkHoldingInHands && Ball.Owner == gkCheck && !PitchDimensions.IsInsidePenaltyArea(Ball.Position, gkBoxSide)
                    && (MathF.Abs(Ball.Position.X) < PitchDimensions.HalfLength - PitchDimensions.PenaltyAreaLength - 0.15f
                        || MathF.Abs(Ball.Position.Y) > PitchDimensions.PenaltyAreaHalfWidth + 0.15f);
                if (gkCheck.GkOutsideBoxHandballPending || (gkCheck.GkHoldingInHands && bodyOutsideBox) || carriedBallOutside)
                {
                    Vector2D spot = carriedBallOutside ? Ball.Position : gkCheck.Position;
                    HandleGkHandballOutsideBox(gkCheck, spot);
                    return;
                }
            }

            HandleBallContests(dt);

            Vector2D? ownerPosBeforeCol = (Ball.Owner != null && !Ball.Owner.GkHoldingInHands && Ball.Owner.DribblePace != DribblePaceState.SprintBurst)
                ? Ball.Owner.Position
                : null;
            ResolvePlayerBodyCollisions();
            if (Ball.Owner != null && ownerPosBeforeCol.HasValue && !Ball.Owner.GkHoldingInHands && Ball.Owner.DribblePace != DribblePaceState.SprintBurst)
            {
                Ball.Position += Ball.Owner.Position - ownerPosBeforeCol.Value;
            }

            EnforceInTransitReceiverSpeedFloor();

            if (Logger.EnableAnomalyTracking)
            {
                Logger.AuditTick(CurrentTick, Clock.ElapsedSeconds, _allPlayers, Ball, State, HomeTeam, AwayTeam, dt, isDeadTime: false);
            }

            // Clock halves and FIFA Stoppage Time (with IFAB Law 7.4 penalty + promising final-third attack extension)
            float targetHalfTime = Clock.GetTotalTargetTimeForCurrentHalf();

            if (!ShouldExtendHalfPastCutoff(targetHalfTime))
            {
                if (Clock.CurrentHalf == 1 && Clock.ElapsedSeconds >= targetHalfTime)
                {
                    AdvanceToSecondHalf();
                }
                else if (Clock.CurrentHalf == 2 && Clock.ElapsedSeconds >= targetHalfTime)
                {
                    State = MatchState.FullTime;
                    Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.FullTime, -1, "Full Time Whistle", Vector2D.Zero));
                    if (Logger.EnableActionLogging)
                    {
                        Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, HomeTeam.GetStriker(), "FULL_TIME", Vector2D.Zero, "Match ended");
                        Logger.FlushToFile();
                    }
                    if (MindTelemetry.EnableMindLogging)
                    {
                        MindTelemetry.FlushToFile();
                    }
                }
            }
        }

        private bool ShouldExtendHalfPastCutoff(float targetHalfTime)
        {
            if (Clock.ElapsedSeconds < targetHalfTime) return false;

            // IFAB Law 7.4 mandatory extension: half never ends while a penalty kick awaits execution
            if (State == MatchState.SetPiecePending && _pendingSetPieceType == "PENALTY_KICK")
            {
                return true;
            }

            float halfScale = (Clock.HalfDurationSeconds < 2700f) ? (Clock.HalfDurationSeconds / 2700f) : 1.0f;
            float maxExtension = 90.0f * halfScale;
            if (Clock.ElapsedSeconds >= targetHalfTime + maxExtension)
            {
                return false;
            }

            if (_isShotInFlight) return true;

            // Extend if ball is in attacking final third with attacking team pressing/in possession against defense
            if (MathF.Abs(Ball.Position.X) >= PitchDimensions.HalfLength - 24.0f)
            {
                int attackedGoalDir = (Ball.Position.X >= 0f) ? 1 : -1;
                Team attackingTeam = (HomeTeam.AttackDirection == attackedGoalDir) ? HomeTeam : AwayTeam;
                if (Ball.Owner?.TeamId == attackingTeam.TeamId || _pendingPasser?.TeamId == attackingTeam.TeamId)
                {
                    return true;
                }
                if (Ball.Owner == null && MathF.Abs(Ball.Position.X) >= 34.0f && MathF.Abs(Ball.Position.Y) <= 22.0f)
                {
                    return true;
                }
            }

            return false;
        }

        private bool CheckClearIntentOffsideInFlight()
        {
            if (_pendingOffside == null || Ball.Owner != null || State != MatchState.InPlay)
            {
                return false;
            }

            Team? attTeam = (_pendingOffside.AttackingTeamId == 0) ? HomeTeam : (_pendingOffside.AttackingTeamId == 1 ? AwayTeam : null);
            Team? defTeam = (_pendingOffside.AttackingTeamId == 0) ? AwayTeam : (_pendingOffside.AttackingTeamId == 1 ? HomeTeam : null);
            if (attTeam == null || defTeam == null)
            {
                return false;
            }

            // IFAB Law 11 ("Wait & See"): Do NOT whistle immediately on kick. Allow the pass to develop so
            // an opponent can intercept/deliberately play the ball or an onside teammate can play it.
            // Pre-touch whistle is permitted ONLY when:
            //   (A) An offside attacker closely attempts to play / challenges a close ball impacting an opponent/GK (Law 11.2), OR
            //   (B) Ball arrival to the offside target is imminent AND no defender can intercept AND no onside teammate can play it.

            // (A) Law 11.2 â€” Interfering with an opponent on a close ball
            if (_passFlightTime >= 0.16f)
            {
                for (int i = 0; i < attTeam.Players.Count; i++)
                {
                    var att = attTeam.Players[i];
                    if (att.IsUnavailable || !_pendingOffside.IsPlayerOffside(att)) continue;
                    float distBall = att.Position.DistanceTo(Ball.Position);
                    if (distBall > 2.2f) continue;

                    Vector2D toBall = Ball.Position - att.Position;
                    bool activelyEngaging = att.State == PlayerState.ChasingBall || att.IsSprintLatched
                        || (toBall.LengthSquared() > 0.01f && att.Velocity.Dot(toBall.Normalized()) > 0.4f)
                        || distBall <= 1.25f;
                    if (!activelyEngaging) continue;

                    for (int o = 0; o < defTeam.Players.Count; o++)
                    {
                        var def = defTeam.Players[o];
                        if (def.IsUnavailable) continue;
                        if (def.Position.DistanceTo(att.Position) <= 2.4f && def.Position.DistanceTo(Ball.Position) <= 2.6f)
                        {
                            HandleOffsideWhistle(att);
                            return true;
                        }
                    }
                }
            }

            // (B) IFAB Wait-and-See Resolution â€” Imminent arrival exclusively to offside target with zero defender/onside-teammate intervention possible
            var target = Ball.IntendedReceiver;
            if (target != null && !target.IsUnavailable && _pendingOffside.IsPlayerOffside(target))
            {
                float distToBall = target.Position.DistanceTo(Ball.Position);
                float ballSpeed = Ball.Velocity.Length();
                Vector2D toBall = Ball.Position - target.Position;
                bool movingIntoPlay = target.State == PlayerState.ChasingBall || target.IsSprintLatched
                    || (toBall.LengthSquared() > 0.01f && target.Velocity.Dot(toBall.Normalized()) > 0.5f)
                    || distToBall <= 2.4f;
                bool ballMovingTowardTarget = ballSpeed > 1.5f
                    && (target.Position - Ball.Position).Dot(Ball.Velocity) > 0f;

                float ballEtaToTarget = (ballSpeed > 1.0f) ? (distToBall / ballSpeed) : 99f;
                bool isArrivalImminent = (distToBall <= 2.4f) || (ballEtaToTarget <= 0.18f && distToBall <= 4.2f);

                if (movingIntoPlay && ballMovingTowardTarget && isArrivalImminent)
                {
                    float targetEta = MathF.Min(ballEtaToTarget, distToBall / MathF.Max(1.0f, target.Attributes.GetMaxSprintSpeed()));

                    // If ANY active defender can still intercept the ball before the offside attacker touches it, keep play alive!
                    for (int o = 0; o < defTeam.Players.Count; o++)
                    {
                        var def = defTeam.Players[o];
                        if (def.IsUnavailable) continue;
                        float defDistToBall = def.Position.DistanceTo(Ball.Position);
                        float defDistToSeg = MathUtils.DistancePointToSegment(def.Position, Ball.Position, target.Position, out _);
                        float defMaxSpeed = MathF.Max(1.0f, def.Attributes.GetMaxSprintSpeed());
                        float defEta = defDistToSeg / defMaxSpeed;
                        if (defDistToBall <= distToBall + 0.65f || defEta <= targetEta + 0.14f)
                        {
                            return false;
                        }
                    }

                    // If ANY active onside teammate can still play the ball, keep play alive (IFAB Law 11)!
                    for (int t = 0; t < attTeam.Players.Count; t++)
                    {
                        var tm = attTeam.Players[t];
                        if (tm == target || tm == _pendingPasser || tm.IsUnavailable || tm.Role == PlayerRole.GK) continue;
                        if (_pendingOffside.IsPlayerOffside(tm)) continue;

                        float tmDistToBall = tm.Position.DistanceTo(Ball.Position);
                        float tmDistToSeg = MathUtils.DistancePointToSegment(tm.Position, Ball.Position, target.Position, out _);
                        float tmEta = tmDistToSeg / MathF.Max(1.0f, tm.Attributes.GetMaxSprintSpeed());
                        if (tmDistToBall <= distToBall + 0.50f || tmEta <= targetEta + 0.12f)
                        {
                            return false;
                        }
                    }

                    HandleOffsideWhistle(target);
                    return true;
                }
            }

            return false;
        }

        public void AdvanceToSecondHalf()
        {
            Clock.AdvanceToSecondHalf();
            for (int i = 0; i < 22; i++)
            {
                _allPlayers[i].ApplyHalfTimeRecovery();
                _allPlayers[i].HomePosition = Vector2D.Zero;
            }

            // IFAB Law 8: Teams change ends and attack opposite goals for the second half
            HomeTeam.AttackDirection = -HomeTeam.AttackDirection;
            AwayTeam.AttackDirection = -AwayTeam.AttackDirection;

            HomeTeam.Formation.ApplyTacticalAnchors(HomeTeam, Vector2D.Zero, false);
            AwayTeam.Formation.ApplyTacticalAnchors(AwayTeam, Vector2D.Zero, true);

            for (int i = 0; i < 11; i++)
            {
                var hp = HomeTeam.Players[i];
                if (!hp.IsUnavailable)
                {
                    Vector2D hpos = (hp.Role == PlayerRole.GK)
                        ? new Vector2D((-HomeTeam.AttackDirection * PitchDimensions.HalfLength) + (HomeTeam.AttackDirection * 2.5f), 0f)
                        : hp.HomePosition;
                    if (hp.Role != PlayerRole.GK && hpos.X * HomeTeam.AttackDirection > -0.5f)
                    {
                        hpos = new Vector2D(-HomeTeam.AttackDirection * 0.8f, hpos.Y);
                    }
                    hp.Reset(hpos, new Vector2D(HomeTeam.AttackDirection, 0f));
                }

                var ap = AwayTeam.Players[i];
                if (!ap.IsUnavailable)
                {
                    Vector2D apos = (ap.Role == PlayerRole.GK)
                        ? new Vector2D((-AwayTeam.AttackDirection * PitchDimensions.HalfLength) + (AwayTeam.AttackDirection * 2.5f), 0f)
                        : ap.HomePosition;
                    if (ap.Role != PlayerRole.GK && apos.X * AwayTeam.AttackDirection > -0.5f)
                    {
                        apos = new Vector2D(-AwayTeam.AttackDirection * 0.8f, apos.Y);
                    }
                    ap.Reset(apos, new Vector2D(AwayTeam.AttackDirection, 0f));
                }
            }

            SetupKickOff(1);
            if (Logger.EnableAnomalyTracking)
            {
                Logger.SyncPlayerPositions(_allPlayers);
            }
            Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.HalfTime, -1, "Half Time Whistle", Vector2D.Zero));
            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, HomeTeam.GetStriker(), "HALF_TIME", Vector2D.Zero, "First half concluded");
            }
        }

        public static void ResolveBodyCollisionPair(Player p1, Player p2)
        {
            const float PlayerRadius = 0.425f;
            const float MinDist = PlayerRadius * 2.0f; // 0.85m diameter
            const float MinDistSq = MinDist * MinDist;

            Vector2D delta = p1.Position - p2.Position;
            float distSq = delta.LengthSquared();
            if (distSq < MinDistSq)
            {
                float dist;
                Vector2D normal;
                if (distSq > 0.0001f)
                {
                    dist = MathF.Sqrt(distSq);
                    normal = delta / dist;
                }
                else
                {
                    // Deterministic separation normal when two players occupy the exact same coordinate
                    dist = 0f;
                    int hash = ((p1.Id * 73) + (p2.Id * 37)) & 15;
                    float angle = hash * (MathF.PI / 8f);
                    normal = new Vector2D(MathF.Cos(angle), MathF.Sin(angle));
                }

                float overlap = MinDist - dist;

                float bli1 = MathF.Max(20f, Player.CalculateBodyLeverageIndex(p1));
                float bli2 = MathF.Max(20f, Player.CalculateBodyLeverageIndex(p2));
                float totalBli = bli1 + bli2;
                float ratio1 = bli2 / totalBli; // p1 displacement share
                float ratio2 = bli1 / totalBli; // p2 displacement share

                // Baumgarte position projection strong enough to counter single-tick sprint tunneling without teleporting
                float stepCorrection = MathF.Min(0.08f, overlap * 0.55f);
                p1.Position += normal * (stepCorrection * ratio1);
                p2.Position -= normal * (stepCorrection * ratio2);

                // Cancel inward relative velocity along collision normal so players do not keep driving through each other;
                // feather shallow shoulder grazes (< 0.16m overlap) so moving players deflect smoothly instead of halting in 1 tick
                Vector2D relVel = p1.Velocity - p2.Velocity;
                float approachVel = relVel.Dot(normal);
                if (approachVel < 0f)
                {
                    float normalDamp = (overlap < 0.16f) ? MathUtils.Clamp(0.15f + (overlap / 0.16f) * 0.85f, 0.15f, 1.0f) : 1.0f;
                    Vector2D impulse = normal * (-approachVel * 1.05f * normalDamp);
                    p1.Velocity += impulse * ratio1;
                    p2.Velocity -= impulse * ratio2;
                }

                // Tangential shoulder-slip deflection breaks symmetric head-on / crowd deadlocks
                if (overlap > 0.05f && relVel.LengthSquared() < 6.0f)
                {
                    Vector2D tangent = new Vector2D(-normal.Y, normal.X);
                    float tangDot = relVel.Dot(tangent);
                    float slipSign = (MathF.Abs(tangDot) > 0.15f) ? MathF.Sign(tangDot) : ((p1.Id < p2.Id) ? 1.0f : -1.0f);
                    float slipMag = MathF.Min(1.25f, overlap * 2.5f);
                    p1.Velocity += tangent * (slipSign * slipMag * ratio1);
                    p2.Velocity -= tangent * (slipSign * slipMag * ratio2);
                }

                if (overlap > 0.12f)
                {
                    p1.BodyBalance = MathF.Max(0.25f, p1.BodyBalance - overlap * (ratio1 * 0.70f));
                    p2.BodyBalance = MathF.Max(0.25f, p2.BodyBalance - overlap * (ratio2 * 0.70f));
                }
            }
        }

        public void ResolvePlayerBodyCollisions()
        {
            for (int i = 0; i < 22; i++)
            {
                var p1 = _allPlayers[i];
                if (p1.IsUnavailable) continue;
                for (int j = i + 1; j < 22; j++)
                {
                    var p2 = _allPlayers[j];
                    if (p2.IsUnavailable) continue;
                    ResolveBodyCollisionPair(p1, p2);
                }
            }
        }

        #region Run-009 Implementations

        public MentalityState CurrentMentalityState => (Ball != null && Ball.Owner != null) ? Ball.Owner.MentalityState : default;

        public static float CalculateBodyLeverageIndex(Player p) => Player.CalculateBodyLeverageIndex(p);

        public static bool EvaluateTackleContest(Player tackler, Player carrier, Ball ball)
        {
            float distToCarrier = tackler.Position.DistanceTo(carrier.Position);
            if (distToCarrier > Ball.PhysicalContactRadius)
                return false;

            float approachAngle = (carrier.Velocity.LengthSquared() > 0.1f)
                ? Vector2D.AngleBetween(-carrier.Velocity, tackler.Position - carrier.Position)
                : 0.0f;
            bool isFrontOrSide = approachAngle < (MathF.PI * 0.65f); // < 117 degrees
            float inertiaBonus = (isFrontOrSide && carrier.Velocity.LengthSquared() > 0.1f)
                ? (1.0f + (carrier.Velocity.Length() / 9.0f) * 0.35f)
                : 1.0f;

            float tacklerPower = ((Player.CalculateBodyLeverageIndex(tackler) * 0.50f) + (tackler.Attributes.StandTackle * 0.50f)) * inertiaBonus;
            float carrierStability = (Player.CalculateBodyLeverageIndex(carrier) * 0.60f) + (carrier.Attributes.Balance * 0.40f) * carrier.BodyBalance;

            return tacklerPower >= carrierStability;
        }

        public static float CalculateDynamicPressureIndex(Player carrier, Team oppTeam, int homeScore, int awayScore, float elapsedSeconds)
        {
            float rawProximity = 0f;
            if (oppTeam != null)
            {
                for (int i = 0; i < oppTeam.Players.Count; i++)
                {
                    var opp = oppTeam.Players[i];
                    float dist = carrier.Position.DistanceTo(opp.Position);
                    if (dist < 5.0f)
                    {
                        float normDist = dist / 5.0f;
                        float weight = (1.0f - normDist) * (1.0f - normDist); // Quadratic falloff
                        float oppQuality = (opp.Attributes.DefendingOverall / 100f) * 0.60f + (opp.Attributes.Aggression / 100f) * 0.40f;
                        rawProximity += weight * oppQuality;
                    }
                }
            }
            float instantProximity = MathF.Min(1.0f, rawProximity);
            float elapsedRatio = System.Math.Clamp(elapsedSeconds / 5400f, 0.0f, 1.0f);
            int goalMargin = System.Math.Abs(homeScore - awayScore);
            float scorelineFactor = (goalMargin == 0) ? 1.0f : ((goalMargin == 1) ? 0.75f : ((goalMargin == 2) ? 0.35f : 0.10f));
            float matchTension = (elapsedRatio > 0.65f)
                ? MathF.Min(1.0f, 0.25f + 0.75f * ((elapsedRatio - 0.65f) / 0.35f) * scorelineFactor)
                : (elapsedRatio * 0.25f * scorelineFactor);
            float fatiguePenalty = System.Math.Clamp((100f - carrier.Energy) / 80f, 0.0f, 1.0f);
            return System.Math.Clamp((instantProximity * 0.50f) + (matchTension * 0.30f) + (fatiguePenalty * 0.20f), 0.0f, 1.0f);
        }

        public static float CalculateShieldingStability(Player carrier)
        {
            float bli = Player.CalculateBodyLeverageIndex(carrier);
            return (bli * 0.60f + carrier.Attributes.Balance * 0.40f) * carrier.BodyBalance;
        }

        public static float CalculateChallengerTacklePower(Player challenger)
        {
            float bli = Player.CalculateBodyLeverageIndex(challenger);
            return (bli * 0.50f + challenger.Attributes.StandTackle * 0.50f);
        }

        public static float CalculateTotalAerialReach(Player player)
        {
            float standingHeadHeight = player.HeightCm / 100.0f;
            float verticalLeap = (player.Attributes.Jumping / 99.0f) * 0.75f;
            float aerialBonus = player.Attributes.HasPlayStyle(PlayStyle.Aerial) ? 0.20f : 0.0f;
            return standingHeadHeight + verticalLeap + aerialBonus;
        }

        public static float CalculateGoalkeeperMaxJumpReach(Player gk)
        {
            return (gk.HeightCm / 100.0f) * (1.25f + (gk.Attributes.Jumping / 99.0f) * 0.10f);
        }

        public static float CalculateGoalkeeperLateralArmSpan(Player gk)
        {
            return (gk.HeightCm / 100.0f) * 0.52f;
        }

        public static SetPieceAttackingRole GetAttackingCornerRole(Player player, Team team) => player.SetPieceAttackingRole;

        public static SetPieceDefendingRole GetDefendingCornerRole(Player player, Team team) => player.SetPieceDefendingRole;

        public static bool ResolveTackleAttempt(Player carrier, Player challenger, Ball ball)
        {
            float distToBall = challenger.Position.DistanceTo(ball.Position);
            if (distToBall > Ball.PhysicalContactRadius)
            {
                challenger.ActionCooldown = 0.45f;
                return false;
            }

            if (carrier.IsShielding || carrier.DribblePace == DribblePaceState.ShieldingTouch)
            {
                float shieldingStability = CalculateShieldingStability(carrier);
                float challengerPower = CalculateChallengerTacklePower(challenger);
                if (shieldingStability >= challengerPower)
                {
                    challenger.BodyBalance = MathF.Max(0.30f, challenger.BodyBalance - 0.25f);
                    challenger.ActionCooldown = 0.65f;
                    return false;
                }
            }

            ball.SetOwner(challenger);
            ball.Position = challenger.Position + challenger.Facing * Ball.PhysicalContactRadius;
            ball.Velocity = challenger.Velocity;
            challenger.ActionCooldown = 0.50f;
            if (carrier.DribblePace == DribblePaceState.SprintBurst || carrier.Velocity.Length() > 6.0f)
            {
                carrier.BodyBalance = MathF.Max(0.20f, carrier.BodyBalance - 0.40f);
            }
            return true;
        }

        public bool IsPanicClearanceActive { get; set; } = false;

        /// <summary>
        /// Evaluates non-contact muscular exhaustion injuries each live physics tick.
        /// Hazard stays 0 when fresh or conserving pace; scales sharply under heavy MatchStamina/BurstStamina depletion.
        /// Serious strains stop play and restart via IFAB Law 5/8 dropped ball; minor strains force a 0.80x limp.
        /// </summary>
        private bool EvaluateExhaustionInjuries(float dt)
        {
            if (State != MatchState.InPlay) return false;

            for (int i = 0; i < 22; i++)
            {
                var p = _allPlayers[i];
                if (p.IsUnavailable || p.Role == PlayerRole.GK) continue;

                float hazardPerSec = p.ComputeExhaustionInjuryHazardPerSecond();
                if (hazardPerSec <= 0f) continue;

                if (_injuryRng.NextDouble() < (hazardPerSec * dt))
                {
                    bool escalatesToSerious = p.IsMinorInjured || (p.MatchStamina < 15f && _injuryRng.NextDouble() < 0.28);
                    if (escalatesToSerious)
                    {
                        if (!p.IsMinorInjured)
                        {
                            if (p.TeamId == 0) Stats.HomeInjuries++;
                            else Stats.AwayInjuries++;
                        }
                        int preferredRestartTeam = (Ball.Owner != null) ? Ball.Owner.TeamId : (Ball.LastTouchTeamId != -1 ? Ball.LastTouchTeamId : (1 - p.TeamId));
                        Vector2D stopSpot = Ball.Position;
                        p.InjuryType = "Exhaustion muscle injury (forced off)";
                        Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.PlayerInjured, p.TeamId,
                            $"EXHAUSTION INJURY! #{p.Number} {p.Name} ({p.Position.X:F1}m, {p.Position.Y:F1}m) pulls up with a severe muscle strain [Stamina: {p.MatchStamina:F0}%] and is forced off!",
                            p.Position, p));
                        RemoveInjuredPlayerFromPitch(p);
                        Clock.RecordDeadTime(20.0f);
                        HandleDroppedBallRestart(stopSpot, preferredRestartTeam);
                        return true;
                    }
                    else
                    {
                        if (p.TeamId == 0) Stats.HomeInjuries++;
                        else Stats.AwayInjuries++;
                        p.IsMinorInjured = true;
                        p.InjuryType = "Exhaustion muscle strain";
                        p.BurstStamina = 0f;
                        p.BodyBalance = MathF.Min(p.BodyBalance, 0.40f);
                        Log.Add(new MatchEvent(Clock.ElapsedSeconds, MatchEventType.PlayerInjured, p.TeamId,
                            $"STRAIN! #{p.Number} {p.Name} ({p.Position.X:F1}m, {p.Position.Y:F1}m) tweaks a muscle from exhaustion [Stamina: {p.MatchStamina:F0}%] and limps on.",
                            p.Position, p));
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// Enforces IFAB Law 9 when a moving ball strikes the on-field Referee within geometric reach (&lt;= 0.535m):
        /// deflects off the referee, and stops play for a Law 8 Dropped Ball only if it stays in bounds AND
        /// heads directly into goal, changes possession, or launches a promising attack. Otherwise play continues.
        /// </summary>
        private bool HandleRefereeBallCollision()
        {
            if (State != MatchState.InPlay || Ball.Owner != null || _refereeTouchCooldown > 0f || Ball.Height > 1.85f || Ball.Velocity.LengthSquared() < 0.25f)
            {
                return false;
            }

            float dist = Ball.Position.DistanceTo(Referee.Position);
            if (dist > PhysicalContactReach)
            {
                return false;
            }

            Vector2D preHitVel = Ball.Velocity;
            float preSpeed = preHitVel.Length();
            Vector2D normal = (dist > 0.001f) ? ((Ball.Position - Referee.Position) / dist) : -preHitVel.Normalized();
            float vn = preHitVel.Dot(normal);
            Vector2D deflectedVel = (vn < 0f) ? (preHitVel - normal * (1.55f * vn)) : (preHitVel * 0.65f);
            float maxDeflectSpeed = preSpeed * 0.70f;
            if (deflectedVel.Length() > maxDeflectSpeed && deflectedVel.LengthSquared() > 0.0001f)
            {
                deflectedVel = deflectedVel.Normalized() * maxDeflectSpeed;
            }

            Ball.Velocity = deflectedVel;
            Ball.Position = Referee.Position + normal * (PhysicalContactReach + 0.02f);
            Ball.IntendedReceiver = null;
            Ball.IsDeflectionOrHeader = true;
            _pendingPasser = null;
            _pendingReceiver = null;
            _isShotInFlight = false;
            _refereeTouchCooldown = 0.50f;

            if (!PitchDimensions.IsInsidePitch(Ball.Position))
            {
                return false;
            }

            bool entersGoalMouth = false;
            if (MathF.Abs(Ball.Velocity.X) > 1.0f)
            {
                float targetGoalX = (Ball.Velocity.X > 0f) ? PitchDimensions.HalfLength : -PitchDimensions.HalfLength;
                float tGoal = (targetGoalX - Ball.Position.X) / Ball.Velocity.X;
                if (tGoal > 0f && tGoal <= 2.5f)
                {
                    float yAtGoal = Ball.Position.Y + Ball.Velocity.Y * tGoal;
                    if (MathF.Abs(yAtGoal) <= PitchDimensions.GoalHalfWidth + 0.5f)
                    {
                        entersGoalMouth = true;
                    }
                }
            }

            Vector2D projPos = PitchDimensions.ClampToPitch(Ball.Position + Ball.Velocity * 0.45f, 0.5f);
            float minHomeDistSq = float.MaxValue;
            float minAwayDistSq = float.MaxValue;
            for (int i = 0; i < 22; i++)
            {
                var p = _allPlayers[i];
                if (p.IsUnavailable) continue;
                float dSq = p.Position.DistanceSquaredTo(projPos);
                if (p.TeamId == 0 && dSq < minHomeDistSq) minHomeDistSq = dSq;
                else if (p.TeamId == 1 && dSq < minAwayDistSq) minAwayDistSq = dSq;
            }

            float minHomeDist = MathF.Sqrt(minHomeDistSq);
            float minAwayDist = MathF.Sqrt(minAwayDistSq);
            bool possessionChanged = (Ball.LastTouchTeamId == 0 && minAwayDist + 0.5f < minHomeDist)
                || (Ball.LastTouchTeamId == 1 && minHomeDist + 0.5f < minAwayDist);

            Team? receivingTeam = (minHomeDist < minAwayDist) ? HomeTeam : ((minAwayDist < minHomeDist) ? AwayTeam : null);
            bool promisingAttack = false;
            if (receivingTeam != null && projPos.X * receivingTeam.AttackDirection > 16.0f)
            {
                Team oppTeam = (receivingTeam.TeamId == 0) ? AwayTeam : HomeTeam;
                float minOppDefDistSq = float.MaxValue;
                for (int i = 0; i < oppTeam.Players.Count; i++)
                {
                    var def = oppTeam.Players[i];
                    if (def.IsUnavailable || def.Role == PlayerRole.GK) continue;
                    float dSq = def.Position.DistanceSquaredTo(projPos);
                    if (dSq < minOppDefDistSq) minOppDefDistSq = dSq;
                }
                if (minOppDefDistSq > 4.5f * 4.5f)
                {
                    promisingAttack = true;
                }
            }

            if (entersGoalMouth || possessionChanged || promisingAttack)
            {
                int preferredTeam = (Ball.LastTouchTeamId == 0 || Ball.LastTouchTeamId == 1) ? Ball.LastTouchTeamId : 0;
                HandleDroppedBallRestart(Referee.Position, preferredTeam, "IFAB Law 9: Ball struck referee");
                return true;
            }

            if (Logger.EnableActionLogging)
            {
                Logger.LogAction(CurrentTick, Clock.ElapsedSeconds, HomeTeam.Players[0], "REFEREE_DEFLECTION_PLAY_ON", Referee.Position,
                    $"Ball glanced off referee at ({Referee.Position.X:F1}m, {Referee.Position.Y:F1}m) with no Law 9 stoppage trigger");
            }
            return false;
        }

        #endregion
    }
}
