using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using GR_InfiniCoin;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Localization;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

public class GatchaController : MonoBehaviour
{
	private Transform chest;

	[SerializeField]
	private List<GameObject> resultGameObjects;

	private int selected = -1;

	public Camera thisCamera;

	public Color backgroundColor;

	public GameObject chestPrefab;

	public GameObject gorillaPrefab;

	public GameObject wingPrefab;

	public float shakeFrequency;

	public float shakePower;

	public GatchaResultPanel gatchaResultPanel;

	public Image whiteOut;

	public ExpGroup expGroup;

	public AudioClip squeakSound;

	public AudioClip openSound;

	public GameObject particlePrefab;

	public ObjectScrollView scroll;

	public LocalizedString notEnoughDiamondMessage;

	public UnityEngine.InputSystem.PlayerInput playerInput;

	private UnityAction onGatchaFinish;

	private List<GatchaResultData> gatchaResultData;

	private void Update()
	{
		if (selected != -1)
		{
			resultGameObjects[selected].transform.Rotate(Vector3.up, Time.deltaTime * 90f);
		}
	}

	private void OverlayGatchaCameraToMainCamera()
	{
		List<Camera> stack = GetMainCameraStack();
		if (stack == null || !thisCamera)
		{
			return;
		}
		// URP reads the missing data while formatting its own warning, so a stacked camera
		// without Overlay-typed data throws once per frame instead of being skipped.
		UniversalAdditionalCameraData data = thisCamera.GetUniversalAdditionalCameraData();
		if (!data)
		{
			return;
		}
		data.renderType = CameraRenderType.Overlay;
		if (!stack.Contains(thisCamera))
		{
			stack.Add(thisCamera);
		}
	}

	private void RemoveOverlay()
	{
		List<Camera> stack = GetMainCameraStack();
		if (stack == null)
		{
			return;
		}
		if (thisCamera)
		{
			stack.Remove(thisCamera);
		}
		stack.RemoveAll(IsUnrenderableOverlay);
	}

	private static bool IsUnrenderableOverlay(Camera camera)
	{
		if (!camera)
		{
			return true;
		}
		return !camera.TryGetComponent<UniversalAdditionalCameraData>(out UniversalAdditionalCameraData data) || data.renderType != CameraRenderType.Overlay;
	}

	private static List<Camera> GetMainCameraStack()
	{
		Camera main = Camera.main;
		if (!main)
		{
			return null;
		}
		UniversalAdditionalCameraData data = main.GetUniversalAdditionalCameraData();
		return data ? data.cameraStack : null;
	}

	private void OnDestroy()
	{
		RemoveOverlay();
	}

	private void DestroyGatchaManager()
	{
		UIManager.Instance.tabView.Show();
		RemoveOverlay();
		onGatchaFinish.Invoke();
		resultGameObjects?.ForEach((GameObject o) => UnityEngine.Object.Destroy(o));
		UnityEngine.Object.Destroy(base.gameObject);
	}

	public void PurchaseGatcha(int count, UnityAction gatchaFinish)
	{
		UIManager.Instance.tabView.Hide();
		onGatchaFinish = gatchaFinish;
		OverlayGatchaCameraToMainCamera();
		count = Mathf.Clamp(count, 1, 10);
		RankedApi.Instance.DrawGatcha(count, delegate(RankedApi.GatchaResponse reply, string failure)
		{
			if (failure != null || reply == null)
			{
				PopupUI.ShowToast(failure != null && failure.Contains("diamonds") ? LocalizationSafe.Get(notEnoughDiamondMessage) : failure ?? "Communication error.");
				DestroyGatchaManager();
				return;
			}
			gatchaResultData = new List<GatchaResultData>(reply.results.Length);
			foreach (RankedApi.GatchaResult result in reply.results)
				gatchaResultData.Add(new GatchaResultData(result.is_new, (GatchaItemType)result.item_type, result.item_id));
			StartGatcha(gatchaResultData);
			AdController.AddInterstitialAdPoint(0.4f);
		});
	}

	public void StartGatcha(List<GatchaResultData> results)
	{
		StartCoroutine(GatchaOpen(results));
		scroll.onSelectedChanged.AddListener(delegate(int i)
		{
			ShowUi(i);
			selected = i;
		});
	}

	private GameObject InstantiateGatchaObject(GameObject prefab)
	{
		GameObject gameObject = UnityEngine.Object.Instantiate(prefab, scroll.transform);
		SetLayer(gameObject, 10);
		return gameObject;
	}

