using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.U2D;
using UnityEngine;

namespace DuuuMiniGame.EditorTools
{
    /// <summary>
    /// 面向 Cloudflare Pages 的 Unity 2022.3 WebGL 一键优化与构建后处理工具：
    /// 1. 应用 WebGL PlayerSettings / QualitySettings / GraphicsSettings Shader Stripping
    /// 2. 一键压缩场景贴图、SpriteAtlas 与 Polyworks 合并模型（控制单文件体积在 Cloudflare Pages 25 MiB 限制内）
    /// 3. 构建 WebGL 时自动应用 DiskSizeLTO、生成 Cloudflare Pages _headers 并检查单文件是否超过 25 MiB
    /// </summary>
    public class WebGLCloudflareOptimizer : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        private const string PlayerAtlasPath = "Assets/duuuMiniGame/Art/Images/player/PlayerSkins.spriteatlasv2";
        private const string ArtImagesRoot = "Assets/duuuMiniGame/Art/Images";
        private const string PolyworksDemoMeshesRoot = "Assets/Plugins/Off Axis Studios/Polyworks/Demos/DemoMeshes";
        private const string ResponsiveTemplate = "PROJECT:CloudflareResponsive";
        private const long CloudflarePagesFileLimitBytes = 25L * 1024L * 1024L;

        public int callbackOrder => 10;

        [MenuItem("Tools/duuuMiniGame/WebGL/1. 一键应用 Cloudflare WebGL 项目设置", priority = 100)]
        public static void ApplyWebGLProjectSettings()
        {
            var target = NamedBuildTarget.WebGL;

            // 1. 分辨率与自适应网页模板
            PlayerSettings.defaultWebScreenWidth = 1280;
            PlayerSettings.defaultWebScreenHeight = 720;
            if (AssetDatabase.IsValidFolder("Assets/WebGLTemplates/CloudflareResponsive"))
            {
                PlayerSettings.WebGL.template = ResponsiveTemplate;
            }
            else
            {
                PlayerSettings.WebGL.template = "APPLICATION:Minimal";
            }

            // 2. 压缩、缓存、异常与内存（默认 Brotli + Decompression Fallback，免响应头坑且保持最小文件体积）
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;
            PlayerSettings.WebGL.initialMemorySize = 128;
            PlayerSettings.WebGL.maximumMemorySize = 2048;
            PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;

            // 3. 代码与网格裁剪
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.stripUnusedMeshComponents = true;
            PlayerSettings.SetManagedStrippingLevel(target, ManagedStrippingLevel.Medium);
            PlayerSettings.SetIl2CppCodeGeneration(target, Il2CppCodeGeneration.OptimizeSize);
            PlayerSettings.SetApiCompatibilityLevel(target, ApiCompatibilityLevel.NET_Standard);

#if UNITY_WEBGL
            UnityEditor.WebGL.UserBuildSettings.codeOptimization =
                UnityEditor.WebGL.WasmCodeOptimization.DiskSizeLTO;
            string codeOptText = UnityEditor.WebGL.UserBuildSettings.codeOptimization.ToString();
#else
            string codeOptText = "(尚未切换到 WebGL 平台，切到 WebGL 后打包前会自动设为 DiskSizeLTO)";
#endif

            // 4. QualitySettings：WebGL 默认改为 Medium (2)，并关闭 Medium 档 VSync 以由浏览器控帧
            ApplyWebGLQualitySettings();

            // 5. GraphicsSettings：开启 Shader 变体自动裁剪
            ApplyShaderStrippingSettings();

            // 持久化保存到 ProjectSettings/*.asset
            AssetDatabase.SaveAssets();

            Debug.Log(
                "[WebGLCloudflareOptimizer] Cloudflare WebGL 项目设置已应用并保存：\n"
                + $"  resolution = {PlayerSettings.defaultWebScreenWidth}x{PlayerSettings.defaultWebScreenHeight}, template = {PlayerSettings.WebGL.template}\n"
                + $"  compressionFormat = {PlayerSettings.WebGL.compressionFormat}, decompressionFallback = {PlayerSettings.WebGL.decompressionFallback}\n"
                + $"  exceptionSupport = {PlayerSettings.WebGL.exceptionSupport}, debugSymbolMode = {PlayerSettings.WebGL.debugSymbolMode}\n"
                + $"  dataCaching = {PlayerSettings.WebGL.dataCaching}, memory = {PlayerSettings.WebGL.initialMemorySize}MB..{PlayerSettings.WebGL.maximumMemorySize}MB ({PlayerSettings.WebGL.memoryGrowthMode})\n"
                + $"  stripEngineCode = {PlayerSettings.stripEngineCode}, stripUnusedMeshComponents = {PlayerSettings.stripUnusedMeshComponents}\n"
                + $"  managedStrippingLevel(WebGL) = {PlayerSettings.GetManagedStrippingLevel(target)}, il2cppCodeGeneration(WebGL) = {PlayerSettings.GetIl2CppCodeGeneration(target)}\n"
                + $"  apiCompatibilityLevel(WebGL) = {PlayerSettings.GetApiCompatibilityLevel(target)}\n"
                + $"  codeOptimization = {codeOptText}\n"
                + "  QualitySettings(WebGL) = Medium (vSyncCount=0, shadows=HardOnly); GraphicsSettings Shader Stripping = Automatic/StripUnused/StripAll");
        }

