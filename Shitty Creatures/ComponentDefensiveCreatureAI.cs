using System;
using System.Collections.Generic;
using Engine;
using System.Reflection;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentDefensiveCreatureAI : Component, IUpdateable
	{
		// Seguir sin silbato
		public bool FollowEnabled = false;
		public float FollowDistance = 10f;
		public ComponentBody FollowTarget;
		private float m_followRetargetTimer;
		public bool CanUseInventory = false;
		public bool CanEquipClothing = false;
		public bool CanBeMounted = false;
		public Vector2 RangedAttackRange = new Vector2(5f, 100f);

		// Rangos para objetos lanzables
		public Vector2 ThrowableAttackRange = new Vector2(5f, 15f);

		// Rango de seguridad para virotes explosivos (X = distancia mínima para usar explosivos, Y = distancia máxima de ataque)
		public Vector2 ExplosiveSafeRange = new Vector2(20f, 100f);

		// Tiempos del mosquete
		private float MusketAimTime = 1.5f;
		private float MusketCooldown = 0.02f;

		// Tiempos de la ballesta
		private float CrossbowAimTime = 1.5f;
		private float CrossbowCooldown = 0.01f;

		// Tiempos del arco
		private float BowAimTime = 1.5f;
		private float BowCooldown = 0.01f;

		// Tiempos para el cañon
		private float CannonAimTime = 1.5f;
		private float CannonCooldown = 0.02f;

		// Tiempos para la ballesta repetidora
		private float RepeatCrossbowAimTime = 1.5f;
		private float RepeatCrossbowCooldown = 0.01f;

		// Tiempos para el lanzallamas
		private float FlameThrowerAimTime = 1.5f;
		private float FlameThrowerCooldown = 0.01f;

		// Tiempos para el mosquete de doble cañón
		private float DoubleMusketAimTime = 1.5f;
		private float DoubleMusketCooldown = 0.02f;
		private float SlingshotAimTime = 1.5f;
		private float SlingshotCooldown = 0.01f;

		// Tiempos para lanzables
		private float ThrowableAimTime = 1.55f;
		private float ThrowableCooldown = 0.01f;

		private ComponentRider m_componentRider;
		private ComponentSteedBehavior m_componentSteed;
		private ComponentSummonBehavior m_componentSummon;
		private ComponentWalkAroundBehavior m_walkAroundBehavior;

		private SubsystemCollarBlockBehavior m_subsystemCollarBlockBehavior;
		private int m_collarBlockIndex = -1;
		private float m_autoTameCooldown = 0f;
		private const float AutoTameCooldownTime = 1.5f;

		// Rango de distancia para domesticar criaturas (X = distancia mínima, Y = distancia máxima)
		public Vector2 AutoTameDistance = new Vector2(0f, 3f);

		private enum MountState { None, Searching, Mounting }
		private MountState m_mountState = MountState.None;
		private float m_mountTimer = 0f;
		private ComponentMount m_targetMount = null;
		private float m_mountSearchCooldown = 0f;
		private bool m_mountedCombatActive = false;

		// Lista de nombres de plantillas de criaturas montables (ANTIGUAS + NUEVAS)
		private static readonly HashSet<string> MountableCreatureTemplates = new HashSet<string>
{
    // Monturas antiguas
    "Horse_Black_Saddled",
	"Horse_Palomino_Saddled",
	"Camel_Saddled",
	"Horse_Chestnut_Saddled",
	"Horse_White_Saddled",
	"Donkey_Saddled",
	"Horse_Bay_Saddled",
    // Monturas nuevas
    "InfectedFlyTamed1",
	"InfectedBearTamed",
	"FlyingInfectedBossTamed"
};

		private const float MountNearDistance = 1.2f;   // Distancia para comenzar a montar

		private SubsystemTerrain m_subsystemTerrain;
		private SubsystemBodies m_subsystemBodies;
		private SubsystemTime m_subsystemTime;
		private ComponentMiner m_componentMiner;
		private ComponentNewChaseBehavior m_componentChase;
		private ComponentCreature m_componentCreature;
		private ComponentPathfinding m_componentPathfinding;
		private ComponentCreatureClothing m_componentCreatureClothing;
		private ComponentDefensiveRunAwayBehavior m_componentDefensiveRunAway;
		private SubsystemAudio m_subsystemAudio;
		private SubsystemParticles m_subsystemParticles;
		private SubsystemNoise m_subsystemNoise;
		private Random m_random = new Random();

		private bool m_isAiming;
		private float m_aimTimer;
		private float m_cooldownTimer;

		private float m_flankTimer;
		private Vector3 m_flankDirection;
		private bool m_isFlanking;

		// Apuntado personalizado para criaturas que no levantan el brazo
		private bool m_isCustomAiming;
		private float m_customAimTimer;
		private int m_customWeaponContents;

		// Equipamiento de ropa
		private float m_clothingEquipTimer;
		private bool m_clothingEquipPending;
		private int m_pendingClothingMinerSlot;
		private int m_pendingClothingValue;
		private int m_pendingClothingSlotIndex;

		// Conjunto de índices de bloques lanzables
		private HashSet<int> m_throwableIndices = new HashSet<int>();

		// Rotaciones base que el zombie usa para apuntar cada arma (en radianes)
		private static readonly Dictionary<int, Vector3> BaseWeaponRotations = new Dictionary<int, Vector3>
{
	{ MusketBlock.Index, new Vector3(-1.7f, 0f, 0f) },
	{ CrossbowBlock.Index, new Vector3(-1.55f, 0f, 0f) },
	{ BowBlock.Index, new Vector3(0f, -0.2f, 0f) },
	{ CannonBlock.Index, new Vector3(-1.7f, 0f, 0f) },
	{ RepeatCrossbowBlock.Index, new Vector3(-1.55f, 0f, 0f) },
	{ FlameThrowerBlock.Index, new Vector3(-1.7f, 0f, 0f) },
	{ DoubleMusketBlock.Index, new Vector3(-1.7f, 0f, 0f) },
	{ SlingshotBlock.Index, new Vector3(0f, -0.2f, 0f) }
};

		// ========== ARMAS DE FUEGO - COPIA DE ComponentFirearmsShooters (sin dialogos, sin curacion) ==========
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
				if (m_componentMiner != null && m_componentCreature != null)
				{
					Vector3 eye = m_componentCreature.ComponentCreatureModel.EyePosition;
					Ray3 ray = new Ray3(eye, Vector3.UnitZ);
					m_componentMiner.Aim(ray, AimState.Cancelled);
				}
			}
			catch (Exception ex)
			{
				Log.Warning("Error cancelando aim arma de fuego: " + ex.Message);
			}
		}

		// Animacion manual de la rama m_isAiming para armas de fuego, TAL CUAL estaba.
		// Especiales (zombis manos alzadas): NO levantan el brazo, solo rotan el arma.
		// Normales: levantan el brazo (1.2f sniper, 1.4f resto).
		private void FirearmApplyNormalAimAnimation(int contents)
		{
			ComponentCreatureModel model = m_componentCreature.ComponentCreatureModel;
			if (model == null) return;
			if (IsSpecialNoRaiseCreature())
			{
				model.AimHandAngleOrder = 0f;
				model.InHandItemOffsetOrder = new Vector3(-0.1f, -0.15f, 0.25f);
				model.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);
			}
			else
			{
				int sniperIndex = BlocksManager.GetBlockIndex(typeof(SniperBlock), true, false);
				if (contents == sniperIndex)
				{
					model.AimHandAngleOrder = 1.2f;
					model.InHandItemOffsetOrder = new Vector3(-0.1f, -0.06f, 0.08f);
					model.InHandItemRotationOrder = new Vector3(-1.5f, 0f, 0f);
				}
				else
				{
					model.AimHandAngleOrder = 1.4f;
					model.InHandItemOffsetOrder = new Vector3(-0.08f, -0.08f, 0.07f);
					model.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);
				}
			}
			if (m_componentChase != null && m_componentChase.Target != null)
				model.LookAtOrder = m_componentChase.Target.ComponentCreatureModel.EyePosition;
		}
		// ========== FIN ARMAS DE FUEGO ==========

		// Estado armas de fuego. m_hasCompletedInitialAim / m_lastFirearmShotTime los usan las 2 ramas de apuntado.
		private bool m_hasCompletedInitialAim = false;
		private double m_lastFirearmShotTime;

		// Sistema de recarga
		private bool m_isFirearmReloading = false;
		private float m_firearmReloadTimer = 0f;
		private int m_firearmShotsSinceReload = 0;
		private FirearmDef m_firearmCurrentDef;
		private bool m_firearmHasDef = false;

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			m_subsystemTerrain = Project.FindSubsystem<SubsystemTerrain>(true);
			m_subsystemBodies = Project.FindSubsystem<SubsystemBodies>(true);
			m_componentSummon = Entity.FindComponent<ComponentSummonBehavior>();
			m_walkAroundBehavior = Entity.FindComponent<ComponentWalkAroundBehavior>();
			m_componentRider = Entity.FindComponent<ComponentRider>();
			m_componentSteed = null; // Se obtendrá dinámicamente cuando se necesite

			// CORRECCIÓN: No acceder a m_componentRider.Mount durante Load().
			// El montaje se restaurará naturalmente en el primer Update() cuando
			// todas las entidades ya estén cargadas y las referencias sean válidas.
			// Acceder aquí causa NullReferenceException porque la entidad montura
			// aún no existe en IdToEntityMap en este punto de la carga.

			m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
			m_componentMiner = Entity.FindComponent<ComponentMiner>(true);
			m_componentChase = Entity.FindComponent<ComponentNewChaseBehavior>();
			m_componentCreature = Entity.FindComponent<ComponentCreature>(true);
			m_componentPathfinding = Entity.FindComponent<ComponentPathfinding>(true);
			m_componentCreatureClothing = Entity.FindComponent<ComponentCreatureClothing>();
			m_componentDefensiveRunAway = Entity.FindComponent<ComponentDefensiveRunAwayBehavior>();
			m_subsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);
			m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
			m_subsystemNoise = Project.FindSubsystem<SubsystemNoise>(true);
			CanUseInventory = valuesDictionary.GetValue<bool>("CanUseInventory", false);
			CanEquipClothing = valuesDictionary.GetValue<bool>("CanEquipClothing", false);
			CanBeMounted = valuesDictionary.GetValue<bool>("CanBeMounted", false);
			FollowEnabled = valuesDictionary.GetValue<bool>("FollowEnabled", false);
			FollowDistance = valuesDictionary.GetValue<float>("FollowDistance", 10f);
			FollowDistance = Math.Clamp(FollowDistance, 2f, 50f);
			// Inicializar lista de bloques lanzables
			InitializeThrowableIndices();
			m_subsystemCollarBlockBehavior = Project.FindSubsystem<SubsystemCollarBlockBehavior>();
			m_collarBlockIndex = BlocksManager.GetBlockIndex<CollarBlock>(false, false);

			// NUEVO: Suscripción al evento de proyectiles
			SubsystemProjectiles subsystemProjectiles = Project.FindSubsystem<SubsystemProjectiles>(true);
			subsystemProjectiles.ProjectileAdded += OnProjectileAdded;
		}

		private int FindCollarInInventory()
		{
			if (m_collarBlockIndex < 0 || m_componentMiner?.Inventory == null) return -1;
			IInventory inv = m_componentMiner.Inventory;
			for (int i = 0; i < inv.SlotsCount; i++)
			{
				int value = inv.GetSlotValue(i);
				if (value != 0 && Terrain.ExtractContents(value) == m_collarBlockIndex)
					return i;
			}
			return -1;
		}

		private bool TryAutoTameTarget()
		{
			if (m_subsystemCollarBlockBehavior == null) return false;
			if (m_collarBlockIndex < 0) return false;
			if (m_componentChase == null) return false;
			if (!CanUseInventory || m_componentMiner == null) return false;
			if (m_componentCreature.ComponentHealth.Health <= 0f) return false;

			ComponentCreature target = m_componentChase.Target;
			if (target == null) return false;
			if (target.ComponentHealth.Health <= 0f) return false;

			string tamedName = m_subsystemCollarBlockBehavior.GetTamedTemplateName(target.Entity);
			if (string.IsNullOrEmpty(tamedName)) return false;

			float distance = Vector3.Distance(m_componentCreature.ComponentBody.Position, target.ComponentBody.Position);
			if (distance < AutoTameDistance.X || distance > AutoTameDistance.Y) return false;

			int collarSlot = FindCollarInInventory();
			if (collarSlot < 0) return false;

			if (m_subsystemCollarBlockBehavior.TryTameCreature(target.Entity, m_componentMiner.Inventory, collarSlot))
			{
				if (m_componentChase != null)
				{
					m_componentChase.StopAttack();
				}
				CancelAiming();
				if (m_isCustomAiming) StopCustomAiming();
				m_autoTameCooldown = AutoTameCooldownTime;
				return true;
			}

			return false;
		}

		// Buscar la montura más cercana (sin temporizador, evaluación inmediata)
		private ComponentMount FindNearestMount(float maxDistance)
		{
			if (m_subsystemBodies == null || m_componentCreature == null)
				return null;

			DynamicArray<ComponentBody> bodies = new DynamicArray<ComponentBody>();
			Vector2 center = new Vector2(m_componentCreature.ComponentBody.Position.X, m_componentCreature.ComponentBody.Position.Z);
			m_subsystemBodies.FindBodiesAroundPoint(center, maxDistance, bodies);

			ComponentMount bestMount = null;
			float bestScore = -1f;

			for (int i = 0; i < bodies.Count; i++)
			{
				ComponentBody body = bodies.Array[i];
				if (body == null || body.Entity == null) continue;

				ComponentMount mount = body.Entity.FindComponent<ComponentMount>();
				if (mount == null) continue;

				string templateName = mount.Entity.ValuesDictionary.DatabaseObject.Name;
				if (!MountableCreatureTemplates.Contains(templateName)) continue;

				ComponentHealth health = mount.Entity.FindComponent<ComponentHealth>();
				if (health != null && health.Health <= 0f) continue;
				if (mount.Rider != null) continue;

				// Calcular distancia al punto de montura (con offset)
				Vector3 mountOffsetPos = mount.ComponentBody.Position + Vector3.Transform(mount.MountOffset, mount.ComponentBody.Rotation);
				Vector3 toMount = mountOffsetPos - m_componentCreature.ComponentCreatureModel.EyePosition;
				float distance = toMount.Length();
				if (distance < maxDistance)
				{
					float score = maxDistance - distance; // más cerca = mejor
					if (score > bestScore)
					{
						bestScore = score;
						bestMount = mount;
					}
				}
			}
			return bestMount;
		}

		private void StartMountingAttempt(ComponentMount mount)
		{
			if (mount == null) return;
			if (m_componentRider == null) return;

			m_mountState = MountState.Mounting;
			m_mountTimer = 0.55f;
			m_targetMount = mount;
			CancelAiming();               // Cancelar cualquier apuntado en curso
			m_componentPathfinding.Stop(); // Detener pathfinding
		}

		private void CancelMounting()
		{
			m_mountState = MountState.None;
			m_mountTimer = 0f;
			m_targetMount = null;
			m_mountedCombatActive = false;
		}

		private void UpdateMounting(float dt)
		{
			if (!CanBeMounted || m_componentRider == null) return;
			if (m_componentRider.Mount != null) return;      // Ya montado
			if (m_componentCreature.ComponentHealth.Health <= 0f) return;

			// Buscar montura periódicamente
			m_mountSearchCooldown -= dt;
			if (m_mountSearchCooldown <= 0f)
			{
				m_mountSearchCooldown = 0.2f;
				ComponentMount nearestMount = FindNearestMount(4f); // radio 4 bloques
				if (nearestMount != null)
				{
					m_componentRider.StartMounting(nearestMount);
					m_mountedCombatActive = true;
					m_componentPathfinding.Stop();
				}
			}
		}

		private void HandleMountedCombat(float dt)
		{
			if (m_componentRider == null || m_componentRider.Mount == null)
			{
				// Si perdimos la montura, desactivar el flag de combate montado
				if (m_mountedCombatActive) m_mountedCombatActive = false;
				return;
			}

			// NUEVO: Verificar si el jinete está vivo ANTES de hacer nada
			if (m_componentCreature.ComponentHealth.Health <= 0f)
			{
				StopMountCompletely();
				return;
			}

			ComponentMount mountComp = m_componentRider.Mount;
			Entity mountEntity = mountComp.Entity;

			// Intentar obtener ComponentNewSteedBehavior, si no, el base ComponentSteedBehavior
			ComponentSteedBehavior steedBase = mountEntity.FindComponent<ComponentNewSteedBehavior>();
			ComponentNewSteedBehavior newSteed = steedBase as ComponentNewSteedBehavior;
			if (newSteed == null) steedBase = mountEntity.FindComponent<ComponentSteedBehavior>();
			if (steedBase == null) return;

			ComponentCreature target = m_componentChase?.Target;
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
			float angleDifference = MathUtils.NormalizeAngle(targetAngle - currentAngle);
			float turn = -Math.Clamp(angleDifference / (MathF.PI / 2f), -0.5f, 0.5f);
			steedBase.TurnOrder = turn;

			float distance = toTarget.Length();
			float desiredSpeed = 0f;

			// Si el ángulo es grande (>30°), frenar para girar en el sitio
			if (MathF.Abs(angleDifference) > 0.5f)
			{
				desiredSpeed = 0f;
			}
			else
			{
				// CAMBIADO: Lógica mejorada de rangos
				if (distance > RangedAttackRange.Y)
					desiredSpeed = 1f;
				else if (distance > RangedAttackRange.X)
					desiredSpeed = 0.66f;
				else
					desiredSpeed = 0.33f;  // Velocidad baja al estar cerca
			}

			steedBase.SpeedOrder = Math.Sign(desiredSpeed);

			// ===== Control vertical para monturas voladoras =====
			if (newSteed != null)
			{
				ComponentLocomotion loco = mountEntity.FindComponent<ComponentLocomotion>();
				bool canFly = (loco != null && loco.FlySpeed > 0f);
				if (canFly)
				{
					float heightDiff = targetPos.Y - mountPos.Y;
					const float maxHeightDiff = 3f;
					float verticalInput = Math.Clamp(heightDiff / maxHeightDiff, -1f, 1f);
					if (Math.Abs(verticalInput) < 0.1f) verticalInput = 0f;
					newSteed.ExternalVerticalInput = verticalInput;
				}
				else
				{
					newSteed.ExternalVerticalInput = 0f;
				}
			}

			// Salto si está atascado
			if (m_componentPathfinding != null && m_componentPathfinding.IsStuck && m_random.Float(0f, 1f) < 0.02f)
				steedBase.JumpOrder = 1f;
			else
				steedBase.JumpOrder = 0f;
		}

		private void HandleSummonMountedMovement(float dt, Vector3 targetPos)
		{
			if (m_componentRider == null || m_componentRider.Mount == null) return;

			// NUEVO: Verificar salud del jinete
			if (m_componentCreature.ComponentHealth.Health <= 0f)
			{
				StopMountCompletely();
				return;
			}

			ComponentMount mountComp = m_componentRider.Mount;
			Entity mountEntity = mountComp.Entity;

			ComponentSteedBehavior steedBase = mountEntity.FindComponent<ComponentNewSteedBehavior>();
			ComponentNewSteedBehavior newSteed = steedBase as ComponentNewSteedBehavior;
			if (newSteed == null) steedBase = mountEntity.FindComponent<ComponentSteedBehavior>();
			if (steedBase == null) return;

			Vector3 mountPos = mountComp.ComponentBody.Position;
			Vector3 mountForward = mountComp.ComponentBody.Matrix.Forward;
			Vector3 toTarget = targetPos - mountPos;
			float horizontalDist = new Vector2(toTarget.X, toTarget.Z).Length();
			toTarget.Y = 0f;

			if (toTarget.LengthSquared() < 0.01f)
			{
				// CAMBIADO: Usar StopMountCompletely
				StopMountCompletely();
				return;
			}

			Vector3 dirToTarget = Vector3.Normalize(toTarget);

			float currentAngle = MathF.Atan2(mountForward.X, mountForward.Z);
			float targetAngle = MathF.Atan2(dirToTarget.X, dirToTarget.Z);
			float angleDifference = MathUtils.NormalizeAngle(targetAngle - currentAngle);
			float turn = -Math.Clamp(angleDifference / (MathF.PI / 2f), -0.5f, 0.5f);
			steedBase.TurnOrder = turn;

			// Velocidad progresiva como en el Summon original
			float desiredSpeed;
			if (horizontalDist > 5f)
				desiredSpeed = 1f;
			else if (horizontalDist < 1.5f)
				desiredSpeed = 0f;
			else
				desiredSpeed = MathUtils.Lerp(0.4f, 1f, (horizontalDist - 1.5f) / 3.5f);

			// Si la velocidad es prácticamente cero, detener completamente
			if (desiredSpeed < 0.01f)
			{
				StopMountCompletely();
				return;
			}

			steedBase.SpeedOrder = Math.Sign(desiredSpeed);

			// Control vertical para voladores
			if (newSteed != null)
			{
				ComponentLocomotion loco = mountEntity.FindComponent<ComponentLocomotion>();
				bool canFly = (loco != null && loco.FlySpeed > 0f);
				if (canFly)
				{
					float heightDiff = targetPos.Y - mountPos.Y;
					float verticalInput = 0f;
					if (horizontalDist > 1.5f)
					{
						const float maxHeightDiff = 2.5f;
						verticalInput = Math.Clamp(heightDiff / maxHeightDiff, -1f, 1f);
						if (Math.Abs(verticalInput) < 0.1f) verticalInput = 0f;
					}
					newSteed.ExternalVerticalInput = verticalInput;
				}
				else
				{
					newSteed.ExternalVerticalInput = 0f;
				}
			}

			// Salto si está atascado (solo para monturas terrestres)
			if (m_componentPathfinding != null && m_componentPathfinding.IsStuck && m_random.Float(0f, 1f) < 0.02f)
				steedBase.JumpOrder = 1f;
			else
				steedBase.JumpOrder = 0f;
		}

		private void InitializeThrowableIndices()
		{
			// Añadir todos los tipos de bloques lanzables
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

		private bool IsSpecialNoRaiseCreature()
		{
			string templateName = m_componentCreature.Entity.ValuesDictionary.DatabaseObject.Name;
			return templateName == "InfectedNormalTamed1" ||
				   templateName == "InfectedNormalTamed2" ||
				   templateName == "InfectedMuscleTamed1" ||
				   templateName == "InfectedMuscleTamed2" ||
				   templateName == "InfectedFreezerTamed";
		}

		public void Update(float dt)
		{
			if (m_autoTameCooldown > 0f)
				m_autoTameCooldown -= dt;
			if (m_autoTameCooldown <= 0f && CanUseInventory && TryAutoTameTarget())
				return;

			// Si la celebración está activa, solo bloquear combate, pero permitir equipar ropa
			bool celebrationActive = AchievementsManager.IsCelebrationActive;

			// NUEVO: Si el jinete está muerto, detener todo inmediatamente
			if (m_componentCreature != null && m_componentCreature.ComponentHealth.Health <= 0f)
			{
				if (m_mountedCombatActive)
				{
					StopMountCompletely();
				}
				CancelAiming();
				if (m_isCustomAiming) StopCustomAiming();
				m_isFlanking = false;
				m_flankTimer = 0f;
				return;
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

			// ===== LÓGICA DE EQUIPAMIENTO DE ROPA (INDEPENDIENTE) =====
			if (CanEquipClothing && m_componentCreatureClothing != null && !m_isAiming && !m_isCustomAiming && !m_isFirearmReloading)
			{
				if (m_clothingEquipPending)
				{
					m_clothingEquipTimer -= dt;
					if (m_clothingEquipTimer <= 0f)
					{
						IInventory minerInv = m_componentMiner.Inventory;
						int slotValue = minerInv.GetSlotValue(m_pendingClothingMinerSlot);
						if (slotValue == m_pendingClothingValue)
						{
							int processedCount;
							int processedValue;
							m_componentCreatureClothing.ProcessSlotItems(
								m_pendingClothingSlotIndex, m_pendingClothingValue, 1, 1,
								out processedValue, out processedCount);
							if (processedCount > 0)
							{
								minerInv.RemoveSlotItems(m_pendingClothingMinerSlot, 1);
							}
						}
						m_clothingEquipPending = false;
					}
				}
				else
				{
					IInventory minerInv = m_componentMiner.Inventory;
					for (int i = 0; i < minerInv.SlotsCount; i++)
					{
						int value = minerInv.GetSlotValue(i);
						if (value == 0) continue;
						Block block = BlocksManager.Blocks[Terrain.ExtractContents(value)];
						if (!(block is ClothingBlock)) continue;
						ClothingData data = block.GetClothingData(value);
						if (data == null) continue;

						int clothingSlotIndex = -1;
						if (data.Slot == ClothingSlot.Head) clothingSlotIndex = 0;
						else if (data.Slot == ClothingSlot.Torso) clothingSlotIndex = 1;
						else if (data.Slot == ClothingSlot.Legs) clothingSlotIndex = 2;
						else if (data.Slot == ClothingSlot.Feet) clothingSlotIndex = 3;
						if (clothingSlotIndex == -1) continue;

						if (m_componentCreatureClothing.GetSlotProcessCapacity(clothingSlotIndex, value) > 0)
						{
							m_pendingClothingMinerSlot = i;
							m_pendingClothingValue = value;
							m_pendingClothingSlotIndex = clothingSlotIndex;
							m_clothingEquipTimer = 0.55f;
							m_clothingEquipPending = true;
							break;
						}
					}
				}
			}

			// Seguir directo, sin silbato. Si devuelve true, el silbato se ignora este frame.
			if (UpdateFollow(dt))
			{
				return;
			}

			// ===== PRIORIDAD MÁXIMA: Responder al silbato (ANTES de montura/combate) =====
			if (m_componentSummon != null && m_componentSummon.SummonTarget != null && m_componentSummon.IsEnabled)
			{
				ComponentBody summonTargetBody = m_componentSummon.SummonTarget;
				if (summonTargetBody != null && summonTargetBody.Entity != null)
				{
					ComponentCreature targetCreature = summonTargetBody.Entity.FindComponent<ComponentCreature>();
					if (targetCreature != null && targetCreature.ComponentHealth.Health > 0f)
					{
						// Cancelar cualquier apuntado en curso para no interferir
						if (m_isAiming) CancelAiming();
						if (m_isCustomAiming) StopCustomAiming();

						// Asegurar que el combate montado no esté activo
						m_mountedCombatActive = false;

						// Si está montado, usar control de montura para acercarse
						if (m_componentRider != null && m_componentRider.Mount != null)
						{
							HandleSummonMountedMovement(dt, summonTargetBody.Position);
						}
						// Si no está montado, dejar que ComponentSummonBehavior maneje el movimiento
						// con sus parámetros originales (maxPathLength=2000, ignorePathfinding=true)

						return; // Salir del update para no hacer combate ni lógica de montura
					}
					else
					{
						// Objetivo inválido (muerto o desaparecido), limpiar SummonTarget
						m_componentSummon.SummonTarget = null;
					}
				}
			}

			// ===== Lógica de montura (después de verificar silbato) =====
			if (!celebrationActive)
			{
				// NUEVO: Verificar salud ANTES de manejar montura
				if (m_componentCreature.ComponentHealth.Health <= 0f)
				{
					if (m_mountedCombatActive)
					{
						StopMountCompletely();
					}
					CancelAiming();
					if (m_isCustomAiming) StopCustomAiming();
					return;
				}

				UpdateMounting(dt);
				if (m_mountState != MountState.None) return;

				// Si ya está montado, manejar la persecución con la montura
				if (m_componentRider != null && m_componentRider.Mount != null)
				{
					m_mountedCombatActive = true;
					HandleMountedCombat(dt);
					// No retornamos: el combate normal (armas) también debe ejecutarse
				}
				else
				{
					// Si no está montado, resetear el flag
					m_mountedCombatActive = false;
				}
			}

			// Si la celebración está activa, NO hacer nada de combate después de esto
			if (celebrationActive) return;

			if (!CanUseInventory || m_componentMiner == null || m_componentCreature == null)
				return;

			// Si el comportamiento de huida está activo, no detener el disparo ni apunte, seguir normal
			if (m_componentDefensiveRunAway != null && m_componentDefensiveRunAway.IsActive)
			{
				// No se cancela nada, se sigue con la lógica normal de disparo y apunte
			}

			// Si estamos atascados: cancelar cualquier apuntado, no iniciar nuevos,
			// no cambiar de ítem y salir inmediatamente.
			if (m_componentPathfinding != null && m_componentPathfinding.IsStuck)
			{
				if (m_isAiming) CancelAiming();
				if (m_isCustomAiming) StopCustomAiming();
				m_cooldownTimer = 0f;
				return;
			}

			// Recarga de arma de fuego (bloquea cualquier otra acción)
			if (m_isFirearmReloading)
			{
				m_firearmReloadTimer -= dt;
				if (m_firearmReloadTimer <= 0f)
				{
					m_isFirearmReloading = false;
					m_firearmShotsSinceReload = 0;
					// Rellenar balas en el data, como el shooter. Sin esto el subsystem ve 0 balas y no dispara.
					if (m_firearmHasDef && m_componentMiner != null && m_componentMiner.Inventory != null)
					{
						int slot = m_componentMiner.Inventory.ActiveSlotIndex;
						int slotValue = m_componentMiner.Inventory.GetSlotValue(slot);
						if (slotValue != 0 && Terrain.ExtractContents(slotValue) == m_firearmCurrentDef.WeaponIndex)
						{
							int data = Terrain.ExtractData(slotValue);
							int newData = FirearmDef.SetBulletNum(data, m_firearmCurrentDef.MaxBullets);
							int newValue = Terrain.MakeBlockValue(m_firearmCurrentDef.WeaponIndex, 0, newData);
							if (newValue != slotValue)
							{
								m_componentMiner.Inventory.RemoveSlotItems(slot, 1);
								m_componentMiner.Inventory.AddSlotItems(slot, newValue, 1);
							}
						}
					}
					// Partículas de fin de recarga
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
						}
						catch (Exception)
						{
						}
					}
					m_subsystemAudio.PlaySound("Audio/Armas/reload", 1f, 0f, m_componentCreature.ComponentCreatureModel.EyePosition, 10f, true);
					ResetModelRotation();
					m_cooldownTimer = 0f;
					m_hasCompletedInitialAim = false;
				}
				else
				{
					// Animación de recarga
					ComponentCreatureModel model = m_componentCreature.ComponentCreatureModel;
					if (model != null)
					{
						model.AimHandAngleOrder = 0f;
						model.InHandItemOffsetOrder = Vector3.Zero;
						model.InHandItemRotationOrder = Vector3.Zero;
						model.LookAtOrder = null;
					}
				}
				return;
			}

			float distance = GetTargetDistance();
			bool hasTarget = IsTargetValidForRangedAttack();

			// Manejar apuntado personalizado (sin levantar brazo)
			if (m_isCustomAiming)
			{
				// Verificar que el arma que se está usando siga en el slot activo
				if (!IsWeaponStillValid(m_customWeaponContents))
				{
					StopCustomAiming();
					return;
				}

				// CORRECCIÓN: Si el objetivo está demasiado cerca, cambiar a arma cuerpo a cuerpo
				float customAimDistance = GetTargetDistance();
				if (customAimDistance <= RangedAttackRange.X && SwitchToMeleeWeapon())
				{
					StopCustomAiming();
					return;
				}

				bool hasLineOfSight = true;
				if (IsThrowable(m_customWeaponContents))
				{
					hasLineOfSight = HasLineOfSightToTarget();
				}

				if (!hasTarget || (IsThrowable(m_customWeaponContents) && !hasLineOfSight))
				{
					StopCustomAiming();

					if (IsThrowable(m_customWeaponContents) && !hasLineOfSight && !m_isFlanking && m_componentChase?.Target != null)
					{
						StartFlanking(m_componentChase.Target.ComponentBody.Position);
					}
					return;
				}
				else
				{
					if (m_isFlanking) StopFlanking();
				}

				// Para ballesta, arco, mosquete, lanzallamas, mosquete doble y armas de fuego (criaturas especiales)
				float aimTimeWeapon = GetAimTime(m_customWeaponContents);
				m_customAimTimer += dt;
				if (!TryCalculateAimRay(out Ray3 aimRayWeapon))
				{
					// No se puede calcular el rayo, cancelar apuntado
					StopCustomAiming();
					return;
				}

				int sniperIndex = BlocksManager.GetBlockIndex(typeof(SniperBlock), true, false);
				if (m_customWeaponContents == sniperIndex)
				{
					// Animación de apunte del sniper para criaturas especiales: SIN levantar el brazo
					ComponentCreatureModel model = m_componentCreature.ComponentCreatureModel;
					if (model != null)
					{
						model.AimHandAngleOrder = 0f;
						model.InHandItemOffsetOrder = new Vector3(-0.1f, -0.15f, 0.25f);
						model.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);
						if (m_componentChase != null && m_componentChase.Target != null)
						{
							model.LookAtOrder = m_componentChase.Target.ComponentCreatureModel.EyePosition;
						}
					}
				}
				else if (FirearmIsFirearm(m_customWeaponContents))
				{
					// Otras armas de fuego para criaturas especiales: SIN levantar el brazo
					ComponentCreatureModel model = m_componentCreature.ComponentCreatureModel;
					if (model != null)
					{
						model.AimHandAngleOrder = 0f;
						model.InHandItemOffsetOrder = new Vector3(-0.1f, -0.15f, 0.25f);
						model.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);
						if (m_componentChase != null && m_componentChase.Target != null)
						{
							model.LookAtOrder = m_componentChase.Target.ComponentCreatureModel.EyePosition;
						}
					}
				}
				else
				{
					// Armas primitivas (ballesta, arco, mosquete, etc.): usan Miner.Aim y UpdateWeaponRotation
					m_componentMiner.Aim(aimRayWeapon, AimState.InProgress);
					UpdateWeaponRotation(aimRayWeapon);
				}

				// Fase de apuntado personalizado para armas de fuego
				if (FirearmTryGetDef(m_customWeaponContents, out FirearmDef firearmDef))
				{
					// Animacion especial SE CONSERVA: UpdateWeaponRotation pone AimHandAngleOrder = 0 para
					// las especiales (zombis manos alzadas) y 1.2f/1.4f para las normales.
					// Igual que las primitivas en custom: miner.Aim + UpdateWeaponRotation conviven,
					// UpdateWeaponRotation va DESPUES de miner.Aim para que la pose manual gane en el mismo frame.
					UpdateWeaponRotation(aimRayWeapon);
					m_firearmCurrentDef = firearmDef;
					m_firearmHasDef = true;
					if (FirearmIsCompletedFiringWeapon(firearmDef))
					{
						// Sniper / Izh / Revolver: sostener InProgress + Completed, como el mosquete. El subsystem dispara.
						m_componentMiner.Aim(aimRayWeapon, AimState.InProgress);
						UpdateWeaponRotation(aimRayWeapon);
						float aimTimeCompleted = FirearmGetAimTimeForDef(firearmDef);
						if (m_customAimTimer < aimTimeCompleted) return;
						if (m_hasCompletedInitialAim && (m_subsystemTime.GameTime - m_lastFirearmShotTime) < firearmDef.FireInterval) return;
						m_componentMiner.Aim(aimRayWeapon, AimState.Completed);
						UpdateWeaponRotation(aimRayWeapon);
						m_lastFirearmShotTime = m_subsystemTime.GameTime;
						m_firearmShotsSinceReload++;
						if (FirearmShouldReload(firearmDef))
						{
							m_isCustomAiming = false;
							m_hasCompletedInitialAim = false;
							StartFirearmReloading();
							ResetModelRotation();
						}
						else
						{
							m_hasCompletedInitialAim = true;
						}
					}
					else
					{
						// Automaticas y resto: sostener InProgress, el subsystem dispara con FireInterval. Sin Fire() manual.
						float aimTimeAuto = FirearmGetAimTimeForDef(firearmDef);
						if (m_customAimTimer < aimTimeAuto) return;
						m_componentMiner.Aim(aimRayWeapon, AimState.InProgress);
						UpdateWeaponRotation(aimRayWeapon);
						m_hasCompletedInitialAim = true;
						if (FirearmShouldReload(firearmDef))
						{
							m_isCustomAiming = false;
							m_hasCompletedInitialAim = false;
							StartFirearmReloading();
							ResetModelRotation();
						}
					}
				}
				else
				{
					// Lógica original para armas primitivas (mosquete, ballesta, etc.)
					if (m_customAimTimer < aimTimeWeapon)
						return;

					BulletBlock.BulletType? musketBulletBeforeFire = null;
					if (m_customWeaponContents == MusketBlock.Index)
					{
						int data = Terrain.ExtractData(m_componentMiner.Inventory.GetSlotValue(m_componentMiner.Inventory.ActiveSlotIndex));
						musketBulletBeforeFire = MusketBlock.GetBulletType(data);
					}

					m_componentMiner.Aim(aimRayWeapon, AimState.Completed);
					m_cooldownTimer = GetCooldown(m_customWeaponContents);

					if (m_customWeaponContents == FlameThrowerBlock.Index)
					{
						m_customAimTimer = 0f;
					}
					else
					{
						m_isCustomAiming = false;
					}

					if (musketBulletBeforeFire != null && m_random.Float(0f, 1f) < 0.05f)
					{
						FireMusketExtraShots(aimRayWeapon, musketBulletBeforeFire.Value);
					}

					if (m_customWeaponContents == CrossbowBlock.Index || m_customWeaponContents == BowBlock.Index)
					{
						SubsystemProjectiles subsystemProjectiles = Project.FindSubsystem<SubsystemProjectiles>(true);
						foreach (Projectile p in subsystemProjectiles.Projectiles)
						{
							if (p != null && Terrain.ExtractContents(p.Value) == ArrowBlock.Index)
							{
								p.ProjectileStoppedAction = ProjectileStoppedAction.Disappear;
							}
						}
						if (m_customWeaponContents == BowBlock.Index)
							EnsureBowEquipped();
						else
							EnsureCrossbowEquipped();
					}
					else if (m_customWeaponContents == SlingshotBlock.Index)
					{
						EnsureSlingshotEquipped();
					}
					else if (m_customWeaponContents == MusketBlock.Index)
					{
						EnsureMusketEquipped();
					}
					else if (m_customWeaponContents == RepeatCrossbowBlock.Index)
					{
						EnsureRepeatCrossbowEquipped();
					}
					else if (m_customWeaponContents == FlameThrowerBlock.Index)
					{
						EnsureFlameThrowerEquipped();
					}
					else if (m_customWeaponContents == DoubleMusketBlock.Index)
					{
						EnsureDoubleMusketEquipped();
					}
					else if (m_customWeaponContents == CannonBlock.Index)
					{
						EnsureCannonEquipped();
					}

					ResetModelRotation();
				}
				return;
			}

			// Manejar apuntado normal (comportamiento original)
			if (m_isAiming)
			{
				// Obtener el contenido actual del slot activo
				int activeSlot = m_componentMiner.Inventory.ActiveSlotIndex;
				int slotValue = m_componentMiner.Inventory.GetSlotValue(activeSlot);
				int currentContents = Terrain.ExtractContents(slotValue);

				// Verificar que sea un arma a distancia válida (mosquete, ballesta, arco, lanzallamas, etc.)
				bool isValidRangedWeapon = (currentContents == MusketBlock.Index ||
			currentContents == CrossbowBlock.Index ||
			currentContents == BowBlock.Index ||
			currentContents == SlingshotBlock.Index ||
			currentContents == CannonBlock.Index ||
			currentContents == RepeatCrossbowBlock.Index ||
			currentContents == FlameThrowerBlock.Index ||
			currentContents == DoubleMusketBlock.Index ||
			FirearmIsFirearm(currentContents) ||
			IsThrowable(currentContents));

				if (!isValidRangedWeapon)
				{
					CancelAiming();
					return;
				}
				bool hasLineOfSight = true;
				int activeContents = Terrain.ExtractContents(m_componentMiner.Inventory.GetSlotValue(m_componentMiner.Inventory.ActiveSlotIndex));
				if (IsThrowable(activeContents))
				{
					hasLineOfSight = HasLineOfSightToTarget();
				}

				if (!hasTarget || (IsThrowable(activeContents) && !hasLineOfSight))
				{
					CancelAiming();

					if (IsThrowable(activeContents) && !hasLineOfSight && !m_isFlanking)
					{
						StartFlanking(m_componentChase.Target.ComponentBody.Position);
					}
					return;
				}
				else
				{
					if (m_isFlanking) StopFlanking();
				}

				// CORRECCIÓN: Verificar distancia para lanzables durante el apuntado
				if (IsThrowable(activeContents))
				{
					if (distance < ThrowableAttackRange.X || distance > ThrowableAttackRange.Y)
					{
						CancelAiming();
						return;
					}
				}

				if (distance <= RangedAttackRange.X && SwitchToMeleeWeapon())
				{
					CancelAiming();
					return;
				}

				if (!TryCalculateAimRay(out Ray3 aimRay))
				{
					CancelAiming();
					return;
				}

				if (IsThrowable(activeContents))
				{
					StopMovement();
				}

				// Manejo especial para armas de fuego
				if (FirearmTryGetDef(activeContents, out FirearmDef firearmDef))
				{
					// Animacion manual SE CONSERVA TAL CUAL: especiales no levantan el brazo, normales si.
					// Se aplica antes Y despues de miner.Aim, igual que las primitivas en custom.
					FirearmApplyNormalAimAnimation(activeContents);
					m_firearmCurrentDef = firearmDef;
					m_firearmHasDef = true;
					if (FirearmIsCompletedFiringWeapon(firearmDef))
					{
						// Sniper / Izh / Revolver: sostener InProgress + Completed, como el mosquete.
						m_componentMiner.Aim(aimRay, AimState.InProgress);
						FirearmApplyNormalAimAnimation(activeContents);
						float aimTimeCompleted = FirearmGetAimTimeForDef(firearmDef);
						if (m_aimTimer < aimTimeCompleted)
						{
							m_aimTimer += dt;
							return;
						}
						if (m_hasCompletedInitialAim && (m_subsystemTime.GameTime - m_lastFirearmShotTime) < firearmDef.FireInterval) return;
						m_componentMiner.Aim(aimRay, AimState.Completed);
						FirearmApplyNormalAimAnimation(activeContents);
						m_lastFirearmShotTime = m_subsystemTime.GameTime;
						m_firearmShotsSinceReload++;
						if (FirearmShouldReload(firearmDef))
						{
							m_isAiming = false;
							m_hasCompletedInitialAim = false;
							StartFirearmReloading();
							ResetModelRotation();
						}
						else
						{
							m_hasCompletedInitialAim = true;
							m_aimTimer = aimTimeCompleted;
						}
					}
					else
					{
						// Automaticas y resto: sostener InProgress, el subsystem dispara. Sin Fire() manual.
						float aimTimeAuto = FirearmGetAimTimeForDef(firearmDef);
						if (m_aimTimer < aimTimeAuto)
						{
							m_aimTimer += dt;
							return;
						}
						m_componentMiner.Aim(aimRay, AimState.InProgress);
						FirearmApplyNormalAimAnimation(activeContents);
						m_hasCompletedInitialAim = true;
						m_aimTimer = aimTimeAuto;
						if (FirearmShouldReload(firearmDef))
						{
							m_isAiming = false;
							m_hasCompletedInitialAim = false;
							StartFirearmReloading();
							ResetModelRotation();
						}
					}
					return;
				}

				// Para el resto de armas (comportamiento original)
				float aimTimeForWeapon = GetAimTime(activeContents);
				m_aimTimer += dt;

				if (m_aimTimer < aimTimeForWeapon)
				{
					m_componentMiner.Aim(aimRay, AimState.InProgress);
				}
				else
				{
					// Capturar la munición del mosquete antes de disparar
					BulletBlock.BulletType? musketBulletBeforeFire = null;
					if (activeContents == MusketBlock.Index)
					{
						int data = Terrain.ExtractData(m_componentMiner.Inventory.GetSlotValue(m_componentMiner.Inventory.ActiveSlotIndex));
						musketBulletBeforeFire = MusketBlock.GetBulletType(data);
					}

					m_componentMiner.Aim(aimRay, AimState.Completed);
					m_cooldownTimer = GetCooldown(activeContents);

					if (activeContents == FlameThrowerBlock.Index)
					{
						m_aimTimer = 0f;
					}
					else
					{
						m_isAiming = false;
					}

					// Probabilidad del 5% de triple disparo para el mosquete
					if (musketBulletBeforeFire != null && m_random.Float(0f, 1f) < 0.05f)
					{
						FireMusketExtraShots(aimRay, musketBulletBeforeFire.Value);
					}

					if (activeContents == CrossbowBlock.Index || activeContents == BowBlock.Index)
					{
						SubsystemProjectiles subsystemProjectiles = Project.FindSubsystem<SubsystemProjectiles>(true);
						foreach (Projectile p in subsystemProjectiles.Projectiles)
						{
							if (p != null && Terrain.ExtractContents(p.Value) == ArrowBlock.Index)
							{
								p.ProjectileStoppedAction = ProjectileStoppedAction.Disappear;
							}
						}
						if (activeContents == BowBlock.Index)
							EnsureBowEquipped();
						else
							EnsureCrossbowEquipped();
					}
					else if (activeContents == SlingshotBlock.Index)
					{
						EnsureSlingshotEquipped();
					}
					else if (activeContents == MusketBlock.Index)
					{
						EnsureMusketEquipped();
					}
					else if (activeContents == RepeatCrossbowBlock.Index)
					{
						EnsureRepeatCrossbowEquipped();
					}
					else if (activeContents == FlameThrowerBlock.Index)
					{
						EnsureFlameThrowerEquipped();
					}
					else if (activeContents == DoubleMusketBlock.Index)
					{
						EnsureDoubleMusketEquipped();
					}
					else if (activeContents == CannonBlock.Index)
					{
						EnsureCannonEquipped();
					}
				}
			}
			else
			{
				if (m_cooldownTimer > 0f)
				{
					m_cooldownTimer -= dt;
					return;
				}

				if (!hasTarget)
				{
					// CAMBIADO: Usar StopMountCompletely
					if (m_componentRider != null && m_componentRider.Mount != null)
					{
						StopMountCompletely();
					}
					return;
				}

				if (distance <= RangedAttackRange.X)
				{
					if (SwitchToMeleeWeapon())
						return;
				}

				// *** PRIORIDAD MODIFICADA: LANZABLES PRIMERO ***
				// 1. Lanzables (primera prioridad) - CON VERIFICACIÓN DE VISIBILIDAD
				if (distance >= ThrowableAttackRange.X && distance <= ThrowableAttackRange.Y && HasThrowableInInventory() && HasLineOfSightToTarget())
				{
					if (EnsureThrowableEquipped())
					{
						m_isAiming = true;
						m_aimTimer = 0f;
						m_hasCompletedInitialAim = false;
						m_componentMiner.Aim(CalculateAimRay(), AimState.InProgress);
						return;
					}
				}

				// 2. Armas de fuego modernas (sin verificación de visibilidad)
				if (HasFirearmInInventory() && EnsureFirearmEquipped())
				{
					int activeContents = Terrain.ExtractContents(m_componentMiner.Inventory.GetSlotValue(m_componentMiner.Inventory.ActiveSlotIndex));
					// Siempre usar apuntado personalizado (sin Miner.Aim) para armas de fuego
					StartCustomAiming(activeContents);
					return;
				}

				// 3. Ballesta repetidora (sin verificación de visibilidad)
				if (HasRepeatCrossbowInInventory() && EnsureRepeatCrossbowEquipped())
				{
					if (IsSpecialNoRaiseCreature())
					{
						StartCustomAiming(RepeatCrossbowBlock.Index);
						return;
					}
					else
					{
						m_isAiming = true;
						m_aimTimer = 0f;
						m_componentMiner.Aim(CalculateAimRay(), AimState.InProgress);
						return;
					}
				}

				// 4. Lanzallamas (sin verificación de visibilidad)
				if (HasFlameThrowerInInventory() && EnsureFlameThrowerEquipped())
				{
					if (IsSpecialNoRaiseCreature())
					{
						StartCustomAiming(FlameThrowerBlock.Index);
						return;
					}
					else
					{
						m_isAiming = true;
						m_aimTimer = GetAimTime(FlameThrowerBlock.Index);
						m_componentMiner.Aim(CalculateAimRay(), AimState.InProgress);
						return;
					}
				}

				// 5. Mosquete de doble cañón (sin verificación de visibilidad)
				if (HasDoubleMusketInInventory() && EnsureDoubleMusketEquipped())
				{
					if (IsSpecialNoRaiseCreature())
					{
						StartCustomAiming(DoubleMusketBlock.Index);
						return;
					}
					else
					{
						m_isAiming = true;
						m_aimTimer = 0f;
						m_componentMiner.Aim(CalculateAimRay(), AimState.InProgress);
						return;
					}
				}

				// 6. Cañón (sin verificación de visibilidad) – apuntado con miner.Aim
				if (HasCannonInInventory() && EnsureCannonEquipped())
				{
					m_isAiming = true;
					m_aimTimer = 0f;
					m_componentMiner.Aim(CalculateAimRay(), AimState.InProgress);
					return;
				}

				// Para criaturas especiales: ballesta, arco, mosquete doble, mosquete con apuntado personalizado
				if (IsSpecialNoRaiseCreature())
				{
					if (HasCrossbowInInventory() && EnsureCrossbowEquipped())
					{
						StartCustomAiming(CrossbowBlock.Index);
						return;
					}
					if (HasBowInInventory() && EnsureBowEquipped())
					{
						StartCustomAiming(BowBlock.Index);
						return;
					}
					if (HasSlingshotInInventory() && EnsureSlingshotEquipped())
					{
						StartCustomAiming(SlingshotBlock.Index);
						return;
					}
					if (HasDoubleMusketInInventory() && EnsureDoubleMusketEquipped())
					{
						StartCustomAiming(DoubleMusketBlock.Index);
						return;
					}
					if (EnsureMusketEquipped())
					{
						StartCustomAiming(MusketBlock.Index);
						return;
					}
				}
				else
				{
					if (HasCrossbowInInventory())
					{
						if (EnsureCrossbowEquipped())
						{
							m_isAiming = true;
							m_aimTimer = 0f;
							m_componentMiner.Aim(CalculateAimRay(), AimState.InProgress);
							return;
						}
					}
					if (HasBowInInventory())
					{
						if (EnsureBowEquipped())
						{
							m_isAiming = true;
							m_aimTimer = 0f;
							m_componentMiner.Aim(CalculateAimRay(), AimState.InProgress);
							return;
						}
					}
					if (HasSlingshotInInventory() && EnsureSlingshotEquipped())
					{
						m_isAiming = true;
						m_aimTimer = 0f;
						m_componentMiner.Aim(CalculateAimRay(), AimState.InProgress);
						return;
					}
					if (HasDoubleMusketInInventory() && EnsureDoubleMusketEquipped())
					{
						m_isAiming = true;
						m_aimTimer = 0f;
						m_componentMiner.Aim(CalculateAimRay(), AimState.InProgress);
						return;
					}
					if (EnsureMusketEquipped())
					{
						m_isAiming = true;
						m_aimTimer = 0f;
						m_componentMiner.Aim(CalculateAimRay(), AimState.InProgress);
					}
				}
			}
		}

		private void StartFirearmReloading()
		{
			// Cancelar miner.Aim como el shooter, para que el subsystem resetee la pose.
			// La pose especial de las zombis se re-aplica sola al volver a apuntar con UpdateWeaponRotation / FirearmApplyNormalAimAnimation.
			FirearmCancelAim();
			m_isFirearmReloading = true;
			// Tiempo de recarga del def (todos 1f), si no hay def, 1.0f.
			FirearmDef reloadDef;
			if (!m_firearmHasDef && m_componentMiner != null && m_componentMiner.Inventory != null)
			{
				int c = Terrain.ExtractContents(m_componentMiner.Inventory.GetSlotValue(m_componentMiner.Inventory.ActiveSlotIndex));
				if (FirearmTryGetDef(c, out reloadDef))
				{
					m_firearmCurrentDef = reloadDef;
					m_firearmHasDef = true;
				}
			}
			m_firearmReloadTimer = m_firearmHasDef ? m_firearmCurrentDef.ReloadTimeMultiplier : 1.0f;
			m_isAiming = false;
			m_isCustomAiming = false;
			m_hasCompletedInitialAim = false;
			// Particulas de inicio de recarga
			if (m_subsystemParticles != null && m_subsystemTerrain != null)
			{
				try
				{
					Vector3 basePosition = m_componentCreature.ComponentBody.Position + new Vector3(0f, 1f, 0f);
					KillParticleSystem reloadParticles = new KillParticleSystem(m_subsystemTerrain, basePosition, 0.5f);
					m_subsystemParticles.AddParticleSystem(reloadParticles, false);
					for (int i = 0; i < 3; i++)
					{
						Vector3 offset = new Vector3(m_random.Float(-0.2f, 0.2f), m_random.Float(0.1f, 0.4f), m_random.Float(-0.2f, 0.2f));
						KillParticleSystem additionalParticles = new KillParticleSystem(m_subsystemTerrain, basePosition + offset, 0.5f);
						m_subsystemParticles.AddParticleSystem(additionalParticles, false);
					}
				}
				catch (Exception)
				{
				}
			}
			m_subsystemAudio.PlaySound("Audio/Armas/reload", 0.8f, 0f, m_componentCreature.ComponentCreatureModel.EyePosition, 10f, true);
			ResetModelRotation();
		}
		private void StartCustomAiming(int weaponContents)
		{
			m_isCustomAiming = true;
			m_customWeaponContents = weaponContents;

			// Para el lanzallamas, el primer disparo es inmediato
			if (weaponContents == FlameThrowerBlock.Index)
			{
				m_customAimTimer = GetAimTime(weaponContents);
			}
			else
			{
				m_customAimTimer = 0f;
			}

			// No forzar AimHandAngleOrder a 0 aquí, lo hará UpdateWeaponRotation
		}

		private void StopCustomAiming()
		{
			if (m_isCustomAiming)
			{
				// Armas de fuego AHORA usan miner.Aim (InProgress / Completed), asi que hay que cancelarlo.
				// Antes no se cancelaba porque disparaban a mano. Sin este Cancel, el subsystem queda apuntando.
				if (FirearmIsFirearm(m_customWeaponContents))
				{
					FirearmCancelAim();
				}
				else if (TryCalculateAimRay(out Ray3 aimRay))
				{
					m_componentMiner.Aim(aimRay, AimState.Cancelled);
				}
				ResetModelRotation();
				m_isCustomAiming = false;
				m_customAimTimer = 0f;
			}
		}

		private void ResetModelRotation()
		{
			ComponentCreatureModel model = m_componentCreature.ComponentCreatureModel;
			if (model != null)
			{
				model.InHandItemRotationOrder = Vector3.Zero;
				model.InHandItemOffsetOrder = Vector3.Zero;
				model.AimHandAngleOrder = 0f;
			}
		}


		private void UpdateWeaponRotation(Ray3 aimRay)
		{
			ComponentCreatureModel model = m_componentCreature.ComponentCreatureModel;
			if (model == null) return;

			if (m_customWeaponContents == CannonBlock.Index)
			{
				if (IsSpecialNoRaiseCreature())
				{
					// Special creatures: no arm raise, just weapon rotation
					model.AimHandAngleOrder = 0f;
					model.InHandItemOffsetOrder = new Vector3(-0.1f, -0.15f, 0.25f);
					model.InHandItemRotationOrder = BaseWeaponRotations[CannonBlock.Index];
				}
				else
				{
					// Normal creatures: full arm raise (simulate Miner.Aim)
					model.AimHandAngleOrder = 1.4f;
					model.InHandItemOffsetOrder = new Vector3(-0.08f, -0.08f, 0.07f);
					model.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);
				}
			}
			else
			{
				// Para las otras armas en apuntado personalizado
				model.AimHandAngleOrder = 0f; // Nunca levantan el brazo

				// Rotación y offset según el tipo de arma
				if (BaseWeaponRotations.TryGetValue(m_customWeaponContents, out Vector3 baseRot))
				{
					model.InHandItemRotationOrder = baseRot;

					// Arco y Slingshot: offset centrado
					if (m_customWeaponContents == BowBlock.Index ||
						m_customWeaponContents == SlingshotBlock.Index)
					{
						model.InHandItemOffsetOrder = Vector3.Zero;
					}
					else
					{
						model.InHandItemOffsetOrder = new Vector3(-0.08f, -0.1f, 0.07f);
					}
				}
				else if (FirearmTryGetDef(m_customWeaponContents, out FirearmDef firearmDef))
				{
					// Armas de fuego: animacion manual. SE CONSERVA: especiales no levantan el brazo.
					if (IsSpecialNoRaiseCreature())
					{
						model.AimHandAngleOrder = 0f;
						model.InHandItemOffsetOrder = new Vector3(-0.1f, -0.15f, 0.25f);
						model.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);
					}
					else
					{
						// Criaturas normales: levantan el brazo
						if (firearmDef.WeaponBlockName == "SniperBlock")
						{
							model.AimHandAngleOrder = 1.2f;
							model.InHandItemOffsetOrder = new Vector3(-0.1f, -0.06f, 0.08f);
							model.InHandItemRotationOrder = new Vector3(-1.5f, 0f, 0f);
						}
						else
						{
							model.AimHandAngleOrder = 1.4f;
							model.InHandItemOffsetOrder = new Vector3(-0.08f, -0.08f, 0.07f);
							model.InHandItemRotationOrder = new Vector3(-1.7f, 0f, 0f);
						}
					}
				}
			}

			// Forzar que la criatura mire al objetivo
			if (m_componentChase != null && m_componentChase.Target != null)
			{
				model.LookAtOrder = m_componentChase.Target.ComponentCreatureModel.EyePosition;
				model.LookRandomOrder = false;
			}
		}

		private float GetAimTime(int contents)
		{
			if (FirearmTryGetDef(contents, out FirearmDef firearmDef))
				return FirearmGetAimTimeForDef(firearmDef);
			if (contents == CrossbowBlock.Index) return CrossbowAimTime;
			if (contents == BowBlock.Index) return BowAimTime;
			if (contents == SlingshotBlock.Index) return SlingshotAimTime;
			if (IsThrowable(contents)) return ThrowableAimTime;
			if (contents == CannonBlock.Index) return CannonAimTime;
			if (contents == RepeatCrossbowBlock.Index) return RepeatCrossbowAimTime;
			if (contents == FlameThrowerBlock.Index) return FlameThrowerAimTime;
			if (contents == DoubleMusketBlock.Index) return DoubleMusketAimTime;
			return MusketAimTime;
		}

		private float GetCooldown(int contents)
		{
			if (FirearmTryGetDef(contents, out FirearmDef firearmDef))
				return firearmDef.FireInterval;
			if (contents == CrossbowBlock.Index) return CrossbowCooldown;
			if (contents == BowBlock.Index) return BowCooldown;
			if (contents == SlingshotBlock.Index) return SlingshotCooldown;
			if (IsThrowable(contents)) return ThrowableCooldown;
			if (contents == CannonBlock.Index) return CannonCooldown;
			if (contents == RepeatCrossbowBlock.Index) return RepeatCrossbowCooldown;
			if (contents == FlameThrowerBlock.Index) return FlameThrowerCooldown;
			if (contents == DoubleMusketBlock.Index) return DoubleMusketCooldown;
			return MusketCooldown;
		}
		private bool IsThrowable(int contents)
		{
			return m_throwableIndices.Contains(contents);
		}

		private float GetTargetDistance()
		{
			if (m_componentChase == null || m_componentChase.Target == null)
				return float.MaxValue;
			return Vector3.Distance(
				m_componentCreature.ComponentBody.Position,
				m_componentChase.Target.ComponentBody.Position);
		}

		private bool IsTargetValidForRangedAttack()
		{
			if (m_componentChase == null || m_componentChase.Target == null)
				return false;
			return m_componentChase.Target.ComponentHealth.Health > 0f;
		}

		// Nuevo método seguro para calcular el rayo de apuntado
		private bool TryCalculateAimRay(out Ray3 ray)
		{
			ray = default;
			if (m_componentCreature == null || m_componentCreature.ComponentCreatureModel == null)
				return false;
			if (m_componentChase == null || m_componentChase.Target == null || m_componentChase.Target.ComponentCreatureModel == null)
				return false;

			Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
			Vector3 targetEye = m_componentChase.Target.ComponentCreatureModel.EyePosition;
			Vector3 direction = Vector3.Normalize(targetEye - eyePos);
			ray = new Ray3(eyePos, direction);
			return true;
		}

		// Método original se mantiene por compatibilidad, pero ahora delega en TryCalculateAimRay
		private Ray3 CalculateAimRay()
		{
			if (!TryCalculateAimRay(out Ray3 ray))
			{
				// Si no se puede calcular, devolvemos un rayo por defecto (evita null, aunque no debería usarse)
				return new Ray3(m_componentCreature.ComponentCreatureModel.EyePosition, Vector3.UnitZ);
			}
			return ray;
		}

		private void StopMovement()
		{
			m_componentPathfinding?.Stop();
		}

		private bool SwitchToMeleeWeapon()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;

			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				int contents = Terrain.ExtractContents(slotValue);
				if (slotValue != 0 &&
	contents != MusketBlock.Index &&
	contents != CrossbowBlock.Index &&
	contents != BowBlock.Index &&
	contents != CannonBlock.Index &&
	contents != RepeatCrossbowBlock.Index &&
	contents != FlameThrowerBlock.Index &&
	contents != DoubleMusketBlock.Index &&
	contents != SlingshotBlock.Index &&
	!IsThrowable(contents) &&
	!FirearmIsFirearm(contents))
				{
					inventory.ActiveSlotIndex = i;
					return true;
				}
			}
			return false;
		}

		// ========== LANZABLES ==========
		private bool HasThrowableInInventory()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (slotValue != 0 && IsThrowable(Terrain.ExtractContents(slotValue)))
					return true;
			}
			return false;
		}

		private bool EnsureThrowableEquipped()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;

			int activeSlot = inventory.ActiveSlotIndex;
			int activeValue = inventory.GetSlotValue(activeSlot);
			if (activeValue != 0 && IsThrowable(Terrain.ExtractContents(activeValue)))
				return true;

			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (slotValue != 0 && IsThrowable(Terrain.ExtractContents(slotValue)))
				{
					inventory.ActiveSlotIndex = i;
					return true;
				}
			}
			return false;
		}

		// ========== ARMAS DE FUEGO MODERNAS ==========
		private bool HasFirearmInInventory()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int value = inventory.GetSlotValue(i);
				if (value != 0 && FirearmIsFirearm(Terrain.ExtractContents(value)))
					return true;
			}
			return false;
		}

		private bool EnsureFirearmEquipped()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;
			int activeSlot = inventory.ActiveSlotIndex;
			int activeValue = inventory.GetSlotValue(activeSlot);
			if (activeValue != 0 && FirearmIsFirearm(Terrain.ExtractContents(activeValue)))
				return true;

			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int value = inventory.GetSlotValue(i);
				if (value != 0 && FirearmIsFirearm(Terrain.ExtractContents(value)))
				{
					inventory.ActiveSlotIndex = i;
					return true;
				}
			}
			return false;
		}

		// Disparo manual ELIMINADO: el subsystem dispara con miner.Aim InProgress / Completed, como el mosquete.
		// Quedaban particulas / ruido / retroceso manuales que duplicaban lo del subsystem.

		// ========== MOSQUETE ==========
		private bool EnsureMusketEquipped()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;

			int activeSlot = inventory.ActiveSlotIndex;
			int activeValue = inventory.GetSlotValue(activeSlot);
			int musketIndex = MusketBlock.Index;

			if (Terrain.ExtractContents(activeValue) == musketIndex)
			{
				int data = Terrain.ExtractData(activeValue);
				MusketBlock.LoadState loadState = MusketBlock.GetLoadState(data);
				if (loadState != MusketBlock.LoadState.Loaded)
				{
					BulletBlock.BulletType randomBullet = (BulletBlock.BulletType)m_random.Int(0, 2);
					int newData = MusketBlock.SetLoadState(data, MusketBlock.LoadState.Loaded);
					newData = MusketBlock.SetBulletType(newData, randomBullet);
					int newValue = Terrain.MakeBlockValue(musketIndex, 0, newData);
					inventory.RemoveSlotItems(activeSlot, 1);
					inventory.AddSlotItems(activeSlot, newValue, 1);
				}
				return true;
			}

			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == musketIndex)
				{
					inventory.ActiveSlotIndex = i;
					return EnsureMusketEquipped();
				}
			}
			return false;
		}

		// ========== BALLESTA ==========
		private bool HasCrossbowInInventory()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;
			for (int i = 0; i < inventory.SlotsCount; i++)
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == CrossbowBlock.Index) return true;
			return false;
		}

		private bool EnsureCrossbowEquipped()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;

			int activeSlot = inventory.ActiveSlotIndex;
			int activeValue = inventory.GetSlotValue(activeSlot);
			int crossbowIndex = CrossbowBlock.Index;

			float distanceToTarget = GetTargetDistance();
			List<ArrowBlock.ArrowType> boltTypesList = new List<ArrowBlock.ArrowType>
			{
				ArrowBlock.ArrowType.IronBolt,
				ArrowBlock.ArrowType.DiamondBolt
			};
			if (distanceToTarget >= ExplosiveSafeRange.X)
			{
				boltTypesList.Add(ArrowBlock.ArrowType.ExplosiveBolt);
			}
			ArrowBlock.ArrowType[] boltTypes = boltTypesList.ToArray();

			if (Terrain.ExtractContents(activeValue) == crossbowIndex)
			{
				int data = Terrain.ExtractData(activeValue);
				if (CrossbowBlock.GetDraw(data) != 15 || CrossbowBlock.GetArrowType(data) == null)
				{
					ArrowBlock.ArrowType randomBolt = boltTypes[m_random.Int(0, boltTypes.Length)];
					int newData = CrossbowBlock.SetDraw(data, 15);
					newData = CrossbowBlock.SetArrowType(newData, randomBolt);
					int newValue = Terrain.MakeBlockValue(crossbowIndex, 0, newData);
					inventory.RemoveSlotItems(activeSlot, 1);
					inventory.AddSlotItems(activeSlot, newValue, 1);
				}
				return true;
			}

			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == crossbowIndex)
				{
					inventory.ActiveSlotIndex = i;
					return EnsureCrossbowEquipped();
				}
			}
			return false;
		}

		// ========== ARCO ==========
		private bool HasBowInInventory()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;
			for (int i = 0; i < inventory.SlotsCount; i++)
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == BowBlock.Index) return true;
			return false;
		}

		private bool EnsureBowEquipped()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;

			int activeSlot = inventory.ActiveSlotIndex;
			int activeValue = inventory.GetSlotValue(activeSlot);
			int bowIndex = BowBlock.Index;

			ArrowBlock.ArrowType[] arrowTypes = {
				ArrowBlock.ArrowType.WoodenArrow,
				ArrowBlock.ArrowType.StoneArrow,
				ArrowBlock.ArrowType.CopperArrow,
				ArrowBlock.ArrowType.IronArrow,
				ArrowBlock.ArrowType.DiamondArrow,
				ArrowBlock.ArrowType.FireArrow
			};

			if (Terrain.ExtractContents(activeValue) == bowIndex)
			{
				int data = Terrain.ExtractData(activeValue);
				if (BowBlock.GetDraw(data) != 15 || BowBlock.GetArrowType(data) == null)
				{
					ArrowBlock.ArrowType randomArrow = arrowTypes[m_random.Int(0, arrowTypes.Length)];
					int newData = BowBlock.SetDraw(data, 15);
					newData = BowBlock.SetArrowType(newData, randomArrow);
					int newValue = Terrain.MakeBlockValue(bowIndex, 0, newData);
					inventory.RemoveSlotItems(activeSlot, 1);
					inventory.AddSlotItems(activeSlot, newValue, 1);
				}
				return true;
			}

			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == bowIndex)
				{
					inventory.ActiveSlotIndex = i;
					return EnsureBowEquipped();
				}
			}
			return false;
		}

		// ========== BALLESTA REPETIDORA ==========
		private bool HasRepeatCrossbowInInventory()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;
			for (int i = 0; i < inventory.SlotsCount; i++)
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == RepeatCrossbowBlock.Index) return true;
			return false;
		}

		private bool EnsureRepeatCrossbowEquipped()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;

			int activeSlot = inventory.ActiveSlotIndex;
			int activeValue = inventory.GetSlotValue(activeSlot);
			int repeatCrossbowIndex = RepeatCrossbowBlock.Index;

			float distanceToTarget = GetTargetDistance();
			List<RepeatArrowBlock.ArrowType> boltTypesList = new List<RepeatArrowBlock.ArrowType>
			{
				RepeatArrowBlock.ArrowType.CopperArrow,
				RepeatArrowBlock.ArrowType.IronArrow,
				RepeatArrowBlock.ArrowType.DiamondArrow,
				RepeatArrowBlock.ArrowType.PoisonArrow,
				RepeatArrowBlock.ArrowType.SeriousPoisonArrow,
				RepeatArrowBlock.ArrowType.FireArrow
			};
			if (distanceToTarget >= ExplosiveSafeRange.X)
			{
				boltTypesList.Add(RepeatArrowBlock.ArrowType.ExplosiveArrow);
			}
			RepeatArrowBlock.ArrowType[] boltTypes = boltTypesList.ToArray();

			if (Terrain.ExtractContents(activeValue) == repeatCrossbowIndex)
			{
				int data = Terrain.ExtractData(activeValue);
				int draw = RepeatCrossbowBlock.GetDraw(data);
				RepeatArrowBlock.ArrowType? arrowType = RepeatCrossbowBlock.GetArrowType(data);
				int loadCount = RepeatCrossbowBlock.GetLoadCount(activeValue);

				if (draw != 15 || arrowType == null)
				{
					RepeatArrowBlock.ArrowType randomBolt = boltTypes[m_random.Int(0, boltTypes.Length)];
					data = RepeatCrossbowBlock.SetDraw(data, 15);
					data = RepeatCrossbowBlock.SetArrowType(data, randomBolt);

					if (loadCount < 1)
					{
						loadCount = 1;
					}

					int newValue = Terrain.MakeBlockValue(repeatCrossbowIndex, loadCount, data);
					inventory.RemoveSlotItems(activeSlot, 1);
					inventory.AddSlotItems(activeSlot, newValue, 1);
				}
				return true;
			}

			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == repeatCrossbowIndex)
				{
					inventory.ActiveSlotIndex = i;
					return EnsureRepeatCrossbowEquipped();
				}
			}
			return false;
		}

		// ========== LANZALLAMAS ==========
		private bool HasFlameThrowerInInventory()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == FlameThrowerBlock.Index)
					return true;
			}
			return false;
		}

		private bool EnsureFlameThrowerEquipped()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;

			int activeSlot = inventory.ActiveSlotIndex;
			int activeValue = inventory.GetSlotValue(activeSlot);
			int flamethrowerIndex = FlameThrowerBlock.Index;

			if (Terrain.ExtractContents(activeValue) == flamethrowerIndex)
			{
				int data = Terrain.ExtractData(activeValue);
				FlameThrowerBlock.LoadState loadState = FlameThrowerBlock.GetLoadState(data);
				int loadCount = FlameThrowerBlock.GetLoadCount(activeValue);
				if (loadState != FlameThrowerBlock.LoadState.Loaded || loadCount <= 0)
				{
					FlameBulletBlock.FlameBulletType randomType = m_random.Bool() ? FlameBulletBlock.FlameBulletType.Poison : FlameBulletBlock.FlameBulletType.Flame;
					int newData = 0;
					newData = FlameThrowerBlock.SetLoadState(newData, FlameThrowerBlock.LoadState.Loaded);
					newData = FlameThrowerBlock.SetBulletType(newData, randomType);
					newData = FlameThrowerBlock.SetSwitchState(newData, false);
					int newValue = Terrain.MakeBlockValue(flamethrowerIndex, 0, newData);
					newValue = FlameThrowerBlock.SetLoadCount(newValue, 15);
					inventory.RemoveSlotItems(activeSlot, 1);
					inventory.AddSlotItems(activeSlot, newValue, 1);
				}
				return true;
			}

			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == flamethrowerIndex)
				{
					inventory.ActiveSlotIndex = i;
					return EnsureFlameThrowerEquipped();
				}
			}
			return false;
		}

		// ========== MOSQUETE DE DOBLE CAÑÓN ==========
		private bool HasDoubleMusketInInventory()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == DoubleMusketBlock.Index)
					return true;
			}
			return false;
		}

		private bool EnsureDoubleMusketEquipped()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;

			int activeSlot = inventory.ActiveSlotIndex;
			int activeValue = inventory.GetSlotValue(activeSlot);
			int doubleMusketIndex = DoubleMusketBlock.Index;

			if (Terrain.ExtractContents(activeValue) == doubleMusketIndex)
			{
				int data = Terrain.ExtractData(activeValue);
				DoubleMusketBlock.LoadState loadState = DoubleMusketBlock.GetLoadState(data);
				int shotsRemaining = DoubleMusketBlock.GetShotsRemaining(data);
				if (loadState != DoubleMusketBlock.LoadState.AntiTanksBullet || shotsRemaining < 2)
				{
					int newData = data;
					newData = DoubleMusketBlock.SetLoadState(newData, DoubleMusketBlock.LoadState.AntiTanksBullet);
					newData = DoubleMusketBlock.SetShotsRemaining(newData, 2);
					newData = DoubleMusketBlock.SetHammerState(newData, false);
					int newValue = Terrain.MakeBlockValue(doubleMusketIndex, 0, newData);
					inventory.RemoveSlotItems(activeSlot, 1);
					inventory.AddSlotItems(activeSlot, newValue, 1);
				}
				return true;
			}

			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == doubleMusketIndex)
				{
					inventory.ActiveSlotIndex = i;
					return EnsureDoubleMusketEquipped();
				}
			}
			return false;
		}

		private void CancelAiming()
		{
			if (m_isAiming)
			{
				// Armas de fuego AHORA usan miner.Aim, asi que siempre hay que cancelarlo (antes sniper/firearm no lo hacian).
				if (TryCalculateAimRay(out Ray3 aimRay))
					m_componentMiner.Aim(aimRay, AimState.Cancelled);
				else
					FirearmCancelAim();
				ResetModelRotation();
				m_isAiming = false;
				m_aimTimer = 0f;
				m_cooldownTimer = 0f;
				m_hasCompletedInitialAim = false;
			}
		}

		private void FireMusketExtraShots(Ray3 aimRay, BulletBlock.BulletType firedType)
		{
			Vector3 eyePos = aimRay.Position;
			Vector3 direction = aimRay.Direction;
			SubsystemProjectiles subsystemProjectiles = Project.FindSubsystem<SubsystemProjectiles>(true);

			List<BulletBlock.BulletType> otherTypes = new List<BulletBlock.BulletType>();
			foreach (BulletBlock.BulletType type in Enum.GetValues(typeof(BulletBlock.BulletType)))
			{
				if (type != firedType)
				{
					otherTypes.Add(type);
				}
			}

			foreach (BulletBlock.BulletType type in otherTypes)
			{
				int bulletData = BulletBlock.SetBulletType(0, type);
				int bulletValue = Terrain.MakeBlockValue(BulletBlock.Index, 0, bulletData);
				subsystemProjectiles.FireProjectile(bulletValue, eyePos, direction * 60f, Vector3.Zero, m_componentCreature);
			}
		}

		private bool HasLineOfSightToTarget()
		{
			if (m_componentChase == null || m_componentChase.Target == null)
				return false;

			Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
			Vector3 targetEye = m_componentChase.Target.ComponentCreatureModel.EyePosition;
			Vector3 toTarget = targetEye - eyePos;
			float distance = toTarget.Length();
			if (distance < 0.1f) return true;
			Vector3 direction = toTarget / distance;

			Vector3 bodyForward = m_componentCreature.ComponentBody.Matrix.Forward;
			float dot = Vector3.Dot(bodyForward, direction);
			float minDot = MathF.Cos(MathUtils.DegToRad(45f));
			if (dot < minDot) return false;

			Func<int, float, bool> terrainFilter = (int value, float dist) =>
			{
				int contents = Terrain.ExtractContents(value);
				Block block = BlocksManager.Blocks[contents];
				return block.IsCollidable_(value);
			};
			TerrainRaycastResult? terrainHit = m_subsystemTerrain.Raycast(
				eyePos, eyePos + direction * distance, false, true, terrainFilter);
			if (terrainHit != null && terrainHit.Value.Distance < distance - 0.1f)
				return false;

			BodyRaycastResult? bodyHit = m_subsystemBodies.Raycast(
				eyePos, eyePos + direction * distance, 0f,
				(ComponentBody body, float dist) =>
				{
					if (body == m_componentCreature.ComponentBody) return false;
					if (body.Entity == m_componentChase.Target.Entity) return false;
					return true;
				});
			if (bodyHit != null && bodyHit.Value.Distance < distance - 0.1f)
				return false;

			return true;
		}

		private void StartFlanking(Vector3 targetPos)
		{
			m_isFlanking = true;
			m_flankTimer = 2.0f;

			Vector3 toTarget = targetPos - m_componentCreature.ComponentBody.Position;
			Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, toTarget));
			float randomSign = m_random.Float(-1f, 1f) > 0 ? 1f : -1f;
			m_flankDirection = right * randomSign;

			CancelAiming();
			// Desactivar chase behavior para que no intervenga
			if (m_componentChase != null)
			{
				m_componentChase.Suppressed = true;
			}

			Vector3 flankTarget = m_componentCreature.ComponentBody.Position + m_flankDirection * 5f;
			m_componentPathfinding.SetDestination(flankTarget, 3f, 1f, 50, false, false, false, null);
		}

		private void StopFlanking()
		{
			m_isFlanking = false;
			m_flankTimer = 0f;
			m_flankDirection = Vector3.Zero;
			m_componentPathfinding.Stop();

			// Reactivar chase behavior
			if (m_componentChase != null)
			{
				m_componentChase.Suppressed = false;
				// Opcional: forzar reevaluación del objetivo si existe
				if (m_componentChase.Target != null && m_componentChase.Target.ComponentHealth.Health > 0f)
				{
					m_componentChase.StopAttack();
					m_componentChase.Attack(m_componentChase.Target, 100f, 10f, false);
				}
			}
		}

		// ========== NUEVO MÉTODO: Detener montura completamente ==========
		private void StopMountCompletely()
		{
			if (m_componentRider == null || m_componentRider.Mount == null) return;

			ComponentMount mountComp = m_componentRider.Mount;
			Entity mountEntity = mountComp.Entity;
			ComponentBody mountBody = mountComp.ComponentBody;

			// Intentar obtener ComponentNewSteedBehavior primero
			ComponentNewSteedBehavior newSteed = mountEntity.FindComponent<ComponentNewSteedBehavior>();
			ComponentSteedBehavior steed = newSteed ?? mountEntity.FindComponent<ComponentSteedBehavior>();

			if (steed != null)
			{
				if (newSteed != null)
				{
					// IMPORTANTE: ComponentNewSteedBehavior oculta los campos m_speedLevel, m_speed, m_turnSpeed
					// de la clase base con sus propios campos. Usamos reflexión para acceder a los
					// campos de la clase DERIVADA, que son los que realmente usa ProcessRidingOrders()
					try
					{
						System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

						System.Reflection.FieldInfo speedLevelField = typeof(ComponentNewSteedBehavior).GetField("m_speedLevel", flags);
						System.Reflection.FieldInfo speedField = typeof(ComponentNewSteedBehavior).GetField("m_speed", flags);
						System.Reflection.FieldInfo turnSpeedField = typeof(ComponentNewSteedBehavior).GetField("m_turnSpeed", flags);

						if (speedLevelField != null) speedLevelField.SetValue(newSteed, 1); // Nivel 1 = velocidad 0
						if (speedField != null) speedField.SetValue(newSteed, 0f);
						if (turnSpeedField != null) turnSpeedField.SetValue(newSteed, 0f);
					}
					catch (Exception)
					{
						// Si la reflexión falla, usar método alternativo
					}

					newSteed.ExternalVerticalInput = 0f;

					// CRÍTICO: Para monturas voladoras, desactivar el vuelo creativo
					// Si no se hace, la montura seguirá flotando sin control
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
					// Para ComponentSteedBehavior base, acceder directamente a sus campos
					steed.m_speedLevel = 1;
					steed.m_speed = 0f;
					steed.m_turnSpeed = 0f;
				}

				steed.SpeedOrder = 0;
				steed.TurnOrder = 0f;
				steed.JumpOrder = 0f;
			}

			// RESPALDO: Forzar la velocidad del cuerpo a cero horizontalmente
			// Esto asegura que la montura se detenga inmediatamente sin importar
			// si la reflexión funcionó o no
			if (mountBody != null)
			{
				Vector3 vel = mountBody.Velocity;
				mountBody.Velocity = new Vector3(0f, vel.Y, 0f); // Mantener Y para caída natural
			}

			// Resetear flag de combate montado
			m_mountedCombatActive = false;
		}

		public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap)
		{
			valuesDictionary.SetValue("CanUseInventory", CanUseInventory);
			valuesDictionary.SetValue("FollowEnabled", FollowEnabled);
			valuesDictionary.SetValue("FollowDistance", FollowDistance);
		}

		public override void Dispose()
		{
			if (m_isAiming) CancelAiming();
			if (m_isCustomAiming) StopCustomAiming();

			// NUEVO: Desuscribir el evento de proyectiles
			SubsystemProjectiles subsystemProjectiles = Project.FindSubsystem<SubsystemProjectiles>(true);
			if (subsystemProjectiles != null)
			{
				subsystemProjectiles.ProjectileAdded -= OnProjectileAdded;
			}

			base.Dispose();
		}

		private bool IsWeaponStillValid(int expectedContents)
		{
			if (m_componentMiner?.Inventory == null)
				return false;

			int activeSlot = m_componentMiner.Inventory.ActiveSlotIndex;
			int slotValue = m_componentMiner.Inventory.GetSlotValue(activeSlot);
			int currentContents = Terrain.ExtractContents(slotValue);

			return currentContents == expectedContents;
		}

		// ========== CAÑON ==========
		private bool HasCannonInInventory()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == CannonBlock.Index)
					return true;
			}
			return false;
		}

		private bool EnsureCannonEquipped()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;

			int activeSlot = inventory.ActiveSlotIndex;
			int activeValue = inventory.GetSlotValue(activeSlot);
			if (Terrain.ExtractContents(activeValue) == CannonBlock.Index)
			{
				EnsureCannonLoaded();
				return true;
			}

			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == CannonBlock.Index)
				{
					inventory.ActiveSlotIndex = i;
					EnsureCannonLoaded();
					return true;
				}
			}
			return false;
		}

		private void EnsureCannonLoaded()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return;
			int slotIndex = inventory.ActiveSlotIndex;
			int slotValue = inventory.GetSlotValue(slotIndex);
			if (slotValue == 0 || Terrain.ExtractContents(slotValue) != CannonBlock.Index) return;
			int data = Terrain.ExtractData(slotValue);
			CannonBlock.LoadState loadState = CannonBlock.GetLoadState(data);
			bool hammerState = CannonBlock.GetHammerState(data);
			if (loadState != CannonBlock.LoadState.Loaded || !hammerState)
			{
				data = CannonBlock.SetLoadState(data, CannonBlock.LoadState.Loaded);
				data = CannonBlock.SetCannonBallType(data, CannonBallBlock.CannonBallType.CannonBall);
				data = CannonBlock.SetHammerState(data, true);
				int newValue = Terrain.MakeBlockValue(CannonBlock.Index, 0, data);
				inventory.RemoveSlotItems(slotIndex, 1);
				inventory.AddSlotItems(slotIndex, newValue, 1);
			}
		}

		// ========== SLINGSHOT ==========
		private bool HasSlingshotInInventory()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;
			for (int i = 0; i < inventory.SlotsCount; i++)
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == SlingshotBlock.Index) return true;
			return false;
		}

		private bool EnsureSlingshotEquipped()
		{
			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return false;

			int activeSlot = inventory.ActiveSlotIndex;
			int activeValue = inventory.GetSlotValue(activeSlot);
			int slingshotIndex = SlingshotBlock.Index;

			if (Terrain.ExtractContents(activeValue) == slingshotIndex)
			{
				int data = Terrain.ExtractData(activeValue);
				if (SlingshotBlock.GetDraw(data) != 15 || SlingshotBlock.GetAmmoType(data) == SlingshotBlock.AmmoType.Empty)
				{
					SlingshotBlock.AmmoType[] ammoTypes = new SlingshotBlock.AmmoType[]
					{
						SlingshotBlock.AmmoType.Stone,
						SlingshotBlock.AmmoType.Snowball,
						SlingshotBlock.AmmoType.BuckshotBall
					};
					SlingshotBlock.AmmoType randomAmmo = ammoTypes[m_random.Int(0, ammoTypes.Length - 1)];

					data = SlingshotBlock.SetAmmoType(data, randomAmmo);
					data = SlingshotBlock.SetDraw(data, 15);
					int newValue = Terrain.MakeBlockValue(slingshotIndex, 0, data);
					inventory.RemoveSlotItems(activeSlot, 1);
					inventory.AddSlotItems(activeSlot, newValue, 1);
				}
				return true;
			}

			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (Terrain.ExtractContents(inventory.GetSlotValue(i)) == slingshotIndex)
				{
					inventory.ActiveSlotIndex = i;
					return EnsureSlingshotEquipped();
				}
			}
			return false;
		}

		private void OnProjectileAdded(Projectile projectile)
		{
			if (projectile.Owner == m_componentCreature)
			{
				int contents = Terrain.ExtractContents(projectile.Value);
				// SOLO ROCA! NO OTRAS MUNICIONES!
				if (contents == StoneChunkBlock.Index)
				{
					projectile.ProjectileStoppedAction = ProjectileStoppedAction.Disappear;
				}
			}
		}

		public void SetFollow(ComponentBody target, float distance)
		{
			if (target == null || target.Entity == null)
			{
				return;
			}
			FollowTarget = target;
			FollowDistance = Math.Clamp(distance, 2f, 50f);
			FollowEnabled = true;
		}

		public void StopFollow()
		{
			FollowEnabled = false;
			FollowTarget = null;
			m_followRetargetTimer = 0f;
			if (m_componentPathfinding != null && m_componentPathfinding.Destination != null)
			{
				m_componentPathfinding.Stop();
			}
		}

		private bool UpdateFollow(float dt)
		{
			if (!FollowEnabled || FollowTarget == null || FollowTarget.Entity == null)
			{
				if (FollowEnabled && (FollowTarget == null || FollowTarget.Entity == null))
				{
					FollowTarget = null;
				}
				return false;
			}

			ComponentCreature targetCreature = FollowTarget.Entity.FindComponent<ComponentCreature>();
			if (targetCreature == null || targetCreature.ComponentHealth.Health <= 0f)
			{
				FollowTarget = null;
				return false;
			}

			// Si está peleando, no interrumpir el combate.
			if (m_componentChase != null && m_componentChase.Target != null && m_componentChase.Target.ComponentHealth.Health > 0f)
			{
				return false;
			}

			if (m_isAiming) CancelAiming();
			if (m_isCustomAiming) StopCustomAiming();
			m_mountedCombatActive = false;

			// Montado: mismo movimiento que usa el silbato.
			if (m_componentRider != null && m_componentRider.Mount != null)
			{
				HandleSummonMountedMovement(dt, FollowTarget.Position);
				return true;
			}

			float distance = Vector3.Distance(m_componentCreature.ComponentBody.Position, FollowTarget.Position);
			if (distance > FollowDistance)
			{
				m_followRetargetTimer -= dt;
				if (m_followRetargetTimer <= 0f || m_componentPathfinding.Destination == null || m_componentPathfinding.IsStuck)
				{
					float speed = MathUtils.Lerp(0.6f, 1f, MathUtils.Saturate(0.25f * (distance - FollowDistance)));
					m_componentPathfinding.SetDestination(new Vector3?(FollowTarget.Position), speed, 1f, 2000, false, true, false, null);
					m_followRetargetTimer = 0.5f;
				}
				return true;
			}

			if (m_componentPathfinding.Destination != null)
			{
				m_componentPathfinding.Stop();
			}
			return true;
		}
	}
}
