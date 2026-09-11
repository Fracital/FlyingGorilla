using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// One account modal for every build target: same layout, copy and state machine
// on WebGL, editor and native players.
public class AccountModalView : MonoBehaviour
{
	private enum State
	{
		Anonymous,
		Busy,
		Secured
	}

	public static AccountModalView Instance { get; private set; }

	private PopupView _view;
	private GameObject _usernameRow;
	private GameObject _passwordRow;
	private InputField _usernameLegacy;
	private TMP_InputField _usernameTmp;
	private InputField _passwordLegacy;
	private TMP_InputField _passwordTmp;
	private Button _signUpButton;
	private Button _logInButton;
	private Button _backdrop;
	private State _state;
	private string _error;

	// Built by cloning the shared popup so the frame, font and palette match the
	// rest of the game without new scene assets.
	public static AccountModalView Build(Component fieldTemplate)
	{
		if (Instance != null)
		{
			return Instance;
		}
		if (PopupUI.Instance == null || PopupUI.Instance.popUp == null || fieldTemplate == null)
		{
			return null;
		}

		PopupView source = PopupUI.Instance.popUp;
		GameObject clone = Instantiate(source.gameObject, source.transform.parent);
		clone.name = "AccountModal";
		PopupView view = clone.GetComponent<PopupView>();
		if (view == null)
		{
			DestroyImmediate(clone);
			return null;
		}

		AccountModalView modal = clone.AddComponent<AccountModalView>();
		modal._view = view;
		modal.BuildFields(fieldTemplate);
		modal.BindButtons();
		modal.BindBackdrop();
		Instance = modal;
		view.Hide();
		return modal;
	}

	private void BuildFields(Component fieldTemplate)
	{
		Transform templateRow = fieldTemplate.transform.parent;
		if (templateRow == null)
		{
			return;
		}
		// Stack the fields directly above the button row.
		Transform anchor = _signUpAnchor();
		_usernameRow = CloneField(templateRow, anchor, "Username", false, out _usernameLegacy, out _usernameTmp);
		_passwordRow = CloneField(templateRow, anchor, "Password", true, out _passwordLegacy, out _passwordTmp);
		LayoutModal(anchor);
	}

	// The popup card positions its children by hand, so the cloned rows need
	// explicit rects instead of inheriting the settings-list layout.
	private void LayoutModal(Transform buttonGroup)
	{
		RectTransform container = buttonGroup != null ? buttonGroup.parent as RectTransform : null;
		if (container == null)
		{
			return;
		}
		container.sizeDelta = new Vector2(container.sizeDelta.x, 360f);

		RectTransform buttons = buttonGroup as RectTransform;
		if (buttons != null)
		{
			buttons.anchorMin = new Vector2(0f, 0f);
			buttons.anchorMax = new Vector2(1f, 0f);
			buttons.pivot = new Vector2(0.5f, 0f);
			buttons.sizeDelta = new Vector2(-24f, 43f);
			buttons.anchoredPosition = new Vector2(0f, 22f);
		}

		PlaceRow(_usernameRow, 134f);
		PlaceRow(_passwordRow, 86f);

		// The icon is hand-placed for the shipped card height, so it has to be
		// re-anchored to the top edge after the card grows.
		RectTransform icon = container.Find("Icon") as RectTransform;
		if (icon != null)
		{
			icon.anchorMin = new Vector2(0.5f, 1f);
			icon.anchorMax = new Vector2(0.5f, 1f);
			icon.pivot = new Vector2(0.5f, 0.5f);
			icon.anchoredPosition = new Vector2(0f, 0f);
		}

		Text[] texts = container.GetComponentsInChildren<Text>(true);
		for (int i = 0; i < texts.Length; i++)
		{
			RectTransform rect = texts[i].rectTransform;
			if (texts[i].gameObject.name == "Title")
			{
				rect.anchorMin = new Vector2(0f, 1f);
				rect.anchorMax = new Vector2(1f, 1f);
				rect.pivot = new Vector2(0.5f, 1f);
				rect.sizeDelta = new Vector2(-16f, 34f);
				rect.anchoredPosition = new Vector2(0f, -44f);
				continue;
			}
			if (texts[i].gameObject.name != "Message")
			{
				continue;
			}
			rect.anchorMin = new Vector2(0f, 1f);
			rect.anchorMax = new Vector2(1f, 1f);
			rect.pivot = new Vector2(0.5f, 1f);
			rect.sizeDelta = new Vector2(-40f, 56f);
			rect.anchoredPosition = new Vector2(0f, -84f);
		}
	}

