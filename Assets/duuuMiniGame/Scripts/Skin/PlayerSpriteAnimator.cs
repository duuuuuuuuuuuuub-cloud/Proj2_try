using System;
using UnityEngine;

namespace DuuuMiniGame.Skin
{
    [DisallowMultipleComponent]
    public class PlayerSpriteAnimator : MonoBehaviour
    {
        [Header("引用")]
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private CharacterSkinDatabase skinDatabase;
        [SerializeField] private int defaultSkinIndex = 0;

        [Header("动画速度（帧/秒，可单独调整）")]
        [Min(0.1f)] public float idleFps = 6f;
        [Min(0.1f)] public float runFps = 10f;

        [Header("状态切换")]
        [Tooltip("水平移动速度超过该值时播放 Run，否则播放 Idle")]
        [Min(0f)] public float moveSpeedThreshold = 0.1f;

        [Tooltip("可选：是否让 Run 动画速度随实际移动速度按比例缩放")]
        public bool scaleRunSpeedWithMovement = false;
        [Range(0.25f, 1f)] public float minRunSpeedScale = 0.6f;
        [Range(1f, 2.5f)] public float maxRunSpeedScale = 1.5f;

        public CharacterSkinData CurrentSkin { get; private set; }
        public int CurrentSkinIndex { get; private set; } = -1;
        public bool IsMoving { get; private set; }

        public event Action<CharacterSkinData> OnSkinChanged;

        private float _frameTimer;
        private int _frameIndex;
        private float _runSpeedScale = 1f;

        private void Reset()
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
        }

        private void Awake()
        {
            if (spriteRenderer == null)
                spriteRenderer = GetComponent<SpriteRenderer>();

            // 若对象上仍挂有旧的 Animator，自动禁用以防每帧覆盖 SpriteRenderer.sprite
            var legacyAnimator = GetComponent<Animator>();
            if (legacyAnimator != null && legacyAnimator.enabled)
            {
                legacyAnimator.enabled = false;
                Debug.LogWarning("[PlayerSpriteAnimator] 检测到同对象上的旧 Animator，已自动禁用以避免覆盖皮肤 Sprite。", this);
            }

            if (skinDatabase != null && skinDatabase.Count > 0)
            {
                SetSkin(defaultSkinIndex);
            }
        }

        private void Update()
        {
            if (spriteRenderer == null || CurrentSkin == null)
                return;

            Sprite[] frames = GetActiveFrames();
            if (frames == null || frames.Length == 0)
                return;

            float fps = IsMoving
                ? CurrentSkin.GetRunFps(runFps) * (scaleRunSpeedWithMovement ? _runSpeedScale : 1f)
                : CurrentSkin.GetIdleFps(idleFps);

            float frameDuration = 1f / Mathf.Max(0.1f, fps);
            _frameTimer += Time.deltaTime;

            if (_frameTimer >= frameDuration)
            {
                int steps = Mathf.FloorToInt(_frameTimer / frameDuration);
                _frameTimer -= steps * frameDuration;
                _frameIndex = (_frameIndex + steps) % frames.Length;
                spriteRenderer.sprite = frames[_frameIndex];
            }
        }

        /// <summary>
        /// 由 Player.cs 每帧调用，更新当前移动状态
        /// </summary>
        public void SetMoveSpeed(float currentSpeed, float referenceMoveSpeed = 5f)
        {
            bool movingNow = currentSpeed > moveSpeedThreshold;

            if (scaleRunSpeedWithMovement && referenceMoveSpeed > 0.01f)
            {
                _runSpeedScale = Mathf.Clamp(currentSpeed / referenceMoveSpeed, minRunSpeedScale, maxRunSpeedScale);
            }
            else
            {
                _runSpeedScale = 1f;
            }

            if (movingNow != IsMoving)
            {
                IsMoving = movingNow;
                _frameIndex = 0;
                _frameTimer = 0f;
                ApplyCurrentFrameImmediately();
            }
        }

        /// <summary>
        /// 按索引切换皮肤（支持循环取模）
        /// </summary>
        public bool SetSkin(int index)
        {
            if (skinDatabase == null || skinDatabase.Count == 0)
            {
                Debug.LogWarning("[PlayerSpriteAnimator] 未配置 SkinDatabase 或皮肤列表为空。", this);
                return false;
            }

            int normalizedIndex = ((index % skinDatabase.Count) + skinDatabase.Count) % skinDatabase.Count;
            CharacterSkinData skin = skinDatabase.GetByIndex(normalizedIndex);
            if (skin == null)
                return false;

            CurrentSkinIndex = normalizedIndex;
            ApplySkin(skin);
            return true;
        }

        /// <summary>
        /// 按皮肤 ID（如 "1(1)", "5"）切换皮肤
        /// </summary>
        public bool SetSkin(string skinId)
        {
            if (skinDatabase == null)
            {
                Debug.LogWarning("[PlayerSpriteAnimator] 未配置 SkinDatabase。", this);
                return false;
            }

            int index = skinDatabase.GetIndexById(skinId);
            if (index < 0)
            {
                Debug.LogWarning($"[PlayerSpriteAnimator] 未找到 skinId = \"{skinId}\" 的皮肤。", this);
                return false;
            }

            return SetSkin(index);
        }

        /// <summary>
        /// 直接传入 CharacterSkinData 资产切换皮肤
        /// </summary>
        public void SetSkin(CharacterSkinData skin)
        {
            if (skin == null)
                return;

            CurrentSkinIndex = skinDatabase != null ? skinDatabase.GetIndexById(skin.skinId) : -1;
            ApplySkin(skin);
        }

        public void NextSkin()
        {
            if (skinDatabase == null || skinDatabase.Count == 0)
                return;
            SetSkin(CurrentSkinIndex + 1);
        }

        public void PreviousSkin()
        {
            if (skinDatabase == null || skinDatabase.Count == 0)
                return;
            SetSkin(CurrentSkinIndex - 1);
        }

        public void SetIdleFps(float fps)
        {
            idleFps = Mathf.Max(0.1f, fps);
        }

        public void SetRunFps(float fps)
        {
            runFps = Mathf.Max(0.1f, fps);
        }

        private void ApplySkin(CharacterSkinData skin)
        {
            CurrentSkin = skin;
            ApplyCurrentFrameImmediately();
            OnSkinChanged?.Invoke(skin);
        }

        private void ApplyCurrentFrameImmediately()
        {
            if (spriteRenderer == null || CurrentSkin == null)
                return;

            Sprite[] frames = GetActiveFrames();
            if (frames == null || frames.Length == 0)
                return;

            _frameIndex %= frames.Length;
            spriteRenderer.sprite = frames[_frameIndex];
        }

        private Sprite[] GetActiveFrames()
        {
            if (CurrentSkin == null)
                return null;

            Sprite[] primary = IsMoving ? CurrentSkin.runFrames : CurrentSkin.idleFrames;
            if (primary != null && primary.Length > 0)
                return primary;

            return IsMoving ? CurrentSkin.idleFrames : CurrentSkin.runFrames;
        }
    }
}