	private GameObject InstantiateGorilla(int id)
	{
		GameObject gameObject = InstantiateGatchaObject(gorillaPrefab);
		GorillaSkinSetter component = gameObject.GetComponent<GorillaSkinSetter>();
		component.automaticallyChangeSkin = false;
		component.SetCharacterMaterial(GorillaSkinManager.FindDataById(id));
		component.SetWingActive(false);
		gameObject.transform.position = -Vector3.up;
		return gameObject;
	}

	private GameObject InstantiateWing(int id)
	{
		GameObject gameObject = InstantiateGatchaObject(wingPrefab);
		GorillaWing component = gameObject.GetComponent<GorillaWing>();
		component.automaticallyChangeWingMaterial = false;
		component.ChangeWing(id);
		return gameObject;
	}

	private void SetLayer(GameObject target, int layerId)
	{
		target.layer = layerId;
		foreach (Transform item in target.transform)
		{
			SetLayer(item.gameObject, layerId);
		}
	}

	public void CloseGatchaUi()
	{
		DestroyGatchaManager();
	}

	private IEnumerator GatchaOpen(List<GatchaResultData> results)
	{
		thisCamera.gameObject.SetActive(false);
		thisCamera.backgroundColor = backgroundColor;
		whiteOut.color = new Color(backgroundColor.r, backgroundColor.g, backgroundColor.b, backgroundColor.a - 1f);
		whiteOut.DOFade(1f, 0.3f);
		yield return new WaitForSeconds(0.3f);
		thisCamera.gameObject.SetActive(true);
		whiteOut.DOFade(0f, 0.3f);
		chest = InstantiateGatchaObject(chestPrefab).transform;
		while (!Input.GetButton("Fire1"))
		{
			yield return new WaitForEndOfFrame();
		}
		float pressTime = 0f;
		AudioManager.PlayOneShot(squeakSound);
		// GetButtonDown (not GetButton) extends the hold past 1s, so it only ever re-fires on the press frame.
		while (pressTime < 1f || Input.GetButtonDown("Fire1"))
		{
			pressTime += Time.deltaTime;
			float num = Mathf.Sin(pressTime * shakeFrequency) * Mathf.Clamp(pressTime * 0.5f, 0f, shakePower);
			chest.transform.localScale = Vector3.one * (Mathf.Clamp(1f - pressTime, 0.6f, 1f) + num);
			yield return new WaitForEndOfFrame();
		}
		UnityEngine.Object.Instantiate(particlePrefab, base.transform).transform.position = Vector3.forward;
		chest.transform.DOScale(Vector3.one * 1.3f, 0.2f).SetEase(Ease.Linear);
		whiteOut.color = new Color(1f, 1f, 1f, 0f);
		whiteOut.DOFade(1f, 0.2f);
		yield return new WaitForSeconds(0.2f);
		AudioManager.PlayOneShot(openSound);
		UnityEngine.Object.Destroy(chest.gameObject);
		resultGameObjects = CreateGathcaObject(results);
		scroll.itemList = resultGameObjects;
		scroll.Initialize();
		scroll.Select(0);
		whiteOut.DOFade(0f, 0.2f);
		ShowUi(0);
	}

	private void ShowUi(int index)
	{
		Debug.Log(index);
		GatchaResultData data = gatchaResultData[index];
		gatchaResultPanel.titleText.text = (data.isNew ? "NEW" : ((data.itemType != GatchaItemType.Skin) ? "Useless" : "Exp 2"));
		gatchaResultPanel.gameObject.SetActive(true);
		bool flag = data.itemType == GatchaItemType.Skin && !data.isNew;
		expGroup.gameObject.SetActive(flag);
		if (flag)
		{
			GorillaData gorillaData = GorillaSkinManager.FindDataById(data.id);
			expGroup.EarnExpAnimation(gorillaData.Level, gorillaData.Candy - 2, gorillaData.Candy, gorillaData.LevelUpCandyCost());
		}
	}

	private List<GameObject> CreateGathcaObject(List<GatchaResultData> results)
	{
		List<GameObject> list = new List<GameObject>();
		foreach (GatchaResultData result in results)
		{
			if (result.itemType == GatchaItemType.Skin)
			{
				list.Add(InstantiateGorilla(result.id));
			}
			if (result.itemType == GatchaItemType.Wing)
			{
				list.Add(InstantiateWing(result.id));
			}
		}
		return list;
	}
}
