using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;
using XmlUtilities;

namespace Game
{
	public class GenerationShittyCreaturesLoader : ModLoader
	{
		private SubsystemBanditInvasion m_subsystemBanditInvasion;

		private bool m_isTumbasMoradasWorld;

		private static int s_tumbasMoradasSeed;
		private static float s_tumbasMoradasZoneOffsetX;
		private static float s_tumbasMoradasZoneOffsetZ;

		public override void __ModInitialize()
		{
			ModsManager.RegisterHook("InitializeCreatureTypes", this);
			ModsManager.RegisterHook("OnProjectLoaded", this);
			ModsManager.RegisterHook("ChangeSkyColor", this);
			ModsManager.RegisterHook("ViewFogColor", this);
		}

		public override void OnProjectLoaded(Project project)
		{
			ShittyPlantsManager.Initialize();

			m_subsystemBanditInvasion = project.FindSubsystem<SubsystemBanditInvasion>(true);

			SubsystemTerrain terrainSubsystem = project.FindSubsystem<SubsystemTerrain>(true);
			if (terrainSubsystem != null)
			{
				SubsystemGameInfo gameInfo = project.FindSubsystem<SubsystemGameInfo>(true);
				TerrainGenerationMode mode = gameInfo.WorldSettings.TerrainGenerationMode;
				this.m_isTumbasMoradasWorld = gameInfo.DirectoryName.EndsWith(SubsystemTumbasMoradasPortalBehavior.TumbasMoradasFolderName);

				// La semilla guardada en el Project.xml de esta carpeta manda:
				// carpeta existente, mismas zonas; carpeta recreada, zonas nuevas.
				s_tumbasMoradasSeed = gameInfo.WorldSeed;
				Random zoneRandom = new Random(s_tumbasMoradasSeed + 777);
				s_tumbasMoradasZoneOffsetX = zoneRandom.Float(-3000f, 3000f);
				s_tumbasMoradasZoneOffsetZ = zoneRandom.Float(-3000f, 3000f);

				if (mode != TerrainGenerationMode.FlatContinent && mode != TerrainGenerationMode.FlatIsland)
				{
					terrainSubsystem.TerrainContentsGenerator = this.m_isTumbasMoradasWorld
						? (ITerrainContentsGenerator)new TumbasMoradasTerrainContentsGenerator(terrainSubsystem)
						: new ShittyTerrainContentsGenerator24(terrainSubsystem);
				}
			}
		}

		public override Color ChangeSkyColor(Color color, Vector3 direction, float timeOfDay, int temperature)
		{
			if (this.m_isTumbasMoradasWorld)
			{
				// Degradado: horizonte violeta claro, cenit morado oscuro.
				// En la hora del susurro todo baja un tono.
				float t = MathUtils.Saturate(direction.Y * 0.5f + 0.5f);
				bool whisper = SubsystemTumbasMoradasPortalBehavior.WhisperActive;
				int horizonR = whisper ? 52 : 96;
				int horizonG = whisper ? 22 : 44;
				int horizonB = whisper ? 84 : 140;
				int zenithR = whisper ? 18 : 38;
				int zenithG = whisper ? 6 : 14;
				int zenithB = whisper ? 38 : 72;
				return new Color(
					(int)MathUtils.Lerp(horizonR, zenithR, t),
					(int)MathUtils.Lerp(horizonG, zenithG, t),
					(int)MathUtils.Lerp(horizonB, zenithB, t));
			}
			return color;
		}

		public override void ViewFogColor(float viewUnderWaterDepth, float viewUnderMagmaDepth, ref Color color)
		{
			if (this.m_isTumbasMoradasWorld && viewUnderWaterDepth <= 0f && viewUnderMagmaDepth <= 0f)
			{
				color = SubsystemTumbasMoradasPortalBehavior.WhisperActive
					? new Color(34, 14, 58)
					: new Color(58, 24, 96);
			}
		}

		// Zonas por manchas: 0 marmol (entrada), 1 arcilla (cementerio),
		// 2 basalto (zona dura). El ruido decide la mancha segun la posicion
		// y la semilla de esta carpeta de tumbas.
		public static float GetTumbasMoradasZoneNoise(float x, float z)
		{
			return SimplexNoise.OctavedNoise(x + s_tumbasMoradasZoneOffsetX, z + s_tumbasMoradasZoneOffsetZ, 0.004f, 3, 2f, 0.5f, false);
		}

		public static int GetTumbasMoradasZone(int x, int z)
		{
			float noise = GetTumbasMoradasZoneNoise(x, z);
			if (noise < 0.38f)
			{
				return 1;
			}
			if (noise > 0.62f)
			{
				return 2;
			}
			return 0;
		}

		// Relieve segun la mancha: arcilla hundida, marmol neutro,
		// basalto elevado. La transicion sigue al ruido, sin acantilado
		// justo en el borde de la zona.
		public static float GetTumbasMoradasHeightOffset(float x, float z)
		{
			float noise = GetTumbasMoradasZoneNoise(x, z);
			if (noise < 0.38f)
			{
				float t = MathUtils.Saturate((0.38f - noise) / 0.14f);
				t = t * t * (3f - 2f * t);
				return -3.5f * t;
			}
			if (noise > 0.62f)
			{
				float t = MathUtils.Saturate((noise - 0.62f) / 0.14f);
				t = t * t * (3f - 2f * t);
				return 7f * t;
			}
			return 0f;
		}


