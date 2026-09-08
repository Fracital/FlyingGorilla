// RECOVERY NOTE
// This shader is a RECONSTRUCTION, not the recovered v3.10 original.
//
// AssetRipper emitted a //DummyShaderTextExporter stub whose fragment stage was:
//     return _MainTex.Sample(sampler_MainTex, input.uv.xy);
// under Tags { "RenderType"="Opaque" }, with no blending, no ZWrite Off, and
// _TintColor never consumed. "Cartoon Explosion Spark Star.mat" is in material
// slot 0 of a CrashParticle ParticleSystemRenderer (verified:
// CrashParticle.prefab line 3081, single-element m_Materials, m_RenderMode: 0 =
// Billboard), so there is no correct pass underneath - the spark sparks drew as
// opaque billboard quads with visible black boxes instead of additive sparks.
//
// The Properties block is preserved VERBATIM. Nothing was appended.
//
// Honoured properties:
//   _MainTex             - Texture2D/sharp star.png
//   _TintColor           - (1,1,1,1) in the material. Multiplied by 2.0, the
//                          legacy particle convention: the property's own
//                          default is (1,1,1,0.5), and 2 * 0.5 = 1 is exactly
//                          why Unity's Particles/Additive uses that factor.
//                          This defaulting is what evidences the additive path.
//   _RendererColor,_Flip - per-renderer data, consumed as Sprites/Default does
//   _AlphaTex / _EnableExternalAlpha - ETC1 split-alpha path, implemented via
//                          shader_feature_local
//   vertex COLOR         - the ParticleSystem's start/over-lifetime colour
// Inert properties:
//   PixelSnap            - declared and bound but not applied; it is 0 in the
//                          bound material, so there is no visual difference.
//
// Material values that are NOT properties of this shader, and are therefore
// inert - flagged because they represent real lost fidelity:
//   _Color: (1, 0, 0.247, 1)  - a hot pink. This shader's Properties block
//       declares _TintColor, NOT _Color, so the pink cannot be applied here
//       without inventing a property. In practice the ParticleSystem supplies
//       particle colour through vertex COLOR, which IS consumed below, so the
//       tint most likely still arrives at runtime from the particle system.
//   _Mask: 0.11, _InvFade: 1  - neither is declared in this Properties block.
//       _InvFade is the legacy soft-particle fade, which needs a depth texture
//       read; it was NOT implemented because the property does not exist here.
//
// Transparent + unlit + ADDITIVE determination (evidence):
//   - Spark Star.mat m_CustomRenderQueue: 3000 (Transparent). Authoritative.
//   - m_LightmapFlags: 5 => unlit.
//   - _TintColor + _InvFade is the exact signature of Unity's legacy
//     Particles/Additive, and _TintColor's (1,1,1,0.5) default is that shader's
//     default verbatim. Hence Blend SrcAlpha One, not alpha blending.
//   - a "sharp star" spark texture over a black background is additive by
//     construction; alpha blending it would darken the frame.
//   - the material's _SrcBlend: 1 / _DstBlend: 0 / _ZWrite: 1 floats are NOT
//     declared in this Properties block. They are stale Standard-shader
//     leftovers, inert here, and were deliberately NOT read as evidence of
//     opaque rendering.

Shader "FX/Cartoon Explosion/Ring Particle" {
	Properties {
		[PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
		_TintColor ("Particle Tint", Vector) = (1,1,1,0.5)
		[MaterialToggle] PixelSnap ("Pixel snap", Float) = 0
		[HideInInspector] _RendererColor ("RendererColor", Vector) = (1,1,1,1)
		[HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
		[PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
		[PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
	}

	SubShader {
		Tags {
			"RenderPipeline" = "UniversalPipeline"
			"RenderType" = "Transparent"
			"Queue" = "Transparent"
			"IgnoreProjector" = "True"
			"PreviewType" = "Plane"
			"CanUseSpriteAtlas" = "True"
		}
		LOD 100

		Pass {
			Name "ParticleAdditive"
			Tags { "LightMode" = "UniversalForward" }

			Cull Off
			ZWrite Off
			ZTest LEqual
			Blend SrcAlpha One

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 2.0

			#pragma shader_feature_local ETC1_EXTERNAL_ALPHA

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			TEXTURE2D(_MainTex);
			SAMPLER(sampler_MainTex);
			TEXTURE2D(_AlphaTex);
			SAMPLER(sampler_AlphaTex);

			// Material-scoped values.
			CBUFFER_START(UnityPerMaterial)
				float4 _MainTex_ST;
				half4  _TintColor;
				float  PixelSnap;
			CBUFFER_END

			// Per-renderer data, kept out of UnityPerMaterial exactly as Unity's
			// Sprites/Default does.
			CBUFFER_START(UnityPerDrawSprite)
				half4  _RendererColor;
				float4 _Flip;
				float  _EnableExternalAlpha;
			CBUFFER_END

			struct Attributes
			{
				float4 positionOS : POSITION;
				float4 color      : COLOR;
				float2 uv         : TEXCOORD0;
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float4 color      : COLOR;
				float2 uv         : TEXCOORD0;
			};

			half4 SampleSpriteTexture(float2 uv)
			{
				half4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
				#if defined(ETC1_EXTERNAL_ALPHA)
					half4 alpha = SAMPLE_TEXTURE2D(_AlphaTex, sampler_AlphaTex, uv);
					color.a = lerp(color.a, alpha.r, _EnableExternalAlpha);
				#endif
				return color;
			}

			Varyings vert(Attributes input)
			{
				Varyings output;

				float3 positionOS = input.positionOS.xyz;
				positionOS.xy *= _Flip.xy;

				output.positionCS = TransformObjectToHClip(positionOS);
				output.uv = TRANSFORM_TEX(input.uv, _MainTex);
				output.color = input.color * _RendererColor;

				return output;
			}

			half4 frag(Varyings input) : SV_TARGET
			{
				half4 tex = SampleSpriteTexture(input.uv);

				// Legacy Particles/Additive convention: 2 * vertexColor * tint * tex.
				// Returned straight (NOT premultiplied) because Blend SrcAlpha One
				// already scales the source by its own alpha.
				half4 color = 2.0h * input.color * _TintColor * tex;
				return color;
			}

			ENDHLSL
		}
	}

	Fallback "Hidden/Shader Graph/FallbackError"
}
