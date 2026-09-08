using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class TutorialHand : MonoBehaviour
{
	private readonly Vector3 _leftPos = new Vector3(-100f, -74f, 0f);

	private readonly Vector3 _centerPos = new Vector3(0f, -74f, 0f);

	private readonly Vector3 _rightPos = new Vector3(100f, -74f, 0f);

	private Image _image;

	private Camera _camera;

	public void SwipeRight()
	{
		MoveHand(_centerPos, _rightPos);
	}

	public void SwipeLeft()
	{
		MoveHand(_centerPos, _leftPos);
	}

	private void MoveHand(Vector3 from, Vector3 to)
	{
		if (!_image)
		{
			_image = GetComponent<Image>();
		}
		_image.enabled = true;
		transform.localPosition = from;
		transform.DOLocalMove(to, 1f);
		DOVirtual.DelayedCall(2f, () => _image.enabled = false);
	}
}
