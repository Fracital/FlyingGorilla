namespace EasyMobile
{
	public class BannerAdSize
	{
		public static readonly BannerAdSize Banner;

		public static readonly BannerAdSize MediumRectangle;

		public static readonly BannerAdSize IABBanner;

		public static readonly BannerAdSize Leaderboard;

		public static readonly BannerAdSize SmartBanner;

		public bool IsSmartBanner { get; private set; }

		public int Width { get; private set; }

		public int Height { get; private set; }

		public BannerAdSize(int width, int height)
		{
		}

		private BannerAdSize(bool isSmartBanner)
		{
		}

		public override bool Equals(object obj)
		{
			return false;
		}

		public static bool operator ==(BannerAdSize a, BannerAdSize b)
		{
			return false;
		}

		public static bool operator !=(BannerAdSize a, BannerAdSize b)
		{
			return false;
		}

		public override int GetHashCode()
		{
			return 0;
		}
	}
}
