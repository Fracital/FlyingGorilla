using System.Collections.Generic;
using Firebase.Auth;
using Firebase.Firestore;
using UnityEngine;

public class FirebaseDb : MonoBehaviour
{
	private FirebaseAuth auth;

	private FirebaseFirestore db;

	private void Start()
	{
#if UNITY_WEBGL && !UNITY_EDITOR
		// PLATFORM SHIM: Firebase ships no WebGL native library. Touching either
		// singleton runs a static initializer that throws DllNotFoundException
		// ('FirebaseCppApp-8_10_1') and makes the player upload a crash report.
		// IsFirestoreReady() stays false, so both writes below no-op as they already
		// did offline.
		OfflineBackend.Warn("Firestore", "Firebase native libraries are not available on WebGL");
#else
		// OFFLINE SHIM: v3.10 assumed both singletons resolve; without valid credentials they throw.
		OfflineBackend.Try("Firestore:init", delegate
		{
			auth = FirebaseAuth.DefaultInstance;
			db = FirebaseFirestore.DefaultInstance;
		});
#endif
	}

	// OFFLINE SHIM: no v3.10 counterpart; gates the two Firestore writes below.
	private bool IsFirestoreReady()
	{
		return db != null && auth != null && auth.CurrentUser != null;
	}

	private void Test()
	{
		// OFFLINE SHIM: offline this NRE'd on db or auth.CurrentUser.
		if (!IsFirestoreReady())
		{
			OfflineBackend.Warn("Firestore:Test", "skipped");
			return;
		}
		DocumentReference documentReference = db.Collection("users").Document(auth.CurrentUser.UserId);
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		dictionary.Add("BestScore", 123);
		dictionary.Add("Lv", 23);
		dictionary.Add("Born", 1815);
		documentReference.SetAsync(dictionary).ContinueWith(delegate
		{
			Debug.Log("Added data to the alovelace document in the users collection.");
		});
	}

	public void SendSurvey(string surveyName, Dictionary<string, object> surveyDic)
	{
		// OFFLINE SHIM: SurveyPanel calls this from a button; offline it NRE'd on db/CurrentUser.
		if (!IsFirestoreReady())
		{
			OfflineBackend.Warn("Firestore:SendSurvey", "survey not submitted");
			return;
		}
		db.Collection(surveyName).Document(auth.CurrentUser.UserId).SetAsync(surveyDic).ContinueWith(delegate
		{
			Debug.Log("send success");
		});
	}
}
