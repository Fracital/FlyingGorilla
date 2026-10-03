using System;
using System.Collections.Generic;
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

	private enum Panel
	{
		Overview,
		Rename,
		Username,
		Password,
		Sessions,
		Delete
	}

	public static AccountModalView Instance { get; private set; }

	// Design size of the card; scaled down when the canvas is narrower than this.
	private static readonly Vector2 CardSize = new Vector2(440f, 430f);
	private const float CardMargin = 16f;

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
	private GameObject _managementPanel;
	private readonly List<Button> _managementButtons = new List<Button>();
	private GameObject _sessionsPanel;
	private Transform _sessionsContent;
	private Button _sessionsSignOutAllButton;
	private readonly List<Button> _sessionButtons = new List<Button>();
	private readonly List<GameObject> _sessionRows = new List<GameObject>();
	private RankedApi.AccountSession[] _sessions;
	private RectTransform _card;
	private Vector2 _lastCanvasSize;
	private State _state;
	private Panel _panel;
	private string _error;
	private string _sessionsSummary;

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
		// The source popup is inactive. Force the cloned UIView through Awake now;
		// otherwise its deferred hideOnAwake runs during the first Show and consumes
		// the user's first click.
		view.hideOnAwake = false;
		clone.SetActive(true);
		clone.SetActive(false);

		AccountModalView modal = clone.AddComponent<AccountModalView>();
		modal._view = view;
		modal.BuildFields(fieldTemplate);
		modal.BindButtons();
		modal.BuildManagementPanel();
		modal.BuildSessionsPanel();
		modal.BindBackdrop();
		Instance = modal;
		view.HideImmediately();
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
		_card = container;
		container.sizeDelta = CardSize;
		FitCardToCanvas();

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
				rect.sizeDelta = new Vector2(-40f, 64f);
			rect.anchoredPosition = new Vector2(0f, -84f);
		}
	}

	// The canvas scales by height against an 800x600 reference, so a portrait
	// phone leaves far less width than the card's design size.
	private void FitCardToCanvas()
	{
		if (_card == null)
		{
			return;
		}
		Canvas canvas = _card.GetComponentInParent<Canvas>();
		RectTransform canvasRect = canvas != null ? canvas.rootCanvas.transform as RectTransform : null;
		if (canvasRect == null)
		{
			return;
		}
		Vector2 available = canvasRect.rect.size - new Vector2(CardMargin * 2f, CardMargin * 2f);
		if (available.x <= 0f || available.y <= 0f)
		{
			return;
		}
		_lastCanvasSize = canvasRect.rect.size;
		_card.sizeDelta = CardSize;
		float scale = Mathf.Min(1f, available.x / CardSize.x, available.y / CardSize.y);
		_card.localScale = new Vector3(scale, scale, 1f);
		_card.anchoredPosition = Vector2.zero;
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

	private void BuildManagementPanel()
	{
		if (_signUpButton == null || _signUpButton.transform.parent == null)
		{
			return;
		}
		RectTransform container = _signUpButton.transform.parent.parent as RectTransform;
		if (container == null)
		{
			return;
		}
		GameObject panel = new GameObject("AccountManagement", typeof(RectTransform), typeof(GridLayoutGroup));
		panel.transform.SetParent(container, false);
		RectTransform rect = panel.GetComponent<RectTransform>();
		rect.anchorMin = new Vector2(0f, 0f);
		rect.anchorMax = new Vector2(1f, 0f);
		rect.pivot = new Vector2(0.5f, 0f);
		rect.sizeDelta = new Vector2(-40f, 174f);
		rect.anchoredPosition = new Vector2(0f, 76f);
		GridLayoutGroup grid = panel.GetComponent<GridLayoutGroup>();
		grid.cellSize = new Vector2(195f, 48f);
		grid.spacing = new Vector2(10f, 10f);
		grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
		grid.constraintCount = 2;
		grid.childAlignment = TextAnchor.MiddleCenter;
		_managementPanel = panel;

		AddManagementButton("Edit display name", OpenRename);
		AddManagementButton("Edit username", OpenUsername);
		AddManagementButton("Password", OpenPassword);
		AddManagementButton("Sessions", LoadSessions);
		AddManagementButton("Sign out", SignOut);
		AddManagementButton("Delete account", OpenDelete);
	}

	private void AddManagementButton(string label, UnityEngine.Events.UnityAction action)
	{
		Button button = Instantiate(_signUpButton, _managementPanel.transform);
		button.gameObject.name = label.Replace(" ", string.Empty) + "Button";
		SilenceEvents(button);
		button.onClick.RemoveAllListeners();
		button.onClick.AddListener(action);
		SetButtonLabel(button, label);
		_managementButtons.Add(button);
	}

	private void BuildSessionsPanel()
	{
		if (_managementPanel == null) return;
		RectTransform managementRect = _managementPanel.transform as RectTransform;
		GameObject panel = new GameObject("AccountSessions", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect));
		panel.transform.SetParent(_managementPanel.transform.parent, false);
		RectTransform rect = panel.GetComponent<RectTransform>();
		rect.anchorMin = managementRect.anchorMin;
		rect.anchorMax = managementRect.anchorMax;
		rect.pivot = managementRect.pivot;
		rect.sizeDelta = managementRect.sizeDelta;
		rect.anchoredPosition = managementRect.anchoredPosition;
		panel.GetComponent<Image>().color = Color.white;
		panel.GetComponent<Mask>().showMaskGraphic = true;

		GameObject content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
		content.transform.SetParent(panel.transform, false);
		RectTransform contentRect = content.GetComponent<RectTransform>();
		contentRect.anchorMin = new Vector2(0f, 1f);
		contentRect.anchorMax = new Vector2(1f, 1f);
		contentRect.pivot = new Vector2(0.5f, 1f);
		contentRect.anchoredPosition = Vector2.zero;
		contentRect.sizeDelta = new Vector2(-12f, 0f);
		VerticalLayoutGroup layout = content.GetComponent<VerticalLayoutGroup>();
		layout.spacing = 6f;
		layout.padding = new RectOffset(6, 6, 6, 6);
		layout.childControlWidth = true;
		layout.childForceExpandWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandHeight = false;
		content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		ScrollRect scroll = panel.GetComponent<ScrollRect>();
		scroll.viewport = rect;
		scroll.content = contentRect;
		scroll.horizontal = false;
		scroll.vertical = true;
		scroll.scrollSensitivity = 35f;
		scroll.movementType = ScrollRect.MovementType.Clamped;
		_sessionsPanel = panel;
		_sessionsContent = content.transform;
		_sessionsSignOutAllButton = Instantiate(_signUpButton, _sessionsContent);
		_sessionsSignOutAllButton.gameObject.name = "SessionsSignOutAllButton";
		SilenceEvents(_sessionsSignOutAllButton);
		_sessionsSignOutAllButton.onClick.RemoveAllListeners();
		_sessionsSignOutAllButton.onClick.AddListener(SignOutAll);
		SetButtonLabel(_sessionsSignOutAllButton, "Sign out all devices");
		LayoutElement signOutAllSize = _sessionsSignOutAllButton.GetComponent<LayoutElement>()
			?? _sessionsSignOutAllButton.gameObject.AddComponent<LayoutElement>();
		signOutAllSize.preferredHeight = 48f;
		panel.SetActive(false);
	}

	private void RebuildSessionRows()
	{
		for (int i = 0; i < _sessionRows.Count; i++)
		{
			if (_sessionRows[i] != null)
			{
				_sessionRows[i].SetActive(false);
				Destroy(_sessionRows[i]);
			}
		}
		_sessionRows.Clear();
		_sessionButtons.Clear();
		if (_sessionsContent == null || _sessions == null) return;
		for (int i = 0; i < _sessions.Length; i++)
		{
			RankedApi.AccountSession session = _sessions[i];
			GameObject row = new GameObject("SessionRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
			row.transform.SetParent(_sessionsContent, false);
			HorizontalLayoutGroup rowLayout = row.GetComponent<HorizontalLayoutGroup>();
			rowLayout.spacing = 8f;
			rowLayout.childAlignment = TextAnchor.MiddleLeft;
			rowLayout.childControlWidth = true;
			rowLayout.childForceExpandWidth = false;
			rowLayout.childControlHeight = true;
			rowLayout.childForceExpandHeight = true;
			row.GetComponent<LayoutElement>().preferredHeight = 48f;

			Text sourceLabel = _signUpButton.GetComponentInChildren<Text>(true);
			Text details = sourceLabel != null ? Instantiate(sourceLabel, row.transform) : null;
			if (details != null)
			{
				details.gameObject.name = "SessionDetails";
				details.alignment = TextAnchor.MiddleLeft;
				details.raycastTarget = false;
				LayoutElement detailsSize = details.GetComponent<LayoutElement>() ?? details.gameObject.AddComponent<LayoutElement>();
				detailsSize.flexibleWidth = 1f;
				string lastSeen = string.IsNullOrEmpty(session.last_seen_at) ? session.issued_at : session.last_seen_at;
				details.text = DeviceType(session.user_agent) + "\nLast seen " + FormatLastSeen(lastSeen);
			}

			Button button = Instantiate(_signUpButton, row.transform);
			button.gameObject.name = "SessionLogoutButton";
			SilenceEvents(button);
			button.onClick.RemoveAllListeners();
			button.onClick.AddListener(() => SignOutSession(session));
			LayoutElement size = button.GetComponent<LayoutElement>() ?? button.gameObject.AddComponent<LayoutElement>();
			size.preferredHeight = 48f;
			size.preferredWidth = 92f;
			SetButtonLabel(button, "Log out");
			_sessionRows.Add(row);
			_sessionButtons.Add(button);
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
		_panel = Panel.Overview;
		_sessionsSummary = null;
		_sessions = null;
		// Password managers cannot see the canvas, so WebGL collects credentials
		// in the DOM overlay instead of the in-canvas fields.
		if (FgAccountForm.Supported
			&& FgAccountForm.Open(_state == State.Anonymous ? FgAccountForm.Mode.Create : FgAccountForm.Mode.SignIn,
				api.Username, OnOverlaySubmitted, OnOverlayCancelled))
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
			_error = null;
			_state = State.Secured;
			FgAccountForm.Refresh();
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

	private static void ConfigureField(InputField legacy, TMP_InputField tmp, string placeholder, bool secret, string value)
	{
		if (legacy != null)
		{
			legacy.contentType = secret ? InputField.ContentType.Password : InputField.ContentType.Standard;
			legacy.characterLimit = secret ? 128 : 32;
			legacy.SetTextWithoutNotify(value ?? string.Empty);
			Text hint = legacy.placeholder as Text;
			if (hint != null) hint.text = placeholder;
		}
		if (tmp != null)
		{
			tmp.contentType = secret ? TMP_InputField.ContentType.Password : TMP_InputField.ContentType.Standard;
			tmp.characterLimit = secret ? 128 : 32;
			tmp.SetTextWithoutNotify(value ?? string.Empty);
			TextMeshProUGUI hint = tmp.placeholder as TextMeshProUGUI;
			if (hint != null) hint.text = placeholder;
		}
	}

	private string Read(InputField legacy, TMP_InputField tmp)
	{
		if (tmp != null) return (tmp.text ?? string.Empty).Trim();
		if (legacy != null) return (legacy.text ?? string.Empty).Trim();
		return string.Empty;
	}

	private static string AccountSummary(RankedApi.AccountHubSnapshot account)
	{
		string identity = account.is_secured ? "@" + account.username : "Guest account";
		return account.display_name + "\n" + identity;
	}

	private void Refresh()
	{
		RankedApi api = RankedApi.Instance;
		RankedApi.AccountHubSnapshot account = api.GetAccountHubSnapshot();
		bool secured = _state == State.Secured;
		bool busy = _state == State.Busy;

		string footer = _error;
		if (string.IsNullOrEmpty(footer))
		{
			if (busy) footer = "Working...";
			else if (_panel == Panel.Sessions && (_sessions == null || _sessions.Length == 0)) footer = _sessionsSummary ?? "No active sessions";
			else if (_panel == Panel.Sessions) footer = string.Empty;
			else if (_panel == Panel.Delete) footer = "Delete this account and all server progress? This cannot be undone.";
			else footer = AccountSummary(account);
		}
		string title = secured ? "Account" : "Save your progress";
		if (_panel == Panel.Rename) title = "Edit display name";
		else if (_panel == Panel.Username) title = "Edit username";
		else if (_panel == Panel.Password) title = "Change password";
		else if (_panel == Panel.Sessions) title = "Sessions";
		else if (_panel == Panel.Delete) title = "Delete account";
		_view.SetPopup(title, footer);

		bool showUsername = !secured || _panel == Panel.Rename || _panel == Panel.Username || _panel == Panel.Password;
		bool showPassword = !secured || _panel == Panel.Password;
		if (_usernameRow != null) _usernameRow.SetActive(showUsername);
		if (_passwordRow != null) _passwordRow.SetActive(showPassword);
		if (_managementPanel != null) _managementPanel.SetActive(secured && _panel == Panel.Overview);
		if (_sessionsPanel != null) _sessionsPanel.SetActive(secured && _panel == Panel.Sessions && !busy);
		if (_usernameLegacy != null) _usernameLegacy.interactable = !busy;
		if (_usernameTmp != null) _usernameTmp.interactable = !busy;
		if (_passwordLegacy != null) _passwordLegacy.interactable = !busy;
		if (_passwordTmp != null) _passwordTmp.interactable = !busy;

		if (!secured)
		{
			ConfigureField(_usernameLegacy, _usernameTmp, "Username", false, Read(_usernameLegacy, _usernameTmp));
			ConfigureField(_passwordLegacy, _passwordTmp, "Password", true, Read(_passwordLegacy, _passwordTmp));
			SetButtonLabel(_signUpButton, "Sign up");
			SetButtonLabel(_logInButton, "Log in");
		}
		else if (_panel == Panel.Overview)
		{
			SetButtonLabel(_signUpButton, "Close");
			SetButtonLabel(_logInButton, "Close");
		}
		else if (_panel == Panel.Rename)
		{
			SetButtonLabel(_signUpButton, "Save name");
			SetButtonLabel(_logInButton, "Back");
		}
		else if (_panel == Panel.Username)
		{
			SetButtonLabel(_signUpButton, "Save username");
			SetButtonLabel(_logInButton, "Back");
		}
		else if (_panel == Panel.Password)
		{
			SetButtonLabel(_signUpButton, "Change password");
			SetButtonLabel(_logInButton, "Back");
		}
		else if (_panel == Panel.Sessions)
		{
			SetButtonLabel(_signUpButton, "Refresh");
			SetButtonLabel(_logInButton, "Back");
		}
		else
		{
			SetButtonLabel(_signUpButton, "Delete permanently");
			SetButtonLabel(_logInButton, "Keep account");
		}
		if (_signUpButton != null) _signUpButton.interactable = !busy;
		if (_logInButton != null) _logInButton.interactable = !busy;
		if (_signUpButton != null) _signUpButton.gameObject.SetActive(!secured || _panel != Panel.Overview);
		for (int i = 0; i < _managementButtons.Count; i++) _managementButtons[i].interactable = !busy;
		for (int i = 0; i < _sessionButtons.Count; i++) _sessionButtons[i].interactable = !busy;
		if (_sessionsSignOutAllButton != null) _sessionsSignOutAllButton.interactable = !busy;
		if (_backdrop != null) _backdrop.interactable = !busy;
	}

	private void OnLeftPressed()
	{
		if (_state == State.Busy)
		{
			return;
		}
		if (_state == State.Anonymous) Submit(true);
		else if (_panel == Panel.Overview) Close();
		else if (_panel == Panel.Rename) SaveRename();
		else if (_panel == Panel.Username) SaveUsername();
		else if (_panel == Panel.Password) SavePassword();
		else if (_panel == Panel.Sessions) LoadSessions();
		else DeletePermanently();
	}

	private void OnRightPressed()
	{
		if (_state == State.Busy)
		{
			return;
		}
		if (_state == State.Secured)
		{
			if (_panel == Panel.Overview) Close();
			else OpenOverview();
			return;
		}
		Submit(false);
	}

	// signUp claims the anonymous account; otherwise the credentials adopt an existing one.
	private void Submit(bool signUp)
	{
		RankedApi api = RankedApi.Instance;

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
		};

		if (signUp)
		{
			api.ClaimAccount(username, password, done);
			return;
		}
		api.Login(username, password, done);
	}

	private void OpenOverview()
	{
		_panel = Panel.Overview;
		_error = null;
		ClearFields();
		Refresh();
	}

	private void OpenRename()
	{
		_panel = Panel.Rename;
		_error = null;
		ConfigureField(_usernameLegacy, _usernameTmp, "Display name", false, RankedApi.Instance.GetAccountHubSnapshot().display_name);
		Refresh();
	}

	private void OpenUsername()
	{
		_panel = Panel.Username;
		_error = null;
		ConfigureField(_usernameLegacy, _usernameTmp, "Username", false, RankedApi.Instance.GetAccountHubSnapshot().username);
		Refresh();
	}

	private void OpenPassword()
	{
		_panel = Panel.Password;
		_error = null;
		ConfigureField(_usernameLegacy, _usernameTmp, "Current password", true, string.Empty);
		ConfigureField(_passwordLegacy, _passwordTmp, "New password", true, string.Empty);
		Refresh();
	}

	private void OpenDelete()
	{
		_panel = Panel.Delete;
		_error = null;
		Refresh();
	}

	private void RunSecuredAction(Action<Action<string>> action, bool returnsToOverview)
	{
		_state = State.Busy;
		_error = null;
		Refresh();
		action(failure =>
		{
			_state = RankedApi.Instance.IsSecured ? State.Secured : State.Anonymous;
			if (failure != null)
			{
				_error = failure;
				Refresh();
				return;
			}
			if (returnsToOverview) _panel = Panel.Overview;
			ClearFields();
			Refresh();
		});
	}

	private void SaveRename()
	{
		string displayName = Read(_usernameLegacy, _usernameTmp);
		RunSecuredAction(done => RankedApi.Instance.RenameAccount(displayName, done), true);
	}

	private void SaveUsername()
	{
		string username = Read(_usernameLegacy, _usernameTmp);
		RunSecuredAction(done => RankedApi.Instance.RenameUsername(username, done), true);
	}

	private void SavePassword()
	{
		string currentPassword = Read(_usernameLegacy, _usernameTmp);
		string newPassword = Read(_passwordLegacy, _passwordTmp);
		if (currentPassword.Length == 0 || newPassword.Length == 0)
		{
			_error = "Enter your current and new password";
			Refresh();
			return;
		}
		RunSecuredAction(done => RankedApi.Instance.ChangePassword(currentPassword, newPassword, done), true);
	}

	private void LoadSessions()
	{
		_panel = Panel.Sessions;
		_state = State.Busy;
		_error = null;
		Refresh();
		RankedApi.Instance.ListAccountSessions((sessions, failure) =>
		{
			_state = State.Secured;
			if (failure != null)
			{
				_error = failure;
				Refresh();
				return;
			}
			_sessionsSummary = FormatSessions(sessions);
			_sessions = sessions;
			RebuildSessionRows();
			Refresh();
		});
	}

	private static string FormatSessions(RankedApi.AccountSession[] sessions)
	{
		if (sessions == null || sessions.Length == 0) return "No active sessions";
		return string.Empty;
	}

	private static string DeviceType(string userAgent)
	{
		string ua = (userAgent ?? string.Empty).ToLowerInvariant();
		if (ua.Contains("iphone")) return "iPhone";
		if (ua.Contains("ipad")) return "iPad";
		if (ua.Contains("android")) return "Android";
		if (ua.Contains("windows")) return "Windows PC";
		if (ua.Contains("macintosh") || ua.Contains("mac os")) return "Mac";
		if (ua.Contains("linux")) return "Linux PC";
		if (ua.Contains("unityplayer")) return "Game client";
		return "Browser";
	}

	private static string FormatLastSeen(string value)
	{
		if (DateTime.TryParse(value, out DateTime seen)) return seen.ToLocalTime().ToString("MMM d, yyyy h:mm tt");
		return "Unknown";
	}

	private void SignOutSession(RankedApi.AccountSession session)
	{
		_state = State.Busy;
		_error = null;
		Refresh();
		RankedApi.Instance.SignOutSession(session.id, session.current, failure =>
		{
			if (failure != null)
			{
				_state = State.Secured;
				_error = failure;
				Refresh();
				return;
			}
			if (session.current)
			{
				_state = State.Anonymous;
				_panel = Panel.Overview;
				_sessions = null;
				Refresh();
				return;
			}
			LoadSessions();
		});
	}

	private void SignOut()
	{
		RunSecuredAction(done => RankedApi.Instance.SignOut(done), true);
	}

	private void SignOutAll()
	{
		RunSecuredAction(done => RankedApi.Instance.SignOutAll(done), true);
	}

	private void DeletePermanently()
	{
		RunSecuredAction(done => RankedApi.Instance.DeleteAccount(done), true);
	}

	private void Update()
	{
		if (_card != null)
		{
			Canvas canvas = _card.GetComponentInParent<Canvas>();
			RectTransform canvasRect = canvas != null ? canvas.rootCanvas.transform as RectTransform : null;
			if (canvasRect != null && canvasRect.rect.size != _lastCanvasSize)
			{
				FitCardToCanvas();
			}
		}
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
