namespace Futgol.Engine.Rules
{
    using System;
    using Futgol.Engine.Entities;
    using Futgol.Engine.Events;
    using Futgol.Engine.Math;
    using Futgol.Engine.Pitch;
    public class OffsideCheckResult
    {
        public int ReceiverId { get; set; }
        public bool IsOffside { get; set; }
        public Vector2D OffsidePosition { get; set; }
        public int AttackingTeamId { get; set; }
        public uint OffsidePlayerMask { get; set; }

        public OffsideCheckResult(int receiverId, bool isOffside, Vector2D pos, int attackingTeamId = -1, uint offsidePlayerMask = 0)
        {
            ReceiverId = receiverId;
            IsOffside = isOffside;
            OffsidePosition = pos;
            AttackingTeamId = attackingTeamId;
            OffsidePlayerMask = offsidePlayerMask;
        }

        public bool IsPlayerOffside(Player player)
        {
            if (AttackingTeamId != -1 && player.TeamId != AttackingTeamId) return false;
            if (player.Id == ReceiverId && IsOffside) return true;
            if (AttackingTeamId == player.TeamId && player.Id >= 0 && player.Id < 32)
            {
                return (OffsidePlayerMask & (1u << player.Id)) != 0;
            }
            return false;
        }
    }

    public static class OffsideChecker
    {
        public static OffsideCheckResult CheckPassInstant(Player passer, Player receiver, Team defendingTeam, Vector2D ballPos, Team? attackingTeam = null)
        {
            int attackDir = (defendingTeam.AttackDirection != 0) ? -defendingTeam.AttackDirection : ((passer.TeamId == 0) ? 1 : -1);

            // Find 2nd-deepest defending player
            float deepestX = (attackDir > 0) ? -999f : 999f;
            float secondDeepestX = (attackDir > 0) ? -999f : 999f;

            var defs = defendingTeam.Players;
            int defCount = defs.Count;

            for (int i = 0; i < defCount; i++)
            {
                if (defs[i].IsUnavailable) continue;
                float px = defs[i].Position.X;
                if (attackDir > 0)
                {
                    if (px > deepestX)
                    {
                        secondDeepestX = deepestX;
                        deepestX = px;
                    }
                    else if (px > secondDeepestX)
                    {
                        secondDeepestX = px;
                    }
                }
                else
                {
                    if (px < deepestX)
                    {
                        secondDeepestX = deepestX;
                        deepestX = px;
                    }
                    else if (px < secondDeepestX)
                    {
                        secondDeepestX = px;
                    }
                }
            }

            float ballLineProj = MathF.Max(passer.Position.X * attackDir, ballPos.X * attackDir);
            float offsideLineProj = MathF.Max(0f, MathF.Max(ballLineProj, secondDeepestX * attackDir));

            // Backward pass cannot be offside (receiver was not ahead of the passer when ball was played)
            bool isForwardPass = ((receiver.Position.X * attackDir) > (passer.Position.X * attackDir));
            bool isReceiverOffside = isForwardPass && ((receiver.Position.X * attackDir) > offsideLineProj + 0.12f);

            uint mask = 0u;
            if (isReceiverOffside && receiver.Id >= 0 && receiver.Id < 32)
            {
                mask |= (1u << receiver.Id);
            }

            if (isForwardPass && attackingTeam != null && ((receiver.Position.X * attackDir) > offsideLineProj - 2.5f))
            {
                var attackers = attackingTeam.Players;
                for (int i = 0; i < attackers.Count; i++)
                {
                    var att = attackers[i];
                    if (att == passer || att.Role == PlayerRole.GK || att.IsUnavailable) continue;
                    // On kick-off (ball at center spot 0,0), teammates are stationary in their starting half
                    if (ballPos.LengthSquared() < 0.25f) continue;
                    if ((att.Position.X * attackDir) > offsideLineProj + 0.12f && att.Id >= 0 && att.Id < 32)
                    {
                        mask |= (1u << att.Id);
                    }
                }
            }

            return new OffsideCheckResult(receiver.Id, isReceiverOffside, receiver.Position, passer.TeamId, mask);
        }

