using System.Collections.Generic;
using GR_InfiniCoin;
using UnityEngine;

public class GRIC_Configurator : MonoBehaviour
{
	[HideInInspector]
	public InfiniName namingSystem = ICConfig.namingSystem;

	[HideInInspector]
	public bool verbose = ICConfig.verbose;

	[HideInInspector]
	public bool zerothInt = ICConfig.printZerothAsInt;

	[HideInInspector]
	public bool leadShift = ICConfig.leadingShiftInCustomNaming;

	[HideInInspector]
	public int printPrecision = ICConfig.printPrecision;

	[HideInInspector]
	public int repeatingNameCap = ICConfig.repeatingNameCap;

	[HideInInspector]
	public List<string> leading = new List<string>(ICConfig.leading);

	[HideInInspector]
	public List<long> overridenKeys = new List<long>();

	[HideInInspector]
	public List<string> overridenNames = new List<string>();

	private void Awake()
	{
		ICConfig.namingSystem = namingSystem;
		ICConfig.verbose = verbose;
		ICConfig.printZerothAsInt = zerothInt;
		ICConfig.leadingShiftInCustomNaming = leadShift;
		ICConfig.SetPrintPrecision(printPrecision);
		ICConfig.SetRepeatingNameCap(repeatingNameCap);
		ICConfig.SetLeadingNames(leading);
		Dictionary<long, string> dictionary = new Dictionary<long, string>();
		for (int i = 0; i < overridenKeys.Count; i++)
		{
			if (dictionary.ContainsKey(overridenKeys[i]))
			{
				dictionary[overridenKeys[i]] = overridenNames[i];
			}
			else
			{
				dictionary.Add(overridenKeys[i], overridenNames[i]);
			}
		}
		ICConfig.OverrideNames(dictionary);
	}

	public void Refresh()
	{
		namingSystem = ICConfig.namingSystem;
		verbose = ICConfig.verbose;
		zerothInt = ICConfig.printZerothAsInt;
		leadShift = ICConfig.leadingShiftInCustomNaming;
		printPrecision = ICConfig.printPrecision;
		repeatingNameCap = ICConfig.repeatingNameCap;
		leading = new List<string>(ICConfig.leading);
		// v3.10 bug: the override lists are appended to, never cleared, so Refresh duplicates entries.
		foreach (KeyValuePair<long, string> overriddenName in ICConfig.overriddenNames)
		{
			overridenKeys.Add(overriddenName.Key);
			overridenNames.Add(overriddenName.Value);
		}
	}

	private void Update()
	{
	}
}
