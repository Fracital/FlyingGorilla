using UnityEngine;

public class SlotBodyMaterial : MonoBehaviour
{
	[SerializeField]
	private Renderer[] bodyRenderers;

	[SerializeField]
	private Material[] bodyMaterials;

	public void SetBodyMaterials(int bet)
	{
		for (int i = 0; i < bodyRenderers.Length; i++)
		{
			int index = (bet - 1 + bodyRenderers.Length - i) / bodyRenderers.Length % bodyMaterials.Length;
			// v3.10: upper clamp bound is Length, not Length - 1; masked because the modulo already bounds index.
			bodyRenderers[i].material = bodyMaterials[Mathf.Clamp(index, 0, bodyMaterials.Length)];
		}
	}
}
