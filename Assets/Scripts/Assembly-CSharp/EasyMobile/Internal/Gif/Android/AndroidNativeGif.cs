using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using AOT;

namespace EasyMobile.Internal.Gif.Android
{
	internal class AndroidNativeGif
	{
		private struct GifDecodeTask
		{
			public int taskId;

			public string filepath;

			public int framesToRead;

			public ThreadPriority threadPriority;

			public DecodeCompleteCallback completeCallback;
		}

		private static class C
		{
			internal delegate void GifExportProgressDelegate(int taskId, float progress);

			internal delegate void GifExportCompletedDelegate(int taskId, string filepath);

			internal delegate void NativeGetFrameMetadataHolderDelegate(int taskId, int frameCount, IntPtr pointerHolder);

			internal delegate void NativeGetImageDataHolderDelegate(int taskId, int frameCount, int frameWidth, int frameHeight, IntPtr pointerHolder);

			internal delegate void NativeGifDecodingCompletedDelegate(int taskId);

			[PreserveSig]
			internal static extern void _ExportGif(int taskId, string filepath, int width, int height, int loop, int fps, int sampleFac, int frameCount, IntPtr[] imageData, GifExportProgressDelegate exportingCallback, GifExportCompletedDelegate exportCompletedCallback);

			[PreserveSig]
			internal static extern void _DecodeGif(int taskId, string filepath, int framesToRead, [In][Out] IntPtr gifMetadataBuff, NativeGetFrameMetadataHolderDelegate getMetadataHolder, NativeGetImageDataHolderDelegate getImageDataHolder, NativeGifDecodingCompletedDelegate completeCallback);

			[PreserveSig]
			internal static extern void _CopyPointerArray(IntPtr destPtrArray, IntPtr[] srcPtrArray, int length);
		}

		private GifExportTask mExportTask;

		[CompilerGenerated]
		private static Action<int, float> m_GifExportProgress;

		[CompilerGenerated]
		private static Action<int, string> m_GifExportCompleted;

		private static Dictionary<int, GCHandle[]> gcHandles;

		private static Dictionary<int, GifDecodeResources> sDecodeTasks;

		private GifDecodeTask mDecodeTask;

		private static Dictionary<int, GifDecodeResources> DecodeTasks => null;

		internal static event Action<int, float> GifExportProgress
		{
			[CompilerGenerated]
			add
			{
			}
			[CompilerGenerated]
			remove
			{
			}
		}

		internal static event Action<int, string> GifExportCompleted
		{
			[CompilerGenerated]
			add
			{
			}
			[CompilerGenerated]
			remove
			{
			}
		}

		internal AndroidNativeGif(GifExportTask exportTask)
		{
		}

		[MonoPInvokeCallback(typeof(C.GifExportProgressDelegate))]
		private static void GifExportProgressCallback(int taskId, float progress)
		{
		}

		[MonoPInvokeCallback(typeof(C.GifExportCompletedDelegate))]
		private static void GifExportCompletedCallback(int taskId, string filepath)
		{
		}

		internal static void ExportGif(GifExportTask exportTask)
		{
		}

		private void DoExportGif()
		{
		}

		private AndroidNativeGif(GifDecodeTask task)
		{
		}

		[MonoPInvokeCallback(typeof(C.NativeGetFrameMetadataHolderDelegate))]
		private static void GetFrameMetadataHolderFunc(int taskId, int frameCount, IntPtr pointerHolder)
		{
		}

		[MonoPInvokeCallback(typeof(C.NativeGetImageDataHolderDelegate))]
		private static void GetImageDataHolderFunc(int taskId, int frameCount, int frameWidth, int frameHeight, IntPtr pointerHolder)
		{
		}

		[MonoPInvokeCallback(typeof(C.NativeGifDecodingCompletedDelegate))]
		private static void GifDecodingCompleteCallback(int taskId)
		{
		}

		internal static void DecodeGif(int taskId, string filepath, ThreadPriority workerPriority, DecodeCompleteCallback completeCallback)
		{
		}

		internal static void DecodeGif(int taskId, string filepath, int framesToRead, ThreadPriority workerPriority, DecodeCompleteCallback completeCallback)
		{
		}

		private void DoDecodeGif()
		{
		}
	}
}
