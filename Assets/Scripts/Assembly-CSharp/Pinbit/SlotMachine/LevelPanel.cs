using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Pinbit.SlotMachine
{
	public class LevelPanel : MonoBehaviour
	{
		public TextMeshProUGUI lvText;

		public Image fillImage;

		public void UpdateLvText(int lv, bool showEffect)
		{
			lvText.text = string.Format("<size=70%>Lv</size>{0}", lv);
			if (showEffect)
			{
				fillImage.DOComplete();
				fillImage.DOFillAmount(1f, 0.5f).SetEase(Ease.Linear).OnComplete(delegate
				{
					fillImage.DOFade(0f, 0.2f).SetLoops(10, LoopType.Yoyo).OnComplete(delegate
					{
						fillImage.fillAmount = 0f;
						fillImage.DOFade(1f, 0.2f);
					});
				});
			}
		}

		public void UpdateLvText(int lv)
		{
			UpdateLvText(lv, true);
		}

		public void UpdateExpFill(float fill)
		{
			fillImage.DOComplete();
			fillImage.DOFillAmount(fill, 0.5f).SetEase(Ease.Linear);
		}
	}
}
