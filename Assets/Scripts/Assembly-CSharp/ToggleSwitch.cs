using DG.Tweening;
using MoreMountains.NiceVibrations;
using UnityEngine;

public class ToggleSwitch : MonoBehaviour
{
	public RectTransform selectBox;

	public IntUnityEvent onToggleChanged = new IntUnityEvent();

	public bool isRight;

	public void ClickToggle()
	{
		SetToggle(!isRight);
	}

	public void SetToggle(bool isRight, float duration = 0.3f)
	{
		this.isRight = isRight;
		selectBox.DOAnchorPosX(isRight ? 40f : -40f, duration);
		MMVibrationManager.Haptic(HapticTypes.SoftImpact);
		onToggleChanged.Invoke(isRight ? 1 : 0);
	}
}
