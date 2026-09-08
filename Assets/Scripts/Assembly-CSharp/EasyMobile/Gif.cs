using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using EasyMobile.Internal.Gif;
using UnityEngine;

namespace EasyMobile
{
	[AddComponentMenu(null)]
	[DisallowMultipleComponent]
	public class Gif : MonoBehaviour
	{
		[CompilerGenerated]
		private sealed class _003CCRExportGif_003Ed__26 : IEnumerator<object>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private object _003C_003E2__current;

			public int loop;

			public int quality;

			public string filename;

			public AnimatedClip clip;

			public Action<AnimatedClip, float> exportProgressCallback;

			public Action<AnimatedClip, string> exportCompletedCallback;

			public System.Threading.ThreadPriority threadPriority;

			private GifExportTask _003CexportTask_003E5__2;

			private Texture2D _003Ctemp_003E5__3;

			private int _003Ci_003E5__4;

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
			public _003CCRExportGif_003Ed__26(int _003C_003E1__state)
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

			[DebuggerHidden]
			void IEnumerator.Reset()
			{
			}
		}

		private static Gif _instance;

		private static Dictionary<int, GifExportTask> gifExportTasks;

		private static int curExportId;

		private static int curDecodeId;

		public static Gif Instance => null;

		public static void StartRecording(Recorder recorder)
		{
		}

		public static AnimatedClip StopRecording(Recorder recorder)
		{
			return null;
		}

		public static bool IsRecording(Recorder recorder)
		{
			return false;
		}

		public static void PlayClip(IClipPlayer player, AnimatedClip clip, float startDelay = 0f, bool loop = true)
		{
		}

		public static void PausePlayer(IClipPlayer player)
		{
		}

		public static void ResumePlayer(IClipPlayer player)
		{
		}

		public static void StopPlayer(IClipPlayer player)
		{
		}

		public static void ExportGif(AnimatedClip clip, string filename, int quality, System.Threading.ThreadPriority threadPriority, Action<AnimatedClip, float> exportProgressCallback, Action<AnimatedClip, string> exportCompletedCallback)
		{
		}

		public static void ExportGif(AnimatedClip clip, string filename, int loop, int quality, System.Threading.ThreadPriority threadPriority, Action<AnimatedClip, float> exportProgressCallback, Action<AnimatedClip, string> exportCompletedCallback)
		{
		}

		public static void DecodeGif(string filepath, System.Threading.ThreadPriority threadPriority, Action<AnimatedClip> completeCallback)
		{
		}

		public static void DecodeGif(string filepath, int framesToRead, System.Threading.ThreadPriority threadPriority, Action<AnimatedClip> completeCallback)
		{
		}

		public static void DecodeGif(string filepath, int framesToRead, System.Threading.ThreadPriority threadPriority, Action<Texture[]> completeCallback)
		{
		}

		private void Awake()
		{
		}

		private void OnEnable()
		{
		}

		private void OnDisable()
		{
		}

		private void OnDestroy()
		{
		}

		private void Update()
		{
		}

		private static void OnGifPreProcessing(int taskId, float progress)
		{
		}

		private static void OnGifExportProgress(int taskId, float progress)
		{
		}

		private static void OnGifExportCompleted(int taskId, string filepath)
		{
		}

		[IteratorStateMachine(typeof(_003CCRExportGif_003Ed__26))]
		private static IEnumerator CRExportGif(AnimatedClip clip, string filename, int loop, int quality, System.Threading.ThreadPriority threadPriority, Action<AnimatedClip, float> exportProgressCallback, Action<AnimatedClip, string> exportCompletedCallback)
		{
			return null;
		}

		private static Texture[] ToTextureArray(GifMetadata gifMetadata, GifFrameMetadata[] gifFrameMetadata, Color32[][] imageData)
		{
			return null;
		}

		private static AnimatedClip ToAnimatedClip(GifMetadata gifMetadata, GifFrameMetadata[] gifFrameMetadata, Color32[][] imageData)
		{
			return null;
		}
	}
}
