namespace UnityEngine.Rendering.Universal
{
	public class PlanarURP : MonoBehaviour
	{
		public bool VR;

		public int ReflectionTexResolution;

		public float Offset;

		[Range(0f, 1f)]
		public float ReflectionAlpha;

		public bool BlurredReflection;

		public LayerMask LayersToReflect;

		private Camera reflectionCamera;

		private RenderTexture reflectionTexture;

		private RenderTexture reflectionTextureRight;

		private static bool isRendering;

		private Material material;

		private static readonly int reflectionTexString;

		private static readonly int reflectionTexRString;

		private static readonly int reflectionAlphaString;

		private static readonly string blurString;

		private static readonly string vrString;

		private Matrix4x4 reflectionMatrix;

		private Vector4 reflectionPlane;

		private Vector3 posistion;

		private Vector3 normal;

		private Matrix4x4 projection;

		private Vector4 oblique;

		private Matrix4x4 worldToCameraMatrix;

		private Vector3 clipNormal;

		private Vector4 clipPlane;

		private Vector3 oldPosition;

		private Vector3 eulerAngles;

		private void OnEnable()
		{
		}

		private void OnDisable()
		{
		}

		public void Start()
		{
		}

		private void RenderObject(ScriptableRenderContext context, Camera cam)
		{
		}

		private void RemoveObject(Object obj)
		{
		}

		private void RenderObjectCamera(Matrix4x4 projection, bool right)
		{
		}

		private static float sgn(float a)
		{
			return 0f;
		}
	}
}
