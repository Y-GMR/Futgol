namespace Futgol.Engine.Logging
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using Futgol.Engine.Core;
    using Futgol.Engine.Entities;
    using Futgol.Engine.Math;
    public class ActionRecord
    {
        public int Tick { get; set; }
        public float TimeSeconds { get; set; }
        public int PlayerId { get; set; }
        public int PlayerNumber { get; set; }
        public string PlayerName { get; set; } = string.Empty;
        public int TeamId { get; set; }
        public PlayerRole Role { get; set; }
        public string Action { get; set; } = string.Empty;
        public Vector2D Position { get; set; }
        public float Score { get; set; }
        public string Details { get; set; } = string.Empty;

        public string FormattedTime => $"{(int)(TimeSeconds / 60):D2}:{(TimeSeconds % 60):00.00}";
    }

    public enum AnomalyCategory
    {
        CoordinateCorruption,
        KinematicSpeedSpike,
        DisplacementTeleport,
        PitchBoundaryBreach,
        PlayerClipping,
        ActionDeadlock,
        TacticalCollapse,
        GoalkeeperViolation,
        BallPhysicsAnomaly
    }

    public enum AnomalySeverity
    {
        Warning,
        Violation,
        Critical
    }

    public struct PlayerFrameRecord
    {
        public int Id;
        public int Number;
        public PlayerRole Role;
        public int TeamId;
        public Vector2D Position;
        public Vector2D Velocity;
        public PlayerState State;
        public Vector2D Facing;
        public string TacticalRole;
    }

    public class KinematicAnomalyFrame
    {
        public int Tick;
        public float TimeSeconds;
        public string Signature = string.Empty;
        public int CulpritId;
        public Vector2D BallPosition;
        public Vector2D BallVelocity;
        public float BallHeight;
        public PlayerFrameRecord[] Players = new PlayerFrameRecord[22];
    }

    public struct KinematicSnapshot
    {
        public int Tick { get; set; }
        public float GameTime { get; set; }
        public byte MatchState { get; set; }
        public int CarrierId { get; set; }
        public int FirstDefenderId { get; set; }
        public int SecondDefenderId { get; set; }
        public float BallX { get; set; }
        public float BallY { get; set; }
        public float BallZ { get; set; }
        public float BallVx { get; set; }
        public float BallVy { get; set; }
        public float BallVz { get; set; }
    }

    public class AnomalyRecord
    {
        public int Tick { get; set; }
        public float TimeSeconds { get; set; }
        public AnomalyCategory Category { get; set; }
        public AnomalySeverity Severity { get; set; }
        public int? PlayerId { get; set; }
        public int? PlayerNumber { get; set; }
        public string PlayerName { get; set; } = string.Empty;
        public int? TeamId { get; set; }
        public Vector2D Position { get; set; }
        public string Description { get; set; } = string.Empty;
        public float MetricValue { get; set; }

        public string FormattedTime => $"{(int)(TimeSeconds / 60):D2}:{(TimeSeconds % 60):00.00}";
    }

    public class PlayerKinematicTrack
    {
        public int PlayerId { get; set; }
        public int PlayerNumber { get; set; }
        public string PlayerName { get; set; } = string.Empty;
        public PlayerRole Role { get; set; }
        public int TeamId { get; set; }
        public float TotalDistanceMeters { get; set; }
        public float MaxSpeed { get; set; }
        public float SpeedSum { get; set; }
        public int SpeedSamples { get; set; }
        public float AverageSpeed => SpeedSamples > 0 ? SpeedSum / SpeedSamples : 0f;
        public float SprintTimeSeconds { get; set; }
        public float JogTimeSeconds { get; set; }
        public float WalkTimeSeconds { get; set; }
        public float MinX { get; set; } = 999f;
        public float MaxX { get; set; } = -999f;
        public float MinY { get; set; } = 999f;
        public float MaxY { get; set; } = -999f;
        public Dictionary<string, int> ActionCounts { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<PlayerState, float> StateSeconds { get; } = new();

        public void RecordAction(string action)
        {
            if (ActionCounts.TryGetValue(action, out int count))
                ActionCounts[action] = count + 1;
            else
                ActionCounts[action] = 1;
        }

        public void AddStateTime(PlayerState state, float dt)
        {
            if (StateSeconds.TryGetValue(state, out float secs))
                StateSeconds[state] = secs + dt;
            else
                StateSeconds[state] = dt;
        }
    }

    public class MatchTelemetryLogger
    {
        public bool EnableActionLogging { get; set; } = false;
        public bool EnableAnomalyTracking { get; set; } = true;
        public string LogFilePath { get; set; } = "logs/match_actions.log";
        public List<ActionRecord> ActionHistory { get; } = new(8192);
        public List<string> DetectedAnomalies { get; } = new();
        public List<AnomalyRecord> AnomalyRecords { get; } = new();
        public Dictionary<int, PlayerKinematicTrack> PlayerTracks { get; } = new();

        public KinematicSnapshot[] Snapshots { get; } = new KinematicSnapshot[6000];
        public int SnapshotCount { get; private set; } = 0;

        public int RicochetDeflectionsCount { get; set; } = 0;
        public int OffsideRetreatSprintsCount { get; set; } = 0;
        public int ComposedCarryingCount { get; set; } = 0;

        private readonly Vector2D[] _lastPlayerPositions = new Vector2D[32];
        private readonly int[] _stationaryTicks = new int[32];
        private readonly int[] _dormancyTicks = new int[32];
        private readonly int[] _anchorDriftCooldown = new int[32];
        private readonly int[] _outOfBoundsCooldown = new int[32];
        private readonly int[,] _playerOverlapTicks = new int[32, 32];
        private Player? _previousBallOwner = null;
        private int _ownerStartTick = 0;
        private int? _ownerPasserId = null;
        private bool _isInitialized = false;

        private readonly KinematicAnomalyFrame[] _anomalyFrameBuffer;
        private int _anomalyFrameHead = 0;
        private int _anomalyFrameCount = 0;
        private int _proximityIdlingViolationCount = 0;
        private readonly int[] _playerProximityIdleTicks = new int[32];

        public MatchTelemetryLogger()
        {
            _anomalyFrameBuffer = new KinematicAnomalyFrame[64];
            for (int i = 0; i < 64; i++)
            {
                _anomalyFrameBuffer[i] = new KinematicAnomalyFrame();
            }
        }

        public void LogAnomaly(string signature, int tick, float timeSeconds, int culpritId, Vector2D ballPos, Vector2D ballVel, float ballHeight = 0f, Player[]? players = null)
        {
            int slot = _anomalyFrameHead % 64;
            var frame = _anomalyFrameBuffer[slot];
            _anomalyFrameHead++;
            if (_anomalyFrameCount < 64) _anomalyFrameCount++;

            frame.Tick = tick;
            frame.TimeSeconds = timeSeconds;
            frame.Signature = signature;
            frame.CulpritId = culpritId;
            frame.BallPosition = ballPos;
            frame.BallVelocity = ballVel;
            frame.BallHeight = ballHeight;

            if (players != null)
            {
                int count = System.Math.Min(players.Length, 22);
                for (int i = 0; i < count; i++)
                {
                    var p = players[i];
                    if (p != null)
                    {
                        frame.Players[i].Id = p.Id;
                        frame.Players[i].Number = p.Number;
                        frame.Players[i].Role = p.Role;
                        frame.Players[i].TeamId = p.TeamId;
                        frame.Players[i].Position = p.Position;
                        frame.Players[i].Velocity = p.Velocity;
                        frame.Players[i].State = p.State;
                        frame.Players[i].Facing = p.Facing;
                        frame.Players[i].TacticalRole = p.State.ToString();
                    }
                }
            }

            if (signature.Contains("BAD_PLAY_IGNORED_BALL", StringComparison.OrdinalIgnoreCase) ||
                signature.Contains("IDLE", StringComparison.OrdinalIgnoreCase) ||
                signature.Contains("PROXIMITY", StringComparison.OrdinalIgnoreCase))
            {
                _proximityIdlingViolationCount++;
            }
        }

        public IReadOnlyList<KinematicAnomalyFrame> GetCapturedKinematicFrames()
        {
            var list = new List<KinematicAnomalyFrame>(_anomalyFrameCount);
            if (_anomalyFrameHead <= 64)
            {
                for (int i = 0; i < _anomalyFrameHead; i++)
                {
                    list.Add(_anomalyFrameBuffer[i]);
                }
            }
            else
            {
                int start = _anomalyFrameHead - 64;
                for (int i = start; i < _anomalyFrameHead; i++)
                {
                    list.Add(_anomalyFrameBuffer[i % 64]);
                }
            }
            return list;
        }

        public int GetProximityIdlingViolationCount() => _proximityIdlingViolationCount;

        public void SyncPlayerPositions(Player[] allPlayers)
        {
            if (allPlayers == null) return;
            for (int i = 0; i < allPlayers.Length && i < _lastPlayerPositions.Length; i++)
            {
                if (allPlayers[i] != null)
                {
                    _lastPlayerPositions[i] = allPlayers[i].Position;
                }
            }
        }

        public void LogAction(int tick, float time, Player player, string action, Vector2D pos, string details, float score = 0f)
        {
            if (!EnableActionLogging) return;

            var record = new ActionRecord
            {
                Tick = tick,
                TimeSeconds = time,
                PlayerId = player.Id,
                PlayerNumber = player.Number,
                PlayerName = player.Name,
                TeamId = player.TeamId,
                Role = player.Role,
                Action = action,
                Position = pos,
                Details = details,
                Score = score
            };

            if (string.Equals(action, "RICOCHET_DEFLECTION", StringComparison.OrdinalIgnoreCase))
                RicochetDeflectionsCount++;
            else if (string.Equals(action, "OFFSIDE_RETREAT_SPRINT", StringComparison.OrdinalIgnoreCase))
                OffsideRetreatSprintsCount++;
            else if (string.Equals(action, "COMPOSED_CARRYING", StringComparison.OrdinalIgnoreCase))
                ComposedCarryingCount++;

            ActionHistory.Add(record);

            int trackKey = (player.TeamId * 100) + player.Id;
            if (PlayerTracks.TryGetValue(trackKey, out var track))
            {
                track.RecordAction(action);
            }
        }

        public void RecordAnomaly(int tick, float time, AnomalyCategory category, AnomalySeverity severity,
            Player? player, string description, Vector2D pos, float metricValue = 0f)
        {
            var record = new AnomalyRecord
            {
                Tick = tick,
                TimeSeconds = time,
                Category = category,
                Severity = severity,
                PlayerId = player?.Id,
                PlayerNumber = player?.Number,
                PlayerName = player?.Name ?? "N/A",
                TeamId = player?.TeamId,
                Position = pos,
                Description = description,
                MetricValue = metricValue
            };

            AnomalyRecords.Add(record);
            string formatted = $"[{record.FormattedTime} | Tick {tick:D5}] [{severity.ToString().ToUpperInvariant()}] {category}: {description} at ({pos.X:F1}m, {pos.Y:F1}m)";
            DetectedAnomalies.Add(formatted);
        }

        public void AuditTick(int tick, float time, Player[] allPlayers, Ball ball, MatchState state,
            Team homeTeam, Team awayTeam, float dt, bool isDeadTime)
        {
            if (!EnableAnomalyTracking) return;

            // Kickoff Goalkeeper Spatial Violation Anomaly Audit Contract (AC-1.3, AMB-10)
            if (state == MatchState.KickOff || state == MatchState.ResettingToPositions)
            {
                for (int i = 0; i < allPlayers.Length; i++)
                {
                    var p = allPlayers[i];
                    if (p.Role == PlayerRole.GK && p.Position.Length() < 30.0f)
                    {
                        RecordAnomaly(tick, time, AnomalyCategory.GoalkeeperViolation, AnomalySeverity.Violation, p,
                            $"Goalkeeper displaced near center circle ({p.Position.Length():F1}m from center) during kickoff/reset at ({p.Position.X:F1}m, {p.Position.Y:F1}m)", p.Position);
                    }
                }
            }

            // Initialize Player Tracks on first tick
            if (!_isInitialized)
            {
                for (int i = 0; i < allPlayers.Length; i++)
                {
                    var p = allPlayers[i];
                    int trackKey = (p.TeamId * 100) + p.Id;
                    if (!PlayerTracks.ContainsKey(trackKey))
                    {
                        PlayerTracks[trackKey] = new PlayerKinematicTrack
                        {
                            PlayerId = p.Id,
                            PlayerNumber = p.Number,
                            PlayerName = p.Name,
                            Role = p.Role,
                            TeamId = p.TeamId
                        };
                    }
                    _lastPlayerPositions[i] = p.Position;
                }
                _isInitialized = true;
            }

            // Instant Turnover Pass Tracking (AC-5.3)
            Player? currentOwner = ball.Owner;
            if (currentOwner != _previousBallOwner)
            {
                if (_previousBallOwner != null)
                {
                    bool isDispossessedByOpponent = (currentOwner != null && currentOwner.TeamId != _previousBallOwner.TeamId);
                    bool isLooseTurnover = (currentOwner == null && _previousBallOwner.LastPasserId > 0);
                    if (isDispossessedByOpponent || isLooseTurnover)
                    {
                        int retentionTicks = tick - _ownerStartTick;
                        float retentionSec = retentionTicks * dt;
                        if (_ownerPasserId.HasValue && _ownerPasserId.Value > 0 && _previousBallOwner.LastPasserId > 0 && retentionTicks < 75)
                        {
                            string opponentInfo = currentOwner != null ? $"by #{currentOwner.Number} {currentOwner.Name}" : "(loose ball)";
                            RecordAnomaly(tick, time, AnomalyCategory.TacticalCollapse, AnomalySeverity.Warning, _previousBallOwner,
                                $"Instant turnover pass: #{_previousBallOwner.Number} {_previousBallOwner.Name} dispossessed after {retentionTicks} ticks ({retentionSec:F2}s retention) {opponentInfo}",
                                _previousBallOwner.Position, retentionSec);
                        }
                    }
                }

                _previousBallOwner = currentOwner;
                _ownerStartTick = tick;
                _ownerPasserId = currentOwner?.LastPasserId;
            }
            else if (_previousBallOwner != null && !_ownerPasserId.HasValue && currentOwner?.LastPasserId != null)
            {
                _ownerPasserId = currentOwner.LastPasserId;
            }

            // 1. Non-finite / Coordinate Corruption Checks
            if (float.IsNaN(ball.Position.X) || float.IsNaN(ball.Position.Y) || float.IsInfinity(ball.Position.X) || float.IsInfinity(ball.Position.Y))
            {
                RecordAnomaly(tick, time, AnomalyCategory.CoordinateCorruption, AnomalySeverity.Critical, null,
                    "Ball position is NaN or Infinity", ball.Position);
            }
            if (float.IsNaN(ball.Velocity.X) || float.IsNaN(ball.Velocity.Y) || float.IsInfinity(ball.Velocity.X) || float.IsInfinity(ball.Velocity.Y))
            {
                RecordAnomaly(tick, time, AnomalyCategory.CoordinateCorruption, AnomalySeverity.Critical, null,
                    "Ball velocity is NaN or Infinity", ball.Position);
            }

            // 2. Ball Physics Anomalies
            float ballSpeed = ball.Velocity.Length();
            if (ballSpeed > 45.0f)
            {
                RecordAnomaly(tick, time, AnomalyCategory.BallPhysicsAnomaly, AnomalySeverity.Warning, null,
                    $"Ball supersonic velocity spike: {ballSpeed:F1} m/s", ball.Position, ballSpeed);
            }
            if (ball.Height < -0.05f || ball.Height > 30.0f)
            {
                RecordAnomaly(tick, time, AnomalyCategory.BallPhysicsAnomaly, AnomalySeverity.Warning, null,
                    $"Ball vertical bounds breach: {ball.Height:F2}m", ball.Position, ball.Height);
            }

            // 3. Player Kinematics, Boundaries & Trajectories
            for (int i = 0; i < allPlayers.Length; i++)
            {
                var p = allPlayers[i];
                if (p.IsUnavailable)
                {
                    _lastPlayerPositions[i] = p.Position;
                    _stationaryTicks[i] = 0;
                    _dormancyTicks[i] = 0;
                    _playerProximityIdleTicks[i] = 0;
                    continue;
                }
                int trackKey = (p.TeamId * 100) + p.Id;
                if (!PlayerTracks.TryGetValue(trackKey, out var track))
                {
                    track = new PlayerKinematicTrack
                    {
                        PlayerId = p.Id,
                        PlayerNumber = p.Number,
                        PlayerName = p.Name,
                        Role = p.Role,
                        TeamId = p.TeamId
                    };
                    PlayerTracks[trackKey] = track;
                }

                // Check Coordinate Validity
                if (float.IsNaN(p.Position.X) || float.IsNaN(p.Position.Y) || float.IsInfinity(p.Position.X) || float.IsInfinity(p.Position.Y))
                {
                    RecordAnomaly(tick, time, AnomalyCategory.CoordinateCorruption, AnomalySeverity.Critical, p,
                        $"Player #{p.Number} {p.Name} position is NaN or Infinity", p.Position);
                    continue;
                }

                Vector2D delta = p.Position - _lastPlayerPositions[i];
                float dist = delta.Length();
                float speed = dist / dt;

                // Record kinematic totals ONLY during live in-play time so dead-time teleports (kickoffs, set pieces, goals)
                // never inflate MaxSpeed (e.g. 20.5 m/s) or distort sprint/distance totals.
                if (!isDeadTime && state == MatchState.InPlay)
                {
                    track.TotalDistanceMeters += dist;
                    track.SpeedSum += speed;
                    track.SpeedSamples++;
                    if (speed > track.MaxSpeed) track.MaxSpeed = speed;
                    if (p.Position.X < track.MinX) track.MinX = p.Position.X;
                    if (p.Position.X > track.MaxX) track.MaxX = p.Position.X;
                    if (p.Position.Y < track.MinY) track.MinY = p.Position.Y;
                    if (p.Position.Y > track.MaxY) track.MaxY = p.Position.Y;

                    if (speed > 5.8f) track.SprintTimeSeconds += dt;
                    else if (speed > 2.5f) track.JogTimeSeconds += dt;
                    else track.WalkTimeSeconds += dt;
                }

                track.AddStateTime(p.State, dt);

                // Teleportation / Displacement Snap Check
                if (!isDeadTime && dist > 0.35f)
                {
                    RecordAnomaly(tick, time, AnomalyCategory.DisplacementTeleport, AnomalySeverity.Violation, p,
                        $"Instantaneous teleport jump of {dist:F2}m in 0.02s tick (Speed: {speed:F1} m/s)", p.Position, dist);
                }

                // Speed Ceiling Check (Human max sprint ~12.5 m/s during active play)
                if (!isDeadTime && state == MatchState.InPlay && speed > 12.5f)
                {
                    RecordAnomaly(tick, time, AnomalyCategory.KinematicSpeedSpike, AnomalySeverity.Violation, p,
                        $"Speed exceeded physical human sprint ceiling: {speed:F2} m/s", p.Position, speed);
                }

                // Pitch Boundary Check during Live In-Play
                if (!isDeadTime && state == MatchState.InPlay)
                {
                    if (MathF.Abs(p.Position.X) > 53.0f || MathF.Abs(p.Position.Y) > 34.5f)
                    {
                        if (_outOfBoundsCooldown[i] <= 0)
                        {
                            RecordAnomaly(tick, time, AnomalyCategory.PitchBoundaryBreach, AnomalySeverity.Warning, p,
                                $"Player out of pitch boundaries at ({p.Position.X:F1}m, {p.Position.Y:F1}m)", p.Position);
                            _outOfBoundsCooldown[i] = 50; // Rate limit 1 second
                        }
                    }
                }
                if (_outOfBoundsCooldown[i] > 0) _outOfBoundsCooldown[i]--;

                // Movement Freeze Check during Live Play (only if player has ball or is within immediate challenge zone <3.0m)
                float distToBall = p.Position.DistanceTo(ball.Position);
                if (!isDeadTime && state == MatchState.InPlay && p.Role != PlayerRole.GK && dist < 0.001f && (p.HasBall || distToBall < 3.0f))
                {
                    _stationaryTicks[i]++;
                    if (_stationaryTicks[i] == 250) // 5.0 seconds of complete stillness in active zone
                    {
                        RecordAnomaly(tick, time, AnomalyCategory.ActionDeadlock, AnomalySeverity.Warning, p,
                            $"Outfield player stationary for >5.0s during live play near action zone ({distToBall:F1}m from ball)", p.Position);
                    }
                }
                else
                {
                    _stationaryTicks[i] = 0;
                }

                // AC-5.2: Outfield locomotion dormancy (>4.0s = 200 consecutive ticks at 50Hz during live play)
                if (!isDeadTime && state == MatchState.InPlay && p.Role != PlayerRole.GK)
                {
                    if (dist < 0.02f && speed < 0.08f)
                    {
                        _dormancyTicks[i]++;
                        if (_dormancyTicks[i] == 200)
                        {
                            RecordAnomaly(tick, time, AnomalyCategory.ActionDeadlock, AnomalySeverity.Warning, p,
                                $"Outfield player #{p.Number} {p.Name} locomotion dormancy for >4.0s (200 ticks) during live open play (speed: {speed:F2} m/s)", p.Position, speed);
                        }
                    }
                    else
                    {
                        _dormancyTicks[i] = 0;
                    }
                }
                else
                {
                    _dormancyTicks[i] = 0;
                }

                // AC-5.4: Tactical Anchor Drift (>18.0m from formation anchor)
                if (!isDeadTime && state == MatchState.InPlay && p.Role != PlayerRole.GK)
                {
                    if (p.TargetPosition != Vector2D.Zero && !(p.IsSprintLatched && ball.IsThroughBall && ball.IntendedReceiver == p))
                    {
                        float anchorDist = p.Position.DistanceTo(p.TargetPosition);
                        if (anchorDist > 18.0f)
                        {
                            if (_anchorDriftCooldown[i] <= 0)
                            {
                                RecordAnomaly(tick, time, AnomalyCategory.TacticalCollapse, AnomalySeverity.Warning, p,
                                    $"Outfield player #{p.Number} {p.Name} drifted {anchorDist:F1}m from tactical anchor (>18.0m)", p.Position, anchorDist);
                                _anchorDriftCooldown[i] = 50;
                            }
                        }
                    }
                }
                if (_anchorDriftCooldown[i] > 0) _anchorDriftCooldown[i]--;

                // Goalkeeper Violations
                if (p.Role == PlayerRole.GK)
                {
                    if (p.GkHoldingInHands && (MathF.Abs(p.Position.X) < 35.8f || MathF.Abs(p.Position.Y) > 20.3f))
                    {
                        RecordAnomaly(tick, time, AnomalyCategory.GoalkeeperViolation, AnomalySeverity.Violation, p,
                            $"Goalkeeper handling ball outside 18-yard box at ({p.Position.X:F1}m, {p.Position.Y:F1}m)", p.Position);
                    }
                    int gkAttDir = (p.AttackDirection != 0) ? p.AttackDirection : ((p.TeamId == 0) ? 1 : -1);
                    if (p.Position.X * gkAttDir > 5.0f)
                    {
                        RecordAnomaly(tick, time, AnomalyCategory.GoalkeeperViolation, AnomalySeverity.Warning, p,
                            $"Goalkeeper wandered into opposing half at ({p.Position.X:F1}m, {p.Position.Y:F1}m)", p.Position);
                    }
                }

                // Allow real human acceleration/braking ramp (~0.56s) before flagging proximity idling
                if (!isDeadTime && state == MatchState.InPlay && p.Role != PlayerRole.GK && ball.Owner == null && ball.Height <= 1.80f)
                {
                    if (distToBall <= 3.5f && p.FollowThroughDuration <= 0f && p.StunDuration <= 0f)
                    {
                        float effectiveSpeed = MathF.Max(speed, p.Velocity.Length());
                        if (effectiveSpeed < 2.0f)
                        {
                            _playerProximityIdleTicks[i]++;
                            if (_playerProximityIdleTicks[i] > 28)
                            {
                                LogAnomaly("BAD_PLAY_IGNORED_BALL", tick, time, p.Id, ball.Position, ball.Velocity, ball.Height, allPlayers);
                            }
                        }
                        else
                        {
                            _playerProximityIdleTicks[i] = 0;
                        }
                    }
                    else
                    {
                        _playerProximityIdleTicks[i] = 0;
                    }
                }
                else
                {
                    _playerProximityIdleTicks[i] = 0;
                }

                _lastPlayerPositions[i] = p.Position;
            }

            // 4. Player Clipping / Mesh Penetration Overlap (every 5 ticks)
            if (tick % 5 == 0 && !isDeadTime)
            {
                for (int i = 0; i < allPlayers.Length; i++)
                {
                    if (allPlayers[i].IsUnavailable) continue;
                    for (int j = i + 1; j < allPlayers.Length; j++)
                    {
                        if (allPlayers[j].IsUnavailable) continue;
                        if (allPlayers[i].Role == PlayerRole.GK && allPlayers[j].Role == PlayerRole.GK) continue;

                        float d = allPlayers[i].Position.DistanceTo(allPlayers[j].Position);
                        bool inContest = (ball.Position.DistanceTo(allPlayers[i].Position) < 3.0f) ||
                                         (allPlayers[i].State == PlayerState.Tackling || allPlayers[j].State == PlayerState.Tackling) ||
                                         (allPlayers[i].State == PlayerState.PressingCarrier || allPlayers[j].State == PlayerState.PressingCarrier) ||
                                         (allPlayers[i].State == PlayerState.MarkingOpponent || allPlayers[j].State == PlayerState.MarkingOpponent) ||
                                         (allPlayers[i].FollowThroughDuration > 0f || allPlayers[j].FollowThroughDuration > 0f);

                        if (d < 0.35f && !inContest)
                        {
                            _playerOverlapTicks[i, j] += 5;
                            if (_playerOverlapTicks[i, j] == 30) // 0.6s sustained clipping outside duels
                            {
                                RecordAnomaly(tick, time, AnomalyCategory.PlayerClipping, AnomalySeverity.Warning, allPlayers[i],
                                    $"Sustained body mesh clipping ({d:F2}m < 0.35m) between #{allPlayers[i].Number} {allPlayers[i].Name} and #{allPlayers[j].Number} {allPlayers[j].Name}",
                                    allPlayers[i].Position, d);
                            }
                        }
                        else
                        {
                            _playerOverlapTicks[i, j] = 0;
                        }
                    }
                }
            }

            // 5. Tactical Defensive Line Collapse Audit (every 50 ticks = 1s)
            if (tick % 50 == 0 && !isDeadTime)
            {
                float hSpread = CalculateDefenderSpread(homeTeam);
                float aSpread = CalculateDefenderSpread(awayTeam);

                if (hSpread < 6.0f)
                {
                    RecordAnomaly(tick, time, AnomalyCategory.TacticalCollapse, AnomalySeverity.Warning, null,
                        $"Home defensive line cluster collapse ({hSpread:F1}m < 6.0m)", homeTeam.Players[2].Position, hSpread);
                }
                else if (hSpread > 50.0f)
                {
                    RecordAnomaly(tick, time, AnomalyCategory.TacticalCollapse, AnomalySeverity.Warning, null,
                        $"Home defensive line over-extended ({hSpread:F1}m > 50.0m)", homeTeam.Players[2].Position, hSpread);
                }

                if (aSpread < 6.0f)
                {
                    RecordAnomaly(tick, time, AnomalyCategory.TacticalCollapse, AnomalySeverity.Warning, null,
                        $"Away defensive line cluster collapse ({aSpread:F1}m < 6.0m)", awayTeam.Players[2].Position, aSpread);
                }
                else if (aSpread > 50.0f)
                {
                    RecordAnomaly(tick, time, AnomalyCategory.TacticalCollapse, AnomalySeverity.Warning, null,
                        $"Away defensive line over-extended ({aSpread:F1}m > 50.0m)", awayTeam.Players[2].Position, aSpread);
                }
            }

            // 6. Kinematic Snapshot Tracing (AC-5.4)
            if (tick % 50 == 0 && SnapshotCount < Snapshots.Length)
            {
                Snapshots[SnapshotCount++] = new KinematicSnapshot
                {
                    Tick = tick,
                    GameTime = time,
                    MatchState = (byte)state,
                    CarrierId = ball.Owner?.Id ?? -1,
                    FirstDefenderId = -1,
                    SecondDefenderId = -1,
                    BallX = ball.Position.X,
                    BallY = ball.Position.Y,
                    BallZ = ball.Height,
                    BallVx = ball.Velocity.X,
                    BallVy = ball.Velocity.Y,
                    BallVz = ball.VerticalVelocity
                };
            }
        }

        private static float CalculateDefenderSpread(Team team)
        {
            float pairwiseDistSum = 0f;
            int pairs = 0;
            var defPlayers = team.Players;
            for (int i = 0; i < defPlayers.Count; i++)
            {
                if (defPlayers[i].Role == PlayerRole.GK) continue;
                for (int j = i + 1; j < defPlayers.Count; j++)
                {
                    if (defPlayers[j].Role == PlayerRole.GK) continue;
                    pairwiseDistSum += defPlayers[i].Position.DistanceTo(defPlayers[j].Position);
                    pairs++;
                }
            }
            return pairs > 0 ? (pairwiseDistSum / pairs) : 15.0f;
        }

        public string GenerateAnomalyReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=========================================================================================");
            sb.AppendLine($"           FUTGOL ENGINE ANOMALY AUDIT REPORT - TOTAL DETECTED: {AnomalyRecords.Count}");
            sb.AppendLine("=========================================================================================\n");

            var countsByCategory = new Dictionary<AnomalyCategory, int>();
            foreach (AnomalyCategory cat in Enum.GetValues<AnomalyCategory>())
            {
                countsByCategory[cat] = 0;
            }
            foreach (var a in AnomalyRecords)
            {
                countsByCategory[a.Category]++;
            }

            sb.AppendLine("--- ANOMALY INCIDENCE BREAKDOWN BY CATEGORY ---");
            foreach (var kvp in countsByCategory)
            {
                string status = kvp.Value == 0 ? "[CLEAN / PASS]" : $"[FAIL: {kvp.Value} INCIDENTS]";
                sb.AppendLine($"  - {kvp.Key,-26} : {kvp.Value,4} incidents  {status}");
            }
            sb.AppendLine();

            if (AnomalyRecords.Count == 0)
            {
                sb.AppendLine("[VERDICT]: ZERO ANOMALIES DETECTED. Simulation demonstrated complete kinematic, tactical, and geometric integrity.\n");
            }
            else
            {
                sb.AppendLine("--- DETAILED ANOMALY LOG ENTRIES (FIRST 50) ---");
                int limit = System.Math.Min(50, AnomalyRecords.Count);
                for (int i = 0; i < limit; i++)
                {
                    var a = AnomalyRecords[i];
                    sb.AppendLine($"[{a.FormattedTime} | Tick {a.Tick:D5}] [{a.Severity}] {a.Category} | #{a.PlayerNumber} {a.PlayerName} -> {a.Description} at ({a.Position.X:F1}m, {a.Position.Y:F1}m)");
                }
                if (AnomalyRecords.Count > limit)
                {
                    sb.AppendLine($"... and {AnomalyRecords.Count - limit} additional anomaly records truncated.");
                }
                sb.AppendLine();
            }

            return sb.ToString();
        }

        public string GeneratePlayerTrackingReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine("===============================================================================================================================");
            sb.AppendLine("                                      FULL MATCH 22-PLAYER KINEMATIC & ACTION TRACKING REPORT                                 ");
            sb.AppendLine("===============================================================================================================================\n");
            sb.AppendLine($"{"#",3} {"Player",-16} {"Role",-4} {"Team",-4} {"Dist(km)",9} {"MaxSpd",8} {"AvgSpd",8} {"Sprint(s)",10} {"Jog(s)",8} {"Walk(s)",8} {"X Range",14} {"Y Range",14} {"Top Actions",-25}");
            sb.AppendLine(new string('-', 127));

            foreach (var kvp in PlayerTracks)
            {
                var t = kvp.Value;
                string teamTag = t.TeamId == 0 ? "HOME" : "AWAY";
                float distKm = t.TotalDistanceMeters / 1000f;
                string xRange = $"[{t.MinX:F1}, {t.MaxX:F1}]";
                string yRange = $"[{t.MinY:F1}, {t.MaxY:F1}]";

                // Top actions
                var topActions = new List<string>();
                foreach (var act in t.ActionCounts)
                {
                    topActions.Add($"{act.Key}:{act.Value}");
                }
                string actSummary = topActions.Count > 0 ? string.Join(", ", topActions) : "None";
                if (actSummary.Length > 25) actSummary = actSummary.Substring(0, 22) + "...";

                sb.AppendLine($"{t.PlayerNumber,3} {t.PlayerName,-16} {t.Role,-4} {teamTag,-4} {distKm,9:F2} {t.MaxSpeed,7:F1}m/s {t.AverageSpeed,7:F1}m/s {t.SprintTimeSeconds,9:F1}s {t.JogTimeSeconds,7:F1}s {t.WalkTimeSeconds,7:F1}s {xRange,14} {yRange,14} {actSummary,-25}");
            }

            return sb.ToString();
        }

        public void FlushToFile(string? customPath = null)
        {
            if (!EnableActionLogging && !EnableAnomalyTracking) return;

            string targetPath = customPath ?? LogFilePath;
            try
            {
                string dir = Path.GetDirectoryName(targetPath) ?? "";
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var sb = new StringBuilder();
                sb.AppendLine("=========================================================================================");
                sb.AppendLine($" FUTGOL MATCH TELEMETRY LOG - ACTIONS: {ActionHistory.Count} | ANOMALIES: {AnomalyRecords.Count}");
                sb.AppendLine("=========================================================================================\n");

                sb.Append(GenerateAnomalyReport());
                sb.AppendLine();
                sb.Append(GeneratePlayerTrackingReport());
                sb.AppendLine();

                sb.AppendLine("--- CHRONOLOGICAL ACTION STREAM ---");
                foreach (var act in ActionHistory)
                {
                    string scoreSuffix = act.Details.Contains("(Score:", StringComparison.Ordinal) ? string.Empty : $" (Score: {act.Score:F2})";
                    sb.AppendLine($"[{act.FormattedTime} | Tick {act.Tick:D5}] Team {act.TeamId} #{act.PlayerNumber} ({act.Role}) -> {act.Action} at ({act.Position.X:F1}, {act.Position.Y:F1}) | {act.Details}{scoreSuffix}");
                }

                File.WriteAllText(targetPath, sb.ToString(), Encoding.UTF8);

                // Write separate anomaly log if anomalies exist
                if (AnomalyRecords.Count > 0)
                {
                    string anomalyPath = Path.Combine(dir, "anomalies.log");
                    File.WriteAllText(anomalyPath, GenerateAnomalyReport(), Encoding.UTF8);
                }

                // Run-013: Export captured kinematic anomaly frames to JSONL via buffered stream
                string kinematicPath = Path.Combine(dir, "match_anomalies_kinematic.jsonl");
                using (var fs = new FileStream(kinematicPath, FileMode.Create, FileAccess.Write, FileShare.Read, 65536))
                using (var writer = new StreamWriter(fs, Encoding.UTF8))
                {
                    if (_anomalyFrameCount > 0)
                    {
                        var frames = GetCapturedKinematicFrames();
                        for (int f = 0; f < frames.Count; f++)
                        {
                            var frame = frames[f];
                            var sbJson = new StringBuilder(512);
                            sbJson.Append("{\"tick\":").Append(frame.Tick)
                                  .Append(",\"timeSeconds\":").Append(frame.TimeSeconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture))
                                  .Append(",\"signature\":\"").Append(frame.Signature)
                                  .Append("\",\"culpritId\":").Append(frame.CulpritId)
                                  .Append(",\"ballPos\":{\"x\":").Append(frame.BallPosition.X.ToString("F2", System.Globalization.CultureInfo.InvariantCulture))
                                  .Append(",\"y\":").Append(frame.BallPosition.Y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).Append("}")
                                  .Append(",\"ballVel\":{\"x\":").Append(frame.BallVelocity.X.ToString("F2", System.Globalization.CultureInfo.InvariantCulture))
                                  .Append(",\"y\":").Append(frame.BallVelocity.Y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).Append("}}");
                            writer.WriteLine(sbJson.ToString());
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[TelemetryLogger Error] {ex.Message}");
            }
        }
    }
}
