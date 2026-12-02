// 职责：在空场景的 Play Mode 中测量固定齐射随发射舰碰撞体数的增长。
// 入口：Unity CLI command script run，调用 ProjectileOwnerCostProbe.Run；仅写 Temp 下的结果。
using System;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class ProjectileOwnerCostProbe
{
    private const int Shots = 20;
    private const int Runs = 15;

    [Serializable]
    private sealed class Result
    {
        public int ownerColliders;
        public double[] launchMs = new double[Runs];
        public double[] disableMs = new double[Runs];
    }

    [Serializable]
    private sealed class Report
    {
        public string unity = Application.unityVersion;
        public string cpu = SystemInfo.processorType;
        public int shots = Shots;
        public Result small = new Result { ownerColliders = 20 };
        public Result large = new Result { ownerColliders = 200 };
    }

    public static string Run()
    {
        if (!Application.isPlaying || SceneManager.GetActiveScene().rootCount != 0)
        {
            throw new InvalidOperationException("Open an empty scene and enter Play Mode first.");
        }

        var root = new GameObject("Temporary projectile cost probe");
        try
        {
            var report = new Report();
            ControlUnit small = MakeOwner(root.transform, report.small.ownerColliders);
            ControlUnit large = MakeOwner(root.transform, report.large.ownerColliders);
            var shots = new TurretProjectile[Shots];
            for (int i = 0; i < shots.Length; i++)
            {
                var shot = new GameObject("Probe shot");
                shot.transform.SetParent(root.transform);
                shot.transform.localPosition = new Vector3(i, 10f, 0f);
                shots[i] = shot.AddComponent<TurretProjectile>();
            }

            Physics.SyncTransforms();
            // Alternate the order. Pre-warm both sizes so buffer growth is outside the measured samples.
            for (int run = -3; run < Runs; run++)
            {
                bool smallFirst = (run & 1) == 0;
                Measure(shots, smallFirst ? small : large, smallFirst ? report.small : report.large, run);
                Measure(shots, smallFirst ? large : small, smallFirst ? report.large : report.small, run);
            }

            string json = JsonConvert.SerializeObject(report, Formatting.Indented);
            Directory.CreateDirectory("Temp/PerformanceAudit");
            File.WriteAllText("Temp/PerformanceAudit/projectile-owner-cost.json", json);
            return json;
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static ControlUnit MakeOwner(Transform root, int count)
    {
        var hull = new GameObject("Owner with " + count + " colliders");
        hull.transform.SetParent(root);
        hull.AddComponent<Rigidbody>().isKinematic = true;
        ControlUnit owner = hull.AddComponent<ControlUnit>();
        owner.enabled = false;
        for (int i = 0; i < count; i++)
        {
            var block = new GameObject("Hull shape");
            block.transform.SetParent(hull.transform);
            block.transform.localPosition = new Vector3(i * 2f, -10f, 0f);
            block.AddComponent<BoxCollider>();
        }

        return owner;
    }

    private static void Measure(TurretProjectile[] shots, ControlUnit owner, Result result, int run)
    {
        foreach (TurretProjectile shot in shots)
        {
            shot.gameObject.SetActive(true);
        }

        long start = Stopwatch.GetTimestamp();
        foreach (TurretProjectile shot in shots)
        {
            shot.Launch(owner, UnitFaction.Player, 1f, 0f, Vector3.forward, 2f, 40f, ~0);
        }

        long launched = Stopwatch.GetTimestamp();
        // Check an actual owner pair, outside the timed region, including pool-style deactivation.
        Collider shotShape = shots[0].GetComponent<Collider>();
        Collider ownerShape = owner.transform.GetChild(0).GetComponent<Collider>();
        if (!Physics.GetIgnoreCollision(shotShape, ownerShape))
        {
            throw new InvalidOperationException("Shot did not ignore its owner.");
        }

        long disable = Stopwatch.GetTimestamp();
        foreach (TurretProjectile shot in shots)
        {
            shot.gameObject.SetActive(false);
        }

        long disabled = Stopwatch.GetTimestamp();
        if (Physics.GetIgnoreCollision(shotShape, ownerShape))
        {
            throw new InvalidOperationException("Ignore pair was not released.");
        }

        if (run >= 0)
        {
            result.launchMs[run] = (launched - start) * (1000d / Stopwatch.Frequency);
            result.disableMs[run] = (disabled - disable) * (1000d / Stopwatch.Frequency);
        }
    }
}
