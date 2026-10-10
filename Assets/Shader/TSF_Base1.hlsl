// Transcribed from the APK's compiled TSF/Base1 GLES3 programs
// (recovery/shaders/TSF_Base1.txt): a view-space matcap lookup, no light input.
#ifndef TSF_BASE1_INCLUDED
#define TSF_BASE1_INCLUDED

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
};

struct Varyings {
	float4 positionCS : SV_POSITION;
	float2 uv : TEXCOORD0;
	float2 matcapUV : TEXCOORD1;
};

Varyings vert(Attributes input) {
	Varyings output;
	output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
	output.uv = TRANSFORM_TEX(input.uv, _MainTex);
	float3 normalWS = normalize(TransformObjectToWorldNormal(normalize(input.normalOS)));
	float3 normalVS = mul((float3x3)UNITY_MATRIX_V, normalWS);
	output.matcapUV = normalVS.xy * 0.5 + 0.5;
	return output;
}

half4 frag(Varyings input) : SV_TARGET {
	half4 col = SAMPLE_TEXTURE2D(_ToonShade, sampler_ToonShade, input.matcapUV);
	#ifdef _COLOR_ON
	col *= _Color;
	#endif
	#ifdef _TEX_ON
	col *= SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
	#endif
	return col * _Brightness;
}

#endif
