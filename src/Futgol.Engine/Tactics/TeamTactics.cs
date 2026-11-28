namespace Futgol.Engine.Tactics
{
    using System;
    using System.Collections.Generic;
    public enum TacticalStyle
    {
        Balanced,
        TikiTaka,
        DirectCounter,
        Catenaccio,
        JogoBonito,
        KickAndRush,
        Gegenpress,
        WingPlay,
        ParkTheBus,
        HighPress,
        FluidAttacking
    }

    public class TeamTactics
    {
        public TacticalStyle Style { get; set; } = TacticalStyle.Balanced;
        public float PressingLine { get; set; } = 0.50f; // 0.0 (low block) to 1.0 (ultra-high line)
        public float TeamWidth { get; set; } = 1.0f;     // 0.8 (narrow) to 1.3 (wide)
        public float Directness { get; set; } = 0.50f;   // 0.0 (short tiki-taka) to 1.0 (direct counter-attack)
        public float RiskTolerance { get; set; } = 0.50f;// 0.0 (safe passes only) to 1.0 (miracle through-balls)
        public float OverlapFrequency { get; set; } = 0.50f; // Likelihood of fullbacks bombing forward

        public string DisplayName => Style switch
        {
            TacticalStyle.TikiTaka => "Tiki-Taka",
            TacticalStyle.DirectCounter => "Direct Counter",
            TacticalStyle.Catenaccio => "Catenaccio",
            TacticalStyle.FluidAttacking => "Fluid Attacking",
            TacticalStyle.JogoBonito => "Fluid Attacking",
            TacticalStyle.KickAndRush => "Long Ball / Kick & Rush",
            TacticalStyle.Gegenpress => "Gegenpressing",
            TacticalStyle.HighPress => "High Press",
            TacticalStyle.WingPlay => "Wing Play",
            TacticalStyle.ParkTheBus => "Park The Bus",
            _ => "Balanced"
        };

        public static TeamTactics CreateBalanced() => new()
        {
            Style = TacticalStyle.Balanced,
            PressingLine = 0.50f,
            TeamWidth = 1.00f,
            Directness = 0.50f,
            RiskTolerance = 0.50f,
            OverlapFrequency = 0.50f
        };

        public static TeamTactics CreateTikiTaka() => new()
        {
            Style = TacticalStyle.TikiTaka,
            PressingLine = 0.78f,
            TeamWidth = 0.88f,
            Directness = 0.16f,
            RiskTolerance = 0.32f,
            OverlapFrequency = 0.75f
        };

        public static TeamTactics CreateDirectCounter() => new()
        {
            Style = TacticalStyle.DirectCounter,
            PressingLine = 0.25f,
            TeamWidth = 1.15f,
            Directness = 0.86f,
            RiskTolerance = 0.82f,
            OverlapFrequency = 0.45f
        };

        public static TeamTactics CreateCatenaccio() => new()
        {
            Style = TacticalStyle.Catenaccio,
            PressingLine = 0.12f,
            TeamWidth = 0.80f,
            Directness = 0.68f,
            RiskTolerance = 0.35f,
            OverlapFrequency = 0.28f
        };

        public static TeamTactics CreateJogoBonito() => CreateFluidAttacking();

        public static TeamTactics CreateKickAndRush() => new()
        {
            Style = TacticalStyle.KickAndRush,
            PressingLine = 0.60f,
            TeamWidth = 1.25f,
            Directness = 0.95f,
            RiskTolerance = 0.78f,
            OverlapFrequency = 0.88f
        };

        public static TeamTactics CreateGegenpress() => new()
        {
            Style = TacticalStyle.Gegenpress,
            PressingLine = 0.90f,
            TeamWidth = 1.05f,
            Directness = 0.60f,
            RiskTolerance = 0.70f,
            OverlapFrequency = 0.85f
        };

        public static TeamTactics CreateHighPress() => new()
        {
            Style = TacticalStyle.HighPress,
            PressingLine = 0.92f,
            TeamWidth = 1.05f,
            Directness = 0.65f,
            RiskTolerance = 0.72f,
            OverlapFrequency = 0.85f
        };

        public static TeamTactics CreateWingPlay() => new()
        {
            Style = TacticalStyle.WingPlay,
            PressingLine = 0.55f,
            TeamWidth = 1.28f,
            Directness = 0.70f,
            RiskTolerance = 0.60f,
            OverlapFrequency = 0.95f
        };

        public static TeamTactics CreateParkTheBus() => new()
        {
            Style = TacticalStyle.ParkTheBus,
            PressingLine = 0.08f,
            TeamWidth = 0.75f,
            Directness = 0.75f,
            RiskTolerance = 0.25f,
            OverlapFrequency = 0.15f
        };

        public static TeamTactics CreateFluidAttacking() => new()
        {
            Style = TacticalStyle.FluidAttacking,
            PressingLine = 0.68f,
            TeamWidth = 1.20f,
            Directness = 0.50f,
            RiskTolerance = 0.88f,
            OverlapFrequency = 0.92f
        };

        public static TeamTactics CreateForStyle(TacticalStyle style) => style switch
        {
            TacticalStyle.TikiTaka => CreateTikiTaka(),
            TacticalStyle.DirectCounter => CreateDirectCounter(),
            TacticalStyle.Catenaccio => CreateCatenaccio(),
            TacticalStyle.FluidAttacking => CreateFluidAttacking(),
            TacticalStyle.JogoBonito => CreateFluidAttacking(),
            TacticalStyle.KickAndRush => CreateKickAndRush(),
            TacticalStyle.Gegenpress => CreateGegenpress(),
            TacticalStyle.HighPress => CreateHighPress(),
            TacticalStyle.WingPlay => CreateWingPlay(),
            TacticalStyle.ParkTheBus => CreateParkTheBus(),
            _ => CreateBalanced()
        };

        public static readonly IReadOnlyList<TacticalStyle> AllStyles = new[]
        {
            TacticalStyle.Balanced,
            TacticalStyle.TikiTaka,
            TacticalStyle.DirectCounter,
            TacticalStyle.Catenaccio,
            TacticalStyle.JogoBonito,
            TacticalStyle.KickAndRush,
            TacticalStyle.Gegenpress,
            TacticalStyle.HighPress,
            TacticalStyle.WingPlay,
            TacticalStyle.ParkTheBus,
            TacticalStyle.FluidAttacking
        };

        /// <summary>
        /// Selects a random tactical setup from all supported tactical playstyles.
        /// </summary>
        public static TeamTactics GetRandomTactics(Random? rng = null)
        {
            rng ??= Random.Shared;
            var style = AllStyles[rng.Next(AllStyles.Count)];
            return CreateForStyle(style);
        }
    }
}
