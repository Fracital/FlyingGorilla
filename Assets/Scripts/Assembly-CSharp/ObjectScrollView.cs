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
		_scrollClampMax = itemList.Count - 1;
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
		_scrollPosition = intervalDistance * (float)index;
		ChangeSelectCharacter(index);
	}

	public void SetPositionX(float posX)
	{
		_scrollPosition = posX;
	}

	private void Start()
	{
		_inversedScreenHeight = 1f / (float)Screen.height;
		_startPosition = transform.position;
	}

	private void Update()
	{
		if (scrollLocked)
		{
			return;
		}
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
			if (scrollSpaceMin <= normalizedMouseY && normalizedMouseY < scrollSpaceMax)
			{
				float speed = (_scrollSpeed - (mouseX - previousMouseX) * _inversedScreenHeight * scrollSpeedCoefficient / Time.deltaTime) * 0.5f;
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
				_scrollSpeed = scrollSpeed + ((scrollSpeed < 0f) ? (-1f) : 1f) * Time.deltaTime * -15f;
			}
			isInputting = false;
		}
		_scrollPosition = Mathf.Clamp(_scrollPosition + _scrollSpeed * Time.deltaTime, (_scrollClampMin - 0.2f) * intervalDistance, intervalDistance * (_scrollClampMax + 0.2f));
		transform.position = _startPosition - _scrollPosition * Vector3.right;
		int newIndex = GetSelectedIndex();
		if (selectedIndex != newIndex)
		{
			ChangeSelectCharacter(newIndex);
		}
		if (rotateSelectedObject)
		{
			// v3.10 rotates the pre-movement index, so the spin lags one frame behind the selection.
			itemList[selectedIndex].transform.Rotate(Time.deltaTime * 90f * Vector3.up);
		}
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
		return (int)Math.Round(_scrollPosition / intervalDistance);
	}

	private bool ExistsInput()
	{
		return playerInput.currentActionMap["Move"].ReadValue<Vector2>().magnitude > 0.2f || Input.GetButton("Fire1");
	}
}
