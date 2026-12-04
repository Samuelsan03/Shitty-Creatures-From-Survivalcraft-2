using Engine;
using Engine.Graphics;

namespace Game
{
	public class AppleLeavesBlock : ShittySeasonalLeavesBlock
	{
		public AppleLeavesBlock() : base(
			summer: new Color(78, 150, 58),
			autumn1: new Color(235, 125, 25),
			autumn2: new Color(200, 45, 35),
			spring: new Color(160, 255, 90),
			winter: new Color(225, 225, 225)
		)
		{
		}

		public static int Index = 510;

		public override int GetFaceTextureSlot(int face, int value)
		{
			return 2;
		}
	}
}
