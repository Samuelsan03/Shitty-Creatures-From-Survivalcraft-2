using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Engine;
using TemplatesDatabase;
using static Game.KABlock;

namespace Game
{
	public class SubsystemKABehavior : SubsystemBlockBehavior
	{
		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					BlocksManager.GetBlockIndex(typeof(KABlock), true, false)
				};
			}
		}

		private const int MaxBullets = 40;
		private const float FireInterval = 0.067f; // 900 rpm ficticia, mejora de AK-48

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
			m_KABlockIndex = BlocksManager.GetBlockIndex<KABlock>(false, false);
			m_KABulletBlockIndex = BlocksManager.GetBlockIndex<KABulletBlock>(false, false);
			FirearmWidget.Register(new FirearmWidget.Info
			{
				BlockIndex = m_KABlockIndex,
				WeaponNameKey = "KABlock:0",
				AmmoNameKey = "KABulletBlock:0",
				Type = FirearmWidget.FirearmType.Automatic,
				Capacity = MaxBullets,
				FireInterval = FireInterval,
				ProjectileSpeed = 320f,
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.KA,
				GetBulletNum = KABlock.GetBulletNum
			});
		}

		public override bool OnEditInventoryItem(IInventory inventory, int slotIndex, ComponentPlayer componentPlayer)
		{
			return FirearmWidget.TryToggle(inventory, slotIndex, componentPlayer);
		}

		// Campos nuevos:
		private int m_KABlockIndex;
		private int m_KABulletBlockIndex;


		public override bool OnAim(Ray3 aim, ComponentMiner componentMiner, AimState state)
		{
			Vector3 vector = aim.Direction;
			IInventory inventory = componentMiner.Inventory;

			if (inventory != null)
			{
				int activeSlotIndex = inventory.ActiveSlotIndex;

				if (activeSlotIndex >= 0)
				{
					int slotValue = inventory.GetSlotValue(activeSlotIndex);
					int slotCount = inventory.GetSlotCount(activeSlotIndex);
					int num = Terrain.ExtractContents(slotValue);
					int num2 = slotValue;

					if (num == m_KABlockIndex && slotCount > 0)
					{
						double gameTime;

						if (!m_aimStartTimes.TryGetValue(componentMiner, out gameTime))
						{
							gameTime = m_subsystemTime.GameTime;
							m_aimStartTimes[componentMiner] = gameTime;
						}

						float num3 = (float)(m_subsystemTime.GameTime - gameTime);
						// Sin temblor ni subida: el disparo sigue al puntero del centro.

						switch (state)
						{
							case AimState.InProgress:
								{
									ComponentFirstPersonModel componentFirstPersonModel =
										componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();

									ComponentPlayer player = componentMiner.ComponentPlayer;

									if (player != null) WeaponCrosshair.Show(player, WeaponCrosshair.CrosshairType.Weapon);
									if (componentFirstPersonModel != null)
									{

										componentFirstPersonModel.ItemOffsetOrder =
											new Vector3(-0.21f, 0.15f, 0.08f);

										componentFirstPersonModel.ItemRotationOrder =
											new Vector3(-0.7f, 0f, 0f);
									}

									componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 1.4f;

									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder =
										new Vector3(-0.08f, -0.08f, 0.07f);

									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder =
										new Vector3(-1.7f, 0f, 0f);

									int data = Terrain.ExtractData(slotValue);

									KAState kaState = KABlock.GetKAState(data);
									int bulletNum = KABlock.GetBulletNum(data);

									if (kaState == KAState.Loaded && bulletNum > 0)
									{
										if (GetCanFire(componentMiner, FireInterval))
										{
											Vector3 muzzle =
												componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition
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
												BlocksManager.GetBlockIndex(
													typeof(FirearmProjectileBlock), true, false),
												0,
												FirearmProjectileBlock.SetProjectileType(
													0,
													FirearmProjectileBlock.FirearmProjectileType.KA));



											m_subsystemProjectiles.FireProjectile(
												projectileValue,
												muzzle,
												320f * dir,
												Vector3.Zero,
												componentMiner.ComponentCreature);

											m_subsystemAudio.PlaySound(
												"Audio/Armas/KA fuego",
												1f,
												m_random.Float(-0.1f, 0.1f),
												componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition,
												10f,
												true);

											m_subsystemParticles.AddParticleSystem(
		new GunFireParticleSystem(
				m_subsystemTerrain,
				muzzle + 1.3f * dir,
				dir),
		false);

											m_subsystemNoise.MakeNoise(muzzle, 1f, 35f);

											int remaining = bulletNum - 1;

											int newData = KABlock.SetKAState(
												KABlock.SetBulletNum(data, remaining),
												remaining > 0
													? KAState.Loaded
													: KAState.Empty);

											num2 = Terrain.MakeBlockValue(
												m_KABlockIndex,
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

											if (componentFirstPersonModel != null)
											{
												componentFirstPersonModel.ItemRotationOrder =
													new Vector3(-0.85f, 0f, 0f);
											}
										}
									}
									else if (kaState == KAState.Empty || bulletNum <= 0)
									{
										if (GetCanFire(componentMiner, 0.5f))
										{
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
													"KABulletBlock:0",
													"DisplayName");

												player.ComponentGui.DisplaySmallMessage(
													LanguageControl.Get("Messages", "NeedAmmo")
														.Replace("{0}", bulletName),
													Color.White,
													true,
													false);
											}
										}
									}

									break;
								}

							case AimState.Cancelled:
								{
									WeaponCrosshair.Hide(componentMiner.ComponentPlayer);
									m_aimStartTimes.Remove(componentMiner);

									if (num2 != slotValue)
									{
										inventory.RemoveSlotItems(activeSlotIndex, 1);
										inventory.AddSlotItems(activeSlotIndex, num2, 1);
									}

									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder =
										Vector3.Zero;

									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder =
										Vector3.Zero;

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
									WeaponCrosshair.Hide(componentMiner.ComponentPlayer);
									m_aimStartTimes.Remove(componentMiner);

									if (num2 != slotValue)
									{
										inventory.RemoveSlotItems(activeSlotIndex, 1);
										inventory.AddSlotItems(activeSlotIndex, num2, 1);
									}

									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder =
										Vector3.Zero;

									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder =
										Vector3.Zero;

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

						if (state == AimState.InProgress && num2 != slotValue)
						{
							inventory.RemoveSlotItems(activeSlotIndex, 1);
							inventory.AddSlotItems(activeSlotIndex, num2, 1);
						}
					}
				}
			}

			return false;
		}

		public override int GetProcessInventoryItemCapacity(IInventory inventory, int slotIndex, int value)
		{
			if (value == m_KABulletBlockIndex && KABlock.GetBulletNum(Terrain.ExtractData(inventory.GetSlotValue(slotIndex))) < MaxBullets)
			{
				return 1;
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
				if (KABlock.GetBulletNum(data) < MaxBullets)
				{
					int newData = KABlock.SetKAState(KABlock.SetBulletNum(data, MaxBullets), KAState.Loaded);
					processedValue = 0;
					processedCount = 0;
					inventory.RemoveSlotItems(slotIndex, 1);
					inventory.AddSlotItems(slotIndex, Terrain.MakeBlockValue(m_KABlockIndex, 0, newData), 1);

					// Reproducir sonido de recarga
					var subsystemPlayers = base.Project.FindSubsystem<SubsystemPlayers>(true);
						if (subsystemPlayers != null && this.m_subsystemAudio != null)
						{
							// Buscar entre todos los jugadores cuál tiene este inventario
							for (int i = 0; i < subsystemPlayers.ComponentPlayers.Count; i++)
							{
								var componentPlayer = subsystemPlayers.ComponentPlayers[i];
								if (componentPlayer != null && componentPlayer.ComponentMiner != null &&
									componentPlayer.ComponentMiner.Inventory == inventory)
								{
									Vector3 position = componentPlayer.ComponentCreatureModel.EyePosition;
									this.m_subsystemAudio.PlaySound("Audio/Armas/reload", 1f,
										this.m_random.Float(-0.1f, 0.1f), position, 5f, true);
									break;
								}
							}
						}
					}
				}
			}

		public Dictionary<ComponentMiner, double> m_lastFireTimes = new Dictionary<ComponentMiner, double>();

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
