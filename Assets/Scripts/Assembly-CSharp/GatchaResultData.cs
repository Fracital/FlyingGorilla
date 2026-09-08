using System;

[Serializable]
public class GatchaResultData
{
	public bool isNew;

	public GatchaItemType itemType;

	public int id;

	public GatchaResultData(bool isNew, GatchaItemType itemType, int id)
	{
		this.isNew = isNew;
		this.itemType = itemType;
		this.id = id;
	}
}
