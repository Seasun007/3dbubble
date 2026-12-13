using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace GameLogic
{
    /// <summary>
    /// 休闲卡通文字样式组件（挂在 UnityEngine.UI.Text 上）：
    /// 在单次网格重建中依次绘制：柔和投影 -> 3D底部厚度立体边 -> 8方向圆润卡通描边 -> 逐字垂直渐变文字。
    /// 支持 Edit Mode 实时预览与 RichText 富文本标签。
    /// </summary>
    [AddComponentMenu("UI/Effects/Cartoon Text Style")]
    [RequireComponent(typeof(Graphic))]
    [DisallowMultipleComponent]
    public class UICartoonTextStyle : BaseMeshEffect
    {
        private static readonly Vector2[] OutlineDirections =
        {
            new Vector2( 1f,  0f),
            new Vector2(-1f,  0f),
            new Vector2( 0f,  1f),
            new Vector2( 0f, -1f),
            new Vector2( 0.7071f,  0.7071f),
            new Vector2(-0.7071f,  0.7071f),
            new Vector2( 0.7071f, -0.7071f),
            new Vector2(-0.7071f, -0.7071f),
        };

        [Header("垂直渐变（逐字顶部→底部）")]
        [SerializeField] private bool enableGradient = true;
        [SerializeField] private Color topColor = new Color(1f, 0.99f, 0.93f, 1f);
        [SerializeField] private Color bottomColor = new Color(1f, 0.80f, 0.28f, 1f);

        [Header("8方向圆润描边")]
        [SerializeField] private bool enableOutline = true;
        [SerializeField] private Color outlineColor = new Color(0.32f, 0.12f, 0.03f, 1f);
        [SerializeField, Range(0f, 8f)] private float outlineWidth = 3.2f;

        [Header("3D 底部立体厚度")]
        [SerializeField] private bool enableBevel = true;
        [SerializeField] private Color bevelColor = new Color(0.42f, 0.16f, 0.04f, 1f);
        [SerializeField] private Vector2 bevelOffset = new Vector2(0f, -4.5f);

        [Header("柔和投影")]
        [SerializeField] private bool enableShadow = true;
        [SerializeField] private Color shadowColor = new Color(0.18f, 0.06f, 0.01f, 0.45f);
        [SerializeField] private Vector2 shadowOffset = new Vector2(0f, -8.5f);

        private readonly List<UIVertex> _sourceVerts = new List<UIVertex>(128);
        private readonly List<UIVertex> _outputVerts = new List<UIVertex>(1024);

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh == null || vh.currentVertCount == 0)
                return;

            _sourceVerts.Clear();
            vh.GetUIVertexStream(_sourceVerts);
            int srcCount = _sourceVerts.Count;
            if (srcCount == 0)
                return;

            _outputVerts.Clear();

            // 1. 柔和投影（最底层）
            if (enableShadow && shadowColor.a > 0.001f)
            {
                AppendOffsetCopy(_sourceVerts, shadowOffset.x, shadowOffset.y, shadowColor);
            }

            // 2. 3D 底部立体厚度（居中 + 左右微扩，边缘与描边齐平）
            if (enableBevel && bevelColor.a > 0.001f)
            {
                float bevelSpread = enableOutline ? outlineWidth * 0.65f : 0f;
                if (bevelSpread > 0.1f)
                {
                    AppendOffsetCopy(_sourceVerts, bevelOffset.x - bevelSpread, bevelOffset.y, bevelColor);
                    AppendOffsetCopy(_sourceVerts, bevelOffset.x + bevelSpread, bevelOffset.y, bevelColor);
                }
                AppendOffsetCopy(_sourceVerts, bevelOffset.x, bevelOffset.y, bevelColor);
            }

            // 3. 8 方向圆润卡通描边
            if (enableOutline && outlineWidth > 0.01f && outlineColor.a > 0.001f)
            {
                for (int d = 0; d < OutlineDirections.Length; d++)
                {
                    Vector2 dir = OutlineDirections[d];
                    AppendOffsetCopy(_sourceVerts, dir.x * outlineWidth, dir.y * outlineWidth, outlineColor);
                }
            }

            // 4. 主文字层（逐字垂直渐变，保留 RichText <color> 染色）
            if (enableGradient)
            {
                AppendGradientMain(_sourceVerts);
            }
            else
            {
                _outputVerts.AddRange(_sourceVerts);
            }

            vh.Clear();
            vh.AddUIVertexTriangleStream(_outputVerts);
        }

        private void AppendOffsetCopy(List<UIVertex> source, float offsetX, float offsetY, Color effectColor)
        {
            int count = source.Count;
            if (_outputVerts.Count + count > 64000)
                return;

            for (int i = 0; i < count; i++)
            {
                UIVertex v = source[i];
                Vector3 p = v.position;
                p.x += offsetX;
                p.y += offsetY;
                v.position = p;

                Color32 c = effectColor;
                c.a = (byte)((c.a * v.color.a) / 255);
                v.color = c;
                _outputVerts.Add(v);
            }
        }

        private void AppendGradientMain(List<UIVertex> source)
        {
            int count = source.Count;
            // 每个字符由 2 个三角形（6 个顶点）组成，逐字归一化 Y 轴使不同字号都能呈现完整渐变
            for (int i = 0; i < count; i += 6)
            {
                int end = Mathf.Min(i + 6, count);
                float minY = float.MaxValue;
                float maxY = float.MinValue;
                for (int j = i; j < end; j++)
                {
                    float y = source[j].position.y;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }

                float height = maxY - minY;
                bool hasHeight = height > 0.001f;

                for (int j = i; j < end; j++)
                {
                    UIVertex v = source[j];
                    float t = hasHeight ? Mathf.Clamp01((v.position.y - minY) / height) : 1f;
                    Color grad = Color.Lerp(bottomColor, topColor, t);
                    Color baseCol = v.color;
                    v.color = new Color(
                        baseCol.r * grad.r,
                        baseCol.g * grad.g,
                        baseCol.b * grad.b,
                        baseCol.a * grad.a);
                    _outputVerts.Add(v);
                }
            }
        }
    }
}
