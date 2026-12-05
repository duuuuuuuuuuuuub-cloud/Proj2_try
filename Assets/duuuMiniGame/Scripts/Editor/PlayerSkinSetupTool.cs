// [UNITY-SKILL:SPRITEATLAS]
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DuuuMiniGame.Skin;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.U2D;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.U2D;
using Object = UnityEngine.Object;

namespace DuuuMiniGame.EditorTools
{
    /// <summary>
    /// 角色多皮肤一键配置工具：
    /// 1. 批量将 character_idle / character_run 下的所有 Sprite Pivot 设置为 Bottom Center (0.5, 0)
    /// 2. 自动扫描并生成/更新所有 CharacterSkinData 与 CharacterSkinDatabase
    /// 3. 启用 SpritePacker V2 并创建/更新 PlayerSkins.spriteatlasv2（同时在打包前自动校检）
    /// </summary>
    public class PlayerSkinSetupTool : IPreprocessBuildWithReport
    {
        private const string PlayerArtRoot = "Assets/duuuMiniGame/Art/Images/player";
        private const string IdleFolder = PlayerArtRoot + "/character_idle";
        private const string RunFolder = PlayerArtRoot + "/character_run";
        private const string SkinDataFolder = "Assets/duuuMiniGame/Data/PlayerSkins";
        private const string DatabaseAssetPath = SkinDataFolder + "/PlayerSkinDatabase.asset";
        private const string AtlasAssetPath = PlayerArtRoot + "/PlayerSkins.spriteatlasv2";

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            EnsurePlayerSkinSpriteAtlas(logVerbose: false);
        }

        [MenuItem("Tools/duuuMiniGame/一键配置角色皮肤 (Pivot + SO + Atlas)", priority = 1)]
        public static void RunAllSetup()
        {
            SetAllPlayerPivotsToBottomCenter();
            GenerateSkinDatabaseAndAssets();
            EnsurePlayerSkinSpriteAtlas(logVerbose: true);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[PlayerSkinSetup] 全部配置完成：Pivot 已改为 Bottom Center，皮肤数据与 SpriteAtlas V2 已生成。");
        }

