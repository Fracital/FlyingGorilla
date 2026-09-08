using System.Collections.Generic;
using UnityEngine;

namespace Pinbit.SlotMachine
{
	public class LightUpEffect : MonoBehaviour, IEffectReceiver
	{
		public enum State
		{
			Waiting = 0,
			Spinning = 1,
			Reach = 2,
			Win = 3,
			BigWin = 4
		}

		public Renderer[] lights;

		[ColorUsage(false, true)]
		public Color onColor;

		[ColorUsage(false, true)]
		public Color offColor;

		[ColorUsage(false, true)]
		public Color chanceColor;

		public int chanceRemaining;

		public State state;

		private List<Material> lightMaterials;

		public void UpdateChanceRemaining(int remain)
		{
			chanceRemaining = remain;
		}

		private void Start()
		{
			lightMaterials = new List<Material>();
			for (int i = 0; i < lights.Length; i++)
			{
				Material material = lights[i].material;
				material.EnableKeyword("_EMISSION");
				lightMaterials.Add(material);
			}
		}

		private void Update()
		{
			switch (state)
			{
			case State.Waiting:
			case State.Spinning:
				Waiting(Time.time, 0.4f);
				break;
			case State.Reach:
				Reach(Time.time);
				break;
			case State.Win:
				Waiting(Time.time * 6f, 1f);
				break;
			case State.BigWin:
				Waiting(Time.time * 10f, 1f);
				break;
			}
			for (int i = 0; i < ((chanceRemaining > 0) ? lightMaterials.Count : 0); i++)
			{
				Set(lightMaterials[i], Color.Lerp(chanceColor, onColor, (Mathf.Sin(Time.time * 10f + (float)i) + 1f) * 0.5f));
			}
		}

		// Never called by Update in v3.10; State.Spinning falls through to Waiting instead.
		private void Spinning(float t)
		{
			for (int i = 0; i < lightMaterials.Count; i++)
			{
				Set(lightMaterials[i], Color.Lerp(offColor, onColor, (Mathf.Sin(t * 5f + Mathf.PI * 2f / (float)lightMaterials.Count * (float)i) + 1f) * 0.5f));
			}
		}

		private void Waiting(float t, float power = 1f)
		{
			float even = Mathf.Sin(t * 3f);
			float odd = Mathf.Sin(t * 3f + Mathf.PI);
			for (int i = 0; i < lightMaterials.Count; i++)
			{
				Set(lightMaterials[i], Color.Lerp(offColor, onColor, (((i % 2 == 0) ? even : odd) + 1f) * 0.5f * power));
			}
		}

		private void Set(Material mat, Color color)
		{
			mat.SetColor("_EmissionColor", color);
		}

		private void Reach(float t)
		{
			float rate = (Mathf.Sin(t * 15f) + 1f) * 0.5f;
			for (int i = 0; i < lightMaterials.Count; i++)
			{
				Set(lightMaterials[i], Color.Lerp(onColor, offColor, rate));
			}
		}

		public void SpinStart()
		{
			state = State.Spinning;
		}

		public void WinNotice()
		{
			state = State.Reach;
		}

		public void Reach()
		{
			state = State.Reach;
		}

		public void SpinEnd()
		{
			state = State.Waiting;
		}

		public void Win()
		{
			state = State.Win;
		}

		public void BigWin()
		{
			state = State.BigWin;
		}

		public void Lose()
		{
			state = State.Waiting;
		}
	}
}
