namespace Futgol.Engine.Events
{
    using System;
    using System.Collections.Generic;
    using Futgol.Engine.Entities;
    using Futgol.Engine.Math;
    public enum MatchEventType
    {
        KickOff,
        PassCompleted,
        ThroughBallCompleted,
        PassIntercepted,
        TackleWon,
        ShotOnTarget,
        ShotOffTarget,
        ShotBlocked,
        GoalScored,
        GoalkeeperSave,
        CornerKick,
        GoalKick,
        ThrowIn,
        FoulCommitted,
        Offside,
        FreeKick,
        YellowCard,
        RedCard,
        PlayerInjured,
        DroppedBall,
        HalfTime,
        FullTime
    }

    public class MatchEvent
    {
        public float TimeSeconds { get; set; }
        public MatchEventType Type { get; set; }
        public int TeamId { get; set; }
        public Player? PrimaryPlayer { get; set; }
        public Player? SecondaryPlayer { get; set; }
        public Vector2D Location { get; set; }
        public Vector2D? SecondaryLocation { get; set; }
        public string Description { get; set; }

        public MatchEvent(float time, MatchEventType type, int teamId, string description, Vector2D loc, Player? primary = null, Player? secondary = null, Vector2D? secondaryLoc = null)
        {
            TimeSeconds = time;
            Type = type;
            TeamId = teamId;
            Description = description;
            Location = loc;
            PrimaryPlayer = primary;
            SecondaryPlayer = secondary;
            SecondaryLocation = secondaryLoc ?? secondary?.Position;
        }

        public string FormattedTime => $"{(int)(TimeSeconds / 60):D2}:{(int)(TimeSeconds % 60):D2}";
        public string TimeFormatted => FormattedTime;

        public string ToCoordinateString()
        {
            if (PrimaryPlayer != null && SecondaryPlayer != null)
            {
                return $"[{FormattedTime}] {Description} | Primary: {PrimaryPlayer.PosFormatted} -> Secondary: {SecondaryPlayer.PosFormatted}";
            }
            if (PrimaryPlayer != null)
            {
                return $"[{FormattedTime}] {Description} | Primary: {PrimaryPlayer.PosFormatted} at ({Location.X:F1}m, {Location.Y:F1}m)";
            }
            return $"[{FormattedTime}] {Description} at ({Location.X:F1}m, {Location.Y:F1}m)";
        }
    }

    public class MatchLog
    {
        private readonly List<MatchEvent> _events = new();
        public IReadOnlyList<MatchEvent> Events => _events;

        public void Add(MatchEvent evt)
        {
            _events.Add(evt);
        }

        public void Clear()
        {
            _events.Clear();
        }
    }
}
