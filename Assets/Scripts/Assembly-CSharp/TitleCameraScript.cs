using DG.Tweening;
using UnityEngine;

public class TitleCameraScript : MonoBehaviour
{
	private Vector3 _titlePosition = new Vector3(11.6f, 3.05f, 2.37f);

	private Vector3 _titleAngle = new Vector3(25f, -110.74f, 0f);

	private readonly Vector3 _lotteryCameraPosition = new Vector3(53f, 5.7f, 0f);

	private readonly Vector3 _lotteryCameraAngle = new Vector3(16f, 105f, 0f);

	private float previousMousePosX;

	private bool isLottery;

	public static TitleCameraScript Instance;

	private void Start()
	{
		Instance = this;
		// v3.10 behavior: the transform getter is called and its result discarded.
		_ = transform;
	}

	private void Awake()
	{
		Instance = this;
		_titlePosition = transform.position;
		_titleAngle = transform.eulerAngles;
	}

	public void MoveToLottery()
	{
		MoveCameraPosition(true);
	}

	public void MoveToGorilla()
	{
		MoveCameraPosition(false);
	}

	private void MoveCameraPosition(bool isLottery)
	{
		// v3.10 behavior: the isLottery field is never assigned, and there is no Vector3.zero guard.
		Vector3 position = isLottery ? _lotteryCameraPosition : _titlePosition;
		Vector3 angle = isLottery ? _lotteryCameraAngle : _titleAngle;
		transform.position = position;
		transform.eulerAngles = angle;
	}

	public static void Shake()
	{
		Instance.transform.DOShakePosition(0.4f, 0.3f, 20, 90f, false, true);
	}
}
