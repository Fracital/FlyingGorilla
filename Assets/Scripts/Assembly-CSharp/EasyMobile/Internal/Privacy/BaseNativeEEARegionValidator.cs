using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Networking;

namespace EasyMobile.Internal.Privacy
{
	internal abstract class BaseNativeEEARegionValidator : IPlatformEEARegionValidator
	{
		[Serializable]
		protected class GoogleServiceResponse
		{
			[SerializeField]
			private bool is_request_in_eea_or_unknown;

			public bool IsFromEEA => false;
		}

		[CompilerGenerated]
		private sealed class _003CValidateEEARegionStatusCoroutine_003Ed__8 : IEnumerator<object>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private object _003C_003E2__current;

			public BaseNativeEEARegionValidator _003C_003E4__this;

			public List<EEARegionValidationMethods> methods;

			public Action<EEARegionStatus> callback;

			private Stack<EEARegionStatus> _003Cresults_003E5__2;

			private IEnumerator<EEARegionValidationMethods> _003C_003E7__wrap2;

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
			public _003CValidateEEARegionStatusCoroutine_003Ed__8(int _003C_003E1__state)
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

		[CompilerGenerated]
		private sealed class _003CValidateViaGoogleServiceCoroutine_003Ed__9 : IEnumerator<object>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private object _003C_003E2__current;

			public BaseNativeEEARegionValidator _003C_003E4__this;

			public Stack<EEARegionStatus> resultsStack;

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
			public _003CValidateViaGoogleServiceCoroutine_003Ed__9(int _003C_003E1__state)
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

		protected bool isValidateCoroutineRunning;

		protected virtual string GoogleServiceUrl => null;

		public abstract string GetCountryCodeViaLocale();

		public abstract string GetCountryCodeViaTelephony();

		public abstract EEARegionStatus ValidateViaTimezone();

		public void ValidateEEARegionStatus(List<EEARegionValidationMethods> methods, Action<EEARegionStatus> callback)
		{
		}

		[IteratorStateMachine(typeof(_003CValidateEEARegionStatusCoroutine_003Ed__8))]
		public IEnumerator ValidateEEARegionStatusCoroutine(List<EEARegionValidationMethods> methods, Action<EEARegionStatus> callback)
		{
			return null;
		}

		[IteratorStateMachine(typeof(_003CValidateViaGoogleServiceCoroutine_003Ed__9))]
		protected virtual IEnumerator ValidateViaGoogleServiceCoroutine(Stack<EEARegionStatus> resultsStack)
		{
			return null;
		}
	}
}
