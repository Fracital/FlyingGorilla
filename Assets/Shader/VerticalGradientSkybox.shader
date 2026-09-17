Shader "Flying Gorilla/Six Sided Skybox"
{
	Properties
	{
		_Tint ("Tint Color", Color) = (0.5, 0.5, 0.5, 0.5)
		_Exposure ("Exposure", Range(0, 8)) = 1
		_Rotation ("Rotation", Range(0, 360)) = 0
		_FrontTex ("Front [+Z]", 2D) = "grey" {}
		_BackTex ("Back [-Z]", 2D) = "grey" {}
		_LeftTex ("Left [+X]", 2D) = "grey" {}
		_RightTex ("Right [-X]", 2D) = "grey" {}
		_UpTex ("Up [+Y]", 2D) = "grey" {}
		_DownTex ("Down [-Y]", 2D) = "grey" {}
	}

	SubShader
	{
		Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
		Cull Off
		ZWrite Off

		Pass
		{
			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 2.0

			#include "UnityCG.cginc"

			sampler2D _FrontTex;
			sampler2D _BackTex;
			sampler2D _LeftTex;
			sampler2D _RightTex;
			sampler2D _UpTex;
			sampler2D _DownTex;
			half4 _Tint;
			half _Exposure;
			float _Rotation;

			struct Attributes
			{
				float4 positionOS : POSITION;
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float3 direction : TEXCOORD0;
			};

			Varyings vert(Attributes input)
			{
				Varyings output;
				output.positionCS = UnityObjectToClipPos(input.positionOS);
				output.direction = input.positionOS.xyz;
				return output;
			}

			half4 SampleSky(float3 direction)
			{
				float radians = _Rotation * 0.01745329252;
				float sine = sin(radians);
				float cosine = cos(radians);
				direction.xz = float2(
					direction.x * cosine - direction.z * sine,
					direction.x * sine + direction.z * cosine);

				float3 magnitude = abs(direction);
				float2 uv;

				if (magnitude.y >= magnitude.x && magnitude.y >= magnitude.z)
				{
					if (direction.y > 0)
					{
						uv = float2(direction.x, -direction.z) / magnitude.y;
						return tex2D(_UpTex, uv * 0.5 + 0.5);
					}

					uv = float2(direction.x, direction.z) / magnitude.y;
					return tex2D(_DownTex, uv * 0.5 + 0.5);
				}

				if (magnitude.x >= magnitude.z)
				{
					if (direction.x > 0)
					{
						uv = float2(-direction.z, direction.y) / magnitude.x;
						return tex2D(_LeftTex, uv * 0.5 + 0.5);
					}

					uv = float2(direction.z, direction.y) / magnitude.x;
					return tex2D(_RightTex, uv * 0.5 + 0.5);
				}

				if (direction.z > 0)
				{
					uv = float2(direction.x, direction.y) / magnitude.z;
					return tex2D(_FrontTex, uv * 0.5 + 0.5);
				}

				uv = float2(-direction.x, direction.y) / magnitude.z;
				return tex2D(_BackTex, uv * 0.5 + 0.5);
			}

			half4 frag(Varyings input) : SV_Target
			{
				half4 color = SampleSky(normalize(input.direction));
				return color * _Tint * unity_ColorSpaceDouble * _Exposure;
			}
			ENDHLSL
		}
	}

	Fallback Off
}
