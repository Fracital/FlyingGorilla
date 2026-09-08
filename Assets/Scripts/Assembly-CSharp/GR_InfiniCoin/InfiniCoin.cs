using System;
using UnityEngine;

namespace GR_InfiniCoin
{
	public class InfiniCoin
	{
		[SerializeField]
		private long kPow;

		[SerializeField]
		private long baseVal;

		private static int valuePrecisionLog1000;

		private static double valuePrecision;

		public bool isNaN { get; private set; }

		public long kPower => kPow;

		public double baseValue => (double)baseVal / valuePrecision;

		static InfiniCoin()
		{
			valuePrecisionLog1000 = 4;
			valuePrecision = 1000000000000.0;
		}

		public InfiniCoin()
		{
			isNaN = false;
		}

		public InfiniCoin(InfiniCoin copy)
		{
			isNaN = copy.isNaN;
			kPow = copy.kPow;
			baseVal = copy.baseVal;
		}

		public InfiniCoin(int i)
		{
			isNaN = false;
			Set((long)i);
		}

		public InfiniCoin(long l)
		{
			isNaN = false;
			Set(l);
		}

		public InfiniCoin(float f)
		{
			isNaN = false;
			Set((double)f);
		}

		public InfiniCoin(double d)
		{
			isNaN = false;
			Set(d);
		}

		public InfiniCoin(double baseValue, string name)
		{
			isNaN = false;
			baseVal = (long)Math.Round(valuePrecision * baseValue);
			if (ICConfig.CustomNamingFunction != null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Name to power conversion used with a custom naming system in place. Power of 1000 set to 0");
				}
			}
			else
			{
				kPow = ICConfig.Name2Power(name);
			}
			Recalculate();
		}

		public InfiniCoin(double baseValue, long kPower)
		{
			isNaN = false;
			baseVal = (long)Math.Round(valuePrecision * baseValue);
			kPow = kPower;
			Recalculate();
		}

		public InfiniCoin(float baseValue, long kPower)
			: this((double)baseValue, kPower)
		{
		}

		public static InfiniCoin NaN()
		{
			InfiniCoin infiniCoin = new InfiniCoin();
			infiniCoin.isNaN = true;
			infiniCoin.kPow = 0L;
			infiniCoin.baseVal = 0L;
			return infiniCoin;
		}

		public void makeNaN()
		{
			isNaN = true;
			kPow = 0L;
			baseVal = 0L;
		}

		// Every rounding site in the binary tie-breaks on the low bit, i.e. Math.Round's ToEven, not Mathf.Round.
		public void Recalculate()
		{
			double num = baseVal;
			while (num / valuePrecision >= 1000.0)
			{
				num /= 1000.0;
				kPow++;
			}
			while (num > 0.0 && num / valuePrecision < 1.0 && kPow > 0L)
			{
				num *= 1000.0;
				kPow--;
			}
			baseVal = (long)Math.Round(num);
			if (baseVal == 0L)
			{
				kPow = 0L;
			}
		}

