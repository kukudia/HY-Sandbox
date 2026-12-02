// 职责：显式独立版基准用同一舰型和固定镜头测量两支舰队的装配与稳定交战。
// 入口：命令行 -fleet-scale-report <json> -fleet-scale-side 1|5|10；可追加 -fleet-rvo-route 测真实推进。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class FleetScalePlayerChecks : MonoBehaviour
{
    private const int Seed = 4721;
    private const float WarmSeconds = 6f;
    private const float SampleSeconds = 22f;
    [Serializable]
    private sealed class Report
    {
        public int version = 1;
        public string status = "running";
        public string gpu;
        public string cpu;
        public string graphics;
        public string quality;
        public int width;
        public int height;
        public bool windowed;
        public int perSide;
        public int seed = Seed;
        public int blocksPerShip;
        public int turrets;
        public double deploymentMs;
        public float warmSeconds = WarmSeconds;
        public double sampleSeconds;
        public int blueMinimum;
        public int redMinimum;
        public int visibleMinimum;
        public int damagedModules;
        public int fixedSteps;
        public bool fleetRvo;
        public int rvoPairs;
        public int rvoCorrections;
        public string route;
        public bool routeCompleted;
        public float minimumSeparation = 1000f;
        public float blueRight;
        public float redRight;
        public float peakHeight;
        public float crossingHullBottom;
        public float finalHeight;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        public FleetScaleTimings.Mark[] timings;
#endif
        public float meanDisplacement;
        public float p50;
        public float p95;
        public float p99;
        public float maxMs;
        public int overBudget;
        public List<float> frames = new List<float>(6000);
        public List<string> errors = new List<string>();
    }

    private readonly Report report = new Report();
    private readonly List<Cockpit> pilots = new List<Cockpit>();
    private readonly List<Vector3> starts = new List<Vector3>();
    private readonly List<Durability> health = new List<Durability>();
    private readonly List<ControlUnit> routeShips = new List<ControlUnit>();
#if DEVELOPMENT_BUILD || UNITY_EDITOR
    private FleetScaleTimings timings;
#endif
    private Camera view;
    private string output;
    private double warmUntil;
    private double sampleStart;
    private double previous;
    private double nextCensus;
    private bool loaded;
    private bool finished;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        string[] args = Environment.GetCommandLineArgs();
        int path = Array.IndexOf(args, "-fleet-scale-report");
        if (path < 0 || path + 1 >= args.Length)
        {
            return;
        }

        var root = new GameObject("Explicit fleet scale benchmark");
        DontDestroyOnLoad(root);
        var probe = root.AddComponent<FleetScalePlayerChecks>();
        probe.output = Path.GetFullPath(args[path + 1]);
        Directory.CreateDirectory(Path.GetDirectoryName(probe.output));
        int size = Array.IndexOf(args, "-fleet-scale-side");
        if (size < 0 || size + 1 >= args.Length || !int.TryParse(args[size + 1], out int n) || (n != 1 && n != 5 && n != 10))
        {
            probe.report.errors.Add("Expected 1, 5 or 10 ships per side.");
            probe.Finish();
            return;
        }

        probe.report.perSide = n;
        int route = Array.IndexOf(args, "-fleet-rvo-route");
        if (route >= 0 && route + 1 < args.Length)
        {
            probe.report.route = args[route + 1];
            if (n != 1 || (probe.report.route != "head-on" && probe.report.route != "stacked" && probe.report.route != "wall"))
            {
                probe.report.errors.Add("Route fixtures require side 1 and head-on, stacked or wall.");
                probe.Finish();
                return;
            }
        }

        Application.logMessageReceived += probe.OnLog;
        SceneManager.sceneLoaded += probe.SceneLoaded;
        SceneManager.LoadScene("BattleAttract", LoadSceneMode.Single);
    }

    private void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "BattleAttract")
        {
            return;
        }

        SceneManager.sceneLoaded -= SceneLoaded;
        // Disable the authored random fleet and cinematic path before their Start, leaving
        // lighting, ground, camera, physics and production effect pools in the same scene.
        FindAnyObjectByType<BattleAttractStage>().enabled = false;
        FindAnyObjectByType<BattleAttractCamera>().enabled = false;
        view = Camera.main;
        view.transform.position = new Vector3(0f, 104f, -155f);
        view.transform.LookAt(new Vector3(0f, 20f, 0f));
        view.fieldOfView = 64f;
        int quality = Array.IndexOf(QualitySettings.names, "PC");
        if (quality < 0)
        {
            report.errors.Add("Missing PC quality level.");
            Finish();
            return;
        }

        QualitySettings.SetQualityLevel(quality);
        Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 120;
        loaded = true;
    }

    private void Update()
    {
        if (!loaded || finished)
        {
            return;
        }

        try
        {
            if (warmUntil == 0)
            {
                Deploy();
                return;
            }

            double now = Time.realtimeSinceStartupAsDouble;
            if (now < warmUntil)
            {
                return;
            }

            if (sampleStart == 0)
            {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-fleet-scale-markers") >= 0)
                {
                    timings = new FleetScaleTimings();
                    report.timings = timings.Marks;
                    now = Time.realtimeSinceStartupAsDouble;
                }

#endif
                sampleStart = previous = now;
                report.blueMinimum = report.redMinimum = report.perSide;
                report.visibleMinimum = pilots.Count;
                Census();
                nextCensus = now + 1;
                return;
            }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
            timings?.Sample();
#endif
            report.frames.Add((float)((now - previous) * 1000));
            previous = now;
            if (now >= nextCensus)
            {
                Census();
                nextCensus = now + 1;
            }

            if (now - sampleStart >= SampleSeconds)
            {
                report.sampleSeconds = now - sampleStart;
                Evaluate();
                Finish();
            }
        }
        catch (Exception error)
        {
            report.errors.Add(error.ToString());
            Finish();
        }
    }

    private void Deploy()
    {
        PlayManager.instance.playMode = true;
        UnityEngine.Random.InitState(Seed);
        TextAsset source = Resources.Load<TextAsset>("WorldBlueprints/Enemies/CODEX_E01_Finch");
        report.blocksPerShip = JsonUtility.FromJson<BlockDataList>(source.text).blocks.Count;
        var watch = Stopwatch.StartNew();
        for (int index = 0; index < report.perSide; index++)
        {
            int lane = (index / 2 + 1) * ((index % 2 == 0) ? 1 : -1);
            float x = index == 0 ? 0 : lane * 13f;
            for (int team = 0; team < (report.route == "wall" ? 1 : 2); team++)
            {
                float height = report.route == "stacked" && team == 1 ? 40f : 22f;
                Vector3 pos = new Vector3(x, height, team == 0 ? -24f : 24f);
                Quaternion rot = Quaternion.Euler(0f, team == 0 ? 0f : 180f, 0f);
                var ship = ModularUnitFactory.Spawn(
                    SiegeFleet.PrepareBlueprint(source, out _),
                    "Benchmark Finch",
                    pos,
                    rot,
                    team == 0 || report.route != null ? UnitFaction.Player : UnitFaction.Enemy);
                ship.cockpit.SetControlMode(UnitControlMode.Autonomous);
                ship.RefreshChildren();
                EnemyController ai = ship.GetComponent<EnemyController>();
                ai.detectionRange = 800f;
                ai.ConfigureDebugDisplay(false, false);
                if (report.route != null)
                {
                    var anchor = new GameObject("Route finish").transform;
                    anchor.position = new Vector3(x, height, team == 0 ? 44f : -44f);
                    ai.SetGuardAnchor(anchor, 1f);
                    routeShips.Add(ship);
                }

                foreach (Turret turret in ship.GetComponentsInChildren<Turret>())
                {
                    turret.SetStarted(report.route == null);
                    report.turrets++;
                }

                // Increase the health reserve once so a larger fleet cannot make itself cheaper
                // by destroying opponents. Normal hits, physics impulses and AI still run.
                foreach (Durability module in ship.GetComponentsInChildren<Durability>())
                {
                    module.maxDurability *= 100f;
                    module.currentDurability = module.maxDurability;
                    health.Add(module);
                }

                pilots.Add(ship.cockpit);
                starts.Add(ship.cockpit.transform.position);
            }
        }

        if (report.route == "wall")
        {
            GameObject wall = new GameObject("Flyover test wall");
            wall.transform.position = new Vector3(0f, 14f, 0f);
            wall.AddComponent<BoxCollider>().size = new Vector3(65f, 28f, 3f);
        }

        Physics.SyncTransforms();
        report.deploymentMs = watch.Elapsed.TotalMilliseconds;
        warmUntil = Time.realtimeSinceStartupAsDouble + WarmSeconds;
    }

    private void FixedUpdate()
    {
        if (routeShips.Count > 0 && !finished)
        {
            ObserveRoute();
        }

        if (sampleStart != 0 && !finished)
        {
            report.fixedSteps++;
        }
    }

    private void ObserveRoute()
    {
        Vector3 blue = routeShips[0].transform.position;
        report.peakHeight = Mathf.Max(report.peakHeight, blue.y);
        report.finalHeight = blue.y;
        if (routeShips.Count == 1)
        {
            if (Mathf.Abs(blue.z) < 1.5f && routeShips[0].TryGetTargetBounds(out Bounds hull))
            {
                Transform pose = routeShips[0].transform;
                float halfHeight = Mathf.Abs(pose.TransformVector(Vector3.right * hull.extents.x).y) + Mathf.Abs(pose.TransformVector(Vector3.up * hull.extents.y).y) + Mathf.Abs(pose.TransformVector(Vector3.forward * hull.extents.z).y);
                report.crossingHullBottom = Mathf.Max(report.crossingHullBottom, pose.TransformPoint(hull.center).y - halfHeight);
            }

            report.routeCompleted |= blue.z > 27f;
            return;
        }

        Vector3 red = routeShips[1].transform.position;
        report.minimumSeparation = Mathf.Min(report.minimumSeparation, Vector3.Distance(blue, red));
        if (blue.z < red.z && Mathf.Abs(blue.z - red.z) < 18f)
        {
            report.blueRight = Mathf.Max(report.blueRight, blue.x);
            report.redRight = Mathf.Max(report.redRight, -red.x);
        }

        report.routeCompleted |= blue.z > 27f && red.z < -27f;
    }

    private void Census()
    {
        int blue = 0, red = 0, visible = 0;
        for (int i = 0; i < pilots.Count; i++)
        {
            var pilot = pilots[i];
            if (pilot == null || !pilot.isActiveAndEnabled)
            {
                continue;
            }

            if ((i & 1) == 0)
            {
                blue++;
            }
            else
            {
                red++;
            }

            Vector3 point = view.WorldToViewportPoint(pilot.transform.position);
            if (point.z > 0 && point.x >= 0 && point.x <= 1 && point.y >= 0 && point.y <= 1)
            {
                visible++;
            }
        }

        report.blueMinimum = Math.Min(report.blueMinimum, blue);
        report.redMinimum = Math.Min(report.redMinimum, red);
        report.visibleMinimum = Math.Min(report.visibleMinimum, visible);
    }

    private void Evaluate()
    {
        Census();
        foreach (Durability module in health)
        {
            if (module == null || module.currentDurability < module.maxDurability)
            {
                report.damagedModules++;
            }
        }

        for (int i = 0; i < pilots.Count; i++)
        {
            if (pilots[i] != null)
            {
                report.meanDisplacement += Vector3.Distance(starts[i], pilots[i].transform.position) / pilots.Count;
            }
        }

        float[] sorted = report.frames.ToArray();
        Array.Sort(sorted);
        report.p50 = sorted[(int)Math.Ceiling(sorted.Length * .50) - 1];
        report.p95 = sorted[(int)Math.Ceiling(sorted.Length * .95) - 1];
        report.p99 = sorted[(int)Math.Ceiling(sorted.Length * .99) - 1];
        report.maxMs = sorted[sorted.Length - 1];
        report.overBudget = Array.FindAll(sorted, ms => ms > 1000f / 60f).Length;
        report.width = Screen.width;
        report.height = Screen.height;
        report.windowed = Screen.fullScreenMode == FullScreenMode.Windowed;
        report.gpu = SystemInfo.graphicsDeviceName;
        report.graphics = SystemInfo.graphicsDeviceType.ToString();
        report.cpu = SystemInfo.processorType;
        report.quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
        if (report.route != null)
        {
            if (report.fixedSteps == 0)
            {
                report.errors.Add("Route fixture did not run.");
            }
        }
        else if (report.blueMinimum != report.perSide || report.redMinimum != report.perSide || report.fixedSteps == 0 || report.damagedModules == 0)
        {
            report.errors.Add("Fleet, physics or combat activity did not meet the fixed workload.");
        }
    }

    private void OnLog(string message, string stack, LogType type)
    {
        if ((type == LogType.Exception || type == LogType.Error || type == LogType.Assert) && report.errors.Count < 5)
        {
            report.errors.Add(message + "\n" + stack);
        }
    }

    private void Finish()
    {
        report.fleetRvo = FleetReciprocalAvoidance.Enabled;
        report.rvoPairs = FleetReciprocalAvoidance.PairCount;
        report.rvoCorrections = FleetReciprocalAvoidance.CorrectionCount;
        finished = true;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        timings?.Stop();
#endif
        Application.logMessageReceived -= OnLog;
        report.status = report.errors.Count == 0 ? "passed" : "failed";
        File.WriteAllText(output, JsonUtility.ToJson(report, true));
        Application.Quit(report.errors.Count == 0 ? 0 : 1);
    }
}
