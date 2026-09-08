Shader "UI/deco-UI" {
	Properties {
		[PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
		[HideInInspector] _Color ("Tint", Vector) = (1,1,1,1)
		[HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
		[HideInInspector] _Stencil ("Stencil ID", Float) = 0
		[HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
		[HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
		[HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
		[Toggle(UNITY_UI_ALPHACLIP)] [HideInInspector] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
		[HideInInspector] _ColorMask ("Color Mask", Float) = 15
		[Header(Color)] [Space(25)] [Toggle(UNITY_UI_ALPHACLIP)] _IsSubColor ("isSubColor", Float) = 0
		_SubColor ("SubColor", Vector) = (1,1,1,1)
		_ContrastWeight ("ContrastWeight", Float) = 0.02
		_ColorWeight ("ColorWeight", Float) = 0.025
		[Header(Pattern)] [Space(25)] [KeywordEnum(Stripe,Dot,Square,Diamond,None)] _PatternType ("PatternType", Float) = 0
		_PatternDensity ("PatternDensity", Float) = 0.25
		_PatternRotate ("PatternRotation", Range(-3.14, 3.14)) = 0
		_PatternMoveDir ("PatternMoveDir", Range(-3.14, 3.14)) = 0
		[KeywordEnum(Gradation,Const)] _GradationMode ("GradationMode", Float) = 0
		_DotSize ("DotSize", Float) = 0.5
		[Header(Edge)] [Space(25)] _EdgeWidth ("EdgeWidth", Float) = 0.1
		[Toggle(UNITY_UI_ALPHACLIP)] _IsEdgeShining ("isEdgeShining", Float) = 0
		_EdgeShining ("EdgeShining", Float) = 1.5
		_ShiningSpeed ("ShiningSpeed", Float) = 1
	}

	// RECOVERY NOTE (v3.10 restoration):
	// AssetRipper emitted this file as a //DummyShaderTextExporter placeholder:
	// an Opaque, non-blended pass whose fragment stage was
	//   return _MainTex.Sample(sampler_MainTex, input.uv.xy) * _Color;
	// with no vertex color, no UI clipping and no stencil, so every UI Image
	// bound to it painted its whole quad as a solid block and occluded siblings.
	// The original custom "liquid / pattern / edge-shine" effect is NOT recovered
	// - its source is gone. The Properties block above is preserved verbatim so
	// material bindings and the shader GUID stay intact, but the pattern, edge
	// and sub-color properties are inert. The SubShader below is a standard
	// uGUI transparent pass (equivalent to UI/Default): correctly alpha blended,
	// vertex-color tinted, mask/clip and stencil aware.
	SubShader {
		Tags {
			"Queue"="Transparent"
			"IgnoreProjector"="True"
			"RenderType"="Transparent"
			"PreviewType"="Plane"
			"CanUseSpriteAtlas"="True"
		}

		Stencil {
			Ref [_Stencil]
			Comp [_StencilComp]
			Pass [_StencilOp]
			ReadMask [_StencilReadMask]
			WriteMask [_StencilWriteMask]
		}

		Cull Off
		Lighting Off
		ZWrite Off
		ZTest [unity_GUIZTestMode]
		Blend SrcAlpha OneMinusSrcAlpha
		ColorMask [_ColorMask]

		Pass {
			Name "Default"
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma target 2.0

			#include "UnityCG.cginc"
			#include "UnityUI.cginc"

			#pragma multi_compile_local _ UNITY_UI_CLIP_RECT
			#pragma multi_compile_local _ UNITY_UI_ALPHACLIP

			struct appdata_t {
				float4 vertex   : POSITION;
				float4 color    : COLOR;
				float2 texcoord : TEXCOORD0;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct v2f {
				float4 vertex        : SV_POSITION;
				fixed4 color         : COLOR;
				float2 texcoord      : TEXCOORD0;
				float4 worldPosition : TEXCOORD1;
				UNITY_VERTEX_OUTPUT_STEREO
			};

			sampler2D _MainTex;
			float4 _MainTex_ST;
			fixed4 _Color;
			fixed4 _TextureSampleAdd;
			float4 _ClipRect;

			v2f vert(appdata_t v)
			{
				v2f OUT;
				UNITY_SETUP_INSTANCE_ID(v);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
				OUT.worldPosition = v.vertex;
				OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
				OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
				OUT.color = v.color * _Color;
				return OUT;
			}

			fixed4 frag(v2f IN) : SV_Target
			{
				half4 color = (tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd) * IN.color;

				#ifdef UNITY_UI_CLIP_RECT
				color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
				#endif

				#ifdef UNITY_UI_ALPHACLIP
				clip(color.a - 0.001);
				#endif

				return color;
			}
			ENDCG
		}
	}
}
