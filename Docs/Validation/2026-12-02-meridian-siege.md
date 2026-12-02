# Meridian Airworks 实战基准

在 Unity 打开 `Assets/Scenes/MeridianSiegeTest.unity` 后按 Play。场景加载正式菜单与攻城浮岛，选择官方 Meridian Airworks，按正式净空和付款逻辑部署两艘 Finch，再启动正常波次。四个机库中只有两个符合该舰型净空。Inspector 可换舰型、调整守军数或关闭自动开波来手动准备。编辑器菜单 `HY-Sandbox/Siege/Create Meridian Test Scene` 可以建立缺失的场景，不覆盖已有配置。

Windows Development Player 使用同样的场景配置、种子和真实伤害，不施加脚本伤害。下面的原始粗筛对照中 ORCA 关闭。使用默认开启 ORCA 的新构建复现时，加 `-DisableRvo` 隔离粗筛效果。

```powershell
./Tools/Validation/run-siege-baseline.ps1 -Player ./Builds/MeridianSiegeFinal/HY-Sandbox.exe -Meridian -Markers
./Tools/Validation/run-siege-baseline.ps1 -Player ./Builds/MeridianSiegeFinal/HY-Sandbox.exe -Meridian -Markers -LegacyOverlap
```

报告保存于 `Builds/SiegeBaselineRuns`，包含帧时、真实波次数、舰数和物理步归一后的 `HY.Navigation.OverlapEscape`。用当前构建运行时，省略 `-DisableRvo` 便会测试默认开启 ORCA 的正式行为。首波有真实基地、天气、自动发舰和招架伤害，但两艘守军不能替代 20 艘密集交战的原基准。

Unity 6000.6.8f1 直接从场景启动 Play：基地 2,132 个模块，两艘守军完成真实起飞，进入 Battle 并观察到两艘敌舰。Windows Development Player 使用同一构建、D3D11、1280×720、PC 画质和 30 秒采样，以新、旧、旧、新的顺序测量。四轮均通过出动、敌舰生成和返回工坊/菜单检查。

| 重叠筛选 | P95 帧时 | 超过 16.67 ms 的帧 | 脱困查询 / 物理步 |
| --- | --- | --- | --- |
| 旧路径 | 29.77、29.92 ms | 15.83%、15.47% | 0.28、0.21 ms |
| 包围盒粗筛 | 28.29、25.65 ms | 12.82%、12.03% | 0.09、0.15 ms |

本次保留粗筛为默认。重复样本显示查询更便宜，但 P95 仍高于 60 FPS 帧预算，且四次自然战斗的接触时序可能不同。结果适用于 Meridian 首波；大舰群、长时间残骸和更高波次仍待测。原始目录按运行顺序依次为 `20261202-215310-9810`、`20261202-215347-8040`、`20261202-215424-1500`、`20261202-215500-9961`。
