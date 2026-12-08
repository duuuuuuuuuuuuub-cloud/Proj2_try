using DuuuMiniGame.Skin;
using UnityEngine;

public class Player : MonoBehaviour
{
    [Header("移动设置")]
    public float moveSpeed = 5f;       // 移动速度
    public float smoothTime = 0.1f;    // 速度平滑时间（让起步和停止更自然）
    public bool moveRelativeToCamera = true; // 跟随当前摄像机朝向移动（适配 Q/E 旋转视角）

    [Header("跳跃设置")]
    public KeyCode jumpKey = KeyCode.Space;
    [Min(0.1f)] public float jumpHeight = 1.8f;           // 跳跃高度（米）
    [Min(0.5f)] public float gravityScale = 2.4f;         // 整体重力倍率（消除月球漂浮感，起跳更利落）
    [Min(1f)] public float fallGravityMultiplier = 1.35f; // 下落阶段相对上升的额外重力倍率（温和自然）
    [Min(1f)] public float lowJumpMultiplier = 1.8f;      // 提前松开空格时的重力倍率（支持轻按小跳/长按大跳）
    [Min(1f)] public float maxFallSpeed = 22f;            // 最大下落速度限制（防高处穿模）
    [Min(0f)] public float coyoteTime = 0.1f;             // 离地缓冲时间（边缘起跳更顺手）
    [Min(0f)] public float jumpBufferTime = 0.12f;        // 预输入缓冲时间（落地前按空格也能跳）

    [Header("地面检测")]
    public LayerMask groundLayers = ~0;                // 默认检测所有层（代码内自动忽略自身碰撞体）
    [Min(0.05f)] public float groundCheckRadius = 0.35f;
    public float groundCheckYOffset = 0.05f;

    [Header("换肤调试快捷键（可选）")]
    public bool enableDebugSkinHotkeys = true;
    public KeyCode previousSkinKey = KeyCode.LeftBracket;  // [ 键，避免与 Q/E 旋转视角冲突
    public KeyCode nextSkinKey = KeyCode.RightBracket;     // ] 键

    public bool IsGrounded { get; private set; }
    public bool InputEnabled { get; private set; } = true;

    private Rigidbody rb;
    private Collider playerCollider;
    private Animator animator;
    private SpriteRenderer spriteRenderer;
    private PlayerSpriteAnimator spriteAnimator;

    private Vector3 currentVelocity;   // 当前移动速度
    private Vector3 targetVelocity;    // 目标移动速度
    private Vector3 velocitySmoothRef; // SmoothDamp 内部速度缓存

    private float coyoteTimer;
    private float jumpBufferTimer;
    private float jumpIgnoreGroundTimer;
    private bool isJumpKeyHeld;
    private readonly Collider[] groundHits = new Collider[8];

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        playerCollider = GetComponent<Collider>();
        animator = GetComponent<Animator>();
        spriteRenderer = GetComponent<SpriteRenderer>();
        spriteAnimator = GetComponent<PlayerSpriteAnimator>();

