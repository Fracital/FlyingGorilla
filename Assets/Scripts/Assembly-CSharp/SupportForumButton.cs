using UnityEngine;

public class SupportForumButton : MonoBehaviour
{
	public void OpenSupportForum()
	{
		if (Application.systemLanguage == SystemLanguage.Japanese)
		{
			Application.OpenURL("https://discord.gg/yVrdza9pdz");
		}
		else
		{
			Application.OpenURL("https://discord.com/invite/W7YrjaTuvH");
		}
	}
}
