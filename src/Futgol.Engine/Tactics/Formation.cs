namespace Futgol.Engine.Tactics
{
    using System;
    using System.Collections.Generic;
    using Futgol.Engine.Entities;
    using Futgol.Engine.Math;
    using Futgol.Engine.Pitch;
    public class Formation
    {
        public string Name { get; set; }
        public List<FormationPosition> Positions { get; set; } = new();

        public Formation(string name, IEnumerable<FormationPosition> positions)
        {
            Name = name;
            Positions.AddRange(positions);
        }

        /// <summary>
        /// Dynamically computes tactical home anchor positions for all 11 players
        /// adjusting for ball position, attack direction, and possession state.
        /// When in offensive phase, the defensive line steps up to the halfway line (High Line).
        /// </summary>
        public void ApplyTacticalAnchors(Team team, Vector2D ballPos, bool teamHasPossession, float dt = 0.02f, Team? oppTeam = null)
        {
            if (team.Players.Count < 11 || Positions.Count < 11) return;

            bool isKickoff = ballPos.LengthSquared() < 0.25f;

            int dir = team.AttackDirection; // +1 or -1
            float ballDepthInAttack = ballPos.X * dir; // positive when ball is in opponent's half

            // Compute live opponent 2nd-last defender depth so attacking anchors stay strictly onside
            float liveOnsideMaxDepth = PitchDimensions.HalfLength - 7.5f;
            if (oppTeam != null && oppTeam.Players.Count > 0)
            {
                float deepestDepth = -999f;
                float secondDeepestDepth = -999f;
                for (int o = 0; o < oppTeam.Players.Count; o++)
                {
                    var op = oppTeam.Players[o];
                    if (op.IsUnavailable) continue;
                    float opDepth = op.Position.X * dir;
                    if (opDepth > deepestDepth)
                    {
                        secondDeepestDepth = deepestDepth;
                        deepestDepth = opDepth;
                    }
                    else if (opDepth > secondDeepestDepth)
                    {
                        secondDeepestDepth = opDepth;
                    }
                }
                if (secondDeepestDepth > -900f)
                {
                    float legalLineDepth = MathF.Max(0f, MathF.Max(secondDeepestDepth, ballDepthInAttack));
                    liveOnsideMaxDepth = MathF.Min(liveOnsideMaxDepth, MathF.Max(0f, legalLineDepth - 1.35f));
                }
            }

            // Width scaling (stretch wide in possession, structured compact defensive block when defending)
            bool isDefendingInOwnHalf = !teamHasPossession && (ballDepthInAttack < -2.0f || isKickoff);
            float widthScale = teamHasPossession ? 1.15f : (isDefendingInOwnHalf ? 0.84f : 0.96f);

            // High Line Push Calculation:
            // If team has ball and is in attacking half, the entire team block shifts forward.
            // Center backs step up to the halfway line (X ≈ -2m to +6m).
            float offensivePush = 0f;
            if (teamHasPossession)
            {
                // Push up to 24 meters forward as ball reaches final third
                offensivePush = (ballDepthInAttack > 10.0f) ? MathF.Min(24.0f, (ballDepthInAttack - 10.0f) * 0.50f) : 0f;
            }
            else
            {
                // Defensive drop & compaction
                offensivePush = (ballDepthInAttack < 0f) ? MathF.Max(-18.0f, ballDepthInAttack * 0.35f) : 0f;
            }

            // Lateral shift (compact zonal shift to ball side when defending)
            float lateralShift = isDefendingInOwnHalf
                ? MathF.Max(-6.0f, MathF.Min(6.0f, ballPos.Y * 0.25f))
                : MathF.Max(-4.0f, MathF.Min(4.0f, ballPos.Y * 0.16f));

            for (int i = 0; i < 11; i++)
            {
                var slot = Positions[i];
                var player = team.Players[i];
                player.AttackDirection = dir;

                if (slot.Role == PlayerRole.GK)
                {
                    // Controlled Sweeper-keeper positioning:
                    // GK stays connected with defense but NEVER wanders into no-man's-land (max 7-10m from goal line)
                    Vector2D ownGoal = (dir > 0) ? PitchDimensions.HomeGoalCenter : PitchDimensions.AwayGoalCenter;
                    Vector2D toBall = (ballPos - ownGoal).Normalized();
                    
                    float maxGkStepOut = teamHasPossession ? 8.5f : 4.5f;
                    float rawDist = (ballPos - ownGoal).Length() * 0.12f;
                    float gkDistance = isKickoff ? 2.5f : MathF.Max(2.5f, MathF.Min(maxGkStepOut, rawDist));
                    Vector2D targetGk = ownGoal + toBall * gkDistance;
                    if (player.HomePosition.LengthSquared() < 0.1f || isKickoff)
                    {
                        player.HomePosition = targetGk;
                    }
                    else
                    {
                        player.HomePosition = Vector2D.Lerp(player.HomePosition, targetGk, MathF.Min(1.0f, 6.0f * dt));
                    }
                    continue;
                }

                // Base anchor coordinate (-1.0 to +1.0)
                float baseX = slot.NormalizedX * (PitchDimensions.HalfLength * 0.78f);
                float baseY = slot.NormalizedY * (PitchDimensions.HalfWidth * 0.85f) * widthScale;

                // Dynamic Tactical Anchoring:
                float rawAdvanceX = baseX;
                if (!teamHasPossession)
                {
                    float pressLineBonus = (team.Tactics.PressingLine - 0.50f) * 16.0f;
                    float defBlockShift = (ballDepthInAttack + 10.0f) * 0.35f + pressLineBonus;

                    float cbDefDepth = MathF.Max(-44.0f, MathF.Min(-4.0f, (-0.58f * PitchDimensions.HalfLength * 0.78f) + defBlockShift * 0.65f));

                    if (slot.Role == PlayerRole.ST || slot.Role == PlayerRole.LW || slot.Role == PlayerRole.RW)
                    {
                        // Keep compact longitudinal spacing when defending in own half (~31-36m block, PMC8805357) while preserving high-press anchors
                        rawAdvanceX = isDefendingInOwnHalf
                            ? MathF.Max(-16.0f, MathF.Min(16.0f, cbDefDepth + (slot.Role == PlayerRole.ST ? 18.0f : 14.5f)))
                            : MathF.Max(12.0f, MathF.Min(PitchDimensions.HalfLength - 16.5f, baseX + (ballDepthInAttack * 0.25f)));
                    }
                    else if (slot.Role == PlayerRole.CAM)
                    {
                        rawAdvanceX = isDefendingInOwnHalf
                            ? MathF.Max(-26.0f, MathF.Min(13.0f, cbDefDepth + 12.5f))
                            : MathF.Max(-26.0f, MathF.Min(18.0f, (baseX * 0.55f) + defBlockShift));
                    }
                    else if (slot.Role == PlayerRole.RM || slot.Role == PlayerRole.LM)
                    {
                        rawAdvanceX = MathF.Max(-32.0f, MathF.Min(14.0f, cbDefDepth + 9.0f));
                    }
                    else if (slot.Role == PlayerRole.DM)
                    {
                        rawAdvanceX = MathF.Max(-38.5f, MathF.Min(8.0f, cbDefDepth + 4.8f));
                    }
                    else if (slot.Role == PlayerRole.CM)
                    {
                        rawAdvanceX = isDefendingInOwnHalf
                            ? MathF.Max(-32.0f, MathF.Min(12.0f, cbDefDepth + 9.0f))
                            : MathF.Max(-18.0f, MathF.Min(16.0f, baseX + (ballDepthInAttack * 0.10f)));
                    }
                    else if (slot.Role == PlayerRole.LB || slot.Role == PlayerRole.RB)
                    {
                        rawAdvanceX = MathF.Max(-43.0f, MathF.Min(-3.0f, cbDefDepth + 1.0f));
                    }
                    else
                    {
                        rawAdvanceX = cbDefDepth;
                    }

                    if (isKickoff && rawAdvanceX > -1.2f)
                    {
                        rawAdvanceX = -1.2f;
                    }
                }
                else
                {
                    rawAdvanceX = baseX + offensivePush;
                    if (slot.Role == PlayerRole.CB)
                    {
                        // Center Backs push up to support midfield but cap at +3.5m past halfway line
                        rawAdvanceX = MathF.Max(baseX, MathF.Min(3.5f, rawAdvanceX));
                    }
                    else if (slot.Role == PlayerRole.LB || slot.Role == PlayerRole.RB)
                    {
                        rawAdvanceX = MathF.Min(22.0f, rawAdvanceX);
                    }
                    else if (slot.Role == PlayerRole.DM)
                    {
                        rawAdvanceX = MathF.Min(14.0f, rawAdvanceX);
                    }
                    else if (slot.Role == PlayerRole.CM)
                    {
                        rawAdvanceX = MathF.Min(22.0f, rawAdvanceX);
                    }
                    else if (slot.Role == PlayerRole.RM || slot.Role == PlayerRole.LM)
                    {
                        rawAdvanceX = MathF.Min(32.0f, rawAdvanceX);
                    }
                }

                // Rotate/Mirror based on attack direction
                float worldX = rawAdvanceX * dir;
                float roleLateralDamping = isDefendingInOwnHalf
                    ? 0.65f
                    : ((slot.Role == PlayerRole.ST || slot.Role == PlayerRole.CB || slot.Role == PlayerRole.GK) ? 0.0f : ((slot.Role == PlayerRole.CM || slot.Role == PlayerRole.DM) ? 0.25f : 0.85f));
                float worldY = (baseY * dir) + (lateralShift * roleLateralDamping);

                // Restrain attackers from running offside in attacking static anchors once play advances into opp half
                if (teamHasPossession && ballDepthInAttack > 2.5f && (slot.Role == PlayerRole.ST || slot.Role == PlayerRole.LW || slot.Role == PlayerRole.RW
                    || slot.Role == PlayerRole.CAM || slot.Role == PlayerRole.RM || slot.Role == PlayerRole.LM))
                {
                    float worldDepth = worldX * dir;
                    if (worldDepth > liveOnsideMaxDepth)
                    {
                        worldX = liveOnsideMaxDepth * dir;
                    }
                }

                Vector2D targetHome = PitchDimensions.ClampToPitch(new Vector2D(worldX, worldY), 2.0f);
                if (player.HomePosition.LengthSquared() < 0.1f)
                {
                    player.HomePosition = targetHome;
                }
                else
                {
                    float followSpeed = isDefendingInOwnHalf
                        ? 3.8f + (player.Attributes.DefensiveAwareness / 99f) * 1.5f
                        : 2.0f + (player.Attributes.AttackingPositioning / 99f) * 1.5f;
                    player.HomePosition = Vector2D.Lerp(player.HomePosition, targetHome, MathF.Min(1.0f, followSpeed * dt));
                }
            }
        }
    }
}
