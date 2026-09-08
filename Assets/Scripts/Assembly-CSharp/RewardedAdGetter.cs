public class RewardedAdGetter : IGorillaGetter
{
	public GorillaGetWay GetWay()
	{
		return GorillaGetWay.RewardedAd;
	}

	public string GetWayText()
	{
		return "Rewarded Video";
	}

	public bool CheckMeetRequirementToGet()
	{
		return RemoveAds.IsHaving();
	}
}
