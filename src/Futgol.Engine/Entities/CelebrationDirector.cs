namespace Futgol.Engine.Entities
{
    using System;
    using System.Collections.Generic;
    using Futgol.Engine.Entities;
    using Futgol.Engine.Math;
    using Futgol.Engine.Pitch;
    using Futgol.Engine.AI;
    public enum CelebrationType
    {
        CornerFlagSprint,      // Late screamer / winner: sprint to corner flag & mobbing
        KneeSlide,             // Iconic knee slide towards sideline / box
        BallScoopAndSprint,    // Chasing game / equalizer: scoop ball from net & run to center circle
        CasualJog,             // Blowout score: high fives and jog back
        MobbedByTeammates      // Teammates surrounding and celebrating
    }

    public class CelebrationDirector
    {
        public bool IsActive { get; private set; } = false;
        public CelebrationType ActiveType { get; private set; }
        public Player? Scorer { get; private set; }
        public Team? ScorerTeam { get; private set; }
        public Vector2D FocalPoint { get; private set; }
        public float Duration { get; private set; }
        public float Elapsed { get; private set; }
        public string CelebrationNarrative { get; private set; } = string.Empty;

        public void TriggerCelebration(Player scorer, Team scorerTeam, Team oppTeam, Ball ball, int homeScore, int awayScore, float matchMinute, Random rng)
        {
            IsActive = true;
            Scorer = scorer;
            ScorerTeam = scorerTeam;
            Elapsed = 0f;

            int teamGoalDiff = (scorerTeam.TeamId == 0) ? (homeScore - awayScore) : (awayScore - homeScore);
            bool isLateGame = matchMinute >= 80f;
            bool isBlowout = teamGoalDiff >= 3;
            bool isTrailingOrEqualizer = teamGoalDiff <= 0;

            int attackDir = scorerTeam.AttackDirection;
            float cornerY = (scorer.Position.Y >= 0) ? 24.0f : -24.0f;
            float cornerX = attackDir * (PitchDimensions.HalfLength - 4.0f);

            if (isTrailingOrEqualizer)
            {
                // Scorer retrieves the ball from the net and runs back toward center circle
                ActiveType = CelebrationType.BallScoopAndSprint;
                FocalPoint = Vector2D.Zero;
                Duration = 3.0f;
                CelebrationNarrative = $"#{scorer.Number} {scorer.Name} retrieves the ball from the net and jogs back for kickoff.";
            }
            else if (isLateGame && teamGoalDiff == 1)
            {
                ActiveType = CelebrationType.CornerFlagSprint;
                FocalPoint = new Vector2D(cornerX, cornerY);
                Duration = 4.5f;
                CelebrationNarrative = $"#{scorer.Number} {scorer.Name} scores a late winner and celebrates by the corner flag.";
            }
            else if (isBlowout)
            {
                ActiveType = CelebrationType.CasualJog;
                FocalPoint = scorer.Position + new Vector2D(-attackDir * 5.0f, 0f);
                Duration = 2.8f;
                CelebrationNarrative = $"#{scorer.Number} {scorer.Name} celebrates briefly with teammates before resetting.";
            }
            else
            {
                ActiveType = (rng.NextDouble() < 0.5) ? CelebrationType.KneeSlide : CelebrationType.CornerFlagSprint;
                float slideY = (scorer.Position.Y >= 0) ? 18.0f : -18.0f;
                float slideX = scorer.Position.X + (attackDir * 5.0f);
                FocalPoint = PitchDimensions.ClampToPitch(new Vector2D(slideX, slideY), 2.0f);
                Duration = 3.8f;
                CelebrationNarrative = $"#{scorer.Number} {scorer.Name} slides toward the touchline after scoring.";
            }
        }

        public void Update(float dt, Ball ball)
        {
            if (!IsActive || Scorer == null || ScorerTeam == null) return;

            Elapsed += dt;

            // 1. Move Scorer smoothly towards focal point at natural pace (3.8 - 4.6 m/s)
            Vector2D toFocal = FocalPoint - Scorer.Position;
            float distToFocal = toFocal.Length();

            if (distToFocal > 0.8f)
            {
                float runSpeed = (ActiveType == CelebrationType.BallScoopAndSprint) ? 4.8f : 4.0f;
                Scorer.ApplyForce(Steering.Arrive(Scorer, FocalPoint, runSpeed, slowingRadius: 2.0f));
                Scorer.UpdateKinematics(dt);

                if (ActiveType == CelebrationType.BallScoopAndSprint)
                {
                    // Ball is tucked under scorer's arm
                    ball.Position = Scorer.Position + Scorer.Facing * 0.35f;
                    ball.Height = 0.8f;
                    ball.Velocity = Scorer.Velocity;
                }
            }
            else
            {
                Scorer.Velocity *= 0.88f;
                Scorer.UpdateKinematics(dt);
            }

            // 2. Attacking teammates gather briefly around scorer while defenders jog calmly back toward kickoff formation
            var teammates = ScorerTeam.Players;
            int tmCount = teammates.Count;

            for (int i = 0; i < tmCount; i++)
            {
                var tm = teammates[i];
                if (tm == Scorer || tm.Role == PlayerRole.GK) continue;

                bool isDefender = (tm.Role == PlayerRole.CB || tm.Role == PlayerRole.LB || tm.Role == PlayerRole.RB || tm.Role == PlayerRole.DM);
                bool closeEnoughToCelebrate = !isDefender && tm.Position.DistanceTo(Scorer.Position) <= 28.0f;

                if (closeEnoughToCelebrate && Elapsed < Duration - 0.6f)
                {
                    float angle = (i * MathF.Tau) / 10f;
                    float ringRadius = 2.0f + (i % 2) * 0.8f;
                    Vector2D ringOffset = new Vector2D(MathF.Cos(angle), MathF.Sin(angle)) * ringRadius;
                    Vector2D targetSpot = PitchDimensions.ClampToPitch(Scorer.Position + ringOffset, 1.0f);

                    float mobSpeed = 3.5f + (i % 3) * 0.4f;
                    tm.ApplyForce(Steering.Arrive(tm, targetSpot, mobSpeed, slowingRadius: 1.8f));
                    tm.ApplyForce(Steering.Separate(tm, teammates, minDistance: 2.0f, maxForce: 12.0f));
                }
                else
                {
                    Vector2D anchor = tm.HomePosition;
                    int pDir = ScorerTeam.AttackDirection;
                    if (anchor.X * pDir > -0.8f) anchor = new Vector2D(-pDir * 0.8f, anchor.Y);
                    float jogSpeed = tm.Position.DistanceTo(anchor) > 12.0f ? 3.8f : 1.75f;
                    tm.ApplyForce(Steering.Arrive(tm, anchor, jogSpeed, slowingRadius: 1.5f));
                    tm.ApplyForce(Steering.Separate(tm, teammates, minDistance: 2.2f, maxForce: 10.0f));
                }
                tm.UpdateKinematics(dt);
            }

            if (Elapsed >= Duration)
            {
                IsActive = false;
            }
        }
    }
}
