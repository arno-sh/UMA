using UMA.CharacterSystem;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MMODemo.EditorTools
{
    /// <summary>
    /// 一键生成捏脸/体型演示场景（UMA3 和 UMA2 两套）。
    ///
    /// 菜单：
    ///   MMODemo/创建捏脸场景（UMA3 · Human Male 3.0）
    ///   MMODemo/创建捏脸场景（UMA2 · HumanMale）
    /// </summary>
    public static class CreatePlaygroundScene
    {
        const string PrefabPath = "Assets/UMA/Core/Defaults/UMADynamicCharacterAvatar.prefab";
        const string Dir = "Assets/MMODemo/Scenes";

        [MenuItem("MMODemo/创建捏脸场景（UMA3 · Human Male 3.0）", priority = 2)]
        static void CreateUma3() => Create("Assets/MMODemo/Scenes/AvatarPlayground_UMA3.unity", "Human Male 3.0");

        [MenuItem("MMODemo/创建捏脸场景（UMA2 · HumanMale）", priority = 3)]
        static void CreateUma2() => Create("Assets/MMODemo/Scenes/AvatarPlayground_UMA2.unity", "HumanMale");

        static void Create(string scenePath, string raceName)
        {
            if (!EditorUtility.DisplayDialog("创建场景",
                    $"会新建一个场景（当前场景未保存的修改会丢失）。\n\n种族：{raceName}\n保存到：{scenePath}",
                    "创建", "取消"))
                return;

            var prefab = AssetDatabase.LoadAssetAtPath<DynamicCharacterAvatar>(PrefabPath);
            if (prefab == null)
            {
                EditorUtility.DisplayDialog("创建场景", "找不到 prefab：\n" + PrefabPath, "好");
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 相机 + 环绕控制
            var camGO = new GameObject("Main Camera");
            camGO.tag = "MainCamera";
            var cam = camGO.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.12f, 0.12f, 0.14f);
            cam.fieldOfView = 35f;
            cam.nearClipPlane = 0.05f;
            camGO.transform.position = new Vector3(0f, 1.15f, -3.2f);
            camGO.transform.rotation = Quaternion.identity;
            var orbit = camGO.AddComponent<SimpleOrbit>();
            orbit.pivotOffset = new Vector3(0f, 1.05f, 0f);
            orbit.distance = 3.2f;
            orbit.pitch = 6f;
            orbit.yaw = 0f;

            // 光
            var lightGO = new GameObject("Directional Light");
            var light = lightGO.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.color = new Color(1f, 0.97f, 0.92f);
            lightGO.transform.rotation = Quaternion.Euler(45f, 35f, 0f);

            // 地面
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.position = Vector3.zero;
            ground.transform.localScale = new Vector3(0.5f, 1f, 0.5f);

            // 主体
            var go = new GameObject("Playground");
            var pg = go.AddComponent<AvatarPlayground>();
            pg.avatarPrefab = prefab;
            pg.raceName = raceName;
            pg.loadBlendShapes = true;
            pg.generateTestBlendShapes = true;   // 资源没有 BS 时生成 2 个测试 shape

            System.IO.Directory.CreateDirectory(Dir);
            EditorSceneManager.SaveScene(scene, scenePath);
            AssetDatabase.Refresh();

            Debug.Log($"[AvatarPlayground] 场景已创建：{scenePath}（种族 {raceName}）\n" +
                      "Play 后：左键拖拽旋转、滚轮缩放；拖 DNA 滑块 → 点『应用（重建一次）』。\n" +
                      "如果看到背面，把 SimpleOrbit 的 Yaw 改成 180。");
        }

        [MenuItem("MMODemo/创建捏脸场景（UMA3 · Human Male 3.0）", true)]
        static bool Validate3() => !EditorApplication.isPlaying;

        [MenuItem("MMODemo/创建捏脸场景（UMA2 · HumanMale）", true)]
        static bool Validate2() => !EditorApplication.isPlaying;
    }
}
