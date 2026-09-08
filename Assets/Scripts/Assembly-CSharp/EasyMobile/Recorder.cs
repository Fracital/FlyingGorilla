using System.Collections.Generic;
using EM_Moments;
using UnityEngine;

namespace EasyMobile
{
	[AddComponentMenu("Easy Mobile/Recorder")]
	[RequireComponent(typeof(Camera))]
	[DisallowMultipleComponent]
	public sealed class Recorder : MonoBehaviour
	{
		public enum RecorderState
		{
			Stopped = 1,
			Recording = 2
		}

		[SerializeField]
		private bool _autoHeight;

		[EM_Moments.Min(8f)]
		[SerializeField]
		private int _width;

		[EM_Moments.Min(8f)]
		[SerializeField]
		private int _height;

		[Range(1f, 30f)]
		[SerializeField]
		private int _framePerSecond;

		[SerializeField]
		[Range(0.1f, 30f)]
		private float _length;

		[SerializeField]
		private RecorderState _state;

		private Camera _targetCamera;

		private int maxFrameCount;

		private float pastTime;

		private float timePerFrame;

		private Queue<RenderTexture> recordedFrames;

		private ReflectionUtils<Recorder> reflectionUtils;

		public bool AutoHeight => false;

		public int Width => 0;

		public int Height => 0;

		public int FramePerSecond => 0;

		public float Length => 0f;

		public RecorderState State => (RecorderState)0;

		public Camera TargetCamera => null;

		public static int CalculateAutoHeight(int width, Camera targetCam)
		{
			return 0;
		}

		public static float EstimateMemoryUse(int width, int height, int fps, float length)
		{
			return 0f;
		}

		public void Setup(bool autoHeight, int width, int height, int fps, float length)
		{
		}

		public void Record()
		{
		}

		public AnimatedClip Stop()
		{
			return null;
		}

		public bool IsRecording()
		{
			return false;
		}

		private void Awake()
		{
		}

		private void OnDestroy()
		{
		}

		private void LateUpdate()
		{
		}

		private void Init()
		{
		}

		private void FlushMemory()
		{
		}

		private void Flush(Object obj)
		{
		}
	}
}
