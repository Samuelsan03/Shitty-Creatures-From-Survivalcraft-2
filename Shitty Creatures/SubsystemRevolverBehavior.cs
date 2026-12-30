using System;
using System.Collections.Generic;
using System.Globalization;
using Engine;
using TemplatesDatabase;
using static Game.RevolverBlock;

namespace Game
{
	public class SubsystemRevolverBehavior : SubsystemBlockBehavior
	{
		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					BlocksManager.GetBlockIndex(typeof(RevolverBlock), true, false)
				};
			}
		}

		private const int MaxBullets = 6;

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
			m_RevolverBlockIndex = BlocksManager.GetBlockIndex<RevolverBlock>(false, false);
			m_RevolverBulletBlockIndex = BlocksManager.GetBlockIndex<RevolverBulletBlock>(false, false);
			fire = true;
			FirearmWidget.Register(new FirearmWidget.Info
			{
				BlockIndex = m_RevolverBlockIndex,
				WeaponNameKey = "RevolverBlock:0",
				AmmoNameKey = "RevolverBulletBlock:0",
				Type = FirearmWidget.FirearmType.Revolver,
				Capacity = MaxBullets,
				FireInterval = 0f,
				ProjectileSpeed = 320f,
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.REVOLVER,
				GetBulletNum = RevolverBlock.GetBulletNum
			});
		}

		public override bool OnEditInventoryItem(IInventory inventory, int slotIndex, ComponentPlayer componentPlayer)
		{
			return FirearmWidget.TryToggle(inventory, slotIndex, componentPlayer);
		}

		private int m_RevolverBlockIndex;
		private int m_RevolverBulletBlockIndex;

		public override bool OnAim(Ray3 aim, ComponentMiner componentMiner, AimState state)
		{
			IInventory inventory = componentMiner.Inventory;
			if (inventory == null) return false;
			int activeSlotIndex = inventory.ActiveSlotIndex;
			if (activeSlotIndex < 0) return false;

			int slotValue = inventory.GetSlotValue(activeSlotIndex);
			int slotCount = inventory.GetSlotCount(activeSlotIndex);
			int contents = Terrain.ExtractContents(slotValue);
			int data = Terrain.ExtractData(slotValue);
			int newValue = slotValue;
			if (contents != m_RevolverBlockIndex || slotCount <= 0) return false;

			double aimStartTime;
			if (!m_aimStartTimes.TryGetValue(componentMiner, out aimStartTime))
			{
				aimStartTime = m_subsystemTime.GameTime;
				m_aimStartTimes[componentMiner] = aimStartTime;
			}
			float aimTime = (float)(m_subsystemTime.GameTime - aimStartTime);
			// Sin temblor ni subida: el disparo sigue al puntero del centro.

			RevolverState revolverState = RevolverBlock.GetRevolverState(data);
			int bulletNum = RevolverBlock.GetBulletNum(data);

			switch (state)
			{
				case AimState.InProgress:
					{
						// Como mosquete: solo pose, no dispara aqui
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
						m_aimStartTimes.Remove(componentMiner);
						if (revolverState == RevolverState.Loaded && bulletNum > 0)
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

							int projectileValue = Terrain.MakeBlockValue(
								BlocksManager.GetBlockIndex(typeof(FirearmProjectileBlock), true, false), 0,
								FirearmProjectileBlock.SetProjectileType(0, FirearmProjectileBlock.FirearmProjectileType.REVOLVER));

							m_subsystemProjectiles.FireProjectile(projectileValue, muzzle, 320f * dir, Vector3.Zero, componentMiner.ComponentCreature);

							m_subsystemAudio.PlaySound("Audio/Armas/Revolver fuego", 1.5f, m_random.Float(-0.1f, 0.1f), componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 10f, true);
							m_subsystemParticles.AddParticleSystem(new GunFireParticleSystem(m_subsystemTerrain, muzzle + 0.3f * dir, dir), false);
							m_subsystemNoise.MakeNoise(muzzle, 1f, 40f);

							int remaining = bulletNum - 1;
							int newData = RevolverBlock.SetRevolverState(RevolverBlock.SetBulletNum(data, remaining), remaining > 0 ? RevolverState.Loaded : RevolverState.Empty);
							newValue = Terrain.MakeBlockValue(m_RevolverBlockIndex, 0, newData);

							ComponentPlayer p2 = componentMiner.ComponentPlayer;
							if (p2 != null) p2.ComponentGui.DisplaySmallMessage(remaining.ToString(CultureInfo.InvariantCulture), Color.White, true, false);
						}
						else
						{
							m_subsystemAudio.PlaySound("Audio/Armas/Empty fire", 1f, m_random.Float(-0.1f, 0.1f), componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 3f, true);
							ComponentPlayer p3 = componentMiner.ComponentPlayer;
							if (p3 != null)
							{
								string bulletName = LanguageControl.Get("Blocks", "RevolverBulletBlock:0", "DisplayName");
								p3.ComponentGui.DisplaySmallMessage(LanguageControl.Get("Messages", "NeedAmmo").Replace("{0}", bulletName), Color.White, true, false);
							}
						}
						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = Vector3.Zero;
						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = Vector3.Zero;
						componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 0f;
						ComponentFirstPersonModel fp2 = componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();
						if (fp2 != null) { fp2.ItemOffsetOrder = Vector3.Zero; fp2.ItemRotationOrder = Vector3.Zero; }
						break;
					}
			}

			// Como mosquete: escritura una sola vez al final, sin chequear state == Completed
			if (newValue != slotValue)
			{
				inventory.RemoveSlotItems(activeSlotIndex, 1);
				inventory.AddSlotItems(activeSlotIndex, newValue, 1);
			}
			return false;
		}

		public override int GetProcessInventoryItemCapacity(IInventory inventory, int slotIndex, int value)
		{
			if (value == m_RevolverBulletBlockIndex && RevolverBlock.GetBulletNum(Terrain.ExtractData(inventory.GetSlotValue(slotIndex))) < MaxBullets)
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
			if (RevolverBlock.GetBulletNum(data) < MaxBullets)
			{
				processedValue = 0;
				processedCount = 0;
				int newData = RevolverBlock.SetRevolverState(RevolverBlock.SetBulletNum(data, MaxBullets), RevolverState.Loaded);
				int newValue = Terrain.MakeBlockValue(m_RevolverBlockIndex, 0, newData);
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
