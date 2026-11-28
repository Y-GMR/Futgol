namespace Futgol.Engine.AI
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.CompilerServices;
    using Futgol.Engine.Entities;
    using Futgol.Engine.Math;
    public static class Steering
    {
        private sealed class SteeringTracker
        {
            public Vector2D LastPlayerPos;
            public Vector2D LastRawTarget;
            public Vector2D SmoothedTarget;
            public float LastVelocityLenSq;
            public int ReversalHoldTicks;
            public bool HasTarget;
        }

        private struct TrackerSlot
        {
            public Player? Player;
            public SteeringTracker? Tracker;
        }

        private const int TrackerCacheSize = 64;
        private const int TrackerCacheMask = TrackerCacheSize - 1;

        private static readonly ConditionalWeakTable<Player, SteeringTracker> Trackers = new();

        [ThreadStatic]
        private static TrackerSlot[]? t_trackerCache;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static SteeringTracker GetOrCreateTracker(Player player)
        {
            var cache = t_trackerCache ??= new TrackerSlot[TrackerCacheSize];
            int idx = RuntimeHelpers.GetHashCode(player) & TrackerCacheMask;
            ref TrackerSlot slot = ref cache[idx];
            if (ReferenceEquals(slot.Player, player) && slot.Tracker != null)
            {
                return slot.Tracker;
            }

            var tracker = Trackers.GetOrCreateValue(player);
            slot.Player = player;
            slot.Tracker = tracker;
            return tracker;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static SteeringTracker? TryGetTracker(Player player)
        {
            var cache = t_trackerCache;
            if (cache != null)
            {
                int idx = RuntimeHelpers.GetHashCode(player) & TrackerCacheMask;
                ref TrackerSlot slot = ref cache[idx];
                if (ReferenceEquals(slot.Player, player))
                {
                    return slot.Tracker;
                }
            }

            if (Trackers.TryGetValue(player, out var tracker))
            {
                if (cache != null)
                {
                    int idx = RuntimeHelpers.GetHashCode(player) & TrackerCacheMask;
                    cache[idx].Player = player;
                    cache[idx].Tracker = tracker;
                }
                return tracker;
            }

            return null;
        }

        private const float TargetSnapDistanceSq = 100.0f;      // 10m jump triggers immediate re-seed
        private const float TeleportDetectDistanceSq = 2.25f;   // 1.5m teleport resets tracking
        private const float ReversalJitterRadiusSq = 2.25f;     // Suppress 1-tick micro-flips within 1.5m
        private const float TargetShiftSnapSq = 1.00f;          // >= 1.0m genuine shift (e.g. pull-back/deflection) commits immediately
        private const int ReversalConfirmationTicks = 2;        // Hold only 1 tick against micro-jitter flips

        public static void ResetTracking(Player player)
        {
            var tracker = TryGetTracker(player);
            if (tracker != null)
            {
                tracker.HasTarget = false;
                tracker.ReversalHoldTicks = 0;
            }
        }

        /// <summary>
        /// Updates and returns an exponentially averaged target for <paramref name="player"/> with
        /// hysteresis against short-range reversal jitter while snapping cleanly on genuine pull-backs.
        /// </summary>
        public static Vector2D SmoothTarget(Player player, Vector2D rawTarget)
        {
            var tracker = GetOrCreateTracker(player);
            float velLenSq = player.Velocity.LengthSquared();

            bool bypassSmoothing = player.HasBall &&
                (player.DribblePace == DribblePaceState.BurstCut || player.DribblePace == DribblePaceState.CuttingTakeOn);
            bool teleported = tracker.HasTarget && player.Position.DistanceSquaredTo(tracker.LastPlayerPos) > TeleportDetectDistanceSq;
            bool stoppedFromMotion = tracker.HasTarget && velLenSq < 1e-4f && tracker.LastVelocityLenSq > 0.04f;
            bool largeTargetJump = tracker.HasTarget && rawTarget.DistanceSquaredTo(tracker.SmoothedTarget) > TargetSnapDistanceSq;

            if (!tracker.HasTarget || bypassSmoothing || teleported || stoppedFromMotion || largeTargetJump)
            {
                tracker.SmoothedTarget = rawTarget;
                tracker.LastRawTarget = rawTarget;
                tracker.ReversalHoldTicks = 0;
                tracker.HasTarget = true;
            }
            else
            {
                Vector2D toRaw = rawTarget - player.Position;
                float rawDistSq = toRaw.LengthSquared();
                Vector2D toPrev = tracker.SmoothedTarget - player.Position;
                float shiftSq = rawTarget.DistanceSquaredTo(tracker.LastRawTarget);
                float prevLenSq = toPrev.LengthSquared();
                bool sharpCut = (prevLenSq > 0.01f && rawDistSq > 0.01f)
                    ? ((toPrev.Dot(toRaw) / MathF.Sqrt(prevLenSq * rawDistSq)) < 0.45f)
                    : (toPrev.Dot(toRaw) < 0f);

                if (sharpCut)
                {
                    bool isMicroJitter = velLenSq > 4.0f
                        && rawDistSq < ReversalJitterRadiusSq
                        && shiftSq < TargetShiftSnapSq
                        && prevLenSq > 0.04f;

                    if (isMicroJitter && tracker.ReversalHoldTicks + 1 < ReversalConfirmationTicks)
                    {
                        tracker.ReversalHoldTicks++;
                        tracker.LastPlayerPos = player.Position;
                        tracker.LastRawTarget = rawTarget;
                        tracker.LastVelocityLenSq = velLenSq;
                        return tracker.SmoothedTarget;
                    }

                    // Genuine sharp cut / reversal: snap directly rather than dragging a boat arc through stale target
                    tracker.ReversalHoldTicks = 0;
                    tracker.SmoothedTarget = rawTarget;
                }
                else
                {
                    tracker.ReversalHoldTicks = 0;
                    float alpha = 0.82f;
                    if (velLenSq > 1.5f && rawDistSq > 1e-4f)
                    {
                        Vector2D velNorm = player.Velocity / MathF.Sqrt(velLenSq);
                        float rawAlign = (toRaw / MathF.Sqrt(rawDistSq)).Dot(velNorm);
                        // Crisp 2D human step targeting when shifting laterally/diagonally (> ~45deg) without vehicle arc lag
                        alpha = (rawAlign < 0.70f && rawDistSq > 0.6f) ? 0.92f : 0.80f;
                    }
                    tracker.SmoothedTarget = Vector2D.Lerp(tracker.SmoothedTarget, rawTarget, alpha);
                }
            }

            tracker.LastPlayerPos = player.Position;
            tracker.LastRawTarget = rawTarget;
            tracker.LastVelocityLenSq = velLenSq;
            return tracker.SmoothedTarget;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2D Seek(Player player, Vector2D target, float desiredSpeed)
        {
            Vector2D effectiveTarget = SmoothTarget(player, target);
            Vector2D toTarget = effectiveTarget - player.Position;
            float distSq = toTarget.LengthSquared();

            if (distSq < 1e-4f)
            {
                return -player.Velocity * 0.5f;
            }

            Vector2D dirToTarget = toTarget / MathF.Sqrt(distSq);
            Vector2D desiredVelocity = dirToTarget * desiredSpeed;
            Vector2D steer = desiredVelocity - player.Velocity;
            float velLenSq = player.Velocity.LengthSquared();
            if (velLenSq > 1.0f)
            {
                float velLen = MathF.Sqrt(velLenSq);
                float alignDot = (player.Velocity / velLen).Dot(dirToTarget);
                if (alignDot < 0.78f)
                {
                    // Omnidirectional 2D step/cut urgency: brake unwanted drift and step decisively along target vector
                    float urgency = 1.0f + ((0.78f - alignDot) / 1.78f) * 2.15f;
                    steer *= urgency;
                }
            }
            return steer;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2D Arrive(Player player, Vector2D target, float desiredSpeed, float slowingRadius = 3.5f)
        {
            var tracker = TryGetTracker(player);
            if (tracker != null)
            {
                // Clear Seek smoothing history when arriving so subsequent Seek starts fresh
                tracker.HasTarget = false;
                tracker.ReversalHoldTicks = 0;
                tracker.LastPlayerPos = player.Position;
                tracker.LastVelocityLenSq = player.Velocity.LengthSquared();
            }

            Vector2D toTarget = target - player.Position;
            float dist = toTarget.Length();

            if (dist < 0.08f) return -player.Velocity * 18.0f;

            // Physical stopping envelope (v^2 = 2 * a * d) prevents high-speed overshoot and reverse oscillation
            float safeDecel = MathF.Max(2.5f, player.Attributes.GetMaxDeceleration() * 0.72f);
            float brakingSpeed = MathF.Sqrt(2.0f * safeDecel * MathF.Max(0f, dist - 0.04f));
            float rampSpeed = (dist < slowingRadius && slowingRadius > 0.01f)
                ? desiredSpeed * (dist / slowingRadius)
                : desiredSpeed;
            float speed = MathF.Min(desiredSpeed, MathF.Min(brakingSpeed, rampSpeed));
            float currentSpeed = player.Velocity.Length();
            float gain = (currentSpeed > speed) ? 18.0f : 4.5f;
            Vector2D desiredVelocity = (toTarget / dist) * speed;
            return (desiredVelocity - player.Velocity) * gain;
        }

        public static Vector2D Separate(Player player, IReadOnlyList<Player> neighbors, float minDistance = 3.5f, float maxForce = 12.0f)
        {
            Vector2D separationForce = Vector2D.Zero;
            int count = 0;
            int neighborCount = neighbors.Count;
            float hardRadius = 0.65f; // Physical player body personal space
            float minDistanceSq = minDistance * minDistance;

            for (int i = 0; i < neighborCount; i++)
            {
                var neighbor = neighbors[i];
                if (neighbor == player || neighbor.IsUnavailable) continue;

                Vector2D diff = player.Position - neighbor.Position;
                float distSq = diff.LengthSquared();

                if (distSq < minDistanceSq && distSq > 1e-4f)
                {
                    float dist = MathF.Sqrt(distSq);
                    Vector2D pushDir = diff / dist;

                    if (dist < hardRadius)
                    {
                        // Emergency physical anti-clipping repulsive force
                        float hardRatio = (hardRadius - dist) / hardRadius;
                        separationForce += pushDir * (hardRatio * hardRatio * 25.0f);
                    }
                    else
                    {
                        // Smooth social spacing force
                        float ratio = (minDistance - dist) / minDistance;
                        separationForce += pushDir * (ratio * ratio * maxForce);
                    }
                    count++;
                }
            }

            return count > 0 ? separationForce : Vector2D.Zero;
        }

        public static Vector2D Interpose(Player defender, Vector2D attackerPos, Vector2D targetToProtect, float positionRatio = 0.55f)
        {
            Vector2D targetSpot = Vector2D.Lerp(targetToProtect, attackerPos, positionRatio);
            return Arrive(defender, targetSpot, defender.Attributes.GetMaxSprintSpeed() * 0.9f);
        }
    }
}
