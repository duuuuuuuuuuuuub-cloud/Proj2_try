using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Player : MonoBehaviour
{
    [Header("移动设置")]
    public float moveSpeed = 5f;       // 移动速度
    public float smoothTime = 0.1f;    // 速度平滑时间（让起步和停止更自然）

    private Rigidbody rb;
    private Animator animator;
    private SpriteRenderer spriteRenderer;

    private Vector3 currentVelocity;   // 当前移动速度
    private Vector3 targetVelocity;    // 目标移动速度

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        animator = GetComponent<Animator>();
        spriteRenderer = GetComponent<SpriteRenderer>();
    }

    void Update()
    {
        // 1. 获取输入（水平为左右 X轴，垂直为前后 Z轴）
        float inputX = Input.GetAxisRaw("Horizontal");
        float inputZ = Input.GetAxisRaw("Vertical");

        // 2. 构建3D空间中的移动向量
        Vector3 inputDir = new Vector3(inputX, 0f, inputZ).normalized;
        targetVelocity = inputDir * moveSpeed;

        // 3. 控制角色左右翻转（Sprite翻转）
        // 如果往左走，翻转图片；往右走，恢复正常
        if (inputX > 0.01f)
        {
            spriteRenderer.flipX = false; // 假设原图面朝右
        }
        else if (inputX < -0.01f)
        {
            spriteRenderer.flipX = true;
        }

        // 4. 更新动画参数
        // 获取当前真实的移动速度大小，传给Animator
        float currentSpeed = new Vector3(rb.velocity.x, 0f, rb.velocity.z).magnitude;
        animator.SetFloat("Speed", currentSpeed);

        // （可选）调整动画播放速度，让跑动动作和实际移动速度匹配
        // animator.speed = Mathf.Clamp(currentSpeed / moveSpeed, 0.5f, 1.5f);
    }

    void FixedUpdate()
    {
        // 5. 物理移动（使用 SmoothDamp 让加速度更平滑）
        currentVelocity = Vector3.SmoothDamp(currentVelocity, targetVelocity, ref currentVelocity, smoothTime);

        // 保留 Y 轴原有的速度（比如重力下落），只修改水平移动 (X, Z)
        rb.velocity = new Vector3(currentVelocity.x, rb.velocity.y, currentVelocity.z);
    }
}
