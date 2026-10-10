// Transcribed from the APK's compiled Shader Graphs/Rim forward program
// (recovery/shaders/Shader_Graphs_Rim.txt).
Shader "Shader Graphs/Rim" {
	Properties {
		_Color ("Color", Vector) = (0,0,0,0)
		[HDR] _RimColor ("Rim Color", Vector) = (1.059274,0,0,0)
		_RimPower ("Rim Power", Float) = 1.5
		Vector1_F83C906D ("Alpha", Float) = 0.5
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
	}

	SubShader {
		Tags {
			"RenderPipeline" = "UniversalPipeline"
			"RenderType" = "Transparent"
			"Queue" = "Transparent"
		}
		LOD 200

		Pass {
			Name "Universal Forward"
			Tags { "LightMode" = "UniversalForward" }

			Blend SrcAlpha OneMinusSrcAlpha
			ZWrite Off
			Cull Back

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0
			#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
			#pragma multi_compile_fragment _ _SHADOWS_SOFT
			#pragma multi_compile_fog

			#include "SG_LitSkinCommon.hlsl"

			CBUFFER_START(UnityPerMaterial)
				float4 _Color;
				float4 _RimColor;
				float _RimPower;
				float Vector1_F83C906D;
				float _QueueOffset;
				float _QueueControl;
			CBUFFER_END

			Varyings vert(Attributes input) { return SkinVert(input); }

			half4 frag(Varyings input) : SV_TARGET {
				float3 n = normalize(input.normalWS);
				float3 v = normalize(input.viewDirWS);
				float rim = pow(1.0 - saturate(dot(n, v)), _RimPower);
				float alpha = rim + Vector1_F83C906D;
				clip(alpha - 0.5);
				half3 rgb = SkinLit(input, _Color.rgb * 0.96, rim * _RimColor.rgb, 1);
				return half4(rgb, saturate(alpha));
			}
			ENDHLSL
		}
	}
	Fallback Off
}
