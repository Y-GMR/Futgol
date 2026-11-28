namespace Futgol.Engine.AI
{
    using Futgol.Engine.Entities;
    using Futgol.Engine.Math;
    public enum ActionType
    {
        Pass,
        ThroughBall,
        Cross,
        Header,
        Dribble,
        Shoot,
        Clear,
        Hold
    }

    public class DecisionResult
    {
        public ActionType Action { get; set; }
        public float Score { get; set; }
        public Vector2D TargetPosition { get; set; }
        public Player? TargetPlayer { get; set; }
        public float Power { get; set; }
        public float Height { get; set; }
        public float Spin { get; set; } = 0f;
        public bool IsMiracle { get; set; } = false;
        public CrossTypology CrossType { get; set; } = CrossTypology.None;
        public float ExpectedGoals { get; set; } = 0f;
        public string Reasoning { get; set; } = string.Empty;
    }
}
