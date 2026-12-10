// Soft, illustrated lighting for the dressed street (houses, city buildings, yard pieces, street lights, poles,
// parked and oncoming cars) and the trees. Materials: Art/Suburban/Materials (Stylized_*, House_A/B/C, Tree_*) and
// Resources/Traffic/Stylized_Cars. The street dresser (Editor/StreetDresser.cs) assigns them.
// - Softer light: the sunlit falloff is half plain Lambert, half "wrapped" (light reaches a little past the edge),
//   so the line between sun and shade is gentler and shade sides aren't flat.
// - A faint warm rim where the sun catches edges seen at a glancing angle.
// - Trees (_Sway > 0) sway in the wind. Trees are static-batched, so a tree's own pivot isn't known in the shader;
//   the sway is worked out from world position: points higher above the ground (y 0) move more, trunks barely at
//   all, and the timing shifts along the street so gusts roll through. Buildings use _Sway 0.
// Main light (with its shadows) plus ambient and fog. Casts shadows; trees cast and receive them from their resting
// shape, so tree shadows on the road hold still (a moving shadow edge flickers on phones' low-resolution shadow maps).
Shader "BCRoot/Stylized"
{
    Properties
    {
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _BaseMap ("Palette", 2D) = "white" {}
        _Sway ("Sway at 10 m (metres, 0 for buildings)", Float) = 0
        _SwaySpeed ("Sway speed", Float) = 1.25
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    TEXTURE2D(_BaseMap);
    SAMPLER(sampler_BaseMap);
    CBUFFER_START(UnityPerMaterial)
        half4 _BaseColor;
        float4 _BaseMap_ST;
        float _Sway, _SwaySpeed;
    CBUFFER_END

    // World-space sway offset for a point on a tree (zero when _Sway is 0).
    float3 SwayWS(float3 positionWS)
    {
        float h = max(positionWS.y - 1.2, 0);           // trunk base stays put
        float bend = h * h / 100;                       // 1 at 10 m, curving like a bending stem
        float phase = dot(positionWS.xz, float2(0.11, 0.06));
        float t = _Time.y * _SwaySpeed;
        float gust = 0.65 + 0.35 * sin(t * 0.31 + phase * 0.5);
        float main = sin(t + phase) + 0.3 * sin(t * 2.3 + phase * 1.7);
        float side = 0.35 * sin(t * 0.83 + phase * 1.3 + 1.7);
        return float3(main * 0.9, 0, main * 0.4 + side) * (_Sway * bend * gust);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half fog : TEXCOORD3;
                float3 restWS : TEXCOORD4; // position before the sway: shadows are cast and looked up from here
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.restWS = positionWS;
                positionWS += SwayWS(positionWS);
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                half3 normal = normalize(input.normalWS);
                half3 view = normalize(GetWorldSpaceViewDir(input.positionWS));
                Light light = GetMainLight(TransformWorldToShadowCoord(input.restWS));

                half ndl = dot(normal, light.direction);
                half soft = lerp(saturate(ndl), saturate((ndl + 0.5h) / 1.5h), 0.7h);
                // Faces turned away from the sun ignore the shadow map (it is unreliable there; they only get the
                // small wrapped part of the light anyway).
                half shadow = ndl > 0 ? light.shadowAttenuation : 1;
                half lit = soft * shadow;
                half3 sun = light.color * lit;
                // Shade is a little cooler (sky-lit), sunlit sides keep the plain ambient.
                half3 ambient = SampleSH(normal) * lerp(half3(0.9, 0.97, 1.12), half3(1, 1, 1), lit);
                half rim = pow(1 - saturate(dot(normal, view)), 3) * saturate(ndl) * shadow;

                half3 color = albedo * (sun + ambient) + sun * 0.016 + light.color * half3(1, 0.9, 0.75) * (rim * 0.3h);
                return half4(MixFog(color, input.fog), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 vert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                // No sway here: a slowly moving shadow edge steps visibly on a low-resolution phone shadow map
                // (seen as flicker on the road). Trees cast the shadow of their resting shape.
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS)));
            }

            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS + SwayWS(positionWS));
                return output;
            }

            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
