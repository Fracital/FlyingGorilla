using System;
using System.Collections.Generic;
using System.Threading;
using EM_Moments.Encoder;

namespace EM_Moments
{
	internal sealed class Worker
	{
		private Thread m_Thread;

		private int m_Id;

		internal List<GifFrame> m_Frames;

		internal GifEncoder m_Encoder;

		internal string m_FilePath;

		internal Action<int, string> m_OnFileSaved;

		internal Action<int, float> m_OnFileSaveProgress;

		internal Worker(int taskId, ThreadPriority priority, List<GifFrame> frames, GifEncoder encoder, string filepath, Action<int, float> onFileSaveProgress, Action<int, string> onFileSaved)
		{
		}

		internal void Start()
		{
		}

		private void Run()
		{
		}
	}
}
