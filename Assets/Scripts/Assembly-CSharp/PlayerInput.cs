using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-100)]
public class PlayerInput : MonoBehaviour
{
	public static float InputX;

	public UnityEngine.InputSystem.PlayerInput playerInput;

	private float tapStartPosition;

	private void Update()
	{
		if (Settings.MouseMode)
		{
			float mouseX = MouseMove();
			if (mouseX != 0f)
			{
				InputX = mouseX;
				return;
			}
			InputX = ReadKeyboardOrGamepad();
			return;
		}
		if (Settings.TapToMove)
		{
			InputX = TapToMove();
		}
		else
		{
			InputX = SwipeMove();
		}
		if (!Input.GetButton("Fire1"))
		{
			InputX = ReadKeyboardOrGamepad();
		}
	}

	private float ReadKeyboardOrGamepad()
	{
		if (playerInput != null && playerInput.currentActionMap != null)
		{
			InputAction moveAction = playerInput.currentActionMap["Move"];
			if (moveAction != null)
			{
				return moveAction.ReadValue<Vector2>().x;
			}
		}
		return 0f;
	}

	// MOUSE MODE (no v3.10 counterpart): InputX is an absolute lane position, so holding a
	// button pins the gorilla to that side and releasing returns it to centre.
	private float MouseMove()
	{
		bool left = Input.GetMouseButton(0);
		bool right = Input.GetMouseButton(1);
		if (left == right)
		{
			return 0f;
		}
		return left ? -1f : 1f;
	}

	private float TapToMove()
	{
		if (Input.GetButton("Fire1"))
		{
			return (Input.mousePosition.x < (float)Screen.width * 0.5f) ? -1f : 1f;
		}
		return 0f;
	}

	private float SwipeMove()
	{
		if (Input.GetButtonDown("Fire1"))
		{
			tapStartPosition = Input.mousePosition.x;
			return 0f;
		}
		if (Input.GetButton("Fire1"))
		{
			// v3.10 bug: tapStartPosition is never re-anchored mid-drag, so the delta accumulates from the touch origin.
			return Mathf.Clamp((Input.mousePosition.x - tapStartPosition) * 6f * (Settings.controlSensitivity * 4f + 1f) / (float)Screen.height, -1f, 1f);
		}
		return 0f;
	}
}
