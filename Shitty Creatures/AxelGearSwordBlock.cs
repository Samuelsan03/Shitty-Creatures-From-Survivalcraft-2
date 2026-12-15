using Engine;

namespace Game
{
	/// <summary>
	///     Axel Gear's sword (Rocket Knight Adventures 1993 / Sparkster 1994 / Rocket Knight 2010).
	///     Crimson blade tint, matching Axel Gear's red armor in Rocket Knight 2010
	///     (in the 16-bit era his broad flame-bladed sword shows a light purple tint and a red gem).
	///     Index: vanilla blocks end at 299 - keep in sync with your BlocksData allocation.
	/// </summary>
	public class AxelGearSwordBlock : KnightSwordBlock
	{
		public AxelGearSwordBlock()
			: base(47, 63, KnightSwordBlock.SwordType.AxelGear, new Color((byte)225, (byte)75, (byte)60))
		{
		}

		public static int Index = 701;
	}
}