        /// <summary>
        /// Snapshots all attacking teammates standing in an offside position at the instant of a shot/clearance
        /// so IFAB Law 11 gaining-an-advantage on GK parries, post rebounds, or uncontrolled deflections is enforced.
        /// </summary>
        public static OffsideCheckResult? SnapshotOffsidePositions(Player kicker, Team defendingTeam, Vector2D ballPos, Team attackingTeam)
        {
            int attackDir = (defendingTeam.AttackDirection != 0) ? -defendingTeam.AttackDirection : ((kicker.TeamId == 0) ? 1 : -1);
            float deepestX = (attackDir > 0) ? -999f : 999f;
            float secondDeepestX = (attackDir > 0) ? -999f : 999f;

            var defs = defendingTeam.Players;
            for (int i = 0; i < defs.Count; i++)
            {
                if (defs[i].IsUnavailable) continue;
                float px = defs[i].Position.X;
                if (attackDir > 0)
                {
                    if (px > deepestX) { secondDeepestX = deepestX; deepestX = px; }
                    else if (px > secondDeepestX) { secondDeepestX = px; }
                }
                else
                {
                    if (px < deepestX) { secondDeepestX = deepestX; deepestX = px; }
                    else if (px < secondDeepestX) { secondDeepestX = px; }
                }
            }

            float ballLineProj = MathF.Max(kicker.Position.X * attackDir, ballPos.X * attackDir);
            float offsideLineProj = MathF.Max(0f, MathF.Max(ballLineProj, secondDeepestX * attackDir));

            uint mask = 0u;
            var attackers = attackingTeam.Players;
            for (int i = 0; i < attackers.Count; i++)
            {
                var att = attackers[i];
                if (att == kicker || att.Role == PlayerRole.GK || att.IsUnavailable) continue;
                if ((att.Position.X * attackDir) > offsideLineProj + 0.12f && att.Id >= 0 && att.Id < 32)
                {
                    mask |= (1u << att.Id);
                }
            }

            return (mask != 0u) ? new OffsideCheckResult(-1, false, ballPos, kicker.TeamId, mask) : null;
        }
    }

    public static class MatchRules
    {
        public static bool CheckGoal(Ball ball, out int scoringTeamId)
        {
            return CheckGoal(ball, 1, -1, out scoringTeamId);
        }

        public static bool CheckGoal(Ball ball, int homeAttackDirection, int awayAttackDirection, out int scoringTeamId)
        {
            scoringTeamId = -1;

            if (ball.Height > PitchDimensions.GoalHeight) return false;

            // Check East Goal (+X >= 52.5m): whichever team attacks +1 scores here
            if (ball.Position.X >= PitchDimensions.HalfLength && MathF.Abs(ball.Position.Y) <= PitchDimensions.GoalHalfWidth)
            {
                scoringTeamId = (homeAttackDirection > 0) ? 0 : 1;
                return true;
            }

            // Check West Goal (-X <= -52.5m): whichever team attacks -1 scores here
            if (ball.Position.X <= -PitchDimensions.HalfLength && MathF.Abs(ball.Position.Y) <= PitchDimensions.GoalHalfWidth)
            {
                scoringTeamId = (awayAttackDirection < 0) ? 1 : 0;
                return true;
            }

            return false;
        }

        public static bool CheckOutOfBounds(Ball ball, out MatchEventType restartType, out Vector2D restartPos, out int restartTeamId)
        {
            return CheckOutOfBounds(ball, 1, -1, out restartType, out restartPos, out restartTeamId);
        }

        public static bool CheckOutOfBounds(Ball ball, int homeAttackDirection, int awayAttackDirection, out MatchEventType restartType, out Vector2D restartPos, out int restartTeamId)
        {
            restartType = MatchEventType.ThrowIn;
            restartPos = Vector2D.Zero;
            restartTeamId = (ball.LastTouchTeamId == 0) ? 1 : 0; // Awarded to opposing team

            // Check Touchlines (top/bottom)
            if (MathF.Abs(ball.Position.Y) > PitchDimensions.HalfWidth)
            {
                restartType = MatchEventType.ThrowIn;
                float clampedX = MathF.Max(-PitchDimensions.HalfLength + 2.0f, MathF.Min(PitchDimensions.HalfLength - 2.0f, ball.Position.X));
                float lineY = (ball.Position.Y > 0) ? PitchDimensions.HalfWidth - 0.8f : -PitchDimensions.HalfWidth + 0.8f;
                restartPos = new Vector2D(clampedX, lineY);
                return true;
            }

            // Check Goal Lines (end lines)
            if (MathF.Abs(ball.Position.X) > PitchDimensions.HalfLength)
            {
                bool isWestEnd = ball.Position.X < 0;
                // Team defending the West (-X) end has AttackDirection > 0; team defending East (+X) end has AttackDirection < 0.
                int defendingTeamId = isWestEnd
                    ? ((homeAttackDirection > 0) ? 0 : 1)
                    : ((homeAttackDirection < 0) ? 0 : 1);

                if (ball.LastTouchTeamId == defendingTeamId)
                {
                    // Corner Kick for attacking team
                    restartType = MatchEventType.CornerKick;
                    restartTeamId = (defendingTeamId == 0) ? 1 : 0;
                    float cornerX = isWestEnd ? -PitchDimensions.HalfLength : PitchDimensions.HalfLength;
                    float cornerY = (ball.Position.Y > 0) ? PitchDimensions.HalfWidth : -PitchDimensions.HalfWidth;
                    restartPos = new Vector2D(cornerX, cornerY);
                }
                else
                {
                    // Goal Kick for defending team
                    restartType = MatchEventType.GoalKick;
                    restartTeamId = defendingTeamId;
                    float goalKickX = isWestEnd ? -PitchDimensions.HalfLength + PitchDimensions.GoalAreaLength : PitchDimensions.HalfLength - PitchDimensions.GoalAreaLength;
                    restartPos = new Vector2D(goalKickX, (ball.Position.Y > 0) ? 5.0f : -5.0f);
                }
                return true;
            }

            return false;
        }
    }
}
