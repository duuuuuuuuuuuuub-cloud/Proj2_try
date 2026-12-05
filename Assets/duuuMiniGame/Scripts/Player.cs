using DuuuMiniGame.Skin;
using UnityEngine;

public class Player : MonoBehaviour
{
    [Header("移动设置")]
    public float moveSpeed = 5f;       // 移动速度
    public float smoothTime = 0.1f;    // 速度平滑时间（让起步和停止更自然）

    [Header("换肤调试快捷键（可选）")]
    public bool enableDebugSkinHotkeys = true;
    public KeyCode previousSkinKey = KeyCode.Q;
    public KeyCode nextSkinKey = KeyCode.E;

    private Rigidbody rb;
    private Animator animator;
    private SpriteRenderer spriteRenderer;
    private PlayerSpriteAnimator spriteAnimator;

    private Vector3 currentVelocity;   // 当前移动速度
    private Vector3 targetVelocity;    // 目标移动速度
    private Vector3 velocitySmoothRef; // SmoothDamp 内部速度缓存

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        animator = GetComponent<Animator>();
        spriteRenderer = GetComponent<SpriteRenderer>();
        spriteAnimator = GetComponent<PlayerSpriteAnimator>();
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

        // 4. 更新动画（优先使用方案 A 的 PlayerSpriteAnimator）
        float currentSpeed = new Vector3(rb.velocity.x, 0f, rb.velocity.z).magnitude;
        if (spriteAnimator != null)
        {
            spriteAnimator.SetMoveSpeed(currentSpeed, moveSpeed);
        }
        else if (animator != null && animator.enabled)
        {
            animator.SetFloat("Speed", currentSpeed);
        }

        // 5. 可选：调试快捷键切换皮肤
        if (enableDebugSkinHotkeys && spriteAnimator != null)
        {
            if (Input.GetKeyDown(previousSkinKey))
                spriteAnimator.PreviousSkin();
            else if (Input.GetKeyDown(nextSkinKey))
                spriteAnimator.NextSkin();
        }
    }

    void FixedUpdate()
    {
        // 6. 物理移动（使用 SmoothDamp 让加速度更平滑）
        currentVelocity = Vector3.SmoothDamp(currentVelocity, targetVelocity, ref velocitySmoothRef, smoothTime);

        // 保留 Y 轴原有的速度（比如重力下落），只修改水平移动 (X, Z)
        rb.velocity = new Vector3(currentVelocity.x, rb.velocity.y, currentVelocity.z);
    }

    /// <summary>按皮肤索引切换角色皮肤</summary>
    public void SetSkin(int skinIndex)
    {
        if (spriteAnimator != null)
            spriteAnimator.SetSkin(skinIndex);
    }

    /// <summary>按皮肤 ID（如 "1(1)", "5"）切换角色皮肤</summary>
    public void SetSkin(string skinId)
    {
        if (spriteAnimator != null)
            spriteAnimator.SetSkin(skinId);
    }
}
