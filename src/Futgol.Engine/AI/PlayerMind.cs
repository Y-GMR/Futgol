namespace Futgol.Engine.AI
{
    using System;
    using System.Collections.Generic;
    using Futgol.Engine.Entities;
    using Futgol.Engine.Math;
    public class MindOption
    {
        public string ActionName { get; set; }
        public float UtilityScore { get; set; }
        public string Rationale { get; set; }
        public bool IsChosen { get; set; }
        public float RiskLevel { get; set; }

        public MindOption(string name, float score, string rationale, bool chosen = false, float risk = 0f)
        {
            ActionName = name;
            UtilityScore = score;
            Rationale = rationale;
            IsChosen = chosen;
            RiskLevel = risk;
        }
    }

    [Flags]
    public enum TacticalIntentFlags
    {
        None = 0,
        UrgentSprint = 1 << 0,
        TacticalRun = 1 << 1,
        PrimaryHunter = 1 << 2,
        AttackingBallOrSpace = 1 << 3,
        CloseDown = 1 << 4,
        FirstDefender = 1 << 5,
        OffsideRecovery = 1 << 6,
        BypassMicroShuffle = 1 << 7,
        GkRushOrSweep = 1 << 8
    }

    public class PlayerMind
    {
        public Player Player { get; }
        public string TacticalRoleDescription { get; set; } = string.Empty;
        public string PrimaryObjective { get; set; } = string.Empty;
        public TacticalIntentFlags Intent { get; set; } = TacticalIntentFlags.None;
        public string ThoughtMonologue { get; set; } = string.Empty;
        public List<MindOption> EvaluatedOptions { get; } = new(8);
        public Vector2D DesiredPosition { get; set; } = Vector2D.Zero;
        public float DecisionConfidence { get; set; } = 1.0f;
        public bool EnableVerboseStrings { get; set; } = false;

        public PlayerMind(Player player)
        {
            Player = player;
        }

        public bool HasIntent(TacticalIntentFlags flag) => (Intent & flag) != 0;

        public void SetDecisionObjective(string objective, TacticalIntentFlags intent = TacticalIntentFlags.None)
        {
            PrimaryObjective = objective;
            Intent = intent;
        }

        public void ClearOptions()
        {
            Intent = TacticalIntentFlags.None;
            if (EnableVerboseStrings)
            {
                EvaluatedOptions.Clear();
            }
        }

        public void AddOption(string name, float score, string rationale, bool chosen, float risk = 0f, TacticalIntentFlags intent = TacticalIntentFlags.None)
        {
            if (chosen)
            {
                PrimaryObjective = name;
                Intent = intent;
                DecisionConfidence = score;
                ThoughtMonologue = rationale;
                if (EnableVerboseStrings)
                {
                    EvaluatedOptions.Add(new MindOption(name, score, rationale, true, risk));
                }
            }
            else if (EnableVerboseStrings)
            {
                EvaluatedOptions.Add(new MindOption(name, score, rationale, false, risk));
            }
        }
    }
}
