using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Engine;
using TemplatesDatabase;
using static Game.Izh43Block;

namespace Game
{
	// Token: 0x02000032 RID: 50
	public class SubsystemIzh43Behavior : SubsystemBlockBehavior
	{
		// Token: 0x17000014 RID: 20
		// (get) Token: 0x0600010A RID: 266 RVA: 0x0000AC64 File Offset: 0x00008E64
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

		// Token: 0x0600010B RID: 267 RVA: 0x0000AC90 File Offset: 0x00008E90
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
		}

		private int m_Izh43BlockIndex;
		private int m_Izh43BulletBlockIndex;

		// Token: 0x0600010C RID: 268 RVA: 0x0000AD2C File Offset: 0x00008F2C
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

					if (contents == m_Izh43BlockIndex && slotCount > 0)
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
							if (0.2f * aimTime < 1.2f) aim.Direction.Y += 0.1f * (aimTime - 1f);
							else aim.Direction.Y += 0.3f;
						}
						aim.Direction = Vector3.Normalize(aim.Direction + noise * 2f);

						int data = Terrain.ExtractData(slotValue);
						Izh43State izhState = Izh43Block.GetIzh43State(data);
						int bulletNum = Izh43Block.GetBulletNum(data);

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
									// No dispara aquí, es de corredera: dispara al soltar
									break;
								}
							case AimState.Cancelled:
								{
									m_aimStartTimes.Remove(componentMiner);
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemOffsetOrder = Vector3.Zero;
									componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = Vector3.Zero;
									componentMiner.ComponentCreature.ComponentCreatureModel.AimHandAngleOrder = 0f;
									ComponentFirstPersonModel fp = componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();
									if (fp != null) { fp.ItemOffsetOrder = Vector3.Zero; fp.ItemRotationOrder = Vector3.Zero; }
									ComponentPlayer p = componentMiner.ComponentPlayer;
									if (p != null) p.ComponentGui.DisplaySmallMessage("Recargue Municion", Color.White, false, false);
									break;
								}
							case AimState.Completed:
								{
									m_aimStartTimes.Remove(componentMiner);
									// FIX SPAS-12: en Completed SIN Periodic, dispara siempre
									if (izhState == Izh43State.Loaded && bulletNum > 0)
									{
										Vector3 muzzle = componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition
											+ componentMiner.ComponentCreature.ComponentBody.Matrix.Right * 0.3f
											- componentMiner.ComponentCreature.ComponentBody.Matrix.Up * 0.2f;
										Vector3 dir = Vector3.Normalize(muzzle + aim.Direction * 10f - muzzle);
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

										m_subsystemAudio.PlaySound("Audio/Armas/shotgun fuego", 1.5f, m_random.Float(-0.1f, 0.1f), componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 10f, true);
										ComponentPlayer p2 = componentMiner.ComponentPlayer;
										if (p2 != null)
										{
											Vector3 viewDir = Vector3.Normalize(p2.GameWidget.ActiveCamera.ViewDirection);
											m_subsystemParticles.AddParticleSystem(new GunFireParticleSystem(m_subsystemTerrain, muzzle + 0.3f * dir, dir), false);
										}
										m_subsystemNoise.MakeNoise(muzzle, 1f, 40f);

										int remaining = bulletNum - 1;
										int newData = Izh43Block.SetIzh43State(Izh43Block.SetBulletNum(data, remaining), remaining > 0 ? Izh43State.Loaded : Izh43State.Empty);
										int newValue = Terrain.MakeBlockValue(m_Izh43BlockIndex, 0, newData);
										// En Completed la escritura es directa, no la de InProgress
										inventory.RemoveSlotItems(activeSlotIndex, 1);
										inventory.AddSlotItems(activeSlotIndex, newValue, 1);

										if (p2 != null) p2.ComponentGui.DisplaySmallMessage(remaining.ToString(CultureInfo.InvariantCulture), Color.White, false, false);
										componentMiner.ComponentCreature.ComponentCreatureModel.InHandItemRotationOrder = new Vector3(-1.3f, 0f, 0f);
									}
									else
									{
										m_subsystemAudio.PlaySound("Audio/Armas/Empty fire", 1f, m_random.Float(-0.1f, 0.1f), componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 3f, true);
										ComponentPlayer p3 = componentMiner.ComponentPlayer;
										if (p3 != null)
										{
											string bulletName = LanguageControl.Get("Blocks", "Izh43Bullet:0", "DisplayName");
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
					}
				}
			}
			return false;
		}

		// Token: 0x0600010D RID: 269 RVA: 0x0000B450 File Offset: 0x00009650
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

		// Token: 0x040000CB RID: 203
		public SubsystemTerrain m_subsystemTerrain;

		// Token: 0x040000CC RID: 204
		public SubsystemTime m_subsystemTime;

		// Token: 0x040000CD RID: 205
		public SubsystemProjectiles m_subsystemProjectiles;

		// Token: 0x040000CE RID: 206
		public SubsystemParticles m_subsystemParticles;

		// Token: 0x040000CF RID: 207
		public SubsystemAudio m_subsystemAudio;

		// Token: 0x040000D0 RID: 208
		private SubsystemGameInfo m_subsystemGameInfo;

		// Token: 0x040000D1 RID: 209
		public SubsystemNoise m_subsystemNoise;

		// Token: 0x040000D2 RID: 210
		public Game.Random m_random = new Game.Random();

		// Token: 0x040000D3 RID: 211
		public Dictionary<ComponentMiner, double> m_aimStartTimes = new Dictionary<ComponentMiner, double>();

		// Token: 0x040000D4 RID: 212
		public bool fire;
	}
}
