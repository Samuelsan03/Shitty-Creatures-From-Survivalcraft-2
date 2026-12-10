using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Engine;
using TemplatesDatabase;
using static Game.FX05Block;

namespace Game
{
	// Token: 0x02000031 RID: 49
	public class SubsystemFX05Behavior : SubsystemBlockBehavior
	{
		// Token: 0x17000013 RID: 19
		// (get) Token: 0x06000104 RID: 260 RVA: 0x0000A298 File Offset: 0x00008498
		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					BlocksManager.GetBlockIndex(typeof(FX05Block), true, false)
				};
			}
		}

		// Token: 0x06000105 RID: 261 RVA: 0x0000A2C4 File Offset: 0x000084C4
		private const int MaxBullets = 30;
		private const float FireInterval = 0.08f; // 750 rpm real

		public override void Load(ValuesDictionary valuesDictionary)
		{
			base.Load(valuesDictionary);
			m_subsystemTerrain = Project.FindSubsystem<SubsystemTerrain>(true);
			m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemProjectiles = Project.FindSubsystem<SubsystemProjectiles>(true);
			m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
			m_subsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);
			m_subsystemNoise = Project.FindSubsystem<SubsystemNoise>(true);
			m_subsystemGameInfo = Project.FindSubsystem<SubsystemGameInfo>(true);
			m_FX05BlockIndex = BlocksManager.GetBlockIndex<FX05Block>(false, false);
			m_FX05BulletBlockIndex = BlocksManager.GetBlockIndex<FX05Bullet>(false, false);
		}

		// Campos nuevos:
		private int m_FX05BlockIndex;
		private int m_FX05BulletBlockIndex;

		// Token: 0x06000106 RID: 262 RVA: 0x0000A360 File Offset: 0x00008560

		public override bool OnAim(Ray3 aim, ComponentMiner componentMiner, AimState state)
		{
			Vector3 direction = aim.Direction;
			IInventory inventory = componentMiner.Inventory;

			if (inventory == null)
				return false;

			int activeSlotIndex = inventory.ActiveSlotIndex;

			if (activeSlotIndex < 0)
				return false;

			int slotValue = inventory.GetSlotValue(activeSlotIndex);
			int slotCount = inventory.GetSlotCount(activeSlotIndex);

			if (Terrain.ExtractContents(slotValue) != m_FX05BlockIndex || slotCount <= 0)
				return false;

			int data = Terrain.ExtractData(slotValue);
			int newValue = slotValue;

			double gameTime;

			if (!m_aimStartTimes.TryGetValue(componentMiner, out gameTime))
			{
				gameTime = m_subsystemTime.GameTime;
				m_aimStartTimes[componentMiner] = gameTime;
			}

			float aimDuration = (float)(m_subsystemTime.GameTime - gameTime);
			float time = (float)MathUtils.Remainder(m_subsystemTime.GameTime, 1000.0);

			Vector3 v = (float)(
				(componentMiner.ComponentCreature.ComponentBody.IsSneaking ? 0.01 : 0.03)
				+ 0.2 * (double)MathUtils.Saturate((aimDuration - 6.5f) / 40f))
				* new Vector3
				{
					X = SimplexNoise.OctavedNoise(time, 2f, 3, 2f, 0.5f, false),
					Y = SimplexNoise.OctavedNoise(time + 100f, 2f, 3, 2f, 0.5f, false),
					Z = SimplexNoise.OctavedNoise(time + 200f, 2f, 3, 2f, 0.5f, false)
				};

			if (aimDuration > 1f)
			{
				if (0.2f * aimDuration < 1.2f)
					direction.Y += 0.1f * (aimDuration - 1f);
				else
					direction.Y += 0.3f;
			}

			direction = Vector3.Normalize(direction + v * 2f);

			ComponentFirstPersonModel firstPersonModel =
				componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();

			ComponentPlayer player = componentMiner.ComponentPlayer;

			FX05State fxState = FX05Block.GetFX05State(data);
			int bulletNum = FX05Block.GetBulletNum(data);

			switch (state)
			{
				case AimState.InProgress:
					{
						if (firstPersonModel != null)
						{
							if (player != null)
								player.ComponentAimingSights.ShowAimingSights(aim.Position, direction);

							firstPersonModel.ItemOffsetOrder = new Vector3(-0.21f, 0.15f, 0.08f);
							firstPersonModel.ItemRotationOrder = new Vector3(-0.7f, 0f, 0f);
						}

						componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 1.4f;

						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder =
							new Vector3(-0.08f, -0.08f, 0.07f);

						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder =
							new Vector3(-1.7f, 0f, 0f);

						if (fxState == FX05State.Loaded && bulletNum > 0)
						{
							double lastFire;
							if (!m_lastFireTimes.TryGetValue(componentMiner, out lastFire))
								lastFire = -1000.0;
							if (m_subsystemTime.GameTime - lastFire >= FireInterval)
							{
								m_lastFireTimes[componentMiner] = m_subsystemTime.GameTime;

								Vector3 muzzle =
										componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition
										+ componentMiner.ComponentCreature.ComponentBody.Matrix.Right * 0.3f
										- componentMiner.ComponentCreature.ComponentBody.Matrix.Up * 0.2f;

								Vector3 dir = Vector3.Normalize(muzzle + direction * 10f - muzzle);

								Vector3 right = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY));
								Vector3 up = Vector3.Normalize(Vector3.Cross(dir, right));

								int projectileValue = Terrain.MakeBlockValue(
										BlocksManager.GetBlockIndex(typeof(FirearmProjectileBlock), true, false),
										0,
										FirearmProjectileBlock.SetProjectileType(
												0,
												FirearmProjectileBlock.FirearmProjectileType.FX05));

								Vector3 spreadSize = new Vector3(0.009f, 0.009f, 0.04f);

								Vector3 spread =
										m_random.Float(-spreadSize.X, spreadSize.X) * right
										+ m_random.Float(-spreadSize.Y, spreadSize.Y) * up
										+ m_random.Float(-spreadSize.Z, spreadSize.Z) * dir;

								m_subsystemProjectiles.FireProjectile(
										projectileValue,
										muzzle,
										310f * (dir + spread),
										Vector3.Zero,
										componentMiner.ComponentCreature);

								m_subsystemAudio.PlaySound(
										"Audio/Armas/FX05",
										1f,
										m_random.Float(-0.1f, 0.1f),
										componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition,
										10f,
										true);

								Vector3 viewDir = player != null ? Vector3.Normalize(player.GameWidget.ActiveCamera.ViewDirection) : direction;

								m_subsystemParticles.AddParticleSystem(
										new GunFireParticleSystem(
												m_subsystemTerrain,
												muzzle + 1.3f * viewDir,
												viewDir),
										false);

								m_subsystemNoise.MakeNoise(muzzle, 1f, 40f);

								int remaining = bulletNum - 1;

								int newData = FX05Block.SetBulletNum(data, remaining);

								newData = FX05Block.SetFX05State(
										newData,
										remaining > 0 ? FX05State.Loaded : FX05State.Empty);

								newValue = Terrain.MakeBlockValue(
										m_FX05BlockIndex,
										0,
										newData);

								if (player != null)
								{
									player.ComponentGui.DisplaySmallMessage(
											remaining.ToString(),
											Color.White,
											true,
											false);
								}

								if (firstPersonModel != null)
									firstPersonModel.ItemRotationOrder = new Vector3(-0.85f, 0f, 0f);
							}
						}
						else if (fxState == FX05State.Empty)
						{
							double lastEmpty;
							if (!m_lastEmptyTimes.TryGetValue(componentMiner, out lastEmpty))
								lastEmpty = -1000.0;
							if (m_subsystemTime.GameTime - lastEmpty >= 0.5)
							{
								m_lastEmptyTimes[componentMiner] = m_subsystemTime.GameTime;

								m_subsystemAudio.PlaySound(
										"Audio/Armas/Empty fire",
										1f,
										m_random.Float(-0.1f, 0.1f),
										componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition,
										3f,
										true);

								if (player != null)
								{
									string bulletName = LanguageControl.Get(
											"Blocks",
											"FX05Bullet:0",
											"DisplayName");

									player.ComponentGui.DisplaySmallMessage(
											LanguageControl.Get("Messages", "NeedAmmo").Replace("{0}", bulletName),
											Color.White,
											true,
											false);
								}
							}
						}

						break;
					}

				case AimState.Cancelled:
				case AimState.Completed:
					{
						m_aimStartTimes.Remove(componentMiner);

						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = Vector3.Zero;
						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = Vector3.Zero;
						componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 0f;

						if (firstPersonModel != null)
						{
							firstPersonModel.ItemOffsetOrder = Vector3.Zero;
							firstPersonModel.ItemRotationOrder = Vector3.Zero;
						}

						break;
					}
			}

			if (state == AimState.InProgress && newValue != slotValue)
			{
				inventory.RemoveSlotItems(activeSlotIndex, 1);
				inventory.AddSlotItems(activeSlotIndex, newValue, 1);
			}

			return false;
		}

		// Token: 0x06000107 RID: 263 RVA: 0x0000AB84 File Offset: 0x00008D84
		public override int GetProcessInventoryItemCapacity(
	IInventory inventory,
	int slotIndex,
	int value)
		{
			if (value == m_FX05BulletBlockIndex &&
				FX05Block.GetBulletNum(
					Terrain.ExtractData(inventory.GetSlotValue(slotIndex))) < MaxBullets)
			{
				return 1;
			}

			return 0;
		}

		// Token: 0x06000108 RID: 264 RVA: 0x0000ABD4 File Offset: 0x00008DD4
		public override void ProcessInventoryItem(
	IInventory inventory,
	int slotIndex,
	int value,
	int count,
	int processCount,
	out int processedValue,
	out int processedCount)
		{
			processedValue = value;
			processedCount = count;

			int currentValue = inventory.GetSlotValue(slotIndex);
			int data = Terrain.ExtractData(currentValue);

			int bulletNum = FX05Block.GetBulletNum(data);

			if (bulletNum < MaxBullets)
			{
				processedValue = 0;
				processedCount = 0;

				int newData = FX05Block.SetBulletNum(data, MaxBullets);

				newData = FX05Block.SetFX05State(
					newData,
					FX05State.Loaded);

				int newValue = Terrain.MakeBlockValue(
					m_FX05BlockIndex,
					0,
					newData);

				inventory.RemoveSlotItems(slotIndex, 1);
				inventory.AddSlotItems(slotIndex, newValue, 1);

				var subsystemPlayers = base.Project.FindSubsystem<SubsystemPlayers>(true);

				if (subsystemPlayers != null && m_subsystemAudio != null)
				{
					for (int i = 0; i < subsystemPlayers.ComponentPlayers.Count; i++)
					{
						var componentPlayer = subsystemPlayers.ComponentPlayers[i];

						if (componentPlayer != null &&
							componentPlayer.ComponentMiner != null &&
							componentPlayer.ComponentMiner.Inventory == inventory)
						{
							Vector3 position = componentPlayer.ComponentCreatureModel.EyePosition;

							m_subsystemAudio.PlaySound(
								"Audio/Armas/reload",
								1f,
								m_random.Float(-0.1f, 0.1f),
								position,
								5f,
								true);

							break;
						}
					}
				}
			}
		}

		public Dictionary<ComponentMiner, double> m_lastFireTimes = new Dictionary<ComponentMiner, double>();
		public Dictionary<ComponentMiner, double> m_lastEmptyTimes = new Dictionary<ComponentMiner, double>();

		// Token: 0x040000C1 RID: 193
		public SubsystemTerrain m_subsystemTerrain;

		// Token: 0x040000C2 RID: 194
		public SubsystemTime m_subsystemTime;

		// Token: 0x040000C3 RID: 195
		public SubsystemProjectiles m_subsystemProjectiles;

		// Token: 0x040000C4 RID: 196
		public SubsystemParticles m_subsystemParticles;

		// Token: 0x040000C5 RID: 197
		public SubsystemAudio m_subsystemAudio;

		// Token: 0x040000C6 RID: 198
		private SubsystemGameInfo m_subsystemGameInfo;

		// Token: 0x040000C7 RID: 199
		public SubsystemNoise m_subsystemNoise;

		// Token: 0x040000C8 RID: 200
		public Game.Random m_random = new Game.Random();

		// Token: 0x040000C9 RID: 201
		public Dictionary<ComponentMiner, double> m_aimStartTimes = new Dictionary<ComponentMiner, double>();

		// Token: 0x040000CA RID: 202
		public bool fire;
	}
}
