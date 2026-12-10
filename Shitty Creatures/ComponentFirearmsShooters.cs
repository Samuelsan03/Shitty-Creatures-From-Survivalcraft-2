using System;
using Engine;
using Engine.Graphics;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentFirearmsShooters : Component, IUpdateable
	{
		public enum ShooterStatus
		{
			Loaded,
			Reloading,
			Healed
		}

		public enum FirearmType
		{
			SingleShot,
			BoltAction,
			LeverAction,
			PumpAction,
			Revolver,
			SemiAutomatic,
			Burst,
			Automatic
		}

		public struct FirearmDef
		{
			public string WeaponBlockName;
			public FirearmProjectileBlock.FirearmProjectileType ProjectileType;
			public FirearmType Type;
			public int MaxBullets;
			public float FireInterval;
			public float BulletSpeed;
			public int ProjectilesPerShot;
			public Vector3 Spread;
			public float NoiseRadius;
			public float ReloadTimeMultiplier;

			public int WeaponIndex
			{
				get { return BlocksManager.GetBlockIndex(WeaponBlockName, true); }
			}

			public static int GetBulletNum(int data)
			{
				return (data >> 4) & 127;
			}

			public static int SetBulletNum(int data, int bulletNum)
			{
				return (data & -2033) | ((bulletNum & 127) << 4);
			}

			public static readonly FirearmDef AK47 = new FirearmDef
			{
				WeaponBlockName = "AKBlock",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.AK47,
				Type = FirearmType.Automatic,
				MaxBullets = 30,
				FireInterval = 0.1f,
				BulletSpeed = 280f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.01f, 0.01f, 0.05f),
				NoiseRadius = 40f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef AK48 = new FirearmDef
			{
				WeaponBlockName = "AK48Block",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.AK48,
				Type = FirearmType.Automatic,
				MaxBullets = 60,
				FireInterval = 0.08f,
				BulletSpeed = 280f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.01f, 0.01f, 0.05f),
				NoiseRadius = 40f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef Izh43 = new FirearmDef
			{
				WeaponBlockName = "Izh43Block",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.IZH43,
				Type = FirearmType.PumpAction,
				MaxBullets = 2,
				FireInterval = 1.0f,
				BulletSpeed = 290f,
				ProjectilesPerShot = 8,
				Spread = new Vector3(0.09f, 0.09f, 0.02f),
				NoiseRadius = 40f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef DesertEagle = new FirearmDef
			{
				WeaponBlockName = "DesertEagleBlock",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.DESERTEAGLE,
				Type = FirearmType.SemiAutomatic,
				MaxBullets = 7,
				FireInterval = 0.4f,
				BulletSpeed = 320f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0f, 0.08f, 0.08f),
				NoiseRadius = 40f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef SPAS12 = new FirearmDef
			{
				WeaponBlockName = "SPAS12Block",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.SPAS12,
				Type = FirearmType.PumpAction,
				MaxBullets = 8,
				FireInterval = 0.25f,
				BulletSpeed = 280f,
				ProjectilesPerShot = 8,
				Spread = new Vector3(0.09f, 0.09f, 0.02f),
				NoiseRadius = 40f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef M4 = new FirearmDef
			{
				WeaponBlockName = "M4Block",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.M4,
				Type = FirearmType.Automatic,
				MaxBullets = 22,
				FireInterval = 0.075f,
				BulletSpeed = 300f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.008f, 0.008f, 0.04f),
				NoiseRadius = 40f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef Sniper = new FirearmDef
			{
				WeaponBlockName = "SniperBlock",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.SNIPER,
				Type = FirearmType.BoltAction,
				MaxBullets = 1,
				FireInterval = 1.5f,
				BulletSpeed = 450f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.001f, 0.001f, 0.001f),
				NoiseRadius = 80f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef AUG = new FirearmDef
			{
				WeaponBlockName = "AUGBlock",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.AUG,
				Type = FirearmType.Automatic,
				MaxBullets = 30,
				FireInterval = 0.086f,
				BulletSpeed = 320f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.008f, 0.008f, 0.04f),
				NoiseRadius = 40f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef SCAR = new FirearmDef
			{
				WeaponBlockName = "SCARBlock",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.SCAR,
				Type = FirearmType.Automatic,
				MaxBullets = 20,
				FireInterval = 0.11f,
				BulletSpeed = 310f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.01f, 0.01f, 0.03f),
				NoiseRadius = 45f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef Mac10 = new FirearmDef
			{
				WeaponBlockName = "Mac10Block",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.MAC10,
				Type = FirearmType.Automatic,
				MaxBullets = 30,
				FireInterval = 0.055f,
				BulletSpeed = 300f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.012f, 0.012f, 0.035f),
				NoiseRadius = 30f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef P90 = new FirearmDef
			{
				WeaponBlockName = "P90Block",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.P90,
				Type = FirearmType.Automatic,
				MaxBullets = 50,
				FireInterval = 0.067f,
				BulletSpeed = 320f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.01f, 0.01f, 0.04f),
				NoiseRadius = 35f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef Minigun = new FirearmDef
			{
				WeaponBlockName = "MinigunBlock",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.MINIGUN,
				Type = FirearmType.Automatic,
				MaxBullets = 100,
				FireInterval = 0.03f,
				BulletSpeed = 330f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.02f, 0.02f, 0.08f),
				NoiseRadius = 50f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef Revolver = new FirearmDef
			{
				WeaponBlockName = "RevolverBlock",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.REVOLVER,
				Type = FirearmType.Revolver,
				MaxBullets = 6,
				FireInterval = 0.6f,
				BulletSpeed = 320f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.008f, 0.008f, 0.02f),
				NoiseRadius = 40f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef Famas = new FirearmDef
			{
				WeaponBlockName = "FamasBlock",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.FAMAS,
				Type = FirearmType.Automatic,
				MaxBullets = 25,
				FireInterval = 0.052f,
				BulletSpeed = 315f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.012f, 0.012f, 0.04f),
				NoiseRadius = 35f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef AA12 = new FirearmDef
			{
				WeaponBlockName = "AA12Block",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.AA12,
				Type = FirearmType.Automatic,
				MaxBullets = 20,
				FireInterval = 0.2f,
				BulletSpeed = 350f,
				ProjectilesPerShot = 8,
				Spread = new Vector3(0.03f, 0.03f, 0.06f),
				NoiseRadius = 45f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef M249 = new FirearmDef
			{
				WeaponBlockName = "M249Block",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.M249,
				Type = FirearmType.Automatic,
				MaxBullets = 100,
				FireInterval = 0.071f,
				BulletSpeed = 310f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.015f, 0.015f, 0.04f),
				NoiseRadius = 50f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef G3 = new FirearmDef
			{
				WeaponBlockName = "G3Block",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.G3,
				Type = FirearmType.Automatic,
				MaxBullets = 20,
				FireInterval = 0.109f,
				BulletSpeed = 290f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.009f, 0.009f, 0.04f),
				NoiseRadius = 40f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef Mendoza = new FirearmDef
			{
				WeaponBlockName = "MendozaBlock",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.MENDOZA,
				Type = FirearmType.Automatic,
				MaxBullets = 32,
				FireInterval = 0.10f,
				BulletSpeed = 200f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.012f, 0.012f, 0.04f),
				NoiseRadius = 40f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef Groza = new FirearmDef
			{
				WeaponBlockName = "GrozaBlock",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.GROZA,
				Type = FirearmType.Automatic,
				MaxBullets = 30,
				FireInterval = 0.08f,
				BulletSpeed = 290f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.009f, 0.009f, 0.04f),
				NoiseRadius = 40f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef KA = new FirearmDef
			{
				WeaponBlockName = "KABlock",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.KA,
				Type = FirearmType.Automatic,
				MaxBullets = 40,
				FireInterval = 0.067f,
				BulletSpeed = 320f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.007f, 0.007f, 0.03f),
				NoiseRadius = 35f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef Master308 = new FirearmDef
			{
				WeaponBlockName = "Master308Block",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.MASTER308,
				Type = FirearmType.SemiAutomatic,
				MaxBullets = 10,
				FireInterval = 0.48f,
				BulletSpeed = 340f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.004f, 0.004f, 0.04f),
				NoiseRadius = 50f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef BK43 = new FirearmDef
			{
				WeaponBlockName = "BK43Block",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.BK43,
				Type = FirearmType.PumpAction,
				MaxBullets = 2,
				FireInterval = 1.5f,
				BulletSpeed = 300f,
				ProjectilesPerShot = 8,
				Spread = new Vector3(0.035f, 0.035f, 0.04f),
				NoiseRadius = 50f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef Uzi = new FirearmDef
			{
				WeaponBlockName = "UziBlock",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.UZI,
				Type = FirearmType.Automatic,
				MaxBullets = 30,
				FireInterval = 0.1f,
				BulletSpeed = 320f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.01f, 0.01f, 0.04f),
				NoiseRadius = 40f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef MP5SSD = new FirearmDef
			{
				WeaponBlockName = "MP5SSDBlock",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.MP5SD,
				Type = FirearmType.Automatic,
				MaxBullets = 30,
				FireInterval = 0.086f,
				BulletSpeed = 290f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.009f, 0.009f, 0.04f),
				NoiseRadius = 20f,
				ReloadTimeMultiplier = 1f
			};

			public static readonly FirearmDef FX05 = new FirearmDef
			{
				WeaponBlockName = "FX05Block",
				ProjectileType = FirearmProjectileBlock.FirearmProjectileType.FX05,
				Type = FirearmType.Automatic,
				MaxBullets = 30,
				FireInterval = 0.08f,
				BulletSpeed = 310f,
				ProjectilesPerShot = 1,
				Spread = new Vector3(0.009f, 0.009f, 0.04f),
				NoiseRadius = 40f,
				ReloadTimeMultiplier = 1f
			};
		}

		private ShooterStatus? m_currentStatus;
		private double m_statusStartTime;
		private const double StatusDisplayDuration = 2.0;

		public Vector2 MaxShootingDistance = new Vector2(5f, 100f);
		public float SelfHealProbability = 0f;
		private double m_nextSelfHealTime;

		private bool m_isAiming = false;
		private bool m_isFiring = false;
		private bool m_isReloading = false;
		private double m_animationStartTime;
		private double m_fireTime;

		private SubsystemTime m_subsystemTime;
		private SubsystemProjectiles m_subsystemProjectiles;
		private SubsystemAudio m_subsystemAudio;
		private SubsystemParticles m_subsystemParticles;
		private SubsystemNoise m_subsystemNoise;
		private SubsystemTerrain m_subsystemTerrain;
		private SubsystemBodies m_subsystemBodies;
		private ComponentCreature m_componentCreature;
		private ComponentChaseBehavior m_componentChaseBehavior;
		private ComponentNewChaseBehavior m_componentNewChaseBehavior;
		private ComponentBanditChaseBehavior m_componentBanditChaseBehavior;
		private ComponentZombieChaseBehavior m_componentZombieChaseBehavior;
		private ComponentCreatureModel m_componentModel;
		private ComponentCreatureSounds m_componentCreatureSounds;
		private ComponentMiner m_componentMiner;
		private ComponentInventory m_componentInventory;
		private ComponentNewInventory m_componentNewInventory;
		private ComponentPathfinding m_componentPathfinding;
		private Game.Random m_random = new Game.Random();

		private double m_lastShootTime;
		private double m_lastReloadTime;
		private FirearmDef m_currentDef;
		private bool m_hasWeapon = false;
		private int m_shotsSinceLastReload = 0;
		private bool m_isMelee = false;
		private double m_lastMeleeAttackTime;

		private void TransitionToStatus(ShooterStatus newStatus)
		{
			m_currentStatus = newStatus;
			m_statusStartTime = m_subsystemTime != null ? m_subsystemTime.GameTime : 0.0;
		}

		private void ClearStatus()
		{
			m_currentStatus = null;
		}

		private void UpdateStatusStateMachine(double currentTime)
		{
			if (m_currentStatus.HasValue && currentTime - m_statusStartTime >= StatusDisplayDuration)
			{
				ClearStatus();
			}
		}

		private ComponentCreature GetTarget()
		{
			if (m_componentChaseBehavior != null && m_componentChaseBehavior.Target != null)
			{
				return m_componentChaseBehavior.Target;
			}
			if (m_componentNewChaseBehavior != null && m_componentNewChaseBehavior.Target != null)
			{
				return m_componentNewChaseBehavior.Target;
			}
			if (m_componentBanditChaseBehavior != null && m_componentBanditChaseBehavior.Target != null)
			{
				return m_componentBanditChaseBehavior.Target;
			}
			if (m_componentZombieChaseBehavior != null && m_componentZombieChaseBehavior.Target != null)
			{
				return m_componentZombieChaseBehavior.Target;
			}
			return null;
		}

		private IInventory GetInventory()
		{
			if (m_componentMiner != null && m_componentMiner.Inventory != null)
			{
				return m_componentMiner.Inventory;
			}
			if (m_componentNewInventory != null)
			{
				return m_componentNewInventory;
			}
			if (m_componentInventory != null)
			{
				return m_componentInventory;
			}
			return null;
		}

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			base.Load(valuesDictionary, idToEntityMap);
			SelfHealProbability = valuesDictionary.GetValue<float>("SelfHealProbability", 0f);
			m_nextSelfHealTime = 0.0;
			m_subsystemTime = base.Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemProjectiles = base.Project.FindSubsystem<SubsystemProjectiles>(true);
			m_subsystemAudio = base.Project.FindSubsystem<SubsystemAudio>(true);
			m_subsystemParticles = base.Project.FindSubsystem<SubsystemParticles>(true);
			m_subsystemNoise = base.Project.FindSubsystem<SubsystemNoise>(true);
			m_subsystemTerrain = base.Project.FindSubsystem<SubsystemTerrain>(true);
			m_subsystemBodies = base.Project.FindSubsystem<SubsystemBodies>(true);
			m_componentCreature = base.Entity.FindComponent<ComponentCreature>(true);
			m_componentChaseBehavior = base.Entity.FindComponent<ComponentChaseBehavior>(false);
			m_componentNewChaseBehavior = base.Entity.FindComponent<ComponentNewChaseBehavior>(false);
			m_componentBanditChaseBehavior = base.Entity.FindComponent<ComponentBanditChaseBehavior>(false);
			m_componentZombieChaseBehavior = base.Entity.FindComponent<ComponentZombieChaseBehavior>(false);
			m_componentModel = base.Entity.FindComponent<ComponentCreatureModel>(true);
			m_componentMiner = base.Entity.FindComponent<ComponentMiner>(true);
			m_componentInventory = base.Entity.FindComponent<ComponentInventory>(true);
			m_componentNewInventory = base.Entity.FindComponent<ComponentNewInventory>(false);
			m_componentPathfinding = base.Entity.FindComponent<ComponentPathfinding>(true);
			m_componentCreatureSounds = base.Entity.FindComponent<ComponentCreatureSounds>(true);
			if (m_componentCreature == null || m_componentMiner == null || GetInventory() == null)
			{
				throw new InvalidOperationException("NPC necesita ComponentCreature y ComponentMiner con inventario para usar armas de fuego.");
			}
			m_currentStatus = null;
			m_statusStartTime = 0.0;
			m_hasWeapon = false;
			m_shotsSinceLastReload = 0;
		}

		public void Update(float dt)
		{
			if (AchievementsManager.IsCelebrationActive)
			{
				return;
			}
			double currentTime = m_subsystemTime.GameTime;
			UpdateStatusStateMachine(currentTime);
			if (m_componentCreature.ComponentHealth.Health <= 0f)
			{
				ResetAnimations();
				ClearStatus();
				return;
			}
			ComponentBanditHerdBehavior ourBanditHerd = Entity.FindComponent<ComponentBanditHerdBehavior>();
			if (ourBanditHerd != null)
			{
				if (GetTarget() != null)
				{
					ComponentBanditHerdBehavior targetBanditHerd = GetTarget().Entity.FindComponent<ComponentBanditHerdBehavior>();
					if (targetBanditHerd != null && string.Equals(ourBanditHerd.HerdName, targetBanditHerd.HerdName, StringComparison.OrdinalIgnoreCase))
					{
						ResetAnimations();
						if (m_componentBanditChaseBehavior != null && m_componentBanditChaseBehavior.Target == GetTarget())
						{
							m_componentBanditChaseBehavior.StopAttack();
						}
						return;
					}
				}
			}
			if (m_isReloading)
			{
				ApplyReloadingAnimation(dt);
				double actualReloadTime = m_hasWeapon ? m_currentDef.ReloadTimeMultiplier : 1.0;
				if (currentTime - m_animationStartTime >= actualReloadTime)
				{
					m_isReloading = false;
					m_shotsSinceLastReload = 0;
					if (m_hasWeapon)
					{
						IInventory inventory = GetInventory();
						int slot = inventory.ActiveSlotIndex;
						int slotValue = inventory.GetSlotValue(slot);
						int data = Terrain.ExtractData(slotValue);
						int newData = FirearmDef.SetBulletNum(data, m_currentDef.MaxBullets);
						int newValue = Terrain.MakeBlockValue(m_currentDef.WeaponIndex, 0, newData);
						if (newValue != slotValue)
						{
							inventory.RemoveSlotItems(slot, 1);
							inventory.AddSlotItems(slot, newValue, 1);
						}
					}
					if (m_subsystemParticles != null && m_subsystemTerrain != null)
					{
						try
						{
							Vector3 basePosition = m_componentCreature.ComponentCreatureModel.EyePosition;
							Vector3 readyPosition = basePosition + new Vector3(0f, 0.2f, 0f);
							KillParticleSystem readyParticles = new KillParticleSystem(m_subsystemTerrain, readyPosition, 0.5f);
							m_subsystemParticles.AddParticleSystem(readyParticles, false);
							for (int i = 0; i < 3; i++)
							{
								Vector3 offset = new Vector3(m_random.Float(-0.2f, 0.2f), m_random.Float(0.1f, 0.4f), m_random.Float(-0.2f, 0.2f));
								KillParticleSystem additionalParticles = new KillParticleSystem(m_subsystemTerrain, basePosition + offset, 0.5f);
								m_subsystemParticles.AddParticleSystem(additionalParticles, false);
							}
							if (m_subsystemParticles != null && m_componentCreature != null)
							{
								Vector3 pos = m_componentCreature.ComponentCreatureModel.EyePosition + new Vector3(0f, 0.2f, 0f);
								Vector3 vel = new Vector3(0f, 0.5f, 0f);
								string text = LanguageControl.Get("ComponentFirearmsShooters", 2);
								ReloadStatusParticleSystem ps = new ReloadStatusParticleSystem(pos, vel, text);
								m_subsystemParticles.AddParticleSystem(ps, false);
								TransitionToStatus(ShooterStatus.Loaded);
							}
						}
						catch (Exception ex)
						{
							Log.Warning("Error mostrando particulas de balas listas: " + ex.Message);
						}
					}
					m_isAiming = false;
					m_lastShootTime = currentTime;
				}
				return;
			}
			if (m_isFiring)
			{
				ApplyFiringAnimation(dt);
				float fireAnimationTime = IsCurrentWeaponAutomatic() ? 0.1f : 0.2f;
				if (IsCurrentWeaponSniper())
				{
					fireAnimationTime = 0.5f;
				}
				if (currentTime - m_fireTime >= fireAnimationTime)
				{
					m_isFiring = false;
				}
				return;
			}
			ComponentCreature target = GetTarget();
			if (target == null)
			{
				ResetAnimations();
				m_hasWeapon = false;
				return;
			}
			if (m_componentCreature.ComponentHealth.Health > 0f && m_componentCreature.ComponentHealth.Health <= 0.2f)
			{
				if (currentTime >= m_nextSelfHealTime)
				{
					if (m_random.Float(0f, 1f) < SelfHealProbability)
					{
						m_componentCreature.ComponentHealth.Heal(1f);
						if (m_subsystemParticles != null)
						{
							Vector3 feetPos = m_componentCreature.ComponentBody.Position;
							Vector3 velocity = new Vector3(0f, 0.5f, 0f);
							string healText = LanguageControl.Get("ComponentFirearmsShooters", 0);
							HealTextParticleSystem particleSystem = new HealTextParticleSystem(feetPos, velocity, healText);
							m_subsystemParticles.AddParticleSystem(particleSystem, false);
							TransitionToStatus(ShooterStatus.Healed);
						}
						if (m_subsystemAudio != null)
						{
							Vector3 feetPos2 = m_componentCreature.ComponentBody.Position;
							m_subsystemAudio.PlaySound("Audio/Armas/reload", 0.5f, 0f, feetPos2, 10f, true);
						}
						if (m_componentCreatureSounds != null)
						{
							m_componentCreatureSounds.PlayAttackSound();
						}
					}
					m_nextSelfHealTime = currentTime + 0.5;
				}
			}
			float distance = Vector3.Distance(m_componentCreature.ComponentBody.Position, target.ComponentBody.Position);
			if (distance <= MaxShootingDistance.X)
			{
				if (!m_isMelee)
				{
					if (FindMeleeWeapon())
					{
						SwitchToMeleeMode();
					}
					else if (IsUnarmedMeleeAllowed() && FindEmptySlot())
					{
						SwitchToMeleeMode();
					}
				}
				if (m_isMelee)
				{
					UpdateMeleeMode(dt, target);
					return;
				}
			}
			else
			{
				if (m_isMelee)
				{
					SwitchToRangedMode();
				}
			}
			float maxDistance = MaxShootingDistance.Y;
			if (IsCurrentWeaponSniper() && m_hasWeapon)
			{
				maxDistance = MaxShootingDistance.Y * 3f;
			}
			if (distance > maxDistance)
			{
				ResetAnimations();
				m_hasWeapon = false;
				return;
			}
			FindWeaponInInventory();
			if (!m_hasWeapon)
			{
				ResetAnimations();
				return;
			}
			FirearmDef def = m_currentDef;
			if (IsCurrentWeaponMinigun())
			{
				UpdateMinigunWeapon(currentTime, target);
			}
			else if (def.Type == FirearmType.BoltAction)
			{
				UpdateSniperWeapon(currentTime, target);
			}
			else if (def.Type == FirearmType.Automatic || def.Type == FirearmType.Burst)
			{
				UpdateAutomaticWeapon(currentTime, target);
			}
			else
			{
				UpdatePistolWeapon(currentTime, target);
			}
		}

		private bool IsCurrentWeaponMinigun()
		{
			return m_hasWeapon && m_currentDef.WeaponBlockName == "MinigunBlock";
		}

		private void UpdateMinigunWeapon(double currentTime, ComponentCreature target)
		{
			if (target != null && IsTargetFriendly(target))
			{
				m_isAiming = false;
				CancelAim();
				return;
			}
			if (target == null)
			{
				ResetAnimations();
				m_isAiming = false;
				return;
			}
			if (!m_isAiming)
			{
				if (!m_isReloading)
				{
					StartAiming();
				}
				return;
			}

			// Sostener InProgress, sin Completed y sin Fire().
			// Si mandas Completed, el subsystem borra m_aimStartTimes y el spool nunca termina.
			// La pose la pone el miner, no ApplyAimingAnimation.
			Vector3 shootPosition = m_componentCreature.ComponentCreatureModel.EyePosition
				+ m_componentCreature.ComponentBody.Matrix.Right * 0.3f
				- m_componentCreature.ComponentBody.Matrix.Up * 0.2f;
			Vector3 targetPosition = target.ComponentCreatureModel.EyePosition;
			Vector3 direction = Vector3.Normalize(targetPosition - shootPosition);
			Ray3 ray = new Ray3(shootPosition, direction);

			try
			{
				m_componentMiner.Aim(ray, AimState.InProgress);
			}
			catch (Exception ex)
			{
				Log.Warning("Error apuntando minigun: " + ex.Message);
			}

			// Spool y cadencia los maneja el subsystem con aimTime + GetCanFire.
			// Aqui solo vigilamos que se acaben las balas.
			// ShouldReload lee el bulletNum real del slot, que el subsystem va bajando.
			if (ShouldReload(currentTime))
			{
				StartReloading();
			}
		}

		private void UpdateAutomaticWeapon(double currentTime, ComponentCreature target)
		{
			if (target != null && IsTargetFriendly(target))
			{
				m_isAiming = false;
				return;
			}
			if (target == null)
			{
				ResetAnimations();
				m_isAiming = false;
				return;
			}
			if (!m_isAiming)
			{
				if (!m_isReloading)
				{
					m_isAiming = true;
					m_animationStartTime = currentTime;
				}
				return;
			}
			ApplyAimingAnimation(target);
			float aimTimeRequired = 0.3f;
			if (currentTime - m_animationStartTime >= aimTimeRequired)
			{
				if (currentTime - m_lastShootTime >= GetCurrentFireRate())
				{
					if (target != null && !IsTargetFriendly(target) && target.ComponentHealth.Health > 0f)
					{
						Fire(target);
						m_lastShootTime = currentTime;
						m_shotsSinceLastReload++;
						if (ShouldReload(currentTime))
						{
							StartReloading();
						}
					}
					else
					{
						m_isAiming = false;
					}
				}
			}
		}

		private void UpdatePistolWeapon(double currentTime, ComponentCreature target)
		{
			if (target != null && IsTargetFriendly(target))
			{
				m_isAiming = false;
				return;
			}
			if (target == null)
			{
				ResetAnimations();
				m_isAiming = false;
				return;
			}
			if (!m_isAiming)
			{
				if (!m_isReloading)
				{
					StartAiming();
				}
				return;
			}
			ApplyAimingAnimation(target);
			float aimTime = 0.5f;
			if (IsCurrentWeaponShotgun())
			{
				aimTime *= 0.8f;
			}
			if (currentTime - m_animationStartTime >= aimTime)
			{
				if (currentTime - m_lastShootTime >= GetCurrentFireRate())
				{
					if (target != null && !IsTargetFriendly(target) && target.ComponentHealth.Health > 0f)
					{
						Fire(target);
						m_lastShootTime = currentTime;
						m_shotsSinceLastReload++;
						if (ShouldReload(currentTime))
						{
							StartReloading();
						}
					}
					m_isAiming = false;
				}
			}
		}

		private bool IsTargetFriendly(ComponentCreature target)
		{
			if (target == null || m_componentCreature == null)
			{
				return false;
			}
			if (target == m_componentCreature)
			{
				return true;
			}
			ComponentNewHerdBehavior ourNewHerd = Entity.FindComponent<ComponentNewHerdBehavior>();
			ComponentHerdBehavior ourOldHerd = Entity.FindComponent<ComponentHerdBehavior>();
			ComponentBanditHerdBehavior ourBanditHerd = Entity.FindComponent<ComponentBanditHerdBehavior>();
			ComponentZombieHerdBehavior ourZombieHerd = Entity.FindComponent<ComponentZombieHerdBehavior>();
			ComponentNewHerdBehavior targetNewHerd = target.Entity.FindComponent<ComponentNewHerdBehavior>();
			ComponentHerdBehavior targetOldHerd = target.Entity.FindComponent<ComponentHerdBehavior>();
			ComponentBanditHerdBehavior targetBanditHerd = target.Entity.FindComponent<ComponentBanditHerdBehavior>();
			ComponentZombieHerdBehavior targetZombieHerd = target.Entity.FindComponent<ComponentZombieHerdBehavior>();
			ComponentPlayer targetPlayer = target.Entity.FindComponent<ComponentPlayer>();
			if (ourBanditHerd != null && targetBanditHerd != null)
			{
				return string.Equals(ourBanditHerd.HerdName, targetBanditHerd.HerdName, StringComparison.OrdinalIgnoreCase);
			}
			if ((ourBanditHerd != null && IsCreatureBandit(target)) || (targetBanditHerd != null && IsCreatureBandit(m_componentCreature)))
			{
				return false;
			}
			if (targetPlayer != null)
			{
				if (ourNewHerd != null)
				{
					return !ourNewHerd.CanAttackCreature(target);
				}
				else if (ourOldHerd != null)
				{
					string herdName = ourOldHerd.HerdName;
					return herdName.Equals("player", StringComparison.OrdinalIgnoreCase) || herdName.ToLower().Contains("guardian");
				}
				else if (ourBanditHerd != null || ourZombieHerd != null)
				{
					return false;
				}
			}
			if (ourNewHerd != null && targetNewHerd != null)
			{
				return !ourNewHerd.CanAttackCreature(target);
			}
			else if (ourOldHerd != null && targetOldHerd != null)
			{
				return ourOldHerd.HerdName == targetOldHerd.HerdName;
			}
			else if (ourZombieHerd != null && targetZombieHerd != null)
			{
				return ourZombieHerd.HerdName == targetZombieHerd.HerdName;
			}
			if (ourNewHerd != null && targetOldHerd != null)
			{
				return !ourNewHerd.CanAttackCreature(target);
			}
			else if (ourOldHerd != null && targetNewHerd != null)
			{
				ComponentHerdBehavior tempHerd = target.Entity.FindComponent<ComponentHerdBehavior>();
				if (tempHerd != null)
				{
					return ourOldHerd.HerdName == tempHerd.HerdName;
				}
			}
			return false;
		}

		private bool IsCreatureBandit(ComponentCreature creature)
		{
			if (creature == null)
			{
				return false;
			}
			ComponentBanditChaseBehavior banditChase = creature.Entity.FindComponent<ComponentBanditChaseBehavior>();
			if (banditChase != null)
			{
				return true;
			}
			ComponentBanditHerdBehavior banditHerd = creature.Entity.FindComponent<ComponentBanditHerdBehavior>();
			if (banditHerd != null)
			{
				return true;
			}
			string entityName = creature.Entity.GetType().Name.ToLower();
			if (entityName.Contains("bandit") || entityName.Contains("bandido"))
			{
				return true;
			}
			string templateName = creature.Entity.ValuesDictionary.DatabaseObject.Name.ToLower();
			if (templateName.Contains("bandit") || templateName.Contains("bandido"))
			{
				return true;
			}
			return false;
		}

		private void UpdateSniperWeapon(double currentTime, ComponentCreature target)
		{
			if (target != null && IsTargetFriendly(target))
			{
				m_isAiming = false;
				CancelAim();
				return;
			}
			if (target == null)
			{
				ResetAnimations();
				m_isAiming = false;
				return;
			}
			if (!m_isAiming)
			{
				if (!m_isReloading)
				{
					StartAiming();
				}
				return;
			}

			// El miner hace la pose. Sin ApplySniperAimingAnimation.
			Vector3 shootPosition = m_componentCreature.ComponentCreatureModel.EyePosition
				+ m_componentCreature.ComponentBody.Matrix.Right * 0.3f
				- m_componentCreature.ComponentBody.Matrix.Up * 0.2f;
			Vector3 targetPosition = target.ComponentCreatureModel.EyePosition;
			Vector3 direction = Vector3.Normalize(targetPosition - shootPosition);
			Ray3 ray = new Ray3(shootPosition, direction);

			try
			{
				m_componentMiner.Aim(ray, AimState.InProgress);
			}
			catch (Exception ex)
			{
				Log.Warning("Error apuntando sniper: " + ex.Message);
			}

			if (currentTime - m_animationStartTime >= 1.0f)
			{
				if (currentTime - m_lastShootTime >= GetCurrentFireRate())
				{
					if (target != null && !IsTargetFriendly(target) && target.ComponentHealth.Health > 0f)
					{
						try
						{
							// Disparo = Completed, como el mosquete.
							m_componentMiner.Aim(ray, AimState.Completed);
						}
						catch (Exception ex)
						{
							Log.Error("Error al disparar sniper: " + ex.Message);
						}
						if (m_componentCreatureSounds != null)
						{
							m_componentCreatureSounds.PlayAttackSound();
						}
						m_lastShootTime = currentTime;
						m_shotsSinceLastReload++;
						if (ShouldReload(currentTime))
						{
							StartReloading();
						}
					}
					m_isAiming = false;
				}
			}
		}

		private void StartAiming()
		{
			m_isAiming = true;
			m_isFiring = false;
			m_isReloading = false;
			m_animationStartTime = m_subsystemTime.GameTime;
		}

		private void ApplyAimingAnimation(ComponentCreature target)
		{
			if (m_componentModel != null)
			{
				m_componentModel.AimHandAngleOrder = 1.4f;
				m_componentModel.InHandItemOffsetOrder = new Vector3(-0.08f, -0.08f, 0.07f);
				m_componentModel.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);
				if (target != null)
				{
					m_componentModel.LookAtOrder = new Vector3?(target.ComponentCreatureModel.EyePosition);
				}
			}
		}

		private void ApplyFiringAnimation(float dt)
		{
			if (m_componentModel != null)
			{
				float timeSinceFire = (float)(m_subsystemTime.GameTime - m_fireTime);
				float recoilFactor = (float)(1.5f - timeSinceFire * 8f);
				recoilFactor = MathUtils.Max(recoilFactor, 1.0f);
				m_componentModel.AimHandAngleOrder = 1.4f * recoilFactor;
				m_componentModel.InHandItemOffsetOrder = new Vector3(-0.08f, -0.08f, 0.07f - (0.05f * (1.5f - recoilFactor)));
				m_componentModel.InHandItemRotationOrder = new Vector3(-1.7f + (0.3f * (1.5f - recoilFactor)), 0f, 0f);
			}
		}

		private void ApplyReloadingAnimation(float dt)
		{
			if (m_componentModel != null)
			{
				m_componentModel.AimHandAngleOrder = 0.0f;
				m_componentModel.InHandItemOffsetOrder = Vector3.Zero;
				m_componentModel.InHandItemRotationOrder = Vector3.Zero;
				m_componentModel.LookAtOrder = null;
			}
		}

		private void ResetAnimations()
		{
			CancelAim();
			m_isAiming = false;
			m_isFiring = false;
			m_isReloading = false;
			m_isMelee = false;
			if (m_componentModel != null)
			{
				m_componentModel.AimHandAngleOrder = 0f;
				m_componentModel.InHandItemOffsetOrder = Vector3.Zero;
				m_componentModel.InHandItemRotationOrder = Vector3.Zero;
				m_componentModel.LookAtOrder = null;
				m_componentModel.AttackOrder = false;
			}
		}

		private void FindWeaponInInventory()
		{
			IInventory inventory = GetInventory();
			if (inventory == null)
			{
				m_hasWeapon = false;
				return;
			}
			int activeSlotValue = inventory.GetSlotValue(inventory.ActiveSlotIndex);
			if (activeSlotValue != 0)
			{
				int blockIndex = Terrain.ExtractContents(activeSlotValue);
				if (blockIndex == FirearmDef.AK47.WeaponIndex) { m_currentDef = FirearmDef.AK47; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.AK48.WeaponIndex) { m_currentDef = FirearmDef.AK48; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.Izh43.WeaponIndex) { m_currentDef = FirearmDef.Izh43; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.DesertEagle.WeaponIndex) { m_currentDef = FirearmDef.DesertEagle; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.SPAS12.WeaponIndex) { m_currentDef = FirearmDef.SPAS12; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.M4.WeaponIndex) { m_currentDef = FirearmDef.M4; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.Sniper.WeaponIndex) { m_currentDef = FirearmDef.Sniper; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.AUG.WeaponIndex) { m_currentDef = FirearmDef.AUG; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.SCAR.WeaponIndex) { m_currentDef = FirearmDef.SCAR; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.Mac10.WeaponIndex) { m_currentDef = FirearmDef.Mac10; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.P90.WeaponIndex) { m_currentDef = FirearmDef.P90; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.Minigun.WeaponIndex) { m_currentDef = FirearmDef.Minigun; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.Revolver.WeaponIndex) { m_currentDef = FirearmDef.Revolver; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.Famas.WeaponIndex) { m_currentDef = FirearmDef.Famas; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.AA12.WeaponIndex) { m_currentDef = FirearmDef.AA12; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.M249.WeaponIndex) { m_currentDef = FirearmDef.M249; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.G3.WeaponIndex) { m_currentDef = FirearmDef.G3; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.Mendoza.WeaponIndex) { m_currentDef = FirearmDef.Mendoza; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.Groza.WeaponIndex) { m_currentDef = FirearmDef.Groza; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.KA.WeaponIndex) { m_currentDef = FirearmDef.KA; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.Master308.WeaponIndex) { m_currentDef = FirearmDef.Master308; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.BK43.WeaponIndex) { m_currentDef = FirearmDef.BK43; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.BK43.WeaponIndex) { m_currentDef = FirearmDef.BK43; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.Uzi.WeaponIndex) { m_currentDef = FirearmDef.Uzi; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.MP5SSD.WeaponIndex) { m_currentDef = FirearmDef.MP5SSD; m_hasWeapon = true; return; }
				if (blockIndex == FirearmDef.FX05.WeaponIndex) { m_currentDef = FirearmDef.FX05; m_hasWeapon = true; return; }
			}
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (slotValue != 0)
				{
					int blockIndex = Terrain.ExtractContents(slotValue);
					if (blockIndex == FirearmDef.AK47.WeaponIndex) { m_currentDef = FirearmDef.AK47; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.AK48.WeaponIndex) { m_currentDef = FirearmDef.AK48; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.Izh43.WeaponIndex) { m_currentDef = FirearmDef.Izh43; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.DesertEagle.WeaponIndex) { m_currentDef = FirearmDef.DesertEagle; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.SPAS12.WeaponIndex) { m_currentDef = FirearmDef.SPAS12; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.M4.WeaponIndex) { m_currentDef = FirearmDef.M4; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.Sniper.WeaponIndex) { m_currentDef = FirearmDef.Sniper; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.AUG.WeaponIndex) { m_currentDef = FirearmDef.AUG; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.SCAR.WeaponIndex) { m_currentDef = FirearmDef.SCAR; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.Mac10.WeaponIndex) { m_currentDef = FirearmDef.Mac10; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.P90.WeaponIndex) { m_currentDef = FirearmDef.P90; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.Minigun.WeaponIndex) { m_currentDef = FirearmDef.Minigun; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.Revolver.WeaponIndex) { m_currentDef = FirearmDef.Revolver; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.Famas.WeaponIndex) { m_currentDef = FirearmDef.Famas; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.AA12.WeaponIndex) { m_currentDef = FirearmDef.AA12; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.M249.WeaponIndex) { m_currentDef = FirearmDef.M249; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.G3.WeaponIndex) { m_currentDef = FirearmDef.G3; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.Mendoza.WeaponIndex) { m_currentDef = FirearmDef.Mendoza; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.Groza.WeaponIndex) { m_currentDef = FirearmDef.Groza; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.KA.WeaponIndex) { m_currentDef = FirearmDef.KA; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.Master308.WeaponIndex) { m_currentDef = FirearmDef.Master308; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.BK43.WeaponIndex) { m_currentDef = FirearmDef.BK43; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.BK43.WeaponIndex) { m_currentDef = FirearmDef.BK43; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.Uzi.WeaponIndex) { m_currentDef = FirearmDef.Uzi; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.MP5SSD.WeaponIndex) { m_currentDef = FirearmDef.MP5SSD; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
					if (blockIndex == FirearmDef.FX05.WeaponIndex) { m_currentDef = FirearmDef.FX05; m_hasWeapon = true; inventory.ActiveSlotIndex = i; return; }
				}
			}
			m_hasWeapon = false;
		}

		private void CancelAim()
		{
			try
			{
				if (m_componentMiner != null && m_hasWeapon)
				{
					Vector3 eye = m_componentCreature.ComponentCreatureModel.EyePosition;
					Ray3 ray = new Ray3(eye, Vector3.UnitZ);
					m_componentMiner.Aim(ray, AimState.Cancelled);
				}
			}
			catch (Exception ex)
			{
				Log.Warning("Error cancelando aim: " + ex.Message);
			}
		}

		private void Fire(ComponentCreature target)
		{
			if (target == null || IsTargetFriendly(target))
			{
				m_isFiring = true;
				m_fireTime = m_subsystemTime.GameTime;
				return;
			}
			m_isFiring = true;
			m_fireTime = m_subsystemTime.GameTime;
			if (!m_hasWeapon)
			{
				return;
			}
			if (target == null || target.ComponentHealth.Health <= 0f)
			{
				return;
			}
			try
			{
				Vector3 shootPosition = m_componentCreature.ComponentCreatureModel.EyePosition + m_componentCreature.ComponentBody.Matrix.Right * 0.3f - m_componentCreature.ComponentBody.Matrix.Up * 0.2f;
				Vector3 targetPosition = target.ComponentCreatureModel.EyePosition;
				if (m_currentDef.Type == FirearmType.BoltAction)
				{
					targetPosition = target.ComponentBody.Position;
					targetPosition.Y += 0.5f;
				}
				Vector3 direction = Vector3.Normalize(targetPosition - shootPosition);
				Ray3 ray = new Ray3(shootPosition, direction);
				// Pulsar: InProgress. Igual que el jugador manteniendo apuntado.
				m_componentMiner.Aim(ray, AimState.InProgress);
				// Soltar: Completed. Aqui disparan Izh43, Revolver y el mosquete.
				// SPAS12, M4, P90, Famas, AA12, M249, G3, Mendoza, Groza, KA, Master308, BK43 y DesertEagle en Completed solo resetean pose, no disparan doble.
				// Minigun NO pasa por Fire(), sostiene InProgress en UpdateMinigunWeapon.
				m_componentMiner.Aim(ray, AimState.Completed);
				if (m_componentCreatureSounds != null)
				{
					m_componentCreatureSounds.PlayAttackSound();
				}
			}
			catch (Exception ex)
			{
				Log.Error("Error al disparar: " + ex.Message);
			}
		}

		private bool ShouldReload(double currentTime)
		{
			if (!m_hasWeapon)
			{
				return false;
			}
			IInventory inventory = GetInventory();
			if (inventory != null)
			{
				int slotValue = inventory.GetSlotValue(inventory.ActiveSlotIndex);
				int bulletNum = FirearmDef.GetBulletNum(Terrain.ExtractData(slotValue));
				if (bulletNum <= 0)
				{
					return true;
				}
			}
			if (m_currentDef.Type == FirearmType.BoltAction)
			{
				return m_shotsSinceLastReload >= 1;
			}
			if (m_shotsSinceLastReload >= m_currentDef.MaxBullets)
			{
				return true;
			}
			return false;
		}

		private void StartReloading()
		{
			CancelAim();
			m_isAiming = false;
			m_isFiring = false;
			m_isReloading = true;
			m_animationStartTime = m_subsystemTime.GameTime;
			m_lastReloadTime = m_subsystemTime.GameTime;
			if (m_componentModel != null)
			{
				m_componentModel.AimHandAngleOrder = 0f;
				m_componentModel.InHandItemOffsetOrder = Vector3.Zero;
				m_componentModel.InHandItemRotationOrder = Vector3.Zero;
				m_componentModel.LookAtOrder = null;
			}
			if (m_subsystemParticles != null && m_subsystemTerrain != null)
			{
				try
				{
					Vector3 basePosition = m_componentCreature.ComponentCreatureModel.EyePosition;
					KillParticleSystem reloadParticles = new KillParticleSystem(m_subsystemTerrain, basePosition, 0.5f);
					m_subsystemParticles.AddParticleSystem(reloadParticles, false);
					for (int i = 0; i < 3; i++)
					{
						Vector3 offset = new Vector3(m_random.Float(-0.2f, 0.2f), m_random.Float(0.1f, 0.4f), m_random.Float(-0.2f, 0.2f));
						KillParticleSystem additionalParticles = new KillParticleSystem(m_subsystemTerrain, basePosition + offset, 0.5f);
						m_subsystemParticles.AddParticleSystem(additionalParticles, false);
					}
					if (m_subsystemParticles != null && m_componentCreature != null)
					{
						Vector3 pos = m_componentCreature.ComponentCreatureModel.EyePosition + new Vector3(0f, 0.2f, 0f);
						Vector3 vel = new Vector3(0f, 0.5f, 0f);
						string text = LanguageControl.Get("ComponentFirearmsShooters", 1);
						ReloadStatusParticleSystem ps = new ReloadStatusParticleSystem(pos, vel, text);
						m_subsystemParticles.AddParticleSystem(ps, false);
						TransitionToStatus(ShooterStatus.Reloading);
					}
				}
				catch (Exception ex)
				{
					Log.Warning("Error mostrando particulas de recarga: " + ex.Message);
				}
			}
		}

		private double GetCurrentFireRate()
		{
			if (!m_hasWeapon)
			{
				return 1.0;
			}
			return m_currentDef.FireInterval;
		}

		private bool IsCurrentWeaponAutomatic()
		{
			return m_hasWeapon && (m_currentDef.Type == FirearmType.Automatic || m_currentDef.Type == FirearmType.Burst);
		}

		private bool IsCurrentWeaponSniper()
		{
			return m_hasWeapon && m_currentDef.Type == FirearmType.BoltAction;
		}

		private bool IsCurrentWeaponShotgun()
		{
			return m_hasWeapon && m_currentDef.Type == FirearmType.PumpAction;
		}

		private void SwitchToMeleeMode()
		{
			m_isMelee = true;
			m_isAiming = false;
			m_isFiring = false;
			m_isReloading = false;
			m_lastMeleeAttackTime = m_subsystemTime.GameTime;
			if (m_componentModel != null)
			{
				m_componentModel.AimHandAngleOrder = 0f;
				m_componentModel.InHandItemOffsetOrder = Vector3.Zero;
				m_componentModel.InHandItemRotationOrder = Vector3.Zero;
				m_componentModel.LookAtOrder = null;
			}
		}

		private void SwitchToRangedMode()
		{
			m_isMelee = false;
			FindWeaponInInventory();
		}

		private void UpdateMeleeMode(float dt, ComponentCreature target)
		{
			IInventory inventory = GetInventory();
			if (inventory == null)
			{
				return;
			}
			if (!HasMeleeWeaponEquipped() && !IsUnarmedMeleeAllowed())
			{
				FindMeleeWeapon();
			}
			if (target != null && m_componentModel != null)
			{
				m_componentModel.LookAtOrder = new Vector3?(target.ComponentCreatureModel.EyePosition);
			}
			double currentTime = m_subsystemTime.GameTime;
			if (currentTime - m_lastMeleeAttackTime >= 0.8f)
			{
				AttackMelee(target);
				m_lastMeleeAttackTime = currentTime;
			}
		}

		private bool FindMeleeWeapon()
		{
			IInventory inventory = GetInventory();
			if (inventory == null)
			{
				return false;
			}
			float bestPower = 1f;
			int bestSlot = -1;
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (slotValue != 0)
				{
					float meleePower = BlocksManager.Blocks[Terrain.ExtractContents(slotValue)].GetMeleePower(slotValue);
					if (meleePower > bestPower)
					{
						bestPower = meleePower;
						bestSlot = i;
					}
				}
			}
			if (bestSlot >= 0)
			{
				inventory.ActiveSlotIndex = bestSlot;
				return true;
			}
			return false;
		}

		private bool HasMeleeWeaponEquipped()
		{
			IInventory inventory = GetInventory();
			if (inventory == null)
			{
				return false;
			}
			int activeSlotValue = inventory.GetSlotValue(inventory.ActiveSlotIndex);
			if (activeSlotValue == 0)
			{
				return false;
			}
			float meleePower = BlocksManager.Blocks[Terrain.ExtractContents(activeSlotValue)].GetMeleePower(activeSlotValue);
			return meleePower > 1f;
		}

		private void AttackMelee(ComponentCreature target)
		{
			if (m_componentMiner == null || target == null || m_componentModel == null)
			{
				return;
			}
			m_componentModel.AttackOrder = true;
			if (m_componentModel.IsAttackHitMoment)
			{
				Vector3 hitPoint;
				ComponentBody hitBody = GetHitBody(target.ComponentBody, out hitPoint);
				if (hitBody != null)
				{
					m_componentMiner.Hit(hitBody, hitPoint, m_componentCreature.ComponentBody.Matrix.Forward);
					m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
				}
			}
		}

		private ComponentBody GetHitBody(ComponentBody target, out Vector3 hitPoint)
		{
			Vector3 vector = m_componentCreature.ComponentBody.BoundingBox.Center();
			Vector3 v = target.BoundingBox.Center();
			Ray3 ray = new Ray3(vector, Vector3.Normalize(v - vector));
			BodyRaycastResult? bodyRaycastResult = m_componentMiner.Raycast<BodyRaycastResult>(ray, RaycastMode.Interaction, true, true, true, null);
			if (bodyRaycastResult != null && bodyRaycastResult.Value.Distance < 1.75f && (bodyRaycastResult.Value.ComponentBody == target || bodyRaycastResult.Value.ComponentBody.IsChildOfBody(target) || target.IsChildOfBody(bodyRaycastResult.Value.ComponentBody) || target.StandingOnBody == bodyRaycastResult.Value.ComponentBody))
			{
				hitPoint = bodyRaycastResult.Value.HitPoint();
				return bodyRaycastResult.Value.ComponentBody;
			}
			hitPoint = default(Vector3);
			return null;
		}

		private bool IsUnarmedMeleeAllowed()
		{
			ValuesDictionary values = base.Entity != null ? base.Entity.ValuesDictionary : null;
			if (values == null || values.DatabaseObject == null)
			{
				return false;
			}
			string templateName = values.DatabaseObject.Name;
			return templateName == "Bandit2" || templateName == "Bandit8";
		}

		private bool FindEmptySlot()
		{
			IInventory inventory = GetInventory();
			if (inventory == null)
			{
				return false;
			}
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (inventory.GetSlotValue(i) == 0)
				{
					inventory.ActiveSlotIndex = i;
					return true;
				}
			}
			return false;
		}

		public int UpdateOrder => 1000;
	}
}
