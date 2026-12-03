using System;
using System.Collections.Generic;
using Engine;
using Game;

namespace Game
{
	/// <summary>
	/// Generador de terreno personalizado que añade árboles frutales, arbustos de arándanos y sandías.
	/// </summary>
	public class ShittyTerrainContentsGenerator24 : TerrainContentsGenerator24
	{
		private Random m_fruitTreeRandom;
		private Random m_cropsRandom;

		public ShittyTerrainContentsGenerator24(SubsystemTerrain subsystemTerrain)
			: base(subsystemTerrain)
		{
			m_fruitTreeRandom = new Random(m_seed);
			m_cropsRandom = new Random(m_seed + 7777);
			this.ChunkGenerationStep4.Add(new ChunkGenerationStep(450, GenerateBlueberryBushes));
			this.ChunkGenerationStep4.Add(new ChunkGenerationStep(550, GenerateWatermelons));
		}

		private void GenerateBlueberryBushes(TerrainChunk chunk)
		{
			if (!TGExtras) return;

			// Obtener índice del bloque de arándanos usando typeof()
			int blueberryBlockIndex = BlocksManager.GetBlockIndex(typeof(BlueberryBushBlock), throwIfNotFound: false, mustBeInSameType: true);
			if (blueberryBlockIndex < 0) return; // Si no existe el bloque, salir

			int blueberryValue = Terrain.MakeBlockValue(blueberryBlockIndex);

			Random random = new Random(m_seed + chunk.Coords.X * 3943 + chunk.Coords.Y * 1991);

			int attempts = random.Int(0, 4);
			for (int attempt = 0; attempt < attempts; attempt++)
			{
				int x = random.Int(2, 13);
				int z = random.Int(2, 13);
				int temperature = chunk.GetTemperatureFast(x, z);
				int humidity = chunk.GetHumidityFast(x, z);

				// Condiciones: clima templado-húmedo (similar a arbustos reales)
				if (temperature < 4 || temperature > 12 || humidity < 5) continue;

				int y = chunk.CalculateTopmostCellHeight(x, z);
				if (y < 66) continue;

				int ground = chunk.GetCellContentsFast(x, y, z);
				// Solo sobre césped (2) o tierra (8)
				if (ground != 2 && ground != 8) continue;

				// Verificar espacio encima
				if (chunk.GetCellContentsFast(x, y + 1, z) != 0) continue;

				// Colocar el arbusto
				chunk.SetCellValueFast(x, y + 1, z, blueberryValue);
			}
		}

		private void GenerateWatermelons(TerrainChunk chunk)
		{
			if (!TGExtras) return;

			// Obtener índices de bloques usando typeof()
			int watermelonIndex = BlocksManager.GetBlockIndex(typeof(WatermelonBlock), throwIfNotFound: false, mustBeInSameType: true);
			int rottenWatermelonIndex = BlocksManager.GetBlockIndex(typeof(RottenWatermelonBlock), throwIfNotFound: false, mustBeInSameType: true);
			if (watermelonIndex < 0 && rottenWatermelonIndex < 0) return;

			Random random = new Random(m_seed + chunk.Coords.X * 3943 + chunk.Coords.Y * 1495);

			// Probabilidad global del 20% (igual que calabazas)
			if (!random.Bool(0.2f)) return;

			// Función auxiliar para intentar colocar una sandía de un tipo específico
			void TryPlaceWatermelon(bool isRotten, int maxAttempts = 8)
			{
				int blockIndex = isRotten ? rottenWatermelonIndex : watermelonIndex;
				if (blockIndex < 0) return;

				int data = BaseWatermelonBlock.SetSize(BaseWatermelonBlock.SetIsDead(0, false), 7);
				int value = Terrain.MakeBlockValue(blockIndex, 0, data);
				string tipo = isRotten ? "podrida" : "madura";

				for (int attempt = 0; attempt < maxAttempts; attempt++)
				{
					int x = random.Int(1, 14);
					int z = random.Int(1, 14);
					int temperature = chunk.GetTemperatureFast(x, z);
					int humidity = chunk.GetHumidityFast(x, z);

					if (humidity < 10 || temperature <= 6) continue;

					for (int offset = 0; offset < 5; offset++)
					{
						int x2 = Math.Clamp(x + random.Int(-1, 1), 0, 15);
						int z2 = Math.Clamp(z + random.Int(-1, 1), 0, 15);
						int y = chunk.CalculateTopmostCellHeight(x2, z2);
						if (y < 66 || y >= 255) continue;

						int ground = chunk.GetCellContentsFast(x2, y, z2);
						if (ground != 2 && ground != 8) continue;

						bool hasSpace = true;
						for (int dx = -1; dx <= 1; dx++)
						{
							for (int dz = -1; dz <= 1; dz++)
							{
								int checkX = x2 + dx;
								int checkZ = z2 + dz;
								if (checkX < 0 || checkX > 15 || checkZ < 0 || checkZ > 15)
								{
									hasSpace = false;
									break;
								}
								if (chunk.GetCellContentsFast(checkX, y + 1, checkZ) != 0)
								{
									hasSpace = false;
									break;
								}
							}
							if (!hasSpace) break;
						}
						if (!hasSpace) continue;

						chunk.SetCellValueFast(x2, y + 1, z2, value);

						int absX = chunk.Origin.X + x2;
						int absZ = chunk.Origin.Y + z2;
						int absY = y + 1;

						return;
					}
				}
			}

			// Bucle ÚNICO: intentar colocar 4 sandías, cada una decide su tipo al azar
			int totalSandias = 4; // Cambia este número para más o menos sandías
			float probPodrida = 0.3f; // 30% de que sea podrida

			for (int i = 0; i < totalSandias; i++)
			{
				bool isRotten = random.Bool(probPodrida);
				TryPlaceWatermelon(isRotten);
			}
		}

