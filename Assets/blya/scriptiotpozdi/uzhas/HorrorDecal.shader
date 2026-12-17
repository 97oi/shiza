Shader "Schizophasia/Horror Decal"
{
    Properties
    {
        [MainTexture] _BaseMap("Mask", 2D) = "white" {}
        _Region("UV region", Vector) = (0,0,1,1)
        _Damage("Late decay", 2D) = "black" {}
        _Decay("Decay", Range(0,1)) = 0
        _EyeMask("Eye mask", 2D) = "black" {}
        _Iris("Iris", 2D) = "black" {}
        _Gaze("Iris position, diameter, blur", Vector) = (0,0,0,0)
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ HARD_OCCLUSION SOFT_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.meta.xr.sdk.core/Shaders/EnvironmentDepth/URP/EnvironmentOcclusionURP.hlsl"

            struct Attributes
            {
                float3 position : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                META_DEPTH_VERTEX_OUTPUT(1)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_Damage);
            TEXTURE2D(_EyeMask);
            TEXTURE2D(_Iris);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Decay;
                float4 _Gaze;
                float4 _Region;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.position = TransformObjectToHClip(input.position);
                output.uv = _Region.xy + input.uv * _Region.zw;
                META_DEPTH_INITIALIZE_VERTEX_OUTPUT(output, input.position);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 color = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, input.uv, _Gaze.w) * _BaseColor;
                if (_Decay > 0)
                {
                    half4 damage = SAMPLE_TEXTURE2D(_Damage, sampler_BaseMap, input.uv);
                    color.rgb = lerp(color.rgb, damage.rgb * _BaseColor.rgb, damage.a * _Decay);
                    color.a = max(color.a, damage.a * _Decay * _BaseColor.a);
                }
                if (_Gaze.z > 0)
                {
                    float2 uv = (input.uv - _Gaze.xy) * float2(1, .5) / _Gaze.z + .5;
                    half4 iris = SAMPLE_TEXTURE2D_BIAS(_Iris, sampler_BaseMap, uv, _Gaze.w);
                    half mask = SAMPLE_TEXTURE2D(_EyeMask, sampler_BaseMap, input.uv).r;
                    color.rgb = lerp(color.rgb, iris.rgb, iris.a * mask);
                }
                if (_Gaze.z == 0)
                    color.a = min(.86h, color.a * 1.65h);
                clip(color.a - .004h);
                color.rgb *= color.a;
                META_DEPTH_OCCLUDE_OUTPUT_PREMULTIPLY(input, color, 0.008);
                return color;
            }
            ENDHLSL
        }
    }
}
