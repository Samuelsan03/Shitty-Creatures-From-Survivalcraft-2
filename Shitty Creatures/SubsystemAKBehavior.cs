using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Engine;
using TemplatesDatabase;

namespace Game
{
	// Token: 0x0200002F RID: 47
	public class SubsystemAKBehavior : SubsystemBlockBehavior
	{
		// Token: 0x17000011 RID: 17
		// (get) Token: 0x060000F8 RID: 248 RVA: 0x00008F04 File Offset: 0x00007104
		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					BlocksManager.GetBlockIndex(typeof(AKBlock), true, false)
				};
			}
		}

		// Token: 0x060000F9 RID: 249 RVA: 0x00008F30 File Offset: 0x00007130
		public override void Load(ValuesDictionary valuesDictionary)
		{
			m_subsystemTerrain = Project.FindSubsystem<SubsystemTerrain>(true);
			m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemProjectiles = Project.FindSubsystem<SubsystemProjectiles>(true);
			m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
			m_subsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);
			m_subsystemNoise = Project.FindSubsystem<SubsystemNoise>(true);
			m_subsystemGameInfo = Project.FindSubsystem<SubsystemGameInfo>(true);
			m_AKBlockIndex = BlocksManager.GetBlockIndex<AKBlock>(false, false);
			m_AKBulletBlockIndex = BlocksManager.GetBlockIndex<AKBullet>(false, false);
			FirearmWidget.Register(new FirearmWidget.Info
			{
				BlockIndex = m_AKBlockIndex,
				WeaponNameKey = "AKBlock:0",
				AmmoNameKey = "AKBullet:0",
				Type = FirearmWidget.FirearmType.Automatic,
				Capacity = 30,
				FireInterval = FireInterval,
				ProjectileSpeed = 280f,
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.AK47,
				GetBulletNum = AKBlock.GetBulletNum
			});
			base.Load(valuesDictionary);
		}

		// Campos nuevos, como en SubsystemMusketBlockBehavior:
		public int m_AKBlockIndex;
		public int m_AKBulletBlockIndex;
		private const float FireInterval = 0.1f; // 600 rpm reales: 10 disparos/s

		// Token: 0x060000FA RID: 250 RVA: 0x00008FCC File Offset: 0x000071CC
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

		public override bool OnEditInventoryItem(IInventory inventory, int slotIndex, ComponentPlayer componentPlayer)
		{
			return FirearmWidget.TryToggle(inventory, slotIndex, componentPlayer);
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

			if (contents != m_AKBlockIndex || slotCount <= 0)
			{
				return false;
			}

			double aimStartTime;
			if (!m_aimStartTimes.TryGetValue(componentMiner, out aimStartTime))
			{
				aimStartTime = m_subsystemTime.GameTime;
				m_aimStartTimes[componentMiner] = aimStartTime;
			}
			// aimTime queda solo para el quejido a los 10s. Ya no desvía nada:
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

						ComponentPlayer componentPlayer = componentMiner.ComponentPlayer;
						if (componentPlayer != null)
						{
							WeaponCrosshair.Show(componentPlayer, WeaponCrosshair.CrosshairType.Weapon);
						}

						ComponentFirstPersonModel firstPersonModel = componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();
						if (firstPersonModel != null)
						{
							firstPersonModel.ItemOffsetOrder = new Vector3(-0.21f, 0.15f, 0.08f);
							firstPersonModel.ItemRotationOrder = new Vector3(-0.7f, 0f, 0f);
						}

						componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 1.4f;
						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = new Vector3(-0.08f, -0.08f, 0.07f);
						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);

						AKBlock.AKState akState = AKBlock.GetAKState(data);
						int bulletNum = AKBlock.GetBulletNum(data);

						if (akState == AKBlock.AKState.Loaded && bulletNum > 0)
						{
							if (GetCanFire(componentMiner, FireInterval))
							{
								Vector3 muzzle = componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition
	+ componentMiner.ComponentCreature.ComponentBody.Matrix.Right * 0.3f
	- componentMiner.ComponentCreature.ComponentBody.Matrix.Up * 0.2f;

								// Centro real de la pantalla = tu puntero.
								// Sin cámara (NPC) se usa el rayo de apuntado tal cual.
								Vector3 aimPosition = aim.Position;
								Vector3 aimDirection = Vector3.Normalize(aim.Direction);
								Camera camera = (componentPlayer != null && componentPlayer.GameWidget != null)
									? componentPlayer.GameWidget.ActiveCamera
									: null;
								if (camera != null)
								{
									aimPosition = camera.ViewPosition;
									aimDirection = Vector3.Normalize(camera.ViewDirection);
								}

								// La bala nace corrida a la derecha/abajo por el modelo,
								// así que se apunta a un punto sobre la línea del puntero
								// para que converja al centro y no viaje paralela corrida.
								Vector3 targetPoint = aimPosition + aimDirection * 100f;
								Vector3 dir = Vector3.Normalize(targetPoint - muzzle);

								int projectileValue = Terrain.MakeBlockValue(
									BlocksManager.GetBlockIndex(typeof(FirearmProjectileBlock), true, false),
									0,
									FirearmProjectileBlock.SetProjectileType(0, FirearmProjectileBlock.FirearmProjectileType.AK47));

								m_subsystemProjectiles.FireProjectile(projectileValue, muzzle, 280f * dir, Vector3.Zero, componentMiner.ComponentCreature);

								m_subsystemAudio.PlaySound("Audio/Armas/ak 47 fuego", 1f, m_random.Float(-0.0001f, 0.00001f), componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 10f, true);
								m_subsystemParticles.AddParticleSystem(new GunFireParticleSystem(m_subsystemTerrain, muzzle + 1.3f * dir, dir), false);
								m_subsystemNoise.MakeNoise(muzzle, 1f, 40f);
								int remaining = bulletNum - 1;
								int newData = AKBlock.SetAKState(AKBlock.SetBulletNum(data, remaining), remaining > 0 ? AKBlock.AKState.Loaded : AKBlock.AKState.Empty);
								newValue = Terrain.MakeBlockValue(m_AKBlockIndex, 0, newData);

								ComponentPlayer player2 = componentMiner.ComponentPlayer;
								if (player2 != null)
								{
									player2.ComponentGui.DisplaySmallMessage(remaining.ToString(), Color.White, true, false);
								}
								if (firstPersonModel != null)
								{
									firstPersonModel.ItemRotationOrder = new Vector3(-0.9f, 0f, 0f);
								}
							}
						}
						else if (akState == AKBlock.AKState.Empty)
						{
							if (GetCanFire(componentMiner, 0.5f))
							{
								m_subsystemAudio.PlaySound("Audio/Armas/Empty fire", 1f, m_random.Float(-0.1f, 0.1f), componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 3f, true);
								ComponentPlayer player3 = componentMiner.ComponentPlayer;
								if (player3 != null)
								{
									string bulletName = LanguageControl.Get("Blocks", "AKBullet:0", "DisplayName");
									player3.ComponentGui.DisplaySmallMessage(LanguageControl.Get("Messages", "NeedAmmo").Replace("{0}", bulletName), Color.White, true, false);
								}
							}
						}
						break;
					}
				case AimState.Cancelled:
				case AimState.Completed:
					{
						ComponentPlayer componentPlayer2 = componentMiner.ComponentPlayer;
						if (componentPlayer2 != null)
						{
							WeaponCrosshair.Hide(componentPlayer2);
						}

						m_aimStartTimes.Remove(componentMiner);
						m_lastFireTimes.Remove(componentMiner);

						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = Vector3.Zero;
						componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = Vector3.Zero;
						componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 0f;

						ComponentFirstPersonModel firstPersonModel2 = componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();
						if (firstPersonModel2 != null)
						{
							firstPersonModel2.ItemOffsetOrder = Vector3.Zero;
							firstPersonModel2.ItemRotationOrder = Vector3.Zero;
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

		// Token: 0x060000FB RID: 251 RVA: 0x000097E4 File Offset: 0x000079E4
		public override int GetProcessInventoryItemCapacity(IInventory inventory, int slotIndex, int value)
		{
			if (value == m_AKBulletBlockIndex && AKBlock.GetBulletNum(Terrain.ExtractData(inventory.GetSlotValue(slotIndex))) < 30)
			{
				return 1;
			}
			return 0;
		}

		// Token: 0x060000FC RID: 252 RVA: 0x00009834 File Offset: 0x00007A34
		public override void ProcessInventoryItem(IInventory inventory, int slotIndex, int value, int count, int processCount, out int processedValue, out int processedCount)
		{
			processedValue = value;
			processedCount = count;
			if (processCount == 1)
			{
				int data = Terrain.ExtractData(inventory.GetSlotValue(slotIndex));
				if (AKBlock.GetBulletNum(data) < 30)
				{
					int newData = AKBlock.SetAKState(AKBlock.SetBulletNum(data, 30), AKBlock.AKState.Loaded);
					processedValue = 0;
					processedCount = 0;
					inventory.RemoveSlotItems(slotIndex, 1);
					inventory.AddSlotItems(slotIndex, Terrain.MakeBlockValue(m_AKBlockIndex, 0, newData), 1);

					var subsystemPlayers = Project.FindSubsystem<SubsystemPlayers>(true);
					if (subsystemPlayers != null && m_subsystemAudio != null)
					{
						for (int i = 0; i < subsystemPlayers.ComponentPlayers.Count; i++)
						{
							var componentPlayer = subsystemPlayers.ComponentPlayers[i];
							if (componentPlayer != null && componentPlayer.ComponentMiner != null
								&& componentPlayer.ComponentMiner.Inventory == inventory)
							{
								Vector3 position = componentPlayer.ComponentCreatureModel.EyePosition;
								m_subsystemAudio.PlaySound("Audio/Armas/reload", 1f, m_random.Float(-0.1f, 0.1f), position, 5f, true);
								break;
							}
						}
					}
				}
			}
		}

		// Token: 0x040000AD RID: 173
		public SubsystemTerrain m_subsystemTerrain;

		// Token: 0x040000AE RID: 174
		public SubsystemTime m_subsystemTime;

		// Token: 0x040000AF RID: 175
		public SubsystemProjectiles m_subsystemProjectiles;

		// Token: 0x040000B0 RID: 176
		public SubsystemParticles m_subsystemParticles;

		// Token: 0x040000B1 RID: 177
		public SubsystemAudio m_subsystemAudio;

		// Token: 0x040000B2 RID: 178
		private SubsystemGameInfo m_subsystemGameInfo;

		// Token: 0x040000B3 RID: 179
		public SubsystemNoise m_subsystemNoise;

		// Token: 0x040000B4 RID: 180
		public Game.Random m_random = new Game.Random();

		// Token: 0x040000B5 RID: 181
		public Dictionary<ComponentMiner, double> m_aimStartTimes = new Dictionary<ComponentMiner, double>();
		public Dictionary<ComponentMiner, double> m_lastFireTimes = new Dictionary<ComponentMiner, double>();

		// Token: 0x040000B6 RID: 182
		public bool fire;
	}
}
