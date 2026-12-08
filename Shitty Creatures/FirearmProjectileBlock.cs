using System;
using System.Collections.Generic;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class FirearmProjectileBlock : Block
	{
		// Igual que ExperienceBlock
		public override void Initialize()
		{
			base.Initialize();
			this.m_texture = ContentManager.Get<Texture2D>("Textures/Experience");
			this.DisintegratesOnHit = true;
			this.IsStickable = false;
			this.AlignToVelocity = false;
		}

		public override bool GetAlignToVelocity(int value)
		{
			return false;
		}

		// Igual que ExperienceBlock: nunca se coloca en el mundo.
		public override void GenerateTerrainVertices(BlockGeometryGenerator generator, TerrainGeometry geometry, int value, int x, int y, int z)
		{
		}

		// Igual que ExperienceBlock
		public override int GetTextureSlotCount(int value)
		{
			return 1;
		}

		// Igual que ExperienceBlock
		public override int GetFaceTextureSlot(int face, int value)
		{
			return 0;
		}

		// Igual que ExperienceBlock, pero con textura visible + color + escala para que se vea.
		// ExperienceBlock usaba size * 0.18f = 0.3f * 0.18f = 0.054f, por eso no se veía.
		// Ahora: size * ProjectileScale * m_sizes = 0.3f * 1.5f * 1f = 0.45f, para todas las armas.
		public override void DrawBlock(PrimitivesRenderer3D primitivesRenderer, int value, Color color, float size, ref Matrix matrix, DrawBlockEnvironmentData environmentData)
		{
			FirearmProjectileType type = GetProjectileType(Terrain.ExtractData(value));
			int i = (int)type;
			float sizeForType = size * ProjectileScale * ((i >= 0 && i < m_sizes.Length) ? m_sizes[i] : 1f);
			Color projectileColor = (i >= 0 && i < m_projectileColors.Length) ? m_projectileColors[i] : Color.White;
			Color finalColor = projectileColor * color;
			BlocksManager.DrawFlatBlock(primitivesRenderer, value, sizeForType, ref matrix, this.m_texture, finalColor, true, environmentData);
		}

		public override float GetProjectilePower(int value)
		{
			int i = (int)GetProjectileType(Terrain.ExtractData(value));
			if (i < 0 || i >= m_projectilePowers.Length)
			{
				return 0f;
			}
			return m_projectilePowers[i];
		}

		public override float GetProjectileDamping(int value)
		{
			return 0.99f;
		}

		public override float GetProjectileSpeed(int value)
		{
			return 280f;
		}

		public override float GetProjectileStickProbability(int value)
		{
			return 0f;
		}

		// No se expone como bloque en el juego: sin nombre, sin creativo.
		public override string GetDisplayName(SubsystemTerrain subsystemTerrain, int value)
		{
			return string.Empty;
		}

		public override IEnumerable<int> GetCreativeValues()
		{
			return Array.Empty<int>();
		}

		public static FirearmProjectileType GetProjectileType(int data)
		{
			return (FirearmProjectileType)(data & 15);
		}

		public static int SetProjectileType(int data, FirearmProjectileType type)
		{
			return (data & -16) | (int)(type & (FirearmProjectileType)15);
		}

		public static Color GetProjectileColor(FirearmProjectileType type)
		{
			int i = (int)type;
			if (i < 0 || i >= m_projectileColors.Length)
			{
				return Color.White;
			}
			return m_projectileColors[i];
		}

		// Escala global para TODOS los proyectiles de armas de fuego.
		// Cambias solo esto y afecta a AK47 y a las que agregues después.
		// Si lo sigues viendo pequeño, súbelo a 2f. Si lo ves muy grande, bájalo a 1.2f.
		public const float ProjectileScale = 0.15f;

		// AK47: ámbar, tiñe la textura de Experience sin borrar su forma.
		// Si quieres la textura de Experience tal cual, sin tinte, pon Color.White aquí.
		// Al agregar otra arma, agregar su color aquí en el mismo orden que el enum.
		public static Color[] m_projectileColors = new Color[]
		{
			new Color(255, 176, 32)
		};

		public static float[] m_projectilePowers = new float[]
		{
			18f // AK47 - 7.62x39mm
		};

		public static float[] m_sizes = new float[]
		{
			1f // AK47 - deja que mande ProjectileScale
		};

		public enum FirearmProjectileType
		{
			AK47
		};

		// Igual que ExperienceBlock: Index y m_texture al final.
		public static int Index = 634;

		public Texture2D m_texture;
	}
}
