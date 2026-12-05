using UnityEngine;

namespace DuuuMiniGame.CameraSystem
{
    /// <summary>
    /// 2.5D 纸片朝向脚本（Y 轴柱状 Billboard）：
    /// 始终让 2D Sprite 实时面向主摄像机的水平方向，同时保持竖直不仰俯变形。
    /// </summary>
    [DisallowMultipleComponent]
    public class SpriteBillboard : MonoBehaviour
    {
        [Tooltip("留空则自动使用 Camera.main")]
        public Camera targetCamera;

        [Tooltip("开启后仅绕 Y 轴水平朝向摄像机（推荐，纸片始终竖直立在地面上）")]
        public bool lockYAxis = true;

        private void LateUpdate()
        {
            if (targetCamera == null)
                targetCamera = Camera.main;

            if (targetCamera == null)
                return;

            if (lockYAxis)
            {
                Vector3 forward = targetCamera.transform.forward;
                forward.y = 0f;
                if (forward.sqrMagnitude > 0.0001f)
                {
                    transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
                }
            }
            else
            {
                transform.rotation = targetCamera.transform.rotation;
            }
        }
    }
}
