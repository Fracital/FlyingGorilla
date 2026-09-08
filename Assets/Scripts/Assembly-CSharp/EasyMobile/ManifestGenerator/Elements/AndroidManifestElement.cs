using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Xml;
using UnityEngine;

namespace EasyMobile.ManifestGenerator.Elements
{
	[Serializable]
	public class AndroidManifestElement
	{
		[CompilerGenerated]
		private sealed class _003Cget_ParentStyles_003Ed__13 : IEnumerable<AndroidManifestElementStyles>, IEnumerable, IEnumerator<AndroidManifestElementStyles>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private AndroidManifestElementStyles _003C_003E2__current;

			private int _003C_003El__initialThreadId;

			AndroidManifestElementStyles IEnumerator<AndroidManifestElementStyles>.Current
			{
				[DebuggerHidden]
				get
				{
					return AndroidManifestElementStyles.None;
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
			public _003Cget_ParentStyles_003Ed__13(int _003C_003E1__state)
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
			IEnumerator<AndroidManifestElementStyles> IEnumerable<AndroidManifestElementStyles>.GetEnumerator()
			{
				return null;
			}

			[DebuggerHidden]
			IEnumerator IEnumerable.GetEnumerator()
			{
				return null;
			}
		}

		[CompilerGenerated]
		private sealed class _003Cget_ChildStyles_003Ed__15 : IEnumerable<AndroidManifestElementStyles>, IEnumerable, IEnumerator<AndroidManifestElementStyles>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private AndroidManifestElementStyles _003C_003E2__current;

			private int _003C_003El__initialThreadId;

			AndroidManifestElementStyles IEnumerator<AndroidManifestElementStyles>.Current
			{
				[DebuggerHidden]
				get
				{
					return AndroidManifestElementStyles.None;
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
			public _003Cget_ChildStyles_003Ed__15(int _003C_003E1__state)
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
			IEnumerator<AndroidManifestElementStyles> IEnumerable<AndroidManifestElementStyles>.GetEnumerator()
			{
				return null;
			}

			[DebuggerHidden]
			IEnumerator IEnumerable.GetEnumerator()
			{
				return null;
			}
		}

		[CompilerGenerated]
		private sealed class _003Cget_AllAvailableAttributes_003Ed__17 : IEnumerable<string>, IEnumerable, IEnumerator<string>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private string _003C_003E2__current;

			private int _003C_003El__initialThreadId;

			string IEnumerator<string>.Current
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
			public _003Cget_AllAvailableAttributes_003Ed__17(int _003C_003E1__state)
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
			IEnumerator<string> IEnumerable<string>.GetEnumerator()
			{
				return null;
			}

			[DebuggerHidden]
			IEnumerator IEnumerable.GetEnumerator()
			{
				return null;
			}
		}

		[CompilerGenerated]
		private sealed class _003Cget_RemainedAttributes_003Ed__19 : IEnumerable<string>, IEnumerable, IEnumerator<string>, IEnumerator, IDisposable
		{
			private int _003C_003E1__state;

			private string _003C_003E2__current;

			private int _003C_003El__initialThreadId;

			public AndroidManifestElement _003C_003E4__this;

			private IEnumerator<string> _003C_003E7__wrap1;

			string IEnumerator<string>.Current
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
			public _003Cget_RemainedAttributes_003Ed__19(int _003C_003E1__state)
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

			[DebuggerHidden]
			IEnumerator<string> IEnumerable<string>.GetEnumerator()
			{
				return null;
			}

			[DebuggerHidden]
			IEnumerator IEnumerable.GetEnumerator()
			{
				return null;
			}
		}

		[SerializeField]
		private List<string> addedAttributesKey;

		[SerializeField]
		private List<string> addedAttributesValue;

		[SerializeField]
		private List<string> addedAttributesPrefix;

		[SerializeField]
		private List<int> childElementsId;

		[SerializeField]
		private int id;

		[SerializeField]
		private AndroidManifestElementStyles style;

		public virtual AndroidManifestElementStyles Style
		{
			get
			{
				return AndroidManifestElementStyles.None;
			}
			protected set
			{
			}
		}

		public int Id
		{
			get
			{
				return 0;
			}
			set
			{
			}
		}

		public virtual IEnumerable<AndroidManifestElementStyles> ParentStyles
		{
			[IteratorStateMachine(typeof(_003Cget_ParentStyles_003Ed__13))]
			get
			{
				return null;
			}
		}

		public virtual IEnumerable<AndroidManifestElementStyles> ChildStyles
		{
			[IteratorStateMachine(typeof(_003Cget_ChildStyles_003Ed__15))]
			get
			{
				return null;
			}
		}

		public virtual IEnumerable<string> AllAvailableAttributes
		{
			[IteratorStateMachine(typeof(_003Cget_AllAvailableAttributes_003Ed__17))]
			get
			{
				return null;
			}
		}

		public virtual IEnumerable<string> RemainedAttributes
		{
			[IteratorStateMachine(typeof(_003Cget_RemainedAttributes_003Ed__19))]
			get
			{
				return null;
			}
		}

		public List<string> AddedAttributesKey => null;

		public List<string> AddedAttributesValue => null;

		public List<string> AddedAttributesPrefix => null;

		public int AttributesCount => 0;

		public List<int> ChildElementsId => null;

		public bool CanAddChildElement => false;

		public bool AddAttribute(string key, string value)
		{
			return false;
		}

		public bool AddInnerElement(AndroidManifestElement element)
		{
			return false;
		}

		public bool AddInnerElement(AndroidManifestElementStyles style)
		{
			return false;
		}

		public XmlElement ToXmlElement(XmlDocument xmlDocument, List<AndroidManifestElement> elementsFactory)
		{
			return null;
		}

		public virtual List<AndroidManifestElement> GetChildElements(List<AndroidManifestElement> elementsFactory)
		{
			return null;
		}

		public bool IsChildStyle(AndroidManifestElementStyles style)
		{
			return false;
		}

		public bool IsParentStyle(AndroidManifestElementStyles style)
		{
			return false;
		}

		public override string ToString()
		{
			return null;
		}

		protected bool IsAvailableAttribute(string key)
		{
			return false;
		}

		protected bool IsAvailableInnerElement(AndroidManifestElementStyles style)
		{
			return false;
		}
	}
}
