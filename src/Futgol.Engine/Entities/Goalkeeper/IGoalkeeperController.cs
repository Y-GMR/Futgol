namespace Futgol.Engine.Entities.Goalkeeper
{
    using System;
    using Futgol.Engine.AI;
    using Futgol.Engine.Math;
    public interface IGoalkeeperController
    {
        Vector2D DecidePosition(Player gk, Team team, Team oppTeam, Ball ball, Random rng, PlayerMind mind);
        Vector2D CalculateSteeringForce(Player gk, Team team, Team oppTeam, Ball ball, PlayerMind mind, bool isShotInFlight);
    }
}