		public static void GenerateTumbasMoradasBiome(TerrainChunk chunk)
		{
			int marbleIndex = BlocksManager.GetBlockIndex<MarbleBlock>(false, false);
			int basaltIndex = BlocksManager.GetBlockIndex<BasaltBlock>(false, false);
			int clayIndex = BlocksManager.GetBlockIndex<ClayBlock>(false, false);
			int graniteIndex = BlocksManager.GetBlockIndex<GraniteBlock>(false, false);
			int sandstoneIndex = BlocksManager.GetBlockIndex<SandstoneBlock>(false, false);
			int cobblestoneIndex = BlocksManager.GetBlockIndex<CobblestoneBlock>(false, false);
			int gravestoneIndex = BlocksManager.GetBlockIndex<GravestoneBlock>(false, false);
			int poolIndex = BlocksManager.GetBlockIndex<TumbasMoradasPoolBlock>(false, false);

			int purpleMarble = Terrain.MakeBlockValue(marbleIndex, 0, 21);
			int purpleBasalt = Terrain.MakeBlockValue(basaltIndex, 0, 21);
			int purpleClay = Terrain.MakeBlockValue(clayIndex, 0, 21);

			// Semilla de decoracion por chunk.
			Random random = new Random(
				(int)MathUtils.Hash(
					(uint)(s_tumbasMoradasSeed
					+ 10323 * chunk.Coords.X
					+ 104729 * chunk.Coords.Y
					+ 777)
				)
			);

			int[,] topHeights = new int[16, 16];

			// PRIMERA PASADA: SUPERFICIES Y DECORACION

			for (int i = 0; i < 16; i++)
			{
				for (int j = 0; j < 16; j++)
				{
					chunk.SetTemperatureFast(i, j, 10);
					chunk.SetHumidityFast(i, j, 6);

					topHeights[i, j] = -1;

					int topY = -1;

					for (int y = 254; y >= 1; y--)
					{
						int value = chunk.GetCellValueFast(i, y, j);
						int contents = Terrain.ExtractContents(value);

						if (contents == 0)
							continue;

						Block block = BlocksManager.Blocks[contents];

						if (block is WaterBlock || block is MagmaBlock)
						{
							chunk.SetCellValueFast(i, y, j, 0);
							continue;
						}

						bool ground =
							contents == 1 ||
							contents == 4 ||
							contents == GrassBlock.Index ||
							contents == DirtBlock.Index ||
							contents == SandBlock.Index ||
							contents == GravelBlock.Index ||
							contents == clayIndex ||
							contents == graniteIndex ||
							contents == sandstoneIndex ||
							contents == cobblestoneIndex ||
							contents == marbleIndex ||
							contents == basaltIndex ||
							block is SnowBlock ||
							block is IceBlock;

						if (ground)
						{
							topY = y;
							break;
						}

						chunk.SetCellValueFast(i, y, j, 0);
					}

					if (topY < 1)
						continue;

					topHeights[i, j] = topY;

					int worldX = chunk.Origin.X + i;
					int worldZ = chunk.Origin.Y + j;

					int topContents = Terrain.ExtractContents(
						chunk.GetCellValueFast(i, topY, j)
					);

					bool softSurface =
						topContents == GrassBlock.Index ||
						topContents == DirtBlock.Index ||
						topContents == SandBlock.Index ||
						topContents == GravelBlock.Index ||
						topContents == clayIndex ||
						topContents == 4;

					bool hardSurface =
						topContents == cobblestoneIndex ||
						topContents == graniteIndex ||
						topContents == sandstoneIndex ||
						topContents == marbleIndex ||
						topContents == basaltIndex;

					bool snowOrIce =
						BlocksManager.Blocks[topContents] is SnowBlock ||
						BlocksManager.Blocks[topContents] is IceBlock;

					int zone = GetTumbasMoradasZone(worldX, worldZ);

					int zoneSurface = zone == 1
						? purpleClay
						: zone == 2
							? purpleBasalt
							: purpleMarble;

					// Vetas naturales en superficies duras.
					bool vein = hardSurface &&
						SimplexNoise.OctavedNoise(
							worldX - s_tumbasMoradasZoneOffsetZ,
							worldZ + s_tumbasMoradasZoneOffsetX,
							0.08f,
							2,
							2f,
							0.5f,
							false
						) > 0.74f;

					if (softSurface || snowOrIce || (hardSurface && !vein))
					{
						chunk.SetCellValueFast(i, topY, j, zoneSurface);
					}

					bool canDecorate =
						softSurface || snowOrIce || hardSurface;

					// Pintar las capas inferiores de tierra.
					for (int y = topY - 1; y >= topY - 2 && y >= 1; y--)
					{
						int contents = Terrain.ExtractContents(
							chunk.GetCellValueFast(i, y, j)
						);

						if (
							contents == DirtBlock.Index ||
							contents == SandBlock.Index ||
							contents == GravelBlock.Index ||
							contents == clayIndex
						)
						{
							chunk.SetCellValueFast(i, y, j, zoneSurface);
						}
					}

					// Generacion de lapidas.
					if (
						canDecorate &&
						topY + 1 < 255 &&
						Terrain.ExtractContents(
							chunk.GetCellValueFast(i, topY + 1, j)
						) == 0 &&
						random.Float(0f, 1f) < (zone == 1 ? 0.045f : 0.018f)
					)
					{
						int data = GravestoneBlock.SetVariant(
							GravestoneBlock.SetRotation(0, random.Int(0, 1)),
							random.Int(0, 7)
						);

						chunk.SetCellValueFast(
							i,
							topY + 1,
							j,
							Terrain.MakeBlockValue(gravestoneIndex, 0, data)
						);
					}
					// Generacion de pilares.
					else if (
						canDecorate &&
						topY + 3 < 255 &&
						Terrain.ExtractContents(
							chunk.GetCellValueFast(i, topY + 1, j)
						) == 0 &&
						random.Float(0f, 1f) < (zone == 2 ? 0.008f : 0.003f)
					)
					{
						int pillarHeight = zone == 2
							? random.Int(3, 5)
							: random.Int(2, 3);

						for (int y = topY + 1; y <= topY + pillarHeight; y++)
						{
							chunk.SetCellValueFast(i, y, j, zoneSurface);
						}
					}
					// Charco natural: solo en arcilla, sin marco, no teleporta
					// porque el ritual exige su estructura completa.
					else if (
						zone == 1 &&
						canDecorate &&
						random.Float(0f, 1f) < 0.004f
					)
					{
						chunk.SetCellValueFast(
							i,
							topY,
							j,
							Terrain.MakeBlockValue(poolIndex)
						);
					}
				}
			}

			// SEGUNDA PASADA: TODO BLOQUE EXPUESTO
			// Superficie, acantilado, techo y suelo de cavidad y cara del
			// borde del chunk. Lo que no es terreno y esta expuesto se borra,
			// salvo las lapidas de decoracion.
			for (int i = 0; i < 16; i++)
			{
				for (int j = 0; j < 16; j++)
				{
					int zone = GetTumbasMoradasZone(chunk.Origin.X + i, chunk.Origin.Y + j);
					int zoneSurface = zone == 1 ? purpleClay : zone == 2 ? purpleBasalt : purpleMarble;
					for (int y = 1; y <= 254; y++)
					{
						if (y == topHeights[i, j])
						{
							continue;
						}
						int contents = Terrain.ExtractContents(chunk.GetCellValueFast(i, y, j));
						if (contents == 0 || contents == 1)
						{
							continue;
						}
						Block block = BlocksManager.Blocks[contents];
						if (block is WaterBlock || block is MagmaBlock)
						{
							chunk.SetCellValueFast(i, y, j, 0);
							continue;
						}
						bool exposed = IsTumbasMoradasOpenCell(chunk, i - 1, y, j)
							|| IsTumbasMoradasOpenCell(chunk, i + 1, y, j)
							|| IsTumbasMoradasOpenCell(chunk, i, y - 1, j)
							|| IsTumbasMoradasOpenCell(chunk, i, y + 1, j)
							|| IsTumbasMoradasOpenCell(chunk, i, y, j - 1)
							|| IsTumbasMoradasOpenCell(chunk, i, y, j + 1);
						if (!exposed)
						{
							continue;
						}
						bool paintable = contents == 4
							|| contents == GrassBlock.Index || contents == DirtBlock.Index
							|| contents == SandBlock.Index || contents == GravelBlock.Index
							|| contents == clayIndex || contents == graniteIndex
							|| contents == sandstoneIndex || contents == cobblestoneIndex
							|| contents == marbleIndex || contents == basaltIndex
							|| block is SnowBlock || block is IceBlock;
						if (!paintable)
						{
							if (contents != gravestoneIndex)
							{
								chunk.SetCellValueFast(i, y, j, 0);
							}
							continue;
						}
						bool hard = contents == graniteIndex || contents == sandstoneIndex
							|| contents == cobblestoneIndex || contents == marbleIndex || contents == basaltIndex;
						bool vein = hard && SimplexNoise.OctavedNoise(chunk.Origin.X + i - s_tumbasMoradasZoneOffsetZ, y, chunk.Origin.Y + j + s_tumbasMoradasZoneOffsetX, 0.08f, 2, 2f, 0.5f, false) > 0.74f;
						if (!vein)
						{
							chunk.SetCellValueFast(i, y, j, zoneSurface);
						}
					}
				}
			}

			// ESTRUCTURA: UNA SOLA LLAMADA POR CHUNK

			GenerateTumbasMoradasStructure(chunk, topHeights);
		}


