using UnityEngine;

namespace GameLogic
{
    /// <summary>
    /// 轻量级 UI 植物微风摆动组件：零外部依赖，通过正弦波驱动局部旋转与呼吸缩放。
    /// 建议挂载在以底部或根部为 Pivot 的前景树叶 Image 上。
    /// </summary>
    [DisallowMultipleComponent]
    public class UIFoliageSway : MonoBehaviour
    {
        [Header("微风摆动")]
        [SerializeField, Min(0f)] private float swayAngle = 2.8f;
        [SerializeField, Min(0f)] private float swaySpeed = 1.6f;
        [SerializeField] private float phaseOffset = 0f;

        [Header("微幅呼吸")]
        [SerializeField, Range(0f, 0.15f)] private float breathScaleY = 0.022f;
        [SerializeField, Range(0f, 0.1f)] private float breathScaleX = 0.01f;

        [Header("时间与阵风")]
        [SerializeField] private bool useUnscaledTime = false;
        [SerializeField, Min(0.5f)] private float gustDecaySpeed = 2.2f;

        private Quaternion _baseRotation;
        private Vector3 _baseScale;
        private float _gustStrength = 1f;
        private float _gustPhaseBoost;

        private void Awake()
        {
            _baseRotation = transform.localRotation;
            _baseScale = transform.localScale;
        }

        private void Update()
        {
            float t = useUnscaledTime ? Time.unscaledTime : Time.time;
            float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;

            if (_gustStrength > 1.001f)
            {
                _gustStrength = Mathf.MoveTowards(_gustStrength, 1f, gustDecaySpeed * dt);
                _gustPhaseBoost += (_gustStrength - 1f) * dt * 2.5f;
            }

            float phase = t * swaySpeed + phaseOffset + _gustPhaseBoost;
            float wave = Mathf.Sin(phase);
            float secondaryWave = Mathf.Sin(phase * 0.63f + 1.1f);

            float angle = (wave * 0.8f + secondaryWave * 0.2f) * swayAngle * _gustStrength;
            transform.localRotation = _baseRotation * Quaternion.Euler(0f, 0f, angle);

            float scaleWave = Mathf.Sin(phase * 1.15f + 0.5f);
            float sx = _baseScale.x * (1f - scaleWave * breathScaleX);
            float sy = _baseScale.y * (1f + scaleWave * breathScaleY);
            transform.localScale = new Vector3(sx, sy, _baseScale.z);
        }

        /// <summary>
        /// 触发一次短暂阵风效果（如消除爆发或胜利时让前景叶片加速轻晃）。
        /// </summary>
        public void TriggerGust(float strengthMultiplier = 2.0f)
        {
            _gustStrength = Mathf.Max(_gustStrength, Mathf.Clamp(strengthMultiplier, 1f, 3.5f));
        }
    }
}
