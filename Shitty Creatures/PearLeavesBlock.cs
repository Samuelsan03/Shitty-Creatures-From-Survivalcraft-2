using Engine;
using Engine.Graphics;

namespace Game
{
	public class PearLeavesBlock : ShittySeasonalLeavesBlock
	{
		public PearLeavesBlock() : base(
			summer: new Color(90, 160, 55),
			autumn1: new Color(240, 200, 40),
			autumn2: new Color(230, 130, 30),
			spring: new Color(170, 255, 100),
			winter: new Color(225, 225, 225)
		)
		{
		}

		public static int Index = 591;

		public override int GetFaceTextureSlot(int face, int value)
		{
			return 5;
		}
	}
}
