using System.Threading.Tasks;
using Firebase.Auth;
using UnityEngine;

public class FirebaseLogin : MonoBehaviour
{
	private FirebaseAuth auth;

	private FirebaseUser user;

	private void Start()
	{
		Login();
	}

	private void Login()
	{
#if UNITY_WEBGL && !UNITY_EDITOR
		// PLATFORM SHIM: see FirebaseDb.Start. Firebase ships no WebGL native
		// library, so FirebaseAuth.DefaultInstance runs a static initializer that
		// throws DllNotFoundException('FirebaseCppApp-8_10_1') and makes the player
		// upload a crash report. Anonymous auth cannot succeed on WebGL and nothing
		// downstream depends on it.
		OfflineBackend.Warn("FirebaseAuth", "Firebase native libraries are not available on WebGL");
		return;
#else
		// OFFLINE SHIM: DefaultInstance itself throws when Firebase cannot initialise.
		try
		{
			auth = FirebaseAuth.DefaultInstance;
		}
		catch (System.Exception ex)
		{
			OfflineBackend.Warn("FirebaseAuth", ex.GetType().Name + ": " + ex.Message);
			return;
		}
		auth.SignInAnonymouslyAsync().ContinueWith(delegate(Task<FirebaseUser> task)
		{
			if (task.IsCanceled)
			{
				Debug.LogError("SignInAnonymouslyAsync was canceled.");
			}
			else if (task.IsFaulted)
			{
				// OFFLINE SHIM: v3.10 logged this as an error. Anonymous auth cannot succeed without
				// OFFLINE SHIM: valid credentials, and nothing downstream depends on it, so it is
				// OFFLINE SHIM: recorded once as a warning rather than an error every session.
				OfflineBackend.Warn("FirebaseAuth:SignInAnonymously", task.Exception?.GetBaseException().Message);
			}
			else
			{
				user = task.Result;
				Debug.LogFormat("User signed in successfully: {0} ({1})", user.DisplayName, user.UserId);
			}
		});
#endif
	}
}
