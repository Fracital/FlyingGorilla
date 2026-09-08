using UnityEngine;

public class GorillaSkinSetter : MonoBehaviour
{
	public GorillaData data;

	public GorillaSkinAssets gorillaSkin;

	public GorillaWing wing;

	public bool automaticallyChangeSkin = true;

	private Renderer _playerRenderer;

	private Material _previousMaterial;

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
