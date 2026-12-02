# Siege 首波 Windows Player 性能基线

2026-12-02，以生产源码 `e3d0298` 和本次新增的显式基准夹具构建 Windows x64 Mono Player（Unity 6000.6.8f1，普通发行构建）。默认 45 秒，覆盖开波、起飞、敌舰生成及首波自然交战。每次均在独立进程中从正式菜单进入示例 0「Starter Bastion」，并向两军提供同一份 Finch 蓝图，购买一艘防守舰。初始基地 444 块，首波配置两艘敌舰。Unity 和天气种子为 4721，波次种子为 14741。

## 本机结果

Intel Core Ultra 5 225H、RTX 3070（驱动 32.0.16.2101），D3D11、1280×720 可见窗口、PC 画质、VSync 关闭、上限 120 FPS。相机从正式场景总览开始，位置 (24, 65, −72)，欧拉角 (36, 348, 0)，观察期间无用户输入。记录的是帧间隔，包括等待目标帧率的时间，未连接 Profiler，未分别计时 GPU、物理和游戏脚本。

| 场次 | 帧数 | P50 / P95 / P99（ms） | 最慢帧（ms） | 开波后出现时间（s） | 超 16.67 ms 帧数（占比） | 采样单位峰值 | 基地剩余块 |
| --- | ---: | --- | ---: | ---: | --- | ---: | ---: |
| 1 | 5,347 | 8.33 / 8.34 / 9.40 | 134.40 | 0.168 | 12（0.224%） | 66 | 444 |
| 2 | 5,343 | 8.33 / 8.34 / 9.26 | 133.47 | 0.159 | 17（0.318%） | 80 | 438 |
| 3 | 5,347 | 8.33 / 8.35 / 9.43 | 131.15 | 0.156 | 11（0.206%） | 68 | 444 |
| 4 | 5,312 | 8.33 / 8.40 / 11.95 | 134.69 | 0.168 | 19（0.358%） | 74 | 444 |
| 5 | 5,311 | 8.33 / 8.37 / 9.83 | 144.17 | 0.177 | 21（0.395%） | 82 | 431 |
| 6 | 5,327 | 8.33 / 8.36 / 9.78 | 129.76 | 0.163 | 19（0.357%） | 92 | 432 |

同一构建共跑两批，每批三次。六次都通过 21 项玩法检查，达到观测时长，战斗中每秒抽样的注册敌舰峰值为 2。P99 的场间范围为 9.26–11.95 ms。每场最慢帧都在开波后 0.156–0.177 秒出现，持续 129.76–144.17 ms。下一步可对准这个时点复录 Development Player 的 CPU Timeline 和 GPU 计时。自然物理分歧可产生不同数量的碎片单位。单位峰值统计同场景活动 ControlUnit，包含整舰及碎片。基地块数只统计基地。每场包含起飞、首次资源使用与稳定战斗，未覆盖重舰齐射、极限建造和高波次。

构建 GUID 为 `c6ed5a1b81364270a3530d11d227f319`。[第 4–6 场的结构化汇总](2026-12-02-siege-baseline.json)保留各场指标、种子和相机姿态。完整 JSON、Player 日志和汇总保存在本机 `Builds/SiegeBaselineRuns/20261202-175449-4792/`。第 1–3 场提取的实测值保存在上表，原始文件随 Unity 清理临时目录被移除。脚本现统一存到 Builds 下，后续重启 Editor 可保留各次记录。

## 复跑和版本对照

从项目根目录在 PowerShell 运行，以 Windows x64 Mono Player 和已启用的正式场景为输入。构建到独立目录以便保留前后两个版本。下列命令可在该项目没有运行中的 Editor 时使用，路径按实际安装位置替换。独立版启动后让窗口正常绘制，无需操作游戏。

```powershell
$project = (Get-Location).Path
$dest = New-Item -ItemType Directory -Path "Builds/SiegePerf-$(Get-Date -Format yyyyMMdd-HHmmss-ffff)"
$player = Join-Path $dest.FullName 'HY-Sandbox.exe'
$editor = 'D:/Unity/Editors/6000.6.8f1/Editor/Unity.exe'
Start-Process -FilePath $editor -Wait -WindowStyle Hidden -ArgumentList @(
    '-batchmode', '-quit', '-projectPath', ('"' + $project + '"'),
    '-buildTarget', 'Win64', '-buildWindows64Player', ('"' + $player + '"'),
    '-logFile', ('"' + (Join-Path $dest.FullName 'build.log') + '"'))
./Tools/Validation/run-siege-baseline.ps1 -Player $player
```

已构建的包可直接重复运行最后一条命令。`-Runs` 默认 3，`-Seconds` 默认 45。脚本逐次启动 Player，检查基准版本、实际窗口、画质、正常结束和敌舰负载，把完整 JSON、日志、汇总保存至 `Builds/SiegeBaselineRuns/<时间戳>/`。记录两次构建的 GUID、输入参数、设备和背景负载，比较多次结果的范围。正式基准启动参数为 `-siege-gameplay-report <路径> -siege-gameplay-soak -siege-gameplay-benchmark`；旧夹具及不满足条件的报告会被脚本拒绝。

夹具以场景内置总览为初始镜头。开波后使用现有注册攻击者计数，采样不搜索整个场景，不执行截图或写报告；每秒仍读取一次单位/基地状态和内存，时长结束后汇总帧间隔。独立版给出总帧间隔，不能凭该值指认某个系统导致了卡顿。
