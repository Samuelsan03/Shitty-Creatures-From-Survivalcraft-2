using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Engine;
using TemplatesDatabase;
using static Game.SPAS12Block;

namespace Game
{
	public class SubsystemSPAS12Behavior : SubsystemBlockBehavior
	{
		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					BlocksManager.GetBlockIndex(typeof(SPAS12Block), true, false)
				};
			}
		}

		private const int MaxBullets = 8;
		private const int Pellets = 8;
		private const float FireInterval = 0.25f; // 240 rpm semi-auto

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
			m_SPAS12BlockIndex = BlocksManager.GetBlockIndex<SPAS12Block>(false, false);
			m_SPAS12BulletBlockIndex = BlocksManager.GetBlockIndex<SPAS12BulletBlock>(false, false);
		}

		// Campos nuevos:
		private int m_SPAS12BlockIndex;
		private int m_SPAS12BulletBlockIndex;

		private bool GetCanFire(ComponentMiner componentMiner, float interval)
		{
			double lastFireTime;
			if (!m_lastFireTimes.TryGetValue(componentMiner, out lastFireTime))
			{
				lastFireTime = -1.0;
			}
			if (m_subsystemTime.GameTime - lastFireTime >= interval)
			{
				m_lastFireTimes[componentMiner] = m_subsystemTime.GameTime;
				return true;
			}
			return false;
		}

		public override bool OnAim(Ray3 aim, ComponentMiner componentMiner, AimState state)
		{
			IInventory inventory = componentMiner.Inventory;
			if (inventory != null)
			{
				int activeSlotIndex = inventory.ActiveSlotIndex;
				if (activeSlotIndex >= 0)
				{
					int slotValue = inventory.GetSlotValue(activeSlotIndex);
					int slotCount = inventory.GetSlotCount(activeSlotIndex);
					int contents = Terrain.ExtractContents(slotValue);
					int newValue = slotValue;

					if (contents == m_SPAS12BlockIndex && slotCount > 0)
					{
						double aimStartTime;
						if (!m_aimStartTimes.TryGetValue(componentMiner, out aimStartTime))
						{
							aimStartTime = m_subsystemTime.GameTime;
							m_aimStartTimes[componentMiner] = aimStartTime;
						}
						float aimTime = (float)(m_subsystemTime.GameTime - aimStartTime);
						float noiseTime = (float)MathUtils.Remainder(m_subsystemTime.GameTime, 1000.0);
						Vector3 noise = (float)((componentMiner.ComponentCreature.ComponentBody.IsCrouching ? 0.01 : 0.03)
							+ 0.2 * (double)MathUtils.Saturate((aimTime - 2.5f) / 6f)) * new Vector3
							{
								X = SimplexNoise.OctavedNoise(noiseTime, 2f, 3, 2f, 0.5f, false),
								Y = SimplexNoise.OctavedNoise(noiseTime + 100f, 2f, 3, 2f, 0.5f, false),
								Z = SimplexNoise.OctavedNoise(noiseTime + 200f, 2f, 3, 2f, 0.5f, false)
							};
						if (aimTime > 1f)
						{
							if (0.2f * aimTime < 1.2f)
							{
								aim.Direction.Y += 0.1f * (aimTime - 1f);
							}
							else
							{
								aim.Direction.Y += 0.3f;
							}
						}
						aim.Direction = Vector3.Normalize(aim.Direction + noise * 2f);

						int data = Terrain.ExtractData(slotValue);
						SPAS12State spasState = SPAS12Block.GetSPAS12State(data);
						int bulletNum = SPAS12Block.GetBulletNum(data);

						switch (state)
						{
							case AimState.InProgress:
								{
									ComponentFirstPersonModel firstPersonModel =
										componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();
									if (firstPersonModel != null)
									{
										ComponentPlayer player = componentMiner.ComponentPlayer;
										if (player != null)
										{
											player.ComponentAimingSights.ShowAimingSights(aim.Position, aim.Direction);
										}
										firstPersonModel.ItemOffsetOrder = new Vector3(-0.21f, 0.15f, 0.08f);
										firstPersonModel.ItemRotationOrder = new Vector3(-0.7f, 0f, 0f);
									}
									componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 1.4f;
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder =
										new Vector3(-0.08f, -0.08f, 0.07f);
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder =
										new Vector3(-1.7f, 0f, 0f);

									// FIX: disparo aquí, donde Periodic sí funciona
									if (spasState == SPAS12State.Loaded && bulletNum > 0)
									{
										if (GetCanFire(componentMiner, FireInterval))
										{
											Vector3 muzzle =
												componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition
												+ componentMiner.ComponentCreature.ComponentBody.Matrix.Right * 0.3f
												- componentMiner.ComponentCreature.ComponentBody.Matrix.Up * 0.2f;
											Vector3 dir = Vector3.Normalize(muzzle + aim.Direction * 10f - muzzle);
											Vector3 right = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY));
											Vector3 up = Vector3.Normalize(Vector3.Cross(dir, right));

											int projectileValue = Terrain.MakeBlockValue(
												BlocksManager.GetBlockIndex(typeof(FirearmProjectileBlock), true, false),
												0,
												FirearmProjectileBlock.SetProjectileType(0, FirearmProjectileBlock.FirearmProjectileType.SPAS12));

											Vector3 spreadSize = new Vector3(0.09f, 0.09f, 0.02f);
											for (int i = 0; i < Pellets; i++)
											{
												Vector3 spread =
													m_random.Float(-spreadSize.X, spreadSize.X) * right
													+ m_random.Float(-spreadSize.Y, spreadSize.Y) * up
													+ m_random.Float(-spreadSize.Z, spreadSize.Z) * dir;
												m_subsystemProjectiles.FireProjectile(projectileValue, muzzle, 280f * (dir + spread), Vector3.Zero, componentMiner.ComponentCreature);
											}

											m_subsystemAudio.PlaySound("Audio/Armas/SPAS 12 fuego", 1.5f, m_random.Float(-0.1f, 0.1f),
												componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 10f, true);

											ComponentPlayer player2 = componentMiner.ComponentPlayer;
											m_subsystemParticles.AddParticleSystem(new GunFireParticleSystem(m_subsystemTerrain, muzzle + 1.3f * dir, dir), false);
											m_subsystemNoise.MakeNoise(muzzle, 1f, 40f);

											int remaining = bulletNum - 1;
											int newData = SPAS12Block.SetSPAS12State(SPAS12Block.SetBulletNum(data, remaining),
												remaining > 0 ? SPAS12State.Loaded : SPAS12State.Empty);
											newValue = Terrain.MakeBlockValue(m_SPAS12BlockIndex, 0, newData);

											if (player2 != null)
											{
												player2.ComponentGui.DisplaySmallMessage(remaining.ToString(CultureInfo.InvariantCulture), Color.White, true, false);
											}
											if (firstPersonModel != null)
											{
												firstPersonModel.ItemRotationOrder = new Vector3(-1.3f, 0f, 0f);
											}
										}
									}
									else if (spasState == SPAS12State.Empty)
									{
										// FIX: en InProgress el Periodic de 0.5 sí funciona
										if (GetCanFire(componentMiner, 0.5f))
										{
											m_subsystemAudio.PlaySound("Audio/Armas/Empty fire", 1f, m_random.Float(-0.1f, 0.1f),
												componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 3f, true);
											ComponentPlayer player3 = componentMiner.ComponentPlayer;
											if (player3 != null)
											{
												string bulletName = LanguageControl.Get("Blocks", "SPAS12BulletBlock:0", "DisplayName");
												player3.ComponentGui.DisplaySmallMessage(
													LanguageControl.Get("Messages", "NeedAmmo").Replace("{0}", bulletName),
													Color.White, true, false);
											}
										}
									}
									break;
								}

							case AimState.Cancelled:
								{
									m_aimStartTimes.Remove(componentMiner);
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = Vector3.Zero;
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = Vector3.Zero;
									componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 0f;
									ComponentFirstPersonModel firstPersonModel =
										componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();
									if (firstPersonModel != null)
									{
										firstPersonModel.ItemOffsetOrder = Vector3.Zero;
										firstPersonModel.ItemRotationOrder = Vector3.Zero;
									}
									break;
								}

							case AimState.Completed:
								{
									// FIX: ya NO dispara aquí, solo resetea
									m_aimStartTimes.Remove(componentMiner);
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = Vector3.Zero;
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = Vector3.Zero;
									componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 0f;
									ComponentFirstPersonModel firstPersonModel =
										componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();
									if (firstPersonModel != null)
									{
										firstPersonModel.ItemOffsetOrder = Vector3.Zero;
										firstPersonModel.ItemRotationOrder = Vector3.Zero;
									}
									break;
								}
						}

						// Una sola escritura, igual que AK / Uzi / FX-05
						if (state == AimState.InProgress && newValue != slotValue)
						{
							inventory.RemoveSlotItems(activeSlotIndex, 1);
							inventory.AddSlotItems(activeSlotIndex, newValue, 1);
						}
					}
				}
			}
			return false;
		}

		public override int GetProcessInventoryItemCapacity(IInventory inventory, int slotIndex, int value)
		{
			if (value == m_SPAS12BulletBlockIndex &&
				SPAS12Block.GetBulletNum(Terrain.ExtractData(inventory.GetSlotValue(slotIndex))) < MaxBullets)
			{
				return 1;
			}

			return 0;
		}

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

			int bulletNum = SPAS12Block.GetBulletNum(data);

			if (bulletNum < MaxBullets)
			{
				processedValue = 0;
				processedCount = 0;

				int newData = SPAS12Block.SetBulletNum(data, MaxBullets);

				newData = SPAS12Block.SetSPAS12State(
					newData,
					SPAS12State.Loaded);

				int newValue = Terrain.MakeBlockValue(
					m_SPAS12BlockIndex,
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

		public SubsystemTerrain m_subsystemTerrain;
		public SubsystemTime m_subsystemTime;
		public SubsystemProjectiles m_subsystemProjectiles;
		public SubsystemParticles m_subsystemParticles;
		public SubsystemAudio m_subsystemAudio;
		private SubsystemGameInfo m_subsystemGameInfo;
		public SubsystemNoise m_subsystemNoise;
		public Game.Random m_random = new Game.Random();
		public Dictionary<ComponentMiner, double> m_aimStartTimes = new Dictionary<ComponentMiner, double>();
		public Dictionary<ComponentMiner, double> m_lastFireTimes = new Dictionary<ComponentMiner, double>();
		public bool fire;
	}
}
