using System;
using System.Linq.Expressions;

namespace EasyMobile.Internal
{
	internal static class ReflectionUtil
	{
		public static string GetMethodName(Delegate method)
		{
			return null;
		}

		public static TOut CopyObjectData<TIn, TOut>(TIn inObj) where TOut : new()
		{
			return default;
		}

		public static string GetMemberNameFromExpression<T>(Expression<Func<T>> propertyExpression)
		{
			return null;
		}
	}
}
