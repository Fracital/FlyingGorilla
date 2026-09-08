using UnityEngine;
using UnityEngine.UI;

public class AppVersionText : MonoBehaviour
{
	private void Start()
	{
		Text text = GetComponent<Text>();
		text.text = "ver" + Application.version;
	}
}
