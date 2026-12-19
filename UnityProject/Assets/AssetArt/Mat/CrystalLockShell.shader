Shader "Custom/CrystalLockShell"
{
    Properties
    {
        _ShellColor ("外壳底色 (Crystal Tint)", Color) = (0.78, 0.94, 1.0, 0.24)
        _RimColor ("边缘冰晶高光 (Fresnel Rim Color)", Color) = (0.94, 0.99, 1.0, 1.0)
        _RimPower ("边缘锐度 (Fresnel Power)", Range(1.0, 5.0)) = 2.0
        _RimIntensity ("边缘亮度 (Rim Intensity)", Range(0.0, 2.0)) = 1.15
        _SpecIntensity ("顶部弧形反光 (Specular Gloss)", Range(0.0, 1.5)) = 0.85
        _FacetStrength ("晶面微纹理 (Facet Shimmer)", Range(0.0, 0.4)) = 0.14
        _CustomLightDir ("顶部光源方向 (View XYZ)", Vector) = (-0.25, 0.68, -0.69, 0.0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }
        LOD 150

        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            CGPROGRAM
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
                float3 objNormal : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 _ShellColor;
            float4 _RimColor;
            float _RimPower;
            float _RimIntensity;
            float _SpecIntensity;
            float _FacetStrength;
            float4 _CustomLightDir;

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.viewNormal = normalize(mul((float3x3)UNITY_MATRIX_IT_MV, v.normal));
                o.objNormal = normalize(v.normal);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);

                float3 N = normalize(i.viewNormal);
                float3 V = float3(0.0, 0.0, 1.0);
                float3 L = normalize(float3(_CustomLightDir.x, _CustomLightDir.y, -_CustomLightDir.z));

                float NdotV = saturate(dot(N, V));
                // 1. Crisp icy Fresnel rim (makes the 3D crystal shell silhouette pop clearly!)
                float fresnel = pow(1.0 - NdotV, _RimPower);
                float outerEdge = smoothstep(0.35, 0.92, 1.0 - NdotV);

                // 2. Subtle crystalline diagonal facet shimmer (gives solid frozen-shell feel without hiding ball color)
                float3 on = normalize(i.objNormal);
                float facet = sin(on.x * 11.0 + on.y * 9.0) * sin(on.y * 10.0 - on.z * 8.0);
                float facetHighlight = smoothstep(0.35, 0.95, abs(facet)) * _FacetStrength;

                // 3. Curved overhead crystal specular glint
                float3 H = normalize(L + V);
                float NdotH = saturate(dot(N, H));
                float specBroad = pow(NdotH, 16.0) * 0.42;
                float specSharp = pow(NdotH, 96.0) * _SpecIntensity;

                // Combine color: cool translucent crystal tint + bright white-ice rim + specular
                float3 col = lerp(_ShellColor.rgb, _RimColor.rgb, saturate(fresnel * 0.85 + facetHighlight));
                col += _RimColor.rgb * (specBroad + specSharp);

                // Alpha: very clear in the center (~0.18) so the colored ball inside is 100% readable,
                // strong frosted crystal ring along the outer rim (~0.88)
                float alpha = saturate(_ShellColor.a * 0.75 + fresnel * _RimIntensity * 0.72 + outerEdge * 0.28 + facetHighlight * 0.45 + specSharp * 0.75);

                return fixed4(saturate(col), alpha);
            }
            ENDCG
        }
    }
    FallBack Off
}
