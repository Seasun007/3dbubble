Shader "Custom/StylizedMarbleBall"
{
    Properties
    {
        [Header(Base Colors)]
        _Color ("主颜色 (Main Color)", Color) = (0.98, 0.72, 0.04, 1.0)
        _ShadowColor ("暗部颜色 (Rich Shadow Color)", Color) = (0.58, 0.24, 0.01, 1.0)
        _DiffuseWrap ("明暗过渡柔和度 (Half-Lambert Wrap)", Range(0.2, 0.85)) = 0.52
        _ShadowSharpness ("明暗体积对比度 (Shadow Contrast)", Range(0.8, 3.5)) = 1.45

        [Header(Light Direction)]
        [Toggle] _UseViewSpaceLight ("使用屏幕固定顶部光源 (View-Space Light)", Float) = 1.0
        _CustomLightDir ("固定光源方向 (View/World XYZ)", Vector) = (-0.22, 0.68, -0.70, 0.0)

        [Header(Glossy Glass and Studio Reflection)]
        _SpecColor1 ("高光反光色 (Reflection Color)", Color) = (1.0, 0.99, 0.96, 1.0)
        _GlossReflection ("玻璃漆面反光总强度 (Gloss Reflection)", Range(0.0, 1.5)) = 1.0
        _SpecSize ("高光聚拢大小 (Glint Size)", Range(0.002, 0.15)) = 0.022
        _SpecSmoothness ("高光羽化度 (Glint Softness)", Range(0.005, 0.10)) = 0.028
        _SpecIntensity ("顶部弧形反光亮度 (Overhead Softbox)", Range(0.0, 1.5)) = 0.85
        _CoatIntensity ("清漆广域光泽 (Clear Coat Sheen)", Range(0.0, 1.0)) = 0.38
        _CoatRoughness ("清漆聚拢度 (Clear Coat Power)", Range(4.0, 48.0)) = 12.0

        [Header(Subsurface Caustic and Edge Volume)]
        _RimColor ("内部折射透光色 (Caustic & Bounce Color)", Color) = (1.0, 0.88, 0.35, 1.0)
        _BounceIntensity ("底部玻璃透射亮斑 (Bottom Caustic Glow)", Range(0.0, 1.0)) = 0.42
        _EdgeDarkening ("球体边缘立体压暗 (Silhouette Edge AO)", Range(0.0, 1.0)) = 0.48
        _RimPower ("边缘压暗宽度 (Edge Vignette Power)", Range(1.2, 5.0)) = 2.6
        _RimIntensity ("上缘玻璃天光反射 (Upper Fresnel Sky Rim)", Range(0.0, 0.8)) = 0.28

        [Header(Contact Ambient Occlusion)]
        _BottomAO ("底部接触阴影 (Bottom Contact AO)", Range(0.0, 1.0)) = 0.42
        _BottomAOColor ("底部环境色 (Bottom AO Tint)", Color) = (0.18, 0.08, 0.03, 1.0)

        [Header(Special Style)]
        _MetallicFactor ("金属质感 (Metallic Gold Sheen)", Range(0.0, 1.0)) = 0.0
        _CrystalFactor ("冰晶质感 (Crystal Inner Facet)", Range(0.0, 1.0)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "LightMode" = "ForwardBase"
        }
        LOD 200

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile_instancing

            #include "UnityCG.cginc"
            #include "AutoLight.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldNormal : TEXCOORD0;
                float3 viewNormal : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                float3 viewDir : TEXCOORD3;
                SHADOW_COORDS(4)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float4, _ShadowColor)
                UNITY_DEFINE_INSTANCED_PROP(float4, _RimColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _MetallicFactor)
                UNITY_DEFINE_INSTANCED_PROP(float, _CrystalFactor)
            UNITY_INSTANCING_BUFFER_END(Props)

            float _DiffuseWrap;
            float _ShadowSharpness;
            float _UseViewSpaceLight;
            float4 _CustomLightDir;

            float4 _SpecColor1;
            float _GlossReflection;
            float _SpecSize;
            float _SpecSmoothness;
            float _SpecIntensity;
            float _CoatIntensity;
            float _CoatRoughness;

            float _BounceIntensity;
            float _EdgeDarkening;
            float _RimPower;
            float _RimIntensity;

            float _BottomAO;
            float4 _BottomAOColor;

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.viewNormal = normalize(mul((float3x3)UNITY_MATRIX_IT_MV, v.normal));
                o.viewDir = normalize(UnityWorldSpaceViewDir(o.worldPos));
                TRANSFER_SHADOW(o);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);

                float4 mainCol = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                float4 shadowCol = UNITY_ACCESS_INSTANCED_PROP(Props, _ShadowColor);
                float4 rimCol = UNITY_ACCESS_INSTANCED_PROP(Props, _RimColor);
                float metallic = UNITY_ACCESS_INSTANCED_PROP(Props, _MetallicFactor);
                float crystal = UNITY_ACCESS_INSTANCED_PROP(Props, _CrystalFactor);

                float3 N_world = normalize(i.worldNormal);
                float3 N_view = normalize(i.viewNormal);
                float3 V_world = normalize(i.viewDir);

                float3 N = (_UseViewSpaceLight > 0.5) ? N_view : N_world;
                float3 L;
                float3 V;

                if (_UseViewSpaceLight > 0.5)
                {
                    L = normalize(float3(_CustomLightDir.x, _CustomLightDir.y, -_CustomLightDir.z));
                    V = float3(0.0, 0.0, 1.0);
                }
                else
                {
                    L = normalize(_WorldSpaceLightPos0.w == 0 ? _WorldSpaceLightPos0.xyz : _CustomLightDir.xyz);
                    V = V_world;
                }

                float NdotL = dot(N, L);
                float NdotV = saturate(dot(N, V));

                // 1. Vibrant Stylized Diffuse (juicy saturated core, rich warm/deep shadow)
                float halfLambert = saturate(NdotL * _DiffuseWrap + (1.0 - _DiffuseWrap));
                float diffuseTerm = pow(halfLambert, _ShadowSharpness);

                fixed shadowAtten = SHADOW_ATTENUATION(i);
                diffuseTerm *= lerp(0.80, 1.0, shadowAtten);

                float3 col = lerp(shadowCol.rgb, mainCol.rgb, diffuseTerm);

                // View-space reflection vector for realistic curved glass/metallic MatCap reflections
                float3 R = reflect(-V, N);

                // 2. Metallic Gold Mirror-like Reflection (for top golden bead rows)
                if (metallic > 0.001)
                {
                    float3 deepGold = shadowCol.rgb * 0.58;
                    float3 midGold = mainCol.rgb * 1.08;
                    float3 brightCreamGold = float3(1.0, 0.96, 0.72);
                    // Horizon reflection band + overhead bright dome
                    float skyReflect = smoothstep(-0.15, 0.75, R.y);
                    float horizonDip = 1.0 - smoothstep(0.0, 0.35, abs(R.y + 0.12));
                    float3 metalEnv = lerp(deepGold, midGold, skyReflect);
                    metalEnv = lerp(metalEnv, deepGold * 0.85, horizonDip * 0.45);
                    metalEnv = lerp(metalEnv, brightCreamGold, smoothstep(0.45, 0.92, R.y) * 0.78);
                    col = lerp(col, metalEnv, metallic);
                }

                // 3. Crystal Ice Facet Glow (for the bright cyan crystal balls)
                if (crystal > 0.001)
                {
                    float innerCore = smoothstep(0.20, 0.75, NdotV);
                    float upperIce = smoothstep(0.15, 0.85, N.y) * 0.55;
                    float3 crystalBright = lerp(mainCol.rgb, float3(0.82, 0.98, 1.0), 0.65);
                    col = lerp(col, crystalBright, saturate(innerCore * 0.35 + upperIce) * crystal);
                }

                // 4. Glass Caustic / Subsurface Light Concentration (bright internal glow in lower-inner dome)
                float3 causticDir = normalize(float3(-L.x * 0.45, -0.55, 0.68));
                float causticDot = saturate(dot(N, causticDir));
                float insetMask = smoothstep(0.16, 0.52, NdotV) * (1.0 - smoothstep(0.62, 0.96, NdotV));
                float causticGlow = pow(causticDot, 2.2) * insetMask * _BounceIntensity;
                float3 causticColor = lerp(mainCol.rgb * 1.15, rimCol.rgb, 0.55);
                col = lerp(col, causticColor, saturate(causticGlow));

                // 5. Spherical Silhouette Edge Darkening (keeps crisp 3D roundness between packed balls)
                float edgeFactor = pow(1.0 - NdotV, _RimPower);
                float3 darkContour = shadowCol.rgb * 0.48;
                col = lerp(col, darkContour, saturate(edgeFactor * _EdgeDarkening));

                // Upper Grazing Fresnel Sky Reflection (gives the glossy lacquer dome feel on the top edge)
                float upperFresnel = pow(1.0 - NdotV, 3.2) * smoothstep(-0.1, 0.65, N.y);
                float3 skySheen = lerp(rimCol.rgb, _SpecColor1.rgb, 0.55);
                col = lerp(col, skySheen, saturate(upperFresnel * _RimIntensity * _GlossReflection));

                // 6. Bottom Contact Ambient Occlusion (grounds the sphere on the wooden board)
                float bottomFactor = saturate(-N_view.y * 0.78 + 0.22);
                float aoMask = pow(bottomFactor, 2.2) * (1.0 - NdotV * 0.45) * _BottomAO;
                col = lerp(col, col * _BottomAOColor.rgb + shadowCol.rgb * 0.20, saturate(aoMask));

                // 7. Procedural Studio Softbox + Glossy Clear-Coat + Pinpoint Glass Glint
                float3 H = normalize(L + V);
                float NdotH = saturate(dot(N, H));

                // Layer A: Broad Clear-Coat Glossy Dome Sheen
                float coatSheen = pow(NdotH, _CoatRoughness) * _CoatIntensity * _GlossReflection;
                float3 coatTint = lerp(mainCol.rgb, _SpecColor1.rgb, 0.62);
                col = lerp(col, coatTint, saturate(coatSheen));

                // Layer B: Curved Overhead Studio Window Reflection (wider horizontally, arched on the upper dome!)
                // Elliptical distance on reflection vector R around top-center-left
                float2 winCenter = float2(-0.18, 0.68);
                float2 winDiff = (R.xy - winCenter) * float2(0.85, 1.55); // wider horizontally like a curved studio softbox
                float winDist = length(winDiff);
                float studioWindow = (1.0 - smoothstep(0.18, 0.62, winDist)) * smoothstep(0.05, 0.45, R.z);
                float3 windowColor = lerp(mainCol.rgb, _SpecColor1.rgb, 0.82 + metallic * 0.15);
                col = lerp(col, windowColor, saturate(studioWindow * _SpecIntensity * 0.78 * _GlossReflection));

                // Layer C: Tiny Crisp Glass Pinpoint Glint (makes it shine like polished glass/candy without looking like a big dot)
                float glintPower = lerp(180.0, 55.0, saturate(_SpecSize * 4.5));
                float pinpointGlint = pow(NdotH, glintPower);
                float glintAlpha = saturate(pinpointGlint * _SpecIntensity * 0.92 * _GlossReflection);
                col = lerp(col, _SpecColor1.rgb, glintAlpha);

                return fixed4(saturate(col), 1.0);
            }
            ENDCG
        }
    }
    FallBack "Standard"
}
