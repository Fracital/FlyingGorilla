using UnityEditor;
using UnityEngine;

// Points the editor at the local fg-api instead of production. Delete this file
// to return to the shipped default.
[InitializeOnLoad]
public static class LocalServerPref
{
	private const string Key = "FlyingGorilla.RankedSocketUrl";
	private const string Local = "ws://127.0.0.1:8787/socket";
	private const string Production = "wss://pages.eli.gift/fg/socket";

	static LocalServerPref()
	{
		if (EditorPrefs.GetString(Key, string.Empty) == Local) return;
		EditorPrefs.SetString(Key, Local);
		Debug.Log("Ranked socket URL set to " + Local);
	}

	[MenuItem("Tools/Flying Gorilla/Use Local Server")]
	public static void UseLocal()
	{
		EditorPrefs.SetString(Key, Local);
		Debug.Log("Ranked socket URL set to " + Local);
	}

	[MenuItem("Tools/Flying Gorilla/Use Production Server")]
	public static void UseProduction()
	{
		EditorPrefs.SetString(Key, Production);
		Debug.Log("Ranked socket URL set to " + Production);
	}

	[MenuItem("Tools/Flying Gorilla/Print Ranked Socket URL")]
	public static void PrintCurrent()
	{
		Debug.Log("Ranked socket URL is " + EditorPrefs.GetString(Key, "(unset)"));
	}
}
