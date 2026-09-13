using EasyMobile;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class GorillaSkinSelectView : MonoBehaviour
{
	public GameObject okButton;

	public GameObject getButton;

	[FormerlySerializedAs("costText")]
	public Text descriptionText;

	public ExpGroup expGroup;

	public Button levelUpButton;

	public Color normalTextColor = Color.white;

	public Color havingTextColor = Color.yellow;

	public GatchaButton gatchaButton;

	public Text dataText;

	public SkinSelectToggle skinSelectModeToggle;

	public Material highlightMaterial;

	public static GorillaSkinSelectView Instance;

	private GorillaData currentData;

	private void Awake()
	{
		Instance = this;
	}

	public void SetGorillaSkinSelectUiToWing()
	{
		gatchaButton.UpdateButton();
		dataText.text = "";
		descriptionText.enabled = false;
		expGroup.gameObject.SetActive(false);
		levelUpButton.gameObject.SetActive(false);
		descriptionText.text = "";
	}

	public void UpdateGorillaSkinSelectUi()
	{
		SetGorillaSkinSelectUi(currentData);
	}

	public void SetGorillaSkinSelectUi(GorillaData data)
	{
		currentData = data;
		int level = data.Level;
		GorillaGetWay way = data.GetWay();
		string description = ((level > 0) ? string.Format("{0} +{1:f1}%", data.Ability.Name, data.Ability.power * (float)level) : data.GetWayText());
		gatchaButton.UpdateButton();
		int currentLevel = data.Level;
		int currentCandy = data.Candy;
		dataText.text = string.Format("{0}", data);
		okButton.SetActive(level > 0);
		// v3.10 behavior: non-short-circuit & in the binary, both operands always evaluated.
		getButton.SetActive((way != GorillaGetWay.Random) & (level < 1));
		descriptionText.enabled = true;
		descriptionText.color = ((level <= 0) ? normalTextColor : havingTextColor);
		expGroup.gameObject.SetActive(true);
		expGroup.SetUi(currentLevel, currentCandy, currentLevel * currentLevel);
		// v3.10 behavior: non-short-circuit & in the binary, both operands always evaluated.
		levelUpButton.gameObject.SetActive(currentLevel >= 1 && ((currentLevel < 100) & (currentCandy >= currentLevel * currentLevel)));
		descriptionText.text = description;
	}

	public void UseCurrentSkin()
	{
		if (SkinSelectManager.Instance == null)
		{
			return;
		}
		int selectedCharacterId = SkinSelectManager.Instance.selectedCharacterId;
		if (GorillaSkinManager.CheckHaving(selectedCharacterId))
		{
			RankedApi.Instance.SelectSkin("gorilla", selectedCharacterId, failure =>
			{
				if (failure != null) PopupUI.ShowToast(failure);
			});
		}
	}

	public void BackButtonClick()
	{
		if (skinSelectModeToggle.IsSkinSelect())
		{
			UIManager.Instance.ShowTitleUi();
			GameController.Instance.LoadTitle();
		}
		else
		{
			skinSelectModeToggle.ChangeToggle(true);
		}
	}

	public void GetButtonClick()
	{
		int selectedId = SkinSelectManager.Instance.selectedCharacterId;
		GorillaData selectedData = GorillaSkinManager.FindDataById(selectedId);
		switch (selectedData.GetWay())
		{
		case GorillaGetWay.RewardedAd:
			if (!RemoveAds.IsHaving() || selectedData.Level > 0)
			{
				if (!Advertising.IsRewardedAdReady())
				{
					PopupUI.ShowToast("Communication error.");
					break;
				}
				// v3.10 behavior: the handler is added on every click and never removed.
				Advertising.RewardedAdCompleted += delegate
				{
					selectedData.GetGorilla();
					SkinSelectManager.Instance.ShowNewGorilla(selectedId);
					SetGorillaSkinSelectUi(selectedData);
				};
				Advertising.ShowRewardedAd();
				break;
			}
			selectedData.GetGorilla();
			SkinSelectManager.Instance.ShowNewGorilla(selectedId);
			break;
		case GorillaGetWay.Level:
			if (!selectedData.CheckMeetRequirementToGet())
			{
				PopupUI.ShowToast(string.Format("Level {0}", selectedData.SkinAsset.requireValue));
				break;
			}
			selectedData.GetGorilla();
			SkinSelectManager.Instance.ShowNewGorilla(selectedId);
			break;
		case GorillaGetWay.Score:
			if (!selectedData.CheckMeetRequirementToGet())
			{
				PopupUI.ShowToast(string.Format("Endless Mode Score {0}", selectedData.SkinAsset.requireValue));
				break;
			}
			selectedData.GetGorilla();
			SkinSelectManager.Instance.ShowNewGorilla(selectedId);
			break;
		}
		SetGorillaSkinSelectUi(selectedData);
	}
}
