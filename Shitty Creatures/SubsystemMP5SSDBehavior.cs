using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Engine;
using TemplatesDatabase;
using static Game.MP5SSDBlock;

namespace Game
{
	public class SubsystemMP5SSDBehavior : SubsystemBlockBehavior
	{
		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					BlocksManager.GetBlockIndex(typeof(MP5SSDBlock), true, false)
				};
			}
		}

		private const int MaxBullets = 30;
		private const float FireInterval = 0.086f; // 700 rpm MP5SD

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
			m_MP5SDBlockIndex = BlocksManager.GetBlockIndex<MP5SSDBlock>(false, false);
			m_MP5SDBulletBlockIndex = BlocksManager.GetBlockIndex<MP5SSDBulletBlock>(false, false);
			fire = true;
			FirearmWidget.Register(new FirearmWidget.Info
			{
				BlockIndex = m_MP5SDBlockIndex,
				WeaponNameKey = "MP5SSDBlock:0",
				AmmoNameKey = "MP5SSDBulletBlock:0",
				Type = FirearmWidget.FirearmType.Automatic,
				Capacity = MaxBullets,
				FireInterval = FireInterval,
				ProjectileSpeed = 290f,
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.MP5SD,
				GetBulletNum = MP5SSDBlock.GetBulletNum
			});
		}

		public override bool OnEditInventoryItem(IInventory inventory, int slotIndex, ComponentPlayer componentPlayer)
		{
			return FirearmWidget.TryToggle(inventory, slotIndex, componentPlayer);
		}

		private int m_MP5SDBlockIndex;
		private int m_MP5SDBulletBlockIndex;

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

					if (contents == m_MP5SDBlockIndex && slotCount > 0)
					{
						double aimStartTime;
						if (!m_aimStartTimes.TryGetValue(componentMiner, out aimStartTime))
						{
							aimStartTime = m_subsystemTime.GameTime;
							m_aimStartTimes[componentMiner] = aimStartTime;
						}
						float aimTime = (float)(m_subsystemTime.GameTime - aimStartTime);
						// Sin temblor ni subida: el disparo sigue al puntero del centro.

						int data = Terrain.ExtractData(slotValue);
						MP5SDState mp5State = MP5SSDBlock.GetMP5SDState(data);
						int bulletNum = MP5SSDBlock.GetBulletNum(data);

						switch (state)
						{
							case AimState.InProgress:
								{
									ComponentFirstPersonModel firstPersonModel = componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();
									ComponentPlayer player = componentMiner.ComponentPlayer;
									if (player != null) WeaponCrosshair.Show(player, WeaponCrosshair.CrosshairType.Weapon);
									if (firstPersonModel != null)
									{
										firstPersonModel.ItemOffsetOrder = new Vector3(-0.21f, 0.15f, 0.08f);
										firstPersonModel.ItemRotationOrder = new Vector3(-0.7f, 0f, 0f);
									}
									componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 1.4f;
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = new Vector3(-0.08f, -0.08f, 0.07f);
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);

									if (mp5State == MP5SDState.Loaded && bulletNum > 0)
									{
										double lastFire;
										if (!m_lastFireTimes.TryGetValue(componentMiner, out lastFire))
											lastFire = -1000.0;
										if (m_subsystemTime.GameTime - lastFire >= FireInterval)
										{
											m_lastFireTimes[componentMiner] = m_subsystemTime.GameTime;

											Vector3 muzzle = componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition
													+ componentMiner.ComponentCreature.ComponentBody.Matrix.Right * 0.3f
													- componentMiner.ComponentCreature.ComponentBody.Matrix.Up * 0.2f;
											Vector3 aimPosition = aim.Position;
											Vector3 aimDirection = Vector3.Normalize(aim.Direction);
											if (player != null && player.GameWidget != null && player.GameWidget.ActiveCamera != null)
											{
												aimPosition = player.GameWidget.ActiveCamera.ViewPosition;
												aimDirection = Vector3.Normalize(player.GameWidget.ActiveCamera.ViewDirection);
											}
											Vector3 targetPoint = aimPosition + aimDirection * 100f;
											Vector3 dir = Vector3.Normalize(targetPoint - muzzle);

											int projectileValue = Terrain.MakeBlockValue(
													BlocksManager.GetBlockIndex(typeof(FirearmProjectileBlock), true, false), 0,
													FirearmProjectileBlock.SetProjectileType(0, FirearmProjectileBlock.FirearmProjectileType.MP5SD));

											m_subsystemProjectiles.FireProjectile(projectileValue, muzzle, 290f * dir, Vector3.Zero, componentMiner.ComponentCreature);

											// SD = suprimida: sonido y ruido bajos, se mantienen
											m_subsystemAudio.PlaySound("Audio/Armas/MP5SSD fuego", 1f, m_random.Float(-0.1f, 0.1f), componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 10f, true);
											ComponentPlayer p2 = componentMiner.ComponentPlayer;
											Vector3 viewDir = p2 != null ? Vector3.Normalize(p2.GameWidget.ActiveCamera.ViewDirection) : aim.Direction;
											m_subsystemParticles.AddParticleSystem(new GunFireParticleSystem(m_subsystemTerrain, muzzle + 1.3f * viewDir, viewDir), false);
											m_subsystemNoise.MakeNoise(muzzle, 0.5f, 20f);

											int remaining = bulletNum - 1;
											int newData = MP5SSDBlock.SetMP5SDState(MP5SSDBlock.SetBulletNum(data, remaining), remaining > 0 ? MP5SDState.Loaded : MP5SDState.Empty);
											newValue = Terrain.MakeBlockValue(m_MP5SDBlockIndex, 0, newData);

											if (p2 != null) p2.ComponentGui.DisplaySmallMessage(remaining.ToString(), Color.White, true, false);
											if (firstPersonModel != null) firstPersonModel.ItemRotationOrder = new Vector3(-0.85f, 0f, 0f);
										}
									}
									else if (mp5State == MP5SDState.Empty)
									{
										double lastEmpty;
										if (!m_lastEmptyTimes.TryGetValue(componentMiner, out lastEmpty))
											lastEmpty = -1000.0;
										if (m_subsystemTime.GameTime - lastEmpty >= 0.5)
										{
											m_lastEmptyTimes[componentMiner] = m_subsystemTime.GameTime;
											m_subsystemAudio.PlaySound("Audio/Armas/Empty fire", 1f, m_random.Float(-0.1f, 0.1f), componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 3f, true);
											ComponentPlayer p3 = componentMiner.ComponentPlayer;
											if (p3 != null)
											{
												string bulletName = LanguageControl.Get("Blocks", "MP5SSDBulletBlock:0", "DisplayName");
												p3.ComponentGui.DisplaySmallMessage(LanguageControl.Get("Messages", "NeedAmmo").Replace("{0}", bulletName), Color.White, true, false);
											}
										}
									}
									break;
								}
							case AimState.Cancelled:
							case AimState.Completed:
								{
									WeaponCrosshair.Hide(componentMiner.ComponentPlayer);
									m_aimStartTimes.Remove(componentMiner);
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = Vector3.Zero;
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = Vector3.Zero;
									componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 0f;
									ComponentFirstPersonModel fp = componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();
									if (fp != null) { fp.ItemOffsetOrder = Vector3.Zero; fp.ItemRotationOrder = Vector3.Zero; }
									break;
								}
						}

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
			if (value == m_MP5SDBulletBlockIndex && MP5SSDBlock.GetBulletNum(Terrain.ExtractData(inventory.GetSlotValue(slotIndex))) < MaxBullets)
			{
				return 1;
			}
			return 0;
		}

		public override void ProcessInventoryItem(IInventory inventory, int slotIndex, int value, int count, int processCount, out int processedValue, out int processedCount)
		{
			processedValue = value;
			processedCount = count;
			int currentValue = inventory.GetSlotValue(slotIndex);
			int data = Terrain.ExtractData(currentValue);
			if (MP5SSDBlock.GetBulletNum(data) < MaxBullets)
			{
				processedValue = 0;
				processedCount = 0;
				int newData = MP5SSDBlock.SetMP5SDState(MP5SSDBlock.SetBulletNum(data, MaxBullets), MP5SDState.Loaded);
				int newValue = Terrain.MakeBlockValue(m_MP5SDBlockIndex, 0, newData);
				inventory.RemoveSlotItems(slotIndex, 1);
				inventory.AddSlotItems(slotIndex, newValue, 1);
				var subsystemPlayers = Project.FindSubsystem<SubsystemPlayers>(true);
				if (subsystemPlayers != null && m_subsystemAudio != null)
				{
					for (int i = 0; i < subsystemPlayers.ComponentPlayers.Count; i++)
					{
						var cp = subsystemPlayers.ComponentPlayers[i];
						if (cp != null && cp.ComponentMiner != null && cp.ComponentMiner.Inventory == inventory)
						{
							m_subsystemAudio.PlaySound("Audio/Armas/reload", 1f, m_random.Float(-0.1f, 0.1f), cp.ComponentCreatureModel.EyePosition, 5f, true);
							break;
						}
					}
				}
			}
		}

		public Dictionary<ComponentMiner, double> m_lastFireTimes = new Dictionary<ComponentMiner, double>();
		public Dictionary<ComponentMiner, double> m_lastEmptyTimes = new Dictionary<ComponentMiner, double>();

		public SubsystemTerrain m_subsystemTerrain;
		public SubsystemTime m_subsystemTime;
		public SubsystemProjectiles m_subsystemProjectiles;
		public SubsystemParticles m_subsystemParticles;
		public SubsystemAudio m_subsystemAudio;
		private SubsystemGameInfo m_subsystemGameInfo;
		public SubsystemNoise m_subsystemNoise;
		public Game.Random m_random = new Game.Random();
		public Dictionary<ComponentMiner, double> m_aimStartTimes = new Dictionary<ComponentMiner, double>();
		public bool fire;
	}
}
