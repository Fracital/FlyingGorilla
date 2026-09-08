public class RandomGetter : IGorillaGetter
{
	public GorillaGetWay GetWay()
	{
		return GorillaGetWay.Random;
	}

	public string GetWayText()
	{
		return "Chest";
	}

	public bool CheckMeetRequirementToGet()
	{
		return false;
	}
}
