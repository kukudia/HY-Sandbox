// 职责：烘焙独立的 Meridian 测试入口；保持正式攻城场景与现有手工配置。
// 入口：HY-Sandbox/Siege/Create Meridian Test Scene。
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class MeridianSiegeSceneAuthoring
{
    private const string Path = "Assets/Scenes/MeridianSiegeTest.unity";
    [MenuItem("HY-Sandbox/Siege/Create Meridian Test Scene")]
    public static void Create()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Path) == null)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                var root = new GameObject("Meridian Airworks Test");
                SceneManager.MoveGameObjectToScene(root, scene);
                var config = new SerializedObject(root.AddComponent<MeridianSiegeScenario>());
                config.FindProperty("baseBlueprint").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Siege/Construction/Examples/MeridianAirworks.json");
                config.FindProperty("shipBlueprint").objectReferenceValue = Resources.Load<TextAsset>("WorldBlueprints/Enemies/CODEX_E01_Finch");
                config.ApplyModifiedPropertiesWithoutUndo();
                if (!EditorSceneManager.SaveScene(scene, Path))
                {
                    throw new InvalidOperationException("Could not save Meridian test scene.");
                }
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                SceneManager.SetActiveScene(previous);
            }
        }

        if (!EditorBuildSettings.scenes.Any(scene => scene.path == Path && scene.enabled))
        {
            EditorBuildSettings.scenes = EditorBuildSettings.scenes.Where(scene => scene.path != Path).Append(new EditorBuildSettingsScene(Path, true)).ToArray();
        }
    }
}
