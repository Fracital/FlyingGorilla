using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Networking;

namespace EasyMobile
{
	[AddComponentMenu(null)]
	public class Giphy : MonoBehaviour
	{
		[Serializable]
		private class UploadSuccessResponse
		{
			[Serializable]
			public class UploadSuccessData
			{
				public string id;
			}

			public UploadSuccessData data;
		}

		[CompilerGenerated]
		private sealed class _003CCRUpload_003Ed__12 : IEnumerator<object>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private object _003C_003E2__current;

			public string uploadPath;

			public WWWForm form;

			public Action<float> uploadProgressCB;

			public Action<string> uploadCompletedCB;

			public Action<string> uploadFailedCB;

			private UnityWebRequest _003Cwww_003E5__2;

			object IEnumerator<object>.Current
			{
				[DebuggerHidden]
				get
				{
					return null;
				}
			}

			object IEnumerator.Current
			{
				[DebuggerHidden]
				get
				{
					return null;
				}
			}

			[DebuggerHidden]
			public _003CCRUpload_003Ed__12(int _003C_003E1__state)
			{
			}

			[DebuggerHidden]
			void IDisposable.Dispose()
			{
			}

			private bool MoveNext()
			{
				return false;
			}

			bool IEnumerator.MoveNext()
			{
				//ILSpy generated this explicit interface implementation from .override directive in MoveNext
				return this.MoveNext();
			}

			private void _003C_003Em__Finally1()
			{
			}

			[DebuggerHidden]
			void IEnumerator.Reset()
			{
			}
		}

		private static Giphy _instance;

		[Obsolete("This public beta key is now obsolete. Now you can register your app on the Giply developers dashboard and get a specific key for it.")]
		public const string GIPHY_PUBLIC_BETA_KEY = "dc6zaTOxFJmzC";

		public const string GIPHY_UPLOAD_PATH = "https://upload.giphy.com/v1/gifs";

		public const string GIPHY_BASE_URL = "http://giphy.com/gifs/";

		private static int _apiUseCount;

		public static Giphy Instance => null;

		public static bool IsUsingAPI => false;

		[Obsolete("This method was deprecated. Now you must upload with a Giphy API key specific to your app.")]
		public static void Upload(GiphyUploadParams content, Action<float> uploadProgressCallback, Action<string> uploadCompletedCallback, Action<string> uploadFailedCallback)
		{
		}

		public static void Upload(string username, string apiKey, GiphyUploadParams content, Action<float> uploadProgressCallback, Action<string> uploadCompletedCallback, Action<string> uploadFailedCallback)
		{
		}

		[IteratorStateMachine(typeof(_003CCRUpload_003Ed__12))]
		private static IEnumerator CRUpload(string uploadPath, WWWForm form, Action<float> uploadProgressCB, Action<string> uploadCompletedCB, Action<string> uploadFailedCB)
		{
			return null;
		}

		private void Awake()
		{
		}

		private void OnDestroy()
		{
		}
	}
}
