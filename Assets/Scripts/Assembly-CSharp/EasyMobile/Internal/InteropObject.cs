using System;
using System.Runtime.InteropServices;

namespace EasyMobile.Internal
{
	internal abstract class InteropObject : IInteropObject, IDisposable
	{
		private readonly object locker;

		protected readonly HandleRef mSelfPointer;

		protected bool mIsDisposed;

		public HandleRef SelfPointer => default;

		protected abstract void AttachHandle(HandleRef selfPointer);

		protected abstract void ReleaseHandle(HandleRef selfPointer);

		public bool IsDisposed()
		{
			return false;
		}

		public bool HasSamePointerWith(IInteropObject other)
		{
			return false;
		}

		protected HandleRef SelfPtr()
		{
			return default;
		}

		protected void AttachHandle()
		{
		}

		protected void ReleaseHandle()
		{
		}

		internal InteropObject(IntPtr pointer)
		{
		}

		~InteropObject()
		{
		}

		public void Dispose()
		{
		}

		public IntPtr ToPointer()
		{
			return (IntPtr)0;
		}

		protected virtual void Cleanup()
		{
		}

		public override bool Equals(object obj)
		{
			return false;
		}

		public virtual bool Equals(InteropObject other)
		{
			return false;
		}

		public override int GetHashCode()
		{
			return 0;
		}

		public static bool operator ==(InteropObject objA, InteropObject objB)
		{
			return false;
		}

		public static bool operator !=(InteropObject objA, InteropObject objB)
		{
			return false;
		}
	}
}
