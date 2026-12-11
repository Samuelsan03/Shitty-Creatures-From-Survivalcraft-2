using System;
using System.Collections.Generic;
using System.Reflection;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;
using static Game.SubsystemGreenNightSky;

namespace Game
{
	public class ComponentZombieAI : Component, IUpdateable
	{
		public static float MusketCooldown = 0.02f;
		public static float MusketAimTime = 1.5f;
		public static float CrossbowCooldown = 0.01f;
		public static float CrossbowAimTime = 1.5f;
		public static float BowCooldown = 0.01f;
		public static float BowAimTime = 1.5f;
		public static float RepeatCrossbowCooldown = 0.01f;
		public static float RepeatCrossbowAimTime = 1.5f;
		public static float FlameThrowerCooldown = 0f;
		public static float FlameThrowerAimTime = 1.5f;
		public static float DoubleMusketCooldown = 0.02f;
		public static float DoubleMusketAimTime = 1.5f;
		public static float CannonCooldown = 0.02f;
		public static float CannonAimTime = 1.5f;
		public static float SlingshotCooldown = 0.01f;
		public static float SlingshotAimTime = 1.5f;

		public Vector2 AttackRange = new Vector2(5f, 100f);
		public Vector2 ExplosiveRange = new Vector2(20f, 100f);

		public Vector2 ThrowableRange = new Vector2(5f, 15f);
		public float ThrowableAimTime = 1.5f;
		public float ThrowableCooldown = 0.02f;

		private bool m_canUseInventory;
		private bool m_canEquipClothing;
		private ComponentMiner m_componentMiner;
		private ComponentCreature m_componentCreature;
		private ComponentBody m_componentBody;
		private IInventory m_inventory;
		private ComponentZombieChaseBehavior m_chaseBehavior;
		private ComponentZombieRunAwayBehavior m_zombieRunAwayBehavior;
		private SubsystemTime m_subsystemTime;
		private ComponentCreatureModel m_creatureModel;
		private SubsystemProjectiles m_subsystemProjectiles;
		private ComponentCreatureClothing m_componentClothing;
		private SubsystemTerrain m_subsystemTerrain;
		private SubsystemBodies m_subsystemBodies;
		private ComponentPathfinding m_pathfinding;
		private SubsystemParticles m_subsystemParticles;
		private SubsystemGreenNightSky m_subsystemGreenNightSky;
		private ComponentNoiseAttraction m_componentNoiseAttraction;

		// Nuevo: capacidad de montar
		public bool CanBeMounted = false;
		private ComponentRider m_componentRider;
		private bool m_mountedCombatActive = false;
		private float m_mountSearchCooldown;

		// Lista de criaturas montables (caballos originales + InfectedFly1)
		private static readonly HashSet<string> MountableCreatureTemplates = new HashSet<string>
{
	"Horse_Black_Saddled",
	"Horse_Palomino_Saddled",
	"Camel_Saddled",
	"Horse_Chestnut_Saddled",
	"Horse_White_Saddled",
	"Donkey_Saddled",
	"Horse_Bay_Saddled",
	"InfectedFly1",
	"InfectedBear"
};

		private float m_aimTimer;
		private bool m_isAiming;
		private float m_cooldownTimer;

		private bool m_isEquipping;
		private float m_equipTimer;
		private int m_pendingClothingValue;

		private Random m_random = new Random();

		// Flanqueo lateral para lanzables
		private float m_flankTimer;
		private Vector3 m_flankDirection;
		private bool m_isFlanking;

		private float m_importanceLevel;

		private List<int> m_throwableIndices = new List<int>();

		private DifficultyMode m_currentDifficulty;
		private bool m_flankingEnabled;

		// ========== ARMAS DE FUEGO - COPIA DE ComponentFirearmsShooters (sin dialogos, sin curacion) ==========
		private bool m_isFirearmReloading = false;
		private float m_firearmReloadTimer = 0f;
		private int m_firearmShotsSinceReload = 0;
		private double m_lastFirearmShotTime;
		private bool m_hasCompletedInitialAim = false;
		private FirearmDef m_firearmCurrentDef;
		private bool m_firearmHasDef = false;
		// ============================================

		// Lista de criaturas "normales" (humanoides) que deben usar Miner.Aim para la mayoría de armas
		// ESTA LISTA SE CONSERVA TAL CUAL: los que ESTAN aqui ALZAN LAS MANOS para apuntar y disparar.
		// Los que NO estan en la lista NO levantan el brazo, solo ROTAN el arma.
		private static readonly HashSet<string> s_normalCreatureNames = new HashSet<string>
		{
			"GhostNormal", "GhostFast", "Boomer1", "Boomer2", "Boomer3",
			"FrozenGhost", "FrozenGhostBoomer", "BoomerFrozen",
			"GhostBoomer1", "GhostBoomer2", "GhostBoomer3", "HumanoidSkeleton"
		};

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

		// Lista de todos los FirearmDef para buscar por indice de bloque.
		private static readonly FirearmDef[] FirearmAllDefs = new FirearmDef[]
		{
			FirearmDef.AK47, FirearmDef.AK48, FirearmDef.Izh43, FirearmDef.DesertEagle, FirearmDef.SPAS12,
			FirearmDef.M4, FirearmDef.Sniper, FirearmDef.AUG, FirearmDef.SCAR, FirearmDef.Mac10,
			FirearmDef.P90, FirearmDef.Minigun, FirearmDef.Revolver, FirearmDef.Famas, FirearmDef.AA12,
			FirearmDef.M249, FirearmDef.G3, FirearmDef.Mendoza, FirearmDef.Groza, FirearmDef.KA,
			FirearmDef.Master308, FirearmDef.BK43, FirearmDef.Uzi, FirearmDef.MP5SSD, FirearmDef.FX05
		};

		private static bool FirearmTryGetDef(int contents, out FirearmDef def)
		{
			foreach (FirearmDef d in FirearmAllDefs)
			{
				if (d.WeaponIndex == contents)
				{
					def = d;
					return true;
				}
			}
			def = default(FirearmDef);
			return false;
		}

		private static bool FirearmIsFirearm(int contents)
		{
			FirearmDef tmp;
			return FirearmTryGetDef(contents, out tmp);
		}

		// Sniper / Izh / Revolver disparan en Completed, como el mosquete. El resto en InProgress.
		private static bool FirearmIsCompletedFiringWeapon(FirearmDef def)
		{
			return def.WeaponBlockName == "SniperBlock" || def.WeaponBlockName == "Izh43Block" || def.WeaponBlockName == "RevolverBlock";
		}

		// Tiempo de apuntado por arma, igual que el shooter.
		private static float FirearmGetAimTimeForDef(FirearmDef def)
		{
			if (def.WeaponBlockName == "SniperBlock") return 1.0f;
			if (def.WeaponBlockName == "Izh43Block") return 0.4f;
			if (def.WeaponBlockName == "RevolverBlock") return 0.5f;
			if (def.Type == FirearmType.PumpAction) return 0.4f;
			if (def.Type == FirearmType.Automatic) return 0.3f;
			return 0.5f;
		}

		// COPIA de ComponentFirearmsShooters.ShouldReload, sin dialogos ni curacion.
		private bool FirearmShouldReload(FirearmDef def)
		{
			if (m_componentMiner == null || m_componentMiner.Inventory == null) return false;
			int slotValue = m_componentMiner.Inventory.GetSlotValue(m_componentMiner.Inventory.ActiveSlotIndex);
			int bulletNum = FirearmDef.GetBulletNum(Terrain.ExtractData(slotValue));
			if (bulletNum <= 0) return true;
			if (def.Type == FirearmType.BoltAction) return m_firearmShotsSinceReload >= 1;
			if (m_firearmShotsSinceReload >= def.MaxBullets) return true;
			return false;
		}

		private void FirearmCancelAim()
		{
			try
			{
				if (m_componentMiner != null && m_creatureModel != null)
				{
					Vector3 eye = m_creatureModel.EyePosition;
					Ray3 ray = new Ray3(eye, Vector3.UnitZ);
					m_componentMiner.Aim(ray, AimState.Cancelled);
				}
			}
			catch (Exception ex)
			{
				Log.Warning("Error cancelando aim arma de fuego: " + ex.Message);
			}
		}

