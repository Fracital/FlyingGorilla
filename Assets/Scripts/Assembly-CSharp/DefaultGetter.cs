public class DefaultGetter : IGorillaGetter
{
	public GorillaGetWay GetWay()
	{
		return GorillaGetWay.Default;
	}

	public string GetWayText()
	{
		return "Gorilla";
	}

	public bool CheckMeetRequirementToGet()
	{
		return false;
	}
}
