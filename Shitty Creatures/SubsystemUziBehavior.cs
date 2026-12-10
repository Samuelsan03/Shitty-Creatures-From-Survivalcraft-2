using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Engine;
using TemplatesDatabase;
using static Game.UziBlock;

namespace Game
{
	// Token: 0x0200003A RID: 58
	public class SubsystemUziBehavior : SubsystemBlockBehavior
	{
		// Token: 0x1700001C RID: 28
		// (get) Token: 0x0600013A RID: 314 RVA: 0x0000F6BC File Offset: 0x0000D8BC
		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					BlocksManager.GetBlockIndex(typeof(UziBlock), true, false)
				};
			}
		}

		// Token: 0x0600013B RID: 315 RVA: 0x0000F6E8 File Offset: 0x0000D8E8
		private const int MaxBullets = 30;
		private const float FireInterval = 0.1f; // 600 rpm real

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
			m_UziBlockIndex = BlocksManager.GetBlockIndex<UziBlock>(false, false);
			m_UziBulletBlockIndex = BlocksManager.GetBlockIndex<UziBullet>(false, false);
		}

		// Campos nuevos:
		private int m_UziBlockIndex;
		private int m_UziBulletBlockIndex;

		// Token: 0x0600013C RID: 316 RVA: 0x0000F784 File Offset: 0x0000D984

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

			if (Terrain.ExtractContents(slotValue) != m_UziBlockIndex || slotCount <= 0)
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
				(componentMiner.ComponentCreature.ComponentBody.IsSneaking
					? 0.01
					: 0.03)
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

			UziState uziState = UziBlock.GetUziState(data);
			int bulletNum = UziBlock.GetBulletNum(data);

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

						if (uziState == UziState.Loaded && bulletNum > 0)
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
												FirearmProjectileBlock.FirearmProjectileType.UZI));

								Vector3 spreadSize = new Vector3(0.010f, 0.010f, 0.040f);

								Vector3 spread =
										m_random.Float(-spreadSize.X, spreadSize.X) * right
										+ m_random.Float(-spreadSize.Y, spreadSize.Y) * up
										+ m_random.Float(-spreadSize.Z, spreadSize.Z) * dir;

								m_subsystemProjectiles.FireProjectile(
										projectileValue,
										muzzle,
										320f * (dir + spread),
										Vector3.Zero,
										componentMiner.ComponentCreature);

								m_subsystemAudio.PlaySound(
										"Audio/Armas/Uzi fuego",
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

								int newData = UziBlock.SetBulletNum(data, remaining);

								newData = UziBlock.SetUziState(
										newData,
										remaining > 0 ? UziState.Loaded : UziState.Empty);

								newValue = Terrain.MakeBlockValue(
										m_UziBlockIndex,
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
									firstPersonModel.ItemRotationOrder = new Vector3(-0.8f, 0f, 0f);
							}
						}
						else if (uziState == UziState.Empty)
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
											"UziBullet:0",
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


		// Token: 0x0600013D RID: 317 RVA: 0x0000FFA8 File Offset: 0x0000E1A8
		public override int GetProcessInventoryItemCapacity(IInventory inventory, int slotIndex, int value)
		{
			if (value == m_UziBulletBlockIndex &&
				UziBlock.GetBulletNum(Terrain.ExtractData(inventory.GetSlotValue(slotIndex))) < MaxBullets)
			{
				return 1;
			}

			return 0;
		}

		// Token: 0x0600013E RID: 318 RVA: 0x0000FFF8 File Offset: 0x0000E1F8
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

			int bulletNum = UziBlock.GetBulletNum(data);

			if (bulletNum < MaxBullets)
			{
				processedValue = 0;
				processedCount = 0;

				int newData = UziBlock.SetBulletNum(data, MaxBullets);

				newData = UziBlock.SetUziState(
					newData,
					UziState.Loaded);

				int newValue = Terrain.MakeBlockValue(
					m_UziBlockIndex,
					0,
					newData);

				inventory.RemoveSlotItems(slotIndex, 1);
				inventory.AddSlotItems(slotIndex, newValue, 1);

				// Sonido de recarga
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

		// Token: 0x0400011B RID: 283
		public SubsystemTerrain m_subsystemTerrain;

		// Token: 0x0400011C RID: 284
		public SubsystemTime m_subsystemTime;

		// Token: 0x0400011D RID: 285
		public SubsystemProjectiles m_subsystemProjectiles;

		// Token: 0x0400011E RID: 286
		public SubsystemParticles m_subsystemParticles;

		// Token: 0x0400011F RID: 287
		public SubsystemAudio m_subsystemAudio;

		// Token: 0x04000120 RID: 288
		private SubsystemGameInfo m_subsystemGameInfo;

		// Token: 0x04000121 RID: 289
		public SubsystemNoise m_subsystemNoise;

		// Token: 0x04000122 RID: 290
		public Game.Random m_random = new Game.Random();

		// Token: 0x04000123 RID: 291
		public Dictionary<ComponentMiner, double> m_aimStartTimes = new Dictionary<ComponentMiner, double>();

		// Token: 0x04000124 RID: 292
		public bool fire;
	}
}