		public void SetPowerByName(string name)
		{
			if (ICConfig.CustomNamingFunction != null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Name to power conversion used with a custom naming system in place. Disregarding.");
				}
				return;
			}
			kPow = ICConfig.Name2Power(name);
			Recalculate();
		}

		public void Set1000Power(long pow)
		{
			kPow = pow;
			Recalculate();
		}

		// Pre-normalizes the unscaled value with a strict >, while Recalculate tests the scaled value with >=.
		public void SetBaseValue(double value)
		{
			if (value > 1000.0)
			{
				do
				{
					value /= 1000.0;
					kPow++;
				}
				while (value > 1000.0);
			}
			baseVal = (long)Math.Round(value * valuePrecision);
			Recalculate();
		}

		public void SetBaseValue(float value)
		{
			SetBaseValue((double)value);
		}

		public void Set(double baseValue, long pow)
		{
			isNaN = false;
			baseVal = (long)Math.Round(valuePrecision * baseValue);
			kPow = pow;
			Recalculate();
		}

		public void Set(int i)
		{
			Set((long)i);
		}

		// v3.10: derives kPow from digit count and never calls Recalculate.
		public void Set(long l)
		{
			int digits = (l.ToString().Length - 1) / 3;
			kPow = (int)(float)digits;
			double num = l;
			for (int i = digits; i >= 1; i--)
			{
				num /= 1000.0;
			}
			baseVal = (long)Math.Round(num * valuePrecision);
		}

		public void Set(float f)
		{
			Set((double)f);
		}

		public void Set(double d)
		{
			double frac = d % 1.0;
			Set((long)d);
			baseVal += (long)Math.Round(frac * valuePrecision);
		}

		public string[] ToSplitString()
		{
			string[] array = ToString().Split(' ');
			if (array.Length != 2)
			{
				return new string[2] { array[0], "" };
			}
			return array;
		}

		public override string ToString()
		{
			return ToString(ICConfig.printPrecision);
		}

		public string ToString(int precision)
		{
			if (precision < 0)
			{
				precision = 0;
			}
			else if (precision >= 10)
			{
				precision = 9;
			}
			if (isNaN)
			{
				return "NaN";
			}
			string name = ICConfig.Name(kPow, true);
			bool omitName = name == "";
			double value;
			string format;
			if (kPow != 0L)
			{
				value = (double)(long)Math.Round((double)baseVal / (valuePrecision / ICConfig.printPadding)) / ICConfig.printPadding;
				format = "N" + precision;
			}
			else
			{
				value = (double)baseVal / valuePrecision;
				format = (ICConfig.printZerothAsInt ? "N0" : ("N" + precision));
			}
			string text = value.ToString(format);
			if (omitName)
			{
				return text;
			}
			return text + " " + name;
		}

		public static implicit operator InfiniCoin(int i)
		{
			return new InfiniCoin((long)i);
		}

		public static implicit operator InfiniCoin(long l)
		{
			return new InfiniCoin(l);
		}

		public static implicit operator InfiniCoin(double d)
		{
			return new InfiniCoin(d);
		}

		public static implicit operator InfiniCoin(float f)
		{
			return new InfiniCoin((double)f);
		}

		public static InfiniCoin operator +(InfiniCoin a, InfiniCoin b)
		{
			if (a.isNaN || b.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Addend cannot be NaN, result is NaN.");
				}
				return NaN();
			}
			InfiniCoin result = new InfiniCoin(a);
			if (result.kPow == b.kPow)
			{
				result.baseVal += b.baseVal;
				result.Recalculate();
				return result;
			}
			if (a.kPow - b.kPow > valuePrecisionLog1000)
			{
				result = new InfiniCoin(a);
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Operation is ineffective due to the power of 1000 difference.");
				}
				result.Recalculate();
				return result;
			}
			if (b.kPow - a.kPow > valuePrecisionLog1000)
			{
				result = new InfiniCoin(b);
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Operation is ineffective due to the power of 1000 difference.");
				}
				result.Recalculate();
				return result;
			}
			if (result.kPow > b.kPow)
			{
				double scaled = b.baseVal;
				long diff = result.kPow - b.kPow;
				for (long i = 1L; i <= diff; i++)
				{
					scaled /= 1000.0;
				}
				result.baseVal = (long)Math.Round(scaled) + result.baseVal;
				result.Recalculate();
				return result;
			}
			double scaledSelf = result.baseVal;
			long gap = b.kPow - result.kPow;
			for (long j = 1L; j <= gap; j++)
			{
				scaledSelf /= 1000.0;
			}
			result.baseVal = (long)Math.Round(scaledSelf) + b.baseVal;
			result.kPow = b.kPow;
			result.Recalculate();
			return result;
		}

		public static InfiniCoin operator +(InfiniCoin a, double b)
		{
			if (a.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Addend cannot be NaN, result is NaN.");
				}
				return NaN();
			}
			return a + new InfiniCoin(b);
		}

		public static InfiniCoin operator +(double a, InfiniCoin b)
		{
			if (b.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Addend cannot be NaN, result is NaN.");
				}
				return NaN();
			}
			return b + new InfiniCoin(a);
		}

		public static InfiniCoin operator ++(InfiniCoin ic)
		{
			ic.baseVal = (long)valuePrecision + ic.baseVal;
			ic.Recalculate();
			return ic;
		}

		public static InfiniCoin operator --(InfiniCoin ic)
		{
			long current = ic.baseVal;
			double step = valuePrecision;
			if (current <= (long)valuePrecision)
			{
				step = valuePrecision / 1000.0;
			}
			ic.baseVal = current - (long)step;
			ic.Recalculate();
			return ic;
		}

		public static InfiniCoin operator -(InfiniCoin a, InfiniCoin b)
		{
			if (a.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Minuend cannot be NaN, result is NaN.");
				}
				return NaN();
			}
			if (b.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Subtrahend cannot be NaN, result is NaN.");
				}
				return NaN();
			}
			InfiniCoin result = new InfiniCoin(a);
			long diff = result.kPow - b.kPow;
			if (result.kPow == b.kPow)
			{
				long d = result.baseVal - b.baseVal;
				// v3.10: negative results are clamped to zero rather than going negative.
				result.baseVal = d & ~(d >> 63);
				result.Recalculate();
				return result;
			}
			if (diff > valuePrecisionLog1000)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Operation is ineffective due to the power of 1000 difference.");
				}
				result.Recalculate();
				return result;
			}
			if (diff <= 0L)
			{
				result.kPow = 0L;
				result.baseVal = 0L;
				result.Recalculate();
				return result;
			}
			double scaled = b.baseVal;
			if (diff >= 1L && b.baseVal >= 1L)
			{
				long i = 1L;
				do
				{
					scaled /= 1000.0;
					if (i >= diff)
					{
						break;
					}
					i++;
				}
				while (scaled > 0.0);
			}
			long r = result.baseVal - (long)Math.Round(scaled);
			result.baseVal = r & ~(r >> 63);
			result.Recalculate();
			return result;
		}

		public static InfiniCoin operator -(InfiniCoin a, double b)
		{
			if (a.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Minuend cannot be NaN, result is NaN.");
				}
				return NaN();
			}
			return a - new InfiniCoin(b);
		}

		public static InfiniCoin operator *(InfiniCoin a, InfiniCoin b)
		{
			if (a.isNaN)
			{
				return NaN();
			}
			if (b.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Factor cannot be NaN, result is NaN.");
				}
				return NaN();
			}
			InfiniCoin result = new InfiniCoin(a);
			result.baseVal = (long)Math.Round((double)b.baseVal / valuePrecision * (double)result.baseVal);
			result.kPow += b.kPow;
			result.Recalculate();
			return result;
		}

		public static InfiniCoin operator *(InfiniCoin a, double b)
		{
			if (a.isNaN || double.IsNaN(b))
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Factor cannot be NaN, result is NaN.");
				}
				return NaN();
			}
			InfiniCoin result = new InfiniCoin(a);
			if (b >= 1000.0)
			{
				do
				{
					b /= 1000.0;
					result.kPow++;
				}
				while (b >= 1000.0);
			}
			if (b <= 0.001)
			{
				do
				{
					b *= 1000.0;
					result.kPow--;
				}
				while (b <= 0.001);
			}
			result.baseVal = (long)Math.Round(b * (double)result.baseVal);
			result.Recalculate();
			return result;
		}

		public static InfiniCoin operator *(double a, InfiniCoin b)
		{
			return b * a;
		}

		public static InfiniCoin operator /(InfiniCoin a, InfiniCoin b)
		{
			if (a.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Dividend cannot be 0 or NaN, result is NaN.");
				}
				return NaN();
			}
			if (b.baseVal == 0L || b.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Divisor cannot be 0 or NaN, result is NaN.");
				}
				return NaN();
			}
			InfiniCoin result = new InfiniCoin(a);
			if (b.kPow > a.kPow)
			{
				result.kPow = 0L;
				result.baseVal = 0L;
				result.Recalculate();
				return result;
			}
			result.baseVal = (long)Math.Round((double)result.baseVal / ((double)b.baseVal / valuePrecision));
			result.kPow -= b.kPow;
			result.Recalculate();
			return result;
		}

		public static InfiniCoin operator /(InfiniCoin a, double b)
		{
			if (a.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Dividend cannot be 0 or NaN, result is NaN.");
				}
				return NaN();
			}
			if (b == 0.0 || double.IsNaN(b))
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Divisor cannot be 0 or NaN, result is NaN.");
				}
				return NaN();
			}
			InfiniCoin result = new InfiniCoin(a);
			if (b <= 0.001)
			{
				do
				{
					b *= 1000.0;
					result.kPow++;
				}
				while (b <= 0.001);
			}
			if (b >= 1000.0)
			{
				do
				{
					b /= 1000.0;
					result.kPow--;
				}
				while (b >= 1000.0);
			}
			result.baseVal = (long)Math.Round((double)result.baseVal / b);
			result.Recalculate();
			return result;
		}

		public bool Equivalent(InfiniCoin a)
		{
			if ((object)a == null)
			{
				return false;
			}
			if (a.isNaN || isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be NaN.");
				}
				return false;
			}
			return a.ToString() == ToString();
		}

		public static bool operator ==(InfiniCoin a, InfiniCoin b)
		{
			if ((object)a == null && (object)b == null)
			{
				return true;
			}
			if (((object)b == null) != ((object)a == null))
			{
				return false;
			}
			if (a.isNaN || b.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be NaN.");
				}
				return false;
			}
			if ((a.baseVal | b.baseVal) == 0L)
			{
				return true;
			}
			if (a.baseVal != b.baseVal)
			{
				return false;
			}
			return a.kPow == b.kPow;
		}

		// v3.10: unlike op_Equality this has no both-zero shortcut, so 0 != 0 across different kPow.
		public static bool operator !=(InfiniCoin a, InfiniCoin b)
		{
			if ((object)a == null && (object)b == null)
			{
				return false;
			}
			if (((object)b == null) != ((object)a == null))
			{
				return true;
			}
			if (a.isNaN || b.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be NaN.");
				}
				return false;
			}
			if (a.baseVal != b.baseVal)
			{
				return true;
			}
			return a.kPow != b.kPow;
		}

		public static bool operator ==(InfiniCoin a, int b)
		{
			if ((object)a == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			return a == new InfiniCoin((long)b);
		}

		// v3.10: the int overload delegates to op_Equality, so "!=" against an int behaves as "==".
		public static bool operator !=(InfiniCoin a, int b)
		{
			if ((object)a == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			return a == new InfiniCoin((long)b);
		}

		public static bool operator ==(InfiniCoin a, double b)
		{
			if ((object)a == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			return a == new InfiniCoin(b);
		}

		public static bool operator !=(InfiniCoin a, double b)
		{
			if ((object)a == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			return a != new InfiniCoin(b);
		}

		public static bool operator <(InfiniCoin a, InfiniCoin b)
		{
			if ((object)a == null || (object)b == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			if (a.isNaN || b.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be NaN.");
				}
				return false;
			}
			if (a.baseVal == 0L && b.baseVal == 0L)
			{
				return false;
			}
			if (a.kPow == b.kPow)
			{
				return a.baseVal < b.baseVal;
			}
			return a.kPow < b.kPow;
		}

		public static bool operator >(InfiniCoin a, InfiniCoin b)
		{
			if ((object)a == null || (object)b == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			if (a.isNaN || b.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be NaN.");
				}
				return false;
			}
			if (a.baseVal == 0L && b.baseVal == 0L)
			{
				return false;
			}
			if (a.kPow == b.kPow)
			{
				return a.baseVal > b.baseVal;
			}
			return a.kPow > b.kPow;
		}

		// v3.10: the int overload delegates to op_Equality, so "<" against an int behaves as "==".
		public static bool operator <(InfiniCoin a, int b)
		{
			if ((object)a == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			return a == new InfiniCoin((long)b);
		}

		public static bool operator >(InfiniCoin a, int b)
		{
			if ((object)a == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			return a > new InfiniCoin((long)b);
		}

		public static bool operator <(InfiniCoin a, double b)
		{
			if ((object)a == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			return a < new InfiniCoin(b);
		}

		public static bool operator >(InfiniCoin a, double b)
		{
			if ((object)a == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			return a > new InfiniCoin(b);
		}

		// v3.10: all four OrEqual operators forward to the strict comparison, so "<=" behaves as "<".
		public static bool operator <=(InfiniCoin a, InfiniCoin b)
		{
			if ((object)a == null || (object)b == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			if (a.isNaN || b.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be NaN.");
				}
				return false;
			}
			return a < b;
		}

		// v3.10: forwards to the strict comparison, so ">=" behaves as ">".
		public static bool operator >=(InfiniCoin a, InfiniCoin b)
		{
			if ((object)a == null || (object)b == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			if (a.isNaN || b.isNaN)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be NaN.");
				}
				return false;
			}
			return a > b;
		}

		public static bool operator <=(InfiniCoin a, int b)
		{
			if ((object)a == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			return a < b;
		}

		public static bool operator >=(InfiniCoin a, int b)
		{
			if ((object)a == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			return a > b;
		}

		public static bool operator <=(InfiniCoin a, double b)
		{
			if ((object)a == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			return a < b;
		}

		public static bool operator >=(InfiniCoin a, double b)
		{
			if ((object)a == null)
			{
				if (ICConfig.verbose)
				{
					Debug.LogWarning("Values cannot be null.");
				}
				return false;
			}
			return a > b;
		}

		public override bool Equals(object obj)
		{
			if (obj == null || GetType() != obj.GetType())
			{
				return false;
			}
			InfiniCoin other = (InfiniCoin)obj;
			if ((object)other == null)
			{
				return false;
			}
			if ((object)this == (object)other)
			{
				return true;
			}
			return GetHashCode() == other.GetHashCode() && baseVal.Equals(other.baseVal) && kPow.Equals(other.kPow) && isNaN.Equals(other.isNaN);
		}

		public bool Equals(InfiniCoin other)
		{
			if ((object)other == null)
			{
				return false;
			}
			if ((object)this == (object)other)
			{
				return true;
			}
			return GetHashCode() == other.GetHashCode() && baseVal.Equals(other.baseVal) && kPow.Equals(other.kPow) && isNaN.Equals(other.isNaN);
		}

		// v3.10: identity hash, not value based.
		public override int GetHashCode()
		{
			return base.GetHashCode();
		}
	}
}
