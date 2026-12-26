using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Charco morado del ritual.
	// Copia de WaterBlock cambiada a morado: mismo FluidBlock, mismo nivel maximo,
	// misma generacion de vertices de fluido y misma textura del agua tintada.
	// No es WaterBlock, asi que la cubeta original no lo recoge y el comportamiento
	// de fluidos original no lo extiende: se queda contenido en el centro del ritual.
	public class TumbasMoradasPoolBlock : FluidBlock
	{
		public TumbasMoradasPoolBlock() : base(TumbasMoradasPoolBlock.MaxLevel)
		{
			this.CanBeBuiltIntoFurniture = false;
		}

		public override void GenerateTerrainVertices(BlockGeometryGenerator generator, TerrainGeometry geometry, int value, int x, int y, int z)
		{
			Texture2D defaultTexture = this.GetDefaultTexture(value);
			Color sideColor = new Color(110, 40, 200, 255);
			Color topColor = new Color(170, 80, 255, 0);
			base.GenerateFluidTerrainVertices(generator, value, x, y, z, sideColor, topColor, (defaultTexture == null) ? geometry.TransparentSubsetsByFace : geometry.GetGeometry(defaultTexture).TransparentSubsetsByFace);
		}

		public override Color GetFurnitureColor(int value, SubsystemPalette subsystemPalette)
		{
			return new Color(110, 40, 200, 255);
		}

		public new static int MaxLevel = 7;
	}
}
