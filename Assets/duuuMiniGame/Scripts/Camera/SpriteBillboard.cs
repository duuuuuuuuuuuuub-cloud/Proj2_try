using UnityEngine;

namespace DuuuMiniGame.CameraSystem
{
    public enum BillboardAxisMode
    {
        SpriteOrQuad, // 2D Sprite / Quad（正面法线为 -Z）
        UnityPlane,   // Unity 内置 Plane（正面法线为 +Y，自动竖起朝向摄像机）
        CustomOffset  // 仅使用下方自定义欧拉角偏移
    }

    /// <summary>
    /// 2.5D 纸片与 Plane 通用朝向脚本（Y 轴柱状 Billboard）：
    /// - 支持 2D Sprite / Quad（默认）以及 Unity 内置 Plane（自动修正 +Y 法线为竖立朝向摄像机）
    /// - 始终实时面向主摄像机水平方向，保持竖直不仰俯变形
    /// </summary>
    [DisallowMultipleComponent]
    public class SpriteBillboard : MonoBehaviour
    {
        [Tooltip("留空则自动使用 Camera.main")]
        public Camera targetCamera;

        [Tooltip("开启后仅绕 Y 轴水平朝向摄像机（推荐，物体始终竖直立在地面上）")]
        public bool lockYAxis = true;

        [Header("网格朝向适配")]
        [Tooltip("2D Sprite/Quad 选 SpriteOrQuad；Unity 内置 Plane 选 UnityPlane")]
        public BillboardAxisMode axisMode = BillboardAxisMode.SpriteOrQuad;

        [Tooltip("仅 UnityPlane 有效：如果 Plane 上的贴图上下颠倒，勾选此项翻转 180°（正面仍朝向摄像机）")]
        public bool flipPlaneUpsideDown = true;

        [Tooltip("可选额外局部旋转微调（欧拉角）")]
        public Vector3 rotationOffsetEuler = Vector3.zero;

        private void Reset()
        {
            AutoDetectAxisMode();
        }

        public void AutoDetectAxisMode()
        {
            var mf = GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null &&
                mf.sharedMesh.name.IndexOf("Plane", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                axisMode = BillboardAxisMode.UnityPlane;
            }
            else
            {
                axisMode = BillboardAxisMode.SpriteOrQuad;
            }
        }

        private void LateUpdate()
        {
            if (targetCamera == null)
                targetCamera = Camera.main;

            if (targetCamera == null)
                return;

            Quaternion baseRotation;
            if (lockYAxis)
            {
                Vector3 forward = targetCamera.transform.forward;
                forward.y = 0f;
                if (forward.sqrMagnitude <= 0.0001f)
                    return;

                baseRotation = Quaternion.LookRotation(forward, Vector3.up);
            }
            else
            {
                baseRotation = targetCamera.transform.rotation;
            }

            Quaternion modeOffset = Quaternion.identity;
            if (axisMode == BillboardAxisMode.UnityPlane)
            {
                // Unity Plane 默认法线是 +Y，且顶视贴图顶部在 -Z；
                // Euler(90, 180, 0) 将 +Y 法线转向 -Z(朝摄像机) 且把 -Z(贴图顶部) 转向 +Y(正上方)
                modeOffset = flipPlaneUpsideDown
                    ? Quaternion.Euler(90f, 180f, 0f)
                    : Quaternion.Euler(-90f, 0f, 0f);
            }

            Quaternion extraOffset = rotationOffsetEuler.sqrMagnitude > 0.0001f
                ? Quaternion.Euler(rotationOffsetEuler)
                : Quaternion.identity;

            transform.rotation = baseRotation * modeOffset * extraOffset;
        }
    }
}
