// Road, sidewalk and grass surfaces (Scenes/Scenarios/Materials: asphalt, sidewalk, grass). The surfaces are
// stretched cubes of very different sizes, so the texture is mapped in world space (metres; tops from above, edges from the side) rather
// than by UVs: the same grain everywhere. A second, much larger sample breaks up visible tiling.
// The texture is a grey detail map around 0.5 that brightens or darkens the base colour by _Contrast.
// Lighting: main light (with its shadows) plus ambient, and the scene fog. No shadow casting (flat surfaces).
Shader "BCRoot/Ground"
{
    Properties
    {
        _BaseColor ("Colour", Color) = (0.5, 0.5, 0.5, 1)
        _BaseMap ("Detail (grey around 0.5)", 2D) = "gray" {}
        _Scale ("Metres per tile", Float) = 4
        _MacroScale ("Metres per large tile", Float) = 37
        _Contrast ("Detail strength", Range(0, 1)) = 0.35
    }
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float4 _BaseMap_ST;
                float _Scale, _MacroScale;
                half _Contrast;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half3 normal = normalize(input.normalWS);
                // Top faces map from above; curb and slab edges from the side they face (no streaks).
                float3 p = input.positionWS;
                float2 uv = abs(normal.y) > 0.5 ? p.xz : abs(normal.x) > abs(normal.z) ? p.zy : p.xy;
                half detail = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv / _Scale).r;
                half macro = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv / _MacroScale + 0.37).r;
                half shade = 1 + ((detail - 0.5) * 0.75 + (macro - 0.5) * 0.5) * 2 * _Contrast;
                half3 albedo = _BaseColor.rgb * shade;

                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half3 diffuse = light.color * (saturate(dot(normal, light.direction)) * light.shadowAttenuation);
                // + a faint, uncoloured sheen in sunlight, matched to URP Lit (measured): keeps sun/shade contrast on dark asphalt.
                half3 color = albedo * (diffuse + SampleSH(normal)) + diffuse * 0.016;
                // Fog per pixel: road and ground strips run hundreds of metres, so fog from their end vertices is wrong
                // up close (a long street washed out pale).
                return half4(MixFog(color, ComputeFogFactor(TransformWorldToHClip(p).z)), 1);
            }
            ENDHLSL
        }
    }
}
