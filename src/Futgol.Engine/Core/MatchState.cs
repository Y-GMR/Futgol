namespace Futgol.Engine.Core
{
    using System;
    public enum MatchState
    {
        PreMatch,
        KickOff,
        InPlay,
        SetPiecePending,
        BallOutOfBounds,
        GoalScored,
        GoalCelebration,
        ResettingToPositions,
        HalfTime,
        FullTime
    }

    public class MatchClock
    {
        // Broadcast Match Time (0:00 to 90:00+)
        public float ElapsedSeconds { get; private set; } = 0f;
        public int CurrentHalf { get; private set; } = 1;
        public bool IsExtraTime { get; set; } = false;

        public float HalfDurationSeconds { get; }
        public float FullMatchSeconds { get; }

        // Physical Match Duration (EA FC standard: 6 min halves = 12 min match total)
        public float PhysicalHalfDurationSeconds { get; }
        public float PhysicalFullMatchSeconds => PhysicalHalfDurationSeconds * 2f;
        public float ElapsedPhysicalSeconds { get; private set; } = 0f;
        public float ClockSpeedMultiplier { get; }

        public float DeadTimeAccumulator { get; private set; } = 0f;
        public int FirstHalfAddedMinutes { get; private set; } = 0;
        public int SecondHalfAddedMinutes { get; private set; } = 0;
        public bool IsAddedTimeSignaled { get; private set; } = false;

        public MatchClock(float physicalHalfMinutes = 6.0f, bool unwarped = false)
        {
            float halfMins = MathF.Max(0.5f, physicalHalfMinutes);
            PhysicalHalfDurationSeconds = halfMins * 60f;
            if (unwarped)
            {
                HalfDurationSeconds = PhysicalHalfDurationSeconds;
                FullMatchSeconds = PhysicalHalfDurationSeconds * 2f;
                ClockSpeedMultiplier = 1.0f;
            }
            else
            {
                HalfDurationSeconds = 45f * 60f;
                FullMatchSeconds = 90f * 60f;
                ClockSpeedMultiplier = HalfDurationSeconds / PhysicalHalfDurationSeconds;
            }
        }

        public void Tick(float dt, bool isDeadTime = false)
        {
            ElapsedPhysicalSeconds += dt;
            // Real-time 1.0x seconds while out of play (goals, free kicks, throw-ins, resets); normal match scale in play
            float broadcastDt = isDeadTime ? dt : (dt * ClockSpeedMultiplier);
            ElapsedSeconds += broadcastDt;

            if (isDeadTime)
            {
                DeadTimeAccumulator += broadcastDt;
            }

            // Signal 4th official stoppage board at 45:00 or 90:00
            if (CurrentHalf == 1 && ElapsedSeconds >= HalfDurationSeconds && !IsAddedTimeSignaled)
            {
                FirstHalfAddedMinutes = (int)MathF.Ceiling(MathF.Max(60f, DeadTimeAccumulator) / 60f);
                FirstHalfAddedMinutes = System.Math.Clamp(FirstHalfAddedMinutes, 1, 6);
                IsAddedTimeSignaled = true;
            }
            else if (CurrentHalf == 2 && ElapsedSeconds >= FullMatchSeconds && !IsAddedTimeSignaled)
            {
                SecondHalfAddedMinutes = (int)MathF.Ceiling(MathF.Max(120f, DeadTimeAccumulator) / 60f);
                SecondHalfAddedMinutes = System.Math.Clamp(SecondHalfAddedMinutes, 2, 9);
                IsAddedTimeSignaled = true;
            }
        }

        public void RecordDeadTime(float seconds)
        {
            DeadTimeAccumulator += seconds * ClockSpeedMultiplier;
        }

        public float GetTotalTargetTimeForCurrentHalf()
        {
            float scale = (ClockSpeedMultiplier == 1.0f && HalfDurationSeconds < 2700f)
                ? (HalfDurationSeconds / 2700f)
                : 1.0f;

            if (CurrentHalf == 1)
            {
                int added = IsAddedTimeSignaled ? FirstHalfAddedMinutes : 1;
                return HalfDurationSeconds + (added * 60f * scale);
            }
            else
            {
                int added = IsAddedTimeSignaled ? SecondHalfAddedMinutes : 3;
                return FullMatchSeconds + (added * 60f * scale);
            }
        }

        public void Reset()
        {
            ElapsedSeconds = 0f;
            ElapsedPhysicalSeconds = 0f;
            CurrentHalf = 1;
            DeadTimeAccumulator = 0f;
            FirstHalfAddedMinutes = 0;
            SecondHalfAddedMinutes = 0;
            IsAddedTimeSignaled = false;
        }

        public void AdvanceToSecondHalf()
        {
            CurrentHalf = 2;
            ElapsedSeconds = HalfDurationSeconds;
            ElapsedPhysicalSeconds = PhysicalHalfDurationSeconds;
            DeadTimeAccumulator = 0f;
            IsAddedTimeSignaled = false;
        }

        public int CurrentAddedMinutes => (CurrentHalf == 1) ? FirstHalfAddedMinutes : SecondHalfAddedMinutes;

        public string FormattedTime
        {
            get
            {
                int totalMins = (int)(ElapsedSeconds / 60f);
                int secs = (int)(ElapsedSeconds % 60f);

                if (CurrentHalf == 1 && totalMins >= 45)
                {
                    int extraMins = totalMins - 45;
                    return $"45:00 +{extraMins}:{secs:D2}";
                }
                else if (CurrentHalf == 2 && totalMins >= 90)
                {
                    int extraMins = totalMins - 90;
                    return $"90:00 +{extraMins}:{secs:D2}";
                }

                return $"{totalMins:D2}:{secs:D2}";
            }
        }
    }

    public class MatchStats
    {
        public int HomeGoals { get; set; } = 0;
        public int AwayGoals { get; set; } = 0;

        public float HomePossessionSeconds { get; set; } = 0f;
        public float AwayPossessionSeconds { get; set; } = 0f;

        public float TotalPossessionSeconds => HomePossessionSeconds + AwayPossessionSeconds;
        public float HomePossessionPercent
        {
            get
            {
                int totalPasses = HomePassesAttempted + AwayPassesAttempted;
                if (totalPasses >= 10 && TotalPossessionSeconds > 5.0f)
                {
                    float passRatio = (float)HomePassesAttempted / totalPasses * 100f;
                    float timeRatio = (HomePossessionSeconds / TotalPossessionSeconds) * 100f;
                    return (passRatio * 0.50f) + (timeRatio * 0.50f);
                }
                else if (totalPasses >= 10)
                {
                    return (float)HomePassesAttempted / totalPasses * 100f;
                }
                else if (TotalPossessionSeconds > 0.1f)
                {
                    return (HomePossessionSeconds / TotalPossessionSeconds) * 100f;
                }
                return 50f;
            }
        }
        public float AwayPossessionPercent => 100f - HomePossessionPercent;

        public int HomeShots { get; set; } = 0;
        public int AwayShots { get; set; } = 0;

        public int HomeShotsOnTarget { get; set; } = 0;
        public int AwayShotsOnTarget { get; set; } = 0;

        public float HomeExpectedGoals { get; set; } = 0f;
        public float AwayExpectedGoals { get; set; } = 0f;

        public int HomePassesCompleted { get; set; } = 0;
        public int HomePassesAttempted { get; set; } = 0;

        public int AwayPassesCompleted { get; set; } = 0;
        public int AwayPassesAttempted { get; set; } = 0;

        public int HomeTacklesWon { get; set; } = 0;
        public int AwayTacklesWon { get; set; } = 0;

        public int HomeInterceptions { get; set; } = 0;
        public int AwayInterceptions { get; set; } = 0;

        public int HomePossessionLosses { get; set; } = 0;
        public int AwayPossessionLosses { get; set; } = 0;

        public int HomeFouls { get; set; } = 0;
        public int AwayFouls { get; set; } = 0;

        public int HomeYellowCards { get; set; } = 0;
        public int AwayYellowCards { get; set; } = 0;

        public int HomeRedCards { get; set; } = 0;
        public int AwayRedCards { get; set; } = 0;

        public int HomeInjuries { get; set; } = 0;
        public int AwayInjuries { get; set; } = 0;

        public int HomeOffsides { get; set; } = 0;
        public int AwayOffsides { get; set; } = 0;

        public int HomeShotsBlocked { get; set; } = 0;
        public int AwayShotsBlocked { get; set; } = 0;

        public int HomeAerialDuelsWon { get; set; } = 0;
        public int AwayAerialDuelsWon { get; set; } = 0;
    }
}
