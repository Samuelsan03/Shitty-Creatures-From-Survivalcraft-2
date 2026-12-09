using System;
using System.Runtime.CompilerServices;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class MinigunBlock : Block
	{
		public override void Initialize()
		{
			Model model = ContentManager.Get<Model>("Models/Armas De Porqueria/Ametralladora", null);
			Matrix boneAbsoluteTransform = BlockMesh.GetBoneAbsoluteTransform(model.FindMesh("Gun", true).ParentBone);
			this.m_standaloneBlockMesh.AppendModelMeshPart(model.FindMesh("Gun", true).MeshParts[0], boneAbsoluteTransform * Matrix.CreateTranslation(0f, -0.1f, 0f), false, false, true, false, Color.White);
			base.Initialize();
		}

		public override void GenerateTerrainVertices(BlockGeometryGenerator generator, TerrainGeometry geometry, int value, int x, int y, int z)
		{
			generator.GenerateShadedMeshVertices(this, x, y, z, this.m_standaloneBlockMesh, Color.White, null, null, geometry.SubsetOpaque);
		}

		public override void DrawBlock(PrimitivesRenderer3D primitivesRenderer, int value, Color color, float size, ref Matrix matrix, DrawBlockEnvironmentData environmentData)
		{
			BlocksManager.DrawMeshBlock(primitivesRenderer, this.m_standaloneBlockMesh, this.texture, color, 2.6f * size, ref matrix, environmentData);
		}

		public enum MinigunState
		{
			Empty,
			Loaded
		}

		public static MinigunState GetMinigunState(int data)
		{
			if (GetBulletNum(data) > 0)
			{
				return MinigunState.Loaded;
			}
			return (MinigunState)(data & 3);
		}

		public static int SetMinigunState(int data, MinigunState state)
		{
			return (data & -4) | ((int)state & 3);
		}

		public static int GetBulletNum(int data)
		{
			return data >> 4 & 127;
		}

		public static int SetBulletNum(int data, int bulletNum)
		{
			return (data & -2033) | ((bulletNum & 127) << 4);
		}

		public const int Index = 579;

		private BlockMesh m_standaloneBlockMesh = new BlockMesh();

		public Texture2D texture = ContentManager.Get<Texture2D>("Textures/Armas De Mierda/Ametralladora", null);
	}
}
