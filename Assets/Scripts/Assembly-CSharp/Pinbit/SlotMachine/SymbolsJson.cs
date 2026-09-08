using System.Collections.Generic;
using UnityEngine;

namespace Pinbit.SlotMachine
{
	public class SymbolsJson
	{
		[SerializeField]
		private List<SlotSymbol> lis;

		public string ToJson(List<SlotSymbol> symbols)
		{
			lis = symbols;
			return JsonUtility.ToJson(this);
		}

		public List<SlotSymbol> FromJson(string json)
		{
			return JsonUtility.FromJson<SymbolsJson>(json).lis;
		}
	}
}