        [MenuItem("Tools/duuuMiniGame/WebGL/2. 压缩场景贴图与模型（瘦身适配 25MB 限制）", priority = 101)]
        public static void OptimizeAssetsForWebGL()
        {
            int updatedTextures = 0;
            int updatedModels = 0;
            bool atlasUpdated = false;

            try
            {
                AssetDatabase.StartAssetEditing();

                // 1. 角色像素图集：WebGL 启用压缩但不开 Crunch（避免像素边缘伪影）
                var atlasImporter = AssetImporter.GetAtPath(PlayerAtlasPath) as SpriteAtlasImporter;
                if (atlasImporter != null)
                {
                    var webSettings = atlasImporter.GetPlatformSettings("WebGL");
                    webSettings.name = "WebGL";
                    webSettings.overridden = true;
                    webSettings.maxTextureSize = 2048;
                    webSettings.textureCompression = TextureImporterCompression.Compressed;
                    webSettings.crunchedCompression = false;
                    webSettings.compressionQuality = 75;
                    atlasImporter.SetPlatformSettings(webSettings);
                    atlasImporter.SaveAndReimport();
                    atlasUpdated = true;
                }

                // 2. duuuMiniGame 图片：添加 WebGL 平台覆盖（角色像素图不开 Crunch，环境/UI 大图开 Crunch 75）
                if (AssetDatabase.IsValidFolder(ArtImagesRoot))
                {
                    string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { ArtImagesRoot });
                    foreach (string guid in texGuids)
                    {
                        string path = AssetDatabase.GUIDToAssetPath(guid);
                        var texImporter = AssetImporter.GetAtPath(path) as TextureImporter;
                        if (texImporter == null)
                            continue;

                        bool isPixelCharacter = path.Contains("/player/character_");
                        var webSettings = texImporter.GetPlatformTextureSettings("WebGL");
                        webSettings.name = "WebGL";
                        if (isPixelCharacter)
                        {
                            // 角色序列帧已打入 PlayerSkins.spriteatlasv2，源贴图必须保持未压缩，仅由图集在 WebGL 端统一压缩
                            webSettings.overridden = false;
                            texImporter.ClearPlatformTextureSettings("WebGL");
                        }
                        else
                        {
                            webSettings.overridden = true;
                            webSettings.maxTextureSize = 1024;
                            webSettings.textureCompression = TextureImporterCompression.Compressed;
                            webSettings.crunchedCompression = true;
                            webSettings.compressionQuality = 75;
                            texImporter.SetPlatformTextureSettings(webSettings);
                        }

                        texImporter.SaveAndReimport();
                        updatedTextures++;
                    }
                }

                // 3. Polyworks 合并模型：关闭 Read/Write 并开启 Medium 网格压缩，大幅缩小 .data 与 WASM 堆内存
                if (AssetDatabase.IsValidFolder(PolyworksDemoMeshesRoot))
                {
                    string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { PolyworksDemoMeshesRoot });
                    foreach (string guid in modelGuids)
                    {
                        string path = AssetDatabase.GUIDToAssetPath(guid);
                        var modelImporter = AssetImporter.GetAtPath(path) as ModelImporter;
                        if (modelImporter == null)
                            continue;

                        bool changed = false;
                        if (modelImporter.isReadable)
                        {
                            modelImporter.isReadable = false;
                            changed = true;
                        }
                        if (modelImporter.meshCompression == ModelImporterMeshCompression.Off)
                        {
                            modelImporter.meshCompression = ModelImporterMeshCompression.Medium;
                            changed = true;
                        }

                        if (changed)
                        {
                            modelImporter.SaveAndReimport();
                            updatedModels++;
                        }
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.SaveAssets();
            Debug.Log(
                $"[WebGLCloudflareOptimizer] 资源瘦身完成：SpriteAtlas更新={atlasUpdated}，WebGL贴图覆盖={updatedTextures}张，模型压缩/关ReadWrite={updatedModels}个。");
        }

        [MenuItem("Tools/duuuMiniGame/WebGL/切换压缩模式（Fallback 免配置 ↔ 原生 Brotli + _headers）", priority = 120)]
        public static void ToggleDecompressionFallback()
        {
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.decompressionFallback = !PlayerSettings.WebGL.decompressionFallback;
            AssetDatabase.SaveAssets();

            string mode = PlayerSettings.WebGL.decompressionFallback
                ? "Brotli + Decompression Fallback = On（.unityweb，零响应头配置，Cloudflare Pages 开箱即用）"
                : "原生 Brotli + Decompression Fallback = Off（.br，打包后会自动生成 Cloudflare Pages _headers）";
            Debug.Log($"[WebGLCloudflareOptimizer] 当前压缩模式：{mode}");
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.WebGL)
                return;

#if UNITY_WEBGL
            if (UnityEditor.WebGL.UserBuildSettings.codeOptimization != UnityEditor.WebGL.WasmCodeOptimization.DiskSizeLTO)
            {
                UnityEditor.WebGL.UserBuildSettings.codeOptimization =
                    UnityEditor.WebGL.WasmCodeOptimization.DiskSizeLTO;
                Debug.Log("[WebGLCloudflareOptimizer] 已自动将 WebGL Code Optimization 设为 DiskSizeLTO。");
            }
#endif
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.WebGL)
                return;

