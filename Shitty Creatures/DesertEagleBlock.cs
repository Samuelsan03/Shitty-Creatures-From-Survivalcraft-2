using System;
using System.Runtime.CompilerServices;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class DesertEagleBlock : Block
	{
		public override void Initialize()
		{
			Model model = ContentManager.Get<Model>("Models/Armas De Porqueria/deserteagle", null);
			Matrix boneAbsoluteTransform = BlockMesh.GetBoneAbsoluteTransform(model.FindMesh("deserteagle", true).ParentBone);
			this.m_standaloneBlockMesh.AppendModelMeshPart(model.FindMesh("deserteagle", true).MeshParts[0], boneAbsoluteTransform * Matrix.CreateTranslation(0f, -0.1f, 0f), false, false, true, false, Color.White);
			base.Initialize();
		}

		public override void GenerateTerrainVertices(BlockGeometryGenerator generator, TerrainGeometry geometry, int value, int x, int y, int z)
		{
			generator.GenerateShadedMeshVertices(this, x, y, z, this.m_standaloneBlockMesh, Color.White, null, null, geometry.SubsetOpaque);
		}

		public override void DrawBlock(PrimitivesRenderer3D primitivesRenderer, int value, Color color, float size, ref Matrix matrix, DrawBlockEnvironmentData environmentData)
		{
			BlocksManager.DrawMeshBlock(primitivesRenderer, this.m_standaloneBlockMesh, this.texture, color, 1.8f * size, ref matrix, environmentData);
		}

		public enum DesertEagleState
		{
			Empty,
			Loaded
		}

		public static DesertEagleState GetDesertEagleState(int data)
		{
			if (GetBulletNum(data) > 0)
			{
				return DesertEagleState.Loaded;
			}
			return (DesertEagleState)(data & 3);
		}

		public static int SetDesertEagleState(int data, DesertEagleState state)
		{
			return (data & -4) | ((int)state & 3);
		}

		// Antes 353, ahora Index = 619. Antes 8 balas, ahora 7 por .50 AE.
		public static int GetInitialValue()
		{
			return Terrain.MakeBlockValue(Index, 0, SetBulletNum(0, 7));
		}

		public static int GetBulletNum(int data)
		{
			return data >> 4 & 63;
		}

		public static int SetBulletNum(int data, int bulletCount)
		{
			bulletCount = MathUtils.Clamp(bulletCount, 0, 7);
			return (data & ~1008) | ((bulletCount & 63) << 4);
		}

		public const int Index = 619;
		private BlockMesh m_standaloneBlockMesh = new BlockMesh();
		public Texture2D texture = ContentManager.Get<Texture2D>("Textures/Armas De Mierda/deserteagle", null);
	}
}
