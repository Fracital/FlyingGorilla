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
			InputX = playerInput.currentActionMap["Move"].ReadValue<Vector2>().x;
		}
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
