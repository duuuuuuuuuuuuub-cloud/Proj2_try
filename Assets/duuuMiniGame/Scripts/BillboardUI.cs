using UnityEngine;

public class BillboardUI : MonoBehaviour
{
    private Transform camTransform;

    private void Start()
    {
        if (Camera.main != null)
            camTransform = Camera.main.transform;
    }

    private void LateUpdate()
    {
        if (camTransform == null) return;
        // 保持与摄像机朝向一致，避免文字镜像翻转
        transform.forward = camTransform.forward;
    }
}