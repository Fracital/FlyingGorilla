using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

public class LotteryMachineBody : MonoBehaviour
{
	[Serializable]
	public class MachineSound
	{
		public AudioClip tickSound;

		private float angleSum;

		private float waitTime = 0.1f;

		public void UpdateSound(float handleVelocity)
		{
			if (handleVelocity <= 0f)
			{
				angleSum -= Time.deltaTime * handleVelocity;
				waitTime -= Time.deltaTime;
				if (angleSum > 60f && waitTime < 0f)
				{
					angleSum = 0f;
					waitTime = 0.07f;
					AudioManager.PlayOneShot(tickSound);
				}
			}
		}
	}

	[Serializable]
	public class PrizeEmitter
	{
		public UnityEvent onEmitPrize = new UnityEvent();

		public float emitAngle;

		private float angleSum;

		public void UpdatePrizeEmission(float handleVelocity)
		{
			if (handleVelocity <= 0f)
			{
				angleSum -= Time.deltaTime * handleVelocity;
				if (angleSum > emitAngle)
				{
					angleSum = 0f;
					onEmitPrize.Invoke();
				}
			}
		}
	}

	public GameObject handle;

	public float handleFriction;

	public MachineSound machineSound;

	public PrizeEmitter prizeEmitter;

	public UnityEngine.InputSystem.PlayerInput playerInput;

	private Renderer _renderer;

	public float handleVelocity;

	private float smoothHandleVelocity;

	private float lastHandleAngle;

	private float bodyAngle;

	private Camera mainCamera;

	private Vector2 inputVector;

	private void OnEnable()
	{
		mainCamera = Camera.main;
	}

	private void Awake()
	{
		_renderer = GetComponent<Renderer>();
	}

	private void Update()
	{
		UpdateBodyAngle();
		machineSound.UpdateSound(handleVelocity);
		prizeEmitter.UpdatePrizeEmission(handleVelocity);
	}

	private void UpdateBodyAngle()
	{
		if (IsStartClick())
		{
			SetHandleAngle(GetInputAngle());
			smoothHandleVelocity = 0f;
			// v3.10: the click frame returns early - RotateBodyAndHandle is not called here
			return;
		}
		if (IsStickMoving() || Input.GetButton("Fire1"))
		{
			float rotationVelocity = GetRotationVelocity();
			handleVelocity = rotationVelocity;
			smoothHandleVelocity += (rotationVelocity - smoothHandleVelocity) * 0.2f;
		}
		else if (HasInputFinished())
		{
			handleVelocity = smoothHandleVelocity;
		}
		else if (handleVelocity >= -0.1f)
		{
			handleVelocity = 0f;
		}
		else
		{
			handleVelocity -= Mathf.Sign(handleVelocity) * Time.deltaTime * handleFriction;
		}
		RotateBodyAndHandle(handleVelocity);
	}

	private bool IsStartClick()
	{
		return Input.GetButtonDown("Fire1");
	}

	private bool IsStickMoving()
	{
		Vector2 value = playerInput.currentActionMap["Move"].ReadValue<Vector2>();
		return Mathf.Sqrt(value.x * value.x + value.y * value.y) > 0.2f;
	}

	private bool HasInputFinished()
	{
		return Input.GetButtonUp("Fire1");
	}

	private float GetRotationVelocity()
	{
		float num = Mathf.Repeat(GetInputAngle() - lastHandleAngle, 360f);
		if (num > 180f)
		{
			num -= 360f;
		}
		return num / Time.deltaTime;
	}

	private void SetHandleAngle(float localAngle)
	{
		handle.transform.localRotation = Quaternion.Euler(0f, 0f, localAngle);
		lastHandleAngle = localAngle;
	}

	private void RotateBodyAndHandle(float angleVelocity)
	{
		SetHandleAngle(lastHandleAngle + Time.deltaTime * angleVelocity);
		bodyAngle += Mathf.Clamp(Time.deltaTime * angleVelocity, -180f, 0f);
		transform.localRotation = Quaternion.Euler(0f, 0f, bodyAngle);
	}

	private float GetInputAngle()
	{
		Vector3 vector = mainCamera.WorldToScreenPoint(transform.position);
		float num = Mathf.Atan2(Input.mousePosition.y - vector.y, Input.mousePosition.x - vector.x);
		if (Mathf.Sqrt(inputVector.x * inputVector.x + inputVector.y * inputVector.y) > 0.1f)
		{
			num = Mathf.Atan2(inputVector.y, inputVector.x);
		}
		return num * Mathf.Rad2Deg;
	}

	public void OnMove(InputAction.CallbackContext context)
	{
		inputVector = context.ReadValue<Vector2>();
		Debug.Log(inputVector);
	}

	public void SetMaterial(Material material)
	{
		_renderer.material = material;
	}
}
