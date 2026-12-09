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
			return (FirearmProjectileType)(data & 31);
		}

		public static int SetProjectileType(int data, FirearmProjectileType type)
		{
			return (data & -32) | (int)(type & (FirearmProjectileType)31);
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
		public const float ProjectileScale = 0.30f;

		// AK47: ámbar, tiñe la textura de Experience sin borrar su forma.
		// Si quieres la textura de Experience tal cual, sin tinte, pon Color.White aquí.
		// Al agregar otra arma, agregar su color aquí en el mismo orden que el enum.
		public static Color[] m_projectileColors = new Color[]
{
	new Color(255, 176, 32), // AK47 - ámbar
	new Color(140, 225, 255), // M4 - celeste
	new Color(255, 120, 40), // SPAS12 - naranja
	new Color(130, 255, 100), // MAC10 - verde lima
	new Color(255, 80, 180), // UZI - rosado
	new Color(0, 220, 150), // FX05 - verde esmeralda
	new Color(255, 60, 60), // MINIGUN - rojo
	new Color(255, 210, 90), // IZH43 - amarillo escopeta
	new Color(255, 185, 20), // DESERTEAGLE - dorado
	new Color(185, 120, 255), // SNIPER - violeta
	new Color(80, 150, 255), // AUG - azul acero
	new Color(240, 245, 255), // P90 - blanco azulado
	new Color(205, 175, 120), // SCAR - tan FDE
	new Color(180, 120, 60), // REVOLVER - marrón madera
	new Color(120, 130, 150), // FAMAS - gris azulado
	new Color(45, 50, 60), // AA12 - carbón negro
	new Color(115, 125, 65), // M249 - verde oliva
	new Color(50, 85, 50), // G3 - verde oscuro alemán
	new Color(80, 85, 95), // MP5SD - gris oscuro silenciado
	new Color(0, 135, 70), // MENDOZA HM-3 - verde mexicano
	new Color(165, 65, 50), // GROZA - rojizo ruso
	new Color(255, 135, 15), // AK48 - ámbar oscuro
	new Color(255, 40, 100), // KA - rojo rosado asesino
	new Color(155, 115, 70), // BK43 - nogal, doble cañón DayZ
	new Color(255, 230, 140) // MASTER308 - champaña dorado, la última, .308 WIN DayZ
};

		public static float[] m_projectilePowers = new float[]
		{
	18f, // AK47 - 7.62x39mm
	15f, // M4 - 5.56x45mm
	2.5f, // SPAS12 - 12 gauge 00 Buckshot, POR PERDIGÓN
	5f, // MAC10 - .45 ACP / 9mm, ~500 J
	6f, // UZI - 9x19mm, ~550 J
	16f, // FX05 - 5.56x45mm, 1 828 J
	30f, // MINIGUN - 7.62x51mm, 3 469 J
	3f, // IZH43 - 12 gauge 00 Buckshot, POR PERDIGÓN
	17f, // DESERTEAGLE - .50 AE, 1 917 J
	31f, // SNIPER - .308 Win, 3 510 J
	15f, // AUG - 5.56x45mm, 1 760 J
	5f, // P90 - 5.7x28mm, 512 J
	15f, // SCAR-L - 5.56x45mm, 1 670 J
	8f, // REVOLVER - .357 Magnum, ~900 J
	15f, // FAMAS - 5.56x45mm, 1 712 J
	2.5f, // AA12 - 12 gauge 00 Buckshot, POR PERDIGÓN
	15f, // M249 - 5.56x45mm, 1 730 J
	27f, // G3 - 7.62x51mm, 3 042 J
	3f, // MP5SD - 9x19mm SD subsónica, 320 J
	6f, // MENDOZA HM-3 - 9x19mm, ~550 J
	18f, // GROZA - 7.62x39mm, ~2 000 J
	22f, // AK48 - daño superior al AK47
	25f, // KA - variante final del AK
	3f, // BK43 - 12ga 00 Buckshot DayZ, POR PERDIGÓN
	32f // MASTER308 - .308 WIN DayZ LAR / DMR, la más potente, 1f por encima de SNIPER y semiautomática
		};

		public static float[] m_sizes = new float[]
		{
	1f, // AK47
	1f, // M4
	1f, // SPAS12
	1f, // MAC10
	1f, // UZI
	1f, // FX05
	1f, // MINIGUN
	1f, // IZH43
	1f, // DESERTEAGLE
	1f, // SNIPER
	1f, // AUG
	1f, // P90
	1f, // SCAR
	1f, // REVOLVER
	1f, // FAMAS
	1f, // AA12
	1f, // M249
	1f, // G3
	1f, // MP5SD
	1f, // MENDOZA
	1f, // GROZA
	1f, // AK48
	1f, // KA
	1f, // BK43
	1f  // MASTER308
		};

		public enum FirearmProjectileType
		{
			AK47,
			M4,
			SPAS12,
			MAC10,
			UZI,
			FX05,
			MINIGUN,
			IZH43,
			DESERTEAGLE,
			SNIPER,
			AUG,
			P90,
			SCAR,
			REVOLVER,
			FAMAS,
			AA12,
			M249,
			G3,
			MP5SD,
			MENDOZA,
			GROZA,
			AK48,
			KA,
			BK43,
			MASTER308
		};

		// Igual que ExperienceBlock: Index y m_texture al final.
		public static int Index = 634;

		public Texture2D m_texture;
	}
}
