namespace EasyMobile.Internal
{
	public class AndroidAppLifecycleHandler : IAppLifecycleHandler
	{
		private const string ANDROID_JAVA_CLASS = "com.sglib.easymobile.androidnative.AppUtil";

		public void OnApplicationFocus(bool isFocus)
		{
		}

		public void OnApplicationPause(bool isPaused)
		{
		}

		public void OnApplicationQuit()
		{
		}
	}
}
