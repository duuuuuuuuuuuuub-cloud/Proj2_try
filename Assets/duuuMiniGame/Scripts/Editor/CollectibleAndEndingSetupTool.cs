using System.Collections.Generic;
using DuuuMiniGame.CameraSystem;
using DuuuMiniGame.Collectibles;
using DuuuMiniGame.Ending;
using DuuuMiniGame.SkinWheel;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DuuuMiniGame.EditorTools
{
    /// <summary>
    /// 增量一键搭建工具（保留你现有的像素风金色罗盘 UI 不破坏）：
    /// 1. 在 SkinWheelCanvas/SkinWheelPanel 左侧添加 8 种收集物品的竖向 Scroll View
    /// 2. 将 Select (ConfirmButton) 与 Close (CloseButton) 调整至右下角上下排列
    /// 3. 在 8 个外岛分别生成 IslandDropSource 收集掉落源物体（自动读取 SkinWheelConfig 的 8 个掉落图标）
    /// 4. 为 UFO 挂载 UfoTakeoffAnimator，并配置 EndingSequenceController 与全屏黑屏遮罩 EndingFadeOverlay
    /// </summary>
    public static class CollectibleAndEndingSetupTool
    {
        private const string ConfigAssetPath = "Assets/duuuMiniGame/Data/SkinWheelConfig.asset";
        private const string CutoutMatPath = "Assets/duuuMiniGame/Art/Materials/M_SpriteCutout_URP.mat";

        [MenuItem("Tools/duuuMiniGame/场景工具/11. 一键搭建收集物品ScrollView、8岛掉落源与UFO修复结局", priority = 46)]
        public static void SetupCollectiblesAndEnding()
        {
            var activeScene = SceneManager.GetActiveScene();
            var wheelConfig = AssetDatabase.LoadAssetAtPath<SkinWheelConfig>(ConfigAssetPath);
            if (wheelConfig == null)
            {
                Debug.LogError($"[CollectibleSetup] 未找到 {ConfigAssetPath}，请先执行菜单 9。");
                return;
            }

            // 1. 创建或更新 CollectibleManager
            CollectibleManager collectibleManager = Object.FindObjectOfType<CollectibleManager>();
            if (collectibleManager == null)
            {
                GameObject mgrGo = new GameObject("CollectibleManager");
                Undo.RegisterCreatedObjectUndo(mgrGo, "Create CollectibleManager");
                collectibleManager = mgrGo.AddComponent<CollectibleManager>();
            }
            Undo.RecordObject(collectibleManager, "Configure CollectibleManager");
            collectibleManager.wheelConfig = wheelConfig;
            EditorUtility.SetDirty(collectibleManager);

            // 2. 在现有 SkinWheelPanel 左侧添加 CollectiblesScrollView，并将 Select / Close 移至右下角上下排列
            var panelView = Object.FindObjectOfType<SkinWheelPanelView>(includeInactive: true);
            Canvas wheelCanvas = panelView != null ? panelView.GetComponentInParent<Canvas>(true) : null;
            EndingFadeView endingFadeView = null;

            if (panelView != null)
            {
                CollectibleScrollView scrollView = EnsureLeftCollectibleScrollView(panelView.transform);
                MoveButtonsToBottomRight(panelView.transform);

                RepairFusionAnimator fusionAnim = panelView.GetComponent<RepairFusionAnimator>();
                if (fusionAnim == null)
                    fusionAnim = Undo.AddComponent<RepairFusionAnimator>(panelView.gameObject);

                // 绑定到 SkinWheelPanelView
                var panelSo = new SerializedObject(panelView);
                panelSo.FindProperty("collectibleScrollView").objectReferenceValue = scrollView;
                panelSo.FindProperty("repairFusionAnimator").objectReferenceValue = fusionAnim;
                panelSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(panelView);

                // 在 SkinWheelCanvas 最顶层创建黑屏结束遮罩
                if (wheelCanvas != null)
                {
                    endingFadeView = EnsureEndingFadeOverlay(wheelCanvas.transform);
                }
            }
            else
            {
                Debug.LogWarning("[CollectibleSetup] 未在场景中找到 SkinWheelPanelView，跳过 UI 搭建。");
            }

            // 3. 扫描当前场景中所有 Tag 为 collect（兼容 collet）的物体并挂载 IslandDropSource
            int dropSourceCount = ConfigureCollectTaggedDropSources(wheelConfig);

            // 4. 为 UFO 挂载 UfoTakeoffAnimator 并配置 EndingSequenceController
            UfoTakeoffAnimator ufoAnimator = SetupUfoAnimator();
            EndingSequenceController endingController = Object.FindObjectOfType<EndingSequenceController>();
            if (endingController == null)
            {
                GameObject endGo = new GameObject("EndingSequenceController");
                Undo.RegisterCreatedObjectUndo(endGo, "Create EndingSequenceController");
                endingController = endGo.AddComponent<EndingSequenceController>();
            }

            Undo.RecordObject(endingController, "Wire EndingSequenceController");
            endingController.ufoAnimator = ufoAnimator;
            endingController.cameraController = Object.FindObjectOfType<DontStarveCameraController>();
            endingController.endingFadeView = endingFadeView;
            endingController.player = Object.FindObjectOfType<Player>();
            EditorUtility.SetDirty(endingController);

            // 5. 自动回连到 SkinWheelController
            var wheelController = Object.FindObjectOfType<SkinWheelController>();
            if (wheelController != null)
            {
                Undo.RecordObject(wheelController, "Wire Collectible & Ending to SkinWheelController");
                wheelController.collectibleManager = collectibleManager;
                wheelController.endingSequenceController = endingController;
                EditorUtility.SetDirty(wheelController);
            }

            EditorSceneManager.MarkSceneDirty(activeScene);
            Debug.Log(
                $"[CollectibleSetup] 搭建完成！\n" +
                $"1) 已在 SkinWheelPanel 左侧添加 8 物品 Scroll View，并将 Select / Close 移至右下角上下排列；\n" +
                $"2) 已为场景中 {dropSourceCount} 个 Tag=collect 的岛屿景物挂载并配置 IslandDropSource；\n" +
                $"3) 已为 UFO 绑定 UfoTakeoffAnimator 与黑屏结束遮罩；\n" +
                "4) 请按 Ctrl+S 保存场景。");
        }

        [MenuItem("Tools/duuuMiniGame/场景工具/12. 重新扫描 Tag=collect 物体并配置岛屿掉落源", priority = 47)]
        public static void ReconfigureCollectTaggedDropSourcesMenu()
        {
            var wheelConfig = AssetDatabase.LoadAssetAtPath<SkinWheelConfig>(ConfigAssetPath);
            if (wheelConfig == null)
            {
                Debug.LogError($"[CollectibleSetup] 未找到 {ConfigAssetPath}，请先执行菜单 9。");
                return;
            }

            int count = ConfigureCollectTaggedDropSources(wheelConfig);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"[CollectibleSetup] 已完成 Tag=collect 掉落源重新配置，共配置 {count} 个物体！请按 Ctrl+S 保存场景。");
        }

        private static CollectibleScrollView EnsureLeftCollectibleScrollView(Transform panelTransform)
        {
            var existing = panelTransform.GetComponentInChildren<CollectibleScrollView>(true);
            if (existing != null)
                return existing;

            Font defaultFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (defaultFont == null)
                defaultFont = Resources.GetBuiltinResource<Font>("Arial.ttf");

            // 左侧收集栏根容器（宽 210，贴左侧留边距）
            GameObject rootGo = new GameObject("CollectiblesScrollView", typeof(RectTransform), typeof(Image), typeof(CollectibleScrollView));
            Undo.RegisterCreatedObjectUndo(rootGo, "Create CollectiblesScrollView");
            rootGo.transform.SetParent(panelTransform, false);

            var rootRt = rootGo.GetComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0f, 0f);
            rootRt.anchorMax = new Vector2(0f, 1f);
            rootRt.pivot = new Vector2(0f, 0.5f);
            rootRt.anchoredPosition = new Vector2(36f, 0f);
            rootRt.sizeDelta = new Vector2(210f, -96f); // 上下各留 48px 边距

            var rootBg = rootGo.GetComponent<Image>();
            rootBg.color = new Color(0.08f, 0.08f, 0.1f, 0.72f);

            // 顶部进度文字（如 "0 / 8"）
            GameObject headerGo = new GameObject("ProgressText", typeof(RectTransform), typeof(Text));
            headerGo.transform.SetParent(rootGo.transform, false);
            var headerRt = headerGo.GetComponent<RectTransform>();
            headerRt.anchorMin = new Vector2(0f, 1f);
            headerRt.anchorMax = new Vector2(1f, 1f);
            headerRt.pivot = new Vector2(0.5f, 1f);
            headerRt.anchoredPosition = new Vector2(0f, -12f);
            headerRt.sizeDelta = new Vector2(-16f, 40f);
            var progressTxt = headerGo.GetComponent<Text>();
            progressTxt.text = "0 / 8";
            progressTxt.font = defaultFont;
            progressTxt.fontSize = 26;
            progressTxt.fontStyle = FontStyle.Bold;
            progressTxt.alignment = TextAnchor.MiddleCenter;
            progressTxt.color = new Color(1f, 0.92f, 0.65f, 1f);

            // ScrollRect 容器
            GameObject scrollGo = new GameObject("ScrollArea", typeof(RectTransform), typeof(ScrollRect));
            scrollGo.transform.SetParent(rootGo.transform, false);
            var scrollRt = scrollGo.GetComponent<RectTransform>();
            scrollRt.anchorMin = Vector2.zero;
            scrollRt.anchorMax = Vector2.one;
            scrollRt.offsetMin = new Vector2(10f, 12f);
            scrollRt.offsetMax = new Vector2(-10f, -60f);

            var scrollRect = scrollGo.GetComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Elastic;
            scrollRect.scrollSensitivity = 25f;

            // Viewport（使用 RectMask2D 裁切，性能好且无需额外材质）
            GameObject viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var viewportRt = viewportGo.GetComponent<RectTransform>();
            StretchFull(viewportRt);
            var vpImg = viewportGo.GetComponent<Image>();
            vpImg.color = new Color(1f, 1f, 1f, 0.004f); // 保持可接收滚轮射线

            // Content
            GameObject contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(viewportGo.transform, false);
            var contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = new Vector2(0f, 0f);

            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(8, 8, 8, 8);
            vlg.spacing = 12f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var fitter = contentGo.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scrollRect.viewport = viewportRt;
            scrollRect.content = contentRt;

            // 单个物品槽位模板 ItemTemplate
            GameObject itemGo = new GameObject("ItemTemplate", typeof(RectTransform), typeof(Image), typeof(LayoutElement), typeof(CollectibleScrollItemView));
            itemGo.transform.SetParent(contentGo.transform, false);
            var itemRt = itemGo.GetComponent<RectTransform>();
            itemRt.sizeDelta = new Vector2(160f, 96f);
            var le = itemGo.GetComponent<LayoutElement>();
            le.preferredHeight = 96f;

            var itemBg = itemGo.GetComponent<Image>();
            itemBg.color = new Color(0.14f, 0.14f, 0.16f, 0.72f);

            // 物品图标
            GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(itemGo.transform, false);
            var iconRt = iconGo.GetComponent<RectTransform>();
            iconRt.sizeDelta = new Vector2(76f, 76f);
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            // 已收集右上角绿色角标
            GameObject badgeGo = new GameObject("CollectedBadge", typeof(RectTransform), typeof(Image));
            badgeGo.transform.SetParent(itemGo.transform, false);
            var badgeRt = badgeGo.GetComponent<RectTransform>();
            badgeRt.anchorMin = new Vector2(1f, 1f);
            badgeRt.anchorMax = new Vector2(1f, 1f);
            badgeRt.pivot = new Vector2(1f, 1f);
            badgeRt.anchoredPosition = new Vector2(-8f, -8f);
            badgeRt.sizeDelta = new Vector2(22f, 22f);
            var badgeImg = badgeGo.GetComponent<Image>();
            badgeImg.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            badgeImg.color = new Color(0.32f, 0.9f, 0.45f, 1f);
            badgeImg.raycastTarget = false;
            badgeGo.SetActive(false);

            // 绑定 CollectibleScrollItemView
            var itemView = itemGo.GetComponent<CollectibleScrollItemView>();
            var itemSo = new SerializedObject(itemView);
            itemSo.FindProperty("backgroundImage").objectReferenceValue = itemBg;
            itemSo.FindProperty("iconImage").objectReferenceValue = iconImg;
            itemSo.FindProperty("collectedBadge").objectReferenceValue = badgeGo;
            itemSo.ApplyModifiedPropertiesWithoutUndo();

            // 绑定 CollectibleScrollView
            var scrollView = rootGo.GetComponent<CollectibleScrollView>();
            var svSo = new SerializedObject(scrollView);
            svSo.FindProperty("contentRoot").objectReferenceValue = contentRt;
            svSo.FindProperty("itemTemplate").objectReferenceValue = itemView;
            svSo.FindProperty("progressLegacyText").objectReferenceValue = progressTxt;
            svSo.ApplyModifiedPropertiesWithoutUndo();

            return scrollView;
        }

        private static void MoveButtonsToBottomRight(Transform panelTransform)
        {
            Transform confirmTf = panelTransform.Find("ConfirmButton");
            Transform closeTf = panelTransform.Find("CloseButton");

            if (confirmTf is RectTransform confirmRt)
            {
                Undo.RecordObject(confirmRt, "Move ConfirmButton to Bottom-Right");
                confirmRt.anchorMin = new Vector2(1f, 0f);
                confirmRt.anchorMax = new Vector2(1f, 0f);
                confirmRt.pivot = new Vector2(1f, 0f);
                confirmRt.sizeDelta = new Vector2(210f, 64f);
                confirmRt.anchoredPosition = new Vector2(-48f, 132f);
                EditorUtility.SetDirty(confirmRt);
            }

            if (closeTf is RectTransform closeRt)
            {
                Undo.RecordObject(closeRt, "Move CloseButton to Bottom-Right");
                closeRt.anchorMin = new Vector2(1f, 0f);
                closeRt.anchorMax = new Vector2(1f, 0f);
                closeRt.pivot = new Vector2(1f, 0f);
                closeRt.sizeDelta = new Vector2(210f, 64f);
                closeRt.anchoredPosition = new Vector2(-48f, 52f);
                EditorUtility.SetDirty(closeRt);
            }
        }

        private static EndingFadeView EnsureEndingFadeOverlay(Transform canvasTransform)
        {
            var existing = canvasTransform.GetComponentInChildren<EndingFadeView>(true);
            if (existing != null)
                return existing;

            Font defaultFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (defaultFont == null)
                defaultFont = Resources.GetBuiltinResource<Font>("Arial.ttf");

            GameObject overlayGo = new GameObject("EndingFadeOverlay", typeof(RectTransform), typeof(Image), typeof(CanvasGroup), typeof(EndingFadeView));
            Undo.RegisterCreatedObjectUndo(overlayGo, "Create EndingFadeOverlay");
            overlayGo.transform.SetParent(canvasTransform, false);
            overlayGo.transform.SetAsLastSibling();

            StretchFull(overlayGo.GetComponent<RectTransform>());
            var blackImg = overlayGo.GetComponent<Image>();
            blackImg.color = Color.black;

            var fadeCg = overlayGo.GetComponent<CanvasGroup>();
            fadeCg.alpha = 0f;
            fadeCg.blocksRaycasts = false;
            fadeCg.interactable = false;

            // 结束文字（可选）
            GameObject titleGo = new GameObject("EndingTitle", typeof(RectTransform), typeof(CanvasGroup), typeof(Text));
            titleGo.transform.SetParent(overlayGo.transform, false);
            var titleRt = titleGo.GetComponent<RectTransform>();
            titleRt.sizeDelta = new Vector2(720f, 120f);
            titleRt.anchoredPosition = Vector2.zero;
            var titleCg = titleGo.GetComponent<CanvasGroup>();
            titleCg.alpha = 0f;

            var txt = titleGo.GetComponent<Text>();
            txt.text = "THE END";
            txt.font = defaultFont;
            txt.fontSize = 64;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
            txt.raycastTarget = false;

            var fadeView = overlayGo.GetComponent<EndingFadeView>();
            var so = new SerializedObject(fadeView);
            so.FindProperty("fadeCanvasGroup").objectReferenceValue = fadeCg;
            so.FindProperty("endTitleGroup").objectReferenceValue = titleCg;
            so.FindProperty("endLegacyText").objectReferenceValue = txt;
            so.ApplyModifiedPropertiesWithoutUndo();

            overlayGo.SetActive(false);
            return fadeView;
        }

        private static int ConfigureCollectTaggedDropSources(SkinWheelConfig wheelConfig)
        {
            // 1. 清理之前旧版本创建的占位父节点 IslandDropSources（避免重复掉落源）
            GameObject legacyRoot = GameObject.Find("IslandDropSources");
            if (legacyRoot != null)
            {
                Undo.DestroyObjectImmediate(legacyRoot);
                Debug.Log("[CollectibleSetup] 已清理旧的占位节点 IslandDropSources，改为直接挂载在岛屿 Tag=collect 物体上。");
            }

            Material cutoutMat = AssetDatabase.LoadAssetAtPath<Material>(CutoutMatPath);
            var islandObj = GameObject.Find("Island");
            Vector3 islandCenter = islandObj != null ? islandObj.transform.position : Vector3.zero;

            // 2. 从 SkinWheelConfig 提取 8 座桥及其唯一掉落物图标，并建立每座桥对应的外岛锚点坐标
            var islandTargets = new List<(string itemId, Sprite icon, Vector3 anchorPos)>();
            var seenIds = new HashSet<string>();
            var seenSprites = new HashSet<Sprite>();

            foreach (var slot in wheelConfig.slots)
            {
                if (slot == null || slot.islandDropIcons == null || slot.islandDropIcons.Length == 0)
                    continue;
                Sprite icon = slot.islandDropIcons[0];
                if (icon == null)
                    continue;

                string id = !string.IsNullOrEmpty(slot.bridgeObjectName) ? slot.bridgeObjectName : icon.name;
                if (seenIds.Add(id) && seenSprites.Add(icon))
                {
                    Vector3 anchor = ResolveIslandAnchorPosition(id, islandCenter);
                    islandTargets.Add((id, icon, anchor));
                }
            }

            if (islandTargets.Count == 0)
            {
                Debug.LogWarning("[CollectibleSetup] SkinWheelConfig 中未找到任何 Island Drop Icons。");
                return 0;
            }

            // 3. 扫描当前场景中所有 Tag 为 "collect"（或 "collet"）的物体
            var activeScene = SceneManager.GetActiveScene();
            var matchedPerIsland = new Dictionary<string, int>();
            foreach (var target in islandTargets)
                matchedPerIsland[target.itemId] = 0;

            int configuredCount = 0;
            foreach (GameObject root in activeScene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(includeInactive: true))
                {
                    if (!IsCollectTagged(t.gameObject))
                        continue;

                    // 根据水平距离找到该物体所属的最近外岛（对应桥名与掉落物 Sprite）
                    var nearest = FindNearestIsland(t.position, islandTargets);

                    var source = t.GetComponent<IslandDropSource>();
                    if (source == null)
                        source = Undo.AddComponent<IslandDropSource>(t.gameObject);

                    Undo.RecordObject(source, "Configure IslandDropSource on collect object");
                    source.itemId = nearest.itemId;
                    source.dropSprite = nearest.icon;
                    source.pickupSpriteMaterial = cutoutMat;
                    source.triggerMode = DropTriggerMode.AutoOnTriggerEnter;
                    source.hideVisualAfterDrop = false;
                    source.onlyAllowOnePerIsland = false;
                    source.allowRepeatDrop = true;
                    EditorUtility.SetDirty(source);

                    matchedPerIsland[nearest.itemId]++;
                    configuredCount++;
                }
            }

            // 输出每个岛的配置统计，方便一眼看出哪些岛还未给景物打上 collect 标签
            var summary = new System.Text.StringBuilder("[CollectibleSetup] 各岛 Tag=collect 掉落源配置统计：\n");
            foreach (var kv in matchedPerIsland)
            {
                string status = kv.Value > 0 ? $"{kv.Value} 个景物" : "0 个（尚未发现 Tag=collect 物体，标记后再执行一次菜单 12 即可）";
                summary.AppendLine($"  - {kv.Key}: {status}");
            }
            Debug.Log(summary.ToString());

            return configuredCount;
        }

        private static bool IsCollectTagged(GameObject go)
        {
            if (go == null)
                return false;

            string tag = go.tag;
            return string.Equals(tag, "collect", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(tag, "collet", System.StringComparison.OrdinalIgnoreCase);
        }

        private static (string itemId, Sprite icon, Vector3 anchorPos) FindNearestIsland(
            Vector3 objPos,
            List<(string itemId, Sprite icon, Vector3 anchorPos)> targets)
        {
            var best = targets[0];
            float bestSqrDist = float.MaxValue;

            for (int i = 0; i < targets.Count; i++)
            {
                Vector3 d = objPos - targets[i].anchorPos;
                float sqrDist = d.x * d.x + d.z * d.z;
                if (sqrDist < bestSqrDist)
                {
                    bestSqrDist = sqrDist;
                    best = targets[i];
                }
            }

            return best;
        }

        private static Vector3 ResolveIslandAnchorPosition(string bridgeName, Vector3 islandCenter)
        {
            GameObject cp = GameObject.Find($"CheckPoint_{bridgeName}");
            Vector3 anchor = cp != null ? cp.transform.position : islandCenter;

            if (cp == null)
            {
                GameObject bridge = GameObject.Find(bridgeName);
                if (bridge != null)
                    anchor = bridge.transform.position;
            }

            Vector3 radialDir = anchor - islandCenter;
            radialDir.y = 0f;
            if (radialDir.sqrMagnitude < 0.01f)
                radialDir = Vector3.forward;
            radialDir.Normalize();

            return anchor + radialDir * 5.0f;
        }

        private static UfoTakeoffAnimator SetupUfoAnimator()
        {
            var existing = Object.FindObjectOfType<UfoTakeoffAnimator>(includeInactive: true);
            if (existing != null)
                return existing;

            GameObject ufoGo = GameObject.Find("Environment/Island/ufo");
            if (ufoGo == null)
                ufoGo = GameObject.Find("ufo");

            if (ufoGo == null)
            {
                Debug.LogWarning("[CollectibleSetup] 未在场景中找到 ufo 物体，请手动为 UFO 挂载 UfoTakeoffAnimator 并绑定到 EndingSequenceController。");
                return null;
            }

            return Undo.AddComponent<UfoTakeoffAnimator>(ufoGo);
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
