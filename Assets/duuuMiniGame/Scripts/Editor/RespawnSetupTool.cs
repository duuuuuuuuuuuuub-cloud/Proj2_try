using System.Collections.Generic;
using System.Linq;
using DuuuMiniGame.CameraSystem;
using DuuuMiniGame.Respawn;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DuuuMiniGame.EditorTools
{
    /// <summary>
    /// 一键在 GameScene 布置全岛 CheckPoint（中心岛初始位置 + 8 座桥的外岛出口处）与 RespawnManager
    /// </summary>
    public static class RespawnSetupTool
    {
        private static readonly string[] BridgeNames =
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

        [MenuItem("Tools/duuuMiniGame/场景工具/10. 一键布置全岛 CheckPoint 与重生系统", priority = 45)]
        public static void SetupCheckPointsAndRespawnSystem()
        {
            var activeScene = SceneManager.GetActiveScene();
            var player = Object.FindObjectOfType<Player>();
            var cameraController = Object.FindObjectOfType<DontStarveCameraController>();
            var islandObj = GameObject.Find("Island");
            Vector3 islandCenter = islandObj != null ? islandObj.transform.position : Vector3.zero;

            // 1. 创建或复用 CheckPoints 父节点
            GameObject root = GameObject.Find("CheckPoints");
            if (root == null)
            {
                root = new GameObject("CheckPoints");
                Undo.RegisterCreatedObjectUndo(root, "Create CheckPoints Root");
            }

            // 2. 中心岛默认 CheckPoint（放在 Player 当前初始位置）
            Vector3 centerSpawnPos = player != null ? player.transform.position : islandCenter + Vector3.up * 1.2f;
            CheckPoint centerCp = CreateOrUpdateCheckPoint(
                root.transform,
                "CheckPoint_CenterIsland",
                centerSpawnPos,
                Quaternion.identity,
                isDefault: true,
                triggerSize: new Vector3(3.5f, 3f, 3.5f));

            // 3. 为 8 座桥的外岛出口端各放一个 CheckPoint（刚刚过完桥踏上外岛的位置）
            int bridgeCpCount = 0;
            foreach (GameObject sceneRoot in activeScene.GetRootGameObjects())
            {
                foreach (Transform t in sceneRoot.GetComponentsInChildren<Transform>(includeInactive: true))
                {
                    if (!BridgeNames.Contains(t.name))
                        continue;

                    if (TryCalculateBridgeExitPose(t, islandCenter, out Vector3 exitPos, out Quaternion exitRot))
                    {
                        string cpName = $"CheckPoint_{t.name}";
                        CreateOrUpdateCheckPoint(
                            root.transform,
                            cpName,
                            exitPos,
                            exitRot,
                            isDefault: false,
                            triggerSize: new Vector3(4.2f, 3.2f, 3.2f));
                        bridgeCpCount++;
                    }
                }
            }

            // 4. 创建或更新 RespawnManager 并绑定引用
            RespawnManager manager = Object.FindObjectOfType<RespawnManager>();
            if (manager == null)
            {
                GameObject mgrGo = new GameObject("RespawnManager");
                Undo.RegisterCreatedObjectUndo(mgrGo, "Create RespawnManager");
                manager = mgrGo.AddComponent<RespawnManager>();
            }

            Undo.RecordObject(manager, "Wire RespawnManager");
            manager.player = player;
            manager.cameraController = cameraController;
            manager.defaultCheckPoint = centerCp;
            manager.cameraStopFollowY = -2.5f;
            manager.fallRespawnY = -12f;
            EditorUtility.SetDirty(manager);

            // 同步更新镜头防跌落阈值
            if (cameraController != null)
            {
                Undo.RecordObject(cameraController, "Configure Camera MinFollowY");
                cameraController.stopFollowBelowMinY = true;
                cameraController.minFollowY = manager.cameraStopFollowY;
                EditorUtility.SetDirty(cameraController);
            }

            EditorSceneManager.MarkSceneDirty(activeScene);
            Selection.activeGameObject = root;

            Debug.Log(
                $"[RespawnSetup] 已布置 1 个中心岛 CheckPoint + {bridgeCpCount} 个外岛桥头 CheckPoint，并配置好 RespawnManager 与镜头防跌落追踪！\n" +
                "提示：可在 Scene 视图查看绿色/黄色 Gizmos，按需微调任意桥头 CheckPoint 的落点位置，然后按 Ctrl+S 保存场景。");
        }

        private static CheckPoint CreateOrUpdateCheckPoint(
            Transform parent,
            string name,
            Vector3 worldPos,
            Quaternion worldRot,
            bool isDefault,
            Vector3 triggerSize)
        {
            Transform existing = parent.Find(name);
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
                Undo.RecordObject(go.transform, "Update CheckPoint Transform");
            }
            else
            {
                go = new GameObject(name, typeof(BoxCollider), typeof(CheckPoint));
                Undo.RegisterCreatedObjectUndo(go, "Create CheckPoint");
                go.transform.SetParent(parent, true);
            }

            go.transform.position = worldPos;
            go.transform.rotation = worldRot;

            var box = go.GetComponent<BoxCollider>();
            if (box == null)
                box = Undo.AddComponent<BoxCollider>(go);

            Undo.RecordObject(box, "Configure CheckPoint Collider");
            box.isTrigger = true;
            box.size = triggerSize;
            box.center = new Vector3(0f, triggerSize.y * 0.5f, 0f);

            var cp = go.GetComponent<CheckPoint>();
            if (cp == null)
                cp = Undo.AddComponent<CheckPoint>(go);

            Undo.RecordObject(cp, "Configure CheckPoint");
            cp.checkpointId = name;
            cp.isDefaultSpawn = isDefault;
            cp.spawnOffset = new Vector3(0f, 0.25f, 0f);
            EditorUtility.SetDirty(cp);

            return cp;
        }

        /// <summary>
        /// 综合桥及其所有嵌套子 Bridge / Cube 的世界包围盒，计算最远离中心 Island 的桥头外侧落点，并用射线贴地
        /// </summary>
        private static bool TryCalculateBridgeExitPose(Transform bridgeRoot, Vector3 islandCenter, out Vector3 exitPos, out Quaternion exitRot)
        {
            var renderers = bridgeRoot.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
            if (renderers.Length == 0)
            {
                exitPos = bridgeRoot.position;
                exitRot = Quaternion.identity;
                return false;
            }

            // 找出离中心 Island 最远的桥体部分，并用其方向作为「从中心岛指向外岛」的径向向量
            Vector3 radialDir = bridgeRoot.position - islandCenter;
            radialDir.y = 0f;
            if (radialDir.sqrMagnitude < 0.0001f)
                radialDir = Vector3.forward;
            radialDir.Normalize();

            float maxProjection = float.MinValue;
            Vector3 farthestPoint = bridgeRoot.position;

            foreach (var r in renderers)
            {
                Bounds b = r.bounds;
                Vector3 ext = b.extents;
                float halfProj = Mathf.Abs(radialDir.x) * ext.x + Mathf.Abs(radialDir.z) * ext.z;
                Vector3 farEdge = b.center + radialDir * halfProj;

                float proj = Vector3.Dot(farEdge - islandCenter, radialDir);
                if (proj > maxProjection)
                {
                    maxProjection = proj;
                    farthestPoint = new Vector3(farEdge.x, b.max.y, farEdge.z);
                }
            }

            // 沿桥方向再向外岛踏出 2.0 米（刚好过完桥踏上外岛地面）
            Vector3 candidate = farthestPoint + radialDir * 2.0f;

            // 从上方 6m 向下射线检测外岛真实地面高度
            if (Physics.Raycast(candidate + Vector3.up * 6f, Vector3.down, out RaycastHit hit, 16f, ~0, QueryTriggerInteraction.Ignore))
            {
                exitPos = hit.point + Vector3.up * 0.1f;
            }
            else
            {
                exitPos = new Vector3(candidate.x, farthestPoint.y + 0.3f, candidate.z);
            }

            exitRot = Quaternion.LookRotation(radialDir, Vector3.up);
            return true;
        }
    }
}
