using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Engine;
using TemplatesDatabase;
using static Game.Mac10Block;

namespace Game
{
	// Token: 0x02000034 RID: 52
	public class SubsystemMac10Behavior : SubsystemBlockBehavior
	{
		// Token: 0x17000016 RID: 22
		// (get) Token: 0x06000116 RID: 278 RVA: 0x0000BEF8 File Offset: 0x0000A0F8
		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					BlocksManager.GetBlockIndex(typeof(Mac10Block), true, false)
				};
			}
		}

		// Token: 0x06000117 RID: 279 RVA: 0x0000BF24 File Offset: 0x0000A124
		private const int MaxBullets = 30;
		private const float FireInterval = 0.055f; // 1090 rpm real .45 ACP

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
			m_Mac10BlockIndex = BlocksManager.GetBlockIndex<Mac10Block>(false, false);
			m_Mac10BulletBlockIndex = BlocksManager.GetBlockIndex<Mac10Bullet>(false, false);
		}

		// Campos nuevos:
		private int m_Mac10BlockIndex;
		private int m_Mac10BulletBlockIndex;

		// Token: 0x06000118 RID: 280 RVA: 0x0000BFC0 File Offset: 0x0000A1C0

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

					if (num == m_Mac10BlockIndex && slotCount > 0)
					{
						double gameTime;

						if (!m_aimStartTimes.TryGetValue(componentMiner, out gameTime))
						{
							gameTime = m_subsystemTime.GameTime;
							m_aimStartTimes[componentMiner] = gameTime;
						}

						float num3 = (float)(m_subsystemTime.GameTime - gameTime);
						float num4 = (float)MathUtils.Remainder(
							m_subsystemTime.GameTime, 1000.0);

						Vector3 v = (float)(
							(componentMiner.ComponentCreature.ComponentBody.IsSneaking
								? 0.00999999977648258
								: 0.0299999993294477)
							+ 0.200000002980232 *
							(double)MathUtils.Saturate((num3 - 6.5f) / 40f))
							* new Vector3
							{
								X = SimplexNoise.OctavedNoise(
									num4, 2f, 3, 2f, 0.5f, false),

								Y = SimplexNoise.OctavedNoise(
									num4 + 100f, 2f, 3, 2f, 0.5f, false),

								Z = SimplexNoise.OctavedNoise(
									num4 + 200f, 2f, 3, 2f, 0.5f, false)
							};

						if (num3 > 1f)
						{
							if (0.2f * num3 < 1.2f)
							{
								vector.Y += 0.1f * (num3 - 1f);
							}
							else
							{
								vector.Y += 0.3f;
							}
						}

						vector = Vector3.Normalize(vector + v * 2f);

						switch (state)
						{
							case AimState.InProgress:
								{
									ComponentFirstPersonModel firstPersonModel =
										componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();

									ComponentPlayer player = componentMiner.ComponentPlayer;

									if (firstPersonModel != null)
									{
										if (player != null)
										{
											player.ComponentAimingSights.ShowAimingSights(
												aim.Position,
												vector);
										}

										firstPersonModel.ItemOffsetOrder =
											new Vector3(-0.21f, 0.15f, 0.08f);

										firstPersonModel.ItemRotationOrder =
											new Vector3(-0.7f, 0f, 0f);
									}

									componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 1.4f;

									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder =
										new Vector3(-0.08f, -0.08f, 0.07f);

									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder =
										new Vector3(-1.7f, 0f, 0f);

									int data = Terrain.ExtractData(slotValue);

									Mac10State macState = Mac10Block.GetMac10State(data);
									int bulletNum = Mac10Block.GetBulletNum(data);

									if (macState == Mac10State.Loaded && bulletNum > 0)
									{
										if (GetCanFire(componentMiner, FireInterval))
										{
											Vector3 muzzle =
												componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition
												+ componentMiner.ComponentCreature.ComponentBody.Matrix.Right * 0.3f
												- componentMiner.ComponentCreature.ComponentBody.Matrix.Up * 0.2f;

											Vector3 dir = Vector3.Normalize(
												muzzle + aim.Direction * 10f - muzzle);

											Vector3 right = Vector3.Normalize(
												Vector3.Cross(dir, Vector3.UnitY));

											Vector3 up = Vector3.Normalize(
												Vector3.Cross(dir, right));

											int projectileValue = Terrain.MakeBlockValue(
												BlocksManager.GetBlockIndex(
													typeof(FirearmProjectileBlock), true, false),
												0,
												FirearmProjectileBlock.SetProjectileType(
													0,
													FirearmProjectileBlock.FirearmProjectileType.MAC10));

											// MAC-10: mayor dispersión
											Vector3 spreadSize = new Vector3(
												0.012f, 0.012f, 0.035f);

											Vector3 spread =
												m_random.Float(-spreadSize.X, spreadSize.X) * right
												+ m_random.Float(-spreadSize.Y, spreadSize.Y) * up
												+ m_random.Float(-spreadSize.Z, spreadSize.Z) * dir;

											m_subsystemProjectiles.FireProjectile(
												projectileValue,
												muzzle,
												300f * (dir + spread),
												Vector3.Zero,
												componentMiner.ComponentCreature);

											m_subsystemAudio.PlaySound(
												"Audio/Armas/mac 10 fuego",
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

											m_subsystemNoise.MakeNoise(muzzle, 0.8f, 30f);

											int remaining = bulletNum - 1;

											int newData = Mac10Block.SetMac10State(
												Mac10Block.SetBulletNum(data, remaining),
												remaining > 0
													? Mac10State.Loaded
													: Mac10State.Empty);

											num2 = Terrain.MakeBlockValue(
												m_Mac10BlockIndex,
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
											{
												firstPersonModel.ItemRotationOrder =
													new Vector3(-0.7f, 0f, 0f);
											}
										}
									}
									else if (macState == Mac10State.Empty)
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
													"Mac10Bullet:0",
													"DisplayName");

												player.ComponentGui.DisplaySmallMessage(
													LanguageControl.Get(
														"Messages",
														"NeedAmmo").Replace("{0}", bulletName),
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

									ComponentFirstPersonModel firstPersonModel2 =
										componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();

									if (firstPersonModel2 != null)
									{
										firstPersonModel2.ItemOffsetOrder = Vector3.Zero;
										firstPersonModel2.ItemRotationOrder = Vector3.Zero;
									}

									break;
								}

							case AimState.Completed:
								{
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

									ComponentFirstPersonModel firstPersonModel3 =
										componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();

									if (firstPersonModel3 != null)
									{
										firstPersonModel3.ItemOffsetOrder = Vector3.Zero;
										firstPersonModel3.ItemRotationOrder = Vector3.Zero;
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

		// Token: 0x06000119 RID: 281 RVA: 0x0000C7E4 File Offset: 0x0000A9E4
		public override int GetProcessInventoryItemCapacity(IInventory inventory, int slotIndex, int value)
		{
			if (value == m_Mac10BulletBlockIndex && Mac10Block.GetBulletNum(Terrain.ExtractData(inventory.GetSlotValue(slotIndex))) < MaxBullets)
			{
				return 1;
			}
			return 0;
		}

		// Token: 0x0600011A RID: 282 RVA: 0x0000C834 File Offset: 0x0000AA34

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

			int slotValue = inventory.GetSlotValue(slotIndex);
			int data = Terrain.ExtractData(slotValue);

			int bulletNum = Mac10Block.GetBulletNum(data);

			if (bulletNum < MaxBullets)
			{
				processedValue = 0;
				processedCount = 0;

				inventory.RemoveSlotItems(slotIndex, 1);

				int newData = Mac10Block.SetMac10State(
					Mac10Block.SetBulletNum(data, MaxBullets),
					Mac10State.Loaded);

				int newValue = Terrain.MakeBlockValue(
					m_Mac10BlockIndex,
					0,
					newData);

				inventory.AddSlotItems(slotIndex, newValue, 1);

				// Sonido de recarga
				var subsystemPlayers =
					base.Project.FindSubsystem<SubsystemPlayers>(true);

				if (subsystemPlayers != null && m_subsystemAudio != null)
				{
					for (int i = 0; i < subsystemPlayers.ComponentPlayers.Count; i++)
					{
						var componentPlayer = subsystemPlayers.ComponentPlayers[i];

						if (componentPlayer != null &&
							componentPlayer.ComponentMiner != null &&
							componentPlayer.ComponentMiner.Inventory == inventory)
						{
							Vector3 position =
								componentPlayer.ComponentCreatureModel.EyePosition;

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
		private bool GetCanFire(ComponentMiner componentMiner, float interval)
		{
			double lastFireTime;
			if (!m_lastFireTimes.TryGetValue(componentMiner, out lastFireTime)) lastFireTime = -1.0;
			if (m_subsystemTime.GameTime - lastFireTime >= interval)
			{
				m_lastFireTimes[componentMiner] = m_subsystemTime.GameTime;
				return true;
			}
			return false;
		}

		// Token: 0x040000DF RID: 223
		public SubsystemTerrain m_subsystemTerrain;

		// Token: 0x040000E0 RID: 224
		public SubsystemTime m_subsystemTime;

		// Token: 0x040000E1 RID: 225
		public SubsystemProjectiles m_subsystemProjectiles;

		// Token: 0x040000E2 RID: 226
		public SubsystemParticles m_subsystemParticles;

		// Token: 0x040000E3 RID: 227
		public SubsystemAudio m_subsystemAudio;

		// Token: 0x040000E4 RID: 228
		private SubsystemGameInfo m_subsystemGameInfo;

		// Token: 0x040000E5 RID: 229
		public SubsystemNoise m_subsystemNoise;

		// Token: 0x040000E6 RID: 230
		public Game.Random m_random = new Game.Random();

		// Token: 0x040000E7 RID: 231
		public Dictionary<ComponentMiner, double> m_aimStartTimes = new Dictionary<ComponentMiner, double>();

		// Token: 0x040000E8 RID: 232
		public bool fire;
	}
}
