using UnityEngine;
using UnityEngine.UI;

public class LevelStartButton : MonoBehaviour
{
	[HideInInspector]
	public Button button;

	public Text levelStartButtonText;

	public Image bananaRushIcon;

	private void Awake()
	{
		button = GetComponent<Button>();
	}

	public void SetBananaRushMode()
	{
		levelStartButtonText.gameObject.SetActive(false);
		bananaRushIcon.gameObject.SetActive(true);
	}

	public void SetLevelMode()
	{
		levelStartButtonText.gameObject.SetActive(true);
		bananaRushIcon.gameObject.SetActive(false);
		levelStartButtonText.text = (GamePlayManager.GetClearedLevel() + 1).ToString();
	}

	public void StartLevel()
	{
		GamePlayManager.SetNextRandomLevel();
		UIManager.Instance.PrepareLevel();
	}
}
