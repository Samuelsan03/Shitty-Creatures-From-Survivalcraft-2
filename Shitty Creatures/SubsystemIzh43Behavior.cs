using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Engine;
using TemplatesDatabase;
using static Game.Izh43Block;

namespace Game
{
	public class SubsystemIzh43Behavior : SubsystemBlockBehavior
	{
		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					BlocksManager.GetBlockIndex(typeof(Izh43Block), true, false)
				};
			}
		}

		private const int MaxBullets = 2;
		private const int Pellets = 8;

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
			m_Izh43BlockIndex = BlocksManager.GetBlockIndex<Izh43Block>(false, false);
			m_Izh43BulletBlockIndex = BlocksManager.GetBlockIndex<Izh43Bullet>(false, false);
			fire = true;
			FirearmWidget.Register(new FirearmWidget.Info
			{
				BlockIndex = m_Izh43BlockIndex,
				WeaponNameKey = "Izh43Block:0",
				AmmoNameKey = "Izh43Bullet:0",
				Type = FirearmWidget.FirearmType.DoubleBarrel,
				Capacity = MaxBullets,
				FireInterval = 0f,
				ProjectileSpeed = 290f,
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.IZH43,
				GetBulletNum = Izh43Block.GetBulletNum
			});
		}

		public override bool OnEditInventoryItem(IInventory inventory, int slotIndex, ComponentPlayer componentPlayer)
		{
			return FirearmWidget.TryToggle(inventory, slotIndex, componentPlayer);
		}

		private int m_Izh43BlockIndex;
		private int m_Izh43BulletBlockIndex;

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
					if (contents == m_Izh43BlockIndex && slotCount > 0)
					{
						double aimStartTime;
						if (!m_aimStartTimes.TryGetValue(componentMiner, out aimStartTime))
						{
							aimStartTime = m_subsystemTime.GameTime;
							m_aimStartTimes[componentMiner] = aimStartTime;
						}
						float aimTime = (float)(m_subsystemTime.GameTime - aimStartTime);
						// Sin temblor ni subida: el disparo sigue al puntero del centro.
						switch (state)
						{
				case AimState.InProgress:
					{
						if (aimTime >= 10f)
						{
							componentMiner.ComponentCreature.ComponentCreatureSounds.PlayMoanSound();
							return true;
						}
						ComponentFirstPersonModel firstPersonModel = componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();
						ComponentPlayer player = componentMiner.ComponentPlayer;
						if (player != null)
						{
								WeaponCrosshair.Show(player, WeaponCrosshair.CrosshairType.Weapon);
						}
						if (firstPersonModel != null)
						{
							firstPersonModel.ItemOffsetOrder = new Vector3(-0.21f, 0.15f, 0.08f);
							firstPersonModel.ItemRotationOrder = new Vector3(-0.7f, 0f, 0f);
						}
						componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 1.4f;
						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = new Vector3(-0.08f, -0.08f, 0.07f);
						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);
						break;
					}
				case AimState.Cancelled:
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
				case AimState.Completed:
					{
						WeaponCrosshair.Hide(componentMiner.ComponentPlayer);
						int data = Terrain.ExtractData(slotValue);
						Izh43State state2 = Izh43Block.GetIzh43State(data);
						int bulletNum = Izh43Block.GetBulletNum(data);
						if (state2 == Izh43State.Loaded && bulletNum > 0)
						{
							Vector3 muzzle = componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition
								+ componentMiner.ComponentCreature.ComponentBody.Matrix.Right * 0.3f
								- componentMiner.ComponentCreature.ComponentBody.Matrix.Up * 0.2f;
							ComponentPlayer player = componentMiner.ComponentPlayer;
							Vector3 aimPosition = aim.Position;
							Vector3 aimDirection = Vector3.Normalize(aim.Direction);
							if (player != null && player.GameWidget != null && player.GameWidget.ActiveCamera != null)
							{
								aimPosition = player.GameWidget.ActiveCamera.ViewPosition;
								aimDirection = Vector3.Normalize(player.GameWidget.ActiveCamera.ViewDirection);
							}
							Vector3 targetPoint = aimPosition + aimDirection * 100f;
							Vector3 dir = Vector3.Normalize(targetPoint - muzzle);
							Vector3 right = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY));
							Vector3 up = Vector3.Normalize(Vector3.Cross(dir, right));
							int projectileValue = Terrain.MakeBlockValue(
								BlocksManager.GetBlockIndex(typeof(FirearmProjectileBlock), true, false), 0,
								FirearmProjectileBlock.SetProjectileType(0, FirearmProjectileBlock.FirearmProjectileType.IZH43));
							Vector3 spreadSize = new Vector3(0.09f, 0.09f, 0.02f);
							for (int i = 0; i < Pellets; i++)
							{
								Vector3 spread = m_random.Float(-spreadSize.X, spreadSize.X) * right
									+ m_random.Float(-spreadSize.Y, spreadSize.Y) * up
									+ m_random.Float(-spreadSize.Z, spreadSize.Z) * dir;
								m_subsystemProjectiles.FireProjectile(projectileValue, muzzle, 290f * (dir + spread), Vector3.Zero, componentMiner.ComponentCreature);
							}
							m_subsystemAudio.PlaySound("Audio/Armas/shotgun fuego", 1.5f, m_random.Float(-0.1f, 0.1f),
								componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 10f, true);
							m_subsystemParticles.AddParticleSystem(new GunFireParticleSystem(m_subsystemTerrain, muzzle + 0.3f * dir, dir), false);
							m_subsystemNoise.MakeNoise(muzzle, 1f, 40f);
							int remaining = bulletNum - 1;
							int newData = Izh43Block.SetIzh43State(Izh43Block.SetBulletNum(data, remaining),
								remaining > 0 ? Izh43State.Loaded : Izh43State.Empty);
							newValue = Terrain.MakeBlockValue(m_Izh43BlockIndex, 0, newData);
							ComponentPlayer p2 = componentMiner.ComponentPlayer;
							if (p2 != null) p2.ComponentGui.DisplaySmallMessage(remaining.ToString(CultureInfo.InvariantCulture), Color.White, false, false);
						}
					else if (state2 == Izh43State.Empty)
					{
						if (GetCanFire(componentMiner, 0.5f))
						{
							m_subsystemAudio.PlaySound("Audio/Armas/Empty fire", 1f, m_random.Float(-0.1f, 0.1f),
								componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 3f, true);
							ComponentPlayer p3 = componentMiner.ComponentPlayer;
							if (p3 != null)
							{
								string bulletName = LanguageControl.Get("Blocks", "Izh43Bullet:0", "DisplayName");
								p3.ComponentGui.DisplaySmallMessage(LanguageControl.Get("Messages", "NeedAmmo").Replace("{0}", bulletName), Color.White, true, false);
							}
						}
					}
						m_aimStartTimes.Remove(componentMiner);
						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = Vector3.Zero;
						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = Vector3.Zero;
						componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 0f;
						ComponentFirstPersonModel fp2 = componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();
						if (fp2 != null) { fp2.ItemOffsetOrder = Vector3.Zero; fp2.ItemRotationOrder = Vector3.Zero; }
						break;
					}
						}
				if (newValue != slotValue)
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
			if (value == m_Izh43BulletBlockIndex && Izh43Block.GetBulletNum(Terrain.ExtractData(inventory.GetSlotValue(slotIndex))) < MaxBullets)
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
			if (Izh43Block.GetBulletNum(data) < MaxBullets)
			{
				processedValue = 0;
				processedCount = 0;
				int newData = Izh43Block.SetIzh43State(Izh43Block.SetBulletNum(data, MaxBullets), Izh43State.Loaded);
				int newValue = Terrain.MakeBlockValue(m_Izh43BlockIndex, 0, newData);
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