		public override void InitializeCreatureTypes(SubsystemCreatureSpawn subsystemCreatureSpawn, List<SubsystemCreatureSpawn.CreatureType> creatureTypes)
		{
			SubsystemTime time = subsystemCreatureSpawn.Project.FindSubsystem<SubsystemTime>(true);
			SubsystemTimeOfDay timeOfDay = subsystemCreatureSpawn.Project.FindSubsystem<SubsystemTimeOfDay>(true);
			SubsystemGameInfo gameInfo = subsystemCreatureSpawn.Project.FindSubsystem<SubsystemGameInfo>(true);
			if (gameInfo.DirectoryName.EndsWith(SubsystemTumbasMoradasPortalBehavior.TumbasMoradasFolderName))
			{
				creatureTypes.Clear();
				return;
			}
			SubsystemSky sky = subsystemCreatureSpawn.Project.FindSubsystem<SubsystemSky>(true);
			SubsystemSeasons seasons = subsystemCreatureSpawn.Project.FindSubsystem<SubsystemSeasons>(true);
			SubsystemTerrain terrain = subsystemCreatureSpawn.Project.FindSubsystem<SubsystemTerrain>(true);
			Season currentSeason = seasons.Season;

			// ==========================================
			// VALIDACIÓN DE SPAWN DE PIRATAS (COSTAS)
			// ==========================================

			// Lista de bloques donde SÍ pueden aparecer los piratas.
			// Agrega o elimina bloques de aquí según lo indicado:
			int[] validSpawnBlocks = new int[]
{
	GrassBlock.Index,
	DirtBlock.Index,
	SandBlock.Index,
	GravelBlock.Index
};

			Func<Point3, bool> isValidSpawnGround = delegate (Point3 point)
			{
				if (point.Y <= 1 || point.Y >= 254)
					return false;

				int cellValueGround = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetCellValueFast(point.X, point.Y - 1, point.Z);
				int groundBlock = Terrain.ExtractContents(cellValueGround);

				bool allowed = false;
				for (int i = 0; i < validSpawnBlocks.Length; i++)
				{
					if (groundBlock == validSpawnBlocks[i])
					{
						allowed = true;
						break;
					}
				}
				if (!allowed)
					return false;

				int cellValueBody = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetCellValueFast(point.X, point.Y, point.Z);
				int cellValueHead = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetCellValueFast(point.X, point.Y + 1, point.Z);
				Block blockBody = BlocksManager.Blocks[Terrain.ExtractContents(cellValueBody)];
				Block blockHead = BlocksManager.Blocks[Terrain.ExtractContents(cellValueHead)];
				if (blockBody.IsCollidable_(cellValueBody) || blockBody is WaterBlock)
					return false;
				if (blockHead.IsCollidable_(cellValueHead) || blockHead is WaterBlock)
					return false;

				return true;
			};

			Func<Point3, bool> isValidGround = isValidSpawnGround;
			Func<Point3, bool> isValidPirateGround = isValidSpawnGround;

			Func<Point3, bool> isNearCoast = delegate (Point3 point)
			{
				float shoreDistance = subsystemCreatureSpawn.m_subsystemTerrain.TerrainContentsGenerator.CalculateOceanShoreDistance((float)point.X, (float)point.Z);
				return shoreDistance >= -5f && shoreDistance <= 15f;
			};

			Func<Point3, bool> isValidPirateSpawnPoint = delegate (Point3 point)
			{
				return isNearCoast(point) && isValidSpawnGround(point);
			};

			Func<SubsystemCreatureSpawn, SubsystemCreatureSpawn.CreatureType, Point3, string, int> spawnGroup = delegate (SubsystemCreatureSpawn spawnSys, SubsystemCreatureSpawn.CreatureType ct, Point3 point, string templateName)
			{
				if (!isValidPirateSpawnPoint(point))
					return 0;
				int count = spawnSys.m_random.Int(0, 1) == 0 ? 3 : 5;
				return spawnSys.SpawnCreatures(ct, templateName, point, count).Count;
			};

			Func<SubsystemCreatureSpawn.CreatureType, Point3, string, int> spawnBanditWithMode = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point, string templateName)
			{
				int topHeight = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTopHeight(point.X, point.Z);
				Point3 correctedPoint = new Point3(point.X, topHeight, point.Z);
				if (!isValidSpawnGround(correctedPoint))
					return 0;
				List<Entity> entities = subsystemCreatureSpawn.SpawnCreatures(ct, templateName, correctedPoint, 1);
				if (entities.Count > 0 && m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive)
				{
					Entity entity = entities[0];
					var banditChase = entity.FindComponent<ComponentBanditChaseBehavior>();
					if (banditChase != null)
					{
						banditChase.IsDrugTraffickerMode = true;
					}
				}
				return entities.Count;
			};

