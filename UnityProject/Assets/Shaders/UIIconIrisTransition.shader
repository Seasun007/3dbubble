Shader "HexBubble/UI/IconIrisTransition"
{
    Properties
    {
        [PerRendererData] _MainTex ("Backdrop Pattern Texture", 2D) = "white" {}
        _Color ("Tint Color", Color) = (1, 1, 1, 1)
        _IconTex ("Cutout Icon (Alpha)", 2D) = "white" {}
        _Scale ("Icon Cutout Scale", Float) = 0.0
        _Aspect ("Screen Aspect (W/H)", Float) = 0.5625
        _Softness ("Edge Softness", Range(0.005, 0.2)) = 0.025
        _RimColor ("Rim Highlight Color", Color) = (0.45, 0.78, 1.0, 0.55)
        _BackdropAlpha ("Backdrop Alpha", Range(0, 1)) = 1.0
        _UseIconTex ("Use Icon Texture", Float) = 1.0
        _PatternScale ("Pattern Scale", Float) = 1.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "False"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            sampler2D _MainTex;
            sampler2D _IconTex;
            fixed4 _Color;
            fixed4 _RimColor;
            float _Scale;
            float _Aspect;
            float _Softness;
            float _BackdropAlpha;
            float _UseIconTex;
            float _PatternScale;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.texcoord = IN.texcoord;
                OUT.color = IN.color * _Color;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                // 1. 等比采样背景图案（竖屏/横屏下猫猫爪印图案都不会拉伸变形）
                float safeAspect = max(0.1, _Aspect);
                float2 bgUV = IN.texcoord - float2(0.5, 0.5);
                if (safeAspect < 1.0)
                    bgUV.x *= safeAspect;
                else
                    bgUV.y /= safeAspect;
                bgUV = bgUV * max(0.2, _PatternScale) + float2(0.5, 0.5);

                fixed4 bg = tex2D(_MainTex, bgUV) * IN.color;

                // 2. 中心图标放大镂空：图标区域内将背景完全消除，露出底层新画面
                float hole = 0.0;
                if (_Scale > 0.0005)
                {
                    float2 centered = IN.texcoord - float2(0.5, 0.5);
                    centered.x *= safeAspect;

                    float2 iconUV = centered / _Scale + float2(0.5, 0.5);

                    if (_UseIconTex > 0.5)
                    {
                        float inBounds =
                            step(0.0, iconUV.x) * step(iconUV.x, 1.0) *
                            step(0.0, iconUV.y) * step(iconUV.y, 1.0);

                        fixed iconA = tex2D(_IconTex, saturate(iconUV)).a * inBounds;
                        hole = smoothstep(0.5 - _Softness, 0.5 + _Softness, iconA);
                    }
                    else
                    {
                        float dist = length(centered) / _Scale;
                        hole = 1.0 - smoothstep(0.5 - _Softness, 0.5 + _Softness, dist);
                    }
                }

                // 图标边缘一圈柔和描边高光，让放大消除轮廓更清晰利落
                float rim = saturate(hole * (1.0 - hole) * 4.0) * _RimColor.a;
                fixed3 finalRgb = lerp(bg.rgb, _RimColor.rgb, rim);
                fixed finalA = saturate((1.0 - hole) * bg.a * _BackdropAlpha);

                return fixed4(finalRgb, finalA);
            }
            ENDCG
        }
    }
}
