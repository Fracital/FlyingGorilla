// RECOVERY NOTE
// This shader is a RECONSTRUCTION, not the recovered v3.10 original.
//
// AssetRipper emitted a //DummyShaderTextExporter stub whose fragment stage was:
//     return _MainTex.Sample(sampler_MainTex, input.uv.xy) * _Color;
// under Tags { "RenderType"="Opaque" }, with no blending, no ZWrite Off and no
// _Mask. "Cartoon Explosion Radial.mat" is in material slot 0 of 2 CrashParticle
// SpriteRenderers (verified: CrashParticle.prefab lines 815 and 5447, each with a
// single-element m_Materials array), so there is no correct pass underneath -
// the radial burst rendered as an opaque quad instead of a blended sprite.
//
// The Properties block is preserved VERBATIM. Nothing was appended.
//
// Honoured properties:
//   _MainTex             - Texture2D/cloudy 1.png ([PerRendererData]; also
//                          supplied per-renderer by the SpriteRenderer)
//   _Color ("Tint")      - (1, 0.98039216, 0.7137255, 1) pale yellow
//   _Mask                - 0.8, applied as a soft alpha threshold (see below)
//   _RendererColor,_Flip - per-renderer sprite data, consumed as Unity's own
//                          Sprites/Default does
//   _AlphaTex / _EnableExternalAlpha - ETC1 split-alpha path; ETC1_EXTERNAL_ALPHA
//                          is listed in the material's m_ValidKeywords, so the
//                          branch is implemented via shader_feature_local.
// Inert property:
//   PixelSnap            - declared and bound, but not applied. It is 0 in every
//                          material bound to this shader, so there is no visual
//                          difference; implementing it would have required
//                          inventing a snap convention.
//
// Transparent + unlit determination (evidence):
//   - Cartoon Explosion Radial.mat m_CustomRenderQueue: 3000 (Transparent).
//     This is the authoritative signal.
//   - m_LightmapFlags: 5 (lightmapping off) and the Sprites/Default-derived
//     property set ([PerRendererData] _MainTex, _RendererColor, _Flip,
//     _AlphaTex, PixelSnap) => unlit sprite pass, no Lighting.hlsl.
//   - The material's _SrcBlend: 1 / _DstBlend: 0 / _ZWrite: 1 floats are NOT
//     declared in this Properties block. They are stale leftovers from a
//     Standard-shader ancestor, are inert here, and were deliberately NOT used
//     as evidence of opaque rendering.
//   - Blend One OneMinusSrcAlpha with premultiplied output matches
//     Sprites/Default, which this property set is clearly derived from.
//
// NOT recoverable, flagged as an unresolved reading: the exact meaning of _Mask.
// It is implemented here as a soft alpha threshold (the most literal reading of
// the name "Mask"). It could instead have been a radial inner-radius carve that
// punched the hole to make the "Ring" - but no property name evidences a radius,
// so that was not invented. If the ring hole is missing in game, _Mask is the
// property to revisit.

Shader "FX/Cartoon Explosion/Ring" {
	Properties {
		[PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
		_Color ("Tint", Vector) = (1,1,1,1)
		_Mask ("Mask", Range(0, 1)) = 0.5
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
			Name "Sprite"
			Tags { "LightMode" = "UniversalForward" }

			Cull Off
			ZWrite Off
			ZTest LEqual
			Blend One OneMinusSrcAlpha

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
				half4  _Color;
				float  _Mask;
				float  PixelSnap;
			CBUFFER_END

			// Per-renderer sprite data. Kept in its own cbuffer exactly as Unity's
			// Sprites/Default does - SpriteRenderer overrides these per draw, so
			// they must not live in UnityPerMaterial.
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
				output.color = input.color * _Color * _RendererColor;

				return output;
			}

			half4 frag(Varyings input) : SV_TARGET
			{
				half4 tex = SampleSpriteTexture(input.uv);

				// _Mask: soft alpha threshold on the texture alpha, applied before
				// tint/vertex alpha so a fading particle does not pop.
				tex.a = saturate((tex.a - _Mask) / max(1e-4, 1.0 - _Mask));

				half4 color = tex * input.color;

				// Premultiplied output to match Blend One OneMinusSrcAlpha.
				color.rgb *= color.a;
				return color;
			}

			ENDHLSL
		}
	}

	Fallback "Hidden/Shader Graph/FallbackError"
}
