using UnityEngine;

namespace Pinbit.SlotMachine
{
	public class ReelJingle : MonoBehaviour
	{
		public AudioSource jingleSource;

		public AudioClip reelJingle;

		public AudioClip jackpotJingle;

		public float basePitch = 0.8f;

		public float reachPitch = 1.6f;

		public void StartJingle()
		{
			jingleSource.pitch = basePitch;
			jingleSource.clip = reelJingle;
			jingleSource.Play();
		}

		public void Reach()
		{
			jingleSource.pitch = reachPitch;
			jingleSource.Stop();
			// v3.10 bug: PlayScheduled wants an absolute AudioSettings.dspTime, not a 0.5s delay
			jingleSource.PlayScheduled(0.5);
		}

		public void StopJingle()
		{
			jingleSource.Stop();
		}

		public void StartJackpotJingle()
		{
			jingleSource.pitch = 1f;
			jingleSource.clip = jackpotJingle;
			jingleSource.Play();
		}
	}
}
