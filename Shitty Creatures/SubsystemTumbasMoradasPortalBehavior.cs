using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using XmlUtilities;
using Engine;
using Engine.Graphics;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	// Ritual de entrada al Mundo de las Tumbas Moradas.
	// Centro: 3x3 PaintedCubeBlock pintados de morado, color 10. Al abrirse, el charco los reemplaza.
	// Alrededor: marco cuadrado de MarbleBlock a la altura del centro, con cuatro GravestoneBlock normales encima del marco, en los puntos cardinales.
	// No se modifica ningun original: ni PaintedCubeBlock, ni GravestoneBlock, ni la cubeta.
	public class SubsystemTumbasMoradasPortalBehavior : SubsystemBlockBehavior, IUpdateable, IDrawable
	{
		public static bool WhisperActive;
		public const int PurpleColor = 10;

		public const float SinkDuration = 1.6f;

		public const string TumbasMoradasFolderName = "TumbasMoradas";

		private static bool s_pendingArrival;
		private static int s_pendingX;
		private static int s_pendingZ;
		private static int s_pendingY;
		private static bool s_pendingEntering;
		private static int[] s_pendingOriginalValues;
		private static string s_pendingOriginWorldName;
		private static float s_pendingHoldTimer;

		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					BlocksManager.GetBlockIndex<GraniteBlock>(false, false),
					BlocksManager.GetBlockIndex<SandstoneBlock>(false, false),
					BlocksManager.GetBlockIndex<CobblestoneBlock>(false, false),
					BlocksManager.GetBlockIndex<PlanksBlock>(false, false),
					BlocksManager.GetBlockIndex<StoneBrickBlock>(false, false),
					BlocksManager.GetBlockIndex<BasaltBlock>(false, false),
					BlocksManager.GetBlockIndex<MarbleBlock>(false, false),
					BlocksManager.GetBlockIndex<ClayBlock>(false, false),
					BlocksManager.GetBlockIndex<BricksBlock>(false, false),
					BlocksManager.GetBlockIndex<GravestoneBlock>(false, false),
					BlocksManager.GetBlockIndex<TumbasMoradasPoolBlock>(false, false),
					BlocksManager.GetBlockIndex<TumbasMoradasPortalBlock>(false, false)
				};
			}
		}

		public UpdateOrder UpdateOrder
		{
			get { return UpdateOrder.Default; }
		}

		public int[] DrawOrders
		{
			get { return new int[] { 1102 }; }
		}

		public override void Load(ValuesDictionary valuesDictionary)
		{
			base.Load(valuesDictionary);
			this.m_subsystemBodies = base.Project.FindSubsystem<SubsystemBodies>(true);
			this.m_subsystemAudio = base.Project.FindSubsystem<SubsystemAudio>(true);
			this.m_subsystemPlayers = base.Project.FindSubsystem<SubsystemPlayers>(true);
			this.m_subsystemGameInfo = base.Project.FindSubsystem<SubsystemGameInfo>(true);
			this.m_subsystemWeather = base.Project.FindSubsystem<SubsystemWeather>(true);
			this.m_subsystemSky = base.Project.FindSubsystem<SubsystemSky>(true);
			this.m_subsystemPickables = base.Project.FindSubsystem<SubsystemPickables>(true);
			this.m_subsystemParticles = base.Project.FindSubsystem<SubsystemParticles>(true);
			this.m_hasTumbasSpawn = valuesDictionary.GetValue<bool>("HasTumbasSpawn", false);
			this.m_originWorldName = valuesDictionary.GetValue<string>("OriginWorldName", string.Empty);
			this.m_playerInTumbasMoradas = valuesDictionary.GetValue<bool>("PlayerInTumbasMoradas", false);
			this.m_sealMarble = valuesDictionary.GetValue<bool>("SealMarble", false);
			this.m_sealClay = valuesDictionary.GetValue<bool>("SealClay", false);
			this.m_sealBasalt = valuesDictionary.GetValue<bool>("SealBasalt", false);
			if (!string.IsNullOrEmpty(s_pendingOriginWorldName))
			{
				this.m_originWorldName = s_pendingOriginWorldName;
				s_pendingOriginWorldName = null;
			}
			string originalCenters = valuesDictionary.GetValue<string>("OriginalCenters", string.Empty);
			if (!string.IsNullOrEmpty(originalCenters))
			{
				foreach (string entry in originalCenters.Split(';'))
				{
					string[] parts = entry.Split(':');
					if (parts.Length != 2)
					{
						continue;
					}
					string[] coords = parts[0].Split(',');
					string[] values = parts[1].Split(',');
					if (coords.Length != 3 || values.Length != 9)
					{
						continue;
					}
					int[] originalValues = new int[9];
					for (int i = 0; i < 9; i++)
					{
						originalValues[i] = int.Parse(values[i]);
					}
					this.m_originalCenters[(int.Parse(coords[0]), int.Parse(coords[1]), int.Parse(coords[2]))] = originalValues;
				}
			}
			string claimedGravestones = valuesDictionary.GetValue<string>("ClaimedGravestones", string.Empty);
			if (!string.IsNullOrEmpty(claimedGravestones))
			{
				foreach (string entry in claimedGravestones.Split(';'))
				{
					string[] coords = entry.Split(',');
					if (coords.Length != 3)
					{
						continue;
					}
					this.m_claimedGravestones.Add((int.Parse(coords[0]), int.Parse(coords[1]), int.Parse(coords[2])));
				}
			}
		}

		public override void Save(ValuesDictionary valuesDictionary)
		{
			base.Save(valuesDictionary);
			List<string> entries = new List<string>();
			foreach (KeyValuePair<(int, int, int), int[]> pair in this.m_originalCenters)
			{
				entries.Add(pair.Key.Item1 + "," + pair.Key.Item2 + "," + pair.Key.Item3 + ":" + string.Join(",", pair.Value));
			}
			valuesDictionary.SetValue<string>("OriginalCenters", string.Join(";", entries));
			List<string> claimedEntries = new List<string>();
			foreach (var claimed in this.m_claimedGravestones)
			{
				claimedEntries.Add(claimed.Item1 + "," + claimed.Item2 + "," + claimed.Item3);
			}
			valuesDictionary.SetValue<string>("ClaimedGravestones", string.Join(";", claimedEntries));
			valuesDictionary.SetValue<string>("OriginWorldName", this.m_originWorldName ?? string.Empty);
			valuesDictionary.SetValue<bool>("PlayerInTumbasMoradas", this.m_playerInTumbasMoradas);
			valuesDictionary.SetValue<bool>("SealMarble", this.m_sealMarble);
			valuesDictionary.SetValue<bool>("SealClay", this.m_sealClay);
			valuesDictionary.SetValue<bool>("SealBasalt", this.m_sealBasalt);
			valuesDictionary.SetValue<bool>("HasTumbasSpawn", this.m_hasTumbasSpawn);
		}

		private bool IsRelevantValue(int value)
		{
			int contents = Terrain.ExtractContents(value);
			Block block = BlocksManager.Blocks[contents];
			if (block is GravestoneBlock || block is TumbasMoradasPortalBlock)
			{
				return true;
			}
			PaintedCubeBlock painted = block as PaintedCubeBlock;
			return painted != null && painted.GetPaintColor(value) == PurpleColor;
		}

		public override void OnBlockGenerated(int value, int x, int y, int z, bool isLoaded)
		{
			int contents = Terrain.ExtractContents(value);
			Block block = BlocksManager.Blocks[contents];
			if (block is GravestoneBlock || block is TumbasMoradasPoolBlock)
			{
				this.EvaluateAround(x, y, z, false);
			}
		}

		public override void OnBlockAdded(int value, int oldValue, int x, int y, int z)
		{
			if (this.IsRelevantValue(value) || this.IsRelevantValue(oldValue))
			{
				this.EvaluateAround(x, y, z, true);
			}
			int contents = Terrain.ExtractContents(value);
			if (BlocksManager.Blocks[contents] is GravestoneBlock)
			{
				this.EvaluateFinalAltar(x - 2, y, z);
				this.EvaluateFinalAltar(x + 2, y, z);
				this.EvaluateFinalAltar(x, y, z - 2);
				this.EvaluateFinalAltar(x, y, z + 2);
			}
		}

		public override void OnBlockRemoved(int value, int newValue, int x, int y, int z)
		{
			int contents = Terrain.ExtractContents(value);
			int newContents = Terrain.ExtractContents(newValue);
			if (BlocksManager.Blocks[contents] is GravestoneBlock
				&& !(BlocksManager.Blocks[newContents] is GravestoneBlock))
			{
				this.OnGravestoneBroken(x, y, z);
			}
			if (this.IsRelevantValue(value) || this.IsRelevantValue(newValue))
			{
				this.EvaluateAround(x, y, z, true);
			}
		}

		public override void OnBlockModified(int value, int oldValue, int x, int y, int z)
		{
			if (this.IsRelevantValue(value) || this.IsRelevantValue(oldValue))
			{
				this.EvaluateAround(x, y, z, true);
			}
		}

		public override void OnNeighborBlockChanged(int x, int y, int z, int neighborX, int neighborY, int neighborZ)
		{
		}

		public void Update(float dt)
		{
			if (base.SubsystemTerrain == null || base.SubsystemTerrain.Terrain == null)
			{
				return;
			}

			this.m_scanTimer -= dt;
			if (this.m_scanTimer <= 0f)
			{
				this.m_scanTimer = 2f;
				this.ValidateActivePortals();
			}

			if (this.m_subsystemGameInfo != null && this.m_subsystemGameInfo.DirectoryName.EndsWith(TumbasMoradasFolderName))
			{
				this.m_subsystemGameInfo.WorldSettings.AreWeatherEffectsEnabled = false;

				if (this.m_subsystemWeather != null)
				{
					this.m_subsystemWeather.PrecipitationIntensity = 0f;
				}

				this.UpdateWhisperEvent(dt);
				this.UpdateMinions(dt);
				this.UpdateZoneMessages(dt);
				this.UpdateTumbasClimate(dt);
				this.UpdateNaturalPools(dt);
				this.UpdateGameModeSync(dt);

				// Detectar el fin del sueño y actualizar la expulsión por muerte.
				this.UpdateSleepSpawnMark();
				this.UpdateDeathExpulsion(dt);
			}
			else
			{
				WhisperActive = false;
			}

			if (!this.m_checkedPlayerMarker)
			{
				this.m_checkedPlayerMarker = true;
				this.CheckPlayerMarker();
			}
			this.UpdateSinking(dt);
			this.UpdatePickables(dt);
			this.UpdatePendingArrival(dt);
			this.UpdateOverlays(dt);

			List<ComponentPlayer> whisperPlayers = new List<ComponentPlayer>(this.m_whisperTimers.Keys);
			foreach (ComponentPlayer whisperPlayer in whisperPlayers)
			{
				float whisperTimer = this.m_whisperTimers[whisperPlayer] - dt;
				if (whisperTimer > 0f)
				{
					this.m_whisperTimers[whisperPlayer] = whisperTimer;
					continue;
				}

				this.m_whisperTimers.Remove(whisperPlayer);
				if (whisperPlayer != null && whisperPlayer.ComponentGui != null)
				{
					whisperPlayer.ComponentGui.DisplaySmallMessage(
						LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "3" }),
						new Color(190, 160, 230),
						false,
						true);
				}
			}
		}

		// Fase 4: minions de la zona. Instancia debilitada del jefe de
		// la zona, marcada m_minion. Cap bajo alrededor de cada jugador,
		// y durante la hora del susurro el cap y el ritmo suben.
		private Entity SpawnMinion(string templateName, Vector3 position, ComponentCreature target)
		{
			SubsystemShittyCreaturesSpawn subsystemSpawn = base.Project.FindSubsystem<SubsystemShittyCreaturesSpawn>(true);
			if (subsystemSpawn == null)
			{
				return null;
			}
			Entity entity = subsystemSpawn.SpawnCreature(templateName, position, false);
			if (entity == null)
			{
				return null;
			}
			ComponentTumbasMoradasBehavior behavior = entity.FindComponent<ComponentTumbasMoradasBehavior>();
			if (behavior != null)
			{
				behavior.m_minion = true;
				if (target != null)
				{
					behavior.AttackTarget(target);
				}
			}
			ComponentCreature creature = entity.FindComponent<ComponentCreature>();
			if (creature != null && creature.ComponentHealth != null)
			{
				creature.ComponentHealth.AttackResilience *= 0.35f;
			}
			return entity;
		}

		private void UpdateMinions(float dt)
		{
			this.m_minionTimer -= dt;
			if (this.m_minionTimer > 0f || this.m_subsystemPlayers == null || this.m_subsystemBodies == null)
			{
				return;
			}
			this.m_minionTimer = this.m_whisperEventActive ? 8f : 20f;
			int cap = this.m_whisperEventActive ? 5 : 2;

			int marbleIndex = BlocksManager.GetBlockIndex<MarbleBlock>(false, false);
			int clayIndex = BlocksManager.GetBlockIndex<ClayBlock>(false, false);
			int basaltIndex = BlocksManager.GetBlockIndex<BasaltBlock>(false, false);

			foreach (ComponentPlayer player in this.m_subsystemPlayers.ComponentPlayers)
			{
				if (player == null || player.ComponentBody == null || player.ComponentHealth == null
					|| player.ComponentHealth.Health <= 0f)
				{
					continue;
				}
				Vector3 playerPosition = player.ComponentBody.Position;
				int playerX = (int)Math.Floor(playerPosition.X);
				int playerZ = (int)Math.Floor(playerPosition.Z);
				if (this.IsInSanctuary(new Point3(playerX, (int)Math.Floor(playerPosition.Y), playerZ)))
				{
					continue;
				}
				int zone = GenerationShittyCreaturesLoader.GetTumbasMoradasZone(playerX, playerZ);
				int groundIndex = zone == 1 ? clayIndex : zone == 2 ? basaltIndex : marbleIndex;
				string templateName = zone == 1 ? "LaMuerteX"
					: zone == 2 ? "ElSenorDeLasTumbasMoradas"
					: "LiderCalavericoSupremo";

				DynamicArray<ComponentBody> bodies = new DynamicArray<ComponentBody>();
				this.m_subsystemBodies.FindBodiesAroundPoint(new Vector2(playerPosition.X, playerPosition.Z), 48f, bodies);
				int minions = 0;
				for (int i = 0; i < bodies.Count; i++)
				{
					ComponentTumbasMoradasBehavior other = bodies.Array[i].Entity.FindComponent<ComponentTumbasMoradasBehavior>();
					if (other == null || !other.m_minion)
					{
						continue;
					}
					ComponentCreature creature = bodies.Array[i].Entity.FindComponent<ComponentCreature>();
					if (creature != null && creature.ComponentHealth != null && creature.ComponentHealth.Health > 0f)
					{
						minions++;
					}
				}
				if (minions >= cap)
				{
					continue;
				}

				for (int attempt = 0; attempt < 12; attempt++)
				{
					float angle = this.m_random.Float(0f, 6.2831855f);
					float distance = this.m_random.Float(24f, 36f);
					int x = (int)Math.Floor(playerPosition.X + MathF.Cos(angle) * distance);
					int z = (int)Math.Floor(playerPosition.Z + MathF.Sin(angle) * distance);
					if (GenerationShittyCreaturesLoader.GetTumbasMoradasZone(x, z) != zone)
					{
						continue;
					}
					if (this.IsInSanctuary(new Point3(x, (int)Math.Floor(playerPosition.Y), z)))
					{
						continue;
					}
					int startY = Math.Clamp((int)Math.Floor(playerPosition.Y) + 16, 2, 253);
					for (int y = startY; y > startY - 32 && y > 1; y--)
					{
						int ground = Terrain.ExtractContents(base.SubsystemTerrain.Terrain.GetCellValue(x, y, z));
						if (ground != groundIndex)
						{
							continue;
						}
						int above = Terrain.ExtractContents(base.SubsystemTerrain.Terrain.GetCellValue(x, y + 1, z));
						int above2 = Terrain.ExtractContents(base.SubsystemTerrain.Terrain.GetCellValue(x, y + 2, z));
						if (above != 0 || above2 != 0)
						{
							break;
						}
						this.SpawnMinion(templateName, new Vector3(x + 0.5f, y + 1.1f, z + 0.5f), player);
						break;
					}
					break;
				}
			}
		}

		// Santuario de llegada: radio sin spawn de la faccion alrededor
		// de cada portal activo.
		public bool IsInSanctuary(Point3 point)
		{
			foreach (var portal in this.m_activePortals)
			{
				int dx = point.X - portal.Item1;
				int dz = point.Z - portal.Item3;
				if (dx * dx + dz * dz <= 24 * 24)
				{
					return true;
				}
			}
			return false;
		}

		public void Draw(Camera camera, int drawOrder)
		{
			foreach (KeyValuePair<ComponentPlayer, float> pair in this.m_overlayFactors)
			{
				ComponentPlayer player = pair.Key;
				float factor = pair.Value;
				if (player == null || factor <= 0.01f || player.ComponentScreenOverlays == null)
				{
					continue;
				}
				if (player.GameWidget != camera.GameWidget)
				{
					continue;
				}

				float innerFactor = MathUtils.Saturate(2f * (factor - 0.5f));
				player.ComponentScreenOverlays.DrawOverlay(camera, new Color(110, 50, 190), innerFactor, factor);
			}
		}

		public bool IsRitualCenter(int x, int y, int z)
		{
			Terrain terrain = base.SubsystemTerrain.Terrain;
			for (int dx = -1; dx <= 1; dx++)
			{
				for (int dz = -1; dz <= 1; dz++)
				{
					int value = terrain.GetCellValue(x + dx, y, z + dz);
					int contents = Terrain.ExtractContents(value);
					PaintedCubeBlock centerBlock = BlocksManager.Blocks[contents] as PaintedCubeBlock;
					bool isPurpleCube = centerBlock != null && centerBlock.GetPaintColor(value) == PurpleColor;
					bool isPool = BlocksManager.Blocks[contents] is TumbasMoradasPortalBlock
	|| (BlocksManager.Blocks[contents] is TumbasMoradasPoolBlock
		&& this.m_originalCenters.ContainsKey((x, y, z)));
					if (!isPurpleCube && !isPool)
					{
						return false;
					}
					if (Terrain.ExtractContents(terrain.GetCellValue(x + dx, y + 1, z + dz)) != 0)
					{
						return false;
					}
				}
			}

			for (int dx = -2; dx <= 2; dx++)
			{
				for (int dz = -2; dz <= 2; dz++)
				{
					if (dx != -2 && dx != 2 && dz != -2 && dz != 2)
					{
						continue;
					}
					int frameContents = Terrain.ExtractContents(terrain.GetCellValue(x + dx, y, z + dz));
					if (!(BlocksManager.Blocks[frameContents] is MarbleBlock))
					{
						return false;
					}
				}
			}

			return this.IsGravestone(x + 2, y, z)
				&& this.IsGravestone(x - 2, y, z)
				&& this.IsGravestone(x, y, z + 2)
				&& this.IsGravestone(x, y, z - 2);
		}

		private bool IsGravestone(int x, int y, int z)
		{
			int contents = Terrain.ExtractContents(base.SubsystemTerrain.Terrain.GetCellValue(x, y, z));
			if (BlocksManager.Blocks[contents] is GravestoneBlock)
			{
				return true;
			}
			contents = Terrain.ExtractContents(base.SubsystemTerrain.Terrain.GetCellValue(x, y + 1, z));
			return BlocksManager.Blocks[contents] is GravestoneBlock;
		}

		private void EvaluateAround(int x, int y, int z, bool announce)
		{
			for (int dx = -2; dx <= 2; dx++)
			{
				for (int dz = -2; dz <= 2; dz++)
				{
					this.EvaluateCenter(x + dx, y, z + dz, announce);
					this.EvaluateCenter(x + dx, y - 1, z + dz, announce);
				}
			}
		}

		private void EvaluateCenter(int x, int y, int z, bool announce)
		{
			if (this.m_changingPool || base.SubsystemTerrain == null || base.SubsystemTerrain.Terrain == null)
			{
				return;
			}

			var key = (x, y, z);
			bool isRitual = this.IsRitualCenter(x, y, z);
			bool isActive = this.m_activePortals.Contains(key);

			if (isRitual && !isActive)
			{
				Vector3 center = new Vector3(x + 0.5f, y + 0.9f, z + 0.5f);
				this.m_activePortals.Add(key);

				if (!this.m_originalCenters.ContainsKey(key))
				{
					int[] originalValues = new int[9];
					int index = 0;
					for (int dx = -1; dx <= 1; dx++)
					{
						for (int dz = -1; dz <= 1; dz++)
						{
							originalValues[index] = base.SubsystemTerrain.Terrain.GetCellValue(x + dx, y, z + dz);
							index++;
						}
					}
					this.m_originalCenters[key] = originalValues;
				}

				int poolIndex = BlocksManager.GetBlockIndex<TumbasMoradasPortalBlock>(false, false);
				if (poolIndex >= 0)
				{
					this.m_changingPool = true;
					for (int dx = -1; dx <= 1; dx++)
					{
						for (int dz = -1; dz <= 1; dz++)
						{
							base.SubsystemTerrain.ChangeCell(x + dx, y, z + dz, Terrain.MakeBlockValue(poolIndex), true, null);
						}
					}
					this.m_changingPool = false;
				}

				if (announce)
				{
					this.PlayPortalSound(center, -0.35f);
					if (this.m_subsystemPlayers != null)
					{
						foreach (ComponentPlayer player in this.m_subsystemPlayers.ComponentPlayers)
						{
							if (player != null && player.ComponentBody != null && player.ComponentGui != null && Vector3.Distance(player.ComponentBody.Position, center) <= 10f)
							{
								player.ComponentGui.DisplaySmallMessage(LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "0" }), new Color(220, 190, 255), false, true);
							}
						}
					}
				}
			}
			else if (!isRitual && isActive)
			{
				this.m_activePortals.Remove(key);

				int[] originalValues;
				if (this.m_originalCenters.TryGetValue(key, out originalValues))
				{
					this.m_changingPool = true;
					int index = 0;
					for (int dx = -1; dx <= 1; dx++)
					{
						for (int dz = -1; dz <= 1; dz++)
						{
							int contents = Terrain.ExtractContents(base.SubsystemTerrain.Terrain.GetCellValue(x + dx, y, z + dz));
							if (BlocksManager.Blocks[contents] is TumbasMoradasPortalBlock
	|| BlocksManager.Blocks[contents] is TumbasMoradasPoolBlock)
							{
								base.SubsystemTerrain.ChangeCell(x + dx, y, z + dz, originalValues[index], true, null);
							}
							index++;
						}
					}
					this.m_changingPool = false;
					this.m_originalCenters.Remove(key);
				}

				if (announce)
				{
					Vector3 center = new Vector3(x + 0.5f, y + 0.9f, z + 0.5f);
					this.PlayPortalSound(center, -0.65f);
					if (this.m_subsystemPlayers != null)
					{
						foreach (ComponentPlayer player in this.m_subsystemPlayers.ComponentPlayers)
						{
							if (player != null && player.ComponentBody != null && player.ComponentGui != null && Vector3.Distance(player.ComponentBody.Position, center) <= 10f)
							{
								player.ComponentGui.DisplaySmallMessage(LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "4" }), new Color(220, 190, 255), false, true);
							}
						}
					}
				}
			}
		}

		private void ValidateActivePortals()
		{
			List<(int, int, int)> keys = new List<(int, int, int)>(this.m_activePortals);
			foreach (var key in keys)
			{
				this.EvaluateCenter(key.Item1, key.Item2, key.Item3, false);
			}
		}

		private void UpdateSinking(float dt)
		{
			HashSet<ComponentBody> sinkingNow = new HashSet<ComponentBody>();

			if (this.m_subsystemBodies != null)
			{
				foreach (var key in this.m_activePortals)
				{
					int x = key.Item1;
					int y = key.Item2;
					int z = key.Item3;
					Vector3 center = new Vector3(x + 0.5f, y + 1f, z + 0.5f);

					DynamicArray<ComponentBody> bodies = new DynamicArray<ComponentBody>();
					this.m_subsystemBodies.FindBodiesAroundPoint(new Vector2(center.X, center.Z), 2.2f, bodies);

					for (int i = 0; i < bodies.Count; i++)
					{
						ComponentBody body = bodies.Array[i];
						if (body == null || !this.IsBodyInPool(body, x, y, z))
						{
							continue;
						}

						sinkingNow.Add(body);

						float cooldown;
						if (this.m_crossingCooldowns.TryGetValue(body, out cooldown) && cooldown > 0f)
						{
							continue;
						}

						float timer = 0f;
						this.m_sinkTimers.TryGetValue(body, out timer);
						timer += dt;
						this.m_sinkTimers[body] = timer;

						float factor = MathUtils.Saturate(timer / SinkDuration);
						Vector3 position = body.Position;
						position.X += (center.X - position.X) * MathUtils.Saturate(6f * dt);
						position.Z += (center.Z - position.Z) * MathUtils.Saturate(6f * dt);
						position.Y = y + 0.9f - 1.5f * factor;
						body.Position = position;
						body.Velocity = Vector3.Zero;

						ComponentPlayer player = body.Entity.FindComponent<ComponentPlayer>();
						if (player != null)
						{
							this.m_overlayTargets[player] = factor;
						}

						if (timer >= SinkDuration)
						{
							this.CompleteCrossing(body, x, y, z);
							return;
						}
					}
				}
			}

			List<ComponentBody> timedBodies = new List<ComponentBody>(this.m_sinkTimers.Keys);
			foreach (ComponentBody body in timedBodies)
			{
				if (!sinkingNow.Contains(body))
				{
					this.m_sinkTimers.Remove(body);
				}
			}

			List<ComponentBody> cooldownBodies = new List<ComponentBody>(this.m_crossingCooldowns.Keys);
			foreach (ComponentBody body in cooldownBodies)
			{
				float cooldown = this.m_crossingCooldowns[body] - dt;
				if (cooldown <= 0f)
				{
					this.m_crossingCooldowns.Remove(body);
				}
				else
				{
					this.m_crossingCooldowns[body] = cooldown;
				}
			}
		}

		private bool IsBodyInPool(ComponentBody body, int x, int y, int z)
		{
			Vector3 position = body.Position;
			return position.X >= x - 1f && position.X < x + 2f
				&& position.Z >= z - 1f && position.Z < z + 2f
				&& position.Y >= y - 0.7f && position.Y <= y + 1.2f;
		}

		private void CompleteCrossing(ComponentBody body, int x, int y, int z)
		{
			this.m_sinkTimers.Remove(body);
			this.m_crossingCooldowns[body] = 3f;
			ComponentPlayer player = body.Entity.FindComponent<ComponentPlayer>();
			if (player == null)
			{
				this.TransferEntity(body, x, y, z);
				return;
			}
			this.m_overlayTargets[player] = 1f;
			this.SwitchWorld(body, x, y, z);
		}

		private string DestinationDirectory(out bool entering)
		{
			string currentDirectory = this.m_subsystemGameInfo.DirectoryName;
			entering = !currentDirectory.EndsWith(TumbasMoradasFolderName);
			string destinationDirectory = entering
				? Storage.CombinePaths(new string[] { currentDirectory, TumbasMoradasFolderName })
				: Storage.GetDirectoryName(currentDirectory);
			if (entering && !Storage.FileExists(Storage.CombinePaths(new string[] { destinationDirectory, "Project.xml" })))
			{
				this.CreateTumbasMoradasFolder(destinationDirectory);
			}
			return destinationDirectory;
		}

		private void TransferEntity(ComponentBody body, int x, int y, int z)
		{
			bool entering;
			string destinationDirectory = this.DestinationDirectory(out entering);
			GameManager.SaveProject(true, false);
			WorldInfo originInfo = WorldsManager.GetWorldInfo(this.m_subsystemGameInfo.DirectoryName);
			WorldInfo destinationInfo = WorldsManager.GetWorldInfo(destinationDirectory);
			if (originInfo == null || destinationInfo == null)
			{
				return;
			}
			XElement originNode = WorldsManager.GetProjectNode(originInfo);
			XElement destinationNode = WorldsManager.GetProjectNode(destinationInfo);
			if (originNode == null || destinationNode == null || originNode.Element("Entities") == null)
			{
				return;
			}
			XElement best = null;
			float bestDistance = float.MaxValue;
			foreach (XElement entityNode in originNode.Element("Entities").Elements())
			{
				if (entityNode.Elements().Any(c => XmlUtils.GetAttributeValue<string>(c, "Name", string.Empty) == "Player"))
				{
					continue;
				}
				XElement bodyNode = entityNode.Elements().FirstOrDefault(c => XmlUtils.GetAttributeValue<string>(c, "Name", string.Empty) == "Body");
				XElement positionNode = bodyNode == null ? null : bodyNode.Elements().FirstOrDefault(c => XmlUtils.GetAttributeValue<string>(c, "Name", string.Empty) == "Position");
				if (positionNode == null)
				{
					continue;
				}
				string[] parts = XmlUtils.GetAttributeValue<string>(positionNode, "Value", string.Empty).Split(',');
				if (parts.Length != 3)
				{
					continue;
				}
				float px, py, pz;
				if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out px)
					|| !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out py)
					|| !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out pz))
				{
					continue;
				}
				float distance = Vector3.Distance(new Vector3(px, py, pz), body.Position);
				if (distance < bestDistance)
				{
					bestDistance = distance;
					best = entityNode;
				}
			}
			if (best == null || bestDistance > 3f)
			{
				return;
			}
			XElement destinationEntities = destinationNode.Element("Entities");
			if (destinationEntities == null)
			{
				destinationEntities = new XElement("Entities");
				destinationNode.Add(destinationEntities);
			}
			XElement copy = new XElement(best);
			XElement copyBody = copy.Elements().FirstOrDefault(c => XmlUtils.GetAttributeValue<string>(c, "Name", string.Empty) == "Body");
			XElement copyPosition = copyBody == null ? null : copyBody.Elements().FirstOrDefault(c => XmlUtils.GetAttributeValue<string>(c, "Name", string.Empty) == "Position");
			if (copyPosition != null)
			{
				XmlUtils.SetAttributeValue(copyPosition, "Value",
					(x + 2.5f).ToString(CultureInfo.InvariantCulture) + "," + (y + 2).ToString(CultureInfo.InvariantCulture) + "," + (z + 2.5f).ToString(CultureInfo.InvariantCulture));
			}
			destinationEntities.Add(copy);
			using (Stream stream = Storage.OpenFile(Storage.CombinePaths(new string[] { destinationDirectory, "Project.xml" }), OpenFileMode.Create))
			{
				XmlUtils.SaveXmlToStream(destinationNode, stream, null, true);
			}
			ComponentSpawn spawn = body.Entity.FindComponent<ComponentSpawn>();
			if (spawn != null)
			{
				spawn.Despawn();
			}
			else
			{
				body.Position = new Vector3(x + 0.5f, -10f, z + 0.5f);
			}
		}

		private void UpdatePickables(float dt)
		{
			if (this.m_subsystemPickables == null)
			{
				return;
			}
			foreach (var key in this.m_activePortals)
			{
				int x = key.Item1;
				int y = key.Item2;
				int z = key.Item3;
				foreach (Pickable pickable in new List<Pickable>(this.m_subsystemPickables.Pickables))
				{
					Vector3 position = pickable.Position;
					bool inPool = position.X >= x - 1f && position.X < x + 2f
						&& position.Z >= z - 1f && position.Z < z + 2f
						&& position.Y >= y - 0.7f && position.Y <= y + 1.6f;
					if (!inPool)
					{
						continue;
					}
					float timer = 0f;
					this.m_pickableTimers.TryGetValue(pickable, out timer);
					timer += dt;
					this.m_pickableTimers[pickable] = timer;
					pickable.Position = new Vector3(
						position.X + (x + 0.5f - position.X) * MathUtils.Saturate(6f * dt),
						y + 0.9f - 0.7f * MathUtils.Saturate(timer / (SinkDuration * 0.5f)),
						position.Z + (z + 0.5f - position.Z) * MathUtils.Saturate(6f * dt));
					pickable.Velocity = Vector3.Zero;
					if (timer >= SinkDuration * 0.5f)
					{
						this.m_pickableTimers.Remove(pickable);
						this.TransferPickable(pickable, x, y, z);
						return;
					}
				}
			}
		}

		private void TransferPickable(Pickable pickable, int x, int y, int z)
		{
			bool entering;
			string destinationDirectory = this.DestinationDirectory(out entering);
			WorldInfo destinationInfo = WorldsManager.GetWorldInfo(destinationDirectory);
			if (destinationInfo == null)
			{
				return;
			}
			XElement destinationNode = WorldsManager.GetProjectNode(destinationInfo);
			if (destinationNode == null)
			{
				return;
			}
			XElement pickablesNode = WorldsManager.GetSubsystemNode(destinationNode, "Pickables", false);
			if (pickablesNode == null)
			{
				pickablesNode = new XElement("Values");
				XmlUtils.SetAttributeValue(pickablesNode, "Name", "Pickables");
				destinationNode.Element("Subsystems").Add(pickablesNode);
			}
			XElement listNode = pickablesNode.Elements().FirstOrDefault(c => XmlUtils.GetAttributeValue<string>(c, "Name", string.Empty) == "Pickables");
			if (listNode == null)
			{
				listNode = new XElement("Values");
				XmlUtils.SetAttributeValue(listNode, "Name", "Pickables");
				pickablesNode.Add(listNode);
			}
			ValuesDictionary pickableValues = new ValuesDictionary();
			pickable.Save(pickableValues);
			pickableValues.SetValue<Vector3>("Position", new Vector3(x + 2.5f, y + 2f, z + 2.5f));
			pickableValues.SetValue<Vector3>("Velocity", Vector3.Zero);
			XElement pickableNode = new XElement("Values");
			XmlUtils.SetAttributeValue(pickableNode, "Name", listNode.Elements().Count().ToString(CultureInfo.InvariantCulture));
			pickableValues.Save(pickableNode);
			listNode.Add(pickableNode);
			using (Stream stream = Storage.OpenFile(Storage.CombinePaths(new string[] { destinationDirectory, "Project.xml" }), OpenFileMode.Create))
			{
				XmlUtils.SaveXmlToStream(destinationNode, stream, null, true);
			}
			pickable.ToRemove = true;
		}

		private void CheckPlayerMarker()
		{
			if (this.m_subsystemGameInfo == null
				|| this.m_subsystemGameInfo.DirectoryName.EndsWith(TumbasMoradasFolderName)
				|| !this.m_playerInTumbasMoradas
				|| s_pendingArrival
				|| this.m_subsystemPlayers == null || this.m_subsystemPlayers.ComponentPlayers.Count == 0)
			{
				return;
			}
			string currentDirectory = this.m_subsystemGameInfo.DirectoryName;
			string destinationDirectory = Storage.CombinePaths(new string[] { currentDirectory, TumbasMoradasFolderName });
			if (!Storage.FileExists(Storage.CombinePaths(new string[] { destinationDirectory, "Project.xml" })))
			{
				return;
			}
			WorldInfo destinationInfo = WorldsManager.GetWorldInfo(destinationDirectory);
			if (destinationInfo == null)
			{
				return;
			}
			// Sin llegada pendiente: apareces donde te saliste,
			// como hace el mundo original con tu ultima posicion.
			ComponentPlayer player = this.m_subsystemPlayers.ComponentPlayers[0];
			GameManager.LoadProject(destinationInfo, player.GameWidget.ParentWidget as GamesWidget);
		}


		private void SwitchWorld(ComponentBody body, int x, int y, int z, bool respawnAtSpawn = false)
		{
			string currentDirectory = this.m_subsystemGameInfo.DirectoryName;
			bool entering = !currentDirectory.EndsWith(TumbasMoradasFolderName);
			string originDirectory = entering
				? currentDirectory
				: Storage.GetDirectoryName(currentDirectory);
			string destinationDirectory = entering
				? Storage.CombinePaths(new string[] { currentDirectory, TumbasMoradasFolderName })
				: originDirectory;

			if (entering && !Storage.FileExists(Storage.CombinePaths(new string[] { destinationDirectory, "Project.xml" })))
			{
				this.CreateTumbasMoradasFolder(destinationDirectory);
			}

			WorldInfo originInfo = WorldsManager.GetWorldInfo(currentDirectory);
			WorldInfo destinationInfo = WorldsManager.GetWorldInfo(destinationDirectory);

			if (originInfo == null || destinationInfo == null)
			{
				body.Position = new Vector3(x + 0.5f, y + 1f, z + 0.5f);
				body.Velocity = Vector3.Zero;
				return;
			}

			this.m_playerInTumbasMoradas = entering;
			GameManager.SaveProject(true, false);

			XElement originNode = WorldsManager.GetProjectNode(originInfo);
			XElement destinationNode = WorldsManager.GetProjectNode(destinationInfo);

			if (originNode == null || destinationNode == null)
			{
				return;
			}

			// Capturar los spawns originales del mundo de destino
			// antes de reemplazar el nodo Players.
			List<string> destinationSpawns = destinationNode.Descendants()
				.Where(e => XmlUtils.GetAttributeValue<string>(e, "Name", string.Empty) == "SpawnPosition")
				.Select(e => XmlUtils.GetAttributeValue<string>(e, "Value", string.Empty))
				.ToList();

			XElement originEntities = originNode.Element("Entities");
			XElement destinationEntities = destinationNode.Element("Entities");

			if (destinationEntities == null)
			{
				destinationEntities = new XElement("Entities");
				destinationNode.Add(destinationEntities);
			}

			if (originEntities != null)
			{
				XElement playerNode = originEntities.Elements().FirstOrDefault(
					e => e.Elements().Any(c => XmlUtils.GetAttributeValue<string>(c, "Name", string.Empty) == "Player"));

				if (playerNode != null)
				{
					foreach (XElement oldPlayer in destinationEntities.Elements()
						.Where(e => e.Elements().Any(c => XmlUtils.GetAttributeValue<string>(c, "Name", string.Empty) == "Player")).ToList())
					{
						oldPlayer.Remove();
					}

					XElement originPlayers = WorldsManager.GetSubsystemNode(originNode, "Players", false);

					if (originPlayers != null)
					{
						XElement destinationPlayers = WorldsManager.GetSubsystemNode(destinationNode, "Players", false);

						if (destinationPlayers != null)
						{
							destinationPlayers.ReplaceWith(new XElement(originPlayers));
						}
						else
						{
							destinationNode.Element("Subsystems").Add(new XElement(originPlayers));
						}
					}

					// Restaurar los SpawnPosition originales del mundo de destino.
					// El spawn pertenece a cada mundo: no se genera uno nuevo
					// junto al portal en cada cruce.
					List<XElement> spawnPositions = destinationNode.Descendants()
						.Where(e => XmlUtils.GetAttributeValue<string>(e, "Name", string.Empty) == "SpawnPosition")
						.ToList();

					for (int i = 0; i < spawnPositions.Count && i < destinationSpawns.Count; i++)
					{
						if (!string.IsNullOrEmpty(destinationSpawns[i])
							&& destinationSpawns[i] != "0,0,0")
						{
							XmlUtils.SetAttributeValue(spawnPositions[i], "Value", destinationSpawns[i]);
						}
					}

					XElement copy = new XElement(playerNode);

					XElement copyBody = copy.Elements().FirstOrDefault(
						e => XmlUtils.GetAttributeValue<string>(e, "Name", string.Empty) == "Body");

					XElement copyPosition = copyBody == null ? null : copyBody.Elements().FirstOrDefault(
						e => XmlUtils.GetAttributeValue<string>(e, "Name", string.Empty) == "Position");

					if (copyPosition != null)
					{
						XmlUtils.SetAttributeValue(copyPosition, "Value",
							(x + 2.5f).ToString(CultureInfo.InvariantCulture) + "," +
							(y + 1).ToString(CultureInfo.InvariantCulture) + "," +
							(z + 2.5f).ToString(CultureInfo.InvariantCulture));
					}

					if (respawnAtSpawn)
					{
						// Regreso por muerte sin spawn en las tumbas: llega a su
						// spawn del mundo destino y el juego hace su flujo normal
						// de muerte y reaparicion. No se revive en la copia.
						string spawnValue = destinationSpawns.FirstOrDefault(
							s => !string.IsNullOrEmpty(s) && s != "0,0,0");
						if (copyPosition != null && spawnValue != null)
						{
							XmlUtils.SetAttributeValue(copyPosition, "Value", spawnValue);
						}
					}

					destinationEntities.Add(copy);
				}
			}

			// El mapa de ids de bloques tambien: si la carpeta se creo con otra
			// version del mod, los ids quedan corridos y el inventario y la
			// ropa se vuelven otros bloques.
			XElement originBlocksManager = WorldsManager.GetSubsystemNode(originNode, "BlocksManager", false);

			if (originBlocksManager != null)
			{
				XElement destinationBlocksManager = WorldsManager.GetSubsystemNode(destinationNode, "BlocksManager", false);

				if (destinationBlocksManager != null)
				{
					destinationBlocksManager.ReplaceWith(new XElement(originBlocksManager));
				}
				else
				{
					destinationNode.Element("Subsystems").Add(new XElement(originBlocksManager));
				}
			}

			// Los logros tambien son del mundo, no de cada carpeta: sin esto
			// las tumbas cargan el nodo vacio de cuando se creo la carpeta y
			// parece que se perdio todo. Se copia en cada cruce, en los dos
			// sentidos, para que lo ganado en tumbas vuelva al mundo normal.
			XElement originAchievements = WorldsManager.GetSubsystemNode(originNode, "Achievements", false);

			if (originAchievements != null)
			{
				XElement destinationAchievements = WorldsManager.GetSubsystemNode(destinationNode, "Achievements", false);

				if (destinationAchievements != null)
				{
					destinationAchievements.ReplaceWith(new XElement(originAchievements));
				}
				else
				{
					destinationNode.Element("Subsystems").Add(new XElement(originAchievements));
				}
			}

			// El modo de juego es del mundo, no de cada carpeta: se sincroniza
			// en cada cruce, si no las tumbas quedan en el modo de cuando se creo.
			XElement originGameMode = originNode.Descendants()
				.FirstOrDefault(e => XmlUtils.GetAttributeValue<string>(e, "Name", string.Empty) == "GameMode");

			if (originGameMode != null)
			{
				string gameModeValue = XmlUtils.GetAttributeValue<string>(originGameMode, "Value", string.Empty);

				foreach (XElement gameMode in destinationNode.Descendants()
					.Where(e => XmlUtils.GetAttributeValue<string>(e, "Name", string.Empty) == "GameMode").ToList())
				{
					XmlUtils.SetAttributeValue(gameMode, "Value", gameModeValue);
				}
			}

			foreach (XElement marker in destinationNode.Descendants()
				.Where(e => XmlUtils.GetAttributeValue<string>(e, "Name", string.Empty) == "PlayerInTumbasMoradas").ToList())
			{
				XmlUtils.SetAttributeValue(marker, "Value", entering ? "true" : "false");
			}

			using (Stream stream = Storage.OpenFile(
				Storage.CombinePaths(new string[] { destinationDirectory, "Project.xml" }),
				OpenFileMode.Create))
			{
				XmlUtils.SaveXmlToStream(destinationNode, stream, null, true);
			}

			// Actualizar la información del mundo después de guardar el jugador.
			destinationInfo = WorldsManager.GetWorldInfo(destinationDirectory);

			if (destinationInfo == null)
			{
				return;
			}

			s_pendingArrival = true;
			s_pendingHoldTimer = 0.3f;
			s_pendingX = x;
			s_pendingY = y;
			s_pendingZ = z;
			s_pendingEntering = entering;

			int[] originalValues;

			s_pendingOriginalValues = this.m_originalCenters.TryGetValue((x, y, z), out originalValues)
				? (int[])originalValues.Clone()
				: null;

			ComponentPlayer crossingPlayer = body.Entity.FindComponent<ComponentPlayer>();

			GameManager.LoadProject(
				destinationInfo,
				crossingPlayer.GameWidget.ParentWidget as GamesWidget);

			s_pendingEntering = entering;
		}

		// Estructura de WorldsManager.CreateWorld, adaptada: la carpeta va dentro
		// del mismo mundo, no es otro mundo en la lista.
		private void CreateTumbasMoradasFolder(string directoryName)
		{
			Storage.CreateDirectory(directoryName);
			ValuesDictionary settingsValues = new ValuesDictionary();
			this.m_subsystemGameInfo.WorldSettings.Save(settingsValues, false);
			WorldSettings settings = new WorldSettings();
			settings.Load(settingsValues);
			settings.AreWeatherEffectsEnabled = false;
			settings.TerrainGenerationMode = TerrainGenerationMode.Continent;
			ValuesDictionary gameInfoValues = new ValuesDictionary();
			settings.Save(gameInfoValues, false);
			gameInfoValues.SetValue<string>("WorldDirectoryName", directoryName);
			// Semilla nueva en cada creacion, como al crear un mundo original.
			// Antes era WorldSeed + 777 y al borrar la carpeta salia el mismo mundo.
			gameInfoValues.SetValue<int>("WorldSeed", new Random().Int());
			ValuesDictionary playersValues = new ValuesDictionary();
			playersValues.SetValue<ValuesDictionary>("Players", new ValuesDictionary());
			DatabaseObject databaseObject = DatabaseManager.GameDatabase.Database.FindDatabaseObject("GameProject", DatabaseManager.GameDatabase.ProjectTemplateType, true);
			XElement projectNode = new XElement("Project");
			XmlUtils.SetAttributeValue(projectNode, "Guid", databaseObject.Guid);
			XmlUtils.SetAttributeValue(projectNode, "Name", "GameProject");
			XmlUtils.SetAttributeValue(projectNode, "Version", VersionsManager.SerializationVersion);
			XmlUtils.SetAttributeValue(projectNode, "APIVersion", ModsManager.APIVersionString);
			XElement subsystemsNode = new XElement("Subsystems");
			projectNode.Add(subsystemsNode);
			XElement gameInfoNode = new XElement("Values");
			XmlUtils.SetAttributeValue(gameInfoNode, "Name", "GameInfo");
			gameInfoValues.Save(gameInfoNode);
			subsystemsNode.Add(gameInfoNode);
			XElement playersNode = new XElement("Values");
			XmlUtils.SetAttributeValue(playersNode, "Name", "Players");
			playersValues.Save(playersNode);
			subsystemsNode.Add(playersNode);
			using (Stream stream = Storage.OpenFile(Storage.CombinePaths(new string[] { directoryName, "Project.xml" }), OpenFileMode.Create))
			{
				XmlUtils.SaveXmlToStream(projectNode, stream, null, true);
			}
		}

		private void UpdatePendingArrival(float dt)
		{
			if (!s_pendingArrival || this.m_subsystemPlayers == null || this.m_subsystemPlayers.ComponentPlayers.Count == 0)
			{
				return;
			}
			ComponentPlayer player = this.m_subsystemPlayers.ComponentPlayers[0];
			if (player == null || player.ComponentBody == null)
			{
				return;
			}
			ComponentBody body = player.ComponentBody;
			int destinationX = s_pendingX;
			int destinationZ = s_pendingZ;
			TerrainChunk chunk = base.SubsystemTerrain.Terrain.GetChunkAtCell(destinationX, destinationZ);
			if (chunk == null || chunk.State <= TerrainChunkState.InvalidContents4)
			{
				body.Position = new Vector3(destinationX + 2.5f, s_pendingY + 1f, destinationZ + 2.5f);
				body.Velocity = Vector3.Zero;
				return;
			}
			if (s_pendingHoldTimer > 0f)
			{
				s_pendingHoldTimer -= dt;
				body.Position = new Vector3(destinationX + 2.5f, s_pendingY + 1f, destinationZ + 2.5f);
				body.Velocity = Vector3.Zero;
				return;
			}
			s_pendingArrival = false;

			int destinationY = -1;
			for (int scanY = 250; scanY >= 2; scanY--)
			{
				if (this.IsRitualCenter(destinationX, scanY, destinationZ))
				{
					destinationY = scanY;
					break;
				}
			}
			if (destinationY < 0)
			{
				destinationY = base.SubsystemTerrain.Terrain.GetTopHeight(destinationX, destinationZ) + 1;
			}
			if (destinationY < 2) destinationY = 2;
			if (destinationY > 250) destinationY = 250;

			if (!this.IsRitualCenter(destinationX, destinationY, destinationZ))
			{
				int marbleIndex = BlocksManager.GetBlockIndex<MarbleBlock>(false, false);
				int gravestoneIndex = BlocksManager.GetBlockIndex<GravestoneBlock>(false, false);
				int poolIndex = BlocksManager.GetBlockIndex<TumbasMoradasPortalBlock>(false, false);
				this.m_changingPool = true;
				for (int dx = -2; dx <= 2; dx++)
				{
					for (int dz = -2; dz <= 2; dz++)
					{
						base.SubsystemTerrain.ChangeCell(destinationX + dx, destinationY - 1, destinationZ + dz, Terrain.MakeBlockValue(marbleIndex), true, null);
						base.SubsystemTerrain.ChangeCell(destinationX + dx, destinationY + 2, destinationZ + dz, 0, true, null);
						if (dx == -2 || dx == 2 || dz == -2 || dz == 2)
						{
							base.SubsystemTerrain.ChangeCell(destinationX + dx, destinationY, destinationZ + dz, Terrain.MakeBlockValue(marbleIndex), true, null);
							base.SubsystemTerrain.ChangeCell(destinationX + dx, destinationY + 1, destinationZ + dz, 0, true, null);
						}
						else
						{
							base.SubsystemTerrain.ChangeCell(destinationX + dx, destinationY, destinationZ + dz, Terrain.MakeBlockValue(poolIndex), true, null);
							base.SubsystemTerrain.ChangeCell(destinationX + dx, destinationY + 1, destinationZ + dz, 0, true, null);
						}
					}
				}
				base.SubsystemTerrain.ChangeCell(destinationX + 2, destinationY + 1, destinationZ, Terrain.MakeBlockValue(gravestoneIndex), true, null);
				base.SubsystemTerrain.ChangeCell(destinationX - 2, destinationY + 1, destinationZ, Terrain.MakeBlockValue(gravestoneIndex), true, null);
				base.SubsystemTerrain.ChangeCell(destinationX, destinationY + 1, destinationZ + 2, Terrain.MakeBlockValue(gravestoneIndex), true, null);
				base.SubsystemTerrain.ChangeCell(destinationX, destinationY + 1, destinationZ - 2, Terrain.MakeBlockValue(gravestoneIndex), true, null);
				this.m_changingPool = false;
				if (s_pendingOriginalValues != null)
				{
					this.m_originalCenters[(destinationX, destinationY, destinationZ)] = s_pendingOriginalValues;
				}
			}
			this.m_activePortals.Add((destinationX, destinationY, destinationZ));
			if (this.m_subsystemBodies != null)
			{
				DynamicArray<ComponentBody> arrivedBodies = new DynamicArray<ComponentBody>();
				this.m_subsystemBodies.FindBodiesAroundPoint(new Vector2(destinationX + 0.5f, destinationZ + 0.5f), 3.5f, arrivedBodies);
				int spot = 0;
				for (int i = 0; i < arrivedBodies.Count; i++)
				{
					ComponentBody arrivedBody = arrivedBodies.Array[i];
					if (arrivedBody != null && arrivedBody != body
						&& arrivedBody.Entity.FindComponent<ComponentPlayer>() == null)
					{
						// Cada criatura en un lado distinto del portal: norte, sur, oeste, este.
						float spotX = destinationX + 0.5f;
						float spotZ = destinationZ - 2.5f;
						if (spot % 4 == 1) { spotZ = destinationZ + 3.5f; }
						else if (spot % 4 == 2) { spotX = destinationX - 2.5f; spotZ = destinationZ + 0.5f; }
						else if (spot % 4 == 3) { spotX = destinationX + 3.5f; spotZ = destinationZ + 0.5f; }
						arrivedBody.Position = new Vector3(spotX, destinationY + 1f, spotZ);
						arrivedBody.Velocity = Vector3.Zero;
						ComponentSpawn arrivedSpawn = arrivedBody.Entity.FindComponent<ComponentSpawn>();
						if (arrivedSpawn != null && this.m_subsystemGameInfo != null)
						{
							arrivedSpawn.SpawnTime = this.m_subsystemGameInfo.TotalElapsedGameTime - arrivedSpawn.SpawnDuration - 1.0;
							arrivedSpawn.DespawnTime = null;
						}
						spot++;
					}
				}
			}
			if (this.m_subsystemPickables != null)
			{
				foreach (Pickable arrivedPickable in this.m_subsystemPickables.Pickables)
				{
					if (Math.Abs(arrivedPickable.Position.X - (destinationX + 2.5f)) < 1f
						&& Math.Abs(arrivedPickable.Position.Z - (destinationZ + 2.5f)) < 1f)
					{
						arrivedPickable.Position = new Vector3(destinationX + 2.5f, destinationY + 1.2f, destinationZ - 1.5f);
						arrivedPickable.Velocity = Vector3.Zero;
					}
				}
			}
			body.Position = new Vector3(destinationX + 3.5f, destinationY + 1f, destinationZ + 2.5f);
			body.Velocity = Vector3.Zero;

			// El SpawnTime viene del reloj del mundo de origen y aqui el
			// TotalElapsedGameTime es menor: la opacidad del modelo daba
			// negativo y el cuerpo no se dibujaba, solo la barra.
			ComponentSpawn playerSpawn = player.Entity.FindComponent<ComponentSpawn>();
			if (playerSpawn != null && this.m_subsystemGameInfo != null)
			{
				playerSpawn.SpawnTime = this.m_subsystemGameInfo.TotalElapsedGameTime - playerSpawn.SpawnDuration - 1.0;
				playerSpawn.DespawnTime = null;
			}
			this.m_crossingCooldowns[body] = 3f;
			body.Velocity = Vector3.Zero;
			this.m_crossingCooldowns[body] = 3f;
			this.m_overlayTargets[player] = 1f;
			if (player.ComponentGui != null)
			{
				if (s_pendingEntering)
				{
					player.ComponentGui.DisplayLargeMessage(
						LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "1" }),
						LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "2" }),
						6f, 0.5f);
					this.m_whisperTimers[player] = 7f;
				}
				else
				{
					player.ComponentGui.DisplayLargeMessage(
						LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "6" }),
						LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "5" }),
						5f, 0.5f);
				}
			}
		}

		private void UpdateOverlays(float dt)
		{
			HashSet<ComponentPlayer> players = new HashSet<ComponentPlayer>();
			foreach (ComponentPlayer player in this.m_overlayFactors.Keys)
			{
				players.Add(player);
			}
			foreach (ComponentPlayer player in this.m_overlayTargets.Keys)
			{
				players.Add(player);
			}

			foreach (ComponentPlayer player in players)
			{
				float factor = 0f;
				this.m_overlayFactors.TryGetValue(player, out factor);
				float target = 0f;
				this.m_overlayTargets.TryGetValue(player, out target);

				factor += MathUtils.Saturate(2.5f * dt) * (target - factor);
				if (factor <= 0.01f && target <= 0.01f)
				{
					this.m_overlayFactors.Remove(player);
					this.m_overlayTargets.Remove(player);
					continue;
				}

				this.m_overlayFactors[player] = factor;
				this.m_overlayTargets[player] = 0f;
			}
		}

		private void PlayPortalSound(Vector3 position, float pitch)
		{
			if (this.m_subsystemAudio != null)
			{
				this.m_subsystemAudio.PlaySound("Audio/Paint", 0.8f, pitch, position, 4f, false);
			}
		}

		// Charco natural: ralentiza a todo lo que lo pise.
		// Al jugador suave y con overlay morado, a las criaturas
		// fuerte, para que sirva de trampa contra la faccion.
		private void UpdateNaturalPools(float dt)
		{
			if (this.m_subsystemBodies == null || base.SubsystemTerrain == null)
			{
				return;
			}
			foreach (ComponentBody body in this.m_subsystemBodies.Bodies)
			{
				if (body == null)
				{
					continue;
				}
				Vector3 position = body.Position;
				int x = (int)Math.Floor(position.X);
				int y = (int)Math.Floor(position.Y);
				int z = (int)Math.Floor(position.Z);
				bool inPool = false;
				for (int dy = 0; dy >= -1; dy--)
				{
					int contents = Terrain.ExtractContents(base.SubsystemTerrain.Terrain.GetCellValue(x, y + dy, z));
					if (BlocksManager.Blocks[contents] is TumbasMoradasPoolBlock)
					{
						inPool = true;
					}
				}
				if (!inPool)
				{
					continue;
				}
				ComponentPlayer player = body.Entity.FindComponent<ComponentPlayer>();
				Vector3 velocity = body.Velocity;
				if (player != null)
				{
					float current;
					this.m_overlayTargets.TryGetValue(player, out current);
					this.m_overlayTargets[player] = Math.Max(current, 0.45f);
					float slow = Math.Max(0f, 1f - 3f * dt);
					body.Velocity = new Vector3(velocity.X * slow, velocity.Y, velocity.Z * slow);
				}
				else
				{
					float slow = Math.Max(0f, 1f - 8f * dt);
					body.Velocity = new Vector3(velocity.X * slow, velocity.Y, velocity.Z * slow);
				}
			}
		}

		private void UpdateZoneMessages(float dt)
		{
			this.m_zoneMessageTimer -= dt;
			if (this.m_zoneMessageTimer > 0f)
			{
				return;
			}
			this.m_zoneMessageTimer = 1f;
			if (this.m_subsystemBodies == null)
			{
				return;
			}
			foreach (ComponentBody body in this.m_subsystemBodies.Bodies)
			{
				ComponentPlayer player = body.Entity.FindComponent<ComponentPlayer>();
				if (player == null || player.ComponentGui == null)
				{
					continue;
				}
				if (player.ComponentHealth != null && player.ComponentHealth.Health <= 0f)
				{
					continue;
				}
				float cooldown = 0f;
				this.m_zoneMessageCooldowns.TryGetValue(player, out cooldown);
				cooldown = Math.Max(0f, cooldown - 1f);
				this.m_zoneMessageCooldowns[player] = cooldown;
				Vector3 position = body.Position;
				int zone = GenerationShittyCreaturesLoader.GetTumbasMoradasZone((int)Math.Floor(position.X), (int)Math.Floor(position.Z));
				int lastZone;
				if (this.m_lastZones.TryGetValue(player, out lastZone) && lastZone == zone)
				{
					continue;
				}
				this.m_lastZones[player] = zone;
				if (cooldown > 0f)
				{
					continue;
				}
				this.m_zoneMessageCooldowns[player] = 15f;
				if (zone == 1)
				{
					int clayIndex = BlocksManager.GetBlockIndex<ClayBlock>(false, false);
					string clayName = BlocksManager.Blocks[clayIndex].GetDisplayName(base.SubsystemTerrain, Terrain.MakeBlockValue(clayIndex));
					player.ComponentGui.DisplaySmallMessage(string.Format(LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "8" }), clayName), new Color(220, 190, 255), false, true);
				}
				else if (zone == 2)
				{
					int basaltIndex = BlocksManager.GetBlockIndex<BasaltBlock>(false, false);
					string basaltName = BlocksManager.Blocks[basaltIndex].GetDisplayName(base.SubsystemTerrain, Terrain.MakeBlockValue(basaltIndex));
					player.ComponentGui.DisplaySmallMessage(string.Format(LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "9" }), basaltName), new Color(190, 160, 230), false, true);
				}
				else
				{
					int marbleIndex = BlocksManager.GetBlockIndex<MarbleBlock>(false, false);
					string marbleName = BlocksManager.Blocks[marbleIndex].GetDisplayName(base.SubsystemTerrain, Terrain.MakeBlockValue(marbleIndex));
					player.ComponentGui.DisplaySmallMessage(string.Format(LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "7" }), marbleName), new Color(235, 220, 255), false, true);
				}
			}
		}

		// Hora del susurro: cada 5 a 7 minutos, un minuto de oscuridad
		// y niebla cerrada, con particulas de aura alrededor del jugador.
		// Fuera del evento queda niebla suave permanente.
		private void UpdateWhisperEvent(float dt)
		{
			this.m_whisperEventTimer -= dt;
			if (this.m_whisperEventTimer <= 0f)
			{
				this.m_whisperEventActive = !this.m_whisperEventActive;
				WhisperActive = this.m_whisperEventActive;
				if (this.m_whisperEventActive)
				{
					this.m_whisperEventTimer = 60f;
					if (this.m_subsystemBodies != null)
					{
						foreach (ComponentBody body in this.m_subsystemBodies.Bodies)
						{
							ComponentPlayer player = body.Entity.FindComponent<ComponentPlayer>();
							if (player == null || player.ComponentGui == null)
							{
								continue;
							}
							player.ComponentGui.DisplaySmallMessage(
								LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "10" }),
								new Color(190, 160, 230),
								false,
								true);
							this.PlayPortalSound(body.Position, -0.8f);
						}
					}
				}
				else
				{
					this.m_whisperEventTimer = this.m_random.Float(300f, 420f);
					if (this.m_subsystemBodies != null)
					{
						foreach (ComponentBody body in this.m_subsystemBodies.Bodies)
						{
							ComponentPlayer player = body.Entity.FindComponent<ComponentPlayer>();
							if (player == null || player.ComponentGui == null)
							{
								continue;
							}
							player.ComponentGui.DisplaySmallMessage(
								LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "11" }),
								new Color(220, 190, 255),
								false,
								true);
							this.PlayPortalSound(body.Position, -0.4f);
						}
					}
				}
			}

			float fogTarget = this.m_whisperEventActive ? 0.85f : 0.25f;
			float skyTarget = this.m_whisperEventActive ? 0.12f : 0.3f;
			if (this.m_subsystemWeather != null)
			{
				float fog = this.m_subsystemWeather.FogIntensity;
				fog += MathUtils.Saturate(0.5f * dt) * (fogTarget - fog);
				this.m_subsystemWeather.FogIntensity = fog;
				this.m_subsystemWeather.FogProgress = fog;
			}
			if (this.m_subsystemSky != null)
			{
				float sky = this.m_subsystemSky.SkyLightIntensity;
				sky += MathUtils.Saturate(0.5f * dt) * (skyTarget - sky);
				this.m_subsystemSky.SkyLightIntensity = sky;
			}

			if (this.m_whisperEventActive && this.m_subsystemParticles != null && this.m_subsystemBodies != null)
			{
				this.m_whisperParticleTimer -= dt;
				if (this.m_whisperParticleTimer <= 0f)
				{
					this.m_whisperParticleTimer = 1.5f;
					foreach (ComponentBody body in this.m_subsystemBodies.Bodies)
					{
						ComponentPlayer player = body.Entity.FindComponent<ComponentPlayer>();
						if (player == null)
						{
							continue;
						}
						TumbasMoradasParticleSystem system = new TumbasMoradasParticleSystem(TumbasMoradasParticleSystem.Mode.Aura);
						system.FollowBody = body;
						system.BoundingBox = body.BoundingBox;
						system.Position = body.Position;
						system.Duration = 1.5f;
						this.m_subsystemParticles.AddParticleSystem(system, false);
					}
				}
			}
		}

		// El clima de tumbas es neutro: ni frio ni calor. Esto corrige
		// tambien los chunks viejos, que nacieron con temperatura 3.
		private void UpdateTumbasClimate(float dt)
		{
			this.m_climateTimer -= dt;
			if (this.m_climateTimer > 0f || this.m_subsystemBodies == null)
			{
				return;
			}
			this.m_climateTimer = 2f;
			foreach (ComponentBody body in this.m_subsystemBodies.Bodies)
			{
				if (body.Entity.FindComponent<ComponentPlayer>() == null)
				{
					continue;
				}
				int playerX = (int)Math.Floor(body.Position.X);
				int playerZ = (int)Math.Floor(body.Position.Z);
				for (int cx = -2; cx <= 2; cx++)
				{
					for (int cz = -2; cz <= 2; cz++)
					{
						TerrainChunk chunk = base.SubsystemTerrain.Terrain.GetChunkAtCell(playerX + cx * 16, playerZ + cz * 16);
						if (chunk == null)
						{
							continue;
						}
						for (int i = 0; i < 16; i++)
						{
							for (int j = 0; j < 16; j++)
							{
								chunk.SetTemperatureFast(i, j, 10);
								chunk.SetHumidityFast(i, j, 6);
							}
						}
					}
				}
			}
		}

		// Lapida interactiva de la fase 3: epitafio, drop, emboscada o
		// marca, segun semilla y coordenada. Una sola vez por coordenada,
		// asi poner y romper lapidas no farmea nada.
		private void OnGravestoneBroken(int x, int y, int z)
		{
			if (this.m_consumingFinalAltar)
			{
				return;
			}
			if (this.m_subsystemGameInfo == null
						|| !this.m_subsystemGameInfo.DirectoryName.EndsWith(TumbasMoradasFolderName))
			{
				return;
			}
			var key = (x, y, z);
			if (this.m_claimedGravestones.Contains(key))
			{
				return;
			}
			foreach (var portal in this.m_activePortals)
			{
				bool cardinal = (Math.Abs(x - portal.Item1) == 2 && z == portal.Item3)
					|| (Math.Abs(z - portal.Item3) == 2 && x == portal.Item1);
				if (cardinal && (y == portal.Item2 || y == portal.Item2 + 1))
				{
					return;
				}
			}
			this.m_claimedGravestones.Add(key);

			uint hash = MathUtils.Hash((uint)(this.m_subsystemGameInfo.WorldSeed + 10323 * x + 104729 * z + 7919 * y));
			int roll = (int)(hash % 100);
			int zone = GenerationShittyCreaturesLoader.GetTumbasMoradasZone(x, z);
			Vector3 center = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);

			ComponentPlayer nearest = null;
			float bestDistance = 144f;
			if (this.m_subsystemBodies != null)
			{
				foreach (ComponentBody body in this.m_subsystemBodies.Bodies)
				{
					ComponentPlayer player = body.Entity.FindComponent<ComponentPlayer>();
					if (player == null)
					{
						continue;
					}
					float distance = Vector3.DistanceSquared(body.Position, center);
					if (distance < bestDistance)
					{
						bestDistance = distance;
						nearest = player;
					}
				}
			}

			if (roll < 40)
			{
				if (nearest != null && nearest.ComponentGui != null)
				{
					nearest.ComponentGui.DisplaySmallMessage(
	LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", (12 + (int)(hash / 100 % 3)).ToString() }),
	new Color(190, 160, 230),
	false,
	true);
				}
			}
			else if (roll < 70)
			{
				int blockIndex = zone == 1
					? BlocksManager.GetBlockIndex<MalachiteChunkBlock>(false, false)
					: zone == 2
						? BlocksManager.GetBlockIndex<GermaniumChunkBlock>(false, false)
						: BlocksManager.GetBlockIndex<CopperIngotBlock>(false, false);
				if (blockIndex >= 0 && this.m_subsystemPickables != null)
				{
					this.m_subsystemPickables.AddPickable(
						Terrain.MakeBlockValue(blockIndex),
						1 + (int)(hash >> 8) % 2,
						center,
						new Vector3?(new Vector3(0f, 3f, 0f)),
						null,
						null);
				}
			}
			else if (roll < 85)
			{
				string templateName = zone == 1 ? "LaMuerteX"
					: zone == 2 ? "ElSenorDeLasTumbasMoradas"
					: "LiderCalavericoSupremo";
				SubsystemShittyCreaturesSpawn subsystemSpawn = base.Project.FindSubsystem<SubsystemShittyCreaturesSpawn>(true);
				if (subsystemSpawn != null)
				{
					subsystemSpawn.SpawnCreature(templateName, new Vector3(x + 2.5f, y + 1f, z + 0.5f), false);
				}
			}
			else
			{
				if (nearest != null)
				{
					this.m_overlayTargets[nearest] = 0.65f;
					if (nearest.ComponentGui != null)
					{
						nearest.ComponentGui.DisplaySmallMessage(
	string.Format(
		LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "15" }),
		LanguageControl.GetDatabase("DisplayName", "ElSenorDeLasTumbasMoradas")),
	new Color(190, 160, 230),
	false,
	true);
					}
				}
				this.PlayPortalSound(center, -0.8f);
			}
		}

		private int SealCount()
		{
			return (this.m_sealMarble ? 1 : 0) + (this.m_sealClay ? 1 : 0) + (this.m_sealBasalt ? 1 : 0);
		}

		// Fase 5: cada jefe rompe el sello de su zona al morir en ella.
		// Fuera de su zona no cuenta, y el Alfa no da sello.
		public void OnFactionCreatureDeath(ComponentTumbasMoradasBehavior.Type type, Vector3 position, string displayName)
		{
			if (this.m_subsystemGameInfo == null
				|| !this.m_subsystemGameInfo.DirectoryName.EndsWith(TumbasMoradasFolderName))
			{
				return;
			}
			int zone = GenerationShittyCreaturesLoader.GetTumbasMoradasZone((int)Math.Floor(position.X), (int)Math.Floor(position.Z));
			bool gained = false;
			if (type == ComponentTumbasMoradasBehavior.Type.LiderCalavericoSupremo && zone == 0 && !this.m_sealMarble)
			{
				this.m_sealMarble = true;
				gained = true;
			}
			else if (type == ComponentTumbasMoradasBehavior.Type.LaMuerteX && zone == 1 && !this.m_sealClay)
			{
				this.m_sealClay = true;
				gained = true;
			}
			else if (type == ComponentTumbasMoradasBehavior.Type.ElSenorDeLasTumbasMoradas && zone == 2 && !this.m_sealBasalt)
			{
				this.m_sealBasalt = true;
				gained = true;
			}
			if (!gained)
			{
				return;
			}
			this.PlayPortalSound(position, -0.5f);
			if (this.m_subsystemPlayers != null)
			{
				foreach (ComponentPlayer player in this.m_subsystemPlayers.ComponentPlayers)
				{
					if (player != null && player.ComponentBody != null && player.ComponentGui != null
						&& Vector3.Distance(player.ComponentBody.Position, position) <= 16f)
					{
						player.ComponentGui.DisplaySmallMessage(
							string.Format(
								LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "16" }),
								displayName,
								this.SealCount()),
							new Color(220, 190, 255),
							false,
							true);
					}
				}
			}
		}

		private bool IsPurpleBasalt(int x, int y, int z)
		{
			int value = base.SubsystemTerrain.Terrain.GetCellValue(x, y, z);
			int contents = Terrain.ExtractContents(value);
			PaintedCubeBlock painted = BlocksManager.Blocks[contents] as PaintedCubeBlock;
			return BlocksManager.Blocks[contents] is BasaltBlock
				&& painted != null
				&& painted.GetPaintColor(value) == PurpleColor;
		}

		// Altar final: plataforma 3x3 de basalto morado en zona de basalto,
		// con cuatro lapidas en los puntos cardinales sobre marco de
		// basalto morado. Es el altar generado de la fase 2: las lapidas
		// van en el piso morado que rodea la plataforma.
		private bool IsFinalAltarCenter(int x, int y, int z)
		{
			if (GenerationShittyCreaturesLoader.GetTumbasMoradasZone(x, z) != 2)
			{
				return false;
			}
			for (int dx = -1; dx <= 1; dx++)
			{
				for (int dz = -1; dz <= 1; dz++)
				{
					if (!this.IsPurpleBasalt(x + dx, y, z + dz))
					{
						return false;
					}
				}
			}
			int[][] cardinal = new int[][]
			{
		new int[] { 2, 0 },
		new int[] { -2, 0 },
		new int[] { 0, 2 },
		new int[] { 0, -2 }
			};
			foreach (int[] offset in cardinal)
			{
				int contents = Terrain.ExtractContents(base.SubsystemTerrain.Terrain.GetCellValue(x + offset[0], y, z + offset[1]));
				if (!(BlocksManager.Blocks[contents] is GravestoneBlock))
				{
					return false;
				}
				if (!this.IsPurpleBasalt(x + offset[0], y - 1, z + offset[1]))
				{
					return false;
				}
			}
			return true;
		}

		private void EvaluateFinalAltar(int x, int y, int z)
		{
			if (this.m_consumingFinalAltar
				|| this.m_subsystemGameInfo == null
				|| !this.m_subsystemGameInfo.DirectoryName.EndsWith(TumbasMoradasFolderName)
				|| !this.IsFinalAltarCenter(x, y, z))
			{
				return;
			}
			Vector3 center = new Vector3(x + 0.5f, y + 0.9f, z + 0.5f);
			if (this.SealCount() < 3)
			{
				if (this.m_subsystemPlayers != null)
				{
					foreach (ComponentPlayer player in this.m_subsystemPlayers.ComponentPlayers)
					{
						if (player != null && player.ComponentBody != null && player.ComponentGui != null
							&& Vector3.Distance(player.ComponentBody.Position, center) <= 10f)
						{
							player.ComponentGui.DisplaySmallMessage(
								string.Format(
									LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "17" }),
									this.SealCount()),
								new Color(190, 160, 230),
								false,
								true);
						}
					}
				}
				return;
			}

			// Los tres sellos y las cuatro lapidas se consumen: repetir el
			// altar exige romper los sellos otra vez.
			this.m_sealMarble = false;
			this.m_sealClay = false;
			this.m_sealBasalt = false;
			this.m_consumingFinalAltar = true;
			base.SubsystemTerrain.ChangeCell(x + 2, y, z, 0, true, null);
			base.SubsystemTerrain.ChangeCell(x - 2, y, z, 0, true, null);
			base.SubsystemTerrain.ChangeCell(x, y, z + 2, 0, true, null);
			base.SubsystemTerrain.ChangeCell(x, y, z - 2, 0, true, null);
			this.m_consumingFinalAltar = false;

			SubsystemShittyCreaturesSpawn subsystemSpawn = base.Project.FindSubsystem<SubsystemShittyCreaturesSpawn>(true);
			string displayName = LanguageControl.GetDatabase("DisplayName", "LiderCalavericoSupremoAlfa");
			if (subsystemSpawn != null)
			{
				Entity alfa = subsystemSpawn.SpawnCreature("LiderCalavericoSupremoAlfa", new Vector3(x + 0.5f, y + 3f, z + 0.5f), false);
				if (alfa != null)
				{
					ComponentTumbasMoradasBehavior alfaBehavior = alfa.FindComponent<ComponentTumbasMoradasBehavior>();
					if (alfaBehavior != null)
					{
						alfaBehavior.m_phase2 = true;
						alfaBehavior.m_phase2RoarPending = true;
						alfaBehavior.m_roarTimer = 0f;
					}
					ComponentCreature alfaCreature = alfa.FindComponent<ComponentCreature>();
					if (alfaCreature != null && !string.IsNullOrEmpty(alfaCreature.DisplayName))
					{
						displayName = alfaCreature.DisplayName;
					}
				}
				this.SpawnMinion("LiderCalavericoSupremo", new Vector3(x + 0.5f, y + 1f, z + 3.5f), null);
				this.SpawnMinion("LiderCalavericoSupremo", new Vector3(x + 0.5f, y + 1f, z - 3.5f), null);
			}

			this.PlayPortalSound(center, -1f);
			if (this.m_subsystemPlayers != null)
			{
				foreach (ComponentPlayer player in this.m_subsystemPlayers.ComponentPlayers)
				{
					if (player != null && player.ComponentBody != null && player.ComponentGui != null
						&& Vector3.Distance(player.ComponentBody.Position, center) <= 16f)
					{
						this.m_overlayTargets[player] = 0.65f;
						player.ComponentGui.DisplaySmallMessage(
							string.Format(
								LanguageControl.Get(new string[] { "SubsystemTumbasMoradasPortalBehavior", "18" }),
								displayName),
							new Color(220, 190, 255),
							false,
							true);
					}
				}
			}
		}

		// Cambiar opciones estando en las tumbas escribe el Project.xml
		// del mundo normal, no el de la subcarpeta. Se vigila ese archivo
		// (hash de los primeros KB) y solo se lee cuando cambia, una vez
		// por cambio. Los ajustes vivos se aplican en memoria, pero el
		// modo de juego no se puede parchear a medias: se recarga el
		// proyecto de las tumbas con el modo nuevo (ReloadTumbasProject).
		private void UpdateGameModeSync(float dt)
		{
			if (this.m_subsystemGameInfo == null || this.m_subsystemPlayers == null)
			{
				return;
			}
			this.m_gameModeTimer -= dt;
			if (this.m_gameModeTimer > 0f)
			{
				return;
			}
			this.m_gameModeTimer = 0.5f;
			string parentDirectory = Storage.GetDirectoryName(this.m_subsystemGameInfo.DirectoryName);
			string parentProjectPath = Storage.CombinePaths(new string[] { parentDirectory, "Project.xml" });
			if (!Storage.FileExists(parentProjectPath))
			{
				return;
			}
			int hash = 17;
			using (Stream stream = Storage.OpenFile(parentProjectPath, OpenFileMode.Read))
			{
				byte[] buffer = new byte[16384];
				int count = stream.Read(buffer, 0, buffer.Length);
				for (int i = 0; i < count; i++)
				{
					hash = hash * 31 + buffer[i];
				}
			}
			if (hash == this.m_parentProjectHash)
			{
				return;
			}
			this.m_parentProjectHash = hash;
			XElement projectNode;
			using (Stream stream = Storage.OpenFile(parentProjectPath, OpenFileMode.Read))
			{
				projectNode = XmlUtils.LoadXmlFromStream(stream, null, true);
			}
			XElement gameInfoNode = projectNode.Descendants()
				.FirstOrDefault(e => XmlUtils.GetAttributeValue<string>(e, "Name", string.Empty) == "GameInfo");
			if (gameInfoNode == null)
			{
				return;
			}
			ValuesDictionary valuesDictionary = new ValuesDictionary();
			valuesDictionary.ApplyOverrides(gameInfoNode);
			WorldSettings parentSettings = new WorldSettings();
			parentSettings.Load(valuesDictionary);
			WorldSettings settings = this.m_subsystemGameInfo.WorldSettings;
			bool modeChanged = settings.GameMode != parentSettings.GameMode;
			settings.GameMode = parentSettings.GameMode;
			settings.EnvironmentBehaviorMode = parentSettings.EnvironmentBehaviorMode;
			settings.TimeOfDayMode = parentSettings.TimeOfDayMode;
			settings.AreSeasonsChanging = parentSettings.AreSeasonsChanging;
			settings.YearDays = parentSettings.YearDays;
			settings.TimeOfYear = parentSettings.TimeOfYear;
			settings.IsAdventureRespawnAllowed = parentSettings.IsAdventureRespawnAllowed;
			settings.AreAdventureSurvivalMechanicsEnabled = parentSettings.AreAdventureSurvivalMechanicsEnabled;
			settings.AreSupernaturalCreaturesEnabled = parentSettings.AreSupernaturalCreaturesEnabled;
			settings.IsFriendlyFireEnabled = parentSettings.IsFriendlyFireEnabled;
			if (!modeChanged)
			{
				return;
			}
			// El modo de juego no se parchea en vivo: se recarga el proyecto
			// de las tumbas con el modo nuevo. Ver ReloadTumbasProject.
			if (this.ReloadTumbasProject(parentSettings))
			{
				return;
			}
			// Si la recarga no fue posible, al menos el inventario del miner
			// sigue el modo nuevo, como hacia la version anterior.
			foreach (ComponentPlayer player in this.m_subsystemPlayers.ComponentPlayers)
			{
				if (player == null || player.ComponentMiner == null)
				{
					continue;
				}
				player.ComponentMiner.Inventory = settings.GameMode == GameMode.Creative
					? (IInventory)player.Entity.FindComponent<ComponentCreativeInventory>()
					: (IInventory)player.Entity.FindComponent<ComponentInventory>();
			}
		}

		// Cambiar el modo en vivo dejaba la sesion a medias: solo cambiaba el
		// inventario del miner, pero la GUI (hotbar, inventario creativo) y el
		// resto seguian enganchados al modo anterior; al cruzar el portal o
		// salir y volver a entrar todo cargaba bien del archivo. Por eso el
		// cambio se aplica ahora como lo hace el juego al cargar: guardar la
		// partida actual (el jugador conserva posicion, vida e inventario),
		// escribir el modo nuevo en el Project.xml de las tumbas y recargar.
		// La pantalla de opciones estando en las tumbas solo escribe el
		// Project.xml del mundo normal, nunca el de la subcarpeta.
		private bool ReloadTumbasProject(WorldSettings parentSettings)
		{
			if (s_pendingArrival || this.m_subsystemPlayers == null
				|| this.m_subsystemPlayers.ComponentPlayers.Count == 0)
			{
				return false;
			}
			ComponentPlayer player = this.m_subsystemPlayers.ComponentPlayers[0];
			if (player == null || player.GameWidget == null || player.GameWidget.ParentWidget == null)
			{
				return false;
			}
			string directoryName = this.m_subsystemGameInfo.DirectoryName;
			try
			{
				// Guardar antes de tocar el archivo: la posicion y el estado
				// actuales del jugador son los que recarga el LoadProject.
				GameManager.SaveProject(true, false);
				string projectPath = Storage.CombinePaths(new string[] { directoryName, "Project.xml" });
				XElement projectNode;
				using (Stream stream = Storage.OpenFile(projectPath, OpenFileMode.Read))
				{
					projectNode = XmlUtils.LoadXmlFromStream(stream, null, true);
				}
				XElement gameInfoNode = WorldsManager.GetSubsystemNode(projectNode, "GameInfo", false);
				if (gameInfoNode == null)
				{
					return false;
				}
				// Estructura de WorldsManager.ChangeWorld: solo se sobreescriben
				// los parametros vivos del mundo normal; WorldDirectoryName,
				// WorldSeed y la generacion propia de las tumbas se conservan.
				ValuesDictionary valuesDictionary = new ValuesDictionary();
				valuesDictionary.ApplyOverrides(gameInfoNode);
				parentSettings.Save(valuesDictionary, true);
				// El clima de las tumbas sigue apagado, venga del mundo que venga.
				valuesDictionary.SetValue<bool>("AreWeatherEffectsEnabled", false);
				gameInfoNode.RemoveNodes();
				valuesDictionary.Save(gameInfoNode);
				using (Stream stream = Storage.OpenFile(projectPath, OpenFileMode.Create))
				{
					XmlUtils.SaveXmlToStream(projectNode, stream, null, true);
				}
				// Que este Update ya muerto no arrastre a ningun cuerpo que
				// estaba hundiendose en el charco hacia el otro mundo.
				this.m_sinkTimers.Clear();
				WorldInfo worldInfo = WorldsManager.GetWorldInfo(directoryName);
				if (worldInfo == null)
				{
					return false;
				}
				GameManager.LoadProject(worldInfo, player.GameWidget.ParentWidget as GamesWidget);
				return true;
			}
			catch (Exception e)
			{
				Log.Error(e);
				return false;
			}
		}

		// Dormir en las tumbas fija el spawn aqui: desde ese momento
		// morir reaparece en la cama, no regresa al mundo original.
		private void UpdateSleepSpawnMark()
		{
			if (this.m_subsystemPlayers == null || this.m_subsystemPlayers.ComponentPlayers.Count == 0)
			{
				return;
			}
			ComponentPlayer player = this.m_subsystemPlayers.ComponentPlayers[0];
			ComponentSleep sleep = player == null ? null : player.Entity.FindComponent<ComponentSleep>();
			bool sleeping = sleep != null && sleep.IsSleeping;
			if (this.m_wasSleeping && !sleeping)
			{
				this.m_hasTumbasSpawn = true;
			}
			this.m_wasSleeping = sleeping;
		}

		// Sin spawn propio en las tumbas, morir regresa al mundo
		// original. Con cama puesta aqui, reaparece aqui y esto
		// no hace nada.
		private void UpdateDeathExpulsion(float dt)
		{
			if (this.m_hasTumbasSpawn)
			{
				return;
			}
			if (this.m_subsystemPlayers == null || this.m_subsystemPlayers.ComponentPlayers.Count == 0)
			{
				return;
			}
			if (this.m_subsystemGameInfo.WorldSettings.GameMode == GameMode.Cruel)
			{
				return;
			}
			if (this.m_subsystemGameInfo.WorldSettings.GameMode == GameMode.Adventure
				&& !this.m_subsystemGameInfo.WorldSettings.IsAdventureRespawnAllowed)
			{
				return;
			}
			ComponentPlayer player = this.m_subsystemPlayers.ComponentPlayers[0];
			if (player == null || player.ComponentBody == null || player.ComponentHealth == null
				|| player.ComponentHealth.Health > 0f)
			{
				this.m_deathTimer = 0f;
				return;
			}
			this.m_deathTimer += dt;
			this.m_overlayTargets[player] = MathUtils.Saturate(this.m_deathTimer / 2.5f);
			if (this.m_deathTimer < 2.5f)
			{
				return;
			}
			this.m_deathTimer = 0f;
			int x;
			int y;
			int z;
			if (this.m_activePortals.Count > 0)
			{
				var portal = this.m_activePortals.First();
				x = portal.Item1;
				y = portal.Item2;
				z = portal.Item3;
			}
			else
			{
				x = (int)Math.Floor(player.ComponentBody.Position.X);
				y = (int)Math.Floor(player.ComponentBody.Position.Y);
				z = (int)Math.Floor(player.ComponentBody.Position.Z);
			}
			this.SwitchWorld(player.ComponentBody, x, y, z, true);
		}
		private SubsystemParticles m_subsystemParticles;

		private Random m_random = new Random();

		private bool m_whisperEventActive;

		private float m_whisperEventTimer = 240f;

		private float m_whisperParticleTimer;
		private SubsystemBodies m_subsystemBodies;

		private SubsystemAudio m_subsystemAudio;

		private SubsystemPlayers m_subsystemPlayers;

		private SubsystemGameInfo m_subsystemGameInfo;

		private SubsystemWeather m_subsystemWeather;

		private SubsystemSky m_subsystemSky;

		private SubsystemPickables m_subsystemPickables;

		private Dictionary<Pickable, float> m_pickableTimers = new Dictionary<Pickable, float>();

		private string m_originWorldName;

		private float m_scanTimer;
		private bool m_checkedPlayerMarker;
		private bool m_playerInTumbasMoradas;

		private bool m_changingPool;

		private Dictionary<(int, int, int), int[]> m_originalCenters
			= new Dictionary<(int, int, int), int[]>();

		private Dictionary<ComponentPlayer, float> m_whisperTimers
			= new Dictionary<ComponentPlayer, float>();

		private HashSet<(int, int, int)> m_activePortals
	= new HashSet<(int, int, int)>();

		private HashSet<(int, int, int)> m_claimedGravestones
			= new HashSet<(int, int, int)>();

		private Dictionary<ComponentBody, float> m_sinkTimers
			= new Dictionary<ComponentBody, float>();

		private Dictionary<ComponentBody, float> m_crossingCooldowns
			= new Dictionary<ComponentBody, float>();

		private Dictionary<ComponentPlayer, float> m_overlayFactors
			= new Dictionary<ComponentPlayer, float>();

		private Dictionary<ComponentPlayer, float> m_overlayTargets
			= new Dictionary<ComponentPlayer, float>();

		private HashSet<ComponentPlayer> m_arrivedOnce
			= new HashSet<ComponentPlayer>();

		private float m_zoneMessageTimer = 9f;

		private Dictionary<ComponentPlayer, int> m_lastZones
			= new Dictionary<ComponentPlayer, int>();

		private Dictionary<ComponentPlayer, float> m_zoneMessageCooldowns
			= new Dictionary<ComponentPlayer, float>();
		private float m_climateTimer;

		private float m_deathTimer;

		private bool m_sealMarble;
		private bool m_sealClay;
		private bool m_sealBasalt;
		private bool m_consumingFinalAltar;
		private float m_minionTimer = 20f;
		private float m_gameModeTimer;
		private bool m_hasTumbasSpawn;
		private bool m_wasSleeping;
		private int m_parentProjectHash;
	}
}
