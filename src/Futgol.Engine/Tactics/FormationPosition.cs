namespace Futgol.Engine.Tactics
{
    using Futgol.Engine.Entities;
    public class FormationPosition
    {
        public int SlotIndex { get; set; }
        public PlayerRole Role { get; set; }
        public float NormalizedX { get; set; } // -1.0 (own goal) to 1.0 (opp goal)
        public float NormalizedY { get; set; } // -1.0 (top touchline) to 1.0 (bottom touchline)

        public FormationPosition(int slotIndex, PlayerRole role, float normX, float normY)
        {
            SlotIndex = slotIndex;
            Role = role;
            NormalizedX = normX;
            NormalizedY = normY;
        }
    }
}
