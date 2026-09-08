using UnityEngine;

namespace RavingBots.CartoonExplosion
{
	public class CartoonExplosionFX : MonoBehaviour
	{
		public bool PlayOnStart;

		public bool Loop;

		public float Duration;

		public float Size;

		private BaseAnimator[] _animators;

		private float _startTime;

		public float Progress { get; private set; }

		public bool IsPlaying => false;

		private void Awake()
		{
		}

		private void Start()
		{
		}

		[ContextMenu("Play")]
		public void Play()
		{
		}

		public void Play(float startTime)
		{
		}

		[ContextMenu("Stop")]
		public void Stop()
		{
		}

		public void Update()
		{
		}
	}
}
