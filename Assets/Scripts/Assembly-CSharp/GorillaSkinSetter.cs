using UnityEngine;

public class GorillaSkinSetter : MonoBehaviour
{
	public GorillaData data;

	public GorillaSkinAssets gorillaSkin;

	public GorillaWing wing;

	public bool automaticallyChangeSkin = true;

	private Renderer _playerRenderer;

	private Material _previousMaterial;

	private const int AllenDingSkinId = 42;

	private const string AllenDingHeadResource = "AllenDingHead";

	private const string HeadBoneName = "Head";

	private void Awake()
	{
		_playerRenderer = GetComponentInChildren<Renderer>();
	}

	private void Start()
	{
		if (automaticallyChangeSkin)
		{
			ChangeSkinDefault();
		}
	}

	private void ChangeSkinDefault()
	{
		SetCharacterMaterial(GorillaSkinManager.SelectedCharacterData);
	}

	private void ChangeCharacterToHuman()
	{
		GameObject gameObject = Object.Instantiate(gorillaSkin.baseMale, transform);
		transform.Find("GorillaLowPoly").gameObject.SetActive(false);
		wing.gameObject.SetActive(false);
		_playerRenderer = gameObject.GetComponentInChildren<Renderer>();
	}

	public void SetCharacterMaterial(GorillaData data)
	{
		this.data = data;
		if (data.IsHuman && automaticallyChangeSkin)
		{
			ChangeCharacterToHuman();
		}
		_playerRenderer.material = data.SkinAsset.skinMaterial;
		UpdateHeadAttachment(data);
	}

	private void UpdateHeadAttachment(GorillaData data)
	{
		Transform existing = FindDescendant(transform, AllenDingHeadResource);
		if (existing != null)
		{
			if (Application.isPlaying) Destroy(existing.gameObject);
			else DestroyImmediate(existing.gameObject);
		}
		if (data == null || data.Id != AllenDingSkinId || data.IsHuman) return;
		Transform headBone = FindDescendant(transform, HeadBoneName);
		if (headBone == null)
		{
			Debug.LogWarning(string.Format("GorillaSkinSetter: no '{0}' bone under {1}", HeadBoneName, name), this);
			return;
		}
		GameObject prefab = Resources.Load<GameObject>(AllenDingHeadResource);
		if (prefab == null)
		{
			Debug.LogWarning(string.Format("GorillaSkinSetter: Resources/{0} not found", AllenDingHeadResource), this);
			return;
		}
		GameObject head = Instantiate(prefab, headBone, false);
		head.name = AllenDingHeadResource;
		// Gatcha previews are re-layered before the material is set, so inherit the bone's layer.
		foreach (Transform t in head.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = headBone.gameObject.layer;
	}

	private static Transform FindDescendant(Transform root, string childName)
	{
		for (int i = 0; i < root.childCount; i++)
		{
			Transform child = root.GetChild(i);
			if (child.name == childName) return child;
			Transform found = FindDescendant(child, childName);
			if (found != null) return found;
		}
		return null;
	}

	public void SetWingActive(bool active)
	{
		wing.gameObject.SetActive(active);
	}

	public void ChangeMaterialTemporarily(Material material)
	{
		_previousMaterial = _playerRenderer.material;
		_playerRenderer.material = material;
	}

	public void RevertMaterial()
	{
		_playerRenderer.material = _previousMaterial;
	}
}
