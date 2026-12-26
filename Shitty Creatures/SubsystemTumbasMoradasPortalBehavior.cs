using System;
using System.Collections.Generic;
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
		public const int PurpleColor = 10;

		public const float SinkDuration = 1.6f;

		// El otro lado vive en el mismo mundo, desplazado en X, para conservar
		// jugador, inventario y criaturas. En un mundo separado naceria otro jugador.
		public const int DimensionOffsetX = 100000;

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
					BlocksManager.GetBlockIndex<TumbasMoradasPoolBlock>(false, false)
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
		}

		public override void OnBlockGenerated(int value, int x, int y, int z, bool isLoaded)
		{
			this.EvaluateAround(x, y, z, false);
		}

		public override void OnBlockAdded(int value, int oldValue, int x, int y, int z)
		{
			this.EvaluateAround(x, y, z, true);
		}

		public override void OnBlockRemoved(int value, int newValue, int x, int y, int z)
		{
			this.EvaluateAround(x, y, z, true);
		}

		public override void OnBlockModified(int value, int oldValue, int x, int y, int z)
		{
			this.EvaluateAround(x, y, z, true);
		}

		public override void OnNeighborBlockChanged(int x, int y, int z, int neighborX, int neighborY, int neighborZ)
		{
			this.EvaluateCenter(x, y, z, true);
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
				this.m_scanTimer = 0.5f;
				this.ScanNearPlayers();
				this.ValidateActivePortals();
			}

			this.UpdateSinking(dt);
			this.UpdatePendingArrivals();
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
						LanguageControl.Get("SubsystemTumbasMoradasPortalBehavior", 3),
						new Color(190, 160, 230),
						false,
						true);
				}
			}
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
					bool isPool = BlocksManager.Blocks[contents] is TumbasMoradasPoolBlock;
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

			return this.IsGravestone(x + 2, y + 1, z)
				&& this.IsGravestone(x - 2, y + 1, z)
				&& this.IsGravestone(x, y + 1, z + 2)
				&& this.IsGravestone(x, y + 1, z - 2);
		}

		private bool IsGravestone(int x, int y, int z)
		{
			int value = base.SubsystemTerrain.Terrain.GetCellValue(x, y, z);
			int contents = Terrain.ExtractContents(value);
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

				int poolIndex = BlocksManager.GetBlockIndex<TumbasMoradasPoolBlock>(false, false);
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
								player.ComponentGui.DisplaySmallMessage(LanguageControl.Get("SubsystemTumbasMoradasPortalBehavior", 0), new Color(220, 190, 255), false, true);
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
							if (BlocksManager.Blocks[contents] is TumbasMoradasPoolBlock)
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
								player.ComponentGui.DisplaySmallMessage(LanguageControl.Get("SubsystemTumbasMoradasPortalBehavior", 4), new Color(220, 190, 255), false, true);
							}
						}
					}
				}
			}
		}

		private void ScanNearPlayers()
		{
			if (this.m_subsystemPlayers == null)
			{
				return;
			}

			foreach (ComponentPlayer player in this.m_subsystemPlayers.ComponentPlayers)
			{
				if (player == null || player.ComponentBody == null)
				{
					continue;
				}

				Vector3 position = player.ComponentBody.Position;
				int centerX = (int)MathF.Floor(position.X);
				int centerY = (int)MathF.Floor(position.Y);
				int centerZ = (int)MathF.Floor(position.Z);

				for (int x = centerX - 8; x <= centerX + 8; x++)
				{
					for (int z = centerZ - 8; z <= centerZ + 8; z++)
					{
						for (int y = centerY - 3; y <= centerY + 2; y++)
						{
							if (this.IsRitualCenter(x, y, z))
							{
								this.EvaluateCenter(x, y, z, false);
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
				this.EvaluateCenter(key.Item1, key.Item2, key.Item3, true);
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

			int destinationX = x < DimensionOffsetX / 2 ? x + DimensionOffsetX : x - DimensionOffsetX;
			this.m_pendingArrivals[body] = (destinationX, z);

			// Queda suspendido sobre el destino hasta que el chunk cargue.
			body.Position = new Vector3(destinationX + 0.5f, 200f, z + 0.5f);
			body.Velocity = Vector3.Zero;
		}

		private void UpdatePendingArrivals()
		{
			if (this.m_pendingArrivals.Count == 0)
			{
				return;
			}

			List<ComponentBody> bodies = new List<ComponentBody>(this.m_pendingArrivals.Keys);
			foreach (ComponentBody body in bodies)
			{
				(int, int) destination = this.m_pendingArrivals[body];
				int destinationX = destination.Item1;
				int destinationZ = destination.Item2;

				if (body == null || body.Entity == null)
				{
					this.m_pendingArrivals.Remove(body);
					continue;
				}

				TerrainChunk chunk = base.SubsystemTerrain.Terrain.GetChunkAtCell(destinationX, destinationZ);
				if (chunk == null || chunk.State <= TerrainChunkState.InvalidContents4)
				{
					body.Position = new Vector3(destinationX + 0.5f, 200f, destinationZ + 0.5f);
					body.Velocity = Vector3.Zero;
					continue;
				}

				this.m_pendingArrivals.Remove(body);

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
					for (int scanY = 250; scanY >= 2; scanY--)
					{
						int scanContents = Terrain.ExtractContents(base.SubsystemTerrain.Terrain.GetCellValue(destinationX, scanY, destinationZ));
						if (BlocksManager.Blocks[scanContents] is TumbasMoradasPoolBlock)
						{
							destinationY = scanY;
							break;
						}
					}
				}
				if (destinationY < 0)
				{
					foreach (KeyValuePair<(int, int, int), int[]> pair in this.m_originalCenters)
					{
						if (pair.Key.Item1 == destinationX && pair.Key.Item3 == destinationZ)
						{
							destinationY = pair.Key.Item2;
							break;
						}
					}
				}
				if (destinationY < 0)
				{
					destinationY = base.SubsystemTerrain.Terrain.GetTopHeight(destinationX, destinationZ) + 1;
				}
				if (destinationY < 2)
				{
					destinationY = 2;
				}
				if (destinationY > 250)
				{
					destinationY = 250;
				}

				if (!this.IsRitualCenter(destinationX, destinationY, destinationZ))
				{
					int marbleIndex = BlocksManager.GetBlockIndex<MarbleBlock>(false, false);
					int gravestoneIndex = BlocksManager.GetBlockIndex<GravestoneBlock>(false, false);
					int poolIndex = BlocksManager.GetBlockIndex<TumbasMoradasPoolBlock>(false, false);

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

					var destinationKey = (destinationX, destinationY, destinationZ);
					if (!this.m_originalCenters.ContainsKey(destinationKey))
					{
						int originX = destinationX >= DimensionOffsetX / 2 ? destinationX - DimensionOffsetX : destinationX + DimensionOffsetX;
						int[] originalValues = null;
						foreach (KeyValuePair<(int, int, int), int[]> pair in this.m_originalCenters)
						{
							if (pair.Key.Item1 == originX && pair.Key.Item3 == destinationZ)
							{
								originalValues = (int[])pair.Value.Clone();
								break;
							}
						}
						if (originalValues != null)
						{
							this.m_originalCenters[destinationKey] = originalValues;
						}
					}
					this.m_activePortals.Add(destinationKey);
				}

				body.Position = new Vector3(destinationX + 2.5f, destinationY + 1f, destinationZ + 2.5f);
				body.Velocity = Vector3.Zero;
				this.m_crossingCooldowns[body] = 3f;

				ComponentPlayer player = body.Entity.FindComponent<ComponentPlayer>();
				if (player != null && destinationX >= DimensionOffsetX / 2)
				{
					this.m_overlayTargets[player] = 1f;
					if (player.ComponentGui != null)
					{
						if (!this.m_arrivedOnce.Contains(player))
						{
							this.m_arrivedOnce.Add(player);
							player.ComponentGui.DisplayLargeMessage(
								LanguageControl.Get("SubsystemTumbasMoradasPortalBehavior", 1),
								LanguageControl.Get("SubsystemTumbasMoradasPortalBehavior", 2),
								6f,
								0.5f);
							this.m_whisperTimers[player] = 7f;
						}
						else
						{
							player.ComponentGui.DisplayLargeMessage(
								LanguageControl.Get("SubsystemTumbasMoradasPortalBehavior", 1),
								LanguageControl.Get("SubsystemTumbasMoradasPortalBehavior", 5),
								5f,
								0.5f);
						}
					}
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

		private SubsystemBodies m_subsystemBodies;

		private SubsystemAudio m_subsystemAudio;

		private SubsystemPlayers m_subsystemPlayers;

		private float m_scanTimer;

		private bool m_changingPool;

		private Dictionary<(int, int, int), int[]> m_originalCenters
			= new Dictionary<(int, int, int), int[]>();

		private Dictionary<ComponentPlayer, float> m_whisperTimers
			= new Dictionary<ComponentPlayer, float>();

		private Dictionary<ComponentBody, (int, int)> m_pendingArrivals
			= new Dictionary<ComponentBody, (int, int)>();

		private HashSet<(int, int, int)> m_activePortals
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
	}
}