			Func<SubsystemCreatureSpawn.CreatureType, Point3, string, int> spawnBandit = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point, string templateName)
			{
				int topHeight = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTopHeight(point.X, point.Z);
				Point3 correctedPoint = new Point3(point.X, topHeight, point.Z);
				if (!isValidSpawnGround(correctedPoint))
					return 0;
				return subsystemCreatureSpawn.SpawnCreatures(ct, templateName, correctedPoint, 1).Count;
			};

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("PirataNormal", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (sky.SkyLightIntensity < 0.4f) return 0f;
					if (timeOfDay.CalculateDay(gameInfo.TotalElapsedGameTime) < 5.0) return 0f;
					return isValidPirateSpawnPoint(point) ? 2.5f : 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (!isValidPirateSpawnPoint(point)) return 0; // doble verificación
					return spawnGroup(subsystemCreatureSpawn, ct, point, "PirataNormal");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("PirataElite", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (sky.SkyLightIntensity < 0.4f) return 0f;
					if (timeOfDay.CalculateDay(gameInfo.TotalElapsedGameTime) < 15.0) return 0f;
					return isValidPirateSpawnPoint(point) ? 2.5f : 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (!isValidPirateSpawnPoint(point)) return 0;
					return spawnGroup(subsystemCreatureSpawn, ct, point, "PirataElite");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("PirataHostilComerciante", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (sky.SkyLightIntensity < 0.4f) return 0f;
					if (timeOfDay.CalculateDay(gameInfo.TotalElapsedGameTime) < 35.0) return 0f;
					return isValidPirateSpawnPoint(point) ? 2.5f : 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (!isValidPirateSpawnPoint(point)) return 0;
					return subsystemCreatureSpawn.SpawnCreatures(ct, "PirataHostilComerciante", point, 1).Count;
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("CapitanPirata", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (sky.SkyLightIntensity < 0.4f) return 0f;
					if (timeOfDay.CalculateDay(gameInfo.TotalElapsedGameTime) < 55.0) return 0f;
					return isValidPirateSpawnPoint(point) ? 2.5f : 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (!isValidPirateSpawnPoint(point)) return 0;
					return subsystemCreatureSpawn.SpawnCreatures(ct, "CapitanPirata", point, 1).Count;
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Rayman", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (sky.SkyLightIntensity < 0.4f) return 0f;
					float mountainFactor = subsystemCreatureSpawn.m_subsystemTerrain.TerrainContentsGenerator.CalculateMountainRangeFactor((float)point.X, (float)point.Z);
					int topHeight = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTopHeight(point.X, point.Z);
					bool nearTop = (point.Y >= topHeight - 5);
					if (mountainFactor >= 0.95f && topHeight >= 120 && nearTop)
						return 5000f;
					else
						return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					int topHeight = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTopHeight(point.X, point.Z);
					Point3 correctedPoint = new Point3(point.X, topHeight, point.Z);
					return subsystemCreatureSpawn.SpawnCreatures(ct, "Rayman", correctedPoint, 1).Count;
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("SonicTheHedgehog", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (sky.SkyLightIntensity < 0.4f) return 0f;
					Season currentSeason = subsystemCreatureSpawn.m_subsystemSeasons.Season;
					if (currentSeason != Season.Spring && currentSeason != Season.Summer)
						return 0f;
					int blockUnder = Terrain.ExtractContents(subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetCellValueFast(point.X, point.Y - 1, point.Z));
					if (blockUnder != GrassBlock.Index && blockUnder != DirtBlock.Index && blockUnder != SandBlock.Index && blockUnder != GravelBlock.Index)
						return 0f;
					int topHeight = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTopHeight(point.X, point.Z);
					if (point.Y < topHeight - 2) return 0f;
					return 2.5f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					int topHeight = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTopHeight(point.X, point.Z);
					Point3 correctedPoint = new Point3(point.X, topHeight, point.Z);
					if (!isValidSpawnGround(correctedPoint))
						return 0;
					return subsystemCreatureSpawn.SpawnCreatures(ct, "SonicTheHedgehog", correctedPoint, 1).Count;
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("MilesTailsPrower", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (sky.SkyLightIntensity < 0.4f) return 0f;
					double totalDays = timeOfDay.CalculateDay(gameInfo.TotalElapsedGameTime);
					if (totalDays < 2.0) return 0f;
					int blockUnder = Terrain.ExtractContents(subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetCellValueFast(point.X, point.Y - 1, point.Z));
					if (blockUnder != GrassBlock.Index && blockUnder != DirtBlock.Index && blockUnder != SandBlock.Index && blockUnder != GravelBlock.Index)
						return 0f;
					int topHeight = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTopHeight(point.X, point.Z);
					if (point.Y < topHeight - 2) return 0f;
					bool sonicNearby = false;
					Vector3 center = new Vector3(point.X, point.Y, point.Z);
					var bodiesSubsystem = subsystemCreatureSpawn.m_subsystemBodies;
					DynamicArray<ComponentBody> bodies = new DynamicArray<ComponentBody>();
					bodiesSubsystem.FindBodiesAroundPoint(new Vector2(center.X, center.Z), 8f, bodies);
					for (int i = 0; i < bodies.Count; i++)
					{
						ComponentBody body = bodies.Array[i];
						if (body?.Entity != null && Vector3.DistanceSquared(center, body.Position) <= 64f)
						{
							ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
							if (creature != null && creature.Entity.ValuesDictionary?.DatabaseObject?.Name == "SonicTheHedgehog")
							{
								sonicNearby = true;
								break;
							}
						}
					}
					return sonicNearby ? 15f : 1.5f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					int topHeight = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTopHeight(point.X, point.Z);
					Point3 correctedPoint = new Point3(point.X, topHeight, point.Z);
					if (!isValidSpawnGround(correctedPoint))
						return 0;
					return subsystemCreatureSpawn.SpawnCreatures(ct, "MilesTailsPrower", correctedPoint, 1).Count;
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("KnucklesTheEchidna", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (sky.SkyLightIntensity < 0.4f) return 0f;
					Season currentSeason = subsystemCreatureSpawn.m_subsystemSeasons.Season;
					if (currentSeason != Season.Winter) return 0f;
					float mountainFactor = subsystemCreatureSpawn.m_subsystemTerrain.TerrainContentsGenerator.CalculateMountainRangeFactor((float)point.X, (float)point.Z);
					int topHeight = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTopHeight(point.X, point.Z);
					bool nearTop = (point.Y >= topHeight - 5);
					if (mountainFactor >= 0.95f && topHeight >= 120 && nearTop)
						return 5000f;
					else
						return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					int topHeight = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTopHeight(point.X, point.Z);
					Point3 correctedPoint = new Point3(point.X, topHeight, point.Z);
					return subsystemCreatureSpawn.SpawnCreatures(ct, "KnucklesTheEchidna", correctedPoint, 1).Count;
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("FangTheSniper", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (sky.SkyLightIntensity < 0.4f) return 0f;
					int humidity = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetHumidity(point.X, point.Z);
					int temperature = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTemperature(point.X, point.Z);
					int blockUnder = Terrain.ExtractContents(subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetCellValueFast(point.X, point.Y - 1, point.Z));
					if (humidity >= 8 || temperature <= 8)
						return 0f;
					if (blockUnder != GrassBlock.Index && blockUnder != DirtBlock.Index && blockUnder != SandBlock.Index && blockUnder != GravelBlock.Index)
						return 0f;
					float shoreDistance = subsystemCreatureSpawn.m_subsystemTerrain.TerrainContentsGenerator.CalculateOceanShoreDistance((float)point.X, (float)point.Z);
					if (shoreDistance <= 20f) return 0f;
					int topHeight = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTopHeight(point.X, point.Z);
					if (point.Y < topHeight - 2) return 0f;
					return 2.5f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					int topHeight = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTopHeight(point.X, point.Z);
					Point3 correctedPoint = new Point3(point.X, topHeight, point.Z);
					if (!isValidSpawnGround(correctedPoint))
						return 0;
					return subsystemCreatureSpawn.SpawnCreatures(ct, "FangTheSniper", correctedPoint, 1).Count;
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("InfiniteTheJackal", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (sky.SkyLightIntensity >= 0.1f) return 0f;
					int humidity = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetHumidity(point.X, point.Z);
					int temperature = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTemperature(point.X, point.Z);
					int blockUnder = Terrain.ExtractContents(subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetCellValueFast(point.X, point.Y - 1, point.Z));
					if (humidity >= 8 || temperature <= 8)
						return 0f;
					if (blockUnder != GrassBlock.Index && blockUnder != DirtBlock.Index && blockUnder != SandBlock.Index && blockUnder != GravelBlock.Index)
						return 0f;
					float shoreDistance = subsystemCreatureSpawn.m_subsystemTerrain.TerrainContentsGenerator.CalculateOceanShoreDistance((float)point.X, (float)point.Z);
					if (shoreDistance <= 20f) return 0f;
					int topHeight = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTopHeight(point.X, point.Z);
					if (point.Y < topHeight - 2) return 0f;
					return 2.5f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					int topHeight = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetTopHeight(point.X, point.Z);
					Point3 correctedPoint = new Point3(point.X, topHeight, point.Z);
					if (!isValidSpawnGround(correctedPoint))
						return 0;
					return subsystemCreatureSpawn.SpawnCreatures(ct, "InfiniteTheJackal", correctedPoint, 1).Count;
				}
			});

			// ==========================================
			// BANDIDOS CON APARICIÓN NORMAL (DÍA Y NOCHE)
			// ==========================================
			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit7", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (sky.SkyLightIntensity < 0.4f) return 0f;
					if (isValidGround(point))
						return 0.25f; // Probabilidad normal
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBandit(ct, point, "Bandit7");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit11", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (sky.SkyLightIntensity < 0.4f) return 0f;
					if (isValidGround(point))
						return 0.25f; // Probabilidad normal
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBandit(ct, point, "Bandit11");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit12", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (sky.SkyLightIntensity < 0.4f) return 0f;
					if (isValidGround(point))
						return 0.25f; // Probabilidad normal
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBandit(ct, point, "Bandit12");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit17", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (sky.SkyLightIntensity < 0.4f) return 0f;
					if (isValidGround(point))
						return 0.25f; // Probabilidad normal
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBandit(ct, point, "Bandit17");
				}
			});

			// VENDEDOR DE ARMAS (Aparición normal diurna)
			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("FirearmsDealer", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (sky.SkyLightIntensity < 0.4f) return 0f;
					if (isValidGround(point))
						return 0.05f; // Muy raro, aparición normal
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBandit(ct, point, "FirearmsDealer");
				}
			});

			// ==========================================
			// BANDIDOS DE LA INVASIÓN (SOLO DE NOCHE Y SI HAY GUERRA)
			// Respetan las probabilidades del XML
			// ==========================================
			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit1", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive)
					{
						if (isValidGround(point))
							return m_subsystemBanditInvasion.GetBanditProbability("Bandit1");
					}
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBanditWithMode(ct, point, "Bandit1");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit2", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive)
					{
						if (isValidGround(point))
							return m_subsystemBanditInvasion.GetBanditProbability("Bandit2");
					}
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBanditWithMode(ct, point, "Bandit2");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit3", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive)
					{
						if (isValidGround(point))
							return m_subsystemBanditInvasion.GetBanditProbability("Bandit3");
					}
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBanditWithMode(ct, point, "Bandit3");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit4", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive)
					{
						if (isValidGround(point))
							return m_subsystemBanditInvasion.GetBanditProbability("Bandit4");
					}
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBanditWithMode(ct, point, "Bandit4");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit5", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive)
					{
						if (isValidGround(point))
							return m_subsystemBanditInvasion.GetBanditProbability("Bandit5");
					}
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBanditWithMode(ct, point, "Bandit5");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit6", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive)
					{
						if (isValidGround(point))
							return m_subsystemBanditInvasion.GetBanditProbability("Bandit6");
					}
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBanditWithMode(ct, point, "Bandit6");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit8", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive)
					{
						if (isValidGround(point))
							return m_subsystemBanditInvasion.GetBanditProbability("Bandit8");
					}
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBanditWithMode(ct, point, "Bandit8");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit9", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive)
					{
						if (isValidGround(point))
							return m_subsystemBanditInvasion.GetBanditProbability("Bandit9");
					}
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBanditWithMode(ct, point, "Bandit9");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit10", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive)
					{
						if (isValidGround(point))
							return m_subsystemBanditInvasion.GetBanditProbability("Bandit10");
					}
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBanditWithMode(ct, point, "Bandit10");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit13", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive)
					{
						if (isValidGround(point))
							return m_subsystemBanditInvasion.GetBanditProbability("Bandit13");
					}
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBanditWithMode(ct, point, "Bandit13");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit14", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive)
					{
						if (isValidGround(point))
							return m_subsystemBanditInvasion.GetBanditProbability("Bandit14");
					}
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBanditWithMode(ct, point, "Bandit14");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit15", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive)
					{
						if (isValidGround(point))
							return m_subsystemBanditInvasion.GetBanditProbability("Bandit15");
					}
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBanditWithMode(ct, point, "Bandit15");
				}
			});

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("Bandit16", SpawnLocationType.Surface, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive)
					{
						if (isValidGround(point))
							return m_subsystemBanditInvasion.GetBanditProbability("Bandit16");
					}
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return spawnBanditWithMode(ct, point, "Bandit16");
				}
			});

			// ==========================================
			// CRIATURAS DE CUEVA Y AGUA
			// ==========================================
			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("CaveSpider", SpawnLocationType.Cave, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (!ShittyCreaturesSettingsManager.SpiderSpawnEnabled)
						return 0f;
					int cellValue = subsystemCreatureSpawn.m_subsystemTerrain.Terrain.GetCellValueFast(point.X, point.Y - 1, point.Z);
					int contents = Terrain.ExtractContents(cellValue);
					if (contents == GrassBlock.Index || contents == DirtBlock.Index || contents == SandBlock.Index || contents == GravelBlock.Index)
					{
						return 1.0f;
					}
					return 0f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					return subsystemCreatureSpawn.SpawnCreatures(ct, "InfectedSpider", point, 1).Count;
				}
			});

			// ==========================================
			// AQUATIC INFECTED - SOLO AGUA
			// ==========================================
			Func<Point3, bool> isValidAquaticPoint = delegate (Point3 point)
			{
				if (point.Y <= 3 || point.Y >= 253)
					return false;

				int cellAtPoint = terrain.Terrain.GetCellValueFast(point.X, point.Y, point.Z);
				if (!(BlocksManager.Blocks[Terrain.ExtractContents(cellAtPoint)] is WaterBlock))
					return false;

				int cellAbove = terrain.Terrain.GetCellValueFast(point.X, point.Y + 1, point.Z);
				Block blockAbove = BlocksManager.Blocks[Terrain.ExtractContents(cellAbove)];
				if (blockAbove.IsCollidable_(cellAbove))
					return false;

				int depth = 0;
				for (int y = point.Y; y > point.Y - 4 && y > 1; y--)
				{
					int cell = terrain.Terrain.GetCellValueFast(point.X, y, point.Z);
					if (BlocksManager.Blocks[Terrain.ExtractContents(cell)] is WaterBlock)
						depth++;
					else
						break;
				}
				if (depth < 2)
					return false;

				return true;
			};

			creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType("AquaticInfected", SpawnLocationType.Water, true, false)
			{
				SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (timeOfDay.CalculateDay(gameInfo.TotalElapsedGameTime) < 5.0)
						return 0f;

					if (!isValidAquaticPoint(point))
						return 0f;

					return 0.25f;
				},
				SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
				{
					if (!isValidAquaticPoint(point))
						return 0;
					return subsystemCreatureSpawn.SpawnCreatures(ct, "AquaticInfected", point, 1).Count;
				}
			});

			// ==========================================
			// CRIATURAS DE LA NOCHE VERDE
			// ==========================================
			string[] greenNightCreatures = new string[]
{
	"InfectedBird", "InfectedNormal1", "InfectedNormal2",
	"InfectedFly1", "InfectedFreezer", "FrozenGhost",
	"InfectedFast1", "InfectedFast2", "InfectedMuscle1", "InfectedMuscle2",
	"PoisonousInfected1", "PoisonousInfected2", "InfectedFly2",
	"Boomer1", "InfectedHyena", "InfectedWolf",
	"Boomer2", "PredatoryChameleon", "InfectedWerewolf", "InfectedFly3",
	"Boomer3", "PoisonousGhost", "Charger1",
	"GhostFast", "Charger2",
	"GhostNormal", "GhostBoomer1", "InfectedWildboar",
	"GhostBoomer2", "InfectedBear",
	"GhostBoomer3", "GhostCharger"
};

			foreach (string creatureName in greenNightCreatures)
			{
				bool isFlying = creatureName == "InfectedFly1" || creatureName == "InfectedFly2" || creatureName == "InfectedFly3" || creatureName == "InfectedBird";

				creatureTypes.Add(new SubsystemCreatureSpawn.CreatureType(creatureName, SpawnLocationType.Surface, false, true)
				{
					SpawnSuitabilityFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
					{
						SubsystemGreenNightSky greenNight = subsystemCreatureSpawn.Project.FindSubsystem<SubsystemGreenNightSky>(true);
						if (greenNight == null || !greenNight.IsGreenNightActive)
							return 0f;
						if (sky.SkyLightIntensity >= 0.1f)
							return 0f;

						if (isFlying)
						{
							int surfaceHeight = terrain.Terrain.GetTopHeight(point.X, point.Z);
							int groundAtSurface = Terrain.ExtractContents(terrain.Terrain.GetCellValueFast(point.X, surfaceHeight - 1, point.Z));
							if (groundAtSurface != GrassBlock.Index && groundAtSurface != DirtBlock.Index && groundAtSurface != SandBlock.Index && groundAtSurface != GravelBlock.Index)
								return 0f;
							int airY = surfaceHeight + 20 + subsystemCreatureSpawn.m_random.Int(0, 30);
							if (airY >= 10 && airY <= 255)
								return 1.0f;
							return 0f;
						}

						if (point.Y <= 3 || point.Y >= 253)
							return 0f;

						int cellBelow = terrain.Terrain.GetCellValueFast(point.X, point.Y - 1, point.Z);
						int cellCurrent = terrain.Terrain.GetCellValueFast(point.X, point.Y, point.Z);
						int cellAbove = terrain.Terrain.GetCellValueFast(point.X, point.Y + 1, point.Z);

						Block blockBelow = BlocksManager.Blocks[Terrain.ExtractContents(cellBelow)];
						Block blockCurrent = BlocksManager.Blocks[Terrain.ExtractContents(cellCurrent)];
						Block blockAbove = BlocksManager.Blocks[Terrain.ExtractContents(cellAbove)];

						bool belowSolid = (blockBelow.IsCollidable_(cellBelow) || blockBelow is WaterBlock);
						bool currentEmpty = (!blockCurrent.IsCollidable_(cellCurrent) && !(blockCurrent is WaterBlock));
						bool aboveEmpty = (!blockAbove.IsCollidable_(cellAbove) && !(blockAbove is WaterBlock));

						if (!belowSolid || !currentEmpty || !aboveEmpty)
							return 0f;

						int belowContents = Terrain.ExtractContents(cellBelow);
						if (belowContents != GrassBlock.Index && belowContents != DirtBlock.Index && belowContents != SandBlock.Index && belowContents != GravelBlock.Index)
							return 0f;

						int groundHeight = terrain.Terrain.GetTopHeight(point.X, point.Z);
						if (point.Y > groundHeight + 2)
							return 0f;

						return 1.0f;
					},
					SpawnFunction = delegate (SubsystemCreatureSpawn.CreatureType ct, Point3 point)
					{
						return subsystemCreatureSpawn.SpawnCreatures(ct, creatureName, point, 1).Count;
					}
				});
			}
		}

		private static void SetTumbasMoradasStructureCell(TerrainChunk chunk, int x, int y, int z, int value)
		{
			if (x < 0 || x > 15 || z < 0 || z > 15 || y < 1 || y > 254)
			{
				return;
			}
			chunk.SetCellValueFast(x, y, z, value);
		}

		private static int MakeTumbasMoradasGravestone(int gravestoneIndex, Random random)
		{
			int data = GravestoneBlock.SetVariant(GravestoneBlock.SetRotation(0, random.Int(0, 1)), random.Int(0, 7));
			return Terrain.MakeBlockValue(gravestoneIndex, 0, data);
		}

		// Estructura de la zona, contenida en el chunk: mausoleo en marmol,
		// cripta en arcilla, altar en basalto. Se cancela en pendiente
		// fuerte, con agua o cruzando a otra zona.
		private static void GenerateTumbasMoradasStructure(TerrainChunk chunk, int[,] topHeights)
		{
			Random structureRandom = new Random((int)MathUtils.Hash((uint)(s_tumbasMoradasSeed + 31337 * chunk.Coords.X + 65599 * chunk.Coords.Y + 4242)));
			if (structureRandom.Float(0f, 1f) >= 0.09f)
			{
				return;
			}
			int centerI = structureRandom.Int(4, 11);
			int centerJ = structureRandom.Int(4, 11);
			int baseY = topHeights[centerI, centerJ];
			if (baseY < 12 || baseY > 242)
			{
				return;
			}
			int zone = GetTumbasMoradasZone(chunk.Origin.X + centerI, chunk.Origin.Y + centerJ);
			int minY = baseY;
			int maxY = baseY;
			for (int dx = -3; dx <= 3; dx++)
			{
				for (int dz = -3; dz <= 3; dz++)
				{
					int height = topHeights[centerI + dx, centerJ + dz];
					if (height < 0)
					{
						return;
					}
					if (height < minY)
					{
						minY = height;
					}
					if (height > maxY)
					{
						maxY = height;
					}
					if (GetTumbasMoradasZone(chunk.Origin.X + centerI + dx, chunk.Origin.Y + centerJ + dz) != zone)
					{
						return;
					}
				}
			}
			if (maxY - minY > 6)
			{
				return;
			}

			int marbleIndex = BlocksManager.GetBlockIndex<MarbleBlock>(false, false);
			int basaltIndex = BlocksManager.GetBlockIndex<BasaltBlock>(false, false);
			int clayIndex = BlocksManager.GetBlockIndex<ClayBlock>(false, false);
			int gravestoneIndex = BlocksManager.GetBlockIndex<GravestoneBlock>(false, false);
			int poolIndex = BlocksManager.GetBlockIndex<TumbasMoradasPoolBlock>(false, false);
			int purpleMarble = Terrain.MakeBlockValue(marbleIndex, 0, 21);
			int purpleBasalt = Terrain.MakeBlockValue(basaltIndex, 0, 21);
			int purpleClay = Terrain.MakeBlockValue(clayIndex, 0, 21);
			int zoneSurface = zone == 1 ? purpleClay : zone == 2 ? purpleBasalt : purpleMarble;

			// Piso plano a la altura del centro, aire libre encima y
			// cimiento hacia abajo donde el terreno cae.
			for (int dx = -3; dx <= 3; dx++)
			{
				for (int dz = -3; dz <= 3; dz++)
				{
					int x = centerI + dx;
					int z = centerJ + dz;
					SetTumbasMoradasStructureCell(chunk, x, baseY, z, zoneSurface);
					for (int y = baseY + 1; y <= baseY + 7; y++)
					{
						SetTumbasMoradasStructureCell(chunk, x, y, z, 0);
					}
					for (int y = baseY - 1; y >= baseY - 6; y--)
					{
						if (Terrain.ExtractContents(chunk.GetCellValueFast(x, y, z)) == 0)
						{
							SetTumbasMoradasStructureCell(chunk, x, y, z, zoneSurface);
						}
					}
				}
			}

			if (zone == 1)
			{
				// Cripta: camara bajo el piso, entrada por escalera en +Z.
				for (int dx = -3; dx <= 3; dx++)
				{
					for (int dz = -3; dz <= 1; dz++)
					{
						SetTumbasMoradasStructureCell(chunk, centerI + dx, baseY - 4, centerJ + dz, purpleMarble);
						for (int y = baseY - 3; y <= baseY - 1; y++)
						{
							bool wall = dx == -3 || dx == 3 || dz == -3 || dz == 1;
							bool door = dx == 0 && dz == 1 && y <= baseY - 2;
							SetTumbasMoradasStructureCell(chunk, centerI + dx, y, centerJ + dz, wall && !door ? purpleClay : 0);
						}
					}
				}
				// Escalones de bajada y umbral de la puerta.
				SetTumbasMoradasStructureCell(chunk, centerI, baseY, centerJ + 3, 0);
				SetTumbasMoradasStructureCell(chunk, centerI, baseY - 1, centerJ + 3, purpleMarble);
				SetTumbasMoradasStructureCell(chunk, centerI, baseY, centerJ + 2, 0);
				SetTumbasMoradasStructureCell(chunk, centerI, baseY - 1, centerJ + 2, 0);
				SetTumbasMoradasStructureCell(chunk, centerI, baseY - 2, centerJ + 2, purpleMarble);
				SetTumbasMoradasStructureCell(chunk, centerI, baseY - 3, centerJ + 1, purpleMarble);
				for (int dz = 2; dz <= 3; dz++)
				{
					for (int dx = -1; dx <= 1; dx += 2)
					{
						for (int y = baseY - 3; y <= baseY - 1; y++)
						{
							SetTumbasMoradasStructureCell(chunk, centerI + dx, y, centerJ + dz, purpleClay);
						}
					}
				}
				// Filas de lapidas en la superficie.
				for (int dx = -2; dx <= 2; dx += 4)
				{
					for (int dz = -2; dz <= 2; dz += 2)
					{
						SetTumbasMoradasStructureCell(chunk, centerI + dx, baseY + 1, centerJ + dz, MakeTumbasMoradasGravestone(gravestoneIndex, structureRandom));
					}
				}
				// Lapidas al fondo de la camara, la del centro es la guardiana,y charco al centro.
				for (int dx = -2; dx <= 2; dx += 2)
				{
					SetTumbasMoradasStructureCell(
						chunk,
						centerI + dx,
						baseY - 3,
						centerJ - 2,
						dx == 0
							? MakeTumbasMoradasGuardianTomb(structureRandom)
							: MakeTumbasMoradasGravestone(gravestoneIndex, structureRandom)
					);
				}

				SetTumbasMoradasStructureCell(
					chunk,
					centerI,
					baseY - 3,
					centerJ,
					Terrain.MakeBlockValue(poolIndex)
				);
			}
			else if (zone == 2)
			{
				// Altar: obeliscos en las esquinas, anillo bajo roto y
				// plataforma central. Entrada libre en +Z.
				int[] cornerX = new int[] { -3, 3, -3, 3 };
				int[] cornerZ = new int[] { -3, -3, 3, 3 };
				for (int c = 0; c < 4; c++)
				{
					int obeliskHeight = structureRandom.Int(4, 6);
					for (int y = 1; y <= obeliskHeight; y++)
					{
						SetTumbasMoradasStructureCell(chunk, centerI + cornerX[c], baseY + y, centerJ + cornerZ[c], y == obeliskHeight ? purpleMarble : purpleBasalt);
					}
				}
				for (int dx = -3; dx <= 3; dx++)
				{
					for (int dz = -3; dz <= 3; dz++)
					{
						bool edge = dx == -3 || dx == 3 || dz == -3 || dz == 3;
						bool corner = Math.Abs(dx) == 3 && Math.Abs(dz) == 3;
						bool entrance = dx == 0 && dz == 3;
						if (edge && !corner && !entrance && (dx + dz) % 2 == 0)
						{
							SetTumbasMoradasStructureCell(chunk, centerI + dx, baseY + 1, centerJ + dz, purpleBasalt);
						}
					}
				}
				for (int dx = -1; dx <= 1; dx++)
				{
					for (int dz = -1; dz <= 1; dz++)
					{
						SetTumbasMoradasStructureCell(chunk, centerI + dx, baseY + 1, centerJ + dz, purpleBasalt);
					}
				}
				SetTumbasMoradasStructureCell(chunk, centerI, baseY + 2, centerJ, purpleMarble);
				SetTumbasMoradasStructureCell(
	chunk,
	centerI,
	baseY + 3,
	centerJ,
	MakeTumbasMoradasGuardianTomb(structureRandom));
				for (int dx = -2; dx <= 2; dx += 4)
				{
					for (int dz = -2; dz <= 2; dz += 4)
					{
						SetTumbasMoradasStructureCell(chunk, centerI + dx, baseY + 1, centerJ + dz, purpleMarble);
						SetTumbasMoradasStructureCell(chunk, centerI + dx, baseY + 2, centerJ + dz, purpleMarble);
					}
				}
			}
			else
			{
				// Mausoleo: pilares, anillo de techo con una esquina rota
				// y lapida central. Lado +Z abierto.
				int[] cornerX = new int[] { -3, 3, -3, 3 };
				int[] cornerZ = new int[] { -3, -3, 3, 3 };
				int brokenCorner = structureRandom.Int(0, 3);
				for (int c = 0; c < 4; c++)
				{
					int pillarHeight = c == brokenCorner ? 2 : 5;
					for (int y = 1; y <= pillarHeight; y++)
					{
						SetTumbasMoradasStructureCell(chunk, centerI + cornerX[c], baseY + y, centerJ + cornerZ[c], purpleMarble);
					}
				}
				int[] sideX = new int[] { 0, -3, 3 };
				int[] sideZ = new int[] { -3, 0, 0 };
				for (int s = 0; s < 3; s++)
				{
					for (int y = 1; y <= 5; y++)
					{
						SetTumbasMoradasStructureCell(chunk, centerI + sideX[s], baseY + y, centerJ + sideZ[s], purpleMarble);
					}
				}
				for (int dx = -3; dx <= 3; dx++)
				{
					for (int dz = -3; dz <= 3; dz++)
					{
						bool edge = dx == -3 || dx == 3 || dz == -3 || dz == 3;
						bool broken = dx == cornerX[brokenCorner] && dz == cornerZ[brokenCorner];
						if (edge && !broken)
						{
							SetTumbasMoradasStructureCell(chunk, centerI + dx, baseY + 5, centerJ + dz, purpleBasalt);
						}
					}
				}
				SetTumbasMoradasStructureCell(chunk, centerI, baseY + 1, centerJ, purpleBasalt);
				SetTumbasMoradasStructureCell(
	chunk,
	centerI,
	baseY + 2,
	centerJ,
	MakeTumbasMoradasGuardianTomb(structureRandom));
				for (int dx = -2; dx <= 2; dx += 4)
				{
					SetTumbasMoradasStructureCell(chunk, centerI + dx, baseY + 1, centerJ, MakeTumbasMoradasGravestone(gravestoneIndex, structureRandom));
				}
			}
		}

		private static bool IsTumbasMoradasOpenCell(TerrainChunk chunk, int x, int y, int z)
		{
			if (x < 0 || x > 15 || z < 0 || z > 15 || y < 1 || y > 254)
			{
				return true;
			}
			int contents = Terrain.ExtractContents(chunk.GetCellValueFast(x, y, z));
			if (contents == 0)
			{
				return true;
			}
			Block block = BlocksManager.Blocks[contents];
			return block is WaterBlock || block is MagmaBlock || !block.IsCollidable;
		}

		// Tumba central de la estructura: mismo bloque que pone El Senor,
		// marcado con el bit 16 para que al romperse suelte loot e invoque
		// al guardian de la zona. Las de El Senor no llevan la marca.
		private static int MakeTumbasMoradasGuardianTomb(Random random)
		{
			int data = TumbaMoradaBlock.SetVariant(TumbaMoradaBlock.SetRotation(0, random.Int(0, 1)), random.Int(0, 3)) | 16;
			return Terrain.MakeBlockValue(TumbaMoradaBlock.Index, 0, data);
		}
	}
}
