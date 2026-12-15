using Engine;

namespace Game
{
	/// <summary>
	///     Sparkster's sword (Rocket Knight Adventures 1993 / Sparkster 1994 / Rocket Knight 2010).
	///     Steel blue blade tint, matching Sparkster's blue armor and blue energy attacks.
	///     Index: vanilla blocks end at 299 - keep in sync with your BlocksData allocation.
	/// </summary>
	public class SparksterSwordBlock : KnightSwordBlock
	{
		public SparksterSwordBlock()
			: base(47, 63, KnightSwordBlock.SwordType.Sparkster, new Color((byte)70, (byte)140, (byte)240))
		{
		}

		public static int Index = 700;
	}
}
