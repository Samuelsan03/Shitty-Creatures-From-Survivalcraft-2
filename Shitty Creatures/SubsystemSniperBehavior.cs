using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Engine;
using TemplatesDatabase;
using static Game.SniperBlock;

namespace Game
{
	public class SubsystemSniperBehavior : SubsystemBlockBehavior
	{
		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					BlocksManager.GetBlockIndex(typeof(SniperBlock), true, false)
				};
			}
		}

		private const int MaxBullets = 1;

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
			m_SniperBlockIndex = BlocksManager.GetBlockIndex<SniperBlock>(false, false);
			m_SniperBulletBlockIndex = BlocksManager.GetBlockIndex<SniperBullet>(false, false);
			fire = true;
			FirearmWidget.Register(new FirearmWidget.Info
			{
				BlockIndex = m_SniperBlockIndex,
				WeaponNameKey = "SniperBlock:0",
				AmmoNameKey = "SniperBullet:0",
				Type = FirearmWidget.FirearmType.BoltAction,
				Capacity = MaxBullets,
				FireInterval = 0f,
				ProjectileSpeed = 450f,
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.SNIPER,
				GetBulletNum = SniperBlock.GetBulletNum
			});
		}

		public override bool OnEditInventoryItem(IInventory inventory, int slotIndex, ComponentPlayer componentPlayer)
		{
			return FirearmWidget.TryToggle(inventory, slotIndex, componentPlayer);
		}

		private int m_SniperBlockIndex;
		private int m_SniperBulletBlockIndex;


		public override bool OnAim(Ray3 aim, ComponentMiner componentMiner, AimState state)
		{
			Vector3 position = aim.Position;
			Vector3 vector = aim.Direction;
			IInventory inventory = componentMiner.Inventory;

			if (inventory != null)
			{
				int activeSlotIndex = inventory.ActiveSlotIndex;

				if (activeSlotIndex >= 0)
				{
					int slotValue = inventory.GetSlotValue(activeSlotIndex);
					int slotCount = inventory.GetSlotCount(activeSlotIndex);
					int contents = Terrain.ExtractContents(slotValue);

					if (contents == m_SniperBlockIndex && slotCount > 0)
					{
						// TooClose intacto
						if (m_subsystemTerrain.Raycast(position, position + vector * 1f, true, true, null) != null)
						{
							ComponentPlayer cp0 = componentMiner?.ComponentPlayer;

							if (cp0 != null)
							{
								cp0.ComponentGui.DisplaySmallMessage(
									LanguageControl.Get("Messages", "TooCloseToAim"),
									Color.White, true, true);
							}

							return false;
						}

						// Dirección de la mira, si está en scope
						ComponentPlayer playerScope = componentMiner.ComponentPlayer;

						if (playerScope != null && playerScope.GameWidget != null)
						{
							IScalableCamera scalableCamera =
								playerScope.GameWidget.ActiveCamera as IScalableCamera;

							if (scalableCamera != null)
							{
								vector = Vector3.Normalize(scalableCamera.GetDirection());
							}
						}

						double aimStartTime;

						if (!m_aimStartTimes.TryGetValue(componentMiner, out aimStartTime))
						{
							aimStartTime = m_subsystemTime.GameTime;
							m_aimStartTimes[componentMiner] = aimStartTime;
						}

						// aimTime queda solo para el scope y el quejido a los 60s.
						// Sin ruido: es un arma de fuego, el disparo sigue al puntero.
						float aimTime = (float)(m_subsystemTime.GameTime - aimStartTime);

						int data = Terrain.ExtractData(slotValue);
						SniperState sniperState = SniperBlock.GetSniperState(data);
						int bulletNum = SniperBlock.GetBulletNum(data);

						switch (state)
						{
							case AimState.InProgress:
								{
									if (aimTime >= 60f)
									{
										componentMiner.ComponentCreature.ComponentCreatureSounds.PlayMoanSound();
										return true;
									}

									// Scope SOLO si hay jugador. En NPC se salta.
									ComponentPlayer playerScopeInProgress = componentMiner.ComponentPlayer;

									if (playerScopeInProgress != null && playerScopeInProgress.GameWidget != null)
									{
										GameWidget gameWidget = playerScopeInProgress.GameWidget;

										if (aimTime > 0.2f && !(gameWidget.ActiveCamera is IScalableCamera))
										{
											gameWidget.ActiveCamera = new SniperScopeCamera(gameWidget);
										}
									}

									if (playerScopeInProgress != null && aimTime > 0.2f)
									{
										WeaponCrosshair.Show(playerScopeInProgress, WeaponCrosshair.CrosshairType.Sniper);
									}

									ComponentFirstPersonModel firstPersonModel =
										componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();

									if (firstPersonModel != null)
									{
										firstPersonModel.ItemOffsetOrder = new Vector3(-0.25f, 0.12f, 0.1f);
										firstPersonModel.ItemRotationOrder = new Vector3(-0.5f, 0f, 0f);
									}

									componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 1.2f;
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = new Vector3(-0.1f, -0.06f, 0.08f);
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = new Vector3(-1.5f, 0f, 0f);

									break;
								}

							case AimState.Cancelled:
								{
									ComponentPlayer playerScopeCancelled = componentMiner.ComponentPlayer;

									if (playerScopeCancelled != null)
									{
										WeaponCrosshair.Hide(playerScopeCancelled);
									}

									if (playerScopeCancelled != null && playerScopeCancelled.GameWidget != null)
									{
										GameWidget gameWidget2 = playerScopeCancelled.GameWidget;

										if (gameWidget2.ActiveCamera is IScalableCamera)
										{
											gameWidget2.ActiveCamera = gameWidget2.FindCamera<FppCamera>(true);
										}
									}

									m_aimStartTimes.Remove(componentMiner);

									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = Vector3.Zero;
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = Vector3.Zero;
									componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 0f;

									ComponentFirstPersonModel fp =
										componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();

									if (fp != null)
									{
										fp.ItemOffsetOrder = Vector3.Zero;
										fp.ItemRotationOrder = Vector3.Zero;
									}

									ComponentPlayer p = componentMiner.ComponentPlayer;

									if (p != null)
									{
										p.ComponentGui.DisplaySmallMessage("Apuntado cancelado", Color.White, false, false);
									}

									break;
								}

							case AimState.Completed:
								{
									m_aimStartTimes.Remove(componentMiner);

									ComponentPlayer playerCompleted = componentMiner.ComponentPlayer;

									if (playerCompleted != null)
									{
										WeaponCrosshair.Hide(playerCompleted);
									}

									// Dispara siempre si tiene munición
									if (sniperState == SniperState.Loaded && bulletNum > 0)
									{
										// Centro real de la pantalla = tu puntero.
										// Sin cámara (NPC) se usa el rayo de apuntado tal cual.
										Vector3 aimPosition = position;
										Vector3 aimDirection = Vector3.Normalize(vector);

										ComponentPlayer playerScopeCompleted = componentMiner.ComponentPlayer;

										if (playerScopeCompleted != null && playerScopeCompleted.GameWidget != null)
										{
											GameWidget gameWidget3 = playerScopeCompleted.GameWidget;

											// Capturar ANTES de salir del scope.
											Camera camera = gameWidget3.ActiveCamera;
											if (camera != null)
											{
												aimPosition = camera.ViewPosition;
												aimDirection = Vector3.Normalize(camera.ViewDirection);
											}

											if (gameWidget3.ActiveCamera is IScalableCamera)
											{
												gameWidget3.ActiveCamera = gameWidget3.FindCamera<FppCamera>(true);
											}
										}

										int projectileValue = Terrain.MakeBlockValue(
											BlocksManager.GetBlockIndex(typeof(FirearmProjectileBlock), true, false),
											0,
											FirearmProjectileBlock.SetProjectileType(
												0,
												FirearmProjectileBlock.FirearmProjectileType.SNIPER));

										Vector3 muzzle =
											componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition
											+ componentMiner.ComponentCreature.ComponentBody.Matrix.Right * 0.35f
											- componentMiner.ComponentCreature.ComponentBody.Matrix.Up * 0.15f;

										Vector3 targetPoint = aimPosition + aimDirection * 100f;
										Vector3 dir = Vector3.Normalize(targetPoint - muzzle);

										m_subsystemProjectiles.FireProjectile(
											projectileValue,
											muzzle,
											450f * dir,
											Vector3.Zero,
											componentMiner.ComponentCreature);

										ComponentPlayer p2 = componentMiner.ComponentPlayer;

										if (p2 != null)
										{
											p2.ComponentGui.DisplaySmallMessage(
												(bulletNum - 1).ToString(CultureInfo.InvariantCulture),
												Color.White, false, false);
										}

										int remaining = bulletNum - 1;

										int newData = SniperBlock.SetSniperState(
											SniperBlock.SetBulletNum(data, remaining),
											remaining > 0 ? SniperState.Loaded : SniperState.Empty);

										int newValue = Terrain.MakeBlockValue(m_SniperBlockIndex, 0, newData);

										inventory.RemoveSlotItems(activeSlotIndex, 1);
										inventory.AddSlotItems(activeSlotIndex, newValue, 1);

										m_subsystemAudio.PlaySound(
											"Audio/Armas/Sniper fuego",
											1.8f,
											m_random.Float(-0.05f, 0.05f),
											componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition,
											15f,
											true);

										m_subsystemParticles.AddParticleSystem(
											new GunFireParticleSystem(m_subsystemTerrain, muzzle + 0.4f * dir, dir),
											false);

										m_subsystemNoise.MakeNoise(muzzle, 1.5f, 80f);
									}
									else
									{
										m_subsystemAudio.PlaySound(
											"Audio/Armas/Empty fire",
											1f,
											m_random.Float(-0.1f, 0.1f),
											componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition,
											3f,
											true);

										ComponentPlayer p3 = componentMiner.ComponentPlayer;

										if (p3 != null)
										{
											string bulletName = LanguageControl.Get(
												"Blocks",
												"SniperBullet:0",
												"DisplayName");

											p3.ComponentGui.DisplaySmallMessage(
												LanguageControl.Get("Messages", "NeedAmmo").Replace("{0}", bulletName),
												Color.White, true, false);
										}

										ComponentPlayer playerScopeEmpty = componentMiner.ComponentPlayer;

										if (playerScopeEmpty != null && playerScopeEmpty.GameWidget != null)
										{
											GameWidget gameWidget4 = playerScopeEmpty.GameWidget;

											if (gameWidget4.ActiveCamera is IScalableCamera)
											{
												gameWidget4.ActiveCamera = gameWidget4.FindCamera<FppCamera>(true);
											}
										}
									}

									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = Vector3.Zero;
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = Vector3.Zero;
									componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 0f;

									ComponentFirstPersonModel fp2 =
										componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();

									if (fp2 != null)
									{
										fp2.ItemOffsetOrder = Vector3.Zero;
										fp2.ItemRotationOrder = Vector3.Zero;
									}

									break;
								}
						}
					}
				}
			}

			return false;
		}

		public override int GetProcessInventoryItemCapacity(IInventory inventory, int slotIndex, int value)
		{
			if (value == m_SniperBulletBlockIndex && SniperBlock.GetBulletNum(Terrain.ExtractData(inventory.GetSlotValue(slotIndex))) < MaxBullets)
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
			if (SniperBlock.GetBulletNum(data) < MaxBullets)
			{
				processedValue = 0;
				processedCount = 0;
				int newData = SniperBlock.SetSniperState(SniperBlock.SetBulletNum(data, MaxBullets), SniperState.Loaded);
				int newValue = Terrain.MakeBlockValue(m_SniperBlockIndex, 0, newData);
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
