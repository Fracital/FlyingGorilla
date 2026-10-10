// Shared lit base for the Shader Graph skins (Rim, Hologram) transcribed from the APK
// programs: URP Lit BRDF with metallic 0 / smoothness 0.5, main-light shadows, SH + probe.
#ifndef SG_LIT_SKIN_COMMON_INCLUDED
#define SG_LIT_SKIN_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

struct Attributes {
	float4 positionOS : POSITION;
	float3 normalOS : NORMAL;
	float4 tangentOS : TANGENT;
	float2 uv1 : TEXCOORD1;
};

struct Varyings {
	float4 positionCS : SV_POSITION;
	float3 positionWS : TEXCOORD0;
	float3 normalWS : TEXCOORD1;
	float3 viewDirWS : TEXCOORD2;
	float4 screenPos : TEXCOORD3;
	float fogFactor : TEXCOORD4;
	DECLARE_LIGHTMAP_OR_SH(lightmapUV, vertexSH, 5);
};

Varyings SkinVert(Attributes input) {
	Varyings output;
	VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
	output.positionCS = pos.positionCS;
	output.positionWS = pos.positionWS;
	output.normalWS = TransformObjectToWorldNormal(input.normalOS);
	output.viewDirWS = GetWorldSpaceViewDir(pos.positionWS);
	output.screenPos = ComputeScreenPos(pos.positionCS);
	output.fogFactor = ComputeFogFactor(pos.positionCS.z);
	OUTPUT_LIGHTMAP_UV(input.uv1, unity_LightmapST, output.lightmapUV);
	OUTPUT_SH(output.normalWS, output.vertexSH);
	return output;
}

half3 SkinLit(Varyings input, half3 albedo, half3 emission, half alpha) {
	InputData inputData = (InputData)0;
	inputData.positionWS = input.positionWS;
	inputData.positionCS = input.positionCS;
	inputData.normalWS = normalize(input.normalWS);
	inputData.viewDirectionWS = SafeNormalize(input.viewDirWS);
	inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
	inputData.fogCoord = input.fogFactor;
	inputData.bakedGI = SAMPLE_GI(input.lightmapUV, input.vertexSH, inputData.normalWS);
	inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
	inputData.shadowMask = SAMPLE_SHADOWMASK(input.lightmapUV);

	SurfaceData surfaceData = (SurfaceData)0;
	surfaceData.albedo = albedo;
	surfaceData.metallic = 0;
	surfaceData.specular = 0;
	surfaceData.smoothness = 0.5;
	surfaceData.occlusion = 1;
	surfaceData.emission = emission;
	surfaceData.alpha = alpha;

	half4 color = UniversalFragmentPBR(inputData, surfaceData);
	return MixFog(color.rgb, inputData.fogCoord);
}

#endif
