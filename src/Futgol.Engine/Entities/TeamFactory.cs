namespace Futgol.Engine.Entities
{
    using System;
    using System.Collections.Generic;
    using Futgol.Engine.Entities;
    using Futgol.Engine.Identity;
    using Futgol.Engine.Tactics;
    public static class TeamFactory
    {
        // Engine Default Team Constants (Blue FC vs Red FC)
        public const string DefaultHomeName = "Blue FC";
        public const string DefaultHomeShortName = "BLU";
        public const uint DefaultHomePrimaryColorRgba = 0x1E88E5FF;   // Material Blue 600
        public const uint DefaultHomeSecondaryColorRgba = 0xFFFFFFFF; // Pure White

        public const string DefaultAwayName = "Red FC";
        public const string DefaultAwayShortName = "RED";
        public const uint DefaultAwayPrimaryColorRgba = 0xE53935FF;   // Material Red 600
        public const uint DefaultAwaySecondaryColorRgba = 0xFFFFFFFF; // Pure White

        // 5-Club Tactical Tournament Preset Constants
        public const string PresetTikiTakaName = "Tiki-Taka FC";
        public const string PresetTikiTakaShort = "TIK";
        public const uint PresetTikiTakaPrimaryRgba = 0xD32F2FFF;
        public const uint PresetTikiTakaSecondaryRgba = 0xFFD54FFF;

        public const string PresetCounterName = "Counter Blitz FC";
        public const string PresetCounterShort = "CTR";
        public const uint PresetCounterPrimaryRgba = 0x1976D2FF;
        public const uint PresetCounterSecondaryRgba = 0xFFFFFFFF;

        public const string PresetCatenaccioName = "Catenaccio FC";
        public const string PresetCatenaccioShort = "CAT";
        public const uint PresetCatenaccioPrimaryRgba = 0x003399FF;
        public const uint PresetCatenaccioSecondaryRgba = 0x000000FF;

        public const string PresetFluidAttackingName = "Fluid Attacking FC";
        public const string PresetFluidAttackingShort = "FLU";
        public const uint PresetFluidAttackingPrimaryRgba = 0xFFD700FF;
        public const uint PresetFluidAttackingSecondaryRgba = 0x009933FF;

        public const string PresetKickAndRushName = "Albion Rovers FC";
        public const string PresetKickAndRushShort = "ALB";
        public const uint PresetKickAndRushPrimaryRgba = 0xFFFFFFFF;
        public const uint PresetKickAndRushSecondaryRgba = 0x800000FF;

        public static Team CreateTeam(
            int teamId,
            string? name = null,
            string? shortName = null,
            uint primaryColor = 0,
            uint secondaryColor = 0,
            int attackDir = 1,
            Formation? formation = null,
            TeamTactics? tactics = null,
            PlayerTier tier = PlayerTier.Starter,
            int? seed = null,
            EuropeanRegion? region = null)
        {
            name = string.IsNullOrWhiteSpace(name) ? (teamId == 0 ? DefaultHomeName : DefaultAwayName) : name;
            shortName = string.IsNullOrWhiteSpace(shortName) ? (teamId == 0 ? DefaultHomeShortName : DefaultAwayShortName) : shortName;
            if (primaryColor == 0) primaryColor = (teamId == 0 ? DefaultHomePrimaryColorRgba : DefaultAwayPrimaryColorRgba);
            if (secondaryColor == 0) secondaryColor = (teamId == 0 ? DefaultHomeSecondaryColorRgba : DefaultAwaySecondaryColorRgba);
            formation ??= FormationRegistry.Create433();
            if (attackDir == 0) attackDir = (teamId == 0 ? 1 : -1);

            var team = new Team(teamId, name, shortName, primaryColor, secondaryColor, attackDir, formation, tactics);
            var rng = seed.HasValue ? new Random(seed.Value) : new Random();
            TacticalStyle style = team.Tactics.Style;
            EuropeanRegion effectiveRegion = region ?? NamePoolRegistry.DetectRegion(name, shortName);

            var roles = new List<PlayerRole>();
            for (int i = 0; i < 11; i++)
            {
                PlayerRole role = (formation != null && i < formation.Positions.Count) ? formation.Positions[i].Role : PlayerRole.CM;
                roles.Add(role);
            }

            int[] allocatedNumbers = ShirtNumberAllocator.AllocateNumbers(roles, rng);
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < 11; i++)
            {
                PlayerRole role = roles[i];
                int num = allocatedNumbers[i];
                string pName = NamePoolRegistry.GeneratePlayerName(effectiveRegion, role, rng, usedNames);
                usedNames.Add(pName);

                var attrs = PlayerGenerator.GenerateAttributes(role, tier, rng, style);
                team.AddPlayer(new Player(i + 1, num, pName, role, teamId, attrs));
            }

            return team;
        }

        public static Team CreateSuperstarTeam(
            int teamId,
            string? name = null,
            string? shortName = null,
            uint primaryColor = 0,
            uint secondaryColor = 0,
            int attackDir = 1,
            Formation? formation = null,
            TeamTactics? tactics = null,
            EuropeanRegion? region = null,
            int? seed = null)
        {
            return CreateTeam(teamId, name, shortName, primaryColor, secondaryColor, attackDir, formation, tactics, PlayerTier.Superstar, seed, region);
        }

        public static Team CreateTacticalPresetTeam(int teamId, TacticalStyle style, int attackDir, int? seed = null, PlayerTier tier = PlayerTier.Star, EuropeanRegion? region = null)
        {
            return style switch
            {
                TacticalStyle.TikiTaka => CreateTeam(
                    teamId, PresetTikiTakaName, PresetTikiTakaShort,
                    PresetTikiTakaPrimaryRgba, PresetTikiTakaSecondaryRgba, attackDir,
                    FormationRegistry.Create433(), TeamTactics.CreateTikiTaka(), tier, seed, region ?? EuropeanRegion.Spain),

                TacticalStyle.DirectCounter => CreateTeam(
                    teamId, PresetCounterName, PresetCounterShort,
                    PresetCounterPrimaryRgba, PresetCounterSecondaryRgba, attackDir,
                    FormationRegistry.Create4231(), TeamTactics.CreateDirectCounter(), tier, seed, region ?? EuropeanRegion.Germany),

                TacticalStyle.Catenaccio => CreateTeam(
                    teamId, PresetCatenaccioName, PresetCatenaccioShort,
                    PresetCatenaccioPrimaryRgba, PresetCatenaccioSecondaryRgba, attackDir,
                    FormationRegistry.Create532Catenaccio(), TeamTactics.CreateCatenaccio(), tier, seed, region ?? EuropeanRegion.Italy),

                TacticalStyle.FluidAttacking or TacticalStyle.JogoBonito => CreateTeam(
                    teamId, PresetFluidAttackingName, PresetFluidAttackingShort,
                    PresetFluidAttackingPrimaryRgba, PresetFluidAttackingSecondaryRgba, attackDir,
                    FormationRegistry.Create433FluidAttacking(),
                    style == TacticalStyle.JogoBonito ? new TeamTactics { Style = TacticalStyle.JogoBonito, PressingLine = 0.68f, TeamWidth = 1.20f, Directness = 0.50f, RiskTolerance = 0.88f, OverlapFrequency = 0.92f } : TeamTactics.CreateFluidAttacking(),
                    tier, seed, region ?? EuropeanRegion.Spain),

                TacticalStyle.KickAndRush => CreateTeam(
                    teamId, PresetKickAndRushName, PresetKickAndRushShort,
                    PresetKickAndRushPrimaryRgba, PresetKickAndRushSecondaryRgba, attackDir,
                    FormationRegistry.Create442(), TeamTactics.CreateKickAndRush(), tier, seed, region ?? EuropeanRegion.UnitedKingdom),

                _ => CreateTeam(
                    teamId, teamId == 0 ? DefaultHomeName : DefaultAwayName, teamId == 0 ? DefaultHomeShortName : DefaultAwayShortName,
                    teamId == 0 ? DefaultHomePrimaryColorRgba : DefaultAwayPrimaryColorRgba,
                    teamId == 0 ? DefaultHomeSecondaryColorRgba : DefaultAwaySecondaryColorRgba, attackDir,
                    FormationRegistry.Create433(), null, tier, seed, region)
            };
        }

        public static Team CreateEqualStandingTeam(
            int teamId,
            string? name = null,
            string? shortName = null,
            int attackDir = 1)
        {
            name = string.IsNullOrWhiteSpace(name) ? (teamId == 0 ? "Equal FC Home" : "Equal FC Away") : name;
            shortName = string.IsNullOrWhiteSpace(shortName) ? (teamId == 0 ? "EQH" : "EQA") : shortName;
            if (attackDir == 0) attackDir = (teamId == 0 ? 1 : -1);

            var formation = FormationRegistry.Create433();
            var tactics = TeamTactics.CreateBalanced();

            var team = new Team(
                teamId,
                name,
                shortName,
                teamId == 0 ? DefaultHomePrimaryColorRgba : DefaultAwayPrimaryColorRgba,
                0xFFFFFFFF,
                attackDir,
                formation,
                tactics);

            for (int i = 0; i < 11; i++)
            {
                var role = formation.Positions[i].Role;
                var attrs = new PlayerAttributes
                {
                    Acceleration = 75f,
                    SprintSpeed = 75f,
                    Finishing = 75f,
                    ShotPower = 75f,
                    AttackingPositioning = 75f,
                    LongShots = 75f,
                    Volleys = 75f,
                    Penalties = 75f,
                    ShortPassing = 75f,
                    LongPassing = 75f,
                    Vision = 75f,
                    Crossing = 75f,
                    Curve = 75f,
                    FreeKickAccuracy = 75f,
                    Agility = 75f,
                    Balance = 75f,
                    BallControl = 75f,
                    Dribbling = 75f,
                    Reactions = 75f,
                    Composure = 75f,
                    DefensiveAwareness = 75f,
                    StandTackle = 75f,
                    SlideTackle = 75f,
                    Interceptions = 75f,
                    HeadingAccuracy = 75f,
                    Strength = 75f,
                    Stamina = 80f,
                    Jumping = 75f,
                    Aggression = 75f,
                    PressureResistance = 75f,
                    Determination = 75f,
                    BigMatchTemperament = 75f,
                    GkDiving = 75f,
                    GkHandling = 75f,
                    GkKicking = 75f,
                    GkReflexes = 75f,
                    GkPositioning = 75f,
                    GkAcceleration = 75f,
                    GkSprintSpeed = 75f,
                    GkSweeping = 75f,
                    IsGoalkeeper = (role == PlayerRole.GK)
                };

                float height = (role == PlayerRole.GK) ? 188.0f : 180.0f;
                float mass = (role == PlayerRole.GK) ? 82.0f : 75.0f;

                var player = new Player(i + 1, i + 1, $"{name} #{i + 1}", role, teamId, attrs)
                {
                    HeightCm = height,
                    Mass = mass
                };
                team.AddPlayer(player);
            }

            return team;
        }
    }
}
