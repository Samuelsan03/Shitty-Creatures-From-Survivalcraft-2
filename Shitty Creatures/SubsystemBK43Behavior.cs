using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Engine;
using TemplatesDatabase;
using static Game.BK43Block;

namespace Game
{
	// Token: 0x020000F5 RID: 245
	public class SubsystemBK43Behavior : SubsystemBlockBehavior
	{
		// Token: 0x170000E0 RID: 224
		// (get) Token: 0x06000901 RID: 2305 RVA: 0x00062A4C File Offset: 0x00060C4C
		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					BlocksManager.GetBlockIndex(typeof(BK43Block), true, false)
				};
			}
		}

		// Token: 0x06000902 RID: 2306 RVA: 0x00062A78 File Offset: 0x00060C78
		private const int MaxBullets = 2; // doble cañón
		private const float FireInterval = 1.5f; // break-action, no automática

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
			m_BK43BlockIndex = BlocksManager.GetBlockIndex<BK43Block>(false, false);
			m_BK43BulletBlockIndex = BlocksManager.GetBlockIndex<BK43BulletBlock>(false, false);
			fire = true;
		}

		private int m_BK43BlockIndex;
		private int m_BK43BulletBlockIndex;

		// Token: 0x06000903 RID: 2307 RVA: 0x00062B14 File Offset: 0x00060D14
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

					if (contents == m_BK43BlockIndex && slotCount > 0)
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
							if (aimTime < 6f) aim.Direction.Y += 0.1f * (aimTime - 1f);
							else aim.Direction.Y += 0.3f;
						}
						aim.Direction = Vector3.Normalize(aim.Direction + noise * 2f);

						int data = Terrain.ExtractData(slotValue);
						BK43State bk43State = BK43Block.GetBK43State(data);
						int bulletNum = BK43Block.GetBulletNum(data);

						switch (state)
						{
							case AimState.InProgress:
								{
									ComponentFirstPersonModel firstPersonModel = componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();
									if (firstPersonModel != null)
									{
										ComponentPlayer player = componentMiner.ComponentPlayer;
										if (player != null) player.ComponentAimingSights.ShowAimingSights(aim.Position, aim.Direction);
										firstPersonModel.ItemOffsetOrder = new Vector3(-0.21f, 0.15f, 0.08f);
										firstPersonModel.ItemRotationOrder = new Vector3(-0.7f, 0f, 0f);
									}
									componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 1.4f;
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = new Vector3(-0.08f, -0.08f, 0.07f);
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);

									if (bk43State == BK43State.Loaded && bulletNum > 0)
									{
										if (GetCanFire(componentMiner, FireInterval))
										{
											Vector3 muzzle = componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition
												+ componentMiner.ComponentCreature.ComponentBody.Matrix.Right * 0.3f
												- componentMiner.ComponentCreature.ComponentBody.Matrix.Up * 0.2f;
											Vector3 dir = Vector3.Normalize(muzzle + aim.Direction * 10f - muzzle);
											Vector3 right = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY));
											Vector3 up = Vector3.Normalize(Vector3.Cross(dir, right));

											int projectileValue = Terrain.MakeBlockValue(
												BlocksManager.GetBlockIndex(typeof(FirearmProjectileBlock), true, false), 0,
												FirearmProjectileBlock.SetProjectileType(0, FirearmProjectileBlock.FirearmProjectileType.BK43));

											// Buckshot: 8 perdigones por tiro, dispersión grande
											Vector3 spreadSize = new Vector3(0.035f, 0.035f, 0.04f);
											for (int i = 0; i < 8; i++)
											{
												Vector3 spread = m_random.Float(-spreadSize.X, spreadSize.X) * right
													+ m_random.Float(-spreadSize.Y, spreadSize.Y) * up
													+ m_random.Float(-spreadSize.Z, spreadSize.Z) * dir;
												m_subsystemProjectiles.FireProjectile(projectileValue, muzzle, 300f * (dir + spread), Vector3.Zero, componentMiner.ComponentCreature);
											}

											m_subsystemAudio.PlaySound("Audio/Armas/bk 43", 1f, m_random.Float(-0.1f, 0.1f), componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 15f, true);
											ComponentPlayer p2 = componentMiner.ComponentPlayer;
											m_subsystemParticles.AddParticleSystem(new GunFireParticleSystem(m_subsystemTerrain, muzzle + 1.3f * dir, dir), false);
											m_subsystemNoise.MakeNoise(muzzle, 1.5f, 50f);

											int remaining = bulletNum - 1;
											int newData = BK43Block.SetBK43State(BK43Block.SetBulletNum(data, remaining), remaining > 0 ? BK43State.Loaded : BK43State.Empty);
											newValue = Terrain.MakeBlockValue(m_BK43BlockIndex, 0, newData);

											if (p2 != null) p2.ComponentGui.DisplaySmallMessage(remaining.ToString(), Color.White, true, false);
											if (firstPersonModel != null) firstPersonModel.ItemRotationOrder = new Vector3(-0.85f, 0f, 0f);
										}
									}
									else if (bk43State == BK43State.Empty)
									{
										if (GetCanFire(componentMiner, 0.5f))
										{
											m_subsystemAudio.PlaySound("Audio/Armas/Empty fire", 1f, m_random.Float(-0.1f, 0.1f), componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 3f, true);
											ComponentPlayer p3 = componentMiner.ComponentPlayer;
											if (p3 != null)
											{
												string bulletName = LanguageControl.Get("Blocks", "BK43BulletBlock:0", "DisplayName");
												p3.ComponentGui.DisplaySmallMessage(LanguageControl.Get("Messages", "NeedAmmo").Replace("{0}", bulletName), Color.White, true, false);
											}
										}
									}
									break;
								}
							case AimState.Cancelled:
							case AimState.Completed:
								{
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

		// Token: 0x06000904 RID: 2308 RVA: 0x00063314 File Offset: 0x00061514
		public override int GetProcessInventoryItemCapacity(IInventory inventory, int slotIndex, int value)
		{
			if (value == m_BK43BulletBlockIndex && BK43Block.GetBulletNum(Terrain.ExtractData(inventory.GetSlotValue(slotIndex))) < MaxBullets)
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
			if (BK43Block.GetBulletNum(data) < MaxBullets)
			{
				processedValue = 0;
				processedCount = 0;
				int newData = BK43Block.SetBK43State(BK43Block.SetBulletNum(data, MaxBullets), BK43State.Loaded);
				int newValue = Terrain.MakeBlockValue(m_BK43BlockIndex, 0, newData);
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

		// Token: 0x0400078B RID: 1931
		public SubsystemTerrain m_subsystemTerrain;

		// Token: 0x0400078C RID: 1932
		public SubsystemTime m_subsystemTime;

		// Token: 0x0400078D RID: 1933
		public SubsystemProjectiles m_subsystemProjectiles;

		// Token: 0x0400078E RID: 1934
		public SubsystemParticles m_subsystemParticles;

		// Token: 0x0400078F RID: 1935
		public SubsystemAudio m_subsystemAudio;

		// Token: 0x04000790 RID: 1936
		private SubsystemGameInfo m_subsystemGameInfo;

		// Token: 0x04000791 RID: 1937
		public SubsystemNoise m_subsystemNoise;

		// Token: 0x04000792 RID: 1938
		public Random m_random = new Random();

		// Token: 0x04000793 RID: 1939
		public Dictionary<ComponentMiner, double> m_aimStartTimes = new Dictionary<ComponentMiner, double>();

		// Token: 0x04000794 RID: 1940
		public bool fire;
	}
}
