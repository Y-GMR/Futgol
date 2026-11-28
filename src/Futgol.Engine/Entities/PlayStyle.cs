namespace Futgol.Engine.Entities
{
    using System;
    [Flags]
    public enum PlayStyle
    {
        None            = 0,
        
        // PASSING
        IncisivePass    = 1 << 0,  // Penetrating through balls have high velocity and curve around markers
        WhippedCross    = 1 << 1,  // Crosses are delivered with extreme pace, dip, and curve into the box
        TikiTaka        = 1 << 2,  // Ultra-fast first-touch passing with minimal delay
        LongBall        = 1 << 3,  // Long lofted passes delivered with pinpoint accuracy
        PingedPass      = 1 << 4,  // Driven ground passes that travel at high speed without bobbling
        
        // SHOOTING
        FinesseShot     = 1 << 5,  // Curled finesse shots with maximum Magnus aerodynamic bend
        PowerShot       = 1 << 6,  // Unleashes extreme shot power from outside the box
        ChipShot        = 1 << 7,  // Quick, delicate lobs over rushing goalkeepers
        Trivela         = 1 << 8,  // Outside-of-the-boot curved shots and passes
        DeadBall        = 1 << 9,  // Exceptional set-piece accuracy and dipping trajectory
        
        // BALL CONTROL
        FirstTouch      = 1 << 10, // Zero control error when receiving high-speed or bouncing balls
        Technical       = 1 << 11, // Controlled close-control sprint with rapid micro-touches
        PressProven     = 1 << 12, // Exceptional physical shielding and balance under heavy contact
        Flair           = 1 << 13, // High-flair miraculous backheels, no-look passes, and volleys
        Trickster       = 1 << 14, // Agile step-overs and deceptive directional cuts
        
        // DEFENDING
        Anticipate      = 1 << 15, // Exceptional standing tackle success rate and ball retention
        Interception    = 1 << 16, // Extended reach and heightened anticipation for cutting passing lanes
        Bruiser         = 1 << 17, // Uses physical strength to shoulder-barge opponents off the ball
        Block           = 1 << 18, // Heightened reach to block shots and crosses
        Jockey          = 1 << 19, // Faster lateral jockey speed when containing attackers
        
        // PHYSICAL & ATHLETICISM
        QuickStep       = 1 << 20, // Explosive initial burst of acceleration in the first 0.5s
        Rapid           = 1 << 21, // Higher top speed when dribbling with the ball
        Relentless      = 1 << 22, // Greatly reduced stamina drain and rapid recovery between sprints
        Aerial          = 1 << 23, // Increased jumping leap height and aerial duel header power
        Acrobatic       = 1 << 24, // Ability to perform acrobatic diving headers and volleys
        
        // GOALKEEPING
        RushOut         = 1 << 25, // Extremely aggressive, rapid rushing to smother 1-on-1 breakaways
        FarReach        = 1 << 26, // Extended diving reach for top-corner fingertip saves
        CrossClaimer    = 1 << 27, // Domination of the 6-yard box when claiming aerial crosses
        Footwork        = 1 << 28  // Quick foot adjustments for low reflex saves
    }

    public enum AcceleRateType
    {
        Controlled, // Balanced acceleration curve
        Explosive,  // Rapid initial burst (Agility >= 80, Acceleration >= 80, Agility - Strength >= 14)
        Lengthy     // Slower initial step, but unstoppable high top speed (Strength >= 80, Pace >= 75, Strength - Agility >= 14)
    }
}