        if (rb != null)
        {
            // 开启物理插值，消除跳跃和移动时的画面帧抖动
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }
    }

    void Update()
    {
        if (!InputEnabled)
        {
            targetVelocity = Vector3.zero;
            if (spriteAnimator != null)
                spriteAnimator.SetMoveSpeed(0f, moveSpeed);
            return;
        }

        // 1. 获取输入（水平为左右，垂直为前后）
        float inputX = Input.GetAxisRaw("Horizontal");
        float inputZ = Input.GetAxisRaw("Vertical");

        // 2. 构建3D空间中的移动向量（默认跟随主摄像机水平朝向）
        Vector3 inputDir = GetMoveDirection(inputX, inputZ);
        targetVelocity = inputDir * moveSpeed;

        // 3. 记录空格跳跃输入与按住状态（支持轻按小跳/长按大跳）
        isJumpKeyHeld = Input.GetKey(jumpKey);
        if (Input.GetKeyDown(jumpKey))
        {
            jumpBufferTimer = jumpBufferTime;
        }
        else if (jumpBufferTimer > 0f)
        {
            jumpBufferTimer -= Time.deltaTime;
        }

        // 4. 控制角色左右翻转（Sprite翻转）
        if (inputX > 0.01f)
        {
            spriteRenderer.flipX = false; // 假设原图面朝右
        }
        else if (inputX < -0.01f)
        {
            spriteRenderer.flipX = true;
        }

        // 5. 更新动画（优先使用方案 A 的 PlayerSpriteAnimator）
        float currentSpeed = new Vector3(rb.velocity.x, 0f, rb.velocity.z).magnitude;
        if (spriteAnimator != null)
        {
            spriteAnimator.SetMoveSpeed(currentSpeed, moveSpeed);
        }
        else if (animator != null && animator.enabled)
        {
            animator.SetFloat("Speed", currentSpeed);
        }

        // 6. 可选：调试快捷键切换皮肤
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
        float dt = Time.fixedDeltaTime;

        // 1. 更新地面检测与土狼时间（起跳瞬间短暂忽略地面检测，避免刚起跳被误判落地）
        if (jumpIgnoreGroundTimer > 0f)
        {
            jumpIgnoreGroundTimer -= dt;
            IsGrounded = false;
        }
        else
        {
            IsGrounded = CheckGrounded();
        }

        if (IsGrounded && rb.velocity.y <= 0.1f)
        {
            coyoteTimer = coyoteTime;
        }
        else if (coyoteTimer > 0f)
        {
            coyoteTimer -= dt;
        }

        // 2. 物理水平移动（显式传入 fixedDeltaTime，保证与物理步长同步）
        currentVelocity = Vector3.SmoothDamp(currentVelocity, targetVelocity, ref velocitySmoothRef, smoothTime, Mathf.Infinity, dt);
        float verticalVelocity = rb.velocity.y;
        float baseGravity = Physics.gravity.y; // 默认 -9.81

        // 3. 触发跳跃（按实际生效重力反推初速度，保证高度精确等于 jumpHeight）
        if (jumpBufferTimer > 0f && coyoteTimer > 0f)
        {
            float effectiveGravity = Mathf.Abs(baseGravity) * gravityScale;
            verticalVelocity = Mathf.Sqrt(2f * effectiveGravity * jumpHeight);
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
            jumpIgnoreGroundTimer = 0.1f;
            IsGrounded = false;
        }
        else if (!IsGrounded)
        {
            // 仅在空中施加自定义分段重力，避免在地面/斜坡上被额外下压
            float targetScale = gravityScale;
            if (verticalVelocity < 0f)
            {
                targetScale *= fallGravityMultiplier;
            }
            else if (!isJumpKeyHeld)
            {
                targetScale *= lowJumpMultiplier;
            }

            // Unity 自带 1 倍重力，这里补足剩余 (targetScale - 1) 倍
            verticalVelocity += baseGravity * (targetScale - 1f) * dt;
            if (verticalVelocity < -maxFallSpeed)
                verticalVelocity = -maxFallSpeed;
        }

        rb.velocity = new Vector3(currentVelocity.x, verticalVelocity, currentVelocity.z);
    }

    private Vector3 GetMoveDirection(float inputX, float inputZ)
    {
        if (Mathf.Approximately(inputX, 0f) && Mathf.Approximately(inputZ, 0f))
            return Vector3.zero;

        if (moveRelativeToCamera && Camera.main != null)
        {
            Transform cam = Camera.main.transform;
            Vector3 forward = cam.forward;
            forward.y = 0f;
            forward.Normalize();

            Vector3 right = cam.right;
            right.y = 0f;
            right.Normalize();

            return (right * inputX + forward * inputZ).normalized;
        }

        return new Vector3(inputX, 0f, inputZ).normalized;
    }

    private bool CheckGrounded()
    {
        Vector3 checkPos = GetGroundCheckPosition();
        int hitCount = Physics.OverlapSphereNonAlloc(
            checkPos,
            groundCheckRadius,
            groundHits,
            groundLayers,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitCount; i++)
        {
            Collider hit = groundHits[i];
            if (hit != null && !hit.transform.IsChildOf(transform))
                return true;
        }

        return false;
    }

    private Vector3 GetGroundCheckPosition()
    {
        if (playerCollider != null)
        {
            Bounds b = playerCollider.bounds;
            return new Vector3(b.center.x, b.min.y + groundCheckYOffset, b.center.z);
        }

        return transform.position + Vector3.up * groundCheckYOffset;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = IsGrounded ? Color.green : Color.red;
        Gizmos.DrawWireSphere(GetGroundCheckPosition(), groundCheckRadius);
    }

    /// <summary>启用或禁用玩家输入控制（打开 UI 时调用）</summary>
    public void SetInputEnabled(bool enabled)
    {
        InputEnabled = enabled;
        if (!enabled)
        {
            targetVelocity = Vector3.zero;
            currentVelocity = Vector3.zero;
            velocitySmoothRef = Vector3.zero;
            jumpBufferTimer = 0f;

            if (rb != null)
                rb.velocity = new Vector3(0f, rb.velocity.y, 0f);

            if (spriteAnimator != null)
                spriteAnimator.SetMoveSpeed(0f, moveSpeed);
        }
    }

    /// <summary>安全瞬移到指定世界坐标并彻底清零物理速度（用于 CheckPoint 重生）</summary>
    public void TeleportTo(Vector3 worldPosition)
    {
        targetVelocity = Vector3.zero;
        currentVelocity = Vector3.zero;
        velocitySmoothRef = Vector3.zero;
        jumpBufferTimer = 0f;
        coyoteTimer = 0f;
        jumpIgnoreGroundTimer = 0f;

        if (rb != null)
        {
            rb.velocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = worldPosition;
        }

        transform.position = worldPosition;

        if (spriteAnimator != null)
            spriteAnimator.SetMoveSpeed(0f, moveSpeed);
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