        [MenuItem("Tools/duuuMiniGame/1. 批量设置角色 Pivot 为 Bottom Center (0.5, 0)", priority = 20)]
        public static void SetAllPlayerPivotsToBottomCenter()
        {
            string[] folders = { IdleFolder, RunFolder };
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", folders);

            var factory = new SpriteDataProviderFactories();
            factory.Init();

            int updatedTextures = 0;
            int updatedSprites = 0;

            try
            {
                AssetDatabase.StartAssetEditing();

                foreach (string guid in guids)
                {
                    string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                    var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                    if (importer == null)
                        continue;

                    // 同步 TextureImporter 默认对齐方式，便于后续重新切片保持一致
                    var texSettings = new TextureImporterSettings();
                    importer.ReadTextureSettings(texSettings);
                    texSettings.spriteAlignment = (int)SpriteAlignment.BottomCenter;
                    texSettings.spritePivot = new Vector2(0.5f, 0f);
                    importer.SetTextureSettings(texSettings);

                    var dataProvider = factory.GetSpriteEditorDataProviderFromObject(importer);
                    if (dataProvider == null)
                    {
                        Debug.LogWarning($"[PlayerSkinSetup] 无法获取 SpriteDataProvider，跳过：{assetPath}");
                        continue;
                    }

                    dataProvider.InitSpriteEditorDataProvider();
                    var rects = dataProvider.GetSpriteRects();

                    if (rects != null && rects.Length > 0)
                    {
                        for (int i = 0; i < rects.Length; i++)
                        {
                            rects[i].alignment = SpriteAlignment.BottomCenter;
                            rects[i].pivot = new Vector2(0.5f, 0f);
                        }

                        dataProvider.SetSpriteRects(rects);
                        dataProvider.Apply();
                        updatedSprites += rects.Length;
                    }

                    importer.SaveAndReimport();
                    updatedTextures++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            Debug.Log($"[PlayerSkinSetup] Pivot 更新完成：共处理 {updatedTextures} 张贴图、{updatedSprites} 个 Sprite 切片 -> Bottom Center (0.5, 0)。");
        }

        [MenuItem("Tools/duuuMiniGame/2. 自动生成或更新皮肤 ScriptableObject 与数据库", priority = 21)]
        public static void GenerateSkinDatabaseAndAssets()
        {
            EnsureFolderExists(SkinDataFolder);

            var idleMap = CollectTextureSpritesByName(IdleFolder);
            var runMap = CollectTextureSpritesByName(RunFolder);

            var allSkinIds = idleMap.Keys
                .Union(runMap.Keys, StringComparer.OrdinalIgnoreCase)
                .OrderBy(NaturalSortKey)
                .ToList();

            if (allSkinIds.Count == 0)
            {
                Debug.LogWarning($"[PlayerSkinSetup] 未在 {IdleFolder} 或 {RunFolder} 中找到任何角色贴图。");
                return;
            }

            var database = AssetDatabase.LoadAssetAtPath<CharacterSkinDatabase>(DatabaseAssetPath);
            if (database == null)
            {
                database = ScriptableObject.CreateInstance<CharacterSkinDatabase>();
                AssetDatabase.CreateAsset(database, DatabaseAssetPath);
            }

            database.skins.Clear();

            foreach (string skinId in allSkinIds)
            {
                string safeFileName = SanitizeFileName(skinId);
                string skinAssetPath = $"{SkinDataFolder}/Skin_{safeFileName}.asset";

                var skinData = AssetDatabase.LoadAssetAtPath<CharacterSkinData>(skinAssetPath);
                if (skinData == null)
                {
                    skinData = ScriptableObject.CreateInstance<CharacterSkinData>();
                    skinData.skinId = skinId;
                    skinData.displayName = $"Skin {skinId}";
                    AssetDatabase.CreateAsset(skinData, skinAssetPath);
                }
                else
                {
                    skinData.skinId = skinId;
                    if (string.IsNullOrEmpty(skinData.displayName))
                        skinData.displayName = $"Skin {skinId}";
                }

                skinData.idleFrames = idleMap.TryGetValue(skinId, out var idleSprites) ? idleSprites : Array.Empty<Sprite>();
                skinData.runFrames = runMap.TryGetValue(skinId, out var runSprites) ? runSprites : Array.Empty<Sprite>();

                EditorUtility.SetDirty(skinData);
                database.skins.Add(skinData);

                if (skinData.idleFrames.Length == 0 || skinData.runFrames.Length == 0)
                {
                    Debug.LogWarning($"[PlayerSkinSetup] 皮肤 \"{skinId}\" 缺少动作帧：Idle={skinData.idleFrames.Length}, Run={skinData.runFrames.Length}");
                }
                else if (skinData.idleFrames.Length != 4 || skinData.runFrames.Length != 4)
                {
                    Debug.Log($"[PlayerSkinSetup] 提示：皮肤 \"{skinId}\" 帧数为 Idle={skinData.idleFrames.Length}, Run={skinData.runFrames.Length}（方案 A 已自动兼容不同帧数）。");
                }
            }

            database.RebuildCache();
            EditorUtility.SetDirty(database);
            AssetDatabase.SaveAssets();

            Debug.Log($"[PlayerSkinSetup] 已生成/更新 {database.skins.Count} 套角色皮肤资产，数据库路径：{DatabaseAssetPath}");
        }

        [MenuItem("Tools/duuuMiniGame/3. 创建或更新角色皮肤 SpriteAtlas (V2)", priority = 22)]
        public static void CreateOrUpdateSpriteAtlasMenu()
        {
            EnsurePlayerSkinSpriteAtlas(logVerbose: true);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        public static void EnsurePlayerSkinSpriteAtlas(bool logVerbose)
        {
            // Step 1: 启用 Sprite Packer V2 并读回确认（Disabled 会导致 Atlas 不打包）
            if (EditorSettings.spritePackerMode == SpritePackerMode.Disabled ||
                EditorSettings.spritePackerMode == SpritePackerMode.BuildTimeOnlyAtlas ||
                EditorSettings.spritePackerMode == SpritePackerMode.AlwaysOnAtlas)
            {
                EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;
            }

            SpritePackerMode currentMode = EditorSettings.spritePackerMode;
            if (currentMode == SpritePackerMode.Disabled)
            {
                Debug.LogError("[PlayerSkinSetup] SpritePackerMode 仍为 Disabled，请检查 Project Settings > Editor > Sprite Packer。");
                return;
            }

            // Step 2: 仅添加 Assets 目录下的角色皮肤文件夹到 SpriteAtlasAsset (V2)
            Object idleFolderObj = AssetDatabase.LoadAssetAtPath<Object>(IdleFolder);
            Object runFolderObj = AssetDatabase.LoadAssetAtPath<Object>(RunFolder);

            var packables = new List<Object>();
            if (idleFolderObj != null) packables.Add(idleFolderObj);
            if (runFolderObj != null) packables.Add(runFolderObj);

            if (packables.Count == 0)
            {
                Debug.LogWarning($"[PlayerSkinSetup] 未找到 {IdleFolder} 或 {RunFolder}，跳过 SpriteAtlas 创建。");
                return;
            }

            // Two-step V2 pattern: Create/Save SpriteAtlasAsset -> Import -> Configure via SpriteAtlasImporter
            SpriteAtlasAsset atlasAsset = new SpriteAtlasAsset();
            atlasAsset.Add(packables.ToArray());

            SpriteAtlasAsset.Save(atlasAsset, AtlasAssetPath);
            AssetDatabase.ImportAsset(AtlasAssetPath, ImportAssetOptions.ForceUpdate);

            // Step 3: 通过 SpriteAtlasImporter 配置打包与贴图参数
            var importer = AssetImporter.GetAtPath(AtlasAssetPath) as SpriteAtlasImporter;
            if (importer == null)
            {
                Debug.LogError($"[PlayerSkinSetup] 无法获取 SpriteAtlasImporter：{AtlasAssetPath}");
                return;
            }

            importer.includeInBuild = true;

            var packingSettings = importer.packingSettings;
            packingSettings.padding = 2;
            packingSettings.enableTightPacking = true;
            packingSettings.enableRotation = false;
            packingSettings.enableAlphaDilation = false;
            importer.packingSettings = packingSettings;

            var textureSettings = importer.textureSettings;
            textureSettings.readable = false;
            textureSettings.generateMipMaps = false;
            textureSettings.sRGB = true;
            textureSettings.filterMode = FilterMode.Point;
            importer.textureSettings = textureSettings;

            importer.SaveAndReimport();

            if (logVerbose)
            {
                Debug.Log($"[PlayerSkinSetup] SpriteAtlas V2 已更新：{AtlasAssetPath}（SpritePackerMode = {currentMode}）");
            }
        }

        private static Dictionary<string, Sprite[]> CollectTextureSpritesByName(string folderPath)
        {
            var result = new Dictionary<string, Sprite[]>(StringComparer.OrdinalIgnoreCase);
            if (!AssetDatabase.IsValidFolder(folderPath))
                return result;

            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folderPath });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string skinId = Path.GetFileNameWithoutExtension(path);

                Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(path)
                    .OfType<Sprite>()
                    .OrderBy(s => NaturalSortKey(s.name))
                    .ToArray();

                result[skinId] = sprites;
            }

            return result;
        }

        private static string NaturalSortKey(string input)
        {
            return Regex.Replace(input ?? string.Empty, @"\d+", m => m.Value.PadLeft(8, '0'));
        }

        private static string SanitizeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name.Replace('(', '_').Replace(')', '_').TrimEnd('_');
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
