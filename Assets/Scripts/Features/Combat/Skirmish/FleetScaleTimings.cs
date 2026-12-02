// 职责：汇总独立开发版多舰采样窗口内的主线程耗时。
// 入口：FleetScalePlayerChecks 在显式指定 -fleet-scale-markers 时创建、采集与释放。
#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using UnityEngine.Profiling;

internal sealed class FleetScaleTimings
{
    [Serializable]
    internal sealed class Mark
    {
        public string name;
        public bool available;
        public double totalMs;
        public int calls;
        [NonSerialized]
        public Recorder recorder;
    }

    internal Mark[] Marks
    {
        get;
    }

    internal FleetScaleTimings()
    {
        string[] names =
        {
            "PlayerLoop",
            "FixedUpdate.PhysicsFixedUpdate",
            "FixedUpdate.ScriptRunBehaviourFixedUpdate",
            "Update.ScriptRunBehaviourUpdate",
            "PreLateUpdate.ScriptRunBehaviourLateUpdate",
            "RenderPipelineManager.DoRenderLoop_Internal",
            "Gfx.WaitForPresentOnGfxThread",
            "HY.Navigation.HullBounds",
            "HY.Navigation.OverlapEscape",
            "HY.Navigation.OverlapCandidates",
            "HY.Navigation.OverlapPairs",
            "HY.Navigation.ObstacleCast",
            "HY.Navigation.FleetOrca",
            "HY.Flight.AvailableAcceleration",
            "HY.Enemy.TargetSearch",
            "HY.Enemy.Avoidance",
            "HY.Enemy.PathReplan",
            "HY.Enemy.Prediction",
            "HY.Enemy.Propulsion",
            "HY.Turret.Search",
            "HY.Turret.AimAndFire",
            "HY.Projectile.ResolveHit",
            "Physics.Simulate",
            "Physics.FetchResults"
        };
        Marks = new Mark[names.Length];
        for (int index = 0; index < names.Length; index++)
        {
            Recorder recorder = Recorder.Get(names[index]);
            bool available = recorder != null && recorder.isValid;
            Marks[index] = new Mark
            {
                name = names[index],
                available = available,
                recorder = recorder
            };
            if (available)
            {
                recorder.FilterToCurrentThread();
                recorder.enabled = true;
            }
        }
    }

    internal void Sample()
    {
        // Recorder returns the previous completed frame. Parent markers include child work.
        foreach (Mark mark in Marks)
        {
            if (mark.available)
            {
                mark.totalMs += mark.recorder.elapsedNanoseconds * 0.000001;
                mark.calls += mark.recorder.sampleBlockCount;
            }
        }
    }

    internal void Stop()
    {
        foreach (Mark mark in Marks)
        {
            if (mark.available)
            {
                mark.recorder.enabled = false;
            }
        }
    }
}
#endif
