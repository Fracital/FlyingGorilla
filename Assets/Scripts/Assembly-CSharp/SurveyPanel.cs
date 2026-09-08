using System.Collections.Generic;
using UnityEngine;

public class SurveyPanel : MonoBehaviour
{
	public List<SurveyData> surveyData;

	public List<SurveyData> compareSurvey;

	public UIView uiView;

	public void SendSurvey()
	{
		FirebaseDb firebaseDb = GameController.Instance.transform.Find("Firebase").GetComponent<FirebaseDb>();
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		// v3.10 bug: walks compareSurvey, so nothing in surveyData is ever collected
		foreach (SurveyData item in compareSurvey)
		{
			if (item.slider)
			{
				dictionary[item.title.text] = item.slider.value;
			}
			if (item.inputField)
			{
				dictionary[item.title.text] = item.inputField.text;
			}
		}
		dictionary["LotteryMachine"] = string.Format("{0}", PlayerPrefs.GetInt("LotteryMachineOldSlot"));
		dictionary["LotteryMachineTest"] = string.Format("{0}", PlayerPrefs.GetInt("LotteryMachineTypeDebug"));
		firebaseDb.SendSurvey("survey4", dictionary);
		Debug.Log("send survey");
		Inventory.Gold.Earn(Inventory.BananaValue.Value * 5.0);
		uiView.Hide();
	}
}
