Shader "AmplifyShader/GoodWing" {
	Properties {
		_LightIntensity ("Light Intensity", Range(0, 20)) = 1
		_LightExposure ("Light Exposure", Range(1, 10)) = 1
		[HDR] _GlobalOverlayColor ("Global Overlay Color", Vector) = (1,1,1,0)
		[HDR] _TipColor ("Tip Color", Vector) = (1,1,1,0)
		[HDR] _RootColor ("Root Color", Vector) = (0,0,0,0)
		_RootTipColorBlendFalloff ("Root / Tip Color Blend Falloff", Range(0, 10)) = 2
		_AlphaIntensity ("Alpha Intensity", Range(0, 10)) = 1.2
		_AlphaFalloff ("Alpha Falloff", Range(1, 10)) = 1
		_AlphaInwardSharpen ("Alpha Inward Sharpen", Range(0, 5)) = 0
		_AlphaOutwardSharpen ("Alpha Outward Sharpen", Range(0, 5)) = 0
		_WingMainTexture ("Wing Main Texture", 2D) = "white" {}
		_WingSecondTexture ("Wing Second Texture", 2D) = "white" {}
		_TextureXRepeat ("Texture X Repeat", Range(0.5, 2)) = 1
		_MainTextureSpeed ("Main Texture Speed", Range(0, 5)) = 1
		_SecondTextureSpeed ("Second Texture Speed", Range(0, 5)) = 1
		_MeshWaveOffsetIntensity ("Mesh Wave Offset Intensity", Range(0, 4)) = 1
		_MeshWaveFrequency ("Mesh Wave Frequency", Range(0.25, 2)) = 1
		[HideInInspector] _MeshDistortWaveTexture ("Mesh Distort Wave Texture", 2D) = "white" {}
	}
	//DummyShaderTextExporter
	SubShader{
		Tags { "RenderType" = "Opaque" }
		LOD 200

		Pass
		{
			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag

			float4x4 unity_ObjectToWorld;
			float4x4 unity_MatrixVP;

			struct Vertex_Stage_Input
			{
				float4 pos : POSITION;
			};

			struct Vertex_Stage_Output
			{
				float4 pos : SV_POSITION;
			};

			Vertex_Stage_Output vert(Vertex_Stage_Input input)
			{
				Vertex_Stage_Output output;
				output.pos = mul(unity_MatrixVP, mul(unity_ObjectToWorld, input.pos));
				return output;
			}

			float4 frag(Vertex_Stage_Output input) : SV_TARGET
			{
				return float4(1.0, 1.0, 1.0, 1.0); // RGBA
			}

			ENDHLSL
		}
	}
	//CustomEditor "ASEMaterialInspector"
}