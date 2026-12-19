Shader "Custom/StoneBall"
{
    Properties
    {
        _MainTex ("手绘岩石贴图 (Stylized Stone Albedo)", 2D) = "white" {}
        _TintColor ("整体色调微调 (Tint)", Color) = (0.96, 0.98, 1.0, 1.0)
        _ShadowTint ("暗部阴影色 (Shadow Tint)", Color) = (0.50, 0.55, 0.63, 1.0)
        _TexScale ("石纹缩放 (Triplanar Scale)", Range(0.3, 2.0)) = 0.68
        _Contrast ("石纹清晰度 (Texture Contrast)", Range(0.8, 1.6)) = 1.18
        _SpecIntensity ("顶部微高光 (Satin Specular)", Range(0.0, 0.8)) = 0.24
        _RimColor ("边缘轮廓光 (Rim Color)", Color) = (0.90, 0.94, 0.98, 1.0)
        _RimIntensity ("边缘光强度 (Rim Intensity)", Range(0.0, 1.0)) = 0.36
        _CustomLightDir ("顶部光源方向 (View XYZ)", Vector) = (-0.36, 0.66, -0.66, 0.0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }
        LOD 150

        Pass
        {
            Cull Back
            ZWrite On

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 viewNormal : TEXCOORD0;
                float3 objPos : TEXCOORD1;
                float3 objNormal : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            sampler2D _MainTex;
            float4 _TintColor;
            float4 _ShadowTint;
            float _TexScale;
            float _Contrast;
            float _SpecIntensity;
            float4 _RimColor;
            float _RimIntensity;
            float4 _CustomLightDir;

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.viewNormal = normalize(mul((float3x3)UNITY_MATRIX_IT_MV, v.normal));
                o.objPos = v.vertex.xyz;
                o.objNormal = normalize(v.normal);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);

                // 1. Sharp object-space triplanar mapping (zero UV seams, zero pole pinching, rolls naturally in 3D!)
                float3 blend = pow(abs(normalize(i.objNormal)), 6.0);
                blend /= max(blend.x + blend.y + blend.z, 0.0001);

                float3 p = i.objPos * _TexScale + 0.5;
                fixed3 texX = tex2D(_MainTex, p.yz).rgb;
                fixed3 texY = tex2D(_MainTex, p.xz).rgb;
                fixed3 texZ = tex2D(_MainTex, p.xy).rgb;
                float3 albedo = texX * blend.x + texY * blend.y + texZ * blend.z;

                // Boost stone bevel & crack crispness so it stays super readable at small ball size
                albedo = saturate((albedo - 0.5) * _Contrast + 0.5) * _TintColor.rgb;

                // 2. Clean 3D storybook spherical shading (harmonizes with glossy jelly balls while feeling solid matte stone)
                float3 N = normalize(i.viewNormal);
                float3 V = float3(0.0, 0.0, 1.0);
                float3 L = normalize(float3(_CustomLightDir.x, _CustomLightDir.y, -_CustomLightDir.z));

                float NdotL = dot(N, L);
                float wrapDiff = saturate((NdotL + 0.45) / 1.45);
                float3 litFactor = lerp(_ShadowTint.rgb, float3(1.12, 1.12, 1.10), wrapDiff);

                // Soft bottom AO for plump 3D sphere volume
                float bottomAO = lerp(0.76, 1.0, saturate(N.y * 0.55 + 0.55));

                // Subtle smooth-carved-stone top sheen (brighter on raised facets, suppressed in dark cracks)
                float luma = dot(albedo, float3(0.299, 0.587, 0.114));
                float crackSuppress = smoothstep(0.28, 0.58, luma);
                float3 H = normalize(L + V);
                float spec = pow(saturate(dot(N, H)), 24.0) * _SpecIntensity * crackSuppress;

                // Clean spherical rim light so dark stone edges stay distinct against the board & neighbors
                float rim = pow(1.0 - saturate(dot(N, V)), 2.6) * _RimIntensity;

                float3 finalCol = albedo * litFactor * bottomAO;
                finalCol += float3(0.96, 0.98, 1.0) * spec;
                finalCol += _RimColor.rgb * rim * (0.45 + 0.55 * crackSuppress);

                return fixed4(saturate(finalCol), 1.0);
            }
            ENDCG
        }
    }
    FallBack "Diffuse"
}
