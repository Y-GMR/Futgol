namespace Futgol.Engine.Entities
{
    using System;
    using System.Collections.Generic;
    using Futgol.Engine.Math;
    using Futgol.Engine.Tactics;
    public class Team
    {
        public int TeamId { get; set; }
        public string Name { get; set; }
        public string ShortName { get; set; }
        public uint PrimaryColorRgba { get; set; }
        public uint SecondaryColorRgba { get; set; }
        public int AttackDirection { get; set; } // +1 = attacking right (+X), -1 = attacking left (-X)

        private static readonly PlayerRole _cfRole;
        private static readonly bool _hasCfRole = Enum.TryParse<PlayerRole>("CF", out _cfRole);

        private float _starRating = 4.0f;

        /// <summary>
        /// Team Overall Star Rating from 0.0 to 5.0 stars.
        /// Scales player technical execution, composure, unforced first-touch error variance, and tactical compactness.
        /// </summary>
        public float StarRating
        {
            get => _starRating;
            set
            {
                _starRating = MathF.Max(0.0f, MathF.Min(5.0f, value));
                ApplyStarRatingScaling();
            }
        }

        /// <summary>
        /// Expected unforced first-touch error variance.
        /// Lower-rated teams (e.g. 1.0 star) exhibit ~0.225 error variance, while 5.0-star elite teams have ~0.025.
        /// </summary>
        public float FirstTouchErrorVariance => ((5.5f - StarRating) / 5.0f) * 0.25f;

        /// <summary>
        /// Pressing compactness factor (0.65 for 0.0 stars to 1.00 for 5.0 stars).
        /// High-star teams maintain synchronized, compact defensive lines without allowing seams.
        /// </summary>
        public float PressingCompactness => 0.65f + (StarRating / 5.0f) * 0.35f;

        /// <summary>
        /// Positional discipline and mental composure retention factor (0.60 for 0.0 stars to 1.00 for 5.0 stars).
        /// </summary>
        public float PositionalDiscipline => 0.60f + (StarRating / 5.0f) * 0.40f;

        /// <summary>
        /// Mental composure bonus applied across the squad (-12.0 for 0.0 stars to +8.0 for 5.0 stars).
        /// </summary>
        public float ComposureModifier => (StarRating - 4.0f) * 4.0f;

        public PlayerList Players { get; set; } = new();
        public Formation Formation { get; set; }
        public TeamTactics Tactics { get; set; } = new();
        public TacticalStyle BaseTacticalStyle { get; set; } = TacticalStyle.Balanced;
        public bool EnableDynamicTacticalSwitching { get; set; } = true;
        public int LastAdaptedMinute { get; set; } = -1;
        public int LastTacticalSwitchMinute { get; set; } = -10;
        public int DynamicTacticalSwitchesCount { get; set; } = 0;
        public string ActiveTacticalTempo { get; set; } = "Standard";
        public string LastTacticalShiftLog { get; set; } = string.Empty;

        public Player? Goalkeeper { get; private set; }

        public bool HasPossession
        {
            get
            {
                int count = Players.Count;
                for (int i = 0; i < count; i++)
                {
                    if (Players[i].HasBall) return true;
                }
                return false;
            }
        }

        public Player? BallCarrier
        {
            get
            {
                int count = Players.Count;
                for (int i = 0; i < count; i++)
                {
                    if (Players[i].HasBall) return Players[i];
                }
                return null;
            }
        }

        public Team(int teamId, string name, string shortName, uint primaryColor, uint secondaryColor, int attackDirection, Formation formation, TeamTactics? tactics = null, float starRating = 4.0f)
        {
            TeamId = teamId;
            Name = name;
            ShortName = shortName;
            PrimaryColorRgba = primaryColor;
            SecondaryColorRgba = secondaryColor;
            AttackDirection = attackDirection;
            Formation = formation;
            Tactics = tactics ?? new TeamTactics();
            BaseTacticalStyle = Tactics.Style;
            _starRating = MathF.Max(0.0f, MathF.Min(5.0f, starRating));
            ApplyStarRatingScaling();
        }

        /// <summary>
        /// Generates a randomized team star rating between min and max (defaults to 0.5 - 5.0 stars).
        /// </summary>
        public static float GenerateRandomStarRating(Random? rng = null, float min = 0.5f, float max = 5.0f, bool roundToHalfStar = true)
        {
            rng ??= Random.Shared;
            float val = min + (float)rng.NextDouble() * (max - min);
            if (roundToHalfStar)
            {
                val = MathF.Round(val * 2.0f) / 2.0f;
            }
            return MathF.Max(0.0f, MathF.Min(5.0f, val));
        }

        /// <summary>
        /// Assigns a random star rating to this team and applies dynamic scaling across the squad.
        /// </summary>
        public void AssignRandomStarRating(Random? rng = null, float min = 0.5f, float max = 5.0f, bool roundToHalfStar = true)
        {
            StarRating = GenerateRandomStarRating(rng, min, max, roundToHalfStar);
        }

        /// <summary>
        /// Scales player attributes, first-touch composure, and tactical compactness based on the team's StarRating.
        /// </summary>
        public void ApplyStarRatingScaling()
        {
            float starDelta = StarRating - 4.0f; // 0 for default 4-star baseline
            if (MathF.Abs(starDelta) < 0.01f) return;

            float attrOffset = starDelta * 3.5f;
            int count = Players.Count;
            for (int i = 0; i < count; i++)
            {
                var p = Players[i];
                if (p.BaseAttributes == null || p.Attributes == null) continue;

                if (p.Role == PlayerRole.GK)
                {
                    p.Attributes.Composure = MathF.Max(35f, MathF.Min(99f, p.BaseAttributes.Composure + attrOffset));
                    p.Attributes.GkPositioning = MathF.Max(35f, MathF.Min(99f, p.BaseAttributes.GkPositioning + attrOffset * 0.8f));
                    p.Attributes.GkHandling = MathF.Max(35f, MathF.Min(99f, p.BaseAttributes.GkHandling + attrOffset * 0.8f));
                    p.Attributes.Consistency = MathF.Max(35f, MathF.Min(99f, p.BaseAttributes.Consistency + attrOffset));
                    continue;
                }

                p.Attributes.Composure = MathF.Max(35f, MathF.Min(99f, p.BaseAttributes.Composure + attrOffset));
                p.Attributes.BallControl = MathF.Max(35f, MathF.Min(99f, p.BaseAttributes.BallControl + attrOffset));
                p.Attributes.DefensiveAwareness = MathF.Max(35f, MathF.Min(99f, p.BaseAttributes.DefensiveAwareness + attrOffset * 0.8f));
                p.Attributes.Decisions = MathF.Max(35f, MathF.Min(99f, p.BaseAttributes.Decisions + attrOffset * 0.8f));
                p.Attributes.Anticipation = MathF.Max(35f, MathF.Min(99f, p.BaseAttributes.Anticipation + attrOffset * 0.8f));
                p.Attributes.Consistency = MathF.Max(35f, MathF.Min(99f, p.BaseAttributes.Consistency + attrOffset));
            }
        }

        public void AddPlayer(Player player)
        {
            player.TeamId = TeamId;
            Players.Add(player);
            if (player.Role == PlayerRole.GK)
            {
                Goalkeeper = player;
            }

            if (MathF.Abs(StarRating - 4.0f) > 0.01f && player.BaseAttributes != null && player.Attributes != null)
            {
                float attrOffset = (StarRating - 4.0f) * 3.5f;
                if (player.Role == PlayerRole.GK)
                {
                    player.Attributes.Composure = MathF.Max(35f, MathF.Min(99f, player.BaseAttributes.Composure + attrOffset));
                    player.Attributes.GkPositioning = MathF.Max(35f, MathF.Min(99f, player.BaseAttributes.GkPositioning + attrOffset * 0.8f));
                    player.Attributes.GkHandling = MathF.Max(35f, MathF.Min(99f, player.BaseAttributes.GkHandling + attrOffset * 0.8f));
                    player.Attributes.Consistency = MathF.Max(35f, MathF.Min(99f, player.BaseAttributes.Consistency + attrOffset));
                }
                else
                {
                    player.Attributes.Composure = MathF.Max(35f, MathF.Min(99f, player.BaseAttributes.Composure + attrOffset));
                    player.Attributes.BallControl = MathF.Max(35f, MathF.Min(99f, player.BaseAttributes.BallControl + attrOffset));
                    player.Attributes.DefensiveAwareness = MathF.Max(35f, MathF.Min(99f, player.BaseAttributes.DefensiveAwareness + attrOffset * 0.8f));
                    player.Attributes.Decisions = MathF.Max(35f, MathF.Min(99f, player.BaseAttributes.Decisions + attrOffset * 0.8f));
                    player.Attributes.Anticipation = MathF.Max(35f, MathF.Min(99f, player.BaseAttributes.Anticipation + attrOffset * 0.8f));
                    player.Attributes.Consistency = MathF.Max(35f, MathF.Min(99f, player.BaseAttributes.Consistency + attrOffset));
                }
            }
        }

        /// <summary>
        /// Resolves the designated central striker for kickoff and attacking restarts.
        /// Strictly follows the priority chain: ST -> CF -> CAM -> LW/RW -> Foremost Outfield Player.
        /// Guaranteed NEVER to return a Goalkeeper (PlayerRole.GK).
        /// </summary>
        public Player GetStriker()
        {
            var players = Players.BoundList ?? (IReadOnlyList<Player>)Players;
            int count = players.Count;

            // 1. Primary: Central Striker
            for (int i = 0; i < count; i++)
            {
                if (!players[i].IsUnavailable && players[i].Role == PlayerRole.ST) return players[i];
            }

            // 2. Secondary: Center Forward
            if (_hasCfRole)
            {
                for (int i = 0; i < count; i++)
                {
                    if (!players[i].IsUnavailable && players[i].Role == _cfRole) return players[i];
                }
            }

            // 3. Tertiary: Central Attacking Midfielder
            for (int i = 0; i < count; i++)
            {
                if (!players[i].IsUnavailable && players[i].Role == PlayerRole.CAM) return players[i];
            }

            // 4. Quaternary: Wingers
            for (int i = 0; i < count; i++)
            {
                if (!players[i].IsUnavailable && (players[i].Role == PlayerRole.LW || players[i].Role == PlayerRole.RW)) return players[i];
            }

            // 5. Fallback: Foremost Outfield Player (Excluding GK)
            Player? foremostOutfielder = null;
            float maxAdvance = float.MinValue;

            for (int i = 0; i < count; i++)
            {
                var p = players[i];
                if (p.Role == PlayerRole.GK || p.IsUnavailable) continue;

                float advance = p.HomePosition.X * AttackDirection;
                if (advance > maxAdvance)
                {
                    maxAdvance = advance;
                    foremostOutfielder = p;
                }
            }

            if (foremostOutfielder != null) return foremostOutfielder;

            // 6. Absolute Defensive Guard: First active non-GK outfield player (fallback to any non-GK)
            for (int i = 0; i < count; i++)
            {
                if (!players[i].IsUnavailable && players[i].Role != PlayerRole.GK) return players[i];
            }
            for (int i = 0; i < count; i++)
            {
                if (players[i].Role != PlayerRole.GK) return players[i];
            }

            // Absolute guard: NEVER return a Goalkeeper under any circumstance
            throw new InvalidOperationException("No outfield player available to serve as striker. Goalkeepers are strictly prohibited from taking kickoffs.");
        }

        public Player GetClosestOutfieldPlayer(Vector2D pos, Player? exclude = null)
        {
            int count = Players.Count;
            Player? closest = null;
            float minDSq = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                var p = Players[i];
                if (p.Role == PlayerRole.GK || p == exclude || p.IsUnavailable) continue;

                float dSq = p.Position.DistanceSquaredTo(pos);
                if (dSq < minDSq)
                {
                    minDSq = dSq;
                    closest = p;
                }
            }

            if (closest != null) return closest;

            for (int i = 0; i < count; i++)
            {
                var p = Players[i];
                if (p.Role != PlayerRole.GK && p != exclude && !p.IsUnavailable) return p;
            }
            for (int i = 0; i < count; i++)
            {
                var p = Players[i];
                if (p.Role != PlayerRole.GK && p != exclude) return p;
            }

            return count > 1 ? Players[1] : Players[0];
        }

        /// <summary>
        /// Switches the team's active tactical style and formation in-flight without resetting player positions.
        /// </summary>
        public bool SwitchTacticsInPlay(TacticalStyle newStyle, int matchMinute, string reason)
        {
            if (Tactics.Style == newStyle) return false;

            Tactics = TeamTactics.CreateForStyle(newStyle);
            Formation = newStyle switch
            {
                TacticalStyle.TikiTaka => FormationRegistry.Create433(),
                TacticalStyle.DirectCounter => FormationRegistry.Create4231(),
                TacticalStyle.Catenaccio => FormationRegistry.Create532Catenaccio(),
                TacticalStyle.JogoBonito or TacticalStyle.FluidAttacking => FormationRegistry.Create433JogoBonito(),
                TacticalStyle.KickAndRush => FormationRegistry.Create442(),
                TacticalStyle.Gegenpress => FormationRegistry.Create433Holding(),
                TacticalStyle.HighPress => FormationRegistry.Create4141(),
                TacticalStyle.WingPlay => FormationRegistry.Create442Diamond(),
                TacticalStyle.ParkTheBus => FormationRegistry.Create541(),
                _ => FormationRegistry.Create433()
            };

            // Re-map outfield player roles to match the new formation shape
            int count = System.Math.Min(Players.Count, Formation.Positions.Count);
            for (int i = 0; i < count; i++)
            {
                if (Players[i].Role == PlayerRole.GK) continue;
                Players[i].Role = Formation.Positions[i].Role;
            }

            LastTacticalSwitchMinute = matchMinute;
            DynamicTacticalSwitchesCount++;
            LastTacticalShiftLog = $"[{matchMinute}'] {Name} shifted to {Tactics.DisplayName} ({Formation.Name}) - {reason}";
            LastAdaptedMinute = -1; // Force immediate attribute re-adaptation
            return true;
        }

        /// <summary>
        /// Dynamically adapts team tactical style, formation, sliders, and player attributes per match minute
        /// based on match state, scoreline, possession, and stamina, scaled by team StarRating.
        /// </summary>
        public void AdaptAttributesForMinute(int matchMinute, int scoreDiff, float possessionPct = 50f, TacticalStyle? oppStyle = null)
        {
            if (matchMinute == LastAdaptedMinute) return;

            // 1. Dynamic AI Coach Tactical & Formation Switching (responsive to scoreline, red cards, momentum, and fatigue)
            int sentOffCount = 0;
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].IsSentOff) sentOffCount++;
            }
            bool urgentContext = (sentOffCount > 0 && matchMinute >= 8) || (System.Math.Abs(scoreDiff) >= 2 && matchMinute >= 12);
            int switchCooldown = urgentContext ? 6 : 8;
            if (EnableDynamicTacticalSwitching && (matchMinute >= 18 || urgentContext) && (matchMinute - LastTacticalSwitchMinute) >= switchCooldown)
            {
                float avgStamina = 85f;
                int outCount = 0;
                float stamSum = 0f;
                for (int i = 0; i < Players.Count; i++)
                {
                    if (Players[i].Role == PlayerRole.GK) continue;
                    stamSum += Players[i].MatchStamina;
                    outCount++;
                }
                if (outCount > 0) avgStamina = stamSum / outCount;

                TacticalStyle targetStyle = Tactics.Style;
                string shiftReason = "";

                if (scoreDiff < 0 && matchMinute >= 65)
                {
                    // Trailing in final phase -> Urgent Direct Bombardment or All-Out Overload
                    targetStyle = (BaseTacticalStyle == TacticalStyle.TikiTaka || BaseTacticalStyle == TacticalStyle.JogoBonito || BaseTacticalStyle == TacticalStyle.FluidAttacking)
                        ? TacticalStyle.FluidAttacking
                        : TacticalStyle.KickAndRush;
                    shiftReason = "Chasing late equalizer (All-Out Attack)";
                }
                else if ((scoreDiff <= -2 && matchMinute >= 12) || (scoreDiff < 0 && matchMinute >= 28))
                {
                    // Trailing -> Abandon passive shapes or stall possession and push higher intensity
                    if (Tactics.Style == TacticalStyle.Catenaccio || Tactics.Style == TacticalStyle.DirectCounter || Tactics.Style == TacticalStyle.ParkTheBus || Tactics.Style == TacticalStyle.Balanced)
                    {
                        targetStyle = (BaseTacticalStyle == TacticalStyle.Catenaccio || BaseTacticalStyle == TacticalStyle.ParkTheBus) ? TacticalStyle.Gegenpress : TacticalStyle.FluidAttacking;
                        shiftReason = "Opening shape to chase deficit";
                    }
                    else if ((scoreDiff <= -2 || possessionPct < 48f) && Tactics.Style != TacticalStyle.Gegenpress && Tactics.Style != TacticalStyle.FluidAttacking)
                    {
                        targetStyle = TacticalStyle.Gegenpress;
                        shiftReason = "Stepping up high counter-press while trailing";
                    }
                }
                else if (sentOffCount > 0 && scoreDiff >= 0 && Tactics.Style != TacticalStyle.DirectCounter && Tactics.Style != TacticalStyle.Catenaccio && Tactics.Style != TacticalStyle.ParkTheBus)
                {
                    targetStyle = (StarRating >= 3.5f) ? TacticalStyle.DirectCounter : TacticalStyle.Catenaccio;
                    shiftReason = "Down to 10 men (Compact counter protection)";
                }
                else if ((scoreDiff >= 2 && matchMinute >= 45) || (scoreDiff > 0 && matchMinute >= 68))
                {
                    // Protecting lead -> Lock down space with Catenaccio, Park The Bus, or Direct Counter
                    targetStyle = (scoreDiff == 1) ? (StarRating >= 3.5f ? TacticalStyle.Catenaccio : TacticalStyle.ParkTheBus) : TacticalStyle.DirectCounter;
                    shiftReason = "Protecting lead (Compact Defensive Block)";
                }
                else if (scoreDiff == 0 && matchMinute >= 20 && matchMinute < 65)
                {
                    // Tied in middle phase: adapt to possession starvation, opponent shape, or fatigue
                    if (possessionPct < 42f && (Tactics.Style == TacticalStyle.TikiTaka || Tactics.Style == TacticalStyle.FluidAttacking || Tactics.Style == TacticalStyle.Balanced))
                    {
                        targetStyle = TacticalStyle.DirectCounter;
                        shiftReason = $"Adapting to low possession ({possessionPct:F0}%) with fast counters";
                    }
                    else if (possessionPct > 58f && (Tactics.Style == TacticalStyle.DirectCounter || Tactics.Style == TacticalStyle.Catenaccio))
                    {
                        targetStyle = TacticalStyle.FluidAttacking;
                        shiftReason = $"Exploiting dominant ball control ({possessionPct:F0}%) with Fluid Attacking";
                    }
                    else if (avgStamina < 65f && (Tactics.Style == TacticalStyle.KickAndRush || Tactics.Style == TacticalStyle.JogoBonito || Tactics.Style == TacticalStyle.Gegenpress || Tactics.Style == TacticalStyle.HighPress))
                    {
                        targetStyle = TacticalStyle.Catenaccio;
                        shiftReason = $"Conserving energy (Avg Stamina {avgStamina:F0}%) in compact block";
                    }
                    else if (oppStyle == TacticalStyle.ParkTheBus && Tactics.Style == TacticalStyle.DirectCounter)
                    {
                        targetStyle = TacticalStyle.WingPlay;
                        shiftReason = "Stretching low block via Wing Play";
                    }
                    else if (Tactics.Style != BaseTacticalStyle && (matchMinute - LastTacticalSwitchMinute) >= 18)
                    {
                        targetStyle = BaseTacticalStyle;
                        shiftReason = "Restoring signature tactical identity";
                    }
                }

                if (targetStyle != Tactics.Style && !string.IsNullOrEmpty(shiftReason))
                {
                    SwitchTacticsInPlay(targetStyle, matchMinute, shiftReason);
                }
            }

            LastAdaptedMinute = matchMinute;

            float minuteProgress = MathF.Min(1.0f, MathF.Max(0f, matchMinute / 90f));
            bool isLeading = scoreDiff > 0;
            bool isTrailing = scoreDiff < 0;
            bool isLateMatch = matchMinute >= 70;

            static float ClampStat(float v) => MathF.Max(35f, MathF.Min(99f, v));
            static float ClampSlider(float v, float min = 0.05f, float max = 0.98f) => MathF.Max(min, MathF.Min(max, v));

            // Pressing compactness scales defensive width (tightens line spacing as StarRating increases above 4.0, loosens below 4.0)
            float starOffset = StarRating - 4.0f;
            float compactnessScale = 1.0f - (starOffset * 0.05f);

            switch (Tactics.Style)
            {
                case TacticalStyle.TikiTaka:
                    Tactics.PressingLine = ClampSlider(0.78f + (isTrailing ? 0.08f : (isLeading && isLateMatch ? -0.06f : 0.02f * minuteProgress)));
                    Tactics.Directness = ClampSlider(0.16f + (isTrailing && isLateMatch ? 0.14f : -0.03f * minuteProgress));
                    Tactics.TeamWidth = ClampSlider((0.88f + (isTrailing ? 0.08f : 0f)) * compactnessScale, 0.75f, 1.28f);
                    ActiveTacticalTempo = isTrailing ? $"Min {matchMinute}': Urgent Passing Tempo" : $"Min {matchMinute}': Short Passing Tempo (+Pass/+Vision)";
                    break;

                case TacticalStyle.DirectCounter:
                    Tactics.PressingLine = ClampSlider(0.25f + (isTrailing ? 0.12f : -0.03f * minuteProgress));
                    Tactics.Directness = ClampSlider(0.86f + 0.06f * minuteProgress + (isLeading ? 0.04f : 0f));
                    Tactics.RiskTolerance = ClampSlider(0.82f + 0.08f * minuteProgress);
                    ActiveTacticalTempo = $"Min {matchMinute}': Counter-Attack Transition (+Pace/+Finish)";
                    break;

                case TacticalStyle.Catenaccio:
                    Tactics.PressingLine = ClampSlider(0.12f + (isTrailing && isLateMatch ? 0.18f : (isLeading ? -0.04f : 0f)));
                    Tactics.TeamWidth = ClampSlider((0.80f + (isLeading ? -0.04f : 0f)) * compactnessScale, 0.70f, 1.25f);
                    Tactics.Directness = ClampSlider(0.68f + (isLeading ? 0.10f : 0.04f * minuteProgress));
                    ActiveTacticalTempo = isLeading ? $"Min {matchMinute}': Deep Defensive Block (+Def/+Tackle)" : $"Min {matchMinute}': Compact Low Block & Counter (+Def/+Aware)";
                    break;

                case TacticalStyle.JogoBonito:
                case TacticalStyle.FluidAttacking:
                    Tactics.PressingLine = ClampSlider(0.66f + 0.06f * minuteProgress);
                    Tactics.RiskTolerance = ClampSlider(0.86f + 0.06f * minuteProgress);
                    Tactics.OverlapFrequency = ClampSlider(0.90f + (isTrailing ? 0.06f : 0f));
                    ActiveTacticalTempo = $"Min {matchMinute}': Expressive Attacking Play (+Drib/+Flair/+Curve)";
                    break;

                case TacticalStyle.KickAndRush:
                    Tactics.Directness = ClampSlider(0.95f + (isLateMatch ? 0.03f : 0f));
                    Tactics.TeamWidth = ClampSlider(1.25f * compactnessScale, 0.80f, 1.30f);
                    Tactics.OverlapFrequency = ClampSlider(0.88f + 0.06f * minuteProgress);
                    ActiveTacticalTempo = isLateMatch ? $"Min {matchMinute}': Direct Long-Ball Play (+Power/+Head)" : $"Min {matchMinute}': Direct Long-Ball & Early Cross (+Power/+Cross)";
                    break;

                case TacticalStyle.Gegenpress:
                case TacticalStyle.HighPress:
                    Tactics.PressingLine = ClampSlider(0.90f + (isTrailing ? 0.06f : 0.02f * minuteProgress));
                    Tactics.Directness = ClampSlider(0.62f + 0.04f * minuteProgress);
                    Tactics.TeamWidth = ClampSlider(1.05f * compactnessScale, 0.78f, 1.20f);
                    ActiveTacticalTempo = $"Min {matchMinute}': High Pressing Tempo (+Press/+Stamina)";
                    break;

                case TacticalStyle.WingPlay:
                    Tactics.PressingLine = ClampSlider(0.55f + 0.04f * minuteProgress);
                    Tactics.TeamWidth = ClampSlider(1.28f, 0.85f, 1.32f);
                    Tactics.OverlapFrequency = ClampSlider(0.95f);
                    ActiveTacticalTempo = $"Min {matchMinute}': Wide Wing Overload (+Cross/+Wing)";
                    break;

                case TacticalStyle.ParkTheBus:
                    Tactics.PressingLine = ClampSlider(0.08f + (isTrailing && isLateMatch ? 0.12f : 0.0f));
                    Tactics.TeamWidth = ClampSlider(0.75f * compactnessScale, 0.65f, 1.15f);
                    Tactics.Directness = ClampSlider(0.75f);
                    ActiveTacticalTempo = $"Min {matchMinute}': Low Defensive Block (+Def/+Block)";
                    break;

                default:
                    ActiveTacticalTempo = $"Min {matchMinute}': Balanced Tactical Rhythm";
                    break;
            }

            // Per-minute dynamic player attribute modulation scaled by active tactic, match phase, player stamina, and StarRating
            float starAttrDelta = starOffset * 2.5f;
            float touchErrorMod = (starOffset < 0f) ? MathF.Abs(starOffset) * 3.5f : 0f;
            float starComposureMod = starOffset * 2.0f;

            int count = Players.Count;
            for (int i = 0; i < count; i++)
            {
                var p = Players[i];
                if (p.Role == PlayerRole.GK) continue;

                var b = p.BaseAttributes;
                var a = p.Attributes;
                float enduranceRatio = MathF.Max(0.65f, p.MatchStamina / 100f);
                float rhythmScale = 0.45f + 0.55f * minuteProgress; // Builds from minute 1' to 90'

                switch (Tactics.Style)
                {
                    case TacticalStyle.TikiTaka:
                        {
                            float passBoost = (2.5f + 3.5f * rhythmScale + starAttrDelta * 0.5f) * (isTrailing ? 1.15f : 1.0f);
                            float ctrlBoost = 2.0f + 3.0f * rhythmScale + starAttrDelta * 0.5f - touchErrorMod;
                            a.ShortPassing = ClampStat(b.ShortPassing + passBoost);
                            a.Vision = ClampStat(b.Vision + passBoost);
                            a.BallControl = ClampStat(b.BallControl + ctrlBoost);
                            a.Composure = ClampStat(b.Composure + ctrlBoost + starComposureMod);
                            a.Agility = ClampStat((b.Agility + 2.0f * rhythmScale) * (0.92f + 0.08f * enduranceRatio));
                            p.PerMinuteTacticalModSummary = $"Tiki-Taka {matchMinute}': ShPass +{passBoost:F1}, Vision +{passBoost:F1}, Ctrl +{ctrlBoost:F1}";
                        }
                        break;

                    case TacticalStyle.DirectCounter:
                        {
                            float burstBoost = (2.5f + 3.5f * rhythmScale + starAttrDelta * 0.4f) * (isLeading ? 1.15f : 1.0f);
                            float finBoost = 2.0f + 3.0f * rhythmScale + starAttrDelta * 0.4f;
                            a.Acceleration = ClampStat(b.Acceleration + burstBoost);
                            a.SprintSpeed = ClampStat(b.SprintSpeed + burstBoost);
                            a.AttackingPositioning = ClampStat(b.AttackingPositioning + finBoost + (isTrailing ? 2.0f : 0f));
                            a.Finishing = ClampStat(b.Finishing + finBoost);
                            a.ShotPower = ClampStat(b.ShotPower + 2.5f * rhythmScale);
                            a.LongPassing = ClampStat(b.LongPassing + 3.0f * rhythmScale);
                            if (MathF.Abs(starOffset) > 0.01f)
                            {
                                a.BallControl = ClampStat(b.BallControl + starAttrDelta * 0.5f - touchErrorMod);
                                a.Composure = ClampStat(b.Composure + starComposureMod);
                            }
                            p.PerMinuteTacticalModSummary = $"Counter {matchMinute}': Pace +{burstBoost:F1}, Finish +{finBoost:F1}, LongPass +{(3.0f * rhythmScale):F1}";
                        }
                        break;

                    case TacticalStyle.Catenaccio:
                    case TacticalStyle.ParkTheBus:
                        {
                            float defBoost = (3.0f + 4.0f * rhythmScale + starAttrDelta * 0.6f) * (isLeading ? 1.25f : 1.0f);
                            float cmpBoost = 2.5f + 2.5f * rhythmScale + starComposureMod;
                            a.DefensiveAwareness = ClampStat(b.DefensiveAwareness + defBoost);
                            a.StandTackle = ClampStat(b.StandTackle + defBoost);
                            a.Interceptions = ClampStat(b.Interceptions + defBoost);
                            a.SlideTackle = ClampStat(b.SlideTackle + defBoost * 0.85f);
                            a.Composure = ClampStat(b.Composure + cmpBoost);
                            if (MathF.Abs(starOffset) > 0.01f)
                            {
                                a.BallControl = ClampStat(b.BallControl + starAttrDelta * 0.4f - touchErrorMod);
                            }
                            if (p.Role == PlayerRole.ST || p.Role == PlayerRole.CAM)
                            {
                                a.Finishing = ClampStat(b.Finishing + 3.5f * rhythmScale);
                                a.ShotPower = ClampStat(b.ShotPower + 3.0f * rhythmScale);
                            }
                            p.PerMinuteTacticalModSummary = $"Defensive {matchMinute}': DefAware +{defBoost:F1}, Tackle +{defBoost:F1}, Int +{defBoost:F1}";
                        }
                        break;

                    case TacticalStyle.JogoBonito:
                    case TacticalStyle.FluidAttacking:
                        {
                            float flairBoost = 3.0f + 4.0f * rhythmScale + starAttrDelta * 0.6f;
                            float shotBoost = 2.5f + 3.0f * rhythmScale + starAttrDelta * 0.5f;
                            a.Dribbling = ClampStat(b.Dribbling + flairBoost);
                            a.Flair = ClampStat(b.Flair + flairBoost);
                            a.Curve = ClampStat(b.Curve + flairBoost * 0.9f);
                            a.Agility = ClampStat(b.Agility + flairBoost * 0.85f);
                            a.Finishing = ClampStat(b.Finishing + shotBoost);
                            a.LongShots = ClampStat(b.LongShots + shotBoost);
                            a.ShotPower = ClampStat(b.ShotPower + shotBoost * 0.8f);
                            if (MathF.Abs(starOffset) > 0.01f)
                            {
                                a.BallControl = ClampStat(b.BallControl + flairBoost * 0.7f - touchErrorMod);
                                a.Composure = ClampStat(b.Composure + starComposureMod + 2.0f);
                            }
                            p.PerMinuteTacticalModSummary = $"Fluid Attacking {matchMinute}': Drib/Flair +{flairBoost:F1}, Curve/Shoot +{shotBoost:F1}";
                        }
                        break;

                    case TacticalStyle.KickAndRush:
                        {
                            float pwrBoost = (3.0f + 4.0f * rhythmScale + starAttrDelta * 0.4f) * (isTrailing || isLateMatch ? 1.20f : 1.0f);
                            float airBoost = 3.0f + 3.5f * rhythmScale;
                            a.ShotPower = ClampStat(b.ShotPower + pwrBoost);
                            a.LongShots = ClampStat(b.LongShots + pwrBoost * 0.9f);
                            a.LongPassing = ClampStat(b.LongPassing + pwrBoost * 0.9f);
                            a.Crossing = ClampStat(b.Crossing + pwrBoost * 0.9f);
                            a.HeadingAccuracy = ClampStat(b.HeadingAccuracy + airBoost);
                            a.Jumping = ClampStat(b.Jumping + airBoost);
                            a.Strength = ClampStat(b.Strength + airBoost);
                            a.Aggression = ClampStat(b.Aggression + airBoost);
                            if (MathF.Abs(starOffset) > 0.01f)
                            {
                                a.BallControl = ClampStat(b.BallControl + starAttrDelta * 0.4f - touchErrorMod);
                                a.Composure = ClampStat(b.Composure + starComposureMod);
                            }
                            p.PerMinuteTacticalModSummary = $"Kick&Rush {matchMinute}': ShotPwr +{pwrBoost:F1}, Cross/Long +{pwrBoost * 0.9f:F1}, Air +{airBoost:F1}";
                        }
                        break;

                    case TacticalStyle.Gegenpress:
                    case TacticalStyle.HighPress:
                        {
                            float pressBoost = (3.5f + 3.5f * rhythmScale + starAttrDelta * 0.5f) * (0.85f + 0.15f * enduranceRatio);
                            a.WorkRate = ClampStat(b.WorkRate + pressBoost);
                            a.Aggression = ClampStat(b.Aggression + pressBoost);
                            a.Interceptions = ClampStat(b.Interceptions + pressBoost);
                            a.Acceleration = ClampStat(b.Acceleration + pressBoost * 0.8f);
                            a.SprintSpeed = ClampStat(b.SprintSpeed + pressBoost * 0.8f);
                            a.DefensiveAwareness = ClampStat(b.DefensiveAwareness + pressBoost * 0.9f);
                            if (MathF.Abs(starOffset) > 0.01f)
                            {
                                a.BallControl = ClampStat(b.BallControl + starAttrDelta * 0.5f - touchErrorMod);
                                a.Composure = ClampStat(b.Composure + starComposureMod);
                            }
                            p.PerMinuteTacticalModSummary = $"High Press {matchMinute}': WorkRate/Agg +{pressBoost:F1}, Int/Pace +{pressBoost * 0.8f:F1}";
                        }
                        break;

                    case TacticalStyle.WingPlay:
                        {
                            float wingBoost = 3.0f + 3.5f * rhythmScale + starAttrDelta * 0.5f;
                            a.Crossing = ClampStat(b.Crossing + wingBoost);
                            a.Acceleration = ClampStat(b.Acceleration + wingBoost * 0.7f);
                            a.SprintSpeed = ClampStat(b.SprintSpeed + wingBoost * 0.7f);
                            a.HeadingAccuracy = ClampStat(b.HeadingAccuracy + wingBoost * 0.8f);
                            if (MathF.Abs(starOffset) > 0.01f)
                            {
                                a.BallControl = ClampStat(b.BallControl + starAttrDelta * 0.5f - touchErrorMod);
                                a.Composure = ClampStat(b.Composure + starComposureMod);
                            }
                            p.PerMinuteTacticalModSummary = $"Wing Play {matchMinute}': Cross +{wingBoost:F1}, Pace +{wingBoost * 0.7f:F1}, Heading +{wingBoost * 0.8f:F1}";
                        }
                        break;

                    default:
                        if (MathF.Abs(starOffset) > 0.01f)
                        {
                            a.BallControl = ClampStat(b.BallControl + starAttrDelta * 0.5f - touchErrorMod);
                            a.Composure = ClampStat(b.Composure + starComposureMod);
                        }
                        p.PerMinuteTacticalModSummary = $"Balanced {matchMinute}': Active Stamina {p.MatchStamina:F0}%";
                        break;
                }
            }
        }
    }

    public class PlayerList : List<Player>
    {
        internal List<Player>? BoundList { get; set; }

        public new int Count => BoundList?.Count ?? base.Count;

        public new Player this[int index]
        {
            get => BoundList != null ? BoundList[index] : base[index];
            set
            {
                if (BoundList != null) BoundList[index] = value;
                else base[index] = value;
            }
        }

        public new void Clear()
        {
            BoundList = null;
            base.Clear();
        }

        public new void AddRange(IEnumerable<Player> collection)
        {
            if (collection is List<Player> list)
            {
                BoundList = list;
            }
            base.AddRange(collection);
        }

        public new void Add(Player item)
        {
            if (BoundList != null && !BoundList.Contains(item))
            {
                BoundList.Add(item);
            }
            base.Add(item);
        }

        public new bool Remove(Player item)
        {
            BoundList?.Remove(item);
            return base.Remove(item);
        }

        public new bool Contains(Player item) => BoundList?.Contains(item) ?? base.Contains(item);

        public new int IndexOf(Player item) => BoundList?.IndexOf(item) ?? base.IndexOf(item);

        public new IEnumerator<Player> GetEnumerator()
        {
            return BoundList != null ? BoundList.GetEnumerator() : base.GetEnumerator();
        }
    }
}