	private static void PlaceRow(GameObject row, float bottomOffset)
	{
		if (row == null)
		{
			return;
		}
		RectTransform rect = row.transform as RectTransform;
		if (rect == null)
		{
			return;
		}
		rect.anchorMin = new Vector2(0f, 0f);
		rect.anchorMax = new Vector2(1f, 0f);
		rect.pivot = new Vector2(0.5f, 0f);
		rect.sizeDelta = new Vector2(-40f, 40f);
		rect.anchoredPosition = new Vector2(0f, bottomOffset);
		rect.localScale = Vector3.one;

		// The cloned settings row keeps a narrow fixed-width input; fill the row.
		Graphic background = row.GetComponent<Graphic>();
		if (background != null)
		{
			background.enabled = false;
		}
		Selectable field = (Selectable)row.GetComponentInChildren<InputField>(true)
			?? row.GetComponentInChildren<TMP_InputField>(true);
		if (field == null)
		{
			return;
		}
		RectTransform fieldRect = field.transform as RectTransform;
		if (fieldRect == null)
		{
			return;
		}
		fieldRect.anchorMin = Vector2.zero;
		fieldRect.anchorMax = Vector2.one;
		fieldRect.pivot = new Vector2(0.5f, 0.5f);
		fieldRect.offsetMin = Vector2.zero;
		fieldRect.offsetMax = Vector2.zero;
		fieldRect.localScale = Vector3.one;
	}

	// Buttons sit under their own group inside the popup card; fields belong in
	// that same card, immediately above the group.
	private Transform _signUpAnchor()
	{
		if (_view.buttons == null || _view.buttons.Length == 0 || _view.buttons[0] == null)
		{
			return null;
		}
		return _view.buttons[0].transform.parent;
	}

	private GameObject CloneField(Transform templateRow, Transform anchor, string placeholder, bool secret,
		out InputField legacyField, out TMP_InputField tmpField)
	{
		legacyField = null;
		tmpField = null;
		Transform parent = anchor != null ? anchor.parent : _view.transform;
		GameObject clone = Instantiate(templateRow.gameObject, parent);
		clone.name = "Account" + placeholder + "Row";
		if (anchor != null)
		{
			clone.transform.SetSiblingIndex(anchor.GetSiblingIndex());
		}
		StripLocalizeComponents(clone);

		InputField legacy = clone.GetComponentInChildren<InputField>(true);
		if (legacy != null)
		{
			SilenceEvents(legacy);
			legacy.onValueChanged.RemoveAllListeners();
			legacy.onEndEdit.RemoveAllListeners();
			legacy.SetTextWithoutNotify(string.Empty);
			legacy.readOnly = false;
			legacy.interactable = true;
			legacy.characterLimit = secret ? 128 : 20;
			legacy.contentType = secret ? InputField.ContentType.Password : InputField.ContentType.Alphanumeric;
			Text hint = legacy.placeholder as Text;
			if (hint != null) hint.text = placeholder;
			legacyField = legacy;
		}

		TMP_InputField tmp = clone.GetComponentInChildren<TMP_InputField>(true);
		if (tmp != null)
		{
			SilenceEvents(tmp);
			tmp.onValueChanged.RemoveAllListeners();
			tmp.onEndEdit.RemoveAllListeners();
			tmp.SetTextWithoutNotify(string.Empty);
			tmp.readOnly = false;
			tmp.interactable = true;
			tmp.characterLimit = secret ? 128 : 20;
			tmp.contentType = secret ? TMP_InputField.ContentType.Password : TMP_InputField.ContentType.Alphanumeric;
			TextMeshProUGUI hint = tmp.placeholder as TextMeshProUGUI;
			if (hint != null) hint.text = placeholder;
			tmpField = tmp;
		}

		SetRowCaption(clone, legacy != null ? legacy.transform : (tmp != null ? tmp.transform : null), string.Empty);
		return clone;
	}

	// Unity Localization would overwrite the placeholder and caption on the clone.
	private static void StripLocalizeComponents(GameObject root)
	{
		MonoBehaviour[] components = root.GetComponentsInChildren<MonoBehaviour>(true);
		for (int i = 0; i < components.Length; i++)
		{
			if (components[i] != null && components[i].GetType().Name.Contains("Localize"))
			{
				Destroy(components[i]);
			}
		}
	}