		// ==================== ÁRBOLES FRUTALES ====================
		public override void GenerateTrees(TerrainChunk chunk)
		{
			base.GenerateTrees(chunk);
			GenerateFruitTrees(chunk);
		}

		private void GenerateFruitTrees(TerrainChunk chunk)
		{
			// Asegurar que ShittyPlantsManager esté inicializado
			ShittyPlantsManager.EnsureInitialized();

			Terrain terrain = m_subsystemTerrain.Terrain;
			int chunkX = chunk.Coords.X;
			int chunkZ = chunk.Coords.Y;

			Random chunkRandom = new Random(m_seed + chunkX * 3943 + chunkZ * 1991);

			float forestDensity = CalculateForestDensity(chunkX * 16 + 8, chunkZ * 16 + 8);
			int attempts = Math.Max(2, (int)(3f * forestDensity));
			int planted = 0;
			List<Point2> plantedPositions = new List<Point2>();

			for (int attempt = 0; attempt < attempts * 8 && planted < attempts; attempt++)
			{
				int x = chunkX * 16 + chunkRandom.Int(2, 13);
				int z = chunkZ * 16 + chunkRandom.Int(2, 13);
				int y = terrain.CalculateTopmostCellHeight(x, z);

				if (y < 66) continue;

				int ground = terrain.GetCellContentsFast(x, y, z);
				if (ground != 2 && ground != 8) continue; // solo césped o tierra

				// Verificar espacio básico
				bool hasSpace = true;
				for (int dy = 0; dy < 8; dy++)
				{
					for (int dx = -2; dx <= 2; dx++)
					{
						for (int dz = -2; dz <= 2; dz++)
						{
							int c = terrain.GetCellContentsFast(x + dx, y + 1 + dy, z + dz);
							if (c != 0 && c != 18) // agua permitida, otros bloques no
							{
								hasSpace = false;
								break;
							}
						}
						if (!hasSpace) break;
					}
					if (!hasSpace) break;
				}
				if (!hasSpace) continue;

				// Separacion minima 4 bloques entre frutales de este chunk.
				// Sin esto, dos intentos aleatorios podian caer a 1-2 bloques y
				// las copas se pisaban (el hasSpace solo mira radio 2).
				bool tooClose = false;
				foreach (Point2 p in plantedPositions)
				{
					int dx = p.X - x;
					int dz = p.Y - z;
					if (dx * dx + dz * dz < 16) { tooClose = true; break; }
				}
				if (tooClose) continue;

				int realTemp = terrain.GetTemperature(x, z);
				int realHum = terrain.GetHumidity(x, z);

				// Solo usar temperatura base, sin ajuste de altura complicado
				// OJO: con x,z -> activa huertos (GroveBoost). Sin x,z, la
				// sobrecarga vieja pone GroveBoost = 1 y nunca hay huertos.
				ShittyTreeType? treeType = ShittyPlantsManager.GenerateRandomTreeType(
					chunkRandom, realTemp, realHum, y, x, z, 0.5f);

				if (treeType != null)
				{
					var brushes = ShittyPlantsManager.GetTreeBrushes(treeType.Value);
					if (brushes.Count > 0)
					{
						TerrainBrush brush = brushes[chunkRandom.Int(0, brushes.Count - 1)];
						brush.PaintFast(chunk, x, y + 1, z);
						chunk.AddBrushPaint(x, y + 1, z, brush);

						// --- AÑADIR FRUTOS ---
						float fruitDensity = ShittyPlantsManager.CalculateFruitDensity(
							treeType.Value, realTemp, realHum, y);
						ShittyPlantsManager.AttachFruitsToTreeFast(
							chunk, x, y + 1, z, brush, treeType.Value, chunkRandom, fruitDensity);

						plantedPositions.Add(new Point2(x, z));
						planted++;
					}
				}
			}
		}
	}
}
