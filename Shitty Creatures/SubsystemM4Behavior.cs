using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Engine;
using TemplatesDatabase;
using static Game.M4Block;

namespace Game
{
	// Token: 0x02000033 RID: 51
	public class SubsystemM4Behavior : SubsystemBlockBehavior
	{
		// Token: 0x17000015 RID: 21
		// (get) Token: 0x06000110 RID: 272 RVA: 0x0000B52C File Offset: 0x0000972C
		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					BlocksManager.GetBlockIndex(typeof(M4Block), true, false)
				};
			}
		}

		// Token: 0x06000111 RID: 273 RVA: 0x0000B558 File Offset: 0x00009758
		private const int MaxBullets = 22;
		private const float FireInterval = 0.075f; // 800 rpm real, dentro de 700-970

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
			m_M4BlockIndex = BlocksManager.GetBlockIndex<M4Block>(false, false);
			m_M4BulletBlockIndex = BlocksManager.GetBlockIndex<M4Bullet>(false, false);
		}

		// Campos nuevos:
		private int m_M4BlockIndex;
		private int m_M4BulletBlockIndex;

		// Token: 0x06000112 RID: 274 RVA: 0x0000B5F4 File Offset: 0x000097F4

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

					if (num == m_M4BlockIndex && slotCount > 0)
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

									M4State m4State = M4Block.GetM4State(data);
									int bulletNum = M4Block.GetBulletNum(data);

									if (m4State == M4State.Loaded && bulletNum > 0)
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
													FirearmProjectileBlock.FirearmProjectileType.M4));

											Vector3 spreadSize = new Vector3(
												0.008f, 0.008f, 0.04f);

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
												"Audio/Armas/M4 fuego",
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

											m_subsystemNoise.MakeNoise(muzzle, 1f, 40f);

											int remaining = bulletNum - 1;

											int newData = M4Block.SetM4State(
												M4Block.SetBulletNum(data, remaining),
												remaining > 0
													? M4State.Loaded
													: M4State.Empty);

											num2 = Terrain.MakeBlockValue(
												m_M4BlockIndex,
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
													new Vector3(-0.8f, 0f, 0f);
											}
										}
									}
									else if (m4State == M4State.Empty)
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
													"M4Bullet:0",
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

		// Token: 0x06000113 RID: 275 RVA: 0x0000BE18 File Offset: 0x0000A018
		public override int GetProcessInventoryItemCapacity(IInventory inventory, int slotIndex, int value)
		{
			if (value == m_M4BulletBlockIndex && M4Block.GetBulletNum(Terrain.ExtractData(inventory.GetSlotValue(slotIndex))) < MaxBullets)
			{
				return 1;
			}
			return 0;
		}

		// Token: 0x06000114 RID: 276 RVA: 0x0000BE68 File Offset: 0x0000A068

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

			int bulletNum = M4Block.GetBulletNum(data);

			if (bulletNum < MaxBullets)
			{
				processedValue = 0;
				processedCount = 0;

				inventory.RemoveSlotItems(slotIndex, 1);

				int newData = M4Block.SetM4State(
					M4Block.SetBulletNum(data, MaxBullets),
					M4State.Loaded);

				int newValue = Terrain.MakeBlockValue(
					m_M4BlockIndex,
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

		// Token: 0x040000D5 RID: 213
		public SubsystemTerrain m_subsystemTerrain;

		// Token: 0x040000D6 RID: 214
		public SubsystemTime m_subsystemTime;

		// Token: 0x040000D7 RID: 215
		public SubsystemProjectiles m_subsystemProjectiles;

		// Token: 0x040000D8 RID: 216
		public SubsystemParticles m_subsystemParticles;

		// Token: 0x040000D9 RID: 217
		public SubsystemAudio m_subsystemAudio;

		// Token: 0x040000DA RID: 218
		private SubsystemGameInfo m_subsystemGameInfo;

		// Token: 0x040000DB RID: 219
		public SubsystemNoise m_subsystemNoise;

		// Token: 0x040000DC RID: 220
		public Game.Random m_random = new Game.Random();

		// Token: 0x040000DD RID: 221
		public Dictionary<ComponentMiner, double> m_aimStartTimes = new Dictionary<ComponentMiner, double>();
		public Dictionary<ComponentMiner, double> m_lastFireTimes = new Dictionary<ComponentMiner, double>();

		// Token: 0x040000DE RID: 222
		public bool fire;
	}
}
