// 职责：为 Meridian 实战测试提供可编辑配置，复用正式菜单、攻城和机库。
// 入口：直接 Play 场景，或由 SiegeGameplayPlayerChecks 加载同一份配置。
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class MeridianSiegeScenario : MonoBehaviour
{
    internal const string ScenePath = "Assets/Scenes/MeridianSiegeTest.unity";
    [SerializeField]
    private TextAsset baseBlueprint;
    [SerializeField]
    private TextAsset shipBlueprint;
    [SerializeField, Min(1)]
    private int defenderCount = 2;
    [SerializeField]
    private bool startWave = true;
    private IEnumerator Start()
    {
        // Loading as an additive benchmark config must leave the harness in control.
        if (SceneManager.GetActiveScene() != gameObject.scene)
        {
            yield break;
        }

        yield return SceneManager.LoadSceneAsync("MainMenu", LoadSceneMode.Additive);
        SceneManager.SetActiveScene(SceneManager.GetSceneByName("MainMenu"));
        yield return null;
        MainMenuController menu = FindAnyObjectByType<MainMenuController>();
        Select(menu);
        menu.LaunchSelected();
        while (menu.Busy)
        {
            yield return null;
        }

        SiegeGameplayStage stage = FindAnyObjectByType<SiegeGameplayStage>();
        if (stage == null || stage.Base == null)
        {
            throw new InvalidOperationException("Meridian deployment failed: " + menu.Status);
        }

        Deploy(stage);
        if (startWave && !stage.BeginWave())
        {
            throw new InvalidOperationException(stage.Status);
        }
    }

    internal void Select(MainMenuController menu)
    {
        menu.Choose(MenuDestination.Siege);
        for (int i = 0; i < menu.Entries.Count; i++)
        {
            if (baseBlueprint != null && menu.Entries[i].Example == baseBlueprint)
            {
                menu.SelectBlueprint(i);
                return;
            }
        }

        throw new InvalidOperationException("The scenario requires the official Meridian Airworks blueprint.");
    }

    internal int Deploy(SiegeGameplayStage stage)
    {
        BlockDataList ship = JsonUtility.FromJson<BlockDataList>(shipBlueprint.text);
        var option = new SiegeShipOption(
            shipBlueprint.name,
            shipBlueprint.text,
            ship.blocks.Count * stage.Settings.DeploymentCoinsPerBlock,
            ship.blocks.Count);
        stage.ConfigureScenarioRoster(option);
        int deployed = 0;
        for (int slot = 0; slot < stage.Fleet.DeploymentCount && deployed < defenderCount; slot++)
        {
            if (!stage.Fleet.FitsHangar(slot, ship))
            {
                continue;
            }

            if (!stage.TryDeployAt(0, slot, out string reason))
            {
                throw new InvalidOperationException("Meridian hangar " + slot + ": " + reason);
            }

            deployed++;
        }

        if (deployed != defenderCount)
        {
            throw new InvalidOperationException($"Meridian found {deployed} usable hangars for {defenderCount} defenders.");
        }

        return deployed;
    }
}
