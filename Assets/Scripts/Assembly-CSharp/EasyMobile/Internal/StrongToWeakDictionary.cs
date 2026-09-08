using System;
using System.Collections.Generic;

namespace EasyMobile.Internal
{
	public sealed class StrongToWeakDictionary<TKey, TValue> where TValue : class
	{
		internal class WeakReference<T> : WeakReference where T : class
		{
			public new T Target => null;

			public static WeakReference<T> Create(T target)
			{
				return null;
			}

			protected WeakReference(T target)
				: base(target)
			{
			}
		}

		internal class WeakNullReference<T> : WeakReference<T> where T : class
		{
			public static readonly WeakNullReference<T> Singleton;

			public override bool IsAlive => false;

			private WeakNullReference()
				: base((T)null)
			{
			}
		}

		private static bool VerboseDebug;

		private readonly Dictionary<TKey, WeakReference<TValue>> mMap;

		private WeakReference mGcWatch;

		public List<KeyValuePair<TKey, TValue>> Pairs => null;

		public List<TValue> Values => null;

		public StrongToWeakDictionary()
		{
		}

		public StrongToWeakDictionary(IEqualityComparer<TKey> comparer)
		{
		}

		public void Add(TKey key, TValue value)
		{
		}

		public void Put(TKey key, TValue value)
		{
		}

		public bool Remove(TKey key)
		{
			return false;
		}

		public bool TryGetValue(TKey key, out TValue value)
		{
			value = null;
			return false;
		}

		private void CullIfNeeded()
		{
		}

		public void CullDeadEntries()
		{
		}

		private static WeakReference AllocWeakRef()
		{
			return null;
		}
	}
}
