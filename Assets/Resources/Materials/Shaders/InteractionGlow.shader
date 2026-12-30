Shader "BestLastDay/InteractionGlow"
{
    Properties
    {
        _GlowTint ("Tint", Color) = (1,1,1,1)
        _GlowShape ("Falloff, frequency, amplitude", Vector) = (1,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _GlowTint;
                float4 _GlowShape;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 radial : TEXCOORD0;
                half4 tint : COLOR;
            };

            Varyings Vert(float3 position : POSITION)
            {
                Varyings output;
                output.position = TransformObjectToHClip(position);
                output.radial = position.xz * 2;
                output.tint = _GlowTint;
                output.tint.a *= 1 + _GlowShape.z * sin(_Time.y * TWO_PI * _GlowShape.y);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float falloff = saturate(1 - dot(input.radial, input.radial));
                return half4(input.tint.rgb, saturate(input.tint.a * pow(falloff, _GlowShape.x)));
            }
            ENDHLSL
        }
    }
}
