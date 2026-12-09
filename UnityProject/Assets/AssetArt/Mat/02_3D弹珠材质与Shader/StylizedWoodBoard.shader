Shader "Custom/StylizedWoodBoard"
{
    Properties
    {
        [Header(Wood Colors)]
        _WoodLightColor ("木纹亮部色 (Wood Light Color)", Color) = (0.85, 0.62, 0.39, 1.0)
        _WoodBaseColor ("木纹主底色 (Wood Base Color)", Color) = (0.78, 0.54, 0.32, 1.0)
        _WoodGrainColor ("木纹深部纹理色 (Wood Grain Color)", Color) = (0.68, 0.44, 0.24, 1.0)
        _EdgeAOColor ("两侧与底部暗角 (Side & Edge AO Color)", Color) = (0.45, 0.26, 0.12, 1.0)

        [Header(Procedural Wood Grain)]
        _GrainScaleX ("横向木纹密度 (Horizontal Grain Scale)", Range(2.0, 40.0)) = 14.0
        _GrainScaleY ("纵向木纹拉伸 (Vertical Grain Stretch)", Range(0.2, 5.0)) = 1.15
        _GrainStrength ("木纹清晰度 (Grain Intensity)", Range(0.0, 1.0)) = 0.45
        _PlankCount ("木板拼接列数 (Plank Columns)", Range(1.0, 8.0)) = 3.0
        _PlankSeamStrength ("拼接缝深度 (Plank Seam Darkness)", Range(0.0, 0.5)) = 0.14

        [Header(Board Ambient Occlusion and Shadows)]
        _SideAOWidth ("左右护栏内侧阴影宽度 (Side Rail AO Width)", Range(0.01, 0.35)) = 0.12
        _SideAOStrength ("左右护栏内侧阴影强度 (Side Rail AO Strength)", Range(0.0, 1.0)) = 0.52
        _BallGridBottomUV ("球阵底边UV位置 (Ball Grid Bottom UV Y)", Range(0.0, 1.0)) = 0.46
        _GridShadowStrength ("球阵下方投射阴影 (Ball Grid Drop Shadow)", Range(0.0, 1.0)) = 0.42
        _SpecIntensity ("木板柔和反光 (Wood Soft Sheen)", Range(0.0, 0.5)) = 0.12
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

            #include "UnityCG.cginc"
            #include "AutoLight.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                SHADOW_COORDS(3)
            };

            float4 _WoodLightColor;
            float4 _WoodBaseColor;
            float4 _WoodGrainColor;
            float4 _EdgeAOColor;

            float _GrainScaleX;
            float _GrainScaleY;
            float _GrainStrength;
            float _PlankCount;
            float _PlankSeamStrength;

            float _SideAOWidth;
            float _SideAOStrength;
            float _BallGridBottomUV;
            float _GridShadowStrength;
            float _SpecIntensity;

            // Lightweight procedural hash & 2D value noise for smooth wood fibers
            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);

                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float fbmWood(float2 p)
            {
                float v = 0.0;
                float amp = 0.5;
                for (int k = 0; k < 3; k++)
                {
                    v += amp * noise2D(p);
                    p = p * 2.03 + float2(17.1, 31.7);
                    amp *= 0.5;
                }
                return v;
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                TRANSFER_SHADOW(o);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 uv = i.uv;

                // 1. Plank column ID so each vertical plank has slightly shifted wood grain
                float plankCoord = uv.x * _PlankCount;
                float plankId = floor(plankCoord);
                float plankFrac = frac(plankCoord);

                // Subtle vertical plank seam line
                float seamDist = min(plankFrac, 1.0 - plankFrac);
                float seamMask = (1.0 - smoothstep(0.0, 0.035, seamDist)) * _PlankSeamStrength;
                // Don't draw seam on the outer border
                float borderCancel = step(0.02, uv.x) * step(uv.x, 0.98);
                seamMask *= borderCancel;

                // 2. Procedural curved vertical wood grain rings (like reference image)
                float2 grainUV = float2(uv.x * _GrainScaleX + plankId * 3.7, uv.y * _GrainScaleY * 4.0);
                float n1 = fbmWood(grainUV);
                float n2 = fbmWood(grainUV * float2(2.2, 0.6) + float2(5.2, 1.3));

                // Wood ring wave pattern
                float ringPattern = sin((uv.x * _GrainScaleX + n1 * 3.8 + plankId * 2.1) * 3.14159);
                ringPattern = ringPattern * 0.5 + 0.5;
                float fineFiber = noise2D(float2(uv.x * 85.0, uv.y * 12.0));

                float grainMix = saturate(ringPattern * 0.7 + n2 * 0.2 + fineFiber * 0.1);

                // Slight per-plank warm tone variation
                float plankTint = (hash21(float2(plankId, 7.0)) - 0.5) * 0.06;

                float3 woodCol = lerp(_WoodGrainColor.rgb, _WoodBaseColor.rgb, smoothstep(0.15, 0.65, grainMix));
                woodCol = lerp(woodCol, _WoodLightColor.rgb, smoothstep(0.60, 0.95, grainMix) * _GrainStrength);
                woodCol += plankTint;

                // Apply vertical plank seam
                woodCol = lerp(woodCol, _EdgeAOColor.rgb, seamMask);

                // 3. Soft Center-Upper Warm Highlight on the wooden board
                float centerGlow = (1.0 - abs(uv.x - 0.5) * 1.4) * smoothstep(0.05, 0.65, uv.y);
                woodCol = lerp(woodCol, _WoodLightColor.rgb, saturate(centerGlow) * _SpecIntensity);

                // 4. Left & Right Side Rail Contact Ambient Occlusion
                float distToSide = min(uv.x, 1.0 - uv.x);
                float sideAO = (1.0 - smoothstep(0.0, _SideAOWidth, distToSide)) * _SideAOStrength;
                woodCol = lerp(woodCol, _EdgeAOColor.rgb, sideAO);

                // 5. Soft Contact Shadow underneath the packed ball grid (upper half of board)
                // Scale UV shadow width inversely with board length so it stays crisp even on 3x-4x long boards
                float lengthScale = max(1.0, _GrainScaleY / 1.15);
                float lipW = 0.035 / lengthScale;
                float underBallsMask = smoothstep(_BallGridBottomUV - lipW, _BallGridBottomUV + lipW * 0.6, uv.y);
                float bottomLipShadow = smoothstep(_BallGridBottomUV - lipW * 1.4, _BallGridBottomUV - lipW * 0.15, uv.y)
                                      * (1.0 - smoothstep(_BallGridBottomUV - lipW * 0.15, _BallGridBottomUV + lipW * 0.85, uv.y));
                float gridAO = saturate(underBallsMask * 0.55 + bottomLipShadow * 0.95) * _GridShadowStrength;
                woodCol = lerp(woodCol, _EdgeAOColor.rgb, gridAO);

                // 6. Realtime shadow attenuation (if directional light shadows are enabled)
                fixed shadowAtten = SHADOW_ATTENUATION(i);
                woodCol = lerp(woodCol * 0.78, woodCol, shadowAtten);

                return fixed4(saturate(woodCol), 1.0);
            }
            ENDCG
        }
    }
    FallBack "Standard"
}