            string outputDir = report.summary.outputPath;
            if (string.IsNullOrEmpty(outputDir) || !Directory.Exists(outputDir))
                return;

            WriteCloudflareHeaders(outputDir);
            CheckCloudflareFileSizeLimit(outputDir);
        }

        private static void ApplyWebGLQualitySettings()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (assets == null || assets.Length == 0)
                return;

            var so = new SerializedObject(assets[0]);

            // 1. 将 WebGL 默认质量档位设为 2 (Medium)
            SerializedProperty perPlatform = so.FindProperty("m_PerPlatformDefaultQuality");
            if (perPlatform != null && perPlatform.isArray)
            {
                for (int i = 0; i < perPlatform.arraySize; i++)
                {
                    SerializedProperty entry = perPlatform.GetArrayElementAtIndex(i);
                    SerializedProperty key = entry.FindPropertyRelative("first");
                    SerializedProperty val = entry.FindPropertyRelative("second");
                    if (key != null && val != null && key.stringValue == "WebGL")
                    {
                        val.intValue = 2; // Medium
                        break;
                    }
                }
            }

            // 2. 将 Medium (index 2) 的 vSyncCount 设为 0（WebGL 由浏览器 requestAnimationFrame 控帧）
            SerializedProperty levels = so.FindProperty("m_QualitySettings");
            if (levels != null && levels.isArray && levels.arraySize > 2)
            {
                SerializedProperty medium = levels.GetArrayElementAtIndex(2);
                SerializedProperty vsync = medium.FindPropertyRelative("vSyncCount");
                if (vsync != null) vsync.intValue = 0;

                SerializedProperty rtProbes = medium.FindPropertyRelative("realtimeReflectionProbes");
                if (rtProbes != null)
                {
                    if (rtProbes.propertyType == SerializedPropertyType.Boolean)
                        rtProbes.boolValue = false;
                    else
                        rtProbes.intValue = 0;
                }
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ApplyShaderStrippingSettings()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (assets == null || assets.Length == 0)
                return;

            var so = new SerializedObject(assets[0]);
            SetIntProp(so, "m_LightmapStripping", 1);   // Automatic
            SetIntProp(so, "m_FogStripping", 1);        // Automatic
            SetIntProp(so, "m_InstancingStripping", 1); // Strip Unused
            SetIntProp(so, "m_BrgStripping", 2);        // Strip All
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetIntProp(SerializedObject so, string propName, int value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
                prop.intValue = value;
        }

        private static void WriteCloudflareHeaders(string outputDir)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Auto-generated by WebGLCloudflareOptimizer for Cloudflare Pages");

            if (!PlayerSettings.WebGL.decompressionFallback &&
                PlayerSettings.WebGL.compressionFormat == WebGLCompressionFormat.Brotli)
            {
                sb.AppendLine("/Build/*.wasm.br");
                sb.AppendLine("  Content-Type: application/wasm");
                sb.AppendLine("  Content-Encoding: br");
                sb.AppendLine("  Cache-Control: public, max-age=31536000, immutable");
                sb.AppendLine();
                sb.AppendLine("/Build/*.framework.js.br");
                sb.AppendLine("  Content-Type: application/javascript; charset=utf-8");
                sb.AppendLine("  Content-Encoding: br");
                sb.AppendLine("  Cache-Control: public, max-age=31536000, immutable");
                sb.AppendLine();
                sb.AppendLine("/Build/*.data.br");
                sb.AppendLine("  Content-Type: application/octet-stream");
                sb.AppendLine("  Content-Encoding: br");
                sb.AppendLine("  Cache-Control: public, max-age=31536000, immutable");
                sb.AppendLine();
                sb.AppendLine("/Build/*.symbols.json.br");
                sb.AppendLine("  Content-Type: application/json; charset=utf-8");
                sb.AppendLine("  Content-Encoding: br");
                sb.AppendLine();
                sb.AppendLine("/Build/*.loader.js");
                sb.AppendLine("  Content-Type: application/javascript; charset=utf-8");
            }
            else if (!PlayerSettings.WebGL.decompressionFallback &&
                     PlayerSettings.WebGL.compressionFormat == WebGLCompressionFormat.Gzip)
            {
                sb.AppendLine("/Build/*.wasm.gz");
                sb.AppendLine("  Content-Type: application/wasm");
                sb.AppendLine("  Content-Encoding: gzip");
                sb.AppendLine("  Cache-Control: public, max-age=31536000, immutable");
                sb.AppendLine();
                sb.AppendLine("/Build/*.framework.js.gz");
                sb.AppendLine("  Content-Type: application/javascript; charset=utf-8");
                sb.AppendLine("  Content-Encoding: gzip");
                sb.AppendLine("  Cache-Control: public, max-age=31536000, immutable");
                sb.AppendLine();
                sb.AppendLine("/Build/*.data.gz");
                sb.AppendLine("  Content-Type: application/octet-stream");
                sb.AppendLine("  Content-Encoding: gzip");
                sb.AppendLine("  Cache-Control: public, max-age=31536000, immutable");
                sb.AppendLine();
                sb.AppendLine("/Build/*.loader.js");
                sb.AppendLine("  Content-Type: application/javascript; charset=utf-8");
            }
            else
            {
                // Decompression Fallback (.unityweb) 或无压缩模式：不写 Content-Encoding，避免二次解压冲突
                sb.AppendLine("/Build/*.wasm");
                sb.AppendLine("  Content-Type: application/wasm");
                sb.AppendLine();
                sb.AppendLine("/Build/*.loader.js");
                sb.AppendLine("  Content-Type: application/javascript; charset=utf-8");
                sb.AppendLine();
                sb.AppendLine("/Build/*.unityweb");
                sb.AppendLine("  Cache-Control: public, max-age=31536000, immutable");
            }

            string headersPath = Path.Combine(outputDir, "_headers");
            File.WriteAllText(headersPath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            Debug.Log($"[WebGLCloudflareOptimizer] 已自动生成 Cloudflare Pages 响应头配置：{headersPath}");
        }

        private static void CheckCloudflareFileSizeLimit(string outputDir)
        {
            string buildDir = Path.Combine(outputDir, "Build");
            if (!Directory.Exists(buildDir))
                return;

            var summary = new StringBuilder("[WebGLCloudflareOptimizer] WebGL 构建产物大小检查（Cloudflare Pages 单文件上限 25 MiB）：\n");
            bool hasOverLimit = false;

            foreach (string file in Directory.GetFiles(buildDir))
            {
                var info = new FileInfo(file);
                double mb = info.Length / (1024.0 * 1024.0);
                bool over = info.Length > CloudflarePagesFileLimitBytes;
                if (over) hasOverLimit = true;
                summary.AppendLine($"  {(over ? "[超限!]" : "[OK]")} {info.Name} : {mb:F2} MiB");
            }

            if (hasOverLimit)
            {
                summary.AppendLine("检测到单个文件超过 25 MiB！请先执行菜单「Tools/duuuMiniGame/WebGL/2. 压缩场景贴图与模型」，或改用 Cloudflare R2 / 拆分未使用岛屿网格后再部署到 Cloudflare Pages。");
                Debug.LogError(summary.ToString());
            }
            else
            {
                Debug.Log(summary.ToString());
            }
        }
    }
}
