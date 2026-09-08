using EasyMobile;
using UnityEngine;

public class StoreReviewRequest : MonoBehaviour
{
	private void Start()
	{
		if (GamePlayManager.GetClearedLevel() <= 100)
		{
			GamePlayManager.OnLevelCleared.AddListener(delegate(int level)
			{
				if (level == 5 || level == 100 || level == 15)
				{
					StoreReview.RequestRating();
				}
			});
		}
	}
}
