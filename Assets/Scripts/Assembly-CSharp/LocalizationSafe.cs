using System;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;

// ===========================================================================
// PLATFORM SUPPORT SHIM -- DELIBERATE DEVIATION FROM v3.10
// ===========================================================================
// LocalizedString.GetLocalizedString(), LocalizedStringTable.GetTable() and
// LocalizedAsset<T>.LoadAsset() all funnel into
// AsyncOperationUtility.SynchronousLoad, which is:
//     return op.IsDone ? op.Result : op.WaitForCompletion();
// WebGL forbids WaitForCompletion and throws
//     "WebGLPlayer does not support synchronous Addressable loading"
// That call is unconditional: it is NOT gated by the serialized
// m_WaitForCompletion flag and carries no #if !UNITY_WEBGL guard, unlike the
// guarded sites at LocalizationSettings.cs:334 and LocalesProvider.cs:27.
// v3.10 shipped Android/iOS only, so it never reached this path. Enabling
// Preload (m_PreloadBehavior) is not sufficient on its own because WebGL also
// compiles out m_InitializeSynchronously, leaving a window during startup where
// the tables are not resident yet.
//
// These helpers never call WaitForCompletion. They return the localized value
// once the handle has completed and a harmless fallback before that.
// Deleting this file and reverting the tagged call sites restores exact v3.10
// call semantics.
// ===========================================================================
public static class LocalizationSafe
{
	private static bool _warned;

	public static string Get(LocalizedString source)
	{
		// An unset TableReference makes GetLocalizedStringAsync throw
		// ArgumentException ("Empty Table Reference") before any loading starts.
		if (source == null || source.IsEmpty)
		{
			return string.Empty;
		}
		try
		{
			AsyncOperationHandle<string> handle = source.GetLocalizedStringAsync();
			if (!handle.IsValid() || !handle.IsDone || handle.Status != AsyncOperationStatus.Succeeded)
			{
				WarnOnce();
				return string.Empty;
			}
			return handle.Result ?? string.Empty;
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[LocalizationSafe] string unavailable: " + ex.Message);
			return string.Empty;
		}
	}

	public static StringTable GetTable(LocalizedStringTable source)
	{
		if (source == null || source.TableReference.ReferenceType == TableReference.Type.Empty)
		{
			return null;
		}
		try
		{
			AsyncOperationHandle<StringTable> handle = source.GetTableAsync();
			if (!handle.IsValid() || !handle.IsDone || handle.Status != AsyncOperationStatus.Succeeded)
			{
				WarnOnce();
				return null;
			}
			return handle.Result;
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[LocalizationSafe] table unavailable: " + ex.Message);
			return null;
		}
	}

	// Asset equivalent of Get(). LocalizedAsset<T>.LoadAsset() cannot be made
	// non-blocking by returning a fallback, because the caller needs the real
	// asset, so the value is delivered through onLoaded instead. Completes
	// inline when the handle is already resident.
	public static void LoadAsset<TObject>(LocalizedAsset<TObject> source, Action<TObject> onLoaded)
		where TObject : UnityEngine.Object
	{
		if (source == null || source.IsEmpty || onLoaded == null)
		{
			return;
		}
		try
		{
			AsyncOperationHandle<TObject> handle = source.LoadAssetAsync();
			if (!handle.IsValid())
			{
				WarnOnce();
				return;
			}
			if (handle.IsDone)
			{
				Deliver(handle, onLoaded);
				return;
			}
			handle.Completed += delegate(AsyncOperationHandle<TObject> completed)
			{
				Deliver(completed, onLoaded);
			};
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[LocalizationSafe] asset unavailable: " + ex.Message);
		}
	}

	private static void Deliver<TObject>(AsyncOperationHandle<TObject> handle, Action<TObject> onLoaded)
		where TObject : UnityEngine.Object
	{
		if (handle.Status == AsyncOperationStatus.Succeeded && handle.Result != null)
		{
			onLoaded(handle.Result);
			return;
		}
		WarnOnce();
	}

	// Absence must stay measurable rather than silently degrading to blank UI.
	private static void WarnOnce()
	{
		if (!_warned)
		{
			_warned = true;
			Debug.LogWarning("[LocalizationSafe] localization not resident yet; returning fallback instead of blocking.");
		}
	}
}
