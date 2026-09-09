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
			Name "ForwardUnlit"
			Tags { "LightMode" = "UniversalForward" }

			Blend SrcAlpha OneMinusSrcAlpha
			ZWrite Off
			Cull Back

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 3.0

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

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

			struct Attributes {
				float4 positionOS : POSITION;
				float3 normalOS : NORMAL;
				float2 uv : TEXCOORD0;
			};

			struct Varyings {
				float4 positionCS : SV_POSITION;
				float2 uv : TEXCOORD0;
				float3 normalWS : TEXCOORD1;
				float3 viewDirWS : TEXCOORD2;
			};

			Varyings vert(Attributes input) {
				Varyings output;
				VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
				output.positionCS = positions.positionCS;
				output.uv = input.uv;
				output.normalWS = TransformObjectToWorldNormal(input.normalOS);
				output.viewDirWS = GetWorldSpaceViewDir(positions.positionWS);
				return output;
			}

			half4 frag(Varyings input) : SV_TARGET {
				float3 normalWS = normalize(input.normalWS);
				float3 viewDirWS = normalize(input.viewDirWS);
				float rim = pow(saturate(1.0 - saturate(dot(normalWS, viewDirWS))), max(1e-3, Vector1_2B5CF0C2));

				// CheckBoard.x is scanline thickness, .y is scanline density.
				float scan = frac(input.uv.y * Vector2_58A3C935.y - _Time.y * Vector1_3709E758);
				float scanlines = step(Vector2_58A3C935.x, scan);

				float3 rgb = lerp(_Color.rgb, _HoloColor.rgb, rim) + _HoloColor.rgb * rim;
				float alpha = saturate(Vector1_823B03B4 * scanlines + rim);
				return half4(rgb, alpha);
			}
			ENDHLSL
		}
	}
	Fallback Off
}
