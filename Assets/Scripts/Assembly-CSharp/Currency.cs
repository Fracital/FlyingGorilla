using GR_InfiniCoin;
using UnityEngine;

public class Currency
{
	private InfiniCoin value;

	private string saveName;

	public InfiniCoinUnityEvent OnEarn = new InfiniCoinUnityEvent();

	public InfiniCoinUnityEvent OnConsumed = new InfiniCoinUnityEvent();

	public InfiniCoin Value
	{
		get
		{
			return value;
		}
		set
		{
			this.value = value;
			Save();
		}
	}

	public static implicit operator InfiniCoin(Currency cur)
	{
		return cur.Value;
	}

	public Currency(string saveName, float defaultValue = 0f)
	{
		this.saveName = saveName;
		float baseValue = PlayerPrefs.GetFloat(saveName, defaultValue);
		string name = PlayerPrefs.GetString(saveName + "kPower", "");
		value = new InfiniCoin(baseValue, name);
	}

	private void Save()
	{
		PlayerPrefs.SetFloat(saveName, (float)value.baseValue);
		PlayerPrefs.SetString(saveName + "kPower", value.ToSplitString()[1]);
	}

	public string ToReadableString()
	{
		return Value.ToString();
	}

	public void Earn(InfiniCoin val)
	{
		Value = Value + val;
		OnEarn.Invoke(val);
	}

	public void Consume(InfiniCoin val)
	{
		Value = Value - val;
		OnConsumed.Invoke(val);
	}

	public void SetAuthoritative(InfiniCoin next)
	{
		if (next == null) return;
		InfiniCoin previous = value;
		value = next;
		Save();
		if (previous == null || previous == next) return;
		if (previous < next) OnEarn.Invoke(next - previous);
		else if (previous > next) OnConsumed.Invoke(previous - next);
	}

	public static string MakeReadable(InfiniCoin value)
	{
		return value.ToString();
	}

	public static InfiniCoin Pow(float f, float p)
	{
		float log = Mathf.Log(f, 1000f) * p;
		int kPower = (int)log;
		return new InfiniCoin(Mathf.Pow(1000f, log - (float)kPower), (long)kPower);
	}

	public static float Log1000(InfiniCoin val)
	{
		return Mathf.Log((float)val.baseValue, 1000f) + (float)val.kPower;
	}
}
