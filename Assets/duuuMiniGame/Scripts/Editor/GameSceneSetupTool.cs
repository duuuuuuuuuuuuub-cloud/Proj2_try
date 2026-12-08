using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DuuuMiniGame.CameraSystem;
using DuuuMiniGame.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DuuuMiniGame.EditorTools
{
    /// <summary>
    /// GameScene 一键场景配置工具：
    /// 1. 自动识别环境 Sprite 非透明区域，将 Pivot 精准移至可见主体底部中心，并自动补偿 Prefab 与场景位置（防穿模/漂移）
    /// 2. 开启木桥 FBX Generate Colliders，并补齐场景内缺失碰撞器的 3D 地形/岩石/水面与 2D 收集物/树木（3D Collider）
    /// 3. 为场景内所有立式 2D SpriteRenderer 挂载 SpriteBillboard，并自动过滤/移除平铺物体（如荷叶、水面贴图）的 Billboard
    /// 4. 为摄像机挂载 DontStarveCameraController 并自动绑定玩家
    /// </summary>
    public static class GameSceneSetupTool
    {
        private const string BridgeFbxPath = "Assets/Plugins/Low Poly Floating Islands/bridge-woodenlow-poly/source/SM_Wooden_Bridge_01.fbx";
        private const string MagmaPrefabPath = "Assets/duuuMiniGame/Prefabs/Scene Prefabs/magma_scene.prefab";
        private const string ScenePrefabsFolder = "Assets/duuuMiniGame/Prefabs/Scene Prefabs";
        private const string PlayerPrefabPath = "Assets/duuuMiniGame/Prefabs/Player.prefab";
        private const string EnvironmentImagesFolder = "Assets/duuuMiniGame/Art/Images/environment";
        private const string CutoutShaderName = "duuuMiniGame/URP/Sprite Cutout (ZWrite On)";
        private const string CutoutMaterialFolder = "Assets/duuuMiniGame/Art/Materials";
        private const string CutoutMaterialPath = CutoutMaterialFolder + "/M_SpriteCutout_URP.mat";

        private static readonly string[] CollectibleKeywords = { "gold", "crystal", "boneknife", "brain", "coin", "collect", "item" };
        private static readonly string[] ObstacleSpriteKeywords = { "tree", "tentacle", "rock", "pillar", "cactus", "trunk", "ufo", "hand" };
        private static readonly string[] FlatSpriteKeywords = { "lotusleaf", "ground", "floor", "water", "carpet", "shadow", "puddle", "road", "path", "rug" };
        // 装饰性低矮软植物关键词（不加实心 MeshCollider，防止玩家移动卡脚）
        private static readonly string[] SoftVegetationKeywords =
        {
            "fern", "vine", "creeper", "bush", "grass", "flower", "plant", "weed",
            "moss", "reed", "ivy", "shrub", "lily", "mushroom", "leaf", "leaves",
            "foliage", "clover", "twig", "herb"
        };

        private const byte AlphaThreshold = 12;

        [MenuItem("Tools/duuuMiniGame/场景工具/一键配置当前场景 (修正Pivot + 碰撞器 + 2D朝向 + 饥荒摄像机)", priority = 1)]
        public static void RunAllSceneSetup()
        {
            FixEnvironmentSpritePivotsAndCompensate();
            FixCollidersInCurrentScene();
            RemoveDuplicateCollidersInCurrentScene();
            AddBillboardsToAllSprites();
            SetupDontStarveCamera();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[GameSceneSetup] 全部配置完成，请记得按 Ctrl+S 保存当前场景！");
        }

        [MenuItem("Tools/duuuMiniGame/场景工具/1. 修正环境 Sprite Pivot 到可见主体底部中心 (自动补偿位置)", priority = 20)]
        public static void FixEnvironmentSpritePivotsAndCompensate()
        {
            if (!AssetDatabase.IsValidFolder(EnvironmentImagesFolder))
            {
                Debug.LogWarning($"[GameSceneSetup] 未找到目录：{EnvironmentImagesFolder}");
                return;
            }

            // key = (assetPath, spriteName), value = 局部坐标系位移补偿 deltaLocal（米）
            var spriteDeltaMap = new Dictionary<string, Vector3>(StringComparer.Ordinal);
            var texturesToUpdate = new List<PendingTexturePivotUpdate>();

            string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { EnvironmentImagesFolder });
            foreach (string guid in texGuids)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null || importer.textureType != TextureImporterType.Sprite)
                    continue;
                if (importer.spriteImportMode == SpriteImportMode.None)
                    continue;

                byte[] rawBytes;
                try
                {
                    rawBytes = File.ReadAllBytes(assetPath);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[GameSceneSetup] 读取贴图失败：{assetPath} ({ex.Message})");
                    continue;
                }

                Texture2D rawTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    if (!rawTex.LoadImage(rawBytes))
                        continue;

                    int texW = rawTex.width;
                    int texH = rawTex.height;
                    Color32[] pixels = rawTex.GetPixels32();

                    Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(assetPath).OfType<Sprite>().ToArray();
                    if (sprites.Length == 0)
                        continue;

                    var pending = new PendingTexturePivotUpdate
                    {
                        AssetPath = assetPath,
                        ImportMode = importer.spriteImportMode,
                        SpriteNewPivots = new Dictionary<string, Vector2>(StringComparer.Ordinal)
                    };

                    foreach (Sprite sp in sprites)
                    {
                        Rect rect = sp.rect;
                        // 若导入设置因 maxTextureSize 缩放了贴图，按比例映射到原图像素坐标
                        float scaleX = sp.texture != null && sp.texture.width > 0 ? (float)texW / sp.texture.width : 1f;
                        float scaleY = sp.texture != null && sp.texture.height > 0 ? (float)texH / sp.texture.height : 1f;

                        int rxMin = Mathf.Clamp(Mathf.FloorToInt(rect.xMin * scaleX), 0, texW - 1);
                        int rxMax = Mathf.Clamp(Mathf.CeilToInt(rect.xMax * scaleX) - 1, 0, texW - 1);
                        int ryMin = Mathf.Clamp(Mathf.FloorToInt(rect.yMin * scaleY), 0, texH - 1);
                        int ryMax = Mathf.Clamp(Mathf.CeilToInt(rect.yMax * scaleY) - 1, 0, texH - 1);

                        if (!TryFindAlphaBounds(pixels, texW, rxMin, rxMax, ryMin, ryMax, out int minX, out int maxX, out int minY))
                            continue;

                        float rectW = Mathf.Max(1f, rxMax - rxMin + 1);
                        float rectH = Mathf.Max(1f, ryMax - ryMin + 1);

                        float newPivotNormX = Mathf.Clamp01(((minX + maxX + 1) * 0.5f - rxMin) / rectW);
                        float newPivotNormY = Mathf.Clamp01((minY - ryMin) / rectH);
                        Vector2 newPivotNorm = new Vector2(newPivotNormX, newPivotNormY);

                        // 用当前 Sprite 的像素坐标系计算精确位移（幂等：差值小于 0.5 像素则跳过）
                        Vector2 oldPivotPx = sp.pivot;
                        Vector2 newPivotPx = new Vector2(newPivotNorm.x * rect.width, newPivotNorm.y * rect.height);
                        Vector2 deltaPx = newPivotPx - oldPivotPx;

                        if (deltaPx.sqrMagnitude < 0.25f)
                            continue;

                        float ppu = Mathf.Max(0.0001f, sp.pixelsPerUnit);
                        Vector3 deltaLocal = new Vector3(deltaPx.x / ppu, deltaPx.y / ppu, 0f);

                        pending.SpriteNewPivots[sp.name] = newPivotNorm;
                        spriteDeltaMap[BuildSpriteKey(assetPath, sp.name)] = deltaLocal;
                    }

                    if (pending.SpriteNewPivots.Count > 0)
                    {
                        texturesToUpdate.Add(pending);
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(rawTex);
                }
            }

            if (texturesToUpdate.Count == 0)
            {
                Debug.Log("[GameSceneSetup] 所有环境 Sprite 的 Pivot 已位于可见主体底部中心，无需修改。");
                return;
            }

            // Step 1: 批量写入新的 Pivot 并重新导入
            var factory = new SpriteDataProviderFactories();
            factory.Init();

            int updatedSpriteCount = 0;
            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (var item in texturesToUpdate)
                {
                    var importer = AssetImporter.GetAtPath(item.AssetPath) as TextureImporter;
                    if (importer == null)
                        continue;

                    if (item.ImportMode == SpriteImportMode.Single)
                    {
                        Vector2 newPivot = item.SpriteNewPivots.Values.First();
                        var texSettings = new TextureImporterSettings();
                        importer.ReadTextureSettings(texSettings);
                        texSettings.spriteAlignment = (int)SpriteAlignment.Custom;
                        texSettings.spritePivot = newPivot;
                        importer.SetTextureSettings(texSettings);
                    }

                    var dataProvider = factory.GetSpriteEditorDataProviderFromObject(importer);
                    if (dataProvider != null)
                    {
                        dataProvider.InitSpriteEditorDataProvider();
                        var rects = dataProvider.GetSpriteRects();
                        if (rects != null && rects.Length > 0)
                        {
                            bool changed = false;
                            for (int i = 0; i < rects.Length; i++)
                            {
                                if (item.ImportMode == SpriteImportMode.Single && rects.Length == 1)
                                {
                                    rects[i].alignment = SpriteAlignment.Custom;
                                    rects[i].pivot = item.SpriteNewPivots.Values.First();
                                    changed = true;
                                    updatedSpriteCount++;
                                }
                                else if (item.SpriteNewPivots.TryGetValue(rects[i].name, out Vector2 normPivot))
                                {
                                    rects[i].alignment = SpriteAlignment.Custom;
                                    rects[i].pivot = normPivot;
                                    changed = true;
                                    updatedSpriteCount++;
                                }
                            }

                            if (changed)
                            {
                                dataProvider.SetSpriteRects(rects);
                                dataProvider.Apply();
                            }
                        }
                        else if (item.ImportMode == SpriteImportMode.Single)
                        {
                            updatedSpriteCount++;
                        }
                    }

                    importer.SaveAndReimport();
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            // Step 2: 补偿 Scene Prefabs 内部已摆放的 Sprite 位置
            int compensatedInPrefabs = CompensatePrefabs(spriteDeltaMap);

            // Step 3: 补偿当前打开场景中的 Sprite 位置（自动跳过已从 Prefab 继承位置的未覆盖子物体，防止重复偏移）
            int compensatedInScene = CompensateActiveScene(spriteDeltaMap);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log(
                $"[GameSceneSetup] 环境 Sprite Pivot 修正完成：共修正 {texturesToUpdate.Count} 张贴图 / {updatedSpriteCount} 个 Sprite，" +
                $"已自动补偿位置（Prefab 内 {compensatedInPrefabs} 个，当前场景 {compensatedInScene} 个）。");
        }

        [MenuItem("Tools/duuuMiniGame/场景工具/2. 补齐木桥与场景 3D/2D 碰撞器", priority = 21)]
        public static void FixCollidersInCurrentScene()
        {
            EnableFbxColliders(BridgeFbxPath);
            FixPrefabMeshColliders(MagmaPrefabPath);

            var activeScene = SceneManager.GetActiveScene();
            var player = UnityEngine.Object.FindObjectOfType<Player>();
            Transform playerRoot = player != null ? player.transform : null;

            int addedMeshColliders = 0;
            int addedWaterColliders = 0;
            int addedCollectibleTriggers = 0;
            int addedTreeColliders = 0;

            foreach (GameObject root in activeScene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(includeInactive: false))
                {
                    if (playerRoot != null && t.IsChildOf(playerRoot))
                        continue;

                    GameObject go = t.gameObject;
                    string lowerName = go.name.ToLowerInvariant();

                    if (go.GetComponent<Collider>() != null)
                        continue;

                    // 3D Mesh 物体
                    var meshFilter = go.GetComponent<MeshFilter>();
                    var meshRenderer = go.GetComponent<MeshRenderer>();
                    if (meshFilter != null && meshRenderer != null && meshFilter.sharedMesh != null)
                    {
                        // 跳过低矮装饰植物（蕨类、藤蔓、草丛等），避免玩家移动卡脚
                        if (IsSoftVegetationMesh(lowerName))
                            continue;

                        if (lowerName.Contains("water"))
                        {
                            // BoxCollider 不支持负缩放，负缩放水面改用 convex MeshCollider (Trigger)
                            if (HasNegativeScale(go.transform))
                            {
                                var mc = Undo.AddComponent<MeshCollider>(go);
                                mc.sharedMesh = meshFilter.sharedMesh;
                                mc.convex = true;
                                mc.isTrigger = true;
                            }
                            else
                            {
                                var box = Undo.AddComponent<BoxCollider>(go);
                                box.isTrigger = true;
                            }
                            addedWaterColliders++;
                        }
                        else
                        {
                            var meshCol = Undo.AddComponent<MeshCollider>(go);
                            meshCol.sharedMesh = meshFilter.sharedMesh;
                            addedMeshColliders++;
                        }
                        continue;
                    }

                    // 2D Sprite 物体（玩家为 3D Rigidbody，必须使用 3D Collider）
                    var sr = go.GetComponent<SpriteRenderer>();
                    if (sr != null)
                    {
                        if (IsFlatSprite(sr))
                            continue;

                        if (ContainsAny(lowerName, CollectibleKeywords))
                        {
                            var sphere = Undo.AddComponent<SphereCollider>(go);
                            sphere.isTrigger = true;
                            FitSphereToSprite(sphere, sr);
                            addedCollectibleTriggers++;
                        }
                        else if (ContainsAny(lowerName, ObstacleSpriteKeywords))
                        {
                            var capsule = Undo.AddComponent<CapsuleCollider>(go);
                            capsule.isTrigger = false;
                            FitTrunkCapsuleToSprite(capsule, sr);
                            addedTreeColliders++;
                        }
                    }
                }
            }

            EditorSceneManager.MarkSceneDirty(activeScene);
            Debug.Log(
                $"[GameSceneSetup] 碰撞器补齐完成：" +
                $"3D MeshCollider +{addedMeshColliders}，水面 Trigger +{addedWaterColliders}，" +
                $"2D 收集物 3D Trigger +{addedCollectibleTriggers}，2D 树木/障碍 3D CapsuleCollider +{addedTreeColliders}。");
        }

        [MenuItem("Tools/duuuMiniGame/场景工具/3. 为立式 2D Sprite 挂载 SpriteBillboard (自动过滤平铺物体)", priority = 22)]
        public static void AddBillboardsToAllSprites()
        {
            var activeScene = SceneManager.GetActiveScene();
            int addedCount = 0;
            int removedFlatCount = 0;

            foreach (GameObject root in activeScene.GetRootGameObjects())
            {
                foreach (SpriteRenderer sr in root.GetComponentsInChildren<SpriteRenderer>(includeInactive: true))
                {
                    var existing = sr.GetComponent<SpriteBillboard>();

                    if (IsFlatSprite(sr))
                    {
                        if (existing != null)
                        {
                            Undo.DestroyObjectImmediate(existing);
                            removedFlatCount++;
                        }
                        continue;
                    }

                    if (existing == null)
                    {
                        var bb = Undo.AddComponent<SpriteBillboard>(sr.gameObject);
                        bb.lockYAxis = true;
                        addedCount++;
                    }
                }
            }

            EditorSceneManager.MarkSceneDirty(activeScene);
            Debug.Log(
                $"[GameSceneSetup] SpriteBillboard 处理完成：新增挂载 {addedCount} 个立式 2D Sprite，" +
                $"已过滤/移除 {removedFlatCount} 个平铺物体（如荷叶/地面贴图）的 Billboard。");
        }

        [MenuItem("Tools/duuuMiniGame/场景工具/4. 为摄像机挂载饥荒式 Q/E 旋转控制器", priority = 23)]
        public static void SetupDontStarveCamera()
        {
            var activeScene = SceneManager.GetActiveScene();
            var player = UnityEngine.Object.FindObjectOfType<Player>();

            GameObject camHost = GameObject.Find("PlayerFollowCamera");
            if (camHost == null && Camera.main != null)
                camHost = Camera.main.gameObject;

            if (camHost == null)
            {
                Debug.LogWarning("[GameSceneSetup] 未在当前场景找到 PlayerFollowCamera 或 MainCamera。");
                return;
            }

            var controller = camHost.GetComponent<DontStarveCameraController>();
            if (controller == null)
            {
                controller = Undo.AddComponent<DontStarveCameraController>(camHost);
            }

            if (player != null)
            {
                Undo.RecordObject(controller, "Assign Camera Target");
                controller.target = player.transform;
                EditorUtility.SetDirty(controller);
            }

            EditorSceneManager.MarkSceneDirty(activeScene);
            Debug.Log($"[GameSceneSetup] 已在 \"{camHost.name}\" 上配置 DontStarveCameraController（Q/E 每次平滑旋转 45°）。");
        }

        [MenuItem("Tools/duuuMiniGame/场景工具/5. 创建并应用 URP 2D Cutout (ZWrite On) 材质到 Player", priority = 24)]
        public static void CreateAndApplySpriteCutoutMaterial()
        {
            Shader shader = Shader.Find(CutoutShaderName);
            if (shader == null)
            {
                Debug.LogError($"[GameSceneSetup] 未找到 Shader \"{CutoutShaderName}\"，请确认 SpriteCutout_URP.shader 已成功编译。");
                return;
            }

            EnsureFolderExists(CutoutMaterialFolder);

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(CutoutMaterialPath);
            if (mat == null)
            {
                mat = new Material(shader);
                mat.SetColor("_Color", Color.white);
                mat.SetFloat("_Cutoff", 0.5f);
                AssetDatabase.CreateAsset(mat, CutoutMaterialPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
                EditorUtility.SetDirty(mat);
            }

            // 1. 应用到 Player.prefab
            if (!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(PlayerPrefabPath)))
            {
                GameObject prefabRoot = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
                if (prefabRoot != null)
                {
                    try
                    {
                        var sr = prefabRoot.GetComponent<SpriteRenderer>();
                        if (sr != null)
                        {
                            sr.sharedMaterial = mat;
                            PrefabUtility.SaveAsPrefabAsset(prefabRoot, PlayerPrefabPath);
                        }
                    }
                    finally
                    {
                        PrefabUtility.UnloadPrefabContents(prefabRoot);
                    }
                }
            }

            // 2. 同步应用到当前场景中的 Player 实例
            var player = UnityEngine.Object.FindObjectOfType<Player>();
            if (player != null)
            {
                var sr = player.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    Undo.RecordObject(sr, "Assign Sprite Cutout Material");
                    sr.sharedMaterial = mat;
                    EditorUtility.SetDirty(sr);
                }
            }

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorGUIUtility.PingObject(mat);
            Debug.Log($"[GameSceneSetup] 已创建并应用 URP 2D Cutout (ZWrite On) 材质：{CutoutMaterialPath}");
        }

        [MenuItem("Tools/duuuMiniGame/场景工具/6. 清理当前场景重复与负缩放碰撞器", priority = 25)]
        public static void RemoveDuplicateCollidersInCurrentScene()
        {
            var activeScene = SceneManager.GetActiveScene();
            int removedCount = 0;
            int fixedNegativeBoxCount = 0;
            int affectedObjects = 0;

            foreach (GameObject root in activeScene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(includeInactive: true))
                {
                    // 修复带负缩放的 BoxCollider（如 LowPolyWaterv2），替换为 convex MeshCollider 消除 Unity 警告
                    if (HasNegativeScale(t))
                    {
                        var badBox = t.GetComponent<BoxCollider>();
                        if (badBox != null)
                        {
                            bool wasTrigger = badBox.isTrigger;
                            var mf = t.GetComponent<MeshFilter>();
                            Undo.DestroyObjectImmediate(badBox);
                            if (mf != null && mf.sharedMesh != null && t.GetComponent<MeshCollider>() == null)
                            {
                                var mc = Undo.AddComponent<MeshCollider>(t.gameObject);
                                mc.sharedMesh = mf.sharedMesh;
                                mc.convex = true;
                                mc.isTrigger = wasTrigger;
                            }
                            fixedNegativeBoxCount++;
                            affectedObjects++;
                        }
                    }

                    Collider[] colliders = t.GetComponents<Collider>();
                    if (colliders.Length <= 1)
                        continue;

                    // 按碰撞器类型分组（如多个 MeshCollider、多个 BoxCollider 等）
                    var byType = colliders.GroupBy(c => c.GetType());
                    bool objectCleaned = false;

                    foreach (var group in byType)
                    {
                        var list = group.ToList();
                        if (list.Count <= 1)
                            continue;

                        // 优先保留 Prefab / FBX 原生自带的碰撞器，优先删除场景中叠加添加的重复覆盖项
                        list.Sort((a, b) =>
                        {
                            bool aAdded = PrefabUtility.IsAddedComponentOverride(a);
                            bool bAdded = PrefabUtility.IsAddedComponentOverride(b);
                            return aAdded.CompareTo(bAdded); // false(原生) 排前面，true(覆盖新增) 排后面
                        });

                        // 对 MeshCollider 仅去重相同 sharedMesh 的项；其他基础碰撞体若为新增覆盖或完全重复则只保留第一个
                        var keptMeshes = new HashSet<Mesh>();
                        bool keptNonMesh = false;

                        for (int i = 0; i < list.Count; i++)
                        {
                            Collider col = list[i];
                            bool isDuplicate = false;

                            if (col is MeshCollider mc)
                            {
                                if (keptMeshes.Contains(mc.sharedMesh))
                                {
                                    isDuplicate = true;
                                }
                                else
                                {
                                    keptMeshes.Add(mc.sharedMesh);
                                }
                            }
                            else
                            {
                                if (keptNonMesh && PrefabUtility.IsAddedComponentOverride(col))
                                {
                                    isDuplicate = true;
                                }
                                else if (!keptNonMesh)
                                {
                                    keptNonMesh = true;
                                }
                            }

                            if (isDuplicate)
                            {
                                Undo.DestroyObjectImmediate(col);
                                removedCount++;
                                objectCleaned = true;
                            }
                        }
                    }

                    if (objectCleaned)
                        affectedObjects++;
                }
            }

            if (removedCount > 0 || fixedNegativeBoxCount > 0)
            {
                EditorSceneManager.MarkSceneDirty(activeScene);
            }

            Debug.Log($"[GameSceneSetup] 碰撞器清理完成：移除重复碰撞器 {removedCount} 个，修复负缩放 BoxCollider {fixedNegativeBoxCount} 个（共影响 {affectedObjects} 个物体，支持 Ctrl+Z 撤销）。");
        }

        private static bool HasNegativeScale(Transform t)
        {
            Vector3 s = t.lossyScale;
            return s.x < 0f || s.y < 0f || s.z < 0f;
        }

        [MenuItem("Tools/duuuMiniGame/场景工具/13. 清理植被防卡脚碰撞器 & 添加池塘鱼游动 & 修正Plane朝向", priority = 48)]
        public static void PolishVegetationFishAndPlanes()
        {
            var activeScene = SceneManager.GetActiveScene();
            int vegRemoved = 0;
            int vegDisabled = 0;
            int fishConfigured = 0;
            int planeFixed = 0;

            // 先定位 pool_scene 里的水面 LowPolyWaterv2
            Renderer poolWater = FindPoolSceneWater(activeScene);

            foreach (GameObject root in activeScene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(includeInactive: true))
                {
                    GameObject go = t.gameObject;
                    string lowerName = go.name.ToLowerInvariant();

                    // 1. 清理/禁用所有装饰性低矮植物（如 Vegetation_Fern_01 / Vegetation_Vine_Creeper_01 等）的 MeshCollider
                    if (IsSoftVegetationMesh(lowerName))
                    {
                        foreach (Collider col in go.GetComponents<Collider>())
                        {
                            if (PrefabUtility.IsAddedComponentOverride(col) || !PrefabUtility.IsPartOfPrefabInstance(col))
                            {
                                Undo.DestroyObjectImmediate(col);
                                vegRemoved++;
                            }
                            else if (col.enabled)
                            {
                                Undo.RecordObject(col, "Disable Soft Vegetation Collider");
                                col.enabled = false;
                                EditorUtility.SetDirty(col);
                                vegDisabled++;
                            }
                        }
                    }

                    // 2. 为 pool_scene 下的鱼（Animal_Fish_*）挂载 FishSwimController 并绑定水域 LowPolyWaterv2
                    if (lowerName.Contains("animal_fish"))
                    {
                        var swim = go.GetComponent<FishSwimController>();
                        if (swim == null)
                            swim = Undo.AddComponent<FishSwimController>(go);

                        Undo.RecordObject(swim, "Configure FishSwimController");
                        if (swim.waterBoundsRenderer == null && poolWater != null)
                            swim.waterBoundsRenderer = poolWater;
                        EditorUtility.SetDirty(swim);
                        fishConfigured++;
                    }

                    // 3. 修正挂在 Unity Plane 上的 SpriteBillboard 朝向模式
                    var bb = go.GetComponent<SpriteBillboard>();
                    var mf = go.GetComponent<MeshFilter>();
                    if (bb != null && mf != null && mf.sharedMesh != null &&
                        mf.sharedMesh.name.IndexOf("Plane", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Undo.RecordObject(bb, "Set Plane Billboard Mode");
                        bb.axisMode = BillboardAxisMode.UnityPlane;
                        EditorUtility.SetDirty(bb);
                        planeFixed++;
                    }
                }
            }

            EditorSceneManager.MarkSceneDirty(activeScene);
            Debug.Log(
                $"[GameSceneSetup] 场景细节优化完成：\n" +
                $"  - 装饰植被碰撞器：移除 {vegRemoved} 个、禁用 Prefab 原生 {vegDisabled} 个（不再卡脚）；\n" +
                $"  - 池塘鱼游动：已为 {fishConfigured} 条鱼配置 FishSwimController（水域：{(poolWater != null ? poolWater.name : "运行时自动查找")}）；\n" +
                $"  - Plane Billboard：已修正 {planeFixed} 个 Plane 为 UnityPlane 模式。\n" +
                "请按 Ctrl+S 保存场景（均支持 Ctrl+Z 撤销）。");
        }

        private static bool IsSoftVegetationMesh(string lowerName)
        {
            // 保护地形/地面/桥/树木主干，避免误判（例如 Terrain_Plateau_Grass_01 是地形块，不是软草！）
            if (lowerName.Contains("terrain") || lowerName.Contains("plateau") ||
                lowerName.Contains("ground") || lowerName.Contains("bridge") ||
                lowerName.Contains("base") || lowerName.Contains("landscape") ||
                lowerName.Contains("stairs") || lowerName.Contains("cliff") ||
                lowerName.Contains("rock"))
            {
                return false;
            }

            if (lowerName.StartsWith("vegetation_") && !lowerName.Contains("tree"))
                return true;

            return ContainsAny(lowerName, SoftVegetationKeywords);
        }

        private static Renderer FindPoolSceneWater(Scene activeScene)
        {
            foreach (GameObject root in activeScene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(includeInactive: true))
                {
                    if (t.name.IndexOf("pool_scene", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                        {
                            if (r.gameObject.name.IndexOf("LowPolyWater", System.StringComparison.OrdinalIgnoreCase) >= 0)
                                return r;
                        }
                    }
                }
            }
            return null;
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

        private static int CompensatePrefabs(Dictionary<string, Vector3> spriteDeltaMap)
        {
            if (!AssetDatabase.IsValidFolder(ScenePrefabsFolder))
                return 0;

            int compensatedCount = 0;
            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { ScenePrefabsFolder });

            foreach (string guid in prefabGuids)
            {
                string prefabPath = AssetDatabase.GUIDToAssetPath(guid);
                GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
                if (root == null)
                    continue;

                bool modified = false;
                try
                {
                    foreach (SpriteRenderer sr in root.GetComponentsInChildren<SpriteRenderer>(includeInactive: true))
                    {
                        if (TryGetDeltaForRenderer(sr, spriteDeltaMap, out Vector3 deltaLocal))
                        {
                            ApplyLocalPositionCompensation(sr, deltaLocal, recordUndo: false);
                            modified = true;
                            compensatedCount++;
                        }
                    }

                    if (modified)
                    {
                        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return compensatedCount;
        }

        private static int CompensateActiveScene(Dictionary<string, Vector3> spriteDeltaMap)
        {
            var activeScene = SceneManager.GetActiveScene();
            int compensatedCount = 0;

            foreach (GameObject root in activeScene.GetRootGameObjects())
            {
                foreach (SpriteRenderer sr in root.GetComponentsInChildren<SpriteRenderer>(includeInactive: true))
                {
                    if (!TryGetDeltaForRenderer(sr, spriteDeltaMap, out Vector3 deltaLocal))
                        continue;

                    // 若该物体属于 Scene Prefabs 的实例且未在场景中覆盖 localPosition，则已从 Prefab 自动继承，避免重复补偿
                    if (IsInheritedFromCompensatedPrefab(sr.transform))
                        continue;

                    ApplyLocalPositionCompensation(sr, deltaLocal, recordUndo: true);
                    compensatedCount++;
                }
            }

            return compensatedCount;
        }

        private static bool IsInheritedFromCompensatedPrefab(Transform t)
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(t))
                return false;

            string prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t);
            if (string.IsNullOrEmpty(prefabPath) || !prefabPath.StartsWith(ScenePrefabsFolder, StringComparison.OrdinalIgnoreCase))
                return false;

            // 检查场景实例是否覆盖了该 Transform 的 m_LocalPosition
            var nearestRoot = PrefabUtility.GetNearestPrefabInstanceRoot(t);
            var mods = PrefabUtility.GetPropertyModifications(nearestRoot);
            if (mods == null)
                return true;

            var sourceTransform = PrefabUtility.GetCorrespondingObjectFromSource(t);
            foreach (var mod in mods)
            {
                if (mod.target == sourceTransform &&
                    mod.propertyPath.StartsWith("m_LocalPosition", StringComparison.Ordinal))
                {
                    return false; // 场景实例有独立位置覆盖，需要单独补偿
                }
            }

            return true;
        }

        private static bool TryGetDeltaForRenderer(SpriteRenderer sr, Dictionary<string, Vector3> spriteDeltaMap, out Vector3 deltaLocal)
        {
            deltaLocal = Vector3.zero;
            if (sr == null || sr.sprite == null)
                return false;

            string path = AssetDatabase.GetAssetPath(sr.sprite);
            if (string.IsNullOrEmpty(path))
                return false;

            return spriteDeltaMap.TryGetValue(BuildSpriteKey(path, sr.sprite.name), out deltaLocal);
        }

        private static void ApplyLocalPositionCompensation(SpriteRenderer sr, Vector3 deltaLocal, bool recordUndo)
        {
            Transform t = sr.transform;
            Vector3 adjustedDelta = new Vector3(
                sr.flipX ? -deltaLocal.x : deltaLocal.x,
                sr.flipY ? -deltaLocal.y : deltaLocal.y,
                deltaLocal.z);

            Vector3 parentSpaceOffset = t.localRotation * Vector3.Scale(t.localScale, adjustedDelta);

            if (recordUndo)
                Undo.RecordObject(t, "Compensate Sprite Pivot Position");

            t.localPosition += parentSpaceOffset;
            EditorUtility.SetDirty(t);

            // 若同物体上已有 3D 基础碰撞体，同步偏移 center 保持碰撞区对齐
            var box = sr.GetComponent<BoxCollider>();
            if (box != null)
            {
                if (recordUndo) Undo.RecordObject(box, "Compensate BoxCollider Center");
                box.center -= adjustedDelta;
            }

            var sphere = sr.GetComponent<SphereCollider>();
            if (sphere != null)
            {
                if (recordUndo) Undo.RecordObject(sphere, "Compensate SphereCollider Center");
                sphere.center -= adjustedDelta;
            }

            var capsule = sr.GetComponent<CapsuleCollider>();
            if (capsule != null)
            {
                if (recordUndo) Undo.RecordObject(capsule, "Compensate CapsuleCollider Center");
                capsule.center -= adjustedDelta;
            }
        }

        private static bool TryFindAlphaBounds(
            Color32[] pixels, int texWidth,
            int rxMin, int rxMax, int ryMin, int ryMax,
            out int minX, out int maxX, out int minY)
        {
            minX = int.MaxValue;
            maxX = int.MinValue;
            minY = int.MaxValue;
            bool found = false;

            for (int y = ryMin; y <= ryMax; y++)
            {
                int rowOffset = y * texWidth;
                for (int x = rxMin; x <= rxMax; x++)
                {
                    if (pixels[rowOffset + x].a > AlphaThreshold)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        found = true;
                    }
                }
            }

            return found;
        }

        private static bool IsFlatSprite(SpriteRenderer sr)
        {
            if (sr == null)
                return false;

            string lowerName = sr.gameObject.name.ToLowerInvariant();
            if (ContainsAny(lowerName, FlatSpriteKeywords))
                return true;

            // 几何姿态判定：如果 Sprite 被放平（倾斜超过约 45°），视为平铺物体
            float uprightDot = Mathf.Abs(Vector3.Dot(sr.transform.up, Vector3.up));
            return uprightDot < 0.7f;
        }

        private static string BuildSpriteKey(string assetPath, string spriteName) => $"{assetPath}::{spriteName}";

        private static void EnableFbxColliders(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
            if (importer == null)
                return;

            if (!importer.addCollider)
            {
                importer.addCollider = true;
                importer.SaveAndReimport();
                Debug.Log($"[GameSceneSetup] 已开启木桥 FBX 的 Generate Colliders：{assetPath}");
            }
        }

        private static void FixPrefabMeshColliders(string prefabPath)
        {
            if (string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(prefabPath)))
                return;

            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);
            if (prefabRoot == null)
                return;

            int added = 0;
            try
            {
                foreach (MeshFilter mf in prefabRoot.GetComponentsInChildren<MeshFilter>(includeInactive: true))
                {
                    if (mf.sharedMesh != null && mf.GetComponent<MeshRenderer>() != null && mf.GetComponent<Collider>() == null)
                    {
                        var mc = mf.gameObject.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                        added++;
                    }
                }

                if (added > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(prefabRoot, prefabPath);
                    Debug.Log($"[GameSceneSetup] 已为 Prefab {prefabPath} 补齐 {added} 个 MeshCollider。");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        private static void FitSphereToSprite(SphereCollider sphere, SpriteRenderer sr)
        {
            if (sr.sprite == null)
            {
                sphere.radius = 0.5f;
                return;
            }

            Bounds localBounds = sr.sprite.bounds;
            sphere.center = localBounds.center;
            sphere.radius = Mathf.Clamp(Mathf.Max(localBounds.extents.x, localBounds.extents.y) * 0.8f, 0.25f, 1.5f);
        }

        private static void FitTrunkCapsuleToSprite(CapsuleCollider capsule, SpriteRenderer sr)
        {
            if (sr.sprite == null)
            {
                capsule.radius = 0.35f;
                capsule.height = 1.5f;
                capsule.center = new Vector3(0f, 0.75f, 0f);
                return;
            }

            Bounds localBounds = sr.sprite.bounds;
            float radius = Mathf.Clamp(localBounds.extents.x * 0.35f, 0.2f, 1.2f);
            float height = Mathf.Max(localBounds.size.y * 0.8f, radius * 2f);
            capsule.radius = radius;
            capsule.height = height;
            capsule.center = new Vector3(localBounds.center.x, localBounds.min.y + height * 0.5f, 0f);
        }

        private static bool ContainsAny(string text, string[] keywords)
        {
            for (int i = 0; i < keywords.Length; i++)
            {
                if (text.Contains(keywords[i]))
                    return true;
            }
            return false;
        }

        private class PendingTexturePivotUpdate
        {
            public string AssetPath;
            public SpriteImportMode ImportMode;
            public Dictionary<string, Vector2> SpriteNewPivots;
        }
    }
}
