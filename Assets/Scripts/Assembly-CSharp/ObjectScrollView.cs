using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class ObjectScrollView : MonoBehaviour
{
	public IntUnityEvent onSelectedChanged = new IntUnityEvent();

	public float intervalDistance = 2f;

	public float maxSpeed = 1000f;

	public float scrollSpaceMin;

	public float scrollSpaceMax = 1f;

	public float scrollSpeedCoefficient = 80f;

	public AudioClip kaSound;

	public bool scrollLocked;

	public UnityEngine.InputSystem.PlayerInput playerInput;

	[SerializeField]
	private bool rotateSelectedObject;

	private float _scrollSpeed;

	private float _scrollPosition;

	private float _inversedScreenHeight;

	private Vector3 _startPosition;

	private float _scrollClampMin;

	private float _scrollClampMax;

	private float _previousMousePosX;

	public List<GameObject> itemList = new List<GameObject>();

	private bool isInputting;

	public void Initialize()
	{
		AlignmentAllItems();
		SetCharacterActive();
		_scrollClampMin = 0f;
		_scrollClampMax = Mathf.Max(0, itemList.Count - 1);
	}

	public void AlignmentAllItems()
	{
		for (int i = 0; i < itemList.Count; i++)
		{
			itemList[i].transform.localPosition = intervalDistance * (float)i * Vector3.right;
		}
	}

	public void SetScrollPosition(float pos)
	{
		_scrollPosition = pos;
	}

	public void Select(int index)
	{
		int clamped = (itemList.Count > 0) ? Mathf.Clamp(index, 0, itemList.Count - 1) : 0;
		_scrollPosition = intervalDistance * (float)clamped;
		ChangeSelectCharacter(clamped);
	}

	public void SetPositionX(float posX)
	{
		_scrollPosition = posX;
	}

	private void Awake()
	{
		// Initialize() is driven from another component's Start, which can run before this one's.
		_startPosition = transform.position;
	}

	private void Start()
	{
		_inversedScreenHeight = GetInversedScreenHeight();
	}

	// Screen.height reports 0 on WebGL and mobile while the canvas is unlaid-out or backgrounded.
	private static float GetInversedScreenHeight()
	{
		int height = Screen.height;
		return (height > 0) ? (1f / (float)height) : 0f;
	}

	private void Update()
	{
		if (scrollLocked || itemList.Count == 0)
		{
			return;
		}
		_inversedScreenHeight = GetInversedScreenHeight();
		float deltaTime = Time.deltaTime;
		int selectedIndex = GetSelectedIndex();
		if (ExistsInput())
		{
			if (!isInputting)
			{
				_previousMousePosX = Input.mousePosition.x;
			}
			isInputting = true;
			float normalizedMouseY = Input.mousePosition.y * _inversedScreenHeight;
			float mouseX = Input.mousePosition.x;
			float previousMouseX = _previousMousePosX;
			_previousMousePosX = mouseX;
			if (scrollSpaceMin <= normalizedMouseY && normalizedMouseY < scrollSpaceMax && deltaTime > 0f)
			{
				float speed = (_scrollSpeed - (mouseX - previousMouseX) * _inversedScreenHeight * scrollSpeedCoefficient / deltaTime) * 0.5f;
				_scrollSpeed = Mathf.Clamp(speed, 0f - maxSpeed, maxSpeed);
			}
		}
		else
		{
			float scrollSpeed = _scrollSpeed;
			if (Mathf.Abs(scrollSpeed) <= 0.4f)
			{
				float scrollPosition = _scrollPosition;
				_scrollSpeed = 0f;
				_scrollPosition = scrollPosition + (intervalDistance * (float)GetSelectedIndex() - scrollPosition) * 0.1f;
			}
			else
			{
				_scrollSpeed = scrollSpeed + ((scrollSpeed < 0f) ? (-1f) : 1f) * deltaTime * -15f;
			}
			isInputting = false;
		}
		if (!IsFinite(_scrollSpeed))
		{
			_scrollSpeed = 0f;
		}
		if (!IsFinite(_scrollPosition))
		{
			_scrollPosition = intervalDistance * (float)selectedIndex;
		}
		_scrollPosition = Mathf.Clamp(_scrollPosition + _scrollSpeed * deltaTime, (_scrollClampMin - 0.2f) * intervalDistance, intervalDistance * (_scrollClampMax + 0.2f));
		transform.position = _startPosition - _scrollPosition * Vector3.right;
		int newIndex = GetSelectedIndex();
		if (selectedIndex != newIndex)
		{
			ChangeSelectCharacter(newIndex);
		}
		if (rotateSelectedObject)
		{
			// v3.10 rotates the pre-movement index, so the spin lags one frame behind the selection.
			itemList[selectedIndex].transform.Rotate(deltaTime * 90f * Vector3.up);
		}
	}

	private static bool IsFinite(float value)
	{
		return !float.IsNaN(value) && !float.IsInfinity(value);
	}

	private void ChangeSelectCharacter(int newIndex)
	{
		AudioManager.PlayOneShot(kaSound);
		SetCharacterActive();
		onSelectedChanged.Invoke(newIndex);
	}

	private void SetCharacterActive()
	{
		for (int i = 0; i < itemList.Count; i++)
		{
			itemList[i].SetActive(Math.Abs(GetSelectedIndex() - i) < 3);
		}
	}

	public int GetSelectedIndex()
	{
		if (itemList.Count == 0 || intervalDistance <= 0f || !IsFinite(_scrollPosition))
		{
			return 0;
		}
		return Mathf.Clamp((int)Math.Round(_scrollPosition / intervalDistance), 0, itemList.Count - 1);
	}

	private bool ExistsInput()
	{
		return playerInput.currentActionMap["Move"].ReadValue<Vector2>().magnitude > 0.2f || Input.GetButton("Fire1");
	}
}
