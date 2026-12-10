using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Engine;
using TemplatesDatabase;
using static Game.DesertEagleBlock;

namespace Game
{
	public class SubsystemDesertEagleBehavior : SubsystemBlockBehavior
	{
		private const int MaxBullets = 7; // .50 AE, 7 balas
		private const float FireInterval = 0.35f; // semi-auto .50 AE, retroceso fuerte
		private const float ProjectileSpeed = 320f; // se mantiene tu velocidad

		public override int[] HandledBlocks
		{
			get
			{
				return new int[]
				{
					BlocksManager.GetBlockIndex(typeof(DesertEagleBlock), true, false)
				};
			}
		}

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
			m_DesertEagleBlockIndex = BlocksManager.GetBlockIndex<DesertEagleBlock>(false, false);
			// Mantengo DesertEagleBullet como lo tenías tú, no lo cambio a BulletBlock
			m_DesertEagleBulletIndex = BlocksManager.GetBlockIndex(typeof(DesertEagleBullet), true, false);
			fire = true;
		}

		private int m_DesertEagleBlockIndex;
		private int m_DesertEagleBulletIndex;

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

					if (contents == m_DesertEagleBlockIndex && slotCount > 0)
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
						DesertEagleState desertState = DesertEagleBlock.GetDesertEagleState(data);
						int bulletNum = DesertEagleBlock.GetBulletNum(data);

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

									if (desertState == DesertEagleState.Loaded && bulletNum > 0)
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
												FirearmProjectileBlock.SetProjectileType(0, FirearmProjectileBlock.FirearmProjectileType.DESERTEAGLE));

											Vector3 spreadSize = new Vector3(0.010f, 0.010f, 0.04f);
											Vector3 spread = m_random.Float(-spreadSize.X, spreadSize.X) * right
												+ m_random.Float(-spreadSize.Y, spreadSize.Y) * up
												+ m_random.Float(-spreadSize.Z, spreadSize.Z) * dir;
											m_subsystemProjectiles.FireProjectile(projectileValue, muzzle, ProjectileSpeed * (dir + spread), Vector3.Zero, componentMiner.ComponentCreature);

											m_subsystemAudio.PlaySound("Audio/Armas/desert eagle fuego", 1.5f, m_random.Float(-0.1f, 0.1f), componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 10f, true);
											ComponentPlayer p2 = componentMiner.ComponentPlayer;
											if (p2 != null)
											{
												Vector3 viewDir = Vector3.Normalize(p2.GameWidget.ActiveCamera.ViewDirection);
												m_subsystemParticles.AddParticleSystem(new GunFireParticleSystem(m_subsystemTerrain, muzzle + 1.3f * viewDir, viewDir), false);
											}
											m_subsystemNoise.MakeNoise(muzzle, 1f, 40f);

											int remaining = bulletNum - 1;
											int newData = DesertEagleBlock.SetDesertEagleState(DesertEagleBlock.SetBulletNum(data, remaining), remaining > 0 ? DesertEagleState.Loaded : DesertEagleState.Empty);
											newValue = Terrain.MakeBlockValue(m_DesertEagleBlockIndex, 0, newData);

											if (p2 != null) p2.ComponentGui.DisplaySmallMessage(remaining.ToString(CultureInfo.InvariantCulture), Color.White, true, false);
											if (firstPersonModel != null) firstPersonModel.ItemRotationOrder = new Vector3(-1.5f, 0f, 0f);
										}
									}
									else if (desertState == DesertEagleState.Empty)
									{
										if (m_subsystemTime.PeriodicGameTimeEvent(0.5, 0.0))
										{
											m_subsystemAudio.PlaySound("Audio/Armas/Empty fire", 1f, m_random.Float(-0.1f, 0.1f), componentMiner.ComponentCreature.ComponentCreatureModel.EyePosition, 3f, true);
											ComponentPlayer p3 = componentMiner.ComponentPlayer;
											if (p3 != null)
											{
												string bulletName = LanguageControl.Get("Blocks", "DesertEagleBullet:0", "DisplayName");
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

		public override int GetProcessInventoryItemCapacity(IInventory inventory, int slotIndex, int value)
		{
			if (value == m_DesertEagleBulletIndex && DesertEagleBlock.GetBulletNum(Terrain.ExtractData(inventory.GetSlotValue(slotIndex))) < MaxBullets)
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
			if (DesertEagleBlock.GetBulletNum(data) < MaxBullets)
			{
				processedValue = 0;
				processedCount = 0;
				int newData = DesertEagleBlock.SetDesertEagleState(DesertEagleBlock.SetBulletNum(data, MaxBullets), DesertEagleState.Loaded);
				int newValue = Terrain.MakeBlockValue(m_DesertEagleBlockIndex, 0, newData);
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
		public Dictionary<ComponentMiner, double> m_lastFireTimes = new Dictionary<ComponentMiner, double>();
		public bool fire;
	}
}
