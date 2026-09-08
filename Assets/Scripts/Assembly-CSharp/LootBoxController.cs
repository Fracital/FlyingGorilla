using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class LootBoxController : MonoBehaviour
{
	public int idIcon;

	public int idEffect;

	public bool isOpened;

	public GameObject[] IconPrefabs;

	public GameObject[] EffectPrefabs;

	public GameObject[] DesFxObjs;

	public GameObject[] DesIconObjs;

	private GameObject Lootbox;

	public Text effectsText;

	public Text nameEffectText;

	private void Start()
	{
		idIcon++;
		idEffect++;
		effectsText.text = "Type       " + idEffect + " / 25";
		nameEffectText.text = EffectPrefabs[idEffect].gameObject.name;
		SetupVfx();
		isOpened = false;
	}

	private void OnMouseDown()
	{
		if (!isOpened)
		{
			StartCoroutine(PlayFx());
		}
	}

	private IEnumerator PlayFx()
	{
		if (idEffect >= 25)
		{
			idEffect = 25;
		}
		if (idEffect <= 1)
		{
			idEffect = 1;
		}
		isOpened = true;
		effectsText.text = "Type       " + idEffect + " / 25";
		yield return new WaitForSeconds(0.2f);
		Destroy(Lootbox);
		Lootbox = Instantiate(IconPrefabs[2], transform.position, transform.rotation);
		yield return new WaitForSeconds(0.1f);
		Instantiate(EffectPrefabs[idEffect], transform.position, transform.rotation);
		CameraShake.myCameraShake.shakeTimer = 0.1f;
		CameraShake.myCameraShake.shakeAmount = 0.3f;
	}

	private IEnumerator PlayIcon()
	{
		DesIconObjs = GameObject.FindGameObjectsWithTag("Icon");
		for (int i = 0; i < DesIconObjs.Length; i++)
		{
			Destroy(DesIconObjs[i].gameObject);
		}
		yield return new WaitForSeconds(0.1f);
		Lootbox = Instantiate(IconPrefabs[1], transform.position, transform.rotation);
	}

	public void ChangedFx(int i)
	{
		ResetVfx();
		idEffect += i;
		if (idEffect >= 25)
		{
			idEffect = 25;
		}
		if (idEffect <= 1)
		{
			idEffect = 1;
		}
		effectsText.text = "Type       " + idEffect + " / 25";
		nameEffectText.text = EffectPrefabs[idEffect].gameObject.name;
	}

	public void SetupVfx()
	{
		Lootbox = Instantiate(IconPrefabs[1], transform.position, transform.rotation);
	}

	public void PlayAllVfx()
	{
		if (!isOpened)
		{
			StartCoroutine(PlayFx());
		}
	}

	public void ResetVfx()
	{
		DesFxObjs = GameObject.FindGameObjectsWithTag("Effects");
		for (int i = 0; i < DesFxObjs.Length; i++)
		{
			Destroy(DesFxObjs[i].gameObject);
		}
		isOpened = false;
		DesIconObjs = GameObject.FindGameObjectsWithTag("Icon");
		for (int i = 0; i < DesIconObjs.Length; i++)
		{
			Destroy(DesIconObjs[i].gameObject);
		}
		StartCoroutine(PlayIcon());
	}
}
