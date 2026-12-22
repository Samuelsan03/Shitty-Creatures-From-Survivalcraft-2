using System;
using System.Collections.Generic;
using Engine;
using TemplatesDatabase;

namespace Game
{
	public class SubsystemAK48Behavior : SubsystemBlockBehavior
	{
		private const int MaxBullets = 60;
		private const float FireInterval = 0.08f; // 750 rpm ficticia, mejora del 47: 12.5 disparos/s
		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					BlocksManager.GetBlockIndex(typeof(AK48Block), true, false)
				};
			}
		}

		private SubsystemTerrain m_subsystemTerrain;
		private SubsystemTime m_subsystemTime;
		private SubsystemProjectiles m_subsystemProjectiles;
		private SubsystemParticles m_subsystemParticles;
		private SubsystemAudio m_subsystemAudio;
		private SubsystemNoise m_subsystemNoise;
		private SubsystemGameInfo m_subsystemGameInfo;
		private Game.Random m_random = new Game.Random();
		private Dictionary<ComponentMiner, double> m_aimStartTimes = new Dictionary<ComponentMiner, double>();
		private Dictionary<ComponentMiner, double> m_lastFireTimes = new Dictionary<ComponentMiner, double>();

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
			m_AK48BlockIndex = BlocksManager.GetBlockIndex<AK48Block>(false, false);
			m_AK48BulletBlockIndex = BlocksManager.GetBlockIndex<AK48BulletBlock>(false, false);
		}

		// Campos nuevos:
		private int m_AK48BlockIndex;
		private int m_AK48BulletBlockIndex;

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
			if (inventory == null)
			{
				return false;
			}
			int activeSlotIndex = inventory.ActiveSlotIndex;
			if (activeSlotIndex < 0)
			{
				return false;
			}

			int slotValue = inventory.GetSlotValue(activeSlotIndex);
			int slotCount = inventory.GetSlotCount(activeSlotIndex);
			int contents = Terrain.ExtractContents(slotValue);
			int data = Terrain.ExtractData(slotValue);
			int newValue = slotValue;

			if (contents != m_AK48BlockIndex || slotCount <= 0)
			{
				return false;
			}

			double aimStartTime;
			if (!m_aimStartTimes.TryGetValue(componentMiner, out aimStartTime))
			{
				aimStartTime = m_subsystemTime.GameTime;
				m_aimStartTimes[componentMiner] = aimStartTime;
			}
			// aimTime queda solo para el quejido a los 10s. Sin temblor:
			// es un arma de fuego, el disparo sigue al puntero.
			float aimTime = (float)(m_subsystemTime.GameTime - aimStartTime);

			switch (state)
			{
				case AimState.InProgress:
					{
						if (aimTime >= 10f)
						{
							componentMiner.ComponentCreature.ComponentCreatureSounds.PlayMoanSound();
							m_aimStartTimes[componentMiner] = m_subsystemTime.GameTime;
							m_lastFireTimes.Remove(componentMiner);
						}

						ComponentFirstPersonModel firstPersonModel = componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();
						ComponentPlayer player = componentMiner.ComponentPlayer;

						if (firstPersonModel != null)
						{
							if (player != null)
							{
								WeaponCrosshair.Show(player, WeaponCrosshair.CrosshairType.Weapon);
							}

							if (firstPersonModel != null)
							{
								firstPersonModel.ItemOffsetOrder = new Vector3(-0.21f, 0.15f, 0.08f);
								firstPersonModel.ItemRotationOrder = new Vector3(-0.7f, 0f, 0f);
							}
						}
						componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 1.4f;
						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = new Vector3(-0.08f, -0.08f, 0.07f);
						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);

						AK48Block.AKState akState = AK48Block.GetAKState(data);
						int bulletNum = AK48Block.GetBulletNum(data);

						if (akState == AK48Block.AKState.Loaded && bulletNum > 0)
						{
							if (GetCanFire(componentMiner, FireInterval))
							{
								Vector3 eyePos = componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition;
								Vector3 right = componentMiner.ComponentCreature.ComponentBody.Matrix.Right;
								Vector3 up = componentMiner.ComponentCreature.ComponentBody.Matrix.Up;
								Vector3 firePos = eyePos + right * 0.3f - up * 0.2f;

								Vector3 aimPosition = aim.Position;
								Vector3 aimDirection = Vector3.Normalize(aim.Direction);
								if (player != null && player.GameWidget != null && player.GameWidget.ActiveCamera != null)
								{
									aimPosition = player.GameWidget.ActiveCamera.ViewPosition;
									aimDirection = Vector3.Normalize(player.GameWidget.ActiveCamera.ViewDirection);
								}
								Vector3 targetPoint = aimPosition + aimDirection * 100f;
								Vector3 dirNorm = Vector3.Normalize(targetPoint - firePos);

								int projectileValue = Terrain.MakeBlockValue(
									BlocksManager.GetBlockIndex(typeof(FirearmProjectileBlock), true, false),
									0,
									FirearmProjectileBlock.SetProjectileType(0, FirearmProjectileBlock.FirearmProjectileType.AK48));

								m_subsystemProjectiles.FireProjectile(projectileValue, firePos, 280f * dirNorm, Vector3.Zero, componentMiner.ComponentCreature);

								m_subsystemAudio.PlaySound("Audio/Armas/AK48 fire", 1f,
									m_random.Float(-0.0001f, 0.00001f),
									componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 10f, true);

								Vector3 viewDir = dirNorm;
								m_subsystemParticles.AddParticleSystem(
									new GunFireParticleSystem(m_subsystemTerrain, firePos + 1.3f * viewDir, viewDir), false);
								m_subsystemNoise.MakeNoise(firePos, 1f, 40f);

								int newBulletNum = bulletNum - 1;
								int newData = AK48Block.SetAKState(AK48Block.SetBulletNum(data, newBulletNum), newBulletNum > 0 ? AK48Block.AKState.Loaded : AK48Block.AKState.Empty);
								newValue = Terrain.MakeBlockValue(m_AK48BlockIndex, 0, newData);

								if (player != null)
								{
									player.ComponentGui.DisplaySmallMessage(newBulletNum.ToString(), Color.White, true, false);
								}
								if (firstPersonModel != null)
								{
									firstPersonModel.ItemRotationOrder = new Vector3(-0.9f, 0f, 0f);
								}
							}
						}
						else if (akState == AK48Block.AKState.Empty)
						{
							if (GetCanFire(componentMiner, 0.5f))
							{
								m_subsystemAudio.PlaySound("Audio/Armas/Empty fire", 1f,
									m_random.Float(-0.1f, 0.1f),
									componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 3f, true);

								ComponentPlayer playerComp = componentMiner.ComponentPlayer;
								if (playerComp != null)
								{
									string bulletName = LanguageControl.Get("Blocks", "AK48BulletBlock:0", "DisplayName");
									playerComp.ComponentGui.DisplaySmallMessage(
										LanguageControl.Get("Messages", "NeedAmmo").Replace("{0}", bulletName),
										Color.White, true, false);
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
						m_lastFireTimes.Remove(componentMiner);
						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = Vector3.Zero;
						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = Vector3.Zero;
						componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 0f;

						ComponentFirstPersonModel fpModel = componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();
						if (fpModel != null)
						{
							fpModel.ItemOffsetOrder = Vector3.Zero;
							fpModel.ItemRotationOrder = Vector3.Zero;
						}
						break;
					}
			}

			// Una sola escritura, como el mosquete
			if (newValue != slotValue)
			{
				inventory.RemoveSlotItems(activeSlotIndex, 1);
				inventory.AddSlotItems(activeSlotIndex, newValue, 1);
			}
			return false;
		}

		public override int GetProcessInventoryItemCapacity(IInventory inventory, int slotIndex, int value)
		{
			if (value == m_AK48BulletBlockIndex)
			{
				int currentBullets = AK48Block.GetBulletNum(Terrain.ExtractData(inventory.GetSlotValue(slotIndex)));
				if (currentBullets < MaxBullets)
				{
					return 1;
				}
			}
			return 0;
		}

		public override void ProcessInventoryItem(IInventory inventory, int slotIndex, int value, int count, int processCount, out int processedValue, out int processedCount)
		{
			processedValue = value;
			processedCount = count;
			if (processCount == 1)
			{
				int data = Terrain.ExtractData(inventory.GetSlotValue(slotIndex));
				if (AK48Block.GetBulletNum(data) < MaxBullets)
				{
					int newData = AK48Block.SetAKState(AK48Block.SetBulletNum(data, MaxBullets), AK48Block.AKState.Loaded);
					processedValue = 0;
					processedCount = 0;
					inventory.RemoveSlotItems(slotIndex, 1);
					inventory.AddSlotItems(slotIndex,
						Terrain.MakeBlockValue(m_AK48BlockIndex, 0, newData), 1);

					var subsystemPlayers = Project.FindSubsystem<SubsystemPlayers>(true);
					if (subsystemPlayers != null && m_subsystemAudio != null)
					{
						foreach (var player in subsystemPlayers.ComponentPlayers)
						{
							if (player != null && player.ComponentMiner != null && player.ComponentMiner.Inventory == inventory)
							{
								m_subsystemAudio.PlaySound("Audio/Armas/reload", 1f,
									m_random.Float(-0.1f, 0.1f),
									player.ComponentCreatureModel.EyePosition, 5f, true);
								break;
							}
						}
					}
				}
			}
		}
	}
}