	// The scene wires listeners through serialized fields that RemoveAllListeners
	// cannot reach, so every UnityEventBase on the component must be switched off.
	private static void SilenceEvents(Component target)
	{
		if (target == null)
		{
			return;
		}
		Type type = target.GetType();
		while (type != null)
		{
			System.Reflection.FieldInfo[] fields = type.GetFields(System.Reflection.BindingFlags.Instance
				| System.Reflection.BindingFlags.Public
				| System.Reflection.BindingFlags.NonPublic
				| System.Reflection.BindingFlags.DeclaredOnly);
			for (int i = 0; i < fields.Length; i++)
			{
				if (!typeof(UnityEngine.Events.UnityEventBase).IsAssignableFrom(fields[i].FieldType))
				{
					continue;
				}
				UnityEngine.Events.UnityEventBase evt = fields[i].GetValue(target) as UnityEngine.Events.UnityEventBase;
				if (evt == null)
				{
					continue;
				}
				int count = evt.GetPersistentEventCount();
				for (int j = 0; j < count; j++)
				{
					evt.SetPersistentListenerState(j, UnityEngine.Events.UnityEventCallState.Off);
				}
			}
			type = type.BaseType;
		}
	}

	private static void SetRowCaption(GameObject row, Transform inputRoot, string caption)
	{
		Text[] labels = row.GetComponentsInChildren<Text>(true);
		for (int i = 0; i < labels.Length; i++)
		{
			if (inputRoot != null && labels[i].transform.IsChildOf(inputRoot)) continue;
			labels[i].text = caption;
			return;
		}
		TextMeshProUGUI[] tmpLabels = row.GetComponentsInChildren<TextMeshProUGUI>(true);
		for (int i = 0; i < tmpLabels.Length; i++)
		{
			if (inputRoot != null && tmpLabels[i].transform.IsChildOf(inputRoot)) continue;
			tmpLabels[i].text = caption;
			return;
		}
	}

	private void BindButtons()
	{
		Button[] buttons = _view.buttons;
		if (buttons == null)
		{
			return;
		}
		if (buttons.Length > 0 && buttons[0] != null)
		{
			_signUpButton = buttons[0];
			SilenceEvents(_signUpButton);
			_signUpButton.onClick.RemoveAllListeners();
			_signUpButton.onClick.AddListener(OnLeftPressed);
		}
		if (buttons.Length > 1 && buttons[1] != null)
		{
			_logInButton = buttons[1];
			SilenceEvents(_logInButton);
			_logInButton.onClick.RemoveAllListeners();
			_logInButton.onClick.AddListener(OnRightPressed);
		}
		for (int i = 2; i < buttons.Length; i++)
		{
			if (buttons[i] != null) buttons[i].gameObject.SetActive(false);
		}
	}

	private static void SetButtonLabel(Button button, string label)
	{
		if (button == null)
		{
			return;
		}
		Text legacy = button.GetComponentInChildren<Text>(true);
		if (legacy != null)
		{
			legacy.text = label;
			return;
		}
		TextMeshProUGUI tmp = button.GetComponentInChildren<TextMeshProUGUI>(true);
		if (tmp != null) tmp.text = label;
	}

	// The dimming overlay already spans the screen behind the card, so it doubles
	// as the click-outside-to-dismiss target.
	private void BindBackdrop()
	{
		Transform overlay = _view.transform.Find("Overlay");
		if (overlay == null)
		{
			return;
		}
		Graphic surface = overlay.GetComponent<Graphic>();
		if (surface == null)
		{
			return;
		}
		surface.raycastTarget = true;
		Button dismiss = overlay.GetComponent<Button>() ?? overlay.gameObject.AddComponent<Button>();
		SilenceEvents(dismiss);
		dismiss.onClick.RemoveAllListeners();
		// Without this the dim panel would tint on hover and press.
		dismiss.transition = Selectable.Transition.None;
		dismiss.targetGraphic = surface;
		dismiss.onClick.AddListener(OnBackdropPressed);
		_backdrop = dismiss;
	}

	private void OnBackdropPressed()
	{
		Dismiss();
	}

	// A submission in flight must not be abandoned half-way.
	private void Dismiss()
	{
		if (_state == State.Busy || _view == null || !_view.gameObject.activeInHierarchy)
		{
			return;
		}
		Close();
	}

	public void Open()
	{
		_error = null;
		ClearFields();
		RankedApi api = RankedApi.Instance;
		_state = api.IsSecured ? State.Secured : State.Anonymous;
		// Password managers cannot see the canvas, so WebGL collects credentials
		// in the DOM overlay instead of the in-canvas fields.
		if (_state == State.Anonymous && FgAccountForm.Supported
			&& FgAccountForm.Open(FgAccountForm.Mode.Create, null, OnOverlaySubmitted, OnOverlayCancelled))
		{
			return;
		}
		Refresh();
		_view.Show();
	}

