using System;
using System.Runtime.InteropServices;

namespace EasyMobile.Internal
{
	internal interface IInteropObject : IDisposable
	{
		HandleRef SelfPointer { get; }

		bool IsDisposed();

		bool HasSamePointerWith(IInteropObject other);

		IntPtr ToPointer();
	}
}
