using System;
using System.Collections.Generic;
using Engine;
using Engine.Graphics;
using Game;

namespace Game
{
	public class ShittySeedsBlock : FlatBlock
	{
		public static int Index = 527;

		public override IEnumerable<int> GetCreativeValues()
		{
			foreach (int data in EnumUtils.GetEnumValues<ShittySeedType>())
			{
				yield return Terrain.MakeBlockValue(Index, 0, data);
			}
		}

		public override int GetFaceTextureSlot(int face, int value)
		{
			return 75;
		}

		public override BlockPlacementData GetPlacementValue(SubsystemTerrain subsystemTerrain, ComponentMiner componentMiner, int value, TerrainRaycastResult raycastResult)
		{
			BlockPlacementData result = default(BlockPlacementData);
			result.CellFace = raycastResult.CellFace;

			if (raycastResult.CellFace.Face == 4)
			{
				switch ((ShittySeedType)Terrain.ExtractData(value))
				{
					case ShittySeedType.Watermelon:
						result.Value = Terrain.MakeBlockValue(BlocksManager.GetBlockIndex("WatermelonBlock"), 0, BaseWatermelonBlock.SetSize(BaseWatermelonBlock.SetIsDead(0, false), 0));
						break;

					case ShittySeedType.Blueberry:
						{
							int belowValue = subsystemTerrain.Terrain.GetCellValue(
									raycastResult.CellFace.Point.X,
									raycastResult.CellFace.Point.Y,
									raycastResult.CellFace.Point.Z
							);
							int belowContents = Terrain.ExtractContents(belowValue);
							Block belowBlock = BlocksManager.Blocks[belowContents];

							// Igual que antes: apto para plantas O tierra rastrillada (168)
							bool canPlant = belowBlock.IsSuitableForPlants(belowValue, value) || belowContents == 168;

							if (canPlant)
							{
								Block blueberryBushBlock = BlocksManager.GetBlock("BlueberryBushBlock");
								if (blueberryBushBlock != null)
								{
									result.Value = Terrain.MakeBlockValue(
											blueberryBushBlock.BlockIndex,
											0,
											BlueberryBushBlock.SetIsSmall(0, true)
									);
								}
							}
							break;
						}
				}
			}

			return result;
		}

		public override void DrawBlock(PrimitivesRenderer3D primitivesRenderer, int value, Color color, float size, ref Matrix matrix, DrawBlockEnvironmentData environmentData)
		{
			switch ((ShittySeedType)Terrain.ExtractData(value))
			{
				case ShittySeedType.Watermelon:
					color *= new Color(40, 100, 40);
					break;
				case ShittySeedType.Blueberry:
					color *= new Color(100, 80, 130);
					break;
			}
			BlocksManager.DrawFlatOrImageExtrusionBlock(primitivesRenderer, value, size, ref matrix, null, color, false, environmentData);
		}

		public override string GetDisplayName(SubsystemTerrain subsystemTerrain, int value)
		{
			return LanguageControl.Get("ShittySeedsBlock", Terrain.ExtractData(value));
		}

		public enum ShittySeedType
		{
			Watermelon,
			Blueberry
		}
	}
}
