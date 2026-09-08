using UnityEngine;
using UnityEngine.UI;

public class HighScoreText : MonoBehaviour
{
	public Text myText;

	private void OnEnable()
	{
		myText.text = PlayerPrefs.GetInt("BestScore", 0).ToString();
	}
}
