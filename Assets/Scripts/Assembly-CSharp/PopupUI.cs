using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(100)]
public class PopupUI : MonoBehaviour
{
	public Toast toast;

	public PopupView popUp;

	public static PopupUI Instance { get; private set; }

	public static IntUnityEvent ShowPopup(string title, string message, string[] buttonTexts)
	{
		return Instance.SetPopupUI(title, message, buttonTexts);
	}

	public static IntUnityEvent ShowPopup(string title, string message)
	{
		return ShowPopup(title, message, new string[1] { "OK" });
	}

	public static void ShowToast(string message)
	{
		Instance.toast.ShowToast(message);
	}

	private IntUnityEvent SetPopupUI(string title, string message, string[] buttonTexts)
	{
		Button[] buttons = popUp.buttons;
		IntUnityEvent onComplete = new IntUnityEvent();
		popUp.SetPopup(title, message);
		for (int i = 0; i < buttons.Length; i++)
		{
			if (i >= buttonTexts.Length)
			{
				buttons[i].gameObject.SetActive(false);
				continue;
			}
			int j = i;
			buttons[j].gameObject.SetActive(true);
			buttons[j].GetComponentInChildren<Text>().text = buttonTexts[j];
			buttons[j].onClick.RemoveAllListeners();
			buttons[j].onClick.AddListener(delegate
			{
				onComplete.Invoke(j);
				popUp.Hide();
			});
		}
		popUp.Show();
		return onComplete;
	}

	private void OnEnable()
	{
		if (Instance == null)
		{
			Instance = this;
			Application.logMessageReceived += HandleLog;
			Object.DontDestroyOnLoad(base.gameObject);
		}
	}

	private void OnDisable()
	{
		if (Instance == this)
		{
			Application.logMessageReceived -= HandleLog;
		}
	}

	private void HandleLog(string log, string stacktrace, LogType logType)
	{
	}
}
