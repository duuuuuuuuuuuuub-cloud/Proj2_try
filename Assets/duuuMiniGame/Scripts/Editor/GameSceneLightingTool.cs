using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DuuuMiniGame.EditorTools
{
    /// <summary>
    /// 明快童话风光照配置与一键还原工具：
    /// - 首次应用前自动备份当前场景的全部光照与主光参数到 JSON（即便重启 Unity 也可一键 100% 还原）
    /// - 全程注册 Undo（也支持直接 Ctrl+Z 撤销）
    /// - 使用独立的新天空盒材质 Skybox_Fairytale.mat，不覆写项目原有的 Skybox.mat
    /// </summary>
    public static class GameSceneLightingTool
    {
        private const string FairytaleSkyboxFolder = "Assets/duuuMiniGame/Art/Materials";
        private const string FairytaleSkyboxPath = FairytaleSkyboxFolder + "/Skybox_Fairytale.mat";
        private const string BackupFolder = "Assets/duuuMiniGame/Data";
        private const string BackupJsonPath = BackupFolder + "/LightingBackup_Original.json";

        [Serializable]
        private class LightingBackupData
        {
            public bool fog;
            public FogMode fogMode;
            public Color fogColor;
            public float fogDensity;
            public float fogStartDistance;
            public float fogEndDistance;

            public AmbientMode ambientMode;
            public Color ambientSkyColor;
            public Color ambientEquatorColor;
            public Color ambientGroundColor;
            public float ambientIntensity;
            public float reflectionIntensity = 1f;

            public string skyboxAssetPath;
            public string sunLightName;
            public bool bakedGI;

            public bool hasDirectionalLight;
            public string directionalLightName;
            public Vector3 lightEulerAngles;
            public Color lightColor;
            public float lightIntensity;
            public LightShadows lightShadows;
            public float shadowStrength;
            public float shadowBias;
            public float shadowNormalBias;
            public LightmapBakeType lightmapBakeType;
        }

        [MenuItem("Tools/duuuMiniGame/场景工具/7. 应用明快童话风灯光与照明 (自动备份可还原)", priority = 30)]
        public static void ApplyFairytaleLighting()
        {
            var activeScene = SceneManager.GetActiveScene();
            Light dirLight = FindMainDirectionalLight();

            // 1. 若尚未备份，先保存一份原始光照配置快照
            if (!File.Exists(BackupJsonPath))
            {
                SaveBackup(dirLight);
            }

            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Apply Fairytale Lighting");

            // 2. 创建独立的明快童话风 Procedural Skybox（不修改原有的 Skybox.mat）
            Material fairytaleSkybox = CreateOrUpdateFairytaleSkybox();

            // 3. 记录 RenderSettings Undo 并设置明快童话风氛围
            var renderSettingsObj = GetRenderSettingsObject();
            if (renderSettingsObj != null)
                Undo.RecordObject(renderSettingsObj, "Apply Fairytale RenderSettings");

            if (fairytaleSkybox != null)
                RenderSettings.skybox = fairytaleSkybox;

            // 三色渐变环境光：晴空蓝 + 暖奶油 + 柔和淡紫灰暗部反光
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.58f, 0.78f, 0.98f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.95f, 0.90f, 0.82f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.46f, 0.44f, 0.58f, 1f);
            RenderSettings.ambientIntensity = 1.0f;
            RenderSettings.reflectionIntensity = 0.15f;

            // 清新远景线性雾（近处 45m 内完全清晰，远处浮空岛自然融入天空）
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.82f, 0.91f, 0.99f, 1f);
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = 165f;

            // 关闭未烘焙的 Baked GI，保持纯实时光照一致
            Lightmapping.bakedGI = false;

            // 4. 调整主太阳光（暖晴日白 + 通透柔和阴影 + 实时模式）
            if (dirLight != null)
            {
                Undo.RecordObject(dirLight, "Apply Fairytale Directional Light");
                Undo.RecordObject(dirLight.transform, "Apply Fairytale Light Rotation");

                dirLight.lightmapBakeType = LightmapBakeType.Realtime;
                dirLight.color = new Color(1.0f, 0.96f, 0.88f, 1f);
                dirLight.intensity = 1.05f;
                dirLight.shadows = LightShadows.Soft;
                dirLight.shadowStrength = 0.62f;
                dirLight.shadowBias = 0.04f;
                dirLight.shadowNormalBias = 0.35f;
                dirLight.transform.rotation = Quaternion.Euler(50f, -35f, 0f);

                RenderSettings.sun = dirLight;
                EditorUtility.SetDirty(dirLight);
            }

            Undo.CollapseUndoOperations(undoGroup);
            DynamicGI.UpdateEnvironment();
            EditorSceneManager.MarkSceneDirty(activeScene);

            Debug.Log("[GameSceneLighting] 已应用「明快童话风」灯光与照明！支持直接 Ctrl+Z 撤销，或随时点击菜单「8. 还原原始灯光与照明设置」恢复原样。");
        }

        [MenuItem("Tools/duuuMiniGame/场景工具/8. 还原原始灯光与照明设置", priority = 31)]
        public static void RestoreOriginalLighting()
        {
            if (!File.Exists(BackupJsonPath))
            {
                Debug.LogWarning($"[GameSceneLighting] 未找到原始备份文件：{BackupJsonPath}，无法还原。");
                return;
            }

            string json = File.ReadAllText(BackupJsonPath);
            LightingBackupData data = JsonUtility.FromJson<LightingBackupData>(json);
            if (data == null)
            {
                Debug.LogError("[GameSceneLighting] 备份文件解析失败。");
                return;
            }

            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Restore Original Lighting");

            var renderSettingsObj = GetRenderSettingsObject();
            if (renderSettingsObj != null)
                Undo.RecordObject(renderSettingsObj, "Restore Original RenderSettings");

            RenderSettings.fog = data.fog;
            RenderSettings.fogMode = data.fogMode;
            RenderSettings.fogColor = data.fogColor;
            RenderSettings.fogDensity = data.fogDensity;
            RenderSettings.fogStartDistance = data.fogStartDistance;
            RenderSettings.fogEndDistance = data.fogEndDistance;

            RenderSettings.ambientMode = data.ambientMode;
            RenderSettings.ambientSkyColor = data.ambientSkyColor;
            RenderSettings.ambientEquatorColor = data.ambientEquatorColor;
            RenderSettings.ambientGroundColor = data.ambientGroundColor;
            RenderSettings.ambientIntensity = data.ambientIntensity;
            RenderSettings.reflectionIntensity = data.reflectionIntensity;

            RenderSettings.skybox = !string.IsNullOrEmpty(data.skyboxAssetPath)
                ? AssetDatabase.LoadAssetAtPath<Material>(data.skyboxAssetPath)
                : null;

            Lightmapping.bakedGI = data.bakedGI;

            if (data.hasDirectionalLight)
            {
                Light dirLight = FindLightByNameOrDefault(data.directionalLightName);
                if (dirLight != null)
                {
                    Undo.RecordObject(dirLight, "Restore Original Directional Light");
                    Undo.RecordObject(dirLight.transform, "Restore Original Light Rotation");

                    dirLight.transform.eulerAngles = data.lightEulerAngles;
                    dirLight.color = data.lightColor;
                    dirLight.intensity = data.lightIntensity;
                    dirLight.shadows = data.lightShadows;
                    dirLight.shadowStrength = data.shadowStrength;
                    dirLight.shadowBias = data.shadowBias;
                    dirLight.shadowNormalBias = data.shadowNormalBias;
                    dirLight.lightmapBakeType = data.lightmapBakeType;
                    EditorUtility.SetDirty(dirLight);
                }
            }

            RenderSettings.sun = !string.IsNullOrEmpty(data.sunLightName)
                ? FindLightByNameOrDefault(data.sunLightName)
                : null;

            Undo.CollapseUndoOperations(undoGroup);
            DynamicGI.UpdateEnvironment();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

            Debug.Log("[GameSceneLighting] 已 100% 还原场景的原始灯光与照明设置！");
        }

        private static void SaveBackup(Light dirLight)
        {
            EnsureFolderExists(BackupFolder);

            var data = new LightingBackupData
            {
                fog = RenderSettings.fog,
                fogMode = RenderSettings.fogMode,
                fogColor = RenderSettings.fogColor,
                fogDensity = RenderSettings.fogDensity,
                fogStartDistance = RenderSettings.fogStartDistance,
                fogEndDistance = RenderSettings.fogEndDistance,

                ambientMode = RenderSettings.ambientMode,
                ambientSkyColor = RenderSettings.ambientSkyColor,
                ambientEquatorColor = RenderSettings.ambientEquatorColor,
                ambientGroundColor = RenderSettings.ambientGroundColor,
                ambientIntensity = RenderSettings.ambientIntensity,
                reflectionIntensity = RenderSettings.reflectionIntensity,

                skyboxAssetPath = RenderSettings.skybox != null ? AssetDatabase.GetAssetPath(RenderSettings.skybox) : string.Empty,
                sunLightName = RenderSettings.sun != null ? RenderSettings.sun.name : string.Empty,
                bakedGI = Lightmapping.bakedGI,

                hasDirectionalLight = dirLight != null,
                directionalLightName = dirLight != null ? dirLight.name : string.Empty,
                lightEulerAngles = dirLight != null ? dirLight.transform.eulerAngles : Vector3.zero,
                lightColor = dirLight != null ? dirLight.color : Color.white,
                lightIntensity = dirLight != null ? dirLight.intensity : 1f,
                lightShadows = dirLight != null ? dirLight.shadows : LightShadows.Soft,
                shadowStrength = dirLight != null ? dirLight.shadowStrength : 1f,
                shadowBias = dirLight != null ? dirLight.shadowBias : 0.05f,
                shadowNormalBias = dirLight != null ? dirLight.shadowNormalBias : 0.4f,
                lightmapBakeType = dirLight != null ? dirLight.lightmapBakeType : LightmapBakeType.Mixed
            };

            File.WriteAllText(BackupJsonPath, JsonUtility.ToJson(data, prettyPrint: true));
            AssetDatabase.Refresh();
            Debug.Log($"[GameSceneLighting] 已自动备份原始光照设置至：{BackupJsonPath}");
        }

        private static Material CreateOrUpdateFairytaleSkybox()
        {
            Shader proceduralShader = Shader.Find("Skybox/Procedural");
            if (proceduralShader == null)
            {
                Debug.LogWarning("[GameSceneLighting] 未找到 Skybox/Procedural Shader，保留原天空盒。");
                return RenderSettings.skybox;
            }

            EnsureFolderExists(FairytaleSkyboxFolder);

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(FairytaleSkyboxPath);
            if (mat == null)
            {
                mat = new Material(proceduralShader);
                AssetDatabase.CreateAsset(mat, FairytaleSkyboxPath);
            }
            else if (mat.shader != proceduralShader)
            {
                mat.shader = proceduralShader;
            }

            mat.SetFloat("_SunSize", 0.04f);
            mat.SetFloat("_SunSizeConvergence", 6f);
            mat.SetFloat("_AtmosphereThickness", 0.85f);
            mat.SetColor("_SkyTint", new Color(0.45f, 0.76f, 1.0f, 1.0f));
            mat.SetColor("_GroundColor", new Color(0.85f, 0.88f, 0.94f, 1.0f));
            mat.SetFloat("_Exposure", 1.15f);

            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        private static Light FindMainDirectionalLight()
        {
            if (RenderSettings.sun != null)
                return RenderSettings.sun;

            foreach (Light l in UnityEngine.Object.FindObjectsOfType<Light>())
            {
                if (l.type == LightType.Directional && l.gameObject.activeInHierarchy)
                    return l;
            }
            return null;
        }

        private static Light FindLightByNameOrDefault(string lightName)
        {
            if (!string.IsNullOrEmpty(lightName))
            {
                GameObject go = GameObject.Find(lightName);
                if (go != null && go.TryGetComponent(out Light found))
                    return found;
            }
            return FindMainDirectionalLight();
        }

        private static UnityEngine.Object GetRenderSettingsObject()
        {
            var method = typeof(RenderSettings).GetMethod(
                "GetRenderSettings",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            return method != null ? method.Invoke(null, null) as UnityEngine.Object : null;
        }

        private static void EnsureFolderExists(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
                return;

            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