		// Animacion de armas de fuego, TAL CUAL estaba en la rama de fuego del Zombie.
		// Los de s_normalCreatureNames ALZAN LAS MANOS (1.2f sniper / 1.4f resto).
		// Los que NO estan en la lista NO levantan el brazo, solo ROTAN el arma (0f, offset -0.1/-0.15/0.25, rot -1.7).
		private void FirearmApplyAimAnimation(int contents, FirearmDef def)
		{
			if (m_creatureModel == null) return;
			bool isNormal = IsNormalHumanoid();
			if (!isNormal)
			{
				m_creatureModel.AimHandAngleOrder = 0f;
				m_creatureModel.InHandItemOffsetOrder = new Vector3(-0.1f, -0.15f, 0.25f);
				m_creatureModel.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);
			}
			else
			{
				if (def.WeaponBlockName == "SniperBlock")
				{
					m_creatureModel.AimHandAngleOrder = 1.2f;
					m_creatureModel.InHandItemOffsetOrder = new Vector3(-0.1f, -0.06f, 0.08f);
					m_creatureModel.InHandItemRotationOrder = new Vector3(-1.5f, 0f, 0f);
				}
				else
				{
					m_creatureModel.AimHandAngleOrder = 1.4f;
					m_creatureModel.InHandItemOffsetOrder = new Vector3(-0.08f, -0.08f, 0.07f);
					m_creatureModel.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);
				}
			}
			if (m_chaseBehavior != null && m_chaseBehavior.Target != null)
				m_creatureModel.LookAtOrder = m_chaseBehavior.Target.ComponentCreatureModel.EyePosition;
		}
		// ========== FIN ARMAS DE FUEGO ==========

		public float ImportanceLevel => m_importanceLevel;
		public UpdateOrder UpdateOrder => UpdateOrder.Default;

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			m_importanceLevel = 0f;
			m_canUseInventory = valuesDictionary.GetValue<bool>("CanUseInventory", false);
			m_canEquipClothing = valuesDictionary.GetValue<bool>("CanEquipClothing", false);
			m_componentNoiseAttraction = base.Entity.FindComponent<ComponentNoiseAttraction>(false);
			m_subsystemTime = base.Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemTerrain = base.Project.FindSubsystem<SubsystemTerrain>(true);
			m_subsystemBodies = base.Project.FindSubsystem<SubsystemBodies>(true);
			m_componentRider = base.Entity.FindComponent<ComponentRider>();
			CanBeMounted = valuesDictionary.GetValue<bool>("CanBeMounted", false);
			m_subsystemGreenNightSky = base.Project.FindSubsystem<SubsystemGreenNightSky>(true);
			m_componentMiner = base.Entity.FindComponent<ComponentMiner>(true);
			m_componentCreature = base.Entity.FindComponent<ComponentCreature>(true);
			m_componentBody = base.Entity.FindComponent<ComponentBody>(true);
			m_inventory = m_componentMiner.Inventory;
			m_creatureModel = m_componentCreature.ComponentCreatureModel;
			m_subsystemProjectiles = base.Project.FindSubsystem<SubsystemProjectiles>(true);
			m_subsystemParticles = base.Project.FindSubsystem<SubsystemParticles>(true);
			m_componentClothing = base.Entity.FindComponent<ComponentCreatureClothing>(false);
			m_chaseBehavior = base.Entity.FindComponent<ComponentZombieChaseBehavior>();
			m_pathfinding = base.Entity.FindComponent<ComponentPathfinding>();
			m_zombieRunAwayBehavior = base.Entity.FindComponent<ComponentZombieRunAwayBehavior>();
			if (m_zombieRunAwayBehavior != null)
			{
				// El componente ya tiene ImportanceLevel = 0f, pero lo forzamos a nunca activarse
				// No hacemos nada aquí, solo aseguramos que no cancele el apuntado
			}
			if (m_chaseBehavior == null)
			{
				Log.Warning("ComponentZombieAI: No se encontró ComponentZombieChaseBehavior. IA desactivada.");
			}
			m_subsystemProjectiles.ProjectileAdded += OnProjectileAdded;

			InitializeThrowableIndices();

			var greenNight = Project.FindSubsystem<SubsystemGreenNightSky>(true);
			if (greenNight != null)
			{
				m_currentDifficulty = greenNight.DifficultyMode;
				ApplyDifficultyToAI();
			}
		}

		private void ApplyDifficultyToAI()
		{
			if (m_subsystemGreenNightSky == null) return;
			DifficultyMode mode = m_subsystemGreenNightSky.DifficultyMode;
			if (mode == m_currentDifficulty) return;
			m_currentDifficulty = mode;

			m_flankingEnabled = DifficultyModifiers.ShouldUseFlanking(mode);

			float rangeMult = DifficultyModifiers.GetAggressionRangeMultiplier(mode);
			AttackRange = new Vector2(AttackRange.X, AttackRange.Y * rangeMult);
			ThrowableRange = new Vector2(ThrowableRange.X, ThrowableRange.Y * rangeMult);

			// Montura solo en Hard/Extreme
			if (!CanBeMounted) return;
			bool mountingEnabled = (mode == DifficultyMode.Hard || mode == DifficultyMode.Extreme);
			if (!mountingEnabled && m_componentRider?.Mount != null)
			{
				// Forzar desmontaje si está montado
				m_componentRider.StartDismounting();
			}
		}

		private void InitializeThrowableIndices()
		{
			m_throwableIndices.Clear();
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<StoneChunkBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<SulphurChunkBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<CoalChunkBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<DiamondChunkBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<GermaniumChunkBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<GermaniumOreChunkBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<IronOreChunkBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<MalachiteChunkBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<SaltpeterChunkBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<GunpowderBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<BombBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<IncendiaryBombBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<PoisonBombBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<BrickBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<SnowballBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<EggBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<CopperSpearBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<DiamondSpearBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<IronSpearBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<WoodenSpearBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<WoodenLongspearBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<StoneSpearBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<StoneLongspearBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<IronLongspearBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<LavaLongspearBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<LavaSpearBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<DiamondLongspearBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<FreezingSnowballBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<FreezeBombBlock>(false, false));
			m_throwableIndices.Add(BlocksManager.GetBlockIndex<FireworksBlock>(false, false));
		}

		public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap)
		{
			valuesDictionary.SetValue<bool>("CanUseInventory", m_canUseInventory);
		}

		private void OnProjectileAdded(Projectile projectile)
		{
			if (projectile.Owner == m_componentCreature)
			{
				Block block = BlocksManager.Blocks[Terrain.ExtractContents(projectile.Value)];
				if (block is ArrowBlock || block is RepeatArrowBlock)
				{
					projectile.ProjectileStoppedAction = ProjectileStoppedAction.Disappear;
				}
				// SOLO ROCA! NO OTRAS MUNICIONES!
				else if (block is StoneChunkBlock)
				{
					projectile.ProjectileStoppedAction = ProjectileStoppedAction.Disappear;
				}
			}
		}

		private bool IsNormalHumanoid()
		{
			if (m_componentCreature == null) return false;
			string templateName = Entity.ValuesDictionary.DatabaseObject.Name;
			bool result = !string.IsNullOrEmpty(templateName) && s_normalCreatureNames.Contains(templateName);
			return result;
		}

		public virtual void Update(float dt)
		{
			bool celebrationActive = AchievementsManager.IsCelebrationActive;

			// ========== ACTUALIZACIÓN: Lógica de Atracción de Ruido ==========
			// Obtener estado del ChaseBehavior para saber si estamos en modo ruido
			string chaseState = m_chaseBehavior?.CurrentState;

			// Nota: "AttractedToNoise" no existe en ComponentZombieChaseBehavior actual, 
			// el estado es "InvestigatingNoise"
			bool isNoiseState = (chaseState == "InvestigatingNoise")
	|| (m_componentNoiseAttraction != null && m_componentNoiseAttraction.IsInvestigatingNoise);

			// Si estamos investigando un ruido, detener todas las acciones de combate inmediatamente
			if (isNoiseState)
			{
				StopAiming();
				m_importanceLevel = 0f;
				return; // Salir del update para no procesar ataques ni movimiento de combate
			}
			// ================================================================

			// Si ya está montado, manejar combate montado (control de la montura)
			if (!celebrationActive && m_componentRider != null && m_componentRider.Mount != null)
			{
				m_mountedCombatActive = true;
				HandleMountedCombat(dt);
			}
			else
			{
				m_mountedCombatActive = false;
			}

			if (!celebrationActive && CanBeMounted && m_currentDifficulty >= DifficultyMode.Hard &&
	m_componentRider != null && m_componentRider.Mount == null &&
	m_componentCreature.ComponentHealth.Health > 0f)
			{
				m_mountSearchCooldown -= dt;
				if (m_mountSearchCooldown <= 0f)
				{
					m_mountSearchCooldown = 0.2f;
					ComponentMount nearest = FindNearestMount(4f);
					if (nearest != null)
					{
						m_componentRider.StartMounting(nearest);
						m_mountedCombatActive = true;
						if (m_chaseBehavior != null) m_chaseBehavior.Suppressed = false;
						if (m_pathfinding != null) m_pathfinding.Stop();
					}
				}
			}

			if (m_subsystemGreenNightSky != null)
			{
				ApplyDifficultyToAI();
			}

			// Si estamos flanqueando, actualizar temporizador y salir
			if (m_isFlanking)
			{
				m_flankTimer -= dt;
				if (m_flankTimer <= 0f)
				{
					StopFlanking();
				}
				return;
			}

			if (m_canEquipClothing && m_componentClothing != null)
			{
				if (m_isEquipping)
				{
					m_equipTimer += dt;
					if (m_equipTimer >= 0.55f)
					{
						EquipPendingClothing();
						m_isEquipping = false;
					}
				}
				else if (m_subsystemTime.PeriodicGameTimeEvent(1.0, 0.0))
				{
					TryStartEquippingClothing();
				}
			}

			// Si la celebración está activa, NO hacer nada de combate después de esto
			if (celebrationActive) return;

			if (!m_canUseInventory || m_componentMiner == null || m_chaseBehavior == null || m_inventory == null)
				return;

			// NUEVO: Si el zombi está muerto, detener montura completamente
			if (m_componentCreature.ComponentHealth.Health <= 0f)
			{
				StopAiming();
				if (m_componentRider?.Mount != null)
				{
					StopMountCompletely();
				}
				return;
			}

			ComponentCreature target = m_chaseBehavior.Target;
			bool hasTarget = (target != null && target.ComponentHealth.Health > 0f);

			// ========== ACTUALIZAR IMPORTANCIA DINÁMICA ==========
			if (hasTarget)
			{
				m_importanceLevel = 100f;
			}
			else
			{
				m_importanceLevel = 0f;
				StopAiming();
				// Solo detener la montura si NO estamos en estado de ruido
				if (!isNoiseState && m_mountedCombatActive && m_componentRider?.Mount != null)
				{
					StopMountCompletely();
				}
				return;
			}

			int activeValue = m_inventory.GetSlotValue(m_inventory.ActiveSlotIndex);
			int activeCount = m_inventory.GetSlotCount(m_inventory.ActiveSlotIndex);

			float distToTarget = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);

			// Si el slot activo está vacío, equipar el mejor arma según la distancia
			if (activeValue == 0 || activeCount == 0)
			{
				EquipBestWeaponForCurrentDistance(distToTarget);
				activeValue = m_inventory.GetSlotValue(m_inventory.ActiveSlotIndex);
				if (activeValue == 0) return;
			}

			int activeBlockIndex = Terrain.ExtractContents(activeValue);
			Block activeBlock = BlocksManager.Blocks[activeBlockIndex];
			bool isThrowable = IsThrowableBlock(activeBlockIndex);
			bool isRanged = activeBlock is MusketBlock ||
	activeBlock is CrossbowBlock ||
	activeBlock is RepeatCrossbowBlock ||
	activeBlock is BowBlock ||
	activeBlock is FlameThrowerBlock ||
	activeBlock is DoubleMusketBlock ||
	activeBlockIndex == CannonBlock.Index ||
	activeBlockIndex == SlingshotBlock.Index ||
	FirearmIsFirearm(activeBlockIndex);
			bool isMelee = !isRanged && !isThrowable && activeBlock.GetMeleePower(activeValue) > 0f;

			float meleeDist = GetMeleeDistanceToTarget(target.ComponentBody);

			// ========== SOLO LOS LANZABLES VERIFICAN LÍNEA DE VISIÓN ==========
			bool hasLOS = true; // Por defecto, las armas no lanzables NO verifican visibilidad
			bool isStuck = (m_pathfinding != null && m_pathfinding.IsStuck);

			// No detener apuntado si estamos flanqueando
			if (!m_isFlanking && (isThrowable && (!HasLineOfSightToTarget(target) || isStuck)) && m_isAiming)
			{
				StopAiming();
			}
			// Para armas no lanzables, solo detener apuntado si está atascado
			else if (!isThrowable && isStuck && m_isAiming)
			{
				StopAiming();
			}

			// ========== MANEJO DE LANZABLES (rango específico) - CON VISIBILIDAD ==========
			bool throwableHasLOS = HasLineOfSightToTarget(target);
			if (isThrowable && distToTarget >= ThrowableRange.X && distToTarget <= ThrowableRange.Y && throwableHasLOS && !isStuck)
			{
				StopMovement();
				PerformThrowableAttack(dt, target.ComponentBody.Position);
				return;
			}
			else if (isThrowable && (!throwableHasLOS || isStuck))
			{
				if (m_flankingEnabled && !m_isFlanking)
				{
					StartFlanking(target.ComponentBody.Position);
				}
				else if (!m_flankingEnabled)
				{
					// Sin flanqueo: simplemente esperar o moverse aleatoriamente
					if (m_pathfinding != null && m_pathfinding.Destination == null)
					{
						Vector3 randomDir = new Vector3(m_random.Float(-1f, 1f), 0f, m_random.Float(-1f, 1f));
						if (randomDir.LengthSquared() > 0.01f)
						{
							randomDir = Vector3.Normalize(randomDir);
							Vector3 destination = m_componentBody.Position + randomDir * 5f;
							m_pathfinding.SetDestination(destination, 1f, 1f, 50, false, true, false, null);
						}
					}
				}
				return;
			}
			else if (!isThrowable && distToTarget >= ThrowableRange.X && distToTarget <= ThrowableRange.Y && HasThrowableInInventory() && throwableHasLOS && !isStuck)
			{
				EquipBestThrowableWeapon();
				StopAiming();
				return;
			}

			// ========== CAMBIO DE ARMA SEGÚN DISTANCIA ==========
			// Dentro del rango mínimo: intentar equipar arma cuerpo a cuerpo si no la tenemos
			if (meleeDist <= AttackRange.X)
			{
				if (!isMelee && TryEquipBestMeleeWeapon())
				{
					return; // Cambió de arma, esperar próximo frame
				}
			}
			// Dentro del rango máximo (pero fuera del mínimo) y el arma actual es melee: cambiar a distancia
			else if (distToTarget <= AttackRange.Y)
			{
				if (isMelee)
				{
					// Solo equipar arma a distancia si la dificultad es Hard o Extreme
					if (m_currentDifficulty >= DifficultyMode.Hard)
					{
						EquipBestRangedWeapon();
						return;
					}
					// En dificultades bajas, mantener melee aunque esté fuera del rango óptimo
				}
			}

			// ========== COMBATE A DISTANCIA - SIN VERIFICACIÓN DE VISIBILIDAD (excepto lanzables ya manejados) ==========
			// Si el arma actual es a distancia (no lanzable), no verificamos línea de visión
			// Solo verificamos que no estemos atascados y que estemos dentro del rango
			if (isRanged && !isThrowable && !isStuck && distToTarget <= AttackRange.Y)
			{
				// Solo permitir usar armas a distancia en dificultades Hard o Extreme
				if (m_currentDifficulty >= DifficultyMode.Hard)
				{
					UpdateRangedCombat(dt, target.ComponentBody.Position);
					return;
				}
				else
				{
					// En dificultades bajas, no usar armas a distancia: intentar equipar melee
					if (!isMelee && TryEquipBestMeleeWeapon())
					{
						return; // Cambió a melee, esperar próximo frame
					}
					// Si no hay melee, simplemente no atacar (retornar sin hacer nada)
					return;
				}
			}
			// Si es arma de fuego o similar, también entra aquí (isRanged=true, isThrowable=false)

			// ========== MANEJO DE LANZABLES FUERA DE SU RANGO ÓPTIMO ==========
			if (isThrowable && distToTarget <= AttackRange.Y)
			{
				if (distToTarget > ThrowableRange.Y && throwableHasLOS && !isStuck)
				{
					EquipBestRangedWeapon();
				}
				else if (distToTarget < ThrowableRange.X && throwableHasLOS && !isStuck)
				{
					TryEquipBestMeleeWeapon();
				}
				return;
			}

			// Si estamos fuera del rango máximo, detener apuntado
			if (distToTarget > AttackRange.Y)
			{
				StopAiming();
			}
		}

		// Método auxiliar para equipar el mejor arma según la distancia actual
		private void EquipBestWeaponForCurrentDistance(float distToTarget)
		{
			if (m_chaseBehavior == null || m_chaseBehavior.Target == null) return;

			float meleeDist = GetMeleeDistanceToTarget(m_chaseBehavior.Target.ComponentBody);
			if (meleeDist <= AttackRange.X)
			{
				if (TryEquipBestMeleeWeapon())
					return;
			}

			if (distToTarget >= ThrowableRange.X && distToTarget <= ThrowableRange.Y && HasThrowableInInventory())
			{
				EquipBestThrowableWeapon();
				return;
			}

			EquipBestRangedWeapon();
		}

		private float GetMeleeDistanceToTarget(ComponentBody targetBody)
		{
			BoundingBox myBox = m_componentBody.BoundingBox;
			BoundingBox targetBox = targetBody.BoundingBox;
			float dx = Math.Max(0f, Math.Max(myBox.Min.X - targetBox.Max.X, targetBox.Min.X - myBox.Max.X));
			float dy = Math.Max(0f, Math.Max(myBox.Min.Y - targetBox.Max.Y, targetBox.Min.Y - myBox.Max.Y));
			float dz = Math.Max(0f, Math.Max(myBox.Min.Z - targetBox.Max.Z, targetBox.Min.Z - myBox.Max.Z));
			return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
		}

		private bool HasLineOfSightToTarget(ComponentCreature target)
		{
			if (target == null || target.ComponentBody == null) return false;

			Vector3 eyePos = m_creatureModel.EyePosition;
			Vector3 targetPos = target.ComponentBody.Position + new Vector3(0f, 0.5f, 0f);
			Vector3 directionToTarget = targetPos - eyePos;
			float distance = directionToTarget.Length();
			if (distance < 0.1f) return true;
			directionToTarget /= distance;

			Vector3 forwardDirection = m_componentBody.Rotation.GetForwardVector();
			if (Vector3.Dot(forwardDirection, directionToTarget) <= 0f)
				return false;

			TerrainRaycastResult? terrainHit = m_subsystemTerrain.Raycast(eyePos, targetPos, false, false, (int value, float d) =>
			{
				return d > 0.1f && BlocksManager.Blocks[Terrain.ExtractContents(value)].IsCollidable_(value);
			});
			if (terrainHit != null && terrainHit.Value.Distance < distance)
				return false;

			BodyRaycastResult? bodyHit = m_subsystemBodies.Raycast(eyePos, targetPos, 0f, (ComponentBody body, float d) =>
			{
				return body != m_componentBody && body != target.ComponentBody && d > 0.1f;
			});
			if (bodyHit != null && bodyHit.Value.Distance < distance)
				return false;

			return true;
		}

		private void UpdateRangedCombat(float dt, Vector3 targetPos)
		{
			// ========== IMPORTANTE: Para armas NO lanzables, NO verificamos línea de visión ==========
			// Solo verificamos que no estemos atascados
			int activeValue = m_inventory.GetSlotValue(m_inventory.ActiveSlotIndex);
			int activeContents = Terrain.ExtractContents(activeValue);
			bool isThrowable = IsThrowableBlock(activeContents);

			// Si es lanzable, verificamos visibilidad (pero esto ya debería manejarse en el bloque de lanzables)
			if (isThrowable)
			{
				if (!HasLineOfSightToTarget(m_chaseBehavior.Target) || (m_pathfinding != null && m_pathfinding.IsStuck))
				{
					StopAiming();
					return;
				}
			}
			else if (m_pathfinding != null && m_pathfinding.IsStuck)
			{
				StopAiming();
				return;
			}

			Block activeBlock = BlocksManager.Blocks[activeContents];

			// Detectar si es un arma de fuego moderna
			bool isFirearm = FirearmTryGetDef(activeContents, out FirearmDef firearmDef);
			if (isFirearm)
			{
				m_firearmCurrentDef = firearmDef;
				m_firearmHasDef = true;
				if (m_isFirearmReloading)
				{
					m_firearmReloadTimer -= dt;
					if (m_firearmReloadTimer <= 0f)
					{
						m_isFirearmReloading = false;
						m_firearmShotsSinceReload = 0;
						// Rellenar balas en el data, como el shooter. Sin esto el subsystem ve 0 balas y no dispara.
						if (m_firearmHasDef && m_inventory != null)
						{
							int slot = m_inventory.ActiveSlotIndex;
							int slotValue = m_inventory.GetSlotValue(slot);
							if (slotValue != 0 && Terrain.ExtractContents(slotValue) == m_firearmCurrentDef.WeaponIndex)
							{
								int data = Terrain.ExtractData(slotValue);
								int newData = FirearmDef.SetBulletNum(data, m_firearmCurrentDef.MaxBullets);
								int newValue = Terrain.MakeBlockValue(m_firearmCurrentDef.WeaponIndex, 0, newData);
								if (newValue != slotValue)
								{
									m_inventory.RemoveSlotItems(slot, 1);
									m_inventory.AddSlotItems(slot, newValue, 1);
								}
							}
						}
						SubsystemParticles particles = Project.FindSubsystem<SubsystemParticles>(true);
						if (particles != null && m_subsystemTerrain != null)
						{
							try
							{
								Vector3 basePosition = m_creatureModel.EyePosition;
								KillParticleSystem readyParticles = new KillParticleSystem(m_subsystemTerrain, basePosition, 0.5f);
								particles.AddParticleSystem(readyParticles, false);
								for (int i = 0; i < 3; i++)
								{
									Vector3 offset = new Vector3(m_random.Float(-0.2f, 0.2f), m_random.Float(0.1f, 0.4f), m_random.Float(-0.2f, 0.2f));
									KillParticleSystem additionalParticles = new KillParticleSystem(m_subsystemTerrain, basePosition + offset, 0.5f);
									particles.AddParticleSystem(additionalParticles, false);
								}
							}
							catch (Exception) { }
						}
						SubsystemAudio audio = Project.FindSubsystem<SubsystemAudio>(true);
						if (audio != null)
							audio.PlaySound("Audio/Armas/reload", 1f, 0f, m_creatureModel.EyePosition, 10f, true);
						ResetModelPose();
						m_isAiming = false;
						m_aimTimer = 0f;
						m_hasCompletedInitialAim = false;
						m_cooldownTimer = 0f;
					}
					else
					{
						if (m_creatureModel != null)
						{
							m_creatureModel.AimHandAngleOrder = 0f;
							m_creatureModel.InHandItemOffsetOrder = Vector3.Zero;
							m_creatureModel.InHandItemRotationOrder = Vector3.Zero;
							m_creatureModel.LookAtOrder = null;
						}
						if (m_isAiming) StopAiming();
					}
					return;
				}

				if (m_cooldownTimer > 0f)
				{
					m_cooldownTimer -= dt;
					if (m_cooldownTimer < 0f) m_cooldownTimer = 0f;
				}

				if (!m_isAiming && m_cooldownTimer <= 0f)
				{
					m_isAiming = true;
					m_aimTimer = 0f;
					m_hasCompletedInitialAim = false;
				}

				if (m_isAiming)
				{
					Vector3 eyePos = m_creatureModel.EyePosition;
					Vector3 aimDir = Vector3.Normalize(targetPos + new Vector3(0f, 1f, 0f) - eyePos);
					Ray3 aimRay = new Ray3(eyePos, aimDir);
					// Animacion SE CONSERVA: los de la lista ALZAN LAS MANOS, los que no estan ROTAN el arma.
					// Se aplica antes Y despues de miner.Aim, igual que las armas clasicas en este mismo archivo.
					FirearmApplyAimAnimation(activeContents, firearmDef);
					if (FirearmIsCompletedFiringWeapon(firearmDef))
					{
						// Sniper / Izh / Revolver: sostener InProgress + Completed, como el mosquete. El subsystem dispara.
						m_componentMiner.Aim(aimRay, AimState.InProgress);
						FirearmApplyAimAnimation(activeContents, firearmDef);
						float aimDuration = FirearmGetAimTimeForDef(firearmDef);
						if (m_aimTimer < aimDuration)
						{
							m_aimTimer += dt;
						}
						else if (m_hasCompletedInitialAim && (m_subsystemTime.GameTime - m_lastFirearmShotTime) < firearmDef.FireInterval)
						{
							// Esperando FireInterval, seguir apuntando.
						}
						else
						{
							m_componentMiner.Aim(aimRay, AimState.Completed);
							FirearmApplyAimAnimation(activeContents, firearmDef);
							m_lastFirearmShotTime = m_subsystemTime.GameTime;
							m_firearmShotsSinceReload++;
							m_hasCompletedInitialAim = true;
							m_aimTimer = aimDuration;
							if (FirearmShouldReload(firearmDef))
								StartFirearmReload();
						}
					}
					else
					{
						// Automaticas y resto: sostener InProgress, el subsystem dispara con FireInterval. Sin disparo manual.
						float aimDuration = FirearmGetAimTimeForDef(firearmDef);
						if (m_aimTimer < aimDuration)
						{
							m_aimTimer += dt;
						}
						else
						{
							m_componentMiner.Aim(aimRay, AimState.InProgress);
							FirearmApplyAimAnimation(activeContents, firearmDef);
							m_hasCompletedInitialAim = true;
							m_aimTimer = aimDuration;
							if (FirearmShouldReload(firearmDef))
								StartFirearmReload();
						}
					}
				}
				return;
			}

			// Armas clásicas (mosquete, ballesta, etc.) - EXCLUYENDO ItemsLauncher
			bool isMusket = activeBlock is MusketBlock;
			bool isCrossbow = activeBlock is CrossbowBlock;
			bool isRepeatCrossbow = activeBlock is RepeatCrossbowBlock;
			bool isBow = activeBlock is BowBlock;
			bool isFlameThrower = activeBlock is FlameThrowerBlock;
			bool isDoubleMusket = activeBlock is DoubleMusketBlock;
			bool isCannon = activeContents == CannonBlock.Index;
			bool isSlingshot = activeContents == SlingshotBlock.Index;

			if (!isMusket && !isCrossbow && !isRepeatCrossbow && !isBow && !isFlameThrower && !isDoubleMusket && !isCannon && !isSlingshot)
				return;

			float aimTimeValue = 0f, cooldown = 0f;
			if (isMusket) { aimTimeValue = MusketAimTime; cooldown = MusketCooldown; }
			else if (isCrossbow) { aimTimeValue = CrossbowAimTime; cooldown = CrossbowCooldown; }
			else if (isRepeatCrossbow) { aimTimeValue = RepeatCrossbowAimTime; cooldown = RepeatCrossbowCooldown; }
			else if (isBow) { aimTimeValue = BowAimTime; cooldown = BowCooldown; }
			else if (isSlingshot) { aimTimeValue = SlingshotAimTime; cooldown = SlingshotCooldown; }
			else if (isFlameThrower) { aimTimeValue = FlameThrowerAimTime; cooldown = FlameThrowerCooldown; }
			else if (isDoubleMusket) { aimTimeValue = DoubleMusketAimTime; cooldown = DoubleMusketCooldown; }
			else if (isCannon) { aimTimeValue = CannonAimTime; cooldown = CannonCooldown; }

			if (m_cooldownTimer > 0f)
				m_cooldownTimer -= dt;

			if (!m_isAiming && m_cooldownTimer <= 0f)
				StartAiming();

			if (m_isAiming)
			{
				m_aimTimer += dt;
				Vector3 eyePos = m_creatureModel.EyePosition;
				Vector3 dir = Vector3.Normalize(targetPos + new Vector3(0f, 1f, 0f) - eyePos);
				Ray3 aimRay = new Ray3(eyePos, dir);

				bool isNormal = IsNormalHumanoid();

				if (m_aimTimer < aimTimeValue)
				{
					m_componentMiner.Aim(aimRay, AimState.InProgress);
					if (!isNormal && m_creatureModel != null)
					{
						m_creatureModel.AimHandAngleOrder = 0f;
						if (isMusket || isDoubleMusket || isFlameThrower || isCannon)
						{
							m_creatureModel.InHandItemOffsetOrder = new Vector3(-0.08f, -0.08f, 0.07f);
							m_creatureModel.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);
						}
						else if (isCrossbow || isRepeatCrossbow)
						{
							m_creatureModel.InHandItemOffsetOrder = new Vector3(-0.08f, -0.1f, 0.07f);
							m_creatureModel.InHandItemRotationOrder = new Vector3(-1.55f, 0f, 0f);
						}
						else if (isBow || isSlingshot)
						{
							m_creatureModel.InHandItemOffsetOrder = Vector3.Zero;
							m_creatureModel.InHandItemRotationOrder = new Vector3(0f, -0.2f, 0f);
						}
					}
				}
				else
				{
					m_componentMiner.Aim(aimRay, AimState.Completed);
					m_isAiming = false;
					m_cooldownTimer = cooldown;
					m_aimTimer = 0f;
					if (isSlingshot)
					{
						ReloadSlingshotInstantly();
					}
				}
			}
		}

		// Disparo manual ELIMINADO: el subsystem dispara con miner.Aim InProgress / Completed, como el mosquete.
		// Quedaban particulas / ruido / retroceso manuales que duplicaban lo del subsystem.

		private void StartFirearmReload()
		{
			// Cancelar miner.Aim como el shooter, para que el subsystem resetee la pose.
			// La pose (alzar manos o rotar) se re-aplica sola al volver a apuntar con FirearmApplyAimAnimation.
			FirearmCancelAim();
			m_isFirearmReloading = true;
			// Tiempo de recarga del def (todos 1f), si no hay def, 1.0f.
			FirearmDef reloadDef;
			if (!m_firearmHasDef && m_inventory != null)
			{
				int c = Terrain.ExtractContents(m_inventory.GetSlotValue(m_inventory.ActiveSlotIndex));
				if (FirearmTryGetDef(c, out reloadDef))
				{
					m_firearmCurrentDef = reloadDef;
					m_firearmHasDef = true;
				}
			}
			m_firearmReloadTimer = m_firearmHasDef ? m_firearmCurrentDef.ReloadTimeMultiplier : 1.0f;
			m_isAiming = false;
			m_hasCompletedInitialAim = false;

			SubsystemParticles particles = Project.FindSubsystem<SubsystemParticles>(true);
			if (particles != null && m_subsystemTerrain != null)
			{
				try
				{
					Vector3 basePosition = m_componentBody.Position + new Vector3(0f, 1f, 0f);
					KillParticleSystem reloadParticles = new KillParticleSystem(m_subsystemTerrain, basePosition, 0.5f);
					particles.AddParticleSystem(reloadParticles, false);
					for (int i = 0; i < 3; i++)
					{
						Vector3 offset = new Vector3(m_random.Float(-0.2f, 0.2f), m_random.Float(0.1f, 0.4f), m_random.Float(-0.2f, 0.2f));
						KillParticleSystem additionalParticles = new KillParticleSystem(m_subsystemTerrain, basePosition + offset, 0.5f);
						particles.AddParticleSystem(additionalParticles, false);
					}
				}
				catch (Exception) { }
			}

			SubsystemAudio audio = Project.FindSubsystem<SubsystemAudio>(true);
			if (audio != null)
				audio.PlaySound("Audio/Armas/reload", 0.8f, 0f, m_creatureModel.EyePosition, 10f, true);

			ResetModelPose();
		}

		private void PerformThrowableAttack(float dt, Vector3 targetPos)
		{
			// Los lanzables ya verificaron visibilidad antes de entrar aquí
			if (m_pathfinding != null && m_pathfinding.IsStuck)
			{
				StopAiming();
				return;
			}

			if (m_cooldownTimer > 0f)
			{
				m_cooldownTimer -= dt;
				return;
			}

			if (m_isAiming)
			{
				m_aimTimer += dt;
				Vector3 eyePos = m_creatureModel.EyePosition;
				Vector3 dir = Vector3.Normalize(targetPos + new Vector3(0f, 1f, 0f) - eyePos);
				Ray3 aimRay = new Ray3(eyePos, dir);

				if (m_aimTimer >= ThrowableAimTime)
				{
					m_componentMiner.Aim(aimRay, AimState.Completed);
					m_isAiming = false;
					m_cooldownTimer = ThrowableCooldown;
					m_aimTimer = 0f;
					ResetModelPose();
				}
				else
				{
					m_componentMiner.Aim(aimRay, AimState.InProgress);
					if (m_creatureModel != null)
					{
						m_creatureModel.AimHandAngleOrder = 3.2f;
						ComponentFirstPersonModel firstPerson = m_componentMiner.Entity.FindComponent<ComponentFirstPersonModel>();
						if (firstPerson != null)
						{
							firstPerson.ItemOffsetOrder = new Vector3(0f, 0.35f, 0.17f);
							firstPerson.ItemRotationOrder = new Vector3(-1.5f, 0f, 0f);
						}
						m_creatureModel.InHandItemOffsetOrder = new Vector3(0f, -0.25f, 0f);
						m_creatureModel.InHandItemRotationOrder = new Vector3(3.14159f, 0f, 0f);
					}
				}
			}
			else
			{
				StopAiming();
				m_isAiming = true;
				m_aimTimer = 0f;
			}
		}

		private void StopAiming()
		{
			if (m_isAiming)
			{
				// Armas de fuego AHORA usan miner.Aim (InProgress / Completed), asi que siempre hay que cancelarlo.
				// Antes se saltaba el Cancel para fuego porque disparaban a mano. Sin este Cancel, el subsystem queda apuntando.
				FirearmCancelAim();
				m_isAiming = false;
				m_aimTimer = 0f;
				ResetModelPose();
			}
		}

		private void StartAiming()
		{
			int activeValue = m_inventory.GetSlotValue(m_inventory.ActiveSlotIndex);
			Block activeBlock = BlocksManager.Blocks[Terrain.ExtractContents(activeValue)];

			// Cargar armas clásicas si es necesario
			if (activeBlock is MusketBlock)
			{
				int data = Terrain.ExtractData(activeValue);
				if (MusketBlock.GetLoadState(data) != MusketBlock.LoadState.Loaded)
					ReloadMusketInstantly();
			}
			else if (activeBlock is CrossbowBlock)
			{
				int data = Terrain.ExtractData(activeValue);
				int draw = CrossbowBlock.GetDraw(data);
				ArrowBlock.ArrowType? arrow = CrossbowBlock.GetArrowType(data);
				if (draw != 15 || arrow == null)
					ReloadCrossbowInstantly(Vector3.Distance(m_componentBody.Position, m_chaseBehavior.Target.ComponentBody.Position));
			}
			else if (activeBlock is RepeatCrossbowBlock)
			{
				int data = Terrain.ExtractData(activeValue);
				int draw = RepeatCrossbowBlock.GetDraw(data);
				RepeatArrowBlock.ArrowType? arrow = RepeatCrossbowBlock.GetArrowType(data);
				int loadCount = RepeatCrossbowBlock.GetLoadCount(activeValue);
				if (draw != 15 || arrow == null || loadCount == 0)
					ReloadRepeatCrossbowInstantly(Vector3.Distance(m_componentBody.Position, m_chaseBehavior.Target.ComponentBody.Position));
			}
			else if (activeBlock is BowBlock)
			{
				int data = Terrain.ExtractData(activeValue);
				int draw = BowBlock.GetDraw(data);
				ArrowBlock.ArrowType? arrow = BowBlock.GetArrowType(data);
				if (draw != 15 || arrow == null)
					ReloadBowInstantly();
			}
			else if (activeBlock is SlingshotBlock)
			{
				int data = Terrain.ExtractData(activeValue);
				int draw = SlingshotBlock.GetDraw(data);
				SlingshotBlock.AmmoType ammo = SlingshotBlock.GetAmmoType(data);
				if (draw != 15 || ammo == SlingshotBlock.AmmoType.Empty)
					ReloadSlingshotInstantly();
			}
			else if (activeBlock is FlameThrowerBlock)
			{
				int loadCount = FlameThrowerBlock.GetLoadCount(activeValue);
				if (loadCount == 0)
					ReloadFlameThrowerInstantly();
			}
			else if (activeBlock is DoubleMusketBlock)
			{
				int data = Terrain.ExtractData(activeValue);
				int shotsRemaining = DoubleMusketBlock.GetShotsRemaining(data);
				if (shotsRemaining == 0)
					ReloadDoubleMusketInstantly();
			}
			else if (activeBlock is CannonBlock)
			{
				int data = Terrain.ExtractData(activeValue);
				CannonBlock.LoadState loadState = CannonBlock.GetLoadState(data);
				bool hammerState = CannonBlock.GetHammerState(data);
				if (loadState != CannonBlock.LoadState.Loaded || !hammerState)
					ReloadCannonInstantly();
			}

			m_isAiming = true;
			m_aimTimer = 0f;
		}

		private void ResetModelPose()
		{
			if (m_creatureModel != null)
			{
				m_creatureModel.AimHandAngleOrder = 0f;
				m_creatureModel.InHandItemOffsetOrder = Vector3.Zero;
				m_creatureModel.InHandItemRotationOrder = Vector3.Zero;
			}
		}

		private void StopMovement()
		{
			ComponentPathfinding pathfinding = base.Entity.FindComponent<ComponentPathfinding>();
			if (pathfinding != null)
			{
				pathfinding.Stop();
			}
		}

		private void EquipBestRangedWeapon()
		{
			// No equipar armas a distancia en dificultades bajas
			if (m_currentDifficulty < DifficultyMode.Hard)
				return;

			// Priorizar armas de fuego modernas
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int slotValue = m_inventory.GetSlotValue(i);
				if (m_inventory.GetSlotCount(i) > 0 && FirearmIsFirearm(Terrain.ExtractContents(slotValue)))
				{
					m_inventory.ActiveSlotIndex = i;
					return;
				}
			}
			// Luego mosquetes
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int slotValue = m_inventory.GetSlotValue(i);
				if (m_inventory.GetSlotCount(i) > 0 && BlocksManager.Blocks[Terrain.ExtractContents(slotValue)] is MusketBlock)
				{
					m_inventory.ActiveSlotIndex = i;
					return;
				}
			}
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int slotValue = m_inventory.GetSlotValue(i);
				if (m_inventory.GetSlotCount(i) > 0 && BlocksManager.Blocks[Terrain.ExtractContents(slotValue)] is DoubleMusketBlock)
				{
					m_inventory.ActiveSlotIndex = i;
					return;
				}
			}
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int slotValue = m_inventory.GetSlotValue(i);
				if (m_inventory.GetSlotCount(i) > 0 && Terrain.ExtractContents(slotValue) == CannonBlock.Index)
				{
					m_inventory.ActiveSlotIndex = i;
					return;
				}
			}
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int slotValue = m_inventory.GetSlotValue(i);
				if (m_inventory.GetSlotCount(i) > 0 && BlocksManager.Blocks[Terrain.ExtractContents(slotValue)] is FlameThrowerBlock)
				{
					m_inventory.ActiveSlotIndex = i;
					return;
				}
			}
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int slotValue = m_inventory.GetSlotValue(i);
				if (m_inventory.GetSlotCount(i) > 0 && BlocksManager.Blocks[Terrain.ExtractContents(slotValue)] is CrossbowBlock)
				{
					m_inventory.ActiveSlotIndex = i;
					return;
				}
			}
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int slotValue = m_inventory.GetSlotValue(i);
				if (m_inventory.GetSlotCount(i) > 0 && BlocksManager.Blocks[Terrain.ExtractContents(slotValue)] is RepeatCrossbowBlock)
				{
					m_inventory.ActiveSlotIndex = i;
					return;
				}
			}
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int slotValue = m_inventory.GetSlotValue(i);
				if (m_inventory.GetSlotCount(i) > 0 && BlocksManager.Blocks[Terrain.ExtractContents(slotValue)] is BowBlock)
				{
					m_inventory.ActiveSlotIndex = i;
					return;
				}
			}
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int slotValue = m_inventory.GetSlotValue(i);
				if (m_inventory.GetSlotCount(i) > 0 && BlocksManager.Blocks[Terrain.ExtractContents(slotValue)] is BowBlock)
				{
					m_inventory.ActiveSlotIndex = i;
					return;
				}
			}
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int slotValue = m_inventory.GetSlotValue(i);
				if (m_inventory.GetSlotCount(i) > 0 && Terrain.ExtractContents(slotValue) == SlingshotBlock.Index)
				{
					m_inventory.ActiveSlotIndex = i;
					return;
				}
			}
		}

		private bool TryEquipBestMeleeWeapon()
		{
			int bestSlot = -1;
			float bestPower = 0f;
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int slotValue = m_inventory.GetSlotValue(i);
				if (m_inventory.GetSlotCount(i) == 0) continue;
				int blockIndex = Terrain.ExtractContents(slotValue);
				Block block = BlocksManager.Blocks[blockIndex];
				if (block is MusketBlock || block is CrossbowBlock || block is RepeatCrossbowBlock || block is BowBlock ||
	block is FlameThrowerBlock || block is DoubleMusketBlock || block is CannonBlock ||
	blockIndex == SlingshotBlock.Index || IsThrowableBlock(blockIndex) || FirearmIsFirearm(blockIndex))
					continue;
				float power = block.GetMeleePower(slotValue);
				if (power > bestPower)
				{
					bestPower = power;
					bestSlot = i;
				}
			}
			if (bestSlot >= 0)
			{
				m_inventory.ActiveSlotIndex = bestSlot;
				return true;
			}
			return false;
		}

		private void PerformMeleeAttack(ComponentCreature target)
		{
			ComponentBody targetBody = target.ComponentBody;
			if (targetBody == null || GetMeleeDistanceToTarget(targetBody) > AttackRange.X)
				return;

			Vector3 myPos = m_componentBody.Position;
			BoundingBox targetBox = targetBody.BoundingBox;
			Vector3 hitPoint = new Vector3(
				Math.Clamp(myPos.X, targetBox.Min.X, targetBox.Max.X),
				Math.Clamp(myPos.Y, targetBox.Min.Y, targetBox.Max.Y),
				Math.Clamp(myPos.Z, targetBox.Min.Z, targetBox.Max.Z)
			);
			Vector3 hitDir = Vector3.Normalize(hitPoint - myPos);
			m_componentMiner.Hit(targetBody, hitPoint, hitDir);
		}

		private void ReloadMusketInstantly()
		{
			int activeSlot = m_inventory.ActiveSlotIndex;
			int currentValue = m_inventory.GetSlotValue(activeSlot);
			if (!(BlocksManager.Blocks[Terrain.ExtractContents(currentValue)] is MusketBlock))
				return;

			m_inventory.RemoveSlotItems(activeSlot, 1);
			int bulletType = m_random.Int(0, 2);
			int data = 0;
			data = MusketBlock.SetHammerState(data, false);
			data = MusketBlock.SetLoadState(data, MusketBlock.LoadState.Loaded);
			data = MusketBlock.SetBulletType(data, (BulletBlock.BulletType)bulletType);
			m_inventory.AddSlotItems(activeSlot, Terrain.MakeBlockValue(MusketBlock.Index, 0, data), 1);
		}

		private void ReloadCrossbowInstantly(float distanceToTarget)
		{
			int activeSlot = m_inventory.ActiveSlotIndex;
			int currentValue = m_inventory.GetSlotValue(activeSlot);
			if (!(BlocksManager.Blocks[Terrain.ExtractContents(currentValue)] is CrossbowBlock))
				return;

			m_inventory.RemoveSlotItems(activeSlot, 1);

			ArrowBlock.ArrowType boltType;
			bool useExplosive = (distanceToTarget >= ExplosiveRange.X && distanceToTarget <= ExplosiveRange.Y);
			if (useExplosive)
			{
				int r = m_random.Int(0, 2);
				if (r == 0) boltType = ArrowBlock.ArrowType.IronBolt;
				else if (r == 1) boltType = ArrowBlock.ArrowType.DiamondBolt;
				else boltType = ArrowBlock.ArrowType.ExplosiveBolt;
			}
			else
			{
				boltType = m_random.Bool() ? ArrowBlock.ArrowType.IronBolt : ArrowBlock.ArrowType.DiamondBolt;
			}

			int data = 0;
			data = CrossbowBlock.SetDraw(data, 15);
			data = CrossbowBlock.SetArrowType(data, boltType);
			m_inventory.AddSlotItems(activeSlot, Terrain.MakeBlockValue(CrossbowBlock.Index, 0, data), 1);
		}

		private void ReloadRepeatCrossbowInstantly(float distanceToTarget)
		{
			int activeSlot = m_inventory.ActiveSlotIndex;
			int currentValue = m_inventory.GetSlotValue(activeSlot);
			if (!(BlocksManager.Blocks[Terrain.ExtractContents(currentValue)] is RepeatCrossbowBlock))
				return;

			m_inventory.RemoveSlotItems(activeSlot, 1);

			RepeatArrowBlock.ArrowType[] allArrowTypes = new RepeatArrowBlock.ArrowType[]
			{
				RepeatArrowBlock.ArrowType.CopperArrow,
				RepeatArrowBlock.ArrowType.IronArrow,
				RepeatArrowBlock.ArrowType.DiamondArrow,
				RepeatArrowBlock.ArrowType.ExplosiveArrow,
				RepeatArrowBlock.ArrowType.PoisonArrow,
				RepeatArrowBlock.ArrowType.SeriousPoisonArrow,
				RepeatArrowBlock.ArrowType.FireArrow
			};

			RepeatArrowBlock.ArrowType arrowType;
			bool useExplosive = (distanceToTarget >= ExplosiveRange.X && distanceToTarget <= ExplosiveRange.Y);

			if (useExplosive)
			{
				arrowType = allArrowTypes[m_random.Int(0, allArrowTypes.Length - 1)];
			}
			else
			{
				RepeatArrowBlock.ArrowType[] nonExplosiveTypes = new RepeatArrowBlock.ArrowType[]
				{
					RepeatArrowBlock.ArrowType.CopperArrow,
					RepeatArrowBlock.ArrowType.IronArrow,
					RepeatArrowBlock.ArrowType.DiamondArrow,
					RepeatArrowBlock.ArrowType.PoisonArrow,
					RepeatArrowBlock.ArrowType.SeriousPoisonArrow,
					RepeatArrowBlock.ArrowType.FireArrow
				};
				arrowType = nonExplosiveTypes[m_random.Int(0, nonExplosiveTypes.Length - 1)];
			}

			int data = 0;
			data = RepeatCrossbowBlock.SetDraw(data, 15);
			data = RepeatCrossbowBlock.SetArrowType(data, arrowType);
			int value = RepeatCrossbowBlock.SetLoadCount(Terrain.MakeBlockValue(RepeatCrossbowBlock.Index, 0, data), 5);
			m_inventory.AddSlotItems(activeSlot, value, 1);
		}

		private void ReloadBowInstantly()
		{
			int activeSlot = m_inventory.ActiveSlotIndex;
			int currentValue = m_inventory.GetSlotValue(activeSlot);
			if (!(BlocksManager.Blocks[Terrain.ExtractContents(currentValue)] is BowBlock))
				return;

			m_inventory.RemoveSlotItems(activeSlot, 1);

			ArrowBlock.ArrowType[] arrowTypes = new ArrowBlock.ArrowType[]
			{
				ArrowBlock.ArrowType.WoodenArrow,
				ArrowBlock.ArrowType.StoneArrow,
				ArrowBlock.ArrowType.CopperArrow,
				ArrowBlock.ArrowType.IronArrow,
				ArrowBlock.ArrowType.DiamondArrow,
				ArrowBlock.ArrowType.FireArrow
			};

			ArrowBlock.ArrowType arrowType = arrowTypes[m_random.Int(0, arrowTypes.Length - 1)];

			int data = 0;
			data = BowBlock.SetDraw(data, 15);
			data = BowBlock.SetArrowType(data, arrowType);
			m_inventory.AddSlotItems(activeSlot, Terrain.MakeBlockValue(BowBlock.Index, 0, data), 1);
		}

		private void ReloadFlameThrowerInstantly()
		{
			int activeSlot = m_inventory.ActiveSlotIndex;
			int currentValue = m_inventory.GetSlotValue(activeSlot);
			if (!(BlocksManager.Blocks[Terrain.ExtractContents(currentValue)] is FlameThrowerBlock))
				return;

			m_inventory.RemoveSlotItems(activeSlot, 1);
			FlameBulletBlock.FlameBulletType bulletType = m_random.Bool()
				? FlameBulletBlock.FlameBulletType.Flame
				: FlameBulletBlock.FlameBulletType.Poison;

			int data = 0;
			data = FlameThrowerBlock.SetLoadState(data, FlameThrowerBlock.LoadState.Loaded);
			data = FlameThrowerBlock.SetBulletType(data, bulletType);
			int newValue = FlameThrowerBlock.SetLoadCount(Terrain.MakeBlockValue(FlameThrowerBlock.Index, 0, data), 15);
			m_inventory.AddSlotItems(activeSlot, newValue, 1);
		}

		private void ReloadDoubleMusketInstantly()
		{
			int activeSlot = m_inventory.ActiveSlotIndex;
			int currentValue = m_inventory.GetSlotValue(activeSlot);
			if (!(BlocksManager.Blocks[Terrain.ExtractContents(currentValue)] is DoubleMusketBlock))
				return;

			m_inventory.RemoveSlotItems(activeSlot, 1);

			int data = 0;
			data = DoubleMusketBlock.SetLoadState(data, DoubleMusketBlock.LoadState.AntiTanksBullet);
			data = DoubleMusketBlock.SetShotsRemaining(data, 2);
			data = DoubleMusketBlock.SetHammerState(data, false);

			int newValue = Terrain.MakeBlockValue(DoubleMusketBlock.Index, 0, data);
			m_inventory.AddSlotItems(activeSlot, newValue, 1);
		}

		private bool IsThrowableBlock(int blockIndex)
		{
			return m_throwableIndices.Contains(blockIndex);
		}

		private bool HasThrowableInInventory()
		{
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int value = m_inventory.GetSlotValue(i);
				if (m_inventory.GetSlotCount(i) > 0 && IsThrowableBlock(Terrain.ExtractContents(value)))
					return true;
			}
			return false;
		}

		private void EquipBestThrowableWeapon()
		{
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int value = m_inventory.GetSlotValue(i);
				if (m_inventory.GetSlotCount(i) > 0 && IsThrowableBlock(Terrain.ExtractContents(value)))
				{
					m_inventory.ActiveSlotIndex = i;
					return;
				}
			}
		}

		private void TryStartEquippingClothing()
		{
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int value = m_inventory.GetSlotValue(i);
				if (value != 0 && BlocksManager.Blocks[Terrain.ExtractContents(value)] is ClothingBlock)
				{
					ClothingData data = BlocksManager.Blocks[Terrain.ExtractContents(value)].GetClothingData(value);
					if (data != null)
					{
						m_inventory.RemoveSlotItems(i, 1);
						m_pendingClothingValue = value;
						m_isEquipping = true;
						m_equipTimer = 0f;
						return;
					}
				}
			}
		}

		private void StartFlanking(Vector3 targetPos)
		{
			m_isFlanking = true;
			m_flankTimer = 2.0f;

			Vector3 toTarget = targetPos - m_componentBody.Position;
			Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, toTarget));
			float randomSign = m_random.Float(-1f, 1f) > 0 ? 1f : -1f;
			m_flankDirection = right * randomSign;

			StopAiming();

			// Desactivar chase behavior
			if (m_chaseBehavior != null)
			{
				m_chaseBehavior.Suppressed = true;
			}

			Vector3 flankTarget = m_componentBody.Position + m_flankDirection * 5f;
			if (m_pathfinding != null)
			{
				m_pathfinding.SetDestination(flankTarget, 3f, 1f, 50, false, false, false, null);
			}
		}

		private void StopFlanking()
		{
			m_isFlanking = false;
			m_flankTimer = 0f;
			m_flankDirection = Vector3.Zero;
			if (m_pathfinding != null) m_pathfinding.Stop();

			// Reactivar chase behavior
			if (m_chaseBehavior != null)
			{
				m_chaseBehavior.Suppressed = false;
				if (m_chaseBehavior.Target != null && m_chaseBehavior.Target.ComponentHealth.Health > 0f)
				{
					m_chaseBehavior.StopAttack();
					m_chaseBehavior.Attack(m_chaseBehavior.Target, 100f, 10f, false);
				}
			}
		}

		private void EquipPendingClothing()
		{
			if (m_pendingClothingValue == 0 || m_componentClothing == null) return;

			ClothingData data = BlocksManager.Blocks[Terrain.ExtractContents(m_pendingClothingValue)].GetClothingData(m_pendingClothingValue);
			if (data == null) return;

			List<int> clothes = new List<int>(m_componentClothing.GetClothes(data.Slot));
			clothes.Add(m_pendingClothingValue);
			clothes.Sort((a, b) =>
			{
				ClothingData da = BlocksManager.Blocks[Terrain.ExtractContents(a)].GetClothingData(a);
				ClothingData db = BlocksManager.Blocks[Terrain.ExtractContents(b)].GetClothingData(b);
				return (da?.Layer ?? 0) - (db?.Layer ?? 0);
			});
			m_componentClothing.SetClothes(data.Slot, clothes);
			m_pendingClothingValue = 0;
		}

		private ComponentMount FindNearestMount(float maxDistance)
		{
			if (m_subsystemBodies == null || m_componentCreature == null || !CanBeMounted)
				return null;

			DynamicArray<ComponentBody> bodies = new DynamicArray<ComponentBody>();
			Vector2 center = new Vector2(m_componentBody.Position.X, m_componentBody.Position.Z);
			m_subsystemBodies.FindBodiesAroundPoint(center, maxDistance, bodies);

			ComponentMount bestMount = null;
			float bestScore = -1f;

			for (int i = 0; i < bodies.Count; i++)
			{
				ComponentBody body = bodies.Array[i];
				if (body?.Entity == null) continue;

				ComponentMount mount = body.Entity.FindComponent<ComponentMount>();
				if (mount == null) continue;

				string templateName = mount.Entity.ValuesDictionary.DatabaseObject.Name;
				if (!MountableCreatureTemplates.Contains(templateName)) continue;

				ComponentHealth health = mount.Entity.FindComponent<ComponentHealth>();
				if (health != null && health.Health <= 0f) continue;
				if (mount.Rider != null) continue;

				Vector3 mountPos = mount.ComponentBody.Position + Vector3.Transform(mount.MountOffset, mount.ComponentBody.Rotation);
				float distance = Vector3.Distance(m_componentBody.Position, mountPos);
				if (distance < maxDistance)
				{
					float score = maxDistance - distance;
					if (score > bestScore)
					{
						bestScore = score;
						bestMount = mount;
					}
				}
			}
			return bestMount;
		}

		private void HandleMountedCombat(float dt)
		{
			if (m_componentRider?.Mount == null) return;

			ComponentMount mountComp = m_componentRider.Mount;
			ComponentSteedBehavior steed = mountComp.Entity.FindComponent<ComponentSteedBehavior>();
			if (steed == null) return;

			ComponentCreature target = m_chaseBehavior.Target;
			if (target == null || target.ComponentHealth.Health <= 0f)
			{
				StopMountCompletely();
				return;
			}

			Vector3 mountPos = mountComp.ComponentBody.Position;
			Vector3 mountForward = mountComp.ComponentBody.Matrix.Forward;
			Vector3 targetPos = target.ComponentBody.BoundingBox.Center();
			Vector3 toTarget = targetPos - mountPos;
			toTarget.Y = 0f;
			if (toTarget.LengthSquared() < 0.01f) return;

			Vector3 dirToTarget = Vector3.Normalize(toTarget);
			float currentAngle = MathF.Atan2(mountForward.X, mountForward.Z);
			float targetAngle = MathF.Atan2(dirToTarget.X, dirToTarget.Z);
			float angleDiff = MathUtils.NormalizeAngle(targetAngle - currentAngle);
			float turn = -Math.Clamp(angleDiff / (MathF.PI / 2f), -0.5f, 0.5f);
			steed.TurnOrder = turn;

			float distance = toTarget.Length();
			float desiredSpeed = 0f;
			if (MathF.Abs(angleDiff) > 0.5f)
				desiredSpeed = 0f;
			else if (distance > AttackRange.Y)
				desiredSpeed = 1f;
			else if (distance > AttackRange.X)
				desiredSpeed = 0.66f;
			else
				desiredSpeed = 0.33f;

			steed.SpeedOrder = Math.Sign(desiredSpeed);

			if (m_pathfinding != null && m_pathfinding.IsStuck && m_random.Float(0f, 1f) < 0.02f)
				steed.JumpOrder = 1f;
			else
				steed.JumpOrder = 0f;
		}

		// ========== NUEVO MÉTODO: Detener montura completamente ==========
		private void StopMountCompletely()
		{
			if (m_componentRider?.Mount == null) return;

			ComponentMount mountComp = m_componentRider.Mount;
			Entity mountEntity = mountComp.Entity;
			ComponentBody mountBody = mountComp.ComponentBody;

			ComponentZombieSteedBehavior zombieSteed = mountEntity.FindComponent<ComponentZombieSteedBehavior>();
			ComponentSteedBehavior steed = zombieSteed ?? mountEntity.FindComponent<ComponentSteedBehavior>();

			if (steed != null)
			{
				steed.SpeedOrder = 0;
				steed.TurnOrder = 0f;
				steed.JumpOrder = 0f;

				if (zombieSteed != null)
				{
					zombieSteed.ExternalVerticalInput = 0f;
					ComponentLocomotion loco = mountEntity.FindComponent<ComponentLocomotion>();
					if (loco != null && loco.FlySpeed > 0f)
					{
						loco.IsCreativeFlyEnabled = false;
						loco.FlyOrder = Vector3.Zero;
						loco.WalkOrder = null;
					}
				}
				else
				{
					// Para ComponentSteedBehavior base (caballos originales)
					// Igual que hace el estado "Steed" del código original
					steed.m_speedLevel = 1;  // <-- FALTABA ESTA LÍNEA
					steed.m_speed = 0f;
					steed.m_turnSpeed = 0f;
				}
			}

			if (zombieSteed != null && mountBody != null)
			{
				ComponentLocomotion loco = mountEntity.FindComponent<ComponentLocomotion>();
				if (loco != null && loco.FlySpeed > 0f)
				{
					Vector3 vel = mountBody.Velocity;
					mountBody.Velocity = new Vector3(0f, vel.Y, 0f);
				}
			}
		}

		private void ReloadCannonInstantly()
		{
			int activeSlot = m_inventory.ActiveSlotIndex;
			int currentValue = m_inventory.GetSlotValue(activeSlot);
			if (Terrain.ExtractContents(currentValue) != CannonBlock.Index)
				return;

			m_inventory.RemoveSlotItems(activeSlot, 1);
			int data = 0;
			data = CannonBlock.SetLoadState(data, CannonBlock.LoadState.Loaded);
			data = CannonBlock.SetCannonBallType(data, CannonBallBlock.CannonBallType.CannonBall);
			data = CannonBlock.SetHammerState(data, true);
			m_inventory.AddSlotItems(activeSlot, Terrain.MakeBlockValue(CannonBlock.Index, 0, data), 1);
		}

		public override void Dispose()
		{
			if (m_subsystemProjectiles != null)
			{
				m_subsystemProjectiles.ProjectileAdded -= OnProjectileAdded;
			}
			base.Dispose();
		}

		private void ReloadSlingshotInstantly()
		{
			int activeSlot = m_inventory.ActiveSlotIndex;
			int currentValue = m_inventory.GetSlotValue(activeSlot);
			if (Terrain.ExtractContents(currentValue) != SlingshotBlock.Index)
				return;

			SlingshotBlock.AmmoType[] ammoTypes = new SlingshotBlock.AmmoType[]
			{
				SlingshotBlock.AmmoType.Stone,
				SlingshotBlock.AmmoType.Snowball,
				SlingshotBlock.AmmoType.BuckshotBall
			};
			SlingshotBlock.AmmoType randomAmmo = ammoTypes[m_random.Int(0, ammoTypes.Length - 1)];

			m_inventory.RemoveSlotItems(activeSlot, 1);
			int data = 0;
			data = SlingshotBlock.SetAmmoType(data, randomAmmo);
			data = SlingshotBlock.SetDraw(data, 15);
			m_inventory.AddSlotItems(activeSlot, Terrain.MakeBlockValue(SlingshotBlock.Index, 0, data), 1);
		}
	}
}
