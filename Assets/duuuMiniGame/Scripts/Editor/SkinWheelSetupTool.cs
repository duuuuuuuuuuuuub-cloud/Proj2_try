using System.Collections.Generic;
using System.Linq;
using DuuuMiniGame.CameraSystem;
using DuuuMiniGame.Skin;
using DuuuMiniGame.SkinWheel;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DuuuMiniGame.EditorTools
{
    /// <summary>
    /// 一键搭建 12 生肖皮肤轮盘 UI、交互点、桥展开动画与数据配置
    /// </summary>
    public static class SkinWheelSetupTool
    {
        private const string ConfigFolder = "Assets/duuuMiniGame/Data";
        private const string ConfigAssetPath = ConfigFolder + "/SkinWheelConfig.asset";
        private const string SkinDatabasePath = "Assets/duuuMiniGame/Data/PlayerSkins/PlayerSkinDatabase.asset";
        private const string CollectItemsFolder = "Assets/duuuMiniGame/Art/Images/collectitem";

        private static readonly string[] DefaultBridgeNames =
        {
            "Bridge_01",
            "Bridge_01 (1)",
            "Bridge_01 (2)",
            "Bridge_01 (3)",
            "Bridge_01 (4)",
            "Bridge_01 (5)",
            "Bridge_01 (6)",
            "Bridge_01 (7)"
        };

        [MenuItem("Tools/duuuMiniGame/场景工具/9. 一键搭建12皮肤轮盘UI与桥动画系统", priority = 40)]
        public static void SetupSkinWheelSystemInScene()
        {
            var activeScene = SceneManager.GetActiveScene();

            // 1. 创建或加载 SkinWheelConfig.asset
            SkinWheelConfig config = CreateOrLoadConfig();

            // 2. 确保场景有 EventSystem（uGUI 鼠标点击必需）
            EnsureEventSystem();

            // 3. 为 8 座主桥挂载 BridgeRevealAnimator 并配置 BridgeManager
            BridgeManager bridgeManager = SetupBridgesAndManager();

            // 4. 创建或更新 12 头像轮盘 Canvas UI
            SkinWheelPanelView panelView = CreateOrReplaceWheelCanvas();

            // 5. 创建或复用岛上交互触发器 SkinWheelAltar
            SkinWheelInteractable interactable = EnsureInteractable();

            // 6. 创建或更新总控 SkinWheelController 并连好所有引用
            SkinWheelController controller = Object.FindObjectOfType<SkinWheelController>();
            if (controller == null)
            {
                GameObject ctrlObj = new GameObject("SkinWheelSystem");
                Undo.RegisterCreatedObjectUndo(ctrlObj, "Create SkinWheelSystem");
                controller = ctrlObj.AddComponent<SkinWheelController>();
            }

            Undo.RecordObject(controller, "Wire SkinWheelController");
            controller.wheelConfig = config;
            controller.panelView = panelView;
            controller.interactable = interactable;
            controller.bridgeManager = bridgeManager;
            controller.player = Object.FindObjectOfType<Player>();
            controller.cameraController = Object.FindObjectOfType<DontStarveCameraController>();
            EditorUtility.SetDirty(controller);

            EditorSceneManager.MarkSceneDirty(activeScene);
            AssetDatabase.SaveAssets();
            EditorGUIUtility.PingObject(config);

            Debug.Log(
                "[SkinWheelSetup] 12 皮肤轮盘 UI 与桥动画系统搭建完成！\n" +
                $"1) 可在 {ConfigAssetPath} 中替换 12 个生肖头像、掉落物图标与桥映射；\n" +
                "2) 将场景中的 SkinWheelAltar 移动到你想让玩家触发交互的位置（默认靠近按 F 打开，可在 Inspector 改为碰撞触发或改键）；\n" +
                "3) 请按 Ctrl+S 保存场景。");
        }

        private static SkinWheelConfig CreateOrLoadConfig()
        {
            EnsureFolderExists(ConfigFolder);

            var existing = AssetDatabase.LoadAssetAtPath<SkinWheelConfig>(ConfigAssetPath);
            if (existing != null)
                return existing;

            var config = ScriptableObject.CreateInstance<SkinWheelConfig>();
            config.maxClockwiseStep = 2;
            config.initialConfirmedSlotIndex = 0;
            config.slots = new SkinWheelSlotConfig[12];

            var skinDb = AssetDatabase.LoadAssetAtPath<CharacterSkinDatabase>(SkinDatabasePath);
            Sprite[] collectSprites = LoadCollectItemSprites();

            for (int i = 0; i < 12; i++)
            {
                // 索引 0 = 6点，顺时针递增：6, 7, 8, 9, 10, 11, 12, 1, 2, 3, 4, 5
                int hour = ((6 + i - 1) % 12) + 1;
                var skin = skinDb != null && i < skinDb.Count ? skinDb.GetByIndex(i) : null;

                var slot = new SkinWheelSlotConfig
                {
                    clockHour = hour,
                    skinId = skin != null ? skin.skinId : string.Empty,
                    avatarIcon = skin != null ? skin.Thumbnail : null,
                    bridgeObjectName = i < DefaultBridgeNames.Length ? DefaultBridgeNames[i] : string.Empty,
                    islandDropIcons = collectSprites.Length > 0
                        ? new[] { collectSprites[i % collectSprites.Length] }
                        : new Sprite[0]
                };
                config.slots[i] = slot;
            }

            AssetDatabase.CreateAsset(config, ConfigAssetPath);
            EditorUtility.SetDirty(config);
            return config;
        }

        private static BridgeManager SetupBridgesAndManager()
        {
            var animators = new List<BridgeRevealAnimator>();
            var activeScene = SceneManager.GetActiveScene();

            foreach (GameObject root in activeScene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(includeInactive: true))
                {
                    // 只给 8 座主桥根物体（Bridge_01 ~ Bridge_01 (7)）挂载，嵌套子 Bridge 由主桥自动接管
                    if (DefaultBridgeNames.Contains(t.name))
                    {
                        var anim = t.GetComponent<BridgeRevealAnimator>();
                        if (anim == null)
                            anim = Undo.AddComponent<BridgeRevealAnimator>(t.gameObject);
                        animators.Add(anim);
                    }
                }
            }

            BridgeManager manager = Object.FindObjectOfType<BridgeManager>();
            if (manager == null)
            {
                GameObject mgrObj = new GameObject("BridgeManager");
                Undo.RegisterCreatedObjectUndo(mgrObj, "Create BridgeManager");
                manager = mgrObj.AddComponent<BridgeManager>();
            }

            Undo.RecordObject(manager, "Configure BridgeManager");
            var islandObj = GameObject.Find("Island");
            if (islandObj != null)
                manager.islandCenter = islandObj.transform;
            manager.RegisterBridges(animators);
            EditorUtility.SetDirty(manager);

            return manager;
        }

        private static SkinWheelPanelView CreateOrReplaceWheelCanvas()
        {
            var existingPanel = Object.FindObjectOfType<SkinWheelPanelView>(includeInactive: true);
            if (existingPanel != null)
                return existingPanel;

            // 创建 Canvas
            GameObject canvasGo = new GameObject("SkinWheelCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Undo.RegisterCreatedObjectUndo(canvasGo, "Create SkinWheelCanvas");

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // 面板根节点（全屏深色半透明遮罩）
            GameObject panelGo = new GameObject("SkinWheelPanel", typeof(RectTransform), typeof(Image), typeof(CanvasGroup), typeof(SkinWheelPanelView));
            panelGo.transform.SetParent(canvasGo.transform, false);
            var panelRt = panelGo.GetComponent<RectTransform>();
            StretchFull(panelRt);

            var bgImg = panelGo.GetComponent<Image>();
            bgImg.color = new Color(0.09f, 0.09f, 0.1f, 0.9f);

            // 轮盘容器
            GameObject wheelRootGo = new GameObject("WheelRoot", typeof(RectTransform));
            wheelRootGo.transform.SetParent(panelGo.transform, false);
            var wheelRt = wheelRootGo.GetComponent<RectTransform>();
            wheelRt.sizeDelta = new Vector2(680f, 680f);
            wheelRt.anchoredPosition = new Vector2(0f, 25f);

            // 12 个顺时针时钟头像槽位（索引 0 = 6点正下方 -90°，顺时针每步 -30°）
            Sprite circleSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            var slotViews = new List<SkinWheelSlotView>();
            const float radius = 245f;

            for (int i = 0; i < 12; i++)
            {
                int hour = ((6 + i - 1) % 12) + 1;
                float angleDeg = -90f - i * 30f;
                float rad = angleDeg * Mathf.Deg2Rad;
                Vector2 pos = new Vector2(Mathf.Cos(rad) * radius, Mathf.Sin(rad) * radius);

                GameObject slotGo = new GameObject($"Slot_{i:00}_{hour}h", typeof(RectTransform), typeof(Button), typeof(SkinWheelSlotView));
                slotGo.transform.SetParent(wheelRootGo.transform, false);
                var slotRt = slotGo.GetComponent<RectTransform>();
                slotRt.sizeDelta = new Vector2(104f, 104f);
                slotRt.anchoredPosition = pos;

                // 白色选中光圈
                GameObject ringGo = new GameObject("SelectionRing", typeof(RectTransform), typeof(Image));
                ringGo.transform.SetParent(slotGo.transform, false);
                var ringRt = ringGo.GetComponent<RectTransform>();
                ringRt.sizeDelta = new Vector2(124f, 124f);
                var ringImg = ringGo.GetComponent<Image>();
                ringImg.sprite = circleSprite;
                ringImg.color = new Color(1f, 1f, 1f, 0.9f);
                ringImg.raycastTarget = false;
                ringGo.SetActive(false);

                // 头像图片
                GameObject iconGo = new GameObject("AvatarIcon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(slotGo.transform, false);
                var iconRt = iconGo.GetComponent<RectTransform>();
                iconRt.sizeDelta = new Vector2(88f, 88f);
                var iconImg = iconGo.GetComponent<Image>();
                iconImg.preserveAspect = true;

                var btn = slotGo.GetComponent<Button>();
                btn.targetGraphic = iconImg;

                var slotView = slotGo.GetComponent<SkinWheelSlotView>();
                var slotSo = new SerializedObject(slotView);
                slotSo.FindProperty("button").objectReferenceValue = btn;
                slotSo.FindProperty("avatarImage").objectReferenceValue = iconImg;
                slotSo.FindProperty("selectionRingImage").objectReferenceValue = ringImg;
                slotSo.ApplyModifiedPropertiesWithoutUndo();

                slotViews.Add(slotView);
            }

            // 中心掉落物容器
            GameObject dropsGo = new GameObject("CenterDropsContainer", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            dropsGo.transform.SetParent(wheelRootGo.transform, false);
            var dropsRt = dropsGo.GetComponent<RectTransform>();
            dropsRt.sizeDelta = new Vector2(220f, 80f);
            dropsRt.anchoredPosition = Vector2.zero;
            var hlg = dropsGo.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 14f;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            // 底部按钮区（确认 / 关闭）
            Button confirmBtn = CreateActionButton(panelGo.transform, "ConfirmButton", "确定", new Vector2(-110f, -380f), new Color(0.24f, 0.68f, 0.42f, 1f));
            Button closeBtn = CreateActionButton(panelGo.transform, "CloseButton", "关闭", new Vector2(110f, -380f), new Color(0.45f, 0.45f, 0.48f, 1f));

            // 绑定 SkinWheelPanelView 的私有序列化字段
            var panelView = panelGo.GetComponent<SkinWheelPanelView>();
            var panelSo = new SerializedObject(panelView);
            panelSo.FindProperty("canvasGroup").objectReferenceValue = panelGo.GetComponent<CanvasGroup>();
            panelSo.FindProperty("wheelRoot").objectReferenceValue = wheelRt;
            panelSo.FindProperty("centerDropsContainer").objectReferenceValue = dropsRt;
            panelSo.FindProperty("confirmButton").objectReferenceValue = confirmBtn;
            panelSo.FindProperty("closeButton").objectReferenceValue = closeBtn;

            var slotsProp = panelSo.FindProperty("slotViews");
            slotsProp.arraySize = slotViews.Count;
            for (int i = 0; i < slotViews.Count; i++)
            {
                slotsProp.GetArrayElementAtIndex(i).objectReferenceValue = slotViews[i];
            }
            panelSo.ApplyModifiedPropertiesWithoutUndo();

            return panelView;
        }

        private static SkinWheelInteractable EnsureInteractable()
        {
            var existing = Object.FindObjectOfType<SkinWheelInteractable>();
            if (existing != null)
                return existing;

            GameObject altar = new GameObject("SkinWheelAltar", typeof(SphereCollider), typeof(SkinWheelInteractable));
            Undo.RegisterCreatedObjectUndo(altar, "Create SkinWheelAltar");

            var island = GameObject.Find("Island");
            altar.transform.position = island != null ? island.transform.position + new Vector3(0f, 1f, 0f) : Vector3.zero;

            var col = altar.GetComponent<SphereCollider>();
            col.isTrigger = true;
            col.radius = 2.5f;

            var interactable = altar.GetComponent<SkinWheelInteractable>();
            interactable.triggerMode = InteractTriggerMode.PressKeyInRange;
            interactable.interactKey = KeyCode.F;

            return interactable;
        }

        private static void EnsureEventSystem()
        {
            if (Object.FindObjectOfType<EventSystem>() != null)
                return;

            GameObject es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            Undo.RegisterCreatedObjectUndo(es, "Create EventSystem");
        }

        private static Button CreateActionButton(Transform parent, string name, string label, Vector2 anchoredPos, Color bgColor)
        {
            GameObject btnGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(parent, false);
            var rt = btnGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(160f, 52f);
            rt.anchoredPosition = anchoredPos;

            var img = btnGo.GetComponent<Image>();
            img.color = bgColor;

            GameObject textGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(btnGo.transform, false);
            StretchFull(textGo.GetComponent<RectTransform>());
            var txt = textGo.GetComponent<Text>();
            txt.text = label;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.fontSize = 24;
            txt.color = Color.white;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (txt.font == null)
                txt.font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            return btnGo.GetComponent<Button>();
        }

        private static Sprite[] LoadCollectItemSprites()
        {
            if (!AssetDatabase.IsValidFolder(CollectItemsFolder))
                return new Sprite[0];

            string[] guids = AssetDatabase.FindAssets("t:Sprite", new[] { CollectItemsFolder });
            var list = new List<Sprite>();
            foreach (string g in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(g);
                var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sp != null) list.Add(sp);
            }
            return list.ToArray();
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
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
