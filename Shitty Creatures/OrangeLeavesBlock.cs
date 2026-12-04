using Engine;
using Engine.Graphics;

namespace Game
{
	public class OrangeLeavesBlock : ShittySeasonalLeavesBlock
	{
		public OrangeLeavesBlock() : base(
			summer: new Color(60, 140, 50),
			autumn1: new Color(250, 140, 10),
			autumn2: new Color(200, 80, 20),
			spring: new Color(150, 255, 80),
			winter: new Color(225, 225, 225)
		)
		{
		}

		public static int Index = 585;

		public override int GetFaceTextureSlot(int face, int value)
		{
			return 8;
		}
	}
}
