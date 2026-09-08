using System;
using UnityEngine;

namespace EasyMobile
{
	public sealed class AnimatedClip : IDisposable
	{
		private bool isDisposed;

		public int Width { get; private set; }

		public int Height { get; private set; }

		public int FramePerSecond { get; private set; }

		public float Length { get; private set; }

		public Texture[] Frames { get; private set; }

		public AnimatedClip(int width, int height, int fps, Texture[] frames)
		{
		}

		public void SetFilterMode(FilterMode filterMode)
		{
		}

		~AnimatedClip()
		{
		}

		public bool IsDisposed()
		{
			return false;
		}

		public void Dispose()
		{
		}

		private void Cleanup(Texture[] frames)
		{
		}
	}
}
