namespace Futgol.Engine.AI
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.CompilerServices;
    using Futgol.Engine.Entities;
    using Futgol.Engine.Math;
    public static class PitchControlEvaluator
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float CalculateArrivalTime(Player player, Vector2D target)
        {
            Vector2D disp = target - player.Position;
            float dist = disp.Length();
            if (dist < 0.05f) return 0f;

            float vMax = player.Attributes.GetMaxSprintSpeed();
            float aMax = player.Attributes.GetMaxAcceleration();
            float dMax = player.Attributes.GetMaxDeceleration();

            // Reaction time delay (0.10s for elite reactions, up to 0.28s)
            float tReact = 0.10f + (100f - player.Attributes.Reactions) / 99f * 0.18f;

            // Velocity alignment along target vector
            Vector2D dirToTarget = disp / dist;
            float currentSpeedInDir = player.Velocity.Dot(dirToTarget);
            float totalTravelTime = PlayerAttributes.ComputeMorinArrivalTime(currentSpeedInDir, vMax, aMax, dMax, dist);

            return tReact + totalTravelTime;
        }

        public static float CalculatePitchControl(Vector2D target, Team attackingTeam, Team defendingTeam)
        {
            float minAttTime = float.MaxValue;
            var attPlayers = attackingTeam.Players;
            int attCount = attPlayers.Count;

            for (int i = 0; i < attCount; i++)
            {
                var att = attPlayers[i];
                if (att.Role == PlayerRole.GK) continue;
                float t = CalculateArrivalTime(att, target);
                if (t < minAttTime) minAttTime = t;
            }

            float minDefTime = float.MaxValue;
            var defPlayers = defendingTeam.Players;
            int defCount = defPlayers.Count;

            for (int i = 0; i < defCount; i++)
            {
                var def = defPlayers[i];
                float t = CalculateArrivalTime(def, target);
                if (t < minDefTime) minDefTime = t;
            }

            // Logistic sigmoid over time difference (Spearman Pitch Control model)
            // Time scaling parameter tau = 0.45s
            float timeDiff = minDefTime - minAttTime; // Positive if attacker reaches point first
            return 1.0f / (1.0f + MathF.Exp(-timeDiff / 0.45f));
        }
    }
}
