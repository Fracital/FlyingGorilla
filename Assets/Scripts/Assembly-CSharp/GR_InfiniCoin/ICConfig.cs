using System;
using System.Collections.Generic;
using UnityEngine;

namespace GR_InfiniCoin
{
	public class ICConfig
	{
		public static InfiniName namingSystem;

		public static bool verbose;

		public static bool printZerothAsInt;

		public static bool leadingShiftInCustomNaming;

		public static Dictionary<long, string> overriddenNames;

		public static int printPrecision { get; private set; }

		public static double printPadding { get; private set; }

		public static int repeatingNameCap { get; private set; }

		public static Func<long, string> CustomNamingFunction { get; private set; }

		public static string[] leading { get; private set; }

		public static uint skip { get; private set; }

		static ICConfig()
		{
			namingSystem = InfiniName.base26;
			verbose = false;
			printZerothAsInt = true;
			leadingShiftInCustomNaming = true;
			printPrecision = 2;
			printPadding = 100.0;
			repeatingNameCap = 4;
			overriddenNames = new Dictionary<long, string>();
			CustomNamingFunction = null;
			leading = new string[5] { "", "k", "m", "b", "t" };
			skip = (uint)leading.Length;
		}

		public static void Reset()
		{
			namingSystem = InfiniName.base26;
			verbose = false;
			printZerothAsInt = true;
			leadingShiftInCustomNaming = true;
			printPrecision = 2;
			printPadding = 100.0;
			repeatingNameCap = 4;
			overriddenNames = new Dictionary<long, string>();
			leading = new string[5] { "", "k", "m", "b", "t" };
			skip = (uint)leading.Length;
			CustomNamingFunction = null;
		}

		public static void SetPrintPrecision(int precision)
		{
			if (precision < 0)
			{
				if (verbose)
				{
					Debug.LogWarning("Precision cannot be less than 0. Value changed to 0");
				}
				precision = 0;
			}
			else if (precision >= 10)
			{
				if (verbose)
				{
					Debug.LogWarning("Precision cannot be greater than 9. Value changed to 9");
				}
				precision = 9;
			}
			printPrecision = precision;
			printPadding = Mathf.Pow(10f, printPrecision);
		}

		public static void SetRepeatingNameCap(int cap)
		{
			if (cap <= 0)
			{
				if (verbose)
				{
					Debug.LogWarning("Repeating name cap cannot be less than 1. Value changed to 1");
				}
				cap = 1;
			}
			else if (cap >= 10)
			{
				if (verbose)
				{
					Debug.LogWarning("Repeating name cap cannot be greater than 9. Value changed to 9");
				}
				cap = 9;
			}
			repeatingNameCap = cap;
		}

		public static void RemoveLeadingNames()
		{
			leading = new string[0];
			skip = 0u;
		}

		public static void SetLeadingNames(string[] leadingNames)
		{
			if (leadingNames == null)
			{
				if (verbose)
				{
					Debug.LogWarning("Input is null. Not using any leading names.");
				}
				leading = new string[0];
				skip = (uint)leading.Length;
				return;
			}
			leading = new string[leadingNames.Length];
			for (int i = 0; i < leading.Length; i++)
			{
				leading[i] = leadingNames[i];
			}
			skip = (uint)leading.Length;
		}

		public static void SetLeadingNames(IEnumerable<string> leadingNames)
		{
			if (leadingNames == null)
			{
				if (verbose)
				{
					Debug.LogWarning("Input is null. Not using any leading names.");
				}
				leading = new string[0];
				skip = (uint)leading.Length;
			}
			// v3.10: the null branch above has no early return, so null still reaches the List ctor and throws.
			leading = new List<string>(leadingNames).ToArray();
			skip = (uint)leading.Length;
		}

		public static void OverrideName(string oldName, string newName)
		{
			if (CustomNamingFunction != null)
			{
				if (verbose)
				{
					Debug.LogWarning("Name to power conversion used with a custom naming system in place. Disregarding.");
				}
				return;
			}
			OverrideName(Name2Power(oldName), newName);
		}

		public static void OverrideName(long key, string name)
		{
			if (overriddenNames == null)
			{
				overriddenNames = new Dictionary<long, string>();
			}
			if (overriddenNames.ContainsKey(key))
			{
				overriddenNames[key] = name;
			}
			else
			{
				overriddenNames.Add(key, name);
			}
		}

		public static void OverrideNames(Dictionary<long, string> dict)
		{
			if (dict == null)
			{
				if (verbose)
				{
					Debug.LogWarning("Input cannot be null. Disregarding the action.");
				}
				return;
			}
			if (overriddenNames == null)
			{
				overriddenNames = new Dictionary<long, string>();
			}
			foreach (KeyValuePair<long, string> item in dict)
			{
				if (overriddenNames.ContainsKey(item.Key))
				{
					overriddenNames[item.Key] = item.Value;
				}
				else
				{
					overriddenNames.Add(item.Key, item.Value);
				}
			}
		}

		public static void RemoveNameOverrides()
		{
			overriddenNames = new Dictionary<long, string>();
		}

		public static void RemoveNameOverride(string name)
		{
			if (CustomNamingFunction != null)
			{
				if (verbose)
				{
					Debug.LogWarning("Name to power conversion used with a custom naming system in place. Disregarding.");
				}
				return;
			}
			RemoveNameOverride(Name2Power(name));
		}

