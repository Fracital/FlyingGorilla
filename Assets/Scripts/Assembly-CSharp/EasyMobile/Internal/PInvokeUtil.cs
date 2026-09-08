using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace EasyMobile.Internal
{
	internal static class PInvokeUtil
	{
		internal delegate int NativeToManagedArray<T>([In][Out] T[] buffer, int length);

		[CompilerGenerated]
		private sealed class _003CToEnumerable_003Ed__9<T> : IEnumerable<T>, IEnumerable, IEnumerator<T>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private T _003C_003E2__current;

			private int _003C_003El__initialThreadId;

			private Func<int, T> getElement;

			public Func<int, T> _003C_003E3__getElement;

			private int size;

			public int _003C_003E3__size;

			private int _003Ci_003E5__2;

			T IEnumerator<T>.Current
			{
				[DebuggerHidden]
				get
				{
					return default;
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
			public _003CToEnumerable_003Ed__9(int _003C_003E1__state)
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

			[DebuggerHidden]
			IEnumerator<T> IEnumerable<T>.GetEnumerator()
			{
				return null;
			}

			[DebuggerHidden]
			IEnumerator IEnumerable.GetEnumerator()
			{
				return null;
			}
		}

		internal static HandleRef CheckNonNull(HandleRef reference)
		{
			return default;
		}

		internal static bool IsNull(HandleRef reference)
		{
			return false;
		}

		internal static bool IsNull(IntPtr pointer)
		{
			return false;
		}

		internal static bool IsNotNull(HandleRef reference)
		{
			return false;
		}

		internal static bool IsNotNull(IntPtr pointer)
		{
			return false;
		}

		internal static T[] GetNativeArray<T>(NativeToManagedArray<T> method)
		{
			return null;
		}

		internal static string GetNativeString(NativeToManagedArray<byte> nativeToManagedCharArray)
		{
			return null;
		}

		internal static byte[] CopyNativeByteArray(IntPtr data, int dataLength)
		{
			return null;
		}

		[IteratorStateMachine(typeof(_003CToEnumerable_003Ed__9<>))]
		internal static IEnumerable<T> ToEnumerable<T>(int size, Func<int, T> getElement)
		{
			return null;
		}
	}
}
