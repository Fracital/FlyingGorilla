using UnityEngine;

namespace RavingBots.CartoonExplosion
{
	public abstract class FragmentAnimator : BaseAnimator
	{
		public enum RotationMode
		{
			None = 0,
			TowardsSpeed = 1,
			Random = 2
		}

		[SerializeField]
		protected ParticleSystem ParticleSystem;

		public int ParticleCount;

		public float ParticleSize;

		public float EmitterRadius;

		[Range(0f, 1f)]
		public float StartDelay;

		[Range(0f, 1f)]
		public float MaxLifetime;

		[Range(0f, 1f)]
		public float RandomizeLifetime;

		public float StartSpeed;

		[Range(0f, 1f)]
		public float RandomizeSpeed;

		public RotationMode StartRotation;

		protected ParticleSystem.Particle[] Particles;

		protected ParticleSystem.MainModule MainModule;

		protected ParticleSystemRenderer Renderer { get; private set; }

		public override void Init()
		{
		}

		public override void OnPlay()
		{
		}

		private float GetAngle(Vector2 v)
		{
			return 0f;
		}

		public override void SetProgress(float p)
		{
		}

		public override void OnStop()
		{
		}
	}
}
