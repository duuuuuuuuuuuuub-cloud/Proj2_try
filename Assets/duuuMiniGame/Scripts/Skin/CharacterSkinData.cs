using UnityEngine;

namespace DuuuMiniGame.Skin
{
    [CreateAssetMenu(fileName = "Skin_New", menuName = "duuuMiniGame/Character Skin Data", order = 1)]
    public class CharacterSkinData : ScriptableObject
    {
        [Header("基础信息")]
        public string skinId;
        public string displayName;

        [Header("序列帧")]
        public Sprite[] idleFrames;
        public Sprite[] runFrames;

        [Header("单独覆盖动画速度（可选）")]
        [Tooltip("勾选后将使用下方自定义 FPS，否则使用 PlayerSpriteAnimator 的全局默认速度")]
        public bool overrideAnimationSpeed;

        [Min(0.1f)]
        public float customIdleFps = 6f;

        [Min(0.1f)]
        public float customRunFps = 10f;

        public Sprite Thumbnail =>
            idleFrames != null && idleFrames.Length > 0
                ? idleFrames[0]
                : (runFrames != null && runFrames.Length > 0 ? runFrames[0] : null);

        public float GetIdleFps(float defaultIdleFps) =>
            overrideAnimationSpeed ? Mathf.Max(0.1f, customIdleFps) : Mathf.Max(0.1f, defaultIdleFps);

        public float GetRunFps(float defaultRunFps) =>
            overrideAnimationSpeed ? Mathf.Max(0.1f, customRunFps) : Mathf.Max(0.1f, defaultRunFps);
    }
}
