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
			Name "Outline"
			Tags { "LightMode" = "SRPDefaultUnlit" }

			Cull Front
			ZWrite On

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			CBUFFER_START(UnityPerMaterial)
				float4 _MainTex_ST;
				float4 _Color;
				float4 _OutlineColor;
				float _DetailTex;
				float _TintColor;
				float _VertexColor;
				float _Brightness;
				float _Outline;
			CBUFFER_END

			struct Attributes {
				float4 positionOS : POSITION;
				float3 normalOS : NORMAL;
			};

			struct Varyings {
				float4 positionCS : SV_POSITION;
			};

			Varyings vert(Attributes input) {
				Varyings output;
				float3 positionOS = input.positionOS.xyz + normalize(input.normalOS) * _Outline;
				output.positionCS = TransformObjectToHClip(positionOS);
				return output;
			}

			half4 frag(Varyings input) : SV_TARGET {
				return half4(_OutlineColor.rgb, 1.0);
			}
			ENDHLSL
		}

		Pass {
			Name "ForwardLit"
			Tags { "LightMode" = "UniversalForward" }

			Cull Back

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0
			#pragma shader_feature_local _VCOLOR_ON

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

			TEXTURE2D(_MainTex);
			SAMPLER(sampler_MainTex);
			TEXTURE2D(_ToonShade);
			SAMPLER(sampler_ToonShade);

			CBUFFER_START(UnityPerMaterial)
				float4 _MainTex_ST;
				float4 _Color;
				float4 _OutlineColor;
				float _DetailTex;
				float _TintColor;
				float _VertexColor;
				float _Brightness;
				float _Outline;
			CBUFFER_END

			struct Attributes {
				float4 positionOS : POSITION;
				float3 normalOS : NORMAL;
				float2 uv : TEXCOORD0;
				float4 color : COLOR;
			};

			struct Varyings {
				float4 positionCS : SV_POSITION;
				float2 uv : TEXCOORD0;
				float3 normalWS : TEXCOORD1;
				float4 color : COLOR;
			};

			Varyings vert(Attributes input) {
				Varyings output;
				VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
				output.positionCS = positions.positionCS;
				output.uv = TRANSFORM_TEX(input.uv, _MainTex);
				output.normalWS = TransformObjectToWorldNormal(input.normalOS);
				output.color = input.color;
				return output;
			}

			half4 frag(Varyings input) : SV_TARGET {
				half4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * _Color;
				#ifdef _VCOLOR_ON
				albedo *= input.color;
				#endif

				Light mainLight = GetMainLight();
				float3 normalWS = normalize(input.normalWS);
				// Half-lambert drives the toon ramp lookup rather than lighting directly.
				half ramp = saturate(dot(normalWS, mainLight.direction)) * 0.5 + 0.5;
				half3 shade = SAMPLE_TEXTURE2D(_ToonShade, sampler_ToonShade, float2(ramp, 0.5)).rgb;

				half3 rgb = albedo.rgb * shade * mainLight.color * _Brightness;
				return half4(rgb, albedo.a);
			}
			ENDHLSL
		}
	}
	Fallback Off
}
