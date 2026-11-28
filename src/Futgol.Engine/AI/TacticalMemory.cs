namespace Futgol.Engine.AI
{
    using System;
    using System.Collections.Generic;
    using Futgol.Engine.Entities;
    public class OpponentEncounterMemory
    {
        public int OpponentPlayerId { get; set; }
        public int SuccessfulDribbles { get; set; }
        public int TackledCount { get; set; }
        public int CompletedPassesAround { get; set; }
        public int InterceptionsAgainst { get; set; }

        public float GetDuelAdvantageScore()
        {
            int totalDuels = SuccessfulDribbles + TackledCount;
            if (totalDuels == 0) return 0f; // Neutral prior
            return (float)(SuccessfulDribbles - TackledCount) / totalDuels;
        }

        public float GetPassSuccessBias()
        {
            int total = CompletedPassesAround + InterceptionsAgainst;
            if (total == 0) return 0f;
            return (float)(CompletedPassesAround - InterceptionsAgainst) / total;
        }
    }

    public class TacticalMemory
    {
        public int PlayerId { get; }
        
        // 1. Prior Knowledge (Pre-Trained Baseline Instincts)
        public float BaselinePassingConfidence { get; private set; }
        public float BaselineShootingConfidence { get; private set; }
        public float BaselineDribbleConfidence { get; private set; }

        // 2. Episodic Encounter Memory (Against specific opponents in current match/season)
        private readonly Dictionary<int, OpponentEncounterMemory> _encounters = new();

        public TacticalMemory(Player player)
        {
            PlayerId = player.Id;
            InitializePriorKnowledge(player);
        }

        public void InitializePriorKnowledge(Player player)
        {
            var a = player.Attributes;
            BaselinePassingConfidence = 0.5f + (a.Vision / 99f) * 0.5f;
            BaselineShootingConfidence = 0.4f + (a.Finishing / 99f) * 0.6f;
            BaselineDribbleConfidence = 0.4f + (a.Dribbling / 99f) * 0.6f;
        }

        public OpponentEncounterMemory GetOrAddEncounter(int oppId)
        {
            if (!_encounters.TryGetValue(oppId, out var mem))
            {
                mem = new OpponentEncounterMemory { OpponentPlayerId = oppId };
                _encounters[oppId] = mem;
            }
            return mem;
        }

        public bool TryGetEncounter(int oppId, out OpponentEncounterMemory? memory)
        {
            return _encounters.TryGetValue(oppId, out memory);
        }

        public void RecordDuelOutcome(int oppId, bool wonDuel)
        {
            var mem = GetOrAddEncounter(oppId);
            if (wonDuel) mem.SuccessfulDribbles++;
            else mem.TackledCount++;
        }

        public void RecordPassOutcome(int oppId, bool completed)
        {
            var mem = GetOrAddEncounter(oppId);
            if (completed) mem.CompletedPassesAround++;
            else mem.InterceptionsAgainst++;
        }
    }
}
