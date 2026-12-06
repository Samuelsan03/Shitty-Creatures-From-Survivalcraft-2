
using Engine;
using Engine.Graphics;

namespace Game
{
	public class CherryLeavesBlock : ShittySeasonalLeavesBlock
	{
		public CherryLeavesBlock() : base(
			summer: new Color(255, 255, 255),
			autumn1: new Color(255, 172, 69),
			autumn2: new Color(232, 91, 120),
			spring: new Color(245, 166, 215),
			winter: new Color(197, 205, 227)
		)
		{
		}

		public static int Index = 532;

		public override int GetFaceTextureSlot(int face, int value)
		{
			return 11;
		}
	}
}
