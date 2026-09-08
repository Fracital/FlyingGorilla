using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.SceneManagement;

public class LoadTitle : MonoBehaviour
{
	public LocalizedAudioClip flyingGorillaVoice;

	private AudioSource audioSource;

	private void Start()
	{
		audioSource = GetComponent<AudioSource>();

		// PLATFORM SHIM -- DELIBERATE DEVIATION FROM v3.10
		// v3.10 called flyingGorillaVoice.LoadAsset(), which is
		//     AsyncOperationUtility.SynchronousLoad(LoadAssetAsync())
		//     => op.IsDone ? op.Result : op.WaitForCompletion()
		// WaitForCompletion is unconditional there: it is NOT gated by the
		// serialized m_WaitForCompletion flag (already 0 on this component) and
		// carries no #if !UNITY_WEBGL guard. Loading.unity is the first scene in
		// the build, so on WebGL this threw
		//     "WebGLPlayer does not support synchronous Addressable loading"
		// on the very first frame, before the Title scene could ever load.
		// The clip is now delivered by callback. Where the handle is already
		// resident (Android/iOS) it completes inline, so playback is unchanged.
		// Reverting to LoadAsset() restores exact v3.10 semantics.
		LocalizationSafe.LoadAsset(flyingGorillaVoice, PlayVoice);

		Invoke(nameof(LoadTitleScene), 1.1f);
	}

	// May fire after the 1.1s transition has destroyed this object; the Unity
	// null check covers that case.
	private void PlayVoice(AudioClip clip)
	{
		if (audioSource != null && clip != null)
		{
			audioSource.PlayOneShot(clip);
		}
	}

	private void LoadTitleScene()
	{
		SceneManager.LoadScene("Title");
	}
}
