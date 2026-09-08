public class LevelGetter : IGorillaGetter
{
	private int level;

	public LevelGetter(int requireLevel)
	{
		level = requireLevel;
	}

	public GorillaGetWay GetWay()
	{
		return GorillaGetWay.Level;
	}

	public string GetWayText()
	{
		return string.Format("Level {0}", level);
	}

	public bool CheckMeetRequirementToGet()
	{
		return level <= GamePlayManager.StageLevel;
	}
}
