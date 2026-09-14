using MoreMountains.NiceVibrations;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

public class SettingView : UIView, IScrollHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
	private const float MouseWheelSensitivity = 35f;

	public Switch graphicSwitch;

	public Switch vibrationSwitch;

	public Switch tapToMoveSwitch;

	// MOUSE MODE (no v3.10 counterpart): optional inspector hookup. Built at runtime
	// from the tap-to-move row when left unassigned.
	public Switch mouseModeSwitch;

	// FPS SELECTOR (no v3.10 counterpart): optional inspector hookups for the
	// target-framerate field. Both are built at runtime when left unassigned.
	public InputField frameRateInput;

	public TMP_InputField frameRateInputTmp;

	// LEVEL EDITOR (no v3.10 counterpart): optional inspector hookups for the
	// editable cleared-level field. Both are built at runtime when left unassigned.
	public InputField levelInput;

	public TMP_InputField levelInputTmp;

	private bool _frameRateFieldReady;

	private bool _mouseModeReady;

	private bool _levelFieldReady;

	// LEVEL EDITOR GATE: the cleared-level row is a developer affordance, so it is
	// only revealed when the display name is set to this value. Compared
	// case-insensitively and trimmed, since the name field keeps whatever the
	// on-screen keyboard produced.
	private const string LevelEditorUnlockName = "Toucan";

	// The cloned row GameObject, kept so the gate can show/hide it without rebuilding.
	private GameObject _levelRow;

	// The shipped display-name field, cached as the clone template. Captured by
	// EnsureFrameRateField so EnsureLevelField clones the ORIGINAL row rather than
	// the framerate row that was just added to the hierarchy.
	private InputField _nameLegacy;

	private TMP_InputField _nameTmp;

	private ScrollRect _settingsScrollRect;

	private GameObject _settingsScrollCapture;

	private void EnsureSettingsScroll()
	{
		if (_settingsScrollRect == null) _settingsScrollRect = GetComponentInParent<ScrollRect>(true);
		if (_settingsScrollRect == null) _settingsScrollRect = GetComponentInChildren<ScrollRect>(true);
		if (_settingsScrollRect != null) _settingsScrollRect.scrollSensitivity = MouseWheelSensitivity;

		if (_settingsScrollCapture == null)
		{
			Transform existing = transform.Find("SettingsScrollCapture");
			_settingsScrollCapture = existing != null ? existing.gameObject : new GameObject("SettingsScrollCapture", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
		}
		RectTransform captureRect = _settingsScrollCapture.transform as RectTransform;
		if (captureRect != null)
		{
			captureRect.SetParent(transform, false);
			captureRect.anchorMin = Vector2.zero;
			captureRect.anchorMax = Vector2.one;
			captureRect.offsetMin = Vector2.zero;
			captureRect.offsetMax = Vector2.zero;
			captureRect.SetAsFirstSibling();
		}
		Image captureImage = _settingsScrollCapture.GetComponent<Image>();
		captureImage.color = Color.clear;
		captureImage.raycastTarget = true;
	}

	public void OnScroll(PointerEventData eventData)
	{
		EnsureSettingsScroll();
		if (_settingsScrollRect != null) _settingsScrollRect.OnScroll(eventData);
	}

	public void OnBeginDrag(PointerEventData eventData)
	{
		EnsureSettingsScroll();
		if (_settingsScrollRect != null) _settingsScrollRect.OnBeginDrag(eventData);
	}

	public void OnDrag(PointerEventData eventData)
	{
		if (_settingsScrollRect != null) _settingsScrollRect.OnDrag(eventData);
	}

	public void OnEndDrag(PointerEventData eventData)
	{
		if (_settingsScrollRect != null) _settingsScrollRect.OnEndDrag(eventData);
	}

	private void Start()
	{
		tapToMoveSwitch.onValueChanged.AddListener(SetTapToMove);
		graphicSwitch.onValueChanged.AddListener(SetGraphic);
		vibrationSwitch.onValueChanged.AddListener(SetVibration);
		SetVibration(Settings.Vibration);
	}

	private void OnEnable()
	{
		EnsureSettingsScroll();
		tapToMoveSwitch.SetSwitch(Settings.TapToMove);
		EnsureMouseModeSwitch();
		if (mouseModeSwitch != null)
		{
			mouseModeSwitch.SetSwitch(Settings.MouseMode);
		}
		graphicSwitch.SetSwitch(Settings.graphicValue == 1);
		vibrationSwitch.SetSwitch(Settings.Vibration);
		EnsureFrameRateField();
		if (_nameLegacy && _nameLegacy.textComponent) _nameLegacy.textComponent.supportRichText = false;
		if (_nameTmp && _nameTmp.textComponent) _nameTmp.textComponent.richText = false;
		RefreshFrameRateField();
		// Built last so the level row is parked below the Max FPS row.
		RefreshLevelEditorVisibility();
		RestoreSavedName();
		EnsureAccountRows();
		RefreshAccountRows();
	}

	private void SetTapToMove(bool isOn)
	{
		Settings.TapToMove = isOn;
		Settings.FinishSetting();
	}

	// ---- MOUSE MODE: control-scheme row ----------------------------------------

	private void SetMouseMode(bool isOn)
	{
		Settings.MouseMode = isOn;
		Settings.FinishSetting();
	}

	private void EnsureMouseModeSwitch()
	{
		if (_mouseModeReady)
		{
			return;
		}
		_mouseModeReady = true;
		if (mouseModeSwitch == null)
		{
			mouseModeSwitch = BuildMouseModeRow();
		}
		else
		{
			mouseModeSwitch.onValueChanged.AddListener(SetMouseMode);
		}
	}

	private void ToggleMouseMode()
	{
		SetMouseMode(!Settings.MouseMode);
		if (mouseModeSwitch != null)
		{
			mouseModeSwitch.SetSwitch(Settings.MouseMode);
		}
	}

	// Clones the whole tap-to-move ROW so the new switch inherits the row background and
	// layout, then parks it directly beneath the row it came from.
	private Switch BuildMouseModeRow()
	{
		if (tapToMoveSwitch == null)
		{
			Debug.LogError("[SettingView] No tap-to-move switch to clone; mouse mode row not created.");
			return null;
		}
		Transform row = tapToMoveSwitch.transform.parent;
		if (row == null || row.parent == null)
		{
			Debug.LogError("[SettingView] Tap-to-move switch has no row parent; mouse mode row not created.");
			return null;
		}
		GameObject clone = Object.Instantiate(row.gameObject, row.parent);
		clone.name = "MouseModeRow";
		clone.transform.SetSiblingIndex(row.GetSiblingIndex() + 1);
		StripLocalization(clone);
		Switch cloned = clone.GetComponentInChildren<Switch>(true);
		if (cloned == null)
		{
			Debug.LogError("[SettingView] Cloned row has no Switch; mouse mode row not created.");
			return null;
		}
		Button button = cloned.GetComponent<Button>();
		// Switch re-hooks its own click handler in OnEnable, so the clone answered every click
		// twice and flipped straight back. Disabling runs OnDisable, which unhooks it for good;
		// the visual state is driven by calling SetSwitch directly from here on.
		cloned.enabled = false;
		SilenceAllPersistentListeners(cloned);
		cloned.onValueChanged.RemoveAllListeners();
		if (button != null)
		{
			SilenceAllPersistentListeners(button);
			button.onClick.RemoveAllListeners();
			button.onClick.AddListener(ToggleMouseMode);
		}
		SetRowLabel(clone, cloned.transform, "One Handed Mouse");
		return cloned;
	}

	// The shipped captions are driven by Unity Localization, which re-pushes the source
	// string onto the clone and overwrites the new label.
	private static void StripLocalization(GameObject root)
	{
		MonoBehaviour[] behaviours = root.GetComponentsInChildren<MonoBehaviour>(true);
		for (int i = 0; i < behaviours.Length; i++)
		{
			if (behaviours[i] != null && behaviours[i].GetType().Name.Contains("Localize"))
			{
				Object.DestroyImmediate(behaviours[i]);
			}
		}
	}

	public void SetGraphic(bool isOn)
	{
		Settings.graphicValue = (isOn ? 1 : 0);
		Settings.FinishSetting();
	}

	public void SetVibration(bool isOn)
	{
		Settings.Vibration = isOn;
		MMVibrationManager.SetHapticsActive(isOn);
		Settings.FinishSetting();
	}

	// True only when the supplied text is the real name field's own content.
	private bool IsFromNameField(string value)
	{
		if (_nameLegacy != null)
		{
			return _nameLegacy.text == value;
		}
		if (_nameTmp != null)
		{
			return _nameTmp.text == value;
		}
		// No template captured yet: nothing has been cloned, so accept.
		return true;
	}

	public void UpdateUserName(string name)
	{
		// GUARD (defense in depth): the name row is the clone template, so the wired
		// persistent call rides along on every clone. Only the real name field
		// holds the name as its own text; a level/FPS clone passes its number.
		if (!IsFromNameField(name))
		{
			return;
		}
		// A blank submission would clear the saved name and make the ranked API reject the sync with 400.
		if (string.IsNullOrWhiteSpace(name))
		{
			RestoreSavedName();
			return;
		}
		name = name.Trim();
		// BUGFIX: persist locally first so the name survives with no backend.
		Settings.PlayerName = name;
		Settings.FinishSetting();
		// Re-evaluate the gate so the level row appears/disappears on rename
		// without needing the settings panel to be reopened.
		RefreshLevelEditorVisibility();
		PlayfabAuth.DisplayName = name;
		RankedApi.Instance.UpdateName(delegate(string failure)
		{
			if (failure != null) PopupUI.ShowToast("Name saved locally; ranked name sync failed");
		});
	}

	public void SetControlSensitivity()
	{
		// v3.10 bug: reads no slider value, so Settings.controlSensitivity is never updated here.
		Settings.FinishSetting();
	}

	// ---- FPS SELECTOR: target framerate row -------------------------------------

	public void SetFrameRate(string raw)
	{
		int parsed;
		if (!int.TryParse(raw, out parsed))
		{
			RefreshFrameRateField();
			return;
		}
		Settings.SetFrameRate(parsed);
		RefreshFrameRateField();
	}

	private void RefreshFrameRateField()
	{
		string text = Settings.FrameRate.ToString();
		if (frameRateInputTmp != null)
		{
			frameRateInputTmp.SetTextWithoutNotify(text);
		}
		if (frameRateInput != null)
		{
			frameRateInput.SetTextWithoutNotify(text);
		}
	}

	// Clones the whole settings ROW that holds the display-name field, not just the
	// input. The row carries the panel background and is a VerticalLayoutGroup
	// child, so the clone inherits the backing image and gets laid out in flow
	// instead of overlapping the Restore / Support Forum rows below it.
	private void EnsureFrameRateField()
	{
		if (_frameRateFieldReady)
		{
			return;
		}
		_frameRateFieldReady = true;
		if (frameRateInput != null || frameRateInputTmp != null)
		{
			return;
		}
		InputField legacyTemplate = GetComponentInChildren<InputField>(true);
		if (legacyTemplate != null)
		{
			_nameLegacy = legacyTemplate;
			frameRateInput = BuildLegacyFrameRateRow(legacyTemplate);
			return;
		}
		TMP_InputField tmpTemplate = GetComponentInChildren<TMP_InputField>(true);
		if (tmpTemplate != null)
		{
			_nameTmp = tmpTemplate;
			frameRateInputTmp = BuildTmpFrameRateRow(tmpTemplate);
			return;
		}
		Debug.LogError("[SettingView] No InputField to clone; framerate row not created.");
	}

	private static GameObject CloneRow(Component template, string cloneName)
	{
		Transform row = template.transform.parent;
		if (row == null || row.parent == null)
		{
			Debug.LogError("[SettingView] Name field has no row parent; framerate row not created.");
			return null;
		}
		GameObject clone = Object.Instantiate(row.gameObject, row.parent);
		clone.name = cloneName;
		// Park it as the last child of the settings VerticalLayoutGroup so the new row
		// sits below every shipped row (Restore, Support Forum, ...) instead of
		// interrupting them next to the display-name row it was cloned from.
		clone.transform.SetAsLastSibling();
		return clone;
	}

	// A scene-wired UpdateUserName call is a PERSISTENT listener. RemoveAllListeners
	// only clears runtime ones, so without this the framerate field would also rename
	// the player. Persistent entries must be switched off individually.
	private static void SilencePersistentListeners(UnityEventBase target)
	{
		int count = target.GetPersistentEventCount();
		for (int i = 0; i < count; i++)
		{
			target.SetPersistentListenerState(i, UnityEventCallState.Off);
		}
	}

	// The scene wires UpdateUserName through the legacy m_OnSubmit field, which is a
	// SEPARATE serialized event from m_OnDidEndEdit / m_OnValueChanged and is not
	// reachable via the onEndEdit / onValueChanged properties. Silencing only those two
	// left the wired call alive on every clone, so typing a level renamed the player.
	// Walk every UnityEventBase on the component instead, so no serialized event is
	// missed regardless of which field the project wired.
	private static void SilenceAllPersistentListeners(Component target)
	{
		if (target == null)
		{
			return;
		}
		System.Type type = target.GetType();
		while (type != null)
		{
			System.Reflection.FieldInfo[] fields = type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly);
			for (int i = 0; i < fields.Length; i++)
			{
				if (!typeof(UnityEventBase).IsAssignableFrom(fields[i].FieldType))
				{
					continue;
				}
				UnityEventBase evt = fields[i].GetValue(target) as UnityEventBase;
				if (evt != null)
				{
					SilencePersistentListeners(evt);
				}
			}
			type = type.BaseType;
		}
	}

	private InputField BuildLegacyFrameRateRow(InputField template)
	{
		GameObject clone = CloneRow(template, "FrameRateRow");
		if (clone == null)
		{
			return null;
		}
		InputField field = clone.GetComponentInChildren<InputField>(true);
		if (field == null)
		{
			return null;
		}
		SilenceAllPersistentListeners(field);
		field.onEndEdit.RemoveAllListeners();
		field.onValueChanged.RemoveAllListeners();
		field.characterLimit = 3;
		field.contentType = InputField.ContentType.IntegerNumber;
		field.onEndEdit.AddListener(SetFrameRate);
		Text placeholder = field.placeholder as Text;
		if (placeholder != null)
		{
			placeholder.text = "FPS";
		}
		SetRowLabel(clone, field.transform, "Max FPS");
		return field;
	}

	private TMP_InputField BuildTmpFrameRateRow(TMP_InputField template)
	{
		GameObject clone = CloneRow(template, "FrameRateRow");
		if (clone == null)
		{
			return null;
		}
		TMP_InputField field = clone.GetComponentInChildren<TMP_InputField>(true);
		if (field == null)
		{
			return null;
		}
		SilenceAllPersistentListeners(field);
		field.onEndEdit.RemoveAllListeners();
		field.onValueChanged.RemoveAllListeners();
		field.characterLimit = 3;
		field.contentType = TMP_InputField.ContentType.IntegerNumber;
		field.onEndEdit.AddListener(SetFrameRate);
		TextMeshProUGUI placeholder = field.placeholder as TextMeshProUGUI;
		if (placeholder != null)
		{
			placeholder.text = "FPS";
		}
		SetRowLabel(clone, field.transform, "Max FPS");
		return field;
	}

	// Retargets the row's caption. Text nodes inside the input itself (its own
	// text + placeholder) are skipped so only the standalone label is renamed.
	private static void SetRowLabel(GameObject row, Transform inputRoot, string label)
	{
		Text[] labels = row.GetComponentsInChildren<Text>(true);
		for (int i = 0; i < labels.Length; i++)
		{
			if (inputRoot != null && labels[i].transform.IsChildOf(inputRoot))
			{
				continue;
			}
			labels[i].text = label;
			return;
		}
		TextMeshProUGUI[] tmpLabels = row.GetComponentsInChildren<TextMeshProUGUI>(true);
		for (int i = 0; i < tmpLabels.Length; i++)
		{
			if (inputRoot != null && tmpLabels[i].transform.IsChildOf(inputRoot))
			{
				continue;
			}
			tmpLabels[i].text = label;
			return;
		}
	}

	// ---- LEVEL EDITOR: editable cleared-level row -------------------------------

	// True only while the saved display name matches the unlock word.
	private static bool IsLevelEditorUnlocked()
	{
		string current = Settings.PlayerName;
		if (string.IsNullOrEmpty(current))
		{
			return false;
		}
		return string.Equals(current.Trim(), LevelEditorUnlockName, System.StringComparison.OrdinalIgnoreCase);
	}

	// Builds the row on first unlock, then just toggles it. Locking hides the row
	// rather than destroying it, so re-entering the name restores it instantly.
	private void RefreshLevelEditorVisibility()
	{
		bool unlocked = IsLevelEditorUnlocked();
		if (!unlocked)
		{
			if (_levelRow != null)
			{
				_levelRow.SetActive(false);
			}
			return;
		}
		EnsureLevelField();
		if (_levelRow != null)
		{
			_levelRow.SetActive(true);
		}
		RefreshLevelField();
	}

	public void SetClearedLevel(string raw)
	{
		int parsed;
		if (!int.TryParse(raw, out parsed))
		{
			RefreshLevelField();
			return;
		}
		GamePlayManager.SetClearedLevel(parsed);
		RefreshLevelField();
	}

	private void RefreshLevelField()
	{
		string text = GamePlayManager.GetClearedLevel().ToString();
		if (levelInputTmp != null)
		{
			levelInputTmp.SetTextWithoutNotify(text);
		}
		if (levelInput != null)
		{
			levelInput.SetTextWithoutNotify(text);
		}
	}

	// Clones the cached display-name row. Falls back to a fresh search only when
	// EnsureFrameRateField never ran a discovery pass (both framerate fields were
	// wired in the inspector), so this never clones the framerate row by mistake.
	private void EnsureLevelField()
	{
		if (_levelFieldReady)
		{
			return;
		}
		_levelFieldReady = true;
		if (levelInput != null || levelInputTmp != null)
		{
			return;
		}
		InputField legacyTemplate = ((_nameLegacy != null) ? _nameLegacy : GetComponentInChildren<InputField>(true));
		if (legacyTemplate != null)
		{
			_nameLegacy = legacyTemplate;
			levelInput = BuildLegacyRow(legacyTemplate);
			return;
		}
		TMP_InputField tmpTemplate = ((_nameTmp != null) ? _nameTmp : GetComponentInChildren<TMP_InputField>(true));
		if (tmpTemplate != null)
		{
			_nameTmp = tmpTemplate;
			levelInputTmp = BuildTmpRow(tmpTemplate);
			return;
		}
		Debug.LogError("[SettingView] No InputField to clone; level row not created.");
	}

	private InputField BuildLegacyRow(InputField template)
	{
		GameObject clone = CloneRow(template, "LevelRow");
		if (clone == null)
		{
			return null;
		}
		_levelRow = clone;
		InputField field = clone.GetComponentInChildren<InputField>(true);
		if (field == null)
		{
			return null;
		}
		SilenceAllPersistentListeners(field);
		field.onEndEdit.RemoveAllListeners();
		field.onValueChanged.RemoveAllListeners();
		field.characterLimit = 6;
		field.contentType = InputField.ContentType.IntegerNumber;
		field.onEndEdit.AddListener(SetClearedLevel);
		Text placeholder = field.placeholder as Text;
		if (placeholder != null)
		{
			placeholder.text = "Level";
		}
		SetRowLabel(clone, field.transform, "Level");
		return field;
	}

	private TMP_InputField BuildTmpRow(TMP_InputField template)
	{
		GameObject clone = CloneRow(template, "LevelRow");
		if (clone == null)
		{
			return null;
		}
		_levelRow = clone;
		TMP_InputField field = clone.GetComponentInChildren<TMP_InputField>(true);
		if (field == null)
		{
			return null;
		}
		SilenceAllPersistentListeners(field);
		field.onEndEdit.RemoveAllListeners();
		field.onValueChanged.RemoveAllListeners();
		field.characterLimit = 6;
		field.contentType = TMP_InputField.ContentType.IntegerNumber;
		field.onEndEdit.AddListener(SetClearedLevel);
		TextMeshProUGUI placeholder = field.placeholder as TextMeshProUGUI;
		if (placeholder != null)
		{
			placeholder.text = "Level";
		}
		SetRowLabel(clone, field.transform, "Level");
		return field;
	}

	// BUGFIX: repopulate the display name from local storage so it shows the
	// saved value even when PlayFab never returned one.
	private void RestoreSavedName()
	{
		if (string.IsNullOrEmpty(Settings.PlayerName))
		{
			return;
		}
		if (_nameLegacy != null)
		{
			_nameLegacy.SetTextWithoutNotify(Settings.PlayerName);
			return;
		}
		if (_nameTmp != null)
		{
			_nameTmp.SetTextWithoutNotify(Settings.PlayerName);
		}
	}

	// ---- ACCOUNT: sign-in and password rows -------------------------------------

	private bool _accountRowsReady;

	private GameObject _accountRow;

	private Text _accountValueLegacy;

	private TMP_Text _accountValueTmp;

	private void EnsureAccountRows()
	{
		Component nameField = (Component)_nameLegacy ?? _nameTmp;
		if (_accountRowsReady)
		{
			if (nameField != null && nameField.transform.parent != null)
			{
				nameField.transform.parent.gameObject.SetActive(false);
			}
			return;
		}
		_accountRowsReady = true;
		_accountRow = BuildActionRow("AccountRow", "Account", OnAccountRowPressed);
		if (_accountRow != null) _accountRow.SetActive(true);
		AccountModalView.Build((Component)_nameLegacy ?? _nameTmp);
		if (nameField != null && nameField.transform.parent != null)
		{
			nameField.transform.parent.gameObject.SetActive(false);
		}
		RankedApi.AccountChanged += RefreshAccountRows;
	}

	private void OnDisable()
	{
		RankedApi.AccountChanged -= RefreshAccountRows;
	}

	// Clones the row styling, then removes the editable field entirely. The value
	// is plain text and the full row is the Account button.
	private GameObject BuildActionRow(string rowName, string label, UnityEngine.Events.UnityAction onPressed)
	{
		Component template = (Component)_nameLegacy ?? _nameTmp;
		if (template == null)
		{
			return null;
		}
		GameObject clone = CloneRow(template, rowName);
		if (clone == null)
		{
			return null;
		}
		StripLocalization(clone);

		InputField legacy = clone.GetComponentInChildren<InputField>(true);
		TMP_InputField tmp = clone.GetComponentInChildren<TMP_InputField>(true);
		Transform inputRoot = legacy != null ? legacy.transform : (tmp != null ? tmp.transform : null);
		if (legacy != null)
		{
			SilenceAllPersistentListeners(legacy);
			legacy.onEndEdit.RemoveAllListeners();
			legacy.onValueChanged.RemoveAllListeners();
			if (legacy.placeholder != null) legacy.placeholder.gameObject.SetActive(false);
			_accountValueLegacy = legacy.textComponent;
			if (_accountValueLegacy != null) _accountValueLegacy.raycastTarget = false;
			Graphic face = legacy.targetGraphic ?? legacy.GetComponent<Graphic>();
			if (face != null) face.color = Color.white;
			Object.DestroyImmediate(legacy);
		}
		if (tmp != null)
		{
			SilenceAllPersistentListeners(tmp);
			tmp.onEndEdit.RemoveAllListeners();
			tmp.onValueChanged.RemoveAllListeners();
			if (tmp.placeholder != null) tmp.placeholder.gameObject.SetActive(false);
			_accountValueTmp = tmp.textComponent;
			if (_accountValueTmp != null) _accountValueTmp.raycastTarget = false;
			Graphic face = tmp.targetGraphic ?? tmp.GetComponent<Graphic>();
			if (face != null) face.color = Color.white;
			Object.DestroyImmediate(tmp);
		}

		Button button = clone.GetComponent<Button>() ?? clone.AddComponent<Button>();
		SilenceAllPersistentListeners(button);
		button.onClick.RemoveAllListeners();
		button.onClick.AddListener(onPressed);
		Graphic rowFace = inputRoot != null ? inputRoot.GetComponent<Graphic>() : clone.GetComponent<Graphic>();
		if (rowFace != null)
		{
			rowFace.color = Color.white;
			rowFace.raycastTarget = true;
			button.targetGraphic = rowFace;
		}
		SetRowLabel(clone, inputRoot, label);
		return clone;
	}

	private static void SetRowValue(GameObject row, string value)
	{
		if (row == null)
		{
			return;
		}
		InputField legacy = row.GetComponentInChildren<InputField>(true);
		if (legacy != null)
		{
			legacy.SetTextWithoutNotify(value);
			return;
		}
		TMP_InputField tmp = row.GetComponentInChildren<TMP_InputField>(true);
		if (tmp != null)
		{
			tmp.SetTextWithoutNotify(value);
		}
	}

	private void SetAccountValue(string value)
	{
		if (_accountValueLegacy != null) _accountValueLegacy.text = value;
		if (_accountValueTmp != null) _accountValueTmp.text = value;
	}

	private void RefreshAccountRows()
	{
		if (_accountRow == null)
		{
			return;
		}
		RankedApi api = RankedApi.Instance;
		RankedApi.AccountHubSnapshot account = api.GetAccountHubSnapshot();
		bool secured = account.is_secured;
		SetAccountValue(account.display_name);
		SetRowLabel(_accountRow, null, secured ? "Account" : "Secure account");
	}

	private void OnAccountRowPressed()
	{
		AccountModalView modal = AccountModalView.Build((Component)_nameLegacy ?? _nameTmp);
		if (modal == null)
		{
			PopupUI.ShowToast("Account unavailable");
			return;
		}
		modal.Open();
	}
}
