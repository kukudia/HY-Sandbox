using RVO;

// Calls upstream ORCA directly so the game can supply altitude-filtered neighbors
// without dispatching or waiting on worker threads for every small fleet.
namespace Sandbox.Rvo2
{
    internal sealed class HullOrcaSolver
    {
        private readonly Agent agent = new Agent();
        private float neighborRangeSquared;

        internal void Prepare(Vector2 position, Vector2 actual, float radius, float speed, float horizon, int neighbors)
        {
            agent.position_ = position;
            agent.velocity_ = actual;
            agent.radius_ = radius;
            agent.maxSpeed_ = speed;
            agent.timeHorizon_ = horizon;
            agent.timeHorizonObst_ = horizon;
            agent.maxNeighbors_ = neighbors;
            agent.agentNeighbors_.Clear();
            neighborRangeSquared = float.PositiveInfinity;
        }

        internal void AddNeighbor(HullOrcaSolver other) =>
            agent.insertAgentNeighbor(other.agent, ref neighborRangeSquared);

        internal Vector2 Solve(Vector2 preferred, float step)
        {
            Simulator.Instance.setTimeStep(step);
            agent.prefVelocity_ = preferred;
            agent.computeNewVelocity();
            Vector2 position = agent.position_;
            Vector2 actual = agent.velocity_;
            agent.update();
            Vector2 result = agent.velocity_;
            // All agents must see the same pre-step pose, whatever the solve order.
            agent.position_ = position;
            agent.velocity_ = actual;
            return result;
        }
    }
}
