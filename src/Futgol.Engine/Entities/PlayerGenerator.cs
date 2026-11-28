namespace Futgol.Engine.Entities
{
    using System;
    using Futgol.Engine.Tactics;
    public enum PlayerTier
    {
        Prospect,   // 60 - 72 Overall
        Starter,    // 73 - 82 Overall
        Star,       // 83 - 89 Overall
        Superstar   // 90 - 99 Overall
    }

    public static class PlayerGenerator
    {
        public static PlayerAttributes GenerateAttributes(PlayerRole role, PlayerTier tier = PlayerTier.Starter, Random? rng = null, TacticalStyle style = TacticalStyle.Balanced)
        {
            rng ??= Random.Shared;

            (float minBase, float maxBase) = tier switch
            {
                PlayerTier.Prospect  => (58f, 72f),
                PlayerTier.Starter   => (72f, 83f),
                PlayerTier.Star      => (82f, 90f),
                PlayerTier.Superstar => (89f, 98f),
                _ => (70f, 80f)
            };

            float BaseStat() => minBase + (float)rng.NextDouble() * (maxBase - minBase);
            float Variance(float val, float spread = 12f) => MathF.Max(40f, MathF.Min(99f, val + ((float)rng.NextDouble() * 2f - 1f) * spread));
            static float ClampStat(float val) => MathF.Max(40f, MathF.Min(99f, val));

            var attrs = new PlayerAttributes
            {
                IsGoalkeeper = (role == PlayerRole.GK)
            };

            if (role == PlayerRole.GK)
            {
                float gkBase = BaseStat();
                bool isSweeperKeeper = style switch
                {
                    TacticalStyle.TikiTaka or TacticalStyle.JogoBonito or TacticalStyle.Gegenpress => true,
                    TacticalStyle.Catenaccio or TacticalStyle.ParkTheBus => false,
                    _ => (rng.NextDouble() < 0.50)
                };

                if (isSweeperKeeper)
                {
                    // Sweeper Keeper (Neuer / Alisson archetype): high sweeping, speed, aggressive distribution
                    attrs.GkSweeping = Variance(84f, 8f);
                    attrs.GkAcceleration = Variance(76f, 8f);
                    attrs.GkSprintSpeed = Variance(76f, 8f);
                    attrs.GkKicking = Variance(84f, 8f);
                    attrs.GkDiving = Variance(gkBase, 8f);
                    attrs.GkReflexes = Variance(gkBase, 8f);
                    attrs.GkHandling = Variance(gkBase, 8f);
                    attrs.GkPositioning = Variance(gkBase, 8f);
                    attrs.Reactions = Variance(82f, 6f);
                    attrs.Jumping = Variance(gkBase, 10f);

                    attrs.PlayStyles |= PlayStyle.RushOut | PlayStyle.PingedPass;
                    if (attrs.GkSweeping > 88f) attrs.PlayStylesPlus |= PlayStyle.RushOut;
                }
                else
                {
                    // Traditional Shot Stopper (Buffon / Oblak / Courtois archetype): elite reflexes, diving reach, commanding line
                    attrs.GkSweeping = Variance(46f, 8f);
                    attrs.GkReflexes = Variance(88f, 6f);
                    attrs.GkPositioning = Variance(86f, 6f);
                    attrs.GkDiving = Variance(86f, 6f);
                    attrs.GkHandling = Variance(85f, 6f);
                    attrs.GkAcceleration = Variance(56f, 10f);
                    attrs.GkSprintSpeed = Variance(56f, 10f);
                    attrs.GkKicking = Variance(gkBase, 12f);
                    attrs.Reactions = Variance(86f, 6f);
                    attrs.Jumping = Variance(82f, 8f);

                    attrs.PlayStyles |= PlayStyle.Footwork | PlayStyle.FarReach | PlayStyle.CrossClaimer;
                    if (attrs.GkDiving > 88f) attrs.PlayStylesPlus |= PlayStyle.FarReach;
                }

                if (style == TacticalStyle.Catenaccio)
                {
                    attrs.GkReflexes = ClampStat(attrs.GkReflexes + 6f);
                    attrs.GkPositioning = ClampStat(attrs.GkPositioning + 6f);
                    attrs.GkDiving = ClampStat(attrs.GkDiving + 5f);
                }
                else if (style == TacticalStyle.KickAndRush || style == TacticalStyle.DirectCounter)
                {
                    attrs.GkKicking = ClampStat(attrs.GkKicking + 8f);
                    attrs.LongPassing = ClampStat(attrs.LongPassing + 8f);
                }

                attrs.Composure = Variance(gkBase, 8f);
                attrs.Aggression = Variance(55f, 10f);
                attrs.PressureResistance = Variance(gkBase, 8f);
                attrs.Determination = Variance(gkBase, 8f);
                attrs.BigMatchTemperament = Variance(gkBase, 8f);
            }
            else
            {
                float bPace = BaseStat();
                float bShoot = BaseStat();
                float bPass = BaseStat();
                float bDrib = BaseStat();
                float bDef = BaseStat();
                float bPhys = BaseStat();

                switch (role)
                {
                    case PlayerRole.ST:
                        bShoot += 8f; bPace += 4f; bDef -= 18f;
                        break;
                    case PlayerRole.RW or PlayerRole.LW or PlayerRole.RM or PlayerRole.LM:
                        bPace += 10f; bDrib += 8f; bShoot += 2f; bDef -= 15f;
                        break;
                    case PlayerRole.CAM:
                        bPass += 10f; bDrib += 8f; bShoot += 4f; bDef -= 10f;
                        break;
                    case PlayerRole.CM:
                        bPass += 6f; bPhys += 6f; bDrib += 4f;
                        break;
                    case PlayerRole.DM:
                        bDef += 10f; bPhys += 8f; bPass += 4f; bShoot -= 10f;
                        break;
                    case PlayerRole.RB or PlayerRole.LB:
                        bPace += 8f; bDef += 6f; bPhys += 4f; bShoot -= 12f;
                        break;
                    case PlayerRole.CB:
                        bDef += 12f; bPhys += 10f; bPace -= 4f; bShoot -= 20f;
                        break;
                }

                // Pace Pillar
                attrs.Acceleration = Variance(bPace, 7f);
                attrs.SprintSpeed = Variance(bPace, 7f);

                // Shooting Pillar
                attrs.AttackingPositioning = Variance(bShoot, 8f);
                attrs.Finishing = Variance(bShoot, 8f);
                attrs.ShotPower = Variance(bShoot, 8f);
                attrs.LongShots = Variance(bShoot, 10f);
                attrs.Volleys = Variance(bShoot, 12f);
                attrs.Penalties = Variance(bShoot, 10f);

                // Passing Pillar
                attrs.Vision = Variance(bPass, 8f);
                attrs.Crossing = Variance(bPass, 10f);
                attrs.ShortPassing = Variance(bPass, 6f);
                attrs.LongPassing = Variance(bPass, 8f);
                attrs.Curve = Variance(bPass, 10f);
                attrs.FreeKickAccuracy = Variance(bPass, 12f);

                // Dribbling Pillar
                attrs.Agility = Variance(bDrib, 8f);
                attrs.Balance = Variance(bDrib, 8f);
                attrs.Reactions = Variance(bDrib, 6f);
                attrs.BallControl = Variance(bDrib, 6f);
                attrs.Dribbling = Variance(bDrib, 7f);
                attrs.Composure = Variance(bDrib, 8f);

                // Defending Pillar
                attrs.DefensiveAwareness = Variance(bDef, 7f);
                attrs.StandTackle = Variance(bDef, 7f);
                attrs.SlideTackle = Variance(bDef, 9f);
                attrs.Interceptions = Variance(bDef, 8f);
                attrs.HeadingAccuracy = Variance(bDef, 9f);

                // Physical Pillar
                attrs.Strength = Variance(bPhys, 8f);
                attrs.Stamina = Variance(bPhys, 6f);
                attrs.Jumping = Variance(bPhys, 8f);
                attrs.Aggression = Variance(bPhys, 10f);
                attrs.Flair = Variance(bDrib, 12f);

                // Mentality Pillar
                attrs.PressureResistance = Variance(BaseStat(), 8f);
                attrs.Determination = Variance(BaseStat(), 8f);
                attrs.BigMatchTemperament = Variance(BaseStat(), 8f);

                // Apply Tactical Identity Attribute Profile (Tiki-Taka, Counter, Catenaccio, Fluid Attacking, Kick & Rush)
                ApplyTacticalAttributeProfile(attrs, role, style);

                // Dynamically Assign PlayStyles based on emergent strengths
                if (attrs.Curve > 84f && attrs.Finishing > 80f) attrs.PlayStyles |= PlayStyle.FinesseShot;
                if (attrs.ShotPower > 86f) attrs.PlayStyles |= PlayStyle.PowerShot;
                if (attrs.Vision > 85f && attrs.ShortPassing > 85f) attrs.PlayStyles |= PlayStyle.IncisivePass;
                if (attrs.Crossing > 84f) attrs.PlayStyles |= PlayStyle.WhippedCross;
                if (attrs.Dribbling > 85f && attrs.Agility > 85f) attrs.PlayStyles |= PlayStyle.Technical;
                if (attrs.StandTackle > 85f) attrs.PlayStyles |= PlayStyle.Anticipate;
                if (attrs.Interceptions > 85f) attrs.PlayStyles |= PlayStyle.Interception;
                if (attrs.Strength > 86f) attrs.PlayStyles |= PlayStyle.Bruiser;
                if (attrs.Acceleration > 88f) attrs.PlayStyles |= PlayStyle.QuickStep;
                if (attrs.SprintSpeed > 88f) attrs.PlayStyles |= PlayStyle.Rapid;
                if (attrs.Stamina > 88f) attrs.PlayStyles |= PlayStyle.Relentless;

                // Gold PlayStyle+ for elite stats (> 89)
                if (attrs.Finishing > 90f) attrs.PlayStylesPlus |= PlayStyle.FinesseShot;
                else if (attrs.Vision > 90f) attrs.PlayStylesPlus |= PlayStyle.IncisivePass;
                else if (attrs.StandTackle > 90f) attrs.PlayStylesPlus |= PlayStyle.Anticipate;
                else if (attrs.Acceleration > 92f) attrs.PlayStylesPlus |= PlayStyle.QuickStep;
                else if (attrs.Strength > 90f) attrs.PlayStylesPlus |= PlayStyle.Bruiser;
            }

            // Psychological & Personality attributes (FM-Style) - Deterministic polynomial hash
            int psychSeed = 17;
            psychSeed = unchecked(psychSeed * 31 + (int)role);
            psychSeed = unchecked(psychSeed * 31 + (int)tier);
            psychSeed = unchecked(psychSeed * 31 + (int)style);
            psychSeed = unchecked(psychSeed * 31 + ((int)(attrs.Finishing * 100) ^ (int)(attrs.StandTackle * 100)));
            psychSeed = unchecked(psychSeed * 31 + ((int)(attrs.Vision * 100) ^ (int)(attrs.Acceleration * 100)));
            var psychRng = new Random(psychSeed);
            AssignPsychologicalAttributes(attrs, role, tier, style, psychRng);

            // Biometric Stature & Height (Run-009)
            float minH, maxH;
            switch (role)
            {
                case PlayerRole.GK:
                    minH = 187.0f;
                    maxH = 201.0f;
                    break;
                case PlayerRole.CB:
                    minH = 184.0f;
                    maxH = 198.0f;
                    break;
                case PlayerRole.ST:
                    if (rng.NextDouble() < 0.5)
                    {
                        minH = 188.0f;
                        maxH = 196.0f;
                    }
                    else
                    {
                        minH = 174.0f;
                        maxH = 182.0f;
                    }
                    break;
                case PlayerRole.CM:
                case PlayerRole.DM:
                case PlayerRole.CAM:
                    minH = 172.0f;
                    maxH = 188.0f;
                    break;
                case PlayerRole.LB:
                case PlayerRole.RB:
                case PlayerRole.LW:
                case PlayerRole.RW:
                case PlayerRole.LM:
                case PlayerRole.RM:
                default:
                    minH = 168.0f;
                    maxH = 184.0f;
                    break;
            }
            attrs.HeightCm = MathF.Round(minH + (float)rng.NextDouble() * (maxH - minH), 1);

            return attrs;
        }

        public static void ApplyTacticalAttributeProfile(PlayerAttributes attrs, PlayerRole role, TacticalStyle style)
        {
            if (role == PlayerRole.GK) return;
            static float Clamp(float v) => MathF.Max(40f, MathF.Min(99f, v));

            switch (style)
            {
                case TacticalStyle.TikiTaka:
                    // Tiki-Taka: Elite Short Passing, Vision, Ball Control, Composure, Agility
                    attrs.ShortPassing = Clamp(attrs.ShortPassing + 11f);
                    attrs.Vision = Clamp(attrs.Vision + 11f);
                    attrs.BallControl = Clamp(attrs.BallControl + 10f);
                    attrs.Composure = Clamp(attrs.Composure + 9f);
                    attrs.Agility = Clamp(attrs.Agility + 7f);
                    attrs.Reactions = Clamp(attrs.Reactions + 6f);
                    attrs.PlayStyles |= PlayStyle.TikiTaka | PlayStyle.FirstTouch;
                    if (role == PlayerRole.CM || role == PlayerRole.CAM || role == PlayerRole.DM)
                    {
                        attrs.PlayStyles |= PlayStyle.IncisivePass | PlayStyle.PressProven;
                        attrs.PlayStylesPlus |= PlayStyle.TikiTaka;
                    }
                    break;

                case TacticalStyle.DirectCounter:
                    // Direct Counter Attack: Explosive Pace, Sprint Speed, Positioning, Clinical Finishing, Long Passing
                    attrs.Acceleration = Clamp(attrs.Acceleration + 11f);
                    attrs.SprintSpeed = Clamp(attrs.SprintSpeed + 11f);
                    attrs.AttackingPositioning = Clamp(attrs.AttackingPositioning + 9f);
                    attrs.Finishing = Clamp(attrs.Finishing + 8f);
                    attrs.ShotPower = Clamp(attrs.ShotPower + 7f);
                    attrs.LongPassing = Clamp(attrs.LongPassing + 8f);
                    attrs.PlayStyles |= PlayStyle.Rapid | PlayStyle.QuickStep;
                    if (role == PlayerRole.ST || role == PlayerRole.RW || role == PlayerRole.LW)
                    {
                        attrs.PlayStylesPlus |= PlayStyle.Rapid;
                    }
                    else if (role == PlayerRole.CAM || role == PlayerRole.DM || role == PlayerRole.CM)
                    {
                        attrs.PlayStyles |= PlayStyle.IncisivePass | PlayStyle.LongBall;
                    }
                    break;

                case TacticalStyle.Catenaccio:
                    // Catenaccio: Fortress Defending, Tactical Awareness, Interceptions, Tackling, Composure, Clinical Counter Striker
                    attrs.DefensiveAwareness = Clamp(attrs.DefensiveAwareness + 13f);
                    attrs.StandTackle = Clamp(attrs.StandTackle + 12f);
                    attrs.Interceptions = Clamp(attrs.Interceptions + 12f);
                    attrs.SlideTackle = Clamp(attrs.SlideTackle + 10f);
                    attrs.Strength = Clamp(attrs.Strength + 8f);
                    attrs.Composure = Clamp(attrs.Composure + 8f);
                    attrs.HeadingAccuracy = Clamp(attrs.HeadingAccuracy + 7f);
                    if (role == PlayerRole.CB || role == PlayerRole.DM || role == PlayerRole.RB || role == PlayerRole.LB)
                    {
                        attrs.PlayStyles |= PlayStyle.Anticipate | PlayStyle.Interception | PlayStyle.Block | PlayStyle.Bruiser;
                        attrs.PlayStylesPlus |= PlayStyle.Anticipate;
                    }
                    else if (role == PlayerRole.ST || role == PlayerRole.CAM)
                    {
                        attrs.Finishing = Clamp(attrs.Finishing + 9f);
                        attrs.ShotPower = Clamp(attrs.ShotPower + 7f);
                        attrs.LongPassing = Clamp(attrs.LongPassing + 8f);
                    }
                    break;

                case TacticalStyle.FluidAttacking or TacticalStyle.JogoBonito:
                    // Free-Flow Fluid Attacking: Elite Dribbling, Flair, Curve, Agility, Technical 1v1, Finesse & Long Shots
                    attrs.Dribbling = Clamp(attrs.Dribbling + 12f);
                    attrs.Flair = Clamp(attrs.Flair + 14f);
                    attrs.Agility = Clamp(attrs.Agility + 11f);
                    attrs.Balance = Clamp(attrs.Balance + 9f);
                    attrs.Curve = Clamp(attrs.Curve + 11f);
                    attrs.BallControl = Clamp(attrs.BallControl + 10f);
                    attrs.Finishing = Clamp(attrs.Finishing + 8f);
                    attrs.LongShots = Clamp(attrs.LongShots + 9f);
                    attrs.ShotPower = Clamp(attrs.ShotPower + 7f);
                    attrs.PlayStyles |= PlayStyle.Trickster | PlayStyle.Technical | PlayStyle.FinesseShot | PlayStyle.Trivela;
                    if (role == PlayerRole.LW || role == PlayerRole.RW || role == PlayerRole.CAM || role == PlayerRole.ST)
                    {
                        attrs.PlayStylesPlus |= PlayStyle.Trickster | PlayStyle.FinesseShot;
                    }
                    break;

                case TacticalStyle.KickAndRush:
                    // English Kick & Rush: Elite Shot Power, Long Passing, Whipped Crosses, Aerial Heading, Physical Strength, Stamina
                    attrs.ShotPower = Clamp(attrs.ShotPower + 11f);
                    attrs.LongShots = Clamp(attrs.LongShots + 10f);
                    attrs.LongPassing = Clamp(attrs.LongPassing + 11f);
                    attrs.Crossing = Clamp(attrs.Crossing + 11f);
                    attrs.HeadingAccuracy = Clamp(attrs.HeadingAccuracy + 12f);
                    attrs.Jumping = Clamp(attrs.Jumping + 11f);
                    attrs.Strength = Clamp(attrs.Strength + 11f);
                    attrs.Stamina = Clamp(attrs.Stamina + 10f);
                    attrs.Aggression = Clamp(attrs.Aggression + 10f);
                    attrs.SprintSpeed = Clamp(attrs.SprintSpeed + 7f);
                    attrs.PlayStyles |= PlayStyle.PowerShot | PlayStyle.WhippedCross | PlayStyle.Aerial | PlayStyle.Bruiser | PlayStyle.Relentless | PlayStyle.LongBall;
                    if (role == PlayerRole.ST || role == PlayerRole.CB)
                    {
                        attrs.PlayStylesPlus |= PlayStyle.Aerial | PlayStyle.PowerShot;
                    }
                    else if (role == PlayerRole.RM || role == PlayerRole.LM || role == PlayerRole.RW || role == PlayerRole.LW)
                    {
                        attrs.PlayStylesPlus |= PlayStyle.WhippedCross;
                    }
                    break;
            }
        }
        
        /// <summary>
        /// Assigns realistic Football Manager-style psychological attributes across squad positions, roles, tiers, and styles.
        /// </summary>
        public static void AssignPsychologicalAttributes(PlayerAttributes attrs, PlayerRole role, PlayerTier tier = PlayerTier.Starter, TacticalStyle style = TacticalStyle.Balanced, Random? rng = null)
        {
            var r = rng ?? new Random();
            float Variance(float val, float spread = 7f) => MathF.Max(10f, MathF.Min(99f, val + ((float)r.NextDouble() * 2f - 1f) * spread));

            float baseEgo;
            float baseHumbleness;
            float baseSolo;
            float baseBravery;
            float baseLeadership;
            float baseAnticipation;
            float baseConsistency;

            switch (role)
            {
                case PlayerRole.GK:
                    baseEgo = (attrs.GkArchetype == GoalkeeperArchetype.SweeperKeeper) ? 62f : 42f;
                    baseHumbleness = 68f;
                    baseSolo = (attrs.GkArchetype == GoalkeeperArchetype.SweeperKeeper) ? 38f : 15f;
                    baseBravery = 85f;
                    baseLeadership = 76f;
                    baseAnticipation = 78f;
                    baseConsistency = 80f;
                    break;

                case PlayerRole.ST:
                    baseEgo = 78f;
                    baseHumbleness = 40f;
                    baseSolo = 72f;
                    baseBravery = 75f;
                    baseLeadership = 58f;
                    baseAnticipation = 80f;
                    baseConsistency = 76f;
                    break;

                case PlayerRole.RW or PlayerRole.LW or PlayerRole.RM or PlayerRole.LM:
                    baseEgo = 74f;
                    baseHumbleness = 44f;
                    baseSolo = 76f;
                    baseBravery = 68f;
                    baseLeadership = 52f;
                    baseAnticipation = 74f;
                    baseConsistency = 72f;
                    break;

                case PlayerRole.CAM:
                    baseEgo = 70f;
                    baseHumbleness = 58f;
                    baseSolo = 64f;
                    baseBravery = 66f;
                    baseLeadership = 68f;
                    baseAnticipation = 84f;
                    baseConsistency = 78f;
                    break;

                case PlayerRole.CM:
                    baseEgo = 54f;
                    baseHumbleness = 72f;
                    baseSolo = 42f;
                    baseBravery = 76f;
                    baseLeadership = 74f;
                    baseAnticipation = 80f;
                    baseConsistency = 80f;
                    break;

                case PlayerRole.DM:
                    baseEgo = 44f;
                    baseHumbleness = 78f;
                    baseSolo = 30f;
                    baseBravery = 84f;
                    baseLeadership = 78f;
                    baseAnticipation = 82f;
                    baseConsistency = 82f;
                    break;

                case PlayerRole.RB or PlayerRole.LB:
                    baseEgo = 50f;
                    baseHumbleness = 68f;
                    baseSolo = 46f;
                    baseBravery = 78f;
                    baseLeadership = 64f;
                    baseAnticipation = 75f;
                    baseConsistency = 76f;
                    break;

                case PlayerRole.CB:
                    baseEgo = 38f;
                    baseHumbleness = 80f;
                    baseSolo = 24f;
                    baseBravery = 88f;
                    baseLeadership = 78f;
                    baseAnticipation = 80f;
                    baseConsistency = 82f;
                    break;

                default:
                    baseEgo = 50f;
                    baseHumbleness = 50f;
                    baseSolo = 50f;
                    baseBravery = 70f;
                    baseLeadership = 65f;
                    baseAnticipation = 72f;
                    baseConsistency = 75f;
                    break;
            }

            // Tier scaling
            switch (tier)
            {
                case PlayerTier.Superstar:
                    baseConsistency += 8f;
                    baseAnticipation += 6f;
                    baseLeadership += 6f;
                    baseBravery += 4f;
                    if (role == PlayerRole.ST || role == PlayerRole.CAM || role == PlayerRole.RW || role == PlayerRole.LW)
                    {
                        baseEgo += 8f;
                        baseSolo += 6f;
                    }
                    break;

                case PlayerTier.Star:
                    baseConsistency += 4f;
                    baseAnticipation += 3f;
                    baseLeadership += 3f;
                    baseBravery += 2f;
                    break;

                case PlayerTier.Prospect:
                    baseConsistency -= 8f;
                    baseAnticipation -= 6f;
                    baseLeadership -= 10f;
                    baseHumbleness += 4f;
                    break;
            }

            // Tactical Style scaling
            switch (style)
            {
                case TacticalStyle.TikiTaka:
                    baseHumbleness += 10f;
                    baseSolo -= 12f;
                    baseAnticipation += 6f;
                    break;

                case TacticalStyle.JogoBonito:
                    baseEgo += 10f;
                    baseSolo += 14f;
                    baseHumbleness -= 6f;
                    break;

                case TacticalStyle.Catenaccio:
                    baseBravery += 8f;
                    baseConsistency += 6f;
                    baseLeadership += 5f;
                    baseSolo -= 8f;
                    break;

                case TacticalStyle.KickAndRush:
                    baseBravery += 10f;
                    baseLeadership += 6f;
                    break;

                case TacticalStyle.DirectCounter:
                    baseAnticipation += 6f;
                    baseSolo += 4f;
                    break;
            }

            attrs.Ego = MathF.Round(Variance(baseEgo, 6f), 1);
            attrs.Humbleness = MathF.Round(Variance(baseHumbleness, 6f), 1);
            attrs.SoloPlayTendency = MathF.Round(Variance(baseSolo, 7f), 1);
            attrs.Bravery = MathF.Round(Variance(baseBravery, 5f), 1);
            attrs.Leadership = MathF.Round(Variance(baseLeadership, 6f), 1);
            attrs.Anticipation = MathF.Round(Variance(baseAnticipation, 5f), 1);
            attrs.Consistency = MathF.Round(Variance(baseConsistency, 5f), 1);
        }
    }
}
