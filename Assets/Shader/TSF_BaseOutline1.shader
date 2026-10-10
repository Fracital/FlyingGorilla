// Transcribed from the APK's compiled TSF/BaseOutline1 programs
// (recovery/shaders/TSF_BaseOutline1.txt). Original: UsePass "TSF/Base1/BASE" + outline.
Shader "TSF/BaseOutline1" {
	Properties {
		[MaterialToggle(_TEX_ON)] _DetailTex ("Enable Detail texture", Float) = 0
		_MainTex ("Detail", 2D) = "white" {}
		_ToonShade ("Shade", 2D) = "white" {}
		[MaterialToggle(_COLOR_ON)] _TintColor ("Enable Color Tint", Float) = 0
		_Color ("Base Color", Vector) = (1,1,1,1)
		[MaterialToggle(_VCOLOR_ON)] _VertexColor ("Enable Vertex Color", Float) = 0
		_Brightness ("Brightness 1 = neutral", Float) = 1
		_OutlineColor ("Outline Color", Vector) = (0.5,0.5,0.5,1)
		_Outline ("Outline width", Float) = 0.01
	}

	SubShader {
		Tags {
			"RenderPipeline" = "UniversalPipeline"
			"RenderType" = "Opaque"
			"Queue" = "Geometry"
		}
		LOD 200

		Pass {
			Name "BASE"
			Tags { "LightMode" = "UniversalForward" }

			Cull Back
			ZWrite On

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0
			#pragma shader_feature_local _TEX_ON
			#pragma shader_feature_local _COLOR_ON

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "TSF_Base1.hlsl"
			ENDHLSL
		}

		Pass {
			Name "OUTLINE"
			Tags { "LightMode" = "SRPDefaultUnlit" }

			Cull Front
			ZWrite On

			HLSLPROGRAM
			#pragma vertex vertOutline
			#pragma fragment fragOutline
			#pragma target 3.0

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "TSF_Base1.hlsl"

			float4 vertOutline(Attributes input) : SV_POSITION {
				// The compiled program scales _Outline by 0.01 before pushing along the normal.
				float3 positionOS = input.positionOS.xyz + normalize(input.normalOS) * _Outline * 0.01;
				return TransformObjectToHClip(positionOS);
			}

			half4 fragOutline(float4 positionCS : SV_POSITION) : SV_TARGET {
				return _OutlineColor;
			}
			ENDHLSL
		}
	}
	Fallback Off
}
