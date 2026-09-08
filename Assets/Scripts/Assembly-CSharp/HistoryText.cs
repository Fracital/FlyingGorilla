using TMPro;
using UnityEngine;

public class HistoryText : MonoBehaviour
{
	public static HistoryText Instance;

	private string[] history = new string[9];

	private TextMeshProUGUI myText;

	// v3.10 dead field: incremented by addHistory but never read.
	private int count;

	private void Start()
	{
		Instance = this;
		myText = GetComponent<TextMeshProUGUI>();
		myText.text = getHistoryString();
	}

	public static void AddHistory(string lot)
	{
		// v3.10 behavior: the binary calls UnityEngine.Object.op_Implicit (the Unity
		// lifetime check), not op_Inequality. Keep the implicit-bool form.
		if (Instance)
		{
			Instance.addHistory(lot);
		}
	}

	private void addHistory(string h)
	{
		if (!(h == ""))
		{
			for (int num = history.Length - 1; num > 0; num--)
			{
				history[num] = history[num - 1];
			}
			history[0] = h;
			count++;
			myText.text = getHistoryString();
		}
	}

	private string getHistoryString()
	{
		string text = "";
		for (int i = 0; i < history.Length; i++)
		{
			text = text + history[i] + "\n";
		}
		return text;
	}
}
