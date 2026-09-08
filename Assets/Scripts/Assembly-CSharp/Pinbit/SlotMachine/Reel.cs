using System.Collections.Generic;
using UnityEngine;

namespace Pinbit.SlotMachine
{
	public class Reel : MonoBehaviour
	{
		public Transform resultPanels;

		public float interval = 1f;

		private List<GameObject> symbolObjects = new List<GameObject>();

		public float rotation;

		public float speed = 20f;

		private bool spinning;

		private int result;

		public void Initialize(GameObject[] symbols)
		{
			for (int i = 0; i < symbols.Length; i++)
			{
				GameObject gameObject = new GameObject();
				gameObject.name = string.Format("symbol{0}", i);
				gameObject.transform.parent = base.transform;
				gameObject.transform.localRotation = Quaternion.identity;
				gameObject.transform.localPosition = Vector3.zero;
				GameObject gameObject2 = Object.Instantiate(symbols[i], gameObject.transform);
				gameObject2.transform.localRotation = Quaternion.identity;
				gameObject2.transform.localPosition = Vector3.zero;
				symbolObjects.Add(gameObject);
			}
			UpdateReelPosition();
			StopSpin();
		}

		private void UpdateReelPosition()
		{
			for (int i = 0; i < symbolObjects.Count; i++)
			{
				float half = (float)symbolObjects.Count * 0.5f;
				float offset = half - (half + (rotation - (float)i) * interval) % (interval * (float)symbolObjects.Count);
				if (offset < -1.5f || offset > 1.5f)
				{
					symbolObjects[i].SetActive(false);
					continue;
				}
				symbolObjects[i].SetActive(true);
				symbolObjects[i].transform.localPosition = Vector3.up * offset;
			}
		}

		private void Update()
		{
			if (spinning)
			{
				rotation += Time.deltaTime * speed;
				UpdateReelPosition();
			}
		}

		public void StartSpin(int result)
		{
			this.result = result;
			spinning = true;
		}

		public void StopSpin()
		{
			spinning = false;
			rotation = symbolObjects.Count + result;
			UpdateReelPosition();
		}
	}
}
