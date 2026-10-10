// Transcribed from the APK's compiled Shader Graphs/Hologram forward program
// (recovery/shaders/Shader_Graphs_Hologram.txt).
Shader "Shader Graphs/Hologram" {
	Properties {
		_Color ("Color", Vector) = (0,1,0.1353679,1)
		[HDR] _HoloColor ("Holo Color", Vector) = (1,0.939895,0,0)
		Vector1_2B5CF0C2 ("Holo Value", Float) = 2
		Vector1_3709E758 ("Speed", Float) = 1
		Vector1_823B03B4 ("Alpha", Float) = 0.5
		Vector2_58A3C935 ("CheckBoard", Vector) = (0.1,1,0,0)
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
				float4 _HoloColor;
				float4 Vector2_58A3C935;
				float Vector1_2B5CF0C2;
				float Vector1_3709E758;
				float Vector1_823B03B4;
				float _QueueOffset;
				float _QueueControl;
			CBUFFER_END

			Varyings vert(Attributes input) { return SkinVert(input); }

			// Shader Graph Checkerboard node with ColorA = 0, ColorB = 1.
			float Checkerboard(float2 uv, float2 frequency) {
				uv = (uv + 0.5) * frequency;
				float4 d = float4(ddx(uv), ddy(uv));
				float2 duv = sqrt(float2(dot(d.xz, d.xz), dot(d.yw, d.yw)));
				float2 dist = 4.0 * abs(frac(uv + 0.25) - 0.5) - 1.0;
				float2 scale = 0.35 / duv;
				float limiter = sqrt(saturate(1.1 - max(duv.x, duv.y)));
				float2 va = clamp(dist * scale, -1.0, 1.0);
				return saturate(0.5 + 0.5 * va.x * va.y * limiter);
			}

			half4 frag(Varyings input) : SV_TARGET {
				float2 sp = input.screenPos.xy / input.screenPos.w;
				float2 uv = sp * float2(0.1, Vector1_2B5CF0C2) + float2(0.0, _Time.y * Vector1_3709E758);
				float checker = Checkerboard(uv, Vector2_58A3C935.xy);
				float alpha = checker + Vector1_823B03B4;
				clip(alpha - 0.5);
				half3 rgb = SkinLit(input, (1.0 - checker) * _Color.rgb * 0.96, checker * _HoloColor.rgb, 1);
				return half4(rgb, saturate(alpha));
			}
			ENDHLSL
		}
	}
	Fallback Off
}
