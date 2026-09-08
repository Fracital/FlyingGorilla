using System.Collections.Generic;

namespace EasyMobile.Internal
{
	public static class SerializableKeyValuePairExtension
	{
		public static SerializableKeyValuePair<K, V> ToSerializableKeyValuePair<K, V>(this KeyValuePair<K, V> pair)
		{
			return null;
		}

		public static IEnumerable<SerializableKeyValuePair<K, V>> ToSerializableKeyValuePairs<K, V>(this IEnumerable<KeyValuePair<K, V>> pairs)
		{
			return null;
		}

		public static IEnumerable<KeyValuePair<K, V>> ToKeyValuePairs<K, V>(this IEnumerable<SerializableKeyValuePair<K, V>> pairs)
		{
			return null;
		}

		public static IEnumerable<K> Keys<K, V>(this IEnumerable<SerializableKeyValuePair<K, V>> pairs)
		{
			return null;
		}

		public static IEnumerable<V> Values<K, V>(this IEnumerable<SerializableKeyValuePair<K, V>> pairs)
		{
			return null;
		}
	}
}
