using System;
using System.Collections.Generic;

namespace Game
{
	public class ShittyFruitSaplingBlock : ShittyTexturesFlat
	{
		public static int Index = 511;

		public static readonly string[] TexturePaths = new string[]
		{
			"Textures/alimentos/arbol joven manzano",
			"Textures/alimentos/arbol joven peral",
			"Textures/alimentos/arbol joven naranjo",
			"Textures/alimentos/arbol joven cerezo",
			"Textures/alimentos/arbol joven banano"
		};

		public ShittyFruitSaplingBlock() : base(TexturePaths)
		{
		}

		public override void Initialize()
		{
			base.Initialize();
			Index = BlockIndex;
		}

		public override IEnumerable<int> GetCreativeValues()
		{
			foreach (ShittyFruitSaplingType type in EnumUtils.GetEnumValues<ShittyFruitSaplingType>())
			{
				yield return Terrain.MakeBlockValue(BlockIndex, 0, (int)type);
			}
		}

		public override string GetDisplayName(SubsystemTerrain subsystemTerrain, int value)
		{
			return LanguageControl.Get("ShittyFruitSaplingBlock", Terrain.ExtractData(value));
		}

		public enum ShittyFruitSaplingType
		{
			Apple,
			Pear,
			Orange,
			Cherry,
			Banana
		}
	}
}