		public static void RemoveNameOverride(long key)
		{
			if (overriddenNames != null && overriddenNames.ContainsKey(key))
			{
				overriddenNames.Remove(key);
				return;
			}
			if (verbose)
			{
				Debug.LogWarning("Name for the given power of 1000 is not overriden.");
			}
		}

		public static void SetCustomNamingFunction(Func<long, string> function)
		{
			CustomNamingFunction = function;
		}

		public static void UnsetCustomNamingFunction()
		{
			namingSystem = InfiniName.base26;
			verbose = false;
			printZerothAsInt = true;
			leadingShiftInCustomNaming = true;
			CustomNamingFunction = null;
		}

		public static string Name(long kPow, bool useOverriden = true)
		{
			long pow = ((kPow < 0L) ? 0L : kPow);
			string text = "";
			if (pow < skip)
			{
				return leading[pow];
			}
			long num = pow + 1L;
			if (useOverriden && overriddenNames != null && overriddenNames.ContainsKey(pow))
			{
				return overriddenNames[pow];
			}
			if (CustomNamingFunction != null)
			{
				if (leadingShiftInCustomNaming)
				{
					long shifted = pow - skip;
					return CustomNamingFunction((shifted < 0L) ? 0L : shifted);
				}
				return CustomNamingFunction(pow);
			}
			if (namingSystem == InfiniName.base26 || namingSystem == InfiniName.base26Capital || namingSystem == InfiniName.base26SingleStart || namingSystem == InfiniName.base26CapitalSingleStart)
			{
				char baseChar = ((namingSystem == InfiniName.base26 || namingSystem == InfiniName.base26SingleStart) ? 'a' : 'A');
				long n = num - skip;
				if (namingSystem == InfiniName.base26 || namingSystem == InfiniName.base26Capital)
				{
					n += 26L;
				}
				while (n >= 1L)
				{
					if (n % 26L != 0L)
					{
						text = ((char)((baseChar - 1) | (int)(n % 26L))).ToString() + text;
						n /= 26L;
					}
					else
					{
						text = ((char)(baseChar + 25)).ToString() + text;
						n = n / 26L - 1L;
					}
				}
			}
			else if (namingSystem == InfiniName.repeating || namingSystem == InfiniName.repeatingCapital || namingSystem == InfiniName.repeatingSingleStart || namingSystem == InfiniName.repeatingCapitalSingleStart)
			{
				long offset = num - (skip + 1L);
				if (offset < 0L)
				{
					offset = 0L;
				}
				char letterBase = ((namingSystem == InfiniName.repeating || namingSystem == InfiniName.repeatingSingleStart) ? 'a' : 'A');
				char letter = (char)(offset % 26L + letterBase);
				long count = (long)Math.Ceiling((double)(offset + 1L) / 26.0);
				if (namingSystem == InfiniName.repeating || namingSystem == InfiniName.repeatingCapital)
				{
					count++;
				}
				if (count > repeatingNameCap)
				{
					return letter.ToString() + count;
				}
				for (long i = 1L; i <= count; i++)
				{
					text += letter.ToString();
				}
			}
			return text;
		}

		public static long Name2Power(string name)
		{
			if (verbose && CustomNamingFunction != null)
			{
				Debug.LogWarning("Name to power conversion used with a custom Naming System in place. Converted based on according to: " + namingSystem);
			}
			if (name == "")
			{
				return 0L;
			}
			string lower = name.ToLower();
			for (int i = 0; i < leading.Length; i++)
			{
				if (lower == leading[i].ToLower())
				{
					return i;
				}
			}
			long result = leading.Length - 1;
			if (namingSystem == InfiniName.base26 || namingSystem == InfiniName.base26Capital || namingSystem == InfiniName.repeating || namingSystem == InfiniName.repeatingCapital)
			{
				if (lower.Length == 1)
				{
					return 0L;
				}
				result -= 26L;
			}
			if (namingSystem == InfiniName.base26 || namingSystem == InfiniName.base26Capital || namingSystem == InfiniName.base26SingleStart || namingSystem == InfiniName.base26CapitalSingleStart)
			{
				long mul = 1L;
				for (int j = lower.Length - 1; j >= 0; j--)
				{
					if (lower[j] < 'a' || lower[j] > 'z')
					{
						return 0L;
					}
					result += (lower[j] - 96L) * mul;
					mul *= 26L;
				}
			}
			if (namingSystem != InfiniName.repeating && namingSystem != InfiniName.repeatingCapital && namingSystem != InfiniName.repeatingSingleStart && namingSystem != InfiniName.repeatingCapitalSingleStart)
			{
				return result;
			}
			char first = lower[0];
			int len = lower.Length;
			if (len < 2)
			{
				return result + (first - 122) + 26 * len;
			}
			char current = first;
			for (int k = 1; k < len; k++)
			{
				current = lower[k];
				len = lower.Length;
				if (first != current)
				{
					break;
				}
			}
			if (first == current)
			{
				return result + (first - 122) + 26 * len;
			}
			if (long.TryParse(lower.Substring(1), out long parsed))
			{
				return result + (first - 122) + 26L * parsed;
			}
			return 0L;
		}
	}
}
