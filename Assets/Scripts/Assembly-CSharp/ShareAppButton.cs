using System.Collections;
using EasyMobile;
using UnityEngine;
using UnityEngine.UI;

public class ShareAppButton : MonoBehaviour
{
	public Image shareIcon;

	public Sprite[] shareSprites;

	public void ShareApp()
	{
		StartCoroutine(Share());
	}

	private IEnumerator Share()
	{
		yield return new WaitForEndOfFrame();
		if (Application.platform == RuntimePlatform.Android)
		{
			Sharing.ShareURL("https://pinbit.page.link/flying-gorilla", "");
		}
		else
		{
			Sharing.ShareTexture2D(Sharing.CaptureScreenshot(), "flyinggorilla", "Flying Gorilla", "");
		}
	}
}
