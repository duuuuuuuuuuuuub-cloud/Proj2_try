using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerController : MonoBehaviour
{
    public float moveSpeed = 5f;
    public float gravity = -20f; // 自定义重力，让角色贴地

    private Rigidbody controller;
    private Transform cam;       // 主相机的 Transform
    private Vector3 verticalVelocity; // 存储Y轴速度（重力）

    void Start()
    {
        controller = GetComponent<CharacterController>();
        cam = Camera.main.transform; // 缓存主相机
    }

    void Update()
    {
        // 1. 获取原始输入 (WASD 或 方向键)
        float h = Input.GetAxisRaw("Horizontal");
        float v = Input.GetAxisRaw("Vertical");
        Vector3 inputDir = new Vector3(h, 0f, v);
        inputDir = Vector3.ClampMagnitude(inputDir, 1f); // 防止斜向移动过快

        // 2. 核心：将输入方向转换为相对于相机的世界方向
        // cam.TransformDirection 会把 "相机的局部前后左右" 转换为世界坐标
        Vector3 moveDir = cam.TransformDirection(inputDir);

        // 3. 只保留水平面（XZ）上的移动，防止相机俯角导致角色往地里钻
        moveDir.y = 0f;
        moveDir.Normalize();

        // 4. 应用重力
        if (controller.isGrounded && verticalVelocity.y < 0)
        {
            verticalVelocity.y = -2f; // 轻微向下力，确保贴地
        }
        verticalVelocity.y += gravity * Time.deltaTime;

        // 5. 组合最终位移并移动
        Vector3 finalMove = moveDir * moveSpeed;
        finalMove.y = verticalVelocity.y;

        controller.Move(finalMove * Time.deltaTime);

        // 6. （可选）让 Sprite 的朝向跟随移动方向
        if (moveDir.sqrMagnitude > 0.01f)
        {
            // 注意：2D Sprite 的“前方”通常是其本地坐标的右方向或上方向，视你的素材而定
            // 如果是标准 2D 朝向，通常用 LookRotation 并锁定 Y 轴即可
            Quaternion targetRot = Quaternion.LookRotation(moveDir);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 10f * Time.deltaTime);
        }
    }
}
