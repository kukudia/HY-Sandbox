// 职责：以固定频率为同高度航行的自治舰船提供 ORCA 水平速度建议。
// 入口：EnemyController 提交未修正航向；使用上一物理步的完整快照求解。
using System;
using System.Collections.Generic;
using Sandbox.Rvo2;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class FleetReciprocalAvoidance
{
    private const float Interval = 0.1f;
    private const float Horizon = 2.5f;
    private const int NeighborLimit = 8;
    private static readonly ProfilerMarker SolveMarker = new("HY.Navigation.FleetOrca");
    private static readonly Dictionary<ControlUnit, Sample> fleet = new();
    private static readonly List<Sample> active = new();
    private static readonly List<ControlUnit> expired = new();
    private static float nextSolve;
    internal static bool Enabled
    {
        get; private set;
    }
    internal static int PairCount
    {
        get; private set;
    }
    internal static int CorrectionCount
    {
        get; private set;
    }

    private sealed class Sample
    {
        internal readonly HullOrcaSolver Solver = new();
        internal Vector2 Position;
        internal Vector2 Actual;
        internal Vector2 Desired;
        internal Vector2 SolvedFrom;
        internal Vector2 Correction;
        internal float MinY;
        internal float MaxY;
        internal float VerticalSpeed;
        internal float Radius;
        internal float Time;
        internal Scene Scene;
        internal bool HeadOn;
        internal bool HasNeighbor;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Initialize()
    {
        Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-no-fleet-rvo") < 0;
        fleet.Clear();
        active.Clear();
        expired.Clear();
        nextSolve = 0f;
        PairCount = CorrectionCount = 0;
    }

    internal static void Remove(ControlUnit unit)
    {
        if (Enabled && unit != null)
        {
            fleet.Remove(unit);
        }
    }

    internal static Vector3 Evaluate(ControlUnit unit, Bounds hull, Vector3 actual, Vector3 desired)
    {
        if (!Enabled)
        {
            return desired;
        }

        float now = Time.fixedTime;
        if (now >= nextSolve)
        {
            Solve(now);
            nextSolve = now + Interval - 0.0001f;
        }

        if (desired.sqrMagnitude < 0.04f || hull.size.sqrMagnitude < 0.01f)
        {
            Remove(unit);
            return desired;
        }

        if (!fleet.TryGetValue(unit, out Sample sample))
        {
            sample = new Sample();
            fleet.Add(unit, sample);
        }

        sample.Position = new Vector2(hull.center.x, hull.center.z);
        sample.Actual = new Vector2(actual.x, actual.z);
        sample.Desired = new Vector2(desired.x, desired.z);
        sample.MinY = hull.min.y;
        sample.MaxY = hull.max.y;
        sample.VerticalSpeed = actual.y;
        sample.Radius = Mathf.Max(hull.extents.x, hull.extents.z);
        sample.Scene = unit.gameObject.scene;
        sample.Time = now;
        // A new heading or a braking request should never inherit a stale maneuver.
        if (Vector2.Dot(sample.Desired, sample.SolvedFrom) <= 0.8f * sample.Desired.magnitude * sample.SolvedFrom.magnitude || sample.Correction.sqrMagnitude < 0.0025f)
        {
            return desired;
        }

        CorrectionCount++;
        Vector2 result = Vector2.ClampMagnitude(sample.Desired + sample.Correction, sample.Desired.magnitude);
        return new Vector3(result.x, desired.y, result.y);
    }

    private static void Solve(float now)
    {
        using var marker = SolveMarker.Auto();
        active.Clear();
        expired.Clear();
        float reach = 0f;
        foreach (KeyValuePair<ControlUnit, Sample> entry in fleet)
        {
            ControlUnit unit = entry.Key;
            Sample sample = entry.Value;
            if (unit == null || !unit.HasValidCockpit || !unit.IsSimulationActive || unit.AcceptsPlayerInput || now - sample.Time > Time.fixedDeltaTime * 2f)
            {
                expired.Add(unit);
                continue;
            }

            sample.HeadOn = sample.HasNeighbor = false;
            sample.Correction = Vector2.zero;
            float speed = sample.Desired.magnitude;
            reach = Mathf.Max(reach, sample.Radius + Horizon * Mathf.Max(speed, sample.Actual.magnitude));
            sample.Solver.Prepare(
                ToRvo(sample.Position),
                ToRvo(sample.Actual),
                sample.Radius,
                speed,
                Horizon,
                NeighborLimit);
            active.Add(sample);
        }

        foreach (ControlUnit unit in expired)
        {
            fleet.Remove(unit);
        }

        active.Sort(CompareByX);
        for (int i = 0; i < active.Count; i++)
        {
            Sample a = active[i];
            for (int j = i + 1; j < active.Count; j++)
            {
                Sample b = active[j];
                Vector2 delta = b.Position - a.Position;
                if (delta.x > reach * 2f)
                {
                    break;
                }

                float clearance = a.Radius + b.Radius;
                if (a.Scene != b.Scene || delta.sqrMagnitude < 0.0001f || (!Threatens(a, b, delta, a.Actual - b.Actual, clearance) && !Threatens(a, b, delta, a.Desired - b.Desired, clearance)))
                {
                    continue;
                }

                a.Solver.AddNeighbor(b.Solver);
                b.Solver.AddNeighbor(a.Solver);
                a.HasNeighbor = b.HasNeighbor = true;
                if (Vector2.Dot(a.Desired.normalized, b.Desired.normalized) < -0.6f)
                {
                    a.HeadOn = b.HeadOn = true;
                }

                PairCount++;
            }
        }

        foreach (Sample sample in active)
        {
            if (!sample.HasNeighbor)
            {
                continue;
            }

            Vector2 desired = sample.Desired;
            // Both bow headings turn to their own starboard, which is opposite in world space.
            Vector2 preferred = sample.HeadOn ? desired + 0.35f * new Vector2(desired.y, -desired.x) : desired;
            RVO.Vector2 result = sample.Solver.Solve(ToRvo(preferred), Interval);
            if (float.IsFinite(result.x()) && float.IsFinite(result.y()))
            {
                sample.SolvedFrom = desired;
                sample.Correction = new Vector2(result.x(), result.y()) - desired;
            }
        }
    }

    private static bool Threatens(Sample a, Sample b, Vector2 delta, Vector2 closing, float clearance)
    {
        float time = Mathf.Clamp(Vector2.Dot(delta, closing) / Mathf.Max(0.0001f, closing.sqrMagnitude), 0f, Horizon);
        float rise = time * (b.VerticalSpeed - a.VerticalSpeed);
        return a.MinY <= b.MaxY + rise + 0.25f && b.MinY + rise <= a.MaxY + 0.25f && (delta - time * closing).sqrMagnitude <= clearance * clearance * 1.44f;
    }

    private static int CompareByX(Sample a, Sample b) => a.Position.x.CompareTo(b.Position.x);
    private static RVO.Vector2 ToRvo(Vector2 value) => new RVO.Vector2(value.x, value.y);
}