	private void OnOverlaySubmitted(FgAccountForm.Mode mode, string username, string password)
	{
		Action<string> done = failure =>
		{
			if (failure != null)
			{
				// Leave the overlay up so the filled-in credential survives.
				FgAccountForm.Fail(failure);
				return;
			}
			FgAccountForm.Close();
			_error = null;
			_state = State.Secured;
			Refresh();
			PopupUI.ShowToast(mode == FgAccountForm.Mode.Create ? "Account secured" : "Signed in");
		};
		if (mode == FgAccountForm.Mode.Create)
		{
			RankedApi.Instance.ClaimAccount(username, password, done);
			return;
		}
		RankedApi.Instance.Login(username, password, done);
	}

	private void OnOverlayCancelled()
	{
		_error = null;
	}

	public void Close()
	{
		ClearFields();
		_view.Hide();
	}

	private void ClearFields()
	{
		if (_usernameLegacy != null) _usernameLegacy.SetTextWithoutNotify(string.Empty);
		if (_usernameTmp != null) _usernameTmp.SetTextWithoutNotify(string.Empty);
		if (_passwordLegacy != null) _passwordLegacy.SetTextWithoutNotify(string.Empty);
		if (_passwordTmp != null) _passwordTmp.SetTextWithoutNotify(string.Empty);
	}

	private string Read(InputField legacy, TMP_InputField tmp)
	{
		if (legacy != null) return (legacy.text ?? string.Empty).Trim();
		if (tmp != null) return (tmp.text ?? string.Empty).Trim();
		return string.Empty;
	}

	private void Refresh()
	{
		RankedApi api = RankedApi.Instance;
		bool secured = _state == State.Secured;
		bool busy = _state == State.Busy;

		string footer = _error;
		if (string.IsNullOrEmpty(footer))
		{
			if (busy) footer = "Working...";
			else if (secured) footer = "Signed in as @" + api.Username;
			else footer = "Playing as " + (api.CurrentPlayer != null ? api.CurrentPlayer.display_name : "a guest");
		}
		_view.SetPopup(secured ? "Account" : "Save your progress", footer);

		if (_usernameRow != null) _usernameRow.SetActive(!secured);
		if (_passwordRow != null) _passwordRow.SetActive(!secured);
		if (_usernameLegacy != null) _usernameLegacy.interactable = !busy;
		if (_usernameTmp != null) _usernameTmp.interactable = !busy;
		if (_passwordLegacy != null) _passwordLegacy.interactable = !busy;
		if (_passwordTmp != null) _passwordTmp.interactable = !busy;

		SetButtonLabel(_signUpButton, secured ? "Sign out" : "Sign up");
		SetButtonLabel(_logInButton, secured ? "Close" : "Log in");
		if (_signUpButton != null) _signUpButton.interactable = !busy;
		if (_logInButton != null) _logInButton.interactable = !busy;
		if (_backdrop != null) _backdrop.interactable = !busy;
	}

	private void OnLeftPressed()
	{
		if (_state == State.Busy)
		{
			return;
		}
		Submit(true);
	}

	private void OnRightPressed()
	{
		if (_state == State.Busy)
		{
			return;
		}
		if (_state == State.Secured)
		{
			Close();
			return;
		}
		Submit(false);
	}

	// signUp claims the anonymous account; otherwise the credentials adopt an
	// existing one. Sign out reuses the left button once secured.
	private void Submit(bool signUp)
	{
		RankedApi api = RankedApi.Instance;
		if (_state == State.Secured)
		{
			_state = State.Busy;
			Refresh();
			api.SignOut(delegate
			{
				_error = null;
				_state = State.Anonymous;
				ClearFields();
				Refresh();
			});
			return;
		}

		string username = Read(_usernameLegacy, _usernameTmp);
		string password = Read(_passwordLegacy, _passwordTmp);
		if (username.Length == 0 || password.Length == 0)
		{
			_error = "Enter a username and password";
			Refresh();
			return;
		}

		_error = null;
		_state = State.Busy;
		Refresh();

		Action<string> done = failure =>
		{
			if (failure != null)
			{
				_error = failure;
				_state = State.Anonymous;
				Refresh();
				return;
			}
			_error = null;
			_state = State.Secured;
			ClearFields();
			Refresh();
			PopupUI.ShowToast(signUp ? "Account secured" : "Signed in");
		};

		if (signUp)
		{
			api.ClaimAccount(username, password, done);
			return;
		}
		api.Login(username, password, done);
	}

	private void Update()
	{
		if (Input.GetKeyDown(KeyCode.Escape))
		{
			Dismiss();
		}
	}

	private void OnDestroy()
	{
		if (Instance == this)
		{
			Instance = null;
		}
	}
}
