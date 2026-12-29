using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Copia de MagmaBlock, solo cambia la textura.
	public class TumbasMoradasPortalBlock : FluidBlock
	{
		private static Texture2D s_texture;

		public TumbasMoradasPortalBlock() : base(TumbasMoradasPortalBlock.MaxLevel)
		{
			this.CanBeBuiltIntoFurniture = true;
		}

		public override Texture2D GetDefaultTexture(int value)
		{
			if (s_texture == null)
			{
				s_texture = ContentManager.Get<Texture2D>("Textures/ShittyCreaturesTextures");
			}
			return s_texture;
		}

		public override int GetFaceTextureSlot(int face, int value)
		{
			return 15;
		}

		public override bool IsFaceTransparent(SubsystemTerrain subsystemTerrain, int face, int value)
		{
			return FluidBlock.GetIsTop(Terrain.ExtractData(value)) && face != 5;
		}

		public override void GenerateTerrainVertices(BlockGeometryGenerator generator, TerrainGeometry geometry, int value, int x, int y, int z)
		{
			Texture2D defaultTexture = this.GetDefaultTexture(value);
			base.GenerateFluidTerrainVertices(generator, value, x, y, z, new Color(170, 80, 255, 255), new Color(170, 80, 255, 255), (defaultTexture == null) ? geometry.OpaqueSubsetsByFace : geometry.GetGeometry(defaultTexture).OpaqueSubsetsByFace);
		}

		public override bool ShouldAvoid(int value)
		{
			return true;
		}

		public override bool ShouldAvoid(int value, ComponentPilot componentPilot)
		{
			return componentPilot.m_componentCreature.ComponentHealth.MagmaResilience != float.PositiveInfinity && base.ShouldAvoid(value, componentPilot);
		}

		public new static int MaxLevel = 4;
	}
}
