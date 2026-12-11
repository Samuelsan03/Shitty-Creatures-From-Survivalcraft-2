using System;
using System.Collections.Generic;
using Engine;
using Engine.Graphics;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentCreatureAI : Component, IUpdateable
	{
		// Configurable fields (not from dictionary)
		public Vector2 RangeOfExplosives = new Vector2(20f, 100f);
		public Vector2 EngagementRange = new Vector2(5f, 100f);
		public Vector2 ThrowableRange = new Vector2(5f, 15f);
		public float MusketAimTime = 1.5f;
		public float MusketCooldown = 0.02f;
		public float DoubleMusketAimTime = 1.5f;
		public float DoubleMusketCooldown = 0.02f;
		public float FlameThrowerAimTime = 1.5f;
		public float FlameThrowerCooldown = 0.01f;
		public float CannonAimTime = 1.5f;
		public float CannonCooldown = 0.02f;
		public float BowAimTime = 1.5f;
		public float BowCooldown = 0.01f;
		public float CrossbowAimTime = 1.5f;
		public float CrossbowCooldown = 0.01f;
		public float RepeatCrossbowAimTime = 1.5f;
		public float RepeatCrossbowCooldown = 0.01f;
		public float SlingshotAimTime = 1.5f;
		public float SlingshotCooldown = 0.01f;
		public float ThrowableAimTime = 1.55f;
		public float ThrowableCooldown = 0.01f;

		// Dictionary parameters
		public bool CanUseInventory = false;
		public bool CanEquipClothing = false;
		public bool CanBeMounted = false;
		public bool CanDestroyBlocks = false;

		private SubsystemSoundMaterials m_subsystemSoundMaterials;
		private float m_blockDestroyTimer = 0f;
		private const float BlockDestroyInterval = 0.35f;

		// Lista de nombres de plantillas de entidades que pueden ser montadas
		private static readonly HashSet<string> MountableCreatureTemplates = new HashSet<string>
		{
			"Horse_Black_Saddled",
			"Horse_Palomino_Saddled",
			"Camel_Saddled",
			"Horse_Chestnut_Saddled",
			"Horse_White_Saddled",
			"Donkey_Saddled",
			"Horse_Bay_Saddled"
		};

		// Componentes y variables de estado para montar
		private SubsystemBodies m_subsystemBodies;
		private ComponentRider m_componentRider;
		private enum MountState { None, Searching, Mounting }
		private MountState m_mountState = MountState.None;
		private float m_mountTimer = 0f;
		private ComponentMount m_targetMount = null;
		private float m_mountSearchCooldown = 0f;
		private const float MountNearDistance = 1.2f;   // Distancia mínima para comenzar a montar

		// Flag para saber si estamos en combate montado (ya montado y controlando la montura)
		private bool m_mountedCombatActive = false;

		SubsystemTime m_subsystemTime;
		SubsystemProjectiles m_subsystemProjectiles;
		SubsystemAudio m_subsystemAudio;
		SubsystemParticles m_subsystemParticles;
		SubsystemTerrain m_subsystemTerrain;

		private ComponentWalkAroundBehavior m_walkAroundBehavior;
		ComponentCreature m_componentCreature;
		ComponentChaseBehavior m_chaseBehavior;
		ComponentMiner m_componentMiner;
		ComponentPathfinding m_componentPathfinding;

		Random m_random = new Random();

		float m_aimTimer;
		bool m_isAiming;
		float m_cooldownTimer;

		int m_pendingClothingValue;
		int m_pendingClothingSlotIndex;
		float m_clothingEquipTimer;

		bool m_isThrowing;
		List<int> m_throwableIndices = new List<int>();

		// Firearm fields - COPIA DE ComponentFirearmsShooters (sin depender de el)

		public Vector2 FirearmMaxShootingDistance = new Vector2(5f, 100f);

		private bool m_firearmIsAiming = false;
		private bool m_firearmIsReloading = false;
		private double m_firearmAimStartTime;
		private double m_firearmReloadStartTime;
		private double m_firearmLastShootTime;
		private double m_firearmLastReloadTime;
		private FirearmDef m_firearmCurrentDef;
		private bool m_firearmHasWeapon = false;
		private int m_firearmShotsSinceReload = 0;
		private bool m_firearmIsMelee = false;
		private double m_firearmLastMeleeAttackTime;
		private ComponentCreatureModel m_firearmModel;
		private ComponentCreatureSounds m_firearmSounds;

		private float m_flankTimer;
		private Vector3 m_flankDirection;
		private bool m_isFlanking;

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


		static readonly ArrowBlock.ArrowType[] s_bowArrowTypes = new ArrowBlock.ArrowType[]
		{
			ArrowBlock.ArrowType.WoodenArrow,
			ArrowBlock.ArrowType.StoneArrow,
			ArrowBlock.ArrowType.IronArrow,
			ArrowBlock.ArrowType.DiamondArrow,
			ArrowBlock.ArrowType.FireArrow,
			ArrowBlock.ArrowType.CopperArrow
		};

		static readonly ArrowBlock.ArrowType[] s_crossbowBoltTypes = new ArrowBlock.ArrowType[]
		{
			ArrowBlock.ArrowType.IronBolt,
			ArrowBlock.ArrowType.DiamondBolt,
			ArrowBlock.ArrowType.ExplosiveBolt
		};

		static readonly RepeatArrowBlock.ArrowType[] s_repeatArrowTypes = new RepeatArrowBlock.ArrowType[]
		{
			RepeatArrowBlock.ArrowType.CopperArrow,
			RepeatArrowBlock.ArrowType.IronArrow,
			RepeatArrowBlock.ArrowType.DiamondArrow,
			RepeatArrowBlock.ArrowType.ExplosiveArrow,
			RepeatArrowBlock.ArrowType.PoisonArrow,
			RepeatArrowBlock.ArrowType.SeriousPoisonArrow,
			RepeatArrowBlock.ArrowType.FireArrow
		};

		static readonly FlameBulletBlock.FlameBulletType[] s_flameBulletTypes = new FlameBulletBlock.FlameBulletType[]
		{
			FlameBulletBlock.FlameBulletType.Flame,
			FlameBulletBlock.FlameBulletType.Poison
		};

		public UpdateOrder UpdateOrder => UpdateOrder.Default;

		public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap)
		{
			valuesDictionary.SetValue("CanUseInventory", CanUseInventory);
		}

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemProjectiles = Project.FindSubsystem<SubsystemProjectiles>(true);
			m_subsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);
			m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
			m_subsystemTerrain = Project.FindSubsystem<SubsystemTerrain>(true);
			m_subsystemBodies = Project.FindSubsystem<SubsystemBodies>(true);   // NUEVO

			m_componentCreature = Entity.FindComponent<ComponentCreature>(true);
			m_walkAroundBehavior = Entity.FindComponent<ComponentWalkAroundBehavior>();
			m_chaseBehavior = Entity.FindComponent<ComponentChaseBehavior>();
			m_componentMiner = Entity.FindComponent<ComponentMiner>(true);
			m_componentPathfinding = Entity.FindComponent<ComponentPathfinding>(true);
			m_componentRider = Entity.FindComponent<ComponentRider>();
			m_firearmModel = Entity.FindComponent<ComponentCreatureModel>(true);
			m_firearmSounds = Entity.FindComponent<ComponentCreatureSounds>(true);
			m_firearmHasWeapon = false;
			m_firearmShotsSinceReload = 0;
			m_firearmIsAiming = false;
			m_firearmIsReloading = false;
			m_firearmIsMelee = false;

			CanUseInventory = valuesDictionary.GetValue<bool>("CanUseInventory");
			CanEquipClothing = valuesDictionary.GetValue<bool>("CanEquipClothing");
			CanBeMounted = valuesDictionary.GetValue<bool>("CanBeMounted");
			CanDestroyBlocks = valuesDictionary.GetValue<bool>("CanDestroyBlocks");

			if (m_componentRider != null && m_componentRider.Mount != null)
			{
				m_mountedCombatActive = true;
				if (m_chaseBehavior != null) m_chaseBehavior.Suppressed = false;
			}

			m_subsystemProjectiles.ProjectileAdded += OnProjectileAdded;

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

		// ========== NUEVO: Lógica de búsqueda y montura ==========
		private ComponentMount FindBestMount(float radius)
		{
			if (m_subsystemBodies == null || m_componentCreature == null)
				return null;

			DynamicArray<ComponentBody> bodies = new DynamicArray<ComponentBody>();
			Vector2 center = new Vector2(m_componentCreature.ComponentBody.Position.X, m_componentCreature.ComponentBody.Position.Z);
			m_subsystemBodies.FindBodiesAroundPoint(center, radius, bodies);

			ComponentMount bestMount = null;
			float bestDistanceSq = radius * radius;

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

				float distSq = Vector3.DistanceSquared(m_componentCreature.ComponentBody.Position, body.Position);
				// SOLO permitir montura si está realmente cerca
				if (distSq < MountNearDistance * MountNearDistance && distSq < bestDistanceSq)
				{
					bestDistanceSq = distSq;
					bestMount = mount;
				}
			}

			return bestMount;
		}

		private void StartMountingAttempt(ComponentMount mount)
		{
			if (mount == null) return;
			m_mountState = MountState.Mounting;
			m_mountTimer = 0.55f;
			m_targetMount = mount;
			CancelAiming(m_componentMiner.Inventory);
			// No suprimimos el chase behavior para que siga teniendo objetivo mientras montamos
			// if (m_chaseBehavior != null) m_chaseBehavior.Suppressed = true;
			m_componentPathfinding.Stop();
		}

		private void CancelMounting()
		{
			m_mountState = MountState.None;
			m_mountTimer = 0f;
			m_targetMount = null;
			m_mountedCombatActive = false;
			if (m_chaseBehavior != null) m_chaseBehavior.Suppressed = false;
		}

		private void UpdateMounting(float dt)
		{
			if (!CanBeMounted || m_componentRider == null) return;
			if (m_componentRider.Mount != null) return;
			if (m_componentCreature.ComponentHealth.Health <= 0f) return;

			// Buscar montura cada 0.2 segundos (más reactivo)
			m_mountSearchCooldown -= dt;
			if (m_mountSearchCooldown <= 0f)
			{
				m_mountSearchCooldown = 0.2f;
				ComponentMount nearestMount = FindNearestMount(4f); // radio de 4 bloques
				if (nearestMount != null)
				{
					m_componentRider.StartMounting(nearestMount);
					m_mountedCombatActive = true;
					if (m_chaseBehavior != null) m_chaseBehavior.Suppressed = false;
					m_componentPathfinding.Stop();
				}
			}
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
					float score = maxDistance - distance; // puntuación = más cerca = mejor
					if (score > bestScore)
					{
						bestScore = score;
						bestMount = mount;
					}
				}
			}

			return bestMount;
		}

		// Puntuación de montura (basada en distancia y orientación)
		private float ScoreMount(ComponentMount mount, float maxDistance)
		{
			Vector3 mountOffsetPos = mount.ComponentBody.Position + Vector3.Transform(mount.MountOffset, mount.ComponentBody.Rotation);
			Vector3 toMount = mountOffsetPos - m_componentCreature.ComponentCreatureModel.EyePosition;

			if (toMount.Length() < maxDistance)
			{
				return maxDistance - toMount.Length();
			}
			return 0f;
		}

		// Nueva función: manejar combate mientras se está montado (control de la montura)
		private void HandleMountedCombat(float dt)
		{
			if (m_componentRider == null || m_componentRider.Mount == null) return;

			// NUEVO: Verificar si el jinete está vivo ANTES de hacer nada
			if (m_componentCreature.ComponentHealth.Health <= 0f)
			{
				StopMountCompletely();
				return;
			}

			ComponentMount mountComp = m_componentRider.Mount;
			Entity mountEntity = mountComp.Entity;
			ComponentSteedBehavior steed = mountEntity.FindComponent<ComponentSteedBehavior>();
			if (steed == null) return;

			ComponentCreature target = m_chaseBehavior?.Target;
			if (target == null || target.ComponentHealth.Health <= 0f)
			{
				// CAMBIADO: Usar StopMountCompletely en vez de solo poner órdenes a 0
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
			steed.TurnOrder = turn;

			float distance = toTarget.Length();
			float desiredSpeed = 0f;

			// Si el ángulo es grande (>30°), frenar para girar en el sitio
			if (MathF.Abs(angleDifference) > 0.5f)
			{
				desiredSpeed = 0f;
			}
			else
			{
				if (distance > EngagementRange.Y)
					desiredSpeed = 1f;
				else if (distance > EngagementRange.X)
					desiredSpeed = 0.66f;
				else
					desiredSpeed = 0.33f;  // CAMBIADO: velocidad baja en vez de 0.5f para mejor control
			}

			steed.SpeedOrder = Math.Sign(desiredSpeed);

			if (m_componentPathfinding != null && m_componentPathfinding.IsStuck && m_random.Float(0f, 1f) < 0.02f)
				steed.JumpOrder = 1f;
			else
				steed.JumpOrder = 0f;
		}
		// ========== FIN NUEVO ==========

		private void StartFlanking(Vector3 targetPos)
		{
			m_isFlanking = true;
			m_flankTimer = 2.0f;

			Vector3 toTarget = targetPos - m_componentCreature.ComponentBody.Position;
			Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, toTarget));
			float randomSign = m_random.Float(-1f, 1f) > 0 ? 1f : -1f;
			m_flankDirection = right * randomSign;

			CancelAiming(m_componentMiner.Inventory);

			// Desactivar el chase behavior para que no interfiera
			if (m_chaseBehavior != null)
			{
				m_chaseBehavior.Suppressed = true;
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

			// Reactivar el chase behavior si todavía hay objetivo
			if (m_chaseBehavior != null)
			{
				m_chaseBehavior.Suppressed = false;
				// Opcional: forzar una reevaluación inmediata del objetivo
				if (m_chaseBehavior.Target != null && m_chaseBehavior.Target.ComponentHealth.Health > 0f)
				{
					m_chaseBehavior.StopAttack();
					m_chaseBehavior.Attack(m_chaseBehavior.Target, 100f, 10f, false);
				}
			}
		}


		void OnProjectileAdded(Projectile projectile)
		{
			if (projectile.Owner == m_componentCreature)
			{
				int contents = Terrain.ExtractContents(projectile.Value);
				if (contents == ArrowBlock.Index || contents == RepeatArrowBlock.Index)
				{
					projectile.ProjectileStoppedAction = ProjectileStoppedAction.Disappear;
				}
				// SOLO ROCA! NO OTRAS MUNICIONES!
				else if (contents == StoneChunkBlock.Index)
				{
					projectile.ProjectileStoppedAction = ProjectileStoppedAction.Disappear;
				}
			}
		}

		bool IsThrowable(int contents)
		{
			return m_throwableIndices.Contains(contents);
		}

		int FindThrowableSlot(IInventory inventory)
		{
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int value = inventory.GetSlotValue(i);
				if (IsThrowable(Terrain.ExtractContents(value)) && inventory.GetSlotCount(i) > 0)
					return i;
			}
			return -1;
		}

		int FindFirearmSlot(IInventory inventory)
		{
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				int contents = Terrain.ExtractContents(slotValue);
				if (FirearmIsFirearm(contents) && inventory.GetSlotCount(i) > 0)
					return i;
			}
			return -1;
		}

		public void Update(float dt)
		{
			// Si la celebración está activa, solo bloquear combate, pero permitir equipar ropa
			bool celebrationActive = AchievementsManager.IsCelebrationActive;

			IInventory inventory = m_componentMiner.Inventory;
			if (inventory == null) return;

			// NUEVO: Si el jinete está muerto, detener todo inmediatamente
			if (m_componentCreature.ComponentHealth.Health <= 0f)
			{
				if (m_mountedCombatActive)
				{
					StopMountCompletely();
				}
				CancelAiming(inventory);
				FirearmStopShooting();
				m_isThrowing = false;
				return;
			}

			if (CanEquipClothing)
			{
				IInventory clothingInv = FindClothingInventory();
				if (clothingInv != null)
				{
					if (m_clothingEquipTimer > 0f)
					{
						m_clothingEquipTimer -= dt;
						if (m_clothingEquipTimer <= 0f)
						{
							clothingInv.ProcessSlotItems(m_pendingClothingSlotIndex, m_pendingClothingValue, 1, 1, out _, out _);
							m_pendingClothingValue = 0;
						}
					}
					else
					{
						for (int i = 0; i < inventory.SlotsCount; i++)
						{
							int slotValue = inventory.GetSlotValue(i);
							if (slotValue != 0)
							{
								Block block = BlocksManager.Blocks[Terrain.ExtractContents(slotValue)];
								ClothingData clothingData = block.GetClothingData(slotValue);
								if (clothingData != null)
								{
									int removed = inventory.RemoveSlotItems(i, 1);
									if (removed > 0)
									{
										ClothingSlot slot = clothingData.Slot;
										int targetSlot = ComponentCreatureClothing.GetClothingSlotIndex(slot);
										m_pendingClothingValue = slotValue;
										m_pendingClothingSlotIndex = targetSlot;
										m_clothingEquipTimer = 0.55f;
										break;
									}
								}
							}
						}
					}
				}
			}

			// NUEVO: Lógica de montura
			if (!celebrationActive)
			{
				UpdateMounting(dt);
				if (m_mountState != MountState.None) return;

				// NUEVO: Verificar salud ANTES de manejar combate montado
				if (m_componentCreature.ComponentHealth.Health <= 0f)
				{
					StopMountCompletely();
					return;
				}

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

			if (!CanUseInventory) return;
			if (m_componentCreature.ComponentHealth.Health <= 0f) return;

			ComponentCreature target = m_chaseBehavior.Target;
			if (target == null || target.ComponentHealth.Health <= 0f)
			{
				CancelAiming(inventory);
				FirearmStopShooting();
				m_isThrowing = false;

				// CAMBIADO: Usar StopMountCompletely
				if (m_componentRider != null && m_componentRider.Mount != null)
				{
					StopMountCompletely();
				}

				return;
			}

			if (m_blockDestroyTimer > 0f)
				m_blockDestroyTimer -= dt;   // NUEVO

			if (m_componentPathfinding.IsStuck)
			{
				if (CanDestroyBlocks)          // NUEVO
					TryDestroyBlocksWhenStuck();

				CancelAiming(inventory);
				m_isThrowing = false;
				return;
			}

			Vector3 creaturePos = m_componentCreature.ComponentBody.Position;
			Vector3 targetPos = target.ComponentBody.BoundingBox.Center();
			float distance = Vector3.Distance(creaturePos, targetPos);

			bool targetInFront = IsTargetInFront(target);
			// SOLO LOS OBJETOS LANZABLES VERIFICAN VISIBILIDAD
			bool targetVisible = targetInFront && IsTargetVisible(target);

			int throwableSlot = FindThrowableSlot(inventory);
			if (throwableSlot >= 0 && distance >= ThrowableRange.X && distance <= ThrowableRange.Y && targetVisible)
			{
				if (inventory.ActiveSlotIndex != throwableSlot)
				{
					CancelAiming(inventory);
					inventory.ActiveSlotIndex = throwableSlot;
					m_cooldownTimer = 0f;
				}

				if (!m_isThrowing)
				{
					m_isThrowing = true;
					m_componentPathfinding.Stop();
				}
				m_componentPathfinding.Stop();

				if (m_cooldownTimer > 0f)
				{
					m_cooldownTimer -= dt;
					if (m_cooldownTimer < 0f) m_cooldownTimer = 0f;
				}

				if (!m_isAiming && m_cooldownTimer <= 0f)
				{
					m_isAiming = true;
					m_aimTimer = 0f;
				}

				if (m_isAiming)
				{
					int currentThrowableContents = Terrain.ExtractContents(inventory.GetSlotValue(inventory.ActiveSlotIndex));

					if (IsThrowable(currentThrowableContents))
					{
						bool hasLineOfSight = targetVisible && IsTargetVisible(target);

						if (!hasLineOfSight)
						{
							CancelAiming(inventory);

							if (!m_isFlanking)
							{
								StartFlanking(target.ComponentBody.Position);
							}
							else
							{
								m_flankTimer -= dt;
								if (m_flankTimer <= 0f)
								{
									StopFlanking();
								}
							}
							return;
						}
						else
						{
							if (m_isFlanking)
							{
								m_flankTimer -= dt;
								if (m_flankTimer <= 0f)
								{
									StopFlanking();
								}
								return;
							}
						}
					}

					m_aimTimer += dt;
					Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
					Vector3 aimDir = m_componentCreature.ComponentCreatureModel.EyeRotation.GetForwardVector();

					if (m_aimTimer >= ThrowableAimTime)
					{
						m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.Completed);
						m_isAiming = false;
						m_cooldownTimer = ThrowableCooldown;
						m_isThrowing = false;
					}
					else
					{
						m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.InProgress);
					}
				}
				return;
			}
			else
			{
				if (m_isThrowing)
				{
					CancelAiming(inventory);
					m_isThrowing = false;
				}
			}

			if (m_isThrowing) return;

			// ARMAS DE FUEGO: si esta recargando o en melee del shooter, no cambiar de slot.
			// Si no, EquipSlot() le quitaria el arma a mitad de recarga / melee.
			if (m_firearmIsReloading || m_firearmIsMelee)
			{
				UpdateFirearmShooter(dt, target);
				return;
			}

			int firearmSlot = FindFirearmSlot(inventory);
			int musketSlot = FindMusketSlot(inventory);
			int doubleMusketSlot = FindDoubleMusketSlot(inventory);
			int flameThrowerSlot = FindFlameThrowerSlot(inventory);
			int cannonSlot = FindCannonSlot(inventory);
			int bowSlot = FindBowSlot(inventory);
			int crossbowSlot = FindCrossbowSlot(inventory);
			int repeatCrossbowSlot = FindRepeatCrossbowSlot(inventory);
			int slingshotSlot = FindSlingshotSlot(inventory);
			int meleeSlot = FindMeleeSlot(inventory);

			if (distance > EngagementRange.Y)
			{
				CancelAiming(inventory);
				if (firearmSlot >= 0) EquipSlot(inventory, firearmSlot);
				else if (musketSlot >= 0) EquipSlot(inventory, musketSlot);
				else if (doubleMusketSlot >= 0) EquipSlot(inventory, doubleMusketSlot);
				else if (flameThrowerSlot >= 0) EquipSlot(inventory, flameThrowerSlot);
				else if (cannonSlot >= 0) EquipSlot(inventory, cannonSlot);
				else if (bowSlot >= 0) EquipSlot(inventory, bowSlot);
				else if (slingshotSlot >= 0) EquipSlot(inventory, slingshotSlot);
				else if (crossbowSlot >= 0) EquipSlot(inventory, crossbowSlot);
				else if (repeatCrossbowSlot >= 0) EquipSlot(inventory, repeatCrossbowSlot);
				else if (meleeSlot >= 0) EquipSlot(inventory, meleeSlot);
			}
			else if (distance < EngagementRange.X)
			{
				// SIN VERIFICACIÓN DE VISIBILIDAD PARA ARMAS CUERPO A CUERPO
				if (meleeSlot >= 0)
				{
					CancelAiming(inventory);
					EquipSlot(inventory, meleeSlot);
				}
				else if (firearmSlot >= 0) EquipSlot(inventory, firearmSlot);
				else if (musketSlot >= 0) EquipSlot(inventory, musketSlot);
				else if (doubleMusketSlot >= 0) EquipSlot(inventory, doubleMusketSlot);
				else if (flameThrowerSlot >= 0) EquipSlot(inventory, flameThrowerSlot);
				else if (cannonSlot >= 0) EquipSlot(inventory, cannonSlot);
				else if (bowSlot >= 0) EquipSlot(inventory, bowSlot);
				else if (slingshotSlot >= 0) EquipSlot(inventory, slingshotSlot);
				else if (crossbowSlot >= 0) EquipSlot(inventory, crossbowSlot);
				else if (repeatCrossbowSlot >= 0) EquipSlot(inventory, repeatCrossbowSlot);
			}
			else
			{
				// RANGO MEDIO - SIN VERIFICACIÓN DE VISIBILIDAD
				if (firearmSlot >= 0) EquipSlot(inventory, firearmSlot);
				else if (musketSlot >= 0) EquipSlot(inventory, musketSlot);
				else if (doubleMusketSlot >= 0) EquipSlot(inventory, doubleMusketSlot);
				else if (flameThrowerSlot >= 0) EquipSlot(inventory, flameThrowerSlot);
				else if (cannonSlot >= 0) EquipSlot(inventory, cannonSlot);
				else if (bowSlot >= 0) EquipSlot(inventory, bowSlot);
				else if (slingshotSlot >= 0) EquipSlot(inventory, slingshotSlot);
				else if (crossbowSlot >= 0) EquipSlot(inventory, crossbowSlot);
				else if (repeatCrossbowSlot >= 0) EquipSlot(inventory, repeatCrossbowSlot);
				else if (meleeSlot >= 0) EquipSlot(inventory, meleeSlot);
			}

			int activeSlotValue = inventory.GetSlotValue(inventory.ActiveSlotIndex);
			int activeContents = Terrain.ExtractContents(activeSlotValue);

			// MUSKET - SIN VERIFICACIÓN DE VISIBILIDAD
			if (activeContents == MusketBlock.Index)
			{
				EnsureMusketLoaded(inventory);
				if (m_cooldownTimer > 0f) { m_cooldownTimer -= dt; if (m_cooldownTimer < 0f) m_cooldownTimer = 0f; }
				if (!m_isAiming && m_cooldownTimer <= 0f) { m_isAiming = true; m_aimTimer = 0f; }
				if (m_isAiming)
				{
					m_aimTimer += dt;
					Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
					Vector3 aimDir = m_componentCreature.ComponentCreatureModel.EyeRotation.GetForwardVector();
					if (m_aimTimer >= MusketAimTime)
					{
						BulletBlock.BulletType? currentBulletType = MusketBlock.GetBulletType(Terrain.ExtractData(inventory.GetSlotValue(inventory.ActiveSlotIndex)));
						m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.Completed);
						m_isAiming = false;
						m_cooldownTimer = MusketCooldown;
						EnsureMusketLoaded(inventory);
						if (m_random.Float(0f, 1f) < 0.05f)
						{
							Vector3 musketPos = eyePos + m_componentCreature.ComponentBody.Matrix.Right * 0.3f - m_componentCreature.ComponentBody.Matrix.Up * 0.2f;
							Vector3 musketDir = Vector3.Normalize(musketPos + aimDir * 10f - musketPos);
							if (currentBulletType != BulletBlock.BulletType.MusketBall)
								FireSingleProjectile(BulletBlock.BulletType.MusketBall, musketPos, musketDir, 120f, Vector3.Zero, 1);
							if (currentBulletType != BulletBlock.BulletType.Buckshot)
								FireBuckshot(musketPos, musketDir);
							if (currentBulletType != BulletBlock.BulletType.BuckshotBall)
								FireSingleProjectile(BulletBlock.BulletType.BuckshotBall, musketPos, musketDir, 60f, new Vector3(0.06f, 0.06f, 0f), 1);
						}
					}
					else m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.InProgress);
				}
			}
			// DOUBLE MUSKET - SIN VERIFICACIÓN DE VISIBILIDAD
			else if (activeContents == DoubleMusketBlock.Index)
			{
				EnsureDoubleMusketLoaded(inventory);
				if (m_cooldownTimer > 0f) { m_cooldownTimer -= dt; if (m_cooldownTimer < 0f) m_cooldownTimer = 0f; }
				if (!m_isAiming && m_cooldownTimer <= 0f) { m_isAiming = true; m_aimTimer = 0f; }
				if (m_isAiming)
				{
					m_aimTimer += dt;
					Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
					Vector3 aimDir = m_componentCreature.ComponentCreatureModel.EyeRotation.GetForwardVector();
					if (m_aimTimer >= DoubleMusketAimTime)
					{
						m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.Completed);
						m_isAiming = false;
						m_cooldownTimer = DoubleMusketCooldown;
					}
					else m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.InProgress);
				}
			}
			// FLAMETHROWER - SIN VERIFICACIÓN DE VISIBILIDAD
			else if (activeContents == FlameThrowerBlock.Index)
			{
				EnsureFlameThrowerLoaded(inventory);
				if (m_cooldownTimer > 0f) { m_cooldownTimer -= dt; if (m_cooldownTimer < 0f) m_cooldownTimer = 0f; }
				if (!m_isAiming && m_cooldownTimer <= 0f) { m_isAiming = true; m_aimTimer = 0f; }
				if (m_isAiming)
				{
					m_aimTimer += dt;
					Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
					Vector3 aimDir = m_componentCreature.ComponentCreatureModel.EyeRotation.GetForwardVector();
					if (m_aimTimer >= FlameThrowerAimTime)
					{
						m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.Completed);
						m_isAiming = false;
						m_cooldownTimer = FlameThrowerCooldown;
					}
					else
					{
						m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.InProgress);
					}
				}
			}
			// CAÑON - SIN VERIFICACIÓN DE VISIBILIDAD
			else if (activeContents == CannonBlock.Index)
			{
				EnsureCannonLoaded(inventory);
				if (m_cooldownTimer > 0f) { m_cooldownTimer -= dt; if (m_cooldownTimer < 0f) m_cooldownTimer = 0f; }
				if (!m_isAiming && m_cooldownTimer <= 0f) { m_isAiming = true; m_aimTimer = 0f; }
				if (m_isAiming)
				{
					m_aimTimer += dt;
					Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
					Vector3 aimDir = m_componentCreature.ComponentCreatureModel.EyeRotation.GetForwardVector();
					if (m_aimTimer >= CannonAimTime)
					{
						m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.Completed);
						m_isAiming = false;
						m_cooldownTimer = CannonCooldown;
						EnsureCannonLoaded(inventory);
					}
					else m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.InProgress);
				}
			}
			// BOW - SIN VERIFICACIÓN DE VISIBILIDAD
			else if (activeContents == BowBlock.Index)
			{
				EnsureBowLoaded(inventory);
				if (m_cooldownTimer > 0f) { m_cooldownTimer -= dt; if (m_cooldownTimer < 0f) m_cooldownTimer = 0f; }
				if (!m_isAiming && m_cooldownTimer <= 0f) { m_isAiming = true; m_aimTimer = 0f; }
				if (m_isAiming)
				{
					m_aimTimer += dt;
					Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
					Vector3 aimDir = m_componentCreature.ComponentCreatureModel.EyeRotation.GetForwardVector();
					if (m_aimTimer >= BowAimTime)
					{
						m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.Completed);
						m_isAiming = false;
						m_cooldownTimer = BowCooldown;
					}
					else m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.InProgress);
				}
			}
			// SLINGSHOT - SIN VERIFICACIÓN DE VISIBILIDAD
			else if (activeContents == SlingshotBlock.Index)
			{
				EnsureSlingshotLoaded(inventory);
				if (m_cooldownTimer > 0f) { m_cooldownTimer -= dt; if (m_cooldownTimer < 0f) m_cooldownTimer = 0f; }
				if (!m_isAiming && m_cooldownTimer <= 0f) { m_isAiming = true; m_aimTimer = 0f; }
				if (m_isAiming)
				{
					m_aimTimer += dt;
					Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
					Vector3 aimDir = m_componentCreature.ComponentCreatureModel.EyeRotation.GetForwardVector();
					if (m_aimTimer >= SlingshotAimTime)
					{
						m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.Completed);
						m_isAiming = false;
						m_cooldownTimer = SlingshotCooldown;
						EnsureSlingshotLoaded(inventory);
					}
					else m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.InProgress);
				}
			}
			// CROSSBOW - SIN VERIFICACIÓN DE VISIBILIDAD
			else if (activeContents == CrossbowBlock.Index)
			{
				float distToTarget = Vector3.Distance(m_componentCreature.ComponentBody.Position, target.ComponentBody.BoundingBox.Center());
				EnsureCrossbowLoaded(inventory, distToTarget);
				if (m_cooldownTimer > 0f) { m_cooldownTimer -= dt; if (m_cooldownTimer < 0f) m_cooldownTimer = 0f; }
				if (!m_isAiming && m_cooldownTimer <= 0f) { m_isAiming = true; m_aimTimer = 0f; }
				if (m_isAiming)
				{
					m_aimTimer += dt;
					Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
					Vector3 aimDir = m_componentCreature.ComponentCreatureModel.EyeRotation.GetForwardVector();
					if (m_aimTimer >= CrossbowAimTime)
					{
						m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.Completed);
						m_isAiming = false;
						m_cooldownTimer = CrossbowCooldown;
					}
					else m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.InProgress);
				}
			}
			// REPEAT CROSSBOW - SIN VERIFICACIÓN DE VISIBILIDAD
			else if (activeContents == RepeatCrossbowBlock.Index)
			{
				float distToTarget = Vector3.Distance(m_componentCreature.ComponentBody.Position, target.ComponentBody.BoundingBox.Center());
				EnsureRepeatCrossbowLoaded(inventory, distToTarget);
				if (m_cooldownTimer > 0f) { m_cooldownTimer -= dt; if (m_cooldownTimer < 0f) m_cooldownTimer = 0f; }
				if (!m_isAiming && m_cooldownTimer <= 0f) { m_isAiming = true; m_aimTimer = 0f; }
				if (m_isAiming)
				{
					m_aimTimer += dt;
					Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
					Vector3 aimDir = m_componentCreature.ComponentCreatureModel.EyeRotation.GetForwardVector();
					if (m_aimTimer >= RepeatCrossbowAimTime)
					{
						m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.Completed);
						m_isAiming = false;
						m_cooldownTimer = RepeatCrossbowCooldown;
					}
					else m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.InProgress);
				}
			}
			// ARMAS DE FUEGO MODERNAS - LOGICA COPIADA DE ComponentFirearmsShooters (sin depender de el)
			// No dispara con FireProjectile manual: solo miner.Aim InProgress / Completed, el subsystem dispara.
			else if (FirearmIsFirearm(activeContents) || m_firearmIsReloading || m_firearmIsMelee)
			{
				UpdateFirearmShooter(dt, target);
			}
			else
			{
				CancelAiming(inventory);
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

		// ========== ARMAS DE FUEGO - COPIA DE ComponentFirearmsShooters, SIN DEPENDER DE EL ==========
		// Idea clave del shooter: la IA NO dispara con FireProjectile manual.
		// Solo hace m_componentMiner.Aim(ray, InProgress) para apuntar y
		// m_componentMiner.Aim(ray, Completed) para disparar en Sniper / Izh43 / Revolver.
		// El subsystem es el que dispara, pone sonido, particulas y gasta balas.
		// Por eso se borro FireFirearm() / NuevaBala / FireRate manual: eso era lo que hacia
		// que Desert / SPAS / Izh / M4 / SCAR / Revolver no dispararan, no sonaran ni mostraran particulas.
		// Nombres con prefijo Firearm* para no chocar con m_isAiming / CancelAiming() de CreatureAI
		// que usan mosquete / arco / ballesta / honda.

		private ComponentCreature FirearmGetTarget(ComponentCreature fallback)
		{
			// CreatureAI solo tiene m_chaseBehavior, el shooter revisaba 4 chases.
			// Se usa el mismo target que ya trae Update() para no pelear con el chase.
			if (fallback != null) return fallback;
			if (m_chaseBehavior != null) return m_chaseBehavior.Target;
			return null;
		}

		private IInventory FirearmGetInventory()
		{
			if (m_componentMiner != null && m_componentMiner.Inventory != null) return m_componentMiner.Inventory;
			return null;
		}

		private bool FirearmTryGetDef(int blockIndex, out FirearmDef def)
		{
			if (blockIndex == FirearmDef.AK47.WeaponIndex) { def = FirearmDef.AK47; return true; }
			if (blockIndex == FirearmDef.AK48.WeaponIndex) { def = FirearmDef.AK48; return true; }
			if (blockIndex == FirearmDef.Izh43.WeaponIndex) { def = FirearmDef.Izh43; return true; }
			if (blockIndex == FirearmDef.DesertEagle.WeaponIndex) { def = FirearmDef.DesertEagle; return true; }
			if (blockIndex == FirearmDef.SPAS12.WeaponIndex) { def = FirearmDef.SPAS12; return true; }
			if (blockIndex == FirearmDef.M4.WeaponIndex) { def = FirearmDef.M4; return true; }
			if (blockIndex == FirearmDef.Sniper.WeaponIndex) { def = FirearmDef.Sniper; return true; }
			if (blockIndex == FirearmDef.AUG.WeaponIndex) { def = FirearmDef.AUG; return true; }
			if (blockIndex == FirearmDef.SCAR.WeaponIndex) { def = FirearmDef.SCAR; return true; }
			if (blockIndex == FirearmDef.Mac10.WeaponIndex) { def = FirearmDef.Mac10; return true; }
			if (blockIndex == FirearmDef.P90.WeaponIndex) { def = FirearmDef.P90; return true; }
			if (blockIndex == FirearmDef.Minigun.WeaponIndex) { def = FirearmDef.Minigun; return true; }
			if (blockIndex == FirearmDef.Revolver.WeaponIndex) { def = FirearmDef.Revolver; return true; }
			if (blockIndex == FirearmDef.Famas.WeaponIndex) { def = FirearmDef.Famas; return true; }
			if (blockIndex == FirearmDef.AA12.WeaponIndex) { def = FirearmDef.AA12; return true; }
			if (blockIndex == FirearmDef.M249.WeaponIndex) { def = FirearmDef.M249; return true; }
			if (blockIndex == FirearmDef.G3.WeaponIndex) { def = FirearmDef.G3; return true; }
			if (blockIndex == FirearmDef.Mendoza.WeaponIndex) { def = FirearmDef.Mendoza; return true; }
			if (blockIndex == FirearmDef.Groza.WeaponIndex) { def = FirearmDef.Groza; return true; }
			if (blockIndex == FirearmDef.KA.WeaponIndex) { def = FirearmDef.KA; return true; }
			if (blockIndex == FirearmDef.Master308.WeaponIndex) { def = FirearmDef.Master308; return true; }
			if (blockIndex == FirearmDef.BK43.WeaponIndex) { def = FirearmDef.BK43; return true; }
			if (blockIndex == FirearmDef.Uzi.WeaponIndex) { def = FirearmDef.Uzi; return true; }
			if (blockIndex == FirearmDef.MP5SSD.WeaponIndex) { def = FirearmDef.MP5SSD; return true; }
			if (blockIndex == FirearmDef.FX05.WeaponIndex) { def = FirearmDef.FX05; return true; }
			def = default(FirearmDef);
			return false;
		}

		private bool FirearmIsFirearm(int blockIndex)
		{
			FirearmDef def;
			return FirearmTryGetDef(blockIndex, out def);
		}

		private void UpdateFirearmShooter(float dt, ComponentCreature target)
		{
			// Copia de ComponentFirearmsShooters.Update(), sin AchievementsManager
			// (eso ya lo hace CreatureAI.Update() antes de llegar aqui).
			double currentTime = m_subsystemTime.GameTime;
			if (m_componentCreature.ComponentHealth.Health <= 0f)
			{
				FirearmStopShooting();
				return;
			}
			ComponentBanditHerdBehavior ourBanditHerd = Entity.FindComponent<ComponentBanditHerdBehavior>();
			if (ourBanditHerd != null && target != null)
			{
				ComponentBanditHerdBehavior targetBanditHerd = target.Entity.FindComponent<ComponentBanditHerdBehavior>();
				if (targetBanditHerd != null && string.Equals(ourBanditHerd.HerdName, targetBanditHerd.HerdName, StringComparison.OrdinalIgnoreCase))
				{
					FirearmStopShooting();
					ComponentBanditChaseBehavior banditChase = Entity.FindComponent<ComponentBanditChaseBehavior>();
					if (banditChase != null && banditChase.Target == target) banditChase.StopAttack();
					return;
				}
			}
			if (m_firearmIsReloading)
			{
				// Sin pose. Solo tiempo de recarga.
				double actualReloadTime = m_firearmHasWeapon ? m_firearmCurrentDef.ReloadTimeMultiplier : 1.0;
				if (currentTime - m_firearmReloadStartTime >= actualReloadTime)
				{
					m_firearmIsReloading = false;
					m_firearmShotsSinceReload = 0;
					if (m_firearmHasWeapon)
					{
						IInventory inventory = FirearmGetInventory();
						if (inventory != null)
						{
							int slot = inventory.ActiveSlotIndex;
							int slotValue = inventory.GetSlotValue(slot);
							int data = Terrain.ExtractData(slotValue);
							int newData = FirearmDef.SetBulletNum(data, m_firearmCurrentDef.MaxBullets);
							int newValue = Terrain.MakeBlockValue(m_firearmCurrentDef.WeaponIndex, 0, newData);
							if (newValue != slotValue)
							{
								inventory.RemoveSlotItems(slot, 1);
								inventory.AddSlotItems(slot, newValue, 1);
							}
						}
					}
					// SONIDO AL TERMINAR DE CARGAR
					if (m_subsystemAudio != null && m_componentCreature != null)
					{
						Vector3 soundPos = m_componentCreature.ComponentCreatureModel.EyePosition;
						m_subsystemAudio.PlaySound("Audio/Armas/reload", 1f, m_random.Float(-0.1f, 0.1f), soundPos, 10f, true);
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
						}
						catch (Exception ex)
						{
							Log.Warning("Error mostrando particulas de balas listas: " + ex.Message);
						}
					}
					m_firearmIsAiming = false;
					m_firearmLastShootTime = currentTime;
				}
				return;
			}
			if (target == null)
			{
				FirearmStopShooting();
				m_firearmHasWeapon = false;
				return;
			}
			float distance = Vector3.Distance(m_componentCreature.ComponentBody.Position, target.ComponentBody.Position);
			if (distance <= FirearmMaxShootingDistance.X)
			{
				if (!m_firearmIsMelee)
				{
					if (FirearmFindMeleeWeapon()) FirearmSwitchToMeleeMode();
					else if (FirearmIsUnarmedMeleeAllowed() && FirearmFindEmptySlot()) FirearmSwitchToMeleeMode();
				}
				if (m_firearmIsMelee)
				{
					FirearmUpdateMeleeMode(dt, target);
					return;
				}
			}
			else
			{
				if (m_firearmIsMelee) FirearmSwitchToRangedMode();
			}
			float maxDistance = FirearmMaxShootingDistance.Y;
			if (FirearmIsCurrentWeaponSniper() && m_firearmHasWeapon) maxDistance = FirearmMaxShootingDistance.Y * 3f;
			if (distance > maxDistance)
			{
				FirearmStopShooting();
				m_firearmHasWeapon = false;
				return;
			}
			FirearmFindWeaponInInventory();
			if (!m_firearmHasWeapon)
			{
				FirearmStopShooting();
				return;
			}
			FirearmDef def = m_firearmCurrentDef;
			if (FirearmIsCompletedFiringWeapon()) FirearmUpdateCompletedWeapon(currentTime, target);
			else if (FirearmIsCurrentWeaponMinigun()) FirearmUpdateMinigunWeapon(currentTime, target);
			else if (def.Type == FirearmType.Automatic || def.Type == FirearmType.Burst) FirearmUpdateAutomaticWeapon(currentTime, target);
			else FirearmUpdatePistolWeapon(currentTime, target);
		}

		private void FirearmUpdateCompletedWeapon(double currentTime, ComponentCreature target)
		{
			if (target != null && FirearmIsTargetFriendly(target))
			{
				m_firearmIsAiming = false;
				FirearmCancelAim();
				return;
			}
			if (target == null)
			{
				FirearmStopShooting();
				m_firearmIsAiming = false;
				return;
			}
			if (!m_firearmIsAiming)
			{
				if (!m_firearmIsReloading)
				{
					m_firearmIsAiming = true;
					m_firearmAimStartTime = currentTime;
				}
				return;
			}
			// Como mosquete: sostener InProgress. La pose la pone el subsystem con el miner.
			Vector3 shootPosition = m_componentCreature.ComponentCreatureModel.EyePosition
				+ m_componentCreature.ComponentBody.Matrix.Right * 0.3f
				- m_componentCreature.ComponentBody.Matrix.Up * 0.2f;
			Vector3 targetPosition = target.ComponentCreatureModel.EyePosition;
			Vector3 direction = Vector3.Normalize(targetPosition - shootPosition);
			Ray3 ray = new Ray3(shootPosition, direction);
			try { m_componentMiner.Aim(ray, AimState.InProgress); }
			catch (Exception ex) { Log.Warning("Error apuntando Completed: " + ex.Message); }
			float aimTimeRequired = 1.0f; // Sniper
			if (m_firearmCurrentDef.WeaponBlockName == "Izh43Block") aimTimeRequired = 0.4f;
			else if (m_firearmCurrentDef.WeaponBlockName == "RevolverBlock") aimTimeRequired = 0.5f;
			if (currentTime - m_firearmAimStartTime >= aimTimeRequired)
			{
				if (currentTime - m_firearmLastShootTime >= FirearmGetCurrentFireRate())
				{
					if (target != null && !FirearmIsTargetFriendly(target) && target.ComponentHealth.Health > 0f)
					{
						try
						{
							// Disparo = Completed, como el mosquete.
							m_componentMiner.Aim(ray, AimState.Completed);
						}
						catch (Exception ex) { Log.Error("Error al disparar Completed: " + ex.Message); }
						if (m_firearmSounds != null) m_firearmSounds.PlayAttackSound();
						m_firearmLastShootTime = currentTime;
						m_firearmShotsSinceReload++;
						if (FirearmShouldReload(currentTime)) FirearmStartReloading();
					}
					m_firearmIsAiming = false;
				}
			}
		}

		private bool FirearmIsCurrentWeaponMinigun()
		{
			return m_firearmHasWeapon && m_firearmCurrentDef.WeaponBlockName == "MinigunBlock";
		}

		private void FirearmUpdateMinigunWeapon(double currentTime, ComponentCreature target)
		{
			if (target != null && FirearmIsTargetFriendly(target))
			{
				m_firearmIsAiming = false;
				FirearmCancelAim();
				return;
			}
			if (target == null)
			{
				FirearmStopShooting();
				m_firearmIsAiming = false;
				return;
			}
			if (!m_firearmIsAiming)
			{
				if (!m_firearmIsReloading)
				{
					m_firearmIsAiming = true;
					m_firearmAimStartTime = currentTime;
				}
				return;
			}
			// Sostener InProgress, sin Completed y sin Fire(). La pose la pone el subsystem con el miner.
			Vector3 shootPosition = m_componentCreature.ComponentCreatureModel.EyePosition
				+ m_componentCreature.ComponentBody.Matrix.Right * 0.3f
				- m_componentCreature.ComponentBody.Matrix.Up * 0.2f;
			Vector3 targetPosition = target.ComponentCreatureModel.EyePosition;
			Vector3 direction = Vector3.Normalize(targetPosition - shootPosition);
			Ray3 ray = new Ray3(shootPosition, direction);
			try { m_componentMiner.Aim(ray, AimState.InProgress); }
			catch (Exception ex) { Log.Warning("Error apuntando minigun: " + ex.Message); }
			if (FirearmShouldReload(currentTime)) FirearmStartReloading();
		}

		private void FirearmUpdateAutomaticWeapon(double currentTime, ComponentCreature target)
		{
			if (target != null && FirearmIsTargetFriendly(target))
			{
				m_firearmIsAiming = false;
				return;
			}
			if (target == null)
			{
				FirearmStopShooting();
				m_firearmIsAiming = false;
				return;
			}
			if (!m_firearmIsAiming)
			{
				if (!m_firearmIsReloading)
				{
					m_firearmIsAiming = true;
					m_firearmAimStartTime = currentTime;
				}
				return;
			}
			// Sin pose manual. La pose la pone el subsystem cuando le llega InProgress.
			if (currentTime - m_firearmAimStartTime < 0.3f) return;
			if (target == null || FirearmIsTargetFriendly(target) || target.ComponentHealth.Health <= 0f)
			{
				m_firearmIsAiming = false;
				return;
			}
			// Sostener InProgress. El subsystem dispara con Periodic + FireInterval.
			Vector3 shootPosition = m_componentCreature.ComponentCreatureModel.EyePosition
				+ m_componentCreature.ComponentBody.Matrix.Right * 0.3f
				- m_componentCreature.ComponentBody.Matrix.Up * 0.2f;
			Vector3 targetPosition = target.ComponentCreatureModel.EyePosition;
			Vector3 direction = Vector3.Normalize(targetPosition - shootPosition);
			Ray3 ray = new Ray3(shootPosition, direction);
			try { m_componentMiner.Aim(ray, AimState.InProgress); }
			catch (Exception ex) { Log.Warning("Error apuntando automatica: " + ex.Message); }
			if (FirearmShouldReload(currentTime)) FirearmStartReloading();
		}

		private void FirearmUpdatePistolWeapon(double currentTime, ComponentCreature target)
		{
			if (target != null && FirearmIsTargetFriendly(target))
			{
				m_firearmIsAiming = false;
				return;
			}
			if (target == null)
			{
				FirearmStopShooting();
				m_firearmIsAiming = false;
				return;
			}
			if (!m_firearmIsAiming)
			{
				if (!m_firearmIsReloading)
				{
					m_firearmIsAiming = true;
					m_firearmAimStartTime = currentTime;
				}
				return;
			}
			// Sin pose manual. La pose la pone el subsystem.
			float aimTime = 0.5f;
			if (FirearmIsCurrentWeaponShotgun()) aimTime *= 0.8f;
			if (currentTime - m_firearmAimStartTime < aimTime) return;
			if (target == null || FirearmIsTargetFriendly(target) || target.ComponentHealth.Health <= 0f)
			{
				m_firearmIsAiming = false;
				return;
			}
			// Sostener InProgress. Desert / SPAS / M4 / P90 / Famas / AA12 / M249 / G3 / Mendoza / Groza / KA / Master308 / BK43 disparan en InProgress en el subsystem.
			// En Completed solo resetean pose, no disparan doble.
			Vector3 shootPosition = m_componentCreature.ComponentCreatureModel.EyePosition
				+ m_componentCreature.ComponentBody.Matrix.Right * 0.3f
				- m_componentCreature.ComponentBody.Matrix.Up * 0.2f;
			Vector3 targetPosition = target.ComponentCreatureModel.EyePosition;
			Vector3 direction = Vector3.Normalize(targetPosition - shootPosition);
			Ray3 ray = new Ray3(shootPosition, direction);
			try { m_componentMiner.Aim(ray, AimState.InProgress); }
			catch (Exception ex) { Log.Warning("Error apuntando pistola: " + ex.Message); }
			if (FirearmShouldReload(currentTime)) FirearmStartReloading();
		}

		private bool FirearmIsTargetFriendly(ComponentCreature target)
		{
			if (target == null || m_componentCreature == null) return false;
			if (target == m_componentCreature) return true;
			ComponentNewHerdBehavior ourNewHerd = Entity.FindComponent<ComponentNewHerdBehavior>();
			ComponentHerdBehavior ourOldHerd = Entity.FindComponent<ComponentHerdBehavior>();
			ComponentBanditHerdBehavior ourBanditHerd = Entity.FindComponent<ComponentBanditHerdBehavior>();
			ComponentZombieHerdBehavior ourZombieHerd = Entity.FindComponent<ComponentZombieHerdBehavior>();
			ComponentNewHerdBehavior targetNewHerd = target.Entity.FindComponent<ComponentNewHerdBehavior>();
			ComponentHerdBehavior targetOldHerd = target.Entity.FindComponent<ComponentHerdBehavior>();
			ComponentBanditHerdBehavior targetBanditHerd = target.Entity.FindComponent<ComponentBanditHerdBehavior>();
			ComponentZombieHerdBehavior targetZombieHerd = target.Entity.FindComponent<ComponentZombieHerdBehavior>();
			ComponentPlayer targetPlayer = target.Entity.FindComponent<ComponentPlayer>();
			if (ourBanditHerd != null && targetBanditHerd != null) return string.Equals(ourBanditHerd.HerdName, targetBanditHerd.HerdName, StringComparison.OrdinalIgnoreCase);
			if ((ourBanditHerd != null && FirearmIsCreatureBandit(target)) || (targetBanditHerd != null && FirearmIsCreatureBandit(m_componentCreature))) return false;
			if (targetPlayer != null)
			{
				if (ourNewHerd != null) return !ourNewHerd.CanAttackCreature(target);
				else if (ourOldHerd != null)
				{
					string herdName = ourOldHerd.HerdName;
					return herdName.Equals("player", StringComparison.OrdinalIgnoreCase) || herdName.ToLower().Contains("guardian");
				}
				else if (ourBanditHerd != null || ourZombieHerd != null) return false;
			}
			if (ourNewHerd != null && targetNewHerd != null) return !ourNewHerd.CanAttackCreature(target);
			else if (ourOldHerd != null && targetOldHerd != null) return ourOldHerd.HerdName == targetOldHerd.HerdName;
			else if (ourZombieHerd != null && targetZombieHerd != null) return ourZombieHerd.HerdName == targetZombieHerd.HerdName;
			if (ourNewHerd != null && targetOldHerd != null) return !ourNewHerd.CanAttackCreature(target);
			else if (ourOldHerd != null && targetNewHerd != null)
			{
				ComponentHerdBehavior tempHerd = target.Entity.FindComponent<ComponentHerdBehavior>();
				if (tempHerd != null) return ourOldHerd.HerdName == tempHerd.HerdName;
			}
			return false;
		}

		private bool FirearmIsCreatureBandit(ComponentCreature creature)
		{
			if (creature == null) return false;
			ComponentBanditChaseBehavior banditChase = creature.Entity.FindComponent<ComponentBanditChaseBehavior>();
			if (banditChase != null) return true;
			ComponentBanditHerdBehavior banditHerd = creature.Entity.FindComponent<ComponentBanditHerdBehavior>();
			if (banditHerd != null) return true;
			string entityName = creature.Entity.GetType().Name.ToLower();
			if (entityName.Contains("bandit") || entityName.Contains("bandido")) return true;
			string templateName = creature.Entity.ValuesDictionary.DatabaseObject.Name.ToLower();
			if (templateName.Contains("bandit") || templateName.Contains("bandido")) return true;
			return false;
		}

		private void FirearmFindWeaponInInventory()
		{
			IInventory inventory = FirearmGetInventory();
			if (inventory == null) { m_firearmHasWeapon = false; return; }
			int activeSlotValue = inventory.GetSlotValue(inventory.ActiveSlotIndex);
			if (activeSlotValue != 0)
			{
				int blockIndex = Terrain.ExtractContents(activeSlotValue);
				FirearmDef def;
				if (FirearmTryGetDef(blockIndex, out def)) { m_firearmCurrentDef = def; m_firearmHasWeapon = true; return; }
			}
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (slotValue != 0)
				{
					int blockIndex = Terrain.ExtractContents(slotValue);
					FirearmDef def;
					if (FirearmTryGetDef(blockIndex, out def)) { m_firearmCurrentDef = def; m_firearmHasWeapon = true; inventory.ActiveSlotIndex = i; return; }
				}
			}
			m_firearmHasWeapon = false;
		}

		private void FirearmCancelAim()
		{
			try
			{
				if (m_componentMiner != null && m_firearmHasWeapon)
				{
					Vector3 eye = m_componentCreature.ComponentCreatureModel.EyePosition;
					Ray3 ray = new Ray3(eye, Vector3.UnitZ);
					m_componentMiner.Aim(ray, AimState.Cancelled);
				}
			}
			catch (Exception ex) { Log.Warning("Error cancelando aim: " + ex.Message); }
		}

		private void FirearmStopShooting()
		{
			FirearmCancelAim();
			m_firearmIsAiming = false;
			m_firearmIsReloading = false;
			m_firearmIsMelee = false;
		}

		private bool FirearmShouldReload(double currentTime)
		{
			if (!m_firearmHasWeapon) return false;
			IInventory inventory = FirearmGetInventory();
			if (inventory != null)
			{
				int slotValue = inventory.GetSlotValue(inventory.ActiveSlotIndex);
				int bulletNum = FirearmDef.GetBulletNum(Terrain.ExtractData(slotValue));
				if (bulletNum <= 0) return true;
			}
			if (m_firearmCurrentDef.Type == FirearmType.BoltAction) return m_firearmShotsSinceReload >= 1;
			if (m_firearmShotsSinceReload >= m_firearmCurrentDef.MaxBullets) return true;
			return false;
		}

		private void FirearmStartReloading()
		{
			FirearmCancelAim();
			m_firearmIsAiming = false;
			m_firearmIsReloading = true;
			m_firearmReloadStartTime = m_subsystemTime.GameTime;
			m_firearmLastReloadTime = m_subsystemTime.GameTime;
			// Sin tocar m_firearmModel. La pose la resetea el subsystem en Cancelled.
			// SONIDO AL RECARGAR
			if (m_subsystemAudio != null && m_componentCreature != null)
			{
				Vector3 soundPos = m_componentCreature.ComponentCreatureModel.EyePosition;
				m_subsystemAudio.PlaySound("Audio/Armas/reload", 1f, m_random.Float(-0.1f, 0.1f), soundPos, 10f, true);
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
				}
				catch (Exception ex) { Log.Warning("Error mostrando particulas de recarga: " + ex.Message); }
			}
		}

		private double FirearmGetCurrentFireRate()
		{
			if (!m_firearmHasWeapon) return 1.0;
			return m_firearmCurrentDef.FireInterval;
		}

		private bool FirearmIsCurrentWeaponAutomatic()
		{
			return m_firearmHasWeapon && (m_firearmCurrentDef.Type == FirearmType.Automatic || m_firearmCurrentDef.Type == FirearmType.Burst);
		}

		private bool FirearmIsCurrentWeaponSniper()
		{
			return m_firearmHasWeapon && m_firearmCurrentDef.Type == FirearmType.BoltAction;
		}

		private bool FirearmIsCurrentWeaponShotgun()
		{
			return m_firearmHasWeapon && m_firearmCurrentDef.Type == FirearmType.PumpAction;
		}

		private void FirearmSwitchToMeleeMode()
		{
			FirearmCancelAim();
			m_firearmIsMelee = true;
			m_firearmIsAiming = false;
			m_firearmIsReloading = false;
			m_firearmLastMeleeAttackTime = m_subsystemTime.GameTime;
			// Sin tocar m_firearmModel. La pose de arma la resetea el subsystem en Cancelled.
		}

		private void FirearmSwitchToRangedMode()
		{
			m_firearmIsMelee = false;
			FirearmFindWeaponInInventory();
		}

		private void FirearmUpdateMeleeMode(float dt, ComponentCreature target)
		{
			IInventory inventory = FirearmGetInventory();
			if (inventory == null) return;
			if (!FirearmHasMeleeWeaponEquipped() && !FirearmIsUnarmedMeleeAllowed()) FirearmFindMeleeWeapon();
			if (target != null && m_firearmModel != null) m_firearmModel.LookAtOrder = new Vector3?(target.ComponentCreatureModel.EyePosition);
			double currentTime = m_subsystemTime.GameTime;
			if (currentTime - m_firearmLastMeleeAttackTime >= 0.8f)
			{
				FirearmAttackMelee(target);
				m_firearmLastMeleeAttackTime = currentTime;
			}
		}

		private bool FirearmFindMeleeWeapon()
		{
			IInventory inventory = FirearmGetInventory();
			if (inventory == null) return false;
			float bestPower = 1f;
			int bestSlot = -1;
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (slotValue != 0)
				{
					float meleePower = BlocksManager.Blocks[Terrain.ExtractContents(slotValue)].GetMeleePower(slotValue);
					if (meleePower > bestPower) { bestPower = meleePower; bestSlot = i; }
				}
			}
			if (bestSlot >= 0) { inventory.ActiveSlotIndex = bestSlot; return true; }
			return false;
		}

		private bool FirearmHasMeleeWeaponEquipped()
		{
			IInventory inventory = FirearmGetInventory();
			if (inventory == null) return false;
			int activeSlotValue = inventory.GetSlotValue(inventory.ActiveSlotIndex);
			if (activeSlotValue == 0) return false;
			float meleePower = BlocksManager.Blocks[Terrain.ExtractContents(activeSlotValue)].GetMeleePower(activeSlotValue);
			return meleePower > 1f;
		}

		private void FirearmAttackMelee(ComponentCreature target)
		{
			if (m_componentMiner == null || target == null || m_firearmModel == null) return;
			m_firearmModel.AttackOrder = true;
			if (m_firearmModel.IsAttackHitMoment)
			{
				Vector3 hitPoint;
				ComponentBody hitBody = FirearmGetHitBody(target.ComponentBody, out hitPoint);
				if (hitBody != null)
				{
					m_componentMiner.Hit(hitBody, hitPoint, m_componentCreature.ComponentBody.Matrix.Forward);
					m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
				}
			}
		}

		private ComponentBody FirearmGetHitBody(ComponentBody target, out Vector3 hitPoint)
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

		private bool FirearmIsUnarmedMeleeAllowed()
		{
			ValuesDictionary values = base.Entity != null ? base.Entity.ValuesDictionary : null;
			if (values == null || values.DatabaseObject == null) return false;
			string templateName = values.DatabaseObject.Name;
			return templateName == "Bandit2" || templateName == "Bandit8";
		}

		private bool FirearmFindEmptySlot()
		{
			IInventory inventory = FirearmGetInventory();
			if (inventory == null) return false;
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				if (inventory.GetSlotValue(i) == 0) { inventory.ActiveSlotIndex = i; return true; }
			}
			return false;
		}

		private bool FirearmIsCompletedFiringWeapon()
		{
			if (!m_firearmHasWeapon) return false;
			if (m_firearmCurrentDef.Type == FirearmType.BoltAction) return true; // Sniper
			return m_firearmCurrentDef.WeaponBlockName == "Izh43Block" || m_firearmCurrentDef.WeaponBlockName == "RevolverBlock";
		}


		void FireSingleProjectile(BulletBlock.BulletType type, Vector3 origin, Vector3 aimDirection, float speed, Vector3 spread, int count)
		{
			int bulletValue = Terrain.MakeBlockValue(BulletBlock.Index, 0, BulletBlock.SetBulletType(0, type));
			Vector3 perp1 = Vector3.Normalize(Vector3.Cross(aimDirection, Vector3.UnitY));
			Vector3 perp2 = Vector3.Normalize(Vector3.Cross(aimDirection, perp1));
			for (int i = 0; i < count; i++)
			{
				Vector3 variant = aimDirection + (m_random.Float(-spread.X, spread.X) * perp1) + (m_random.Float(-spread.Y, spread.Y) * perp2) + (m_random.Float(-spread.Z, spread.Z) * aimDirection);
				Vector3 velocity = m_componentCreature.ComponentBody.Velocity + speed * variant;
				Projectile projectile = m_subsystemProjectiles.FireProjectile(bulletValue, origin, velocity, Vector3.Zero, m_componentCreature);
				if (projectile != null) projectile.ProjectileStoppedAction = ProjectileStoppedAction.Disappear;
			}
		}

		void FireBuckshot(Vector3 origin, Vector3 aimDirection)
		{
			FireSingleProjectile(BulletBlock.BulletType.BuckshotBall, origin, aimDirection, 80f, new Vector3(0.04f, 0.04f, 0.25f), 8);
		}

		void CancelAiming(IInventory inventory)
		{
			if (m_isAiming)
			{
				int slotValue = inventory.GetSlotValue(inventory.ActiveSlotIndex);
				int contents = Terrain.ExtractContents(slotValue);
				if (contents == MusketBlock.Index || contents == DoubleMusketBlock.Index || contents == FlameThrowerBlock.Index || contents == CannonBlock.Index || contents == BowBlock.Index || contents == CrossbowBlock.Index || contents == RepeatCrossbowBlock.Index || contents == SlingshotBlock.Index || IsThrowable(contents))
				{
					Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
					Vector3 aimDir = m_componentCreature.ComponentCreatureModel.EyeRotation.GetForwardVector();
					// Solo cancelar con miner.Aim si NO es arma de fuego
					if (FirearmIsFirearm(contents)) FirearmCancelAim();
					else m_componentMiner.Aim(new Ray3(eyePos, aimDir), AimState.Cancelled);
				}
				m_isAiming = false;
				m_aimTimer = 0f;
				// Armas de fuego: su estado (aim/reload) lo maneja UpdateFirearmShooter, no CancelAiming.
			}
		}

		void EnsureCannonLoaded(IInventory inventory)
		{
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

		int FindCannonSlot(IInventory inventory)
		{
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (Terrain.ExtractContents(slotValue) == CannonBlock.Index && inventory.GetSlotCount(i) > 0) return i;
			}
			return -1;
		}

		void EnsureMusketLoaded(IInventory inventory)
		{
			int slotIndex = inventory.ActiveSlotIndex;
			int slotValue = inventory.GetSlotValue(slotIndex);
			if (slotValue == 0 || Terrain.ExtractContents(slotValue) != MusketBlock.Index) return;
			int data = Terrain.ExtractData(slotValue);
			MusketBlock.LoadState loadState = MusketBlock.GetLoadState(data);
			if (loadState != MusketBlock.LoadState.Loaded)
			{
				BulletBlock.BulletType bulletType = GetRandomBulletType();
				data = MusketBlock.SetLoadState(data, MusketBlock.LoadState.Loaded);
				data = MusketBlock.SetBulletType(data, bulletType);
				inventory.RemoveSlotItems(slotIndex, 1);
				inventory.AddSlotItems(slotIndex, Terrain.MakeBlockValue(MusketBlock.Index, 0, data), 1);
			}
		}

		void EnsureDoubleMusketLoaded(IInventory inventory)
		{
			int slotIndex = inventory.ActiveSlotIndex;
			int slotValue = inventory.GetSlotValue(slotIndex);
			int contents = Terrain.ExtractContents(slotValue);
			if (contents != DoubleMusketBlock.Index) return;
			int data = Terrain.ExtractData(slotValue);
			DoubleMusketBlock.LoadState loadState = DoubleMusketBlock.GetLoadState(data);
			int shots = DoubleMusketBlock.GetShotsRemaining(data);
			if (loadState == DoubleMusketBlock.LoadState.AntiTanksBullet && shots == 2) return;
			data = DoubleMusketBlock.SetLoadState(data, DoubleMusketBlock.LoadState.AntiTanksBullet);
			data = DoubleMusketBlock.SetShotsRemaining(data, 2);
			int newValue = Terrain.MakeBlockValue(DoubleMusketBlock.Index, 0, data);
			inventory.RemoveSlotItems(slotIndex, 1);
			inventory.AddSlotItems(slotIndex, newValue, 1);
		}

		void EnsureFlameThrowerLoaded(IInventory inventory)
		{
			int slotIndex = inventory.ActiveSlotIndex;
			int slotValue = inventory.GetSlotValue(slotIndex);
			if (Terrain.ExtractContents(slotValue) != FlameThrowerBlock.Index) return;

			int data = Terrain.ExtractData(slotValue);
			FlameThrowerBlock.LoadState loadState = FlameThrowerBlock.GetLoadState(data);
			int loadCount = FlameThrowerBlock.GetLoadCount(slotValue);
			FlameBulletBlock.FlameBulletType? bulletType = FlameThrowerBlock.GetBulletType(data);

			if (loadState != FlameThrowerBlock.LoadState.Loaded || bulletType == null || loadCount <= 0)
			{
				FlameBulletBlock.FlameBulletType randomType = s_flameBulletTypes[m_random.Int(0, s_flameBulletTypes.Length - 1)];
				data = FlameThrowerBlock.SetLoadState(data, FlameThrowerBlock.LoadState.Loaded);
				data = FlameThrowerBlock.SetBulletType(data, randomType);
				int newValue = Terrain.MakeBlockValue(FlameThrowerBlock.Index, 15, data);
				inventory.RemoveSlotItems(slotIndex, 1);
				inventory.AddSlotItems(slotIndex, newValue, 1);
			}
		}

		void EnsureBowLoaded(IInventory inventory)
		{
			int slotIndex = inventory.ActiveSlotIndex;
			int slotValue = inventory.GetSlotValue(slotIndex);
			if (slotValue == 0 || Terrain.ExtractContents(slotValue) != BowBlock.Index) return;
			int data = Terrain.ExtractData(slotValue);
			ArrowBlock.ArrowType? currentArrow = BowBlock.GetArrowType(data);
			int currentDraw = BowBlock.GetDraw(data);
			if (currentArrow != null && currentDraw == 15) return;
			if (currentArrow == null)
			{
				ArrowBlock.ArrowType randomArrowType = s_bowArrowTypes[m_random.Int(0, s_bowArrowTypes.Length - 1)];
				data = BowBlock.SetArrowType(data, randomArrowType);
			}
			data = BowBlock.SetDraw(data, 15);
			int newValue = Terrain.MakeBlockValue(BowBlock.Index, 0, data);
			inventory.RemoveSlotItems(slotIndex, 1);
			inventory.AddSlotItems(slotIndex, newValue, 1);
		}

		void EnsureCrossbowLoaded(IInventory inventory, float distanceToTarget)
		{
			int slotIndex = inventory.ActiveSlotIndex;
			int slotValue = inventory.GetSlotValue(slotIndex);
			if (slotValue == 0 || Terrain.ExtractContents(slotValue) != CrossbowBlock.Index) return;
			int data = Terrain.ExtractData(slotValue);
			ArrowBlock.ArrowType? currentBolt = CrossbowBlock.GetArrowType(data);
			int currentDraw = CrossbowBlock.GetDraw(data);
			if (currentBolt != null && currentDraw == 15) return;
			if (currentDraw != 15) data = CrossbowBlock.SetDraw(data, 15);
			if (currentBolt == null)
			{
				ArrowBlock.ArrowType randomBoltType;
				if (distanceToTarget >= RangeOfExplosives.X && distanceToTarget <= RangeOfExplosives.Y)
					randomBoltType = s_crossbowBoltTypes[m_random.Int(0, s_crossbowBoltTypes.Length - 1)];
				else
					randomBoltType = s_crossbowBoltTypes[m_random.Int(0, 1)];
				data = CrossbowBlock.SetArrowType(data, randomBoltType);
			}
			int newValue = Terrain.MakeBlockValue(CrossbowBlock.Index, 0, data);
			inventory.RemoveSlotItems(slotIndex, 1);
			inventory.AddSlotItems(slotIndex, newValue, 1);
		}

		void EnsureRepeatCrossbowLoaded(IInventory inventory, float distanceToTarget)
		{
			int slotIndex = inventory.ActiveSlotIndex;
			int slotValue = inventory.GetSlotValue(slotIndex);
			if (slotValue == 0 || Terrain.ExtractContents(slotValue) != RepeatCrossbowBlock.Index) return;
			int data = Terrain.ExtractData(slotValue);
			int draw = RepeatCrossbowBlock.GetDraw(data);
			RepeatArrowBlock.ArrowType? currentArrow = RepeatCrossbowBlock.GetArrowType(data);
			if (draw == 15 && currentArrow != null) return;
			if (draw != 15) data = RepeatCrossbowBlock.SetDraw(data, 15);
			if (currentArrow == null)
			{
				RepeatArrowBlock.ArrowType randomArrow;
				if (distanceToTarget >= RangeOfExplosives.X && distanceToTarget <= RangeOfExplosives.Y)
				{
					randomArrow = s_repeatArrowTypes[m_random.Int(0, s_repeatArrowTypes.Length - 1)];
				}
				else
				{
					do
					{
						randomArrow = s_repeatArrowTypes[m_random.Int(0, s_repeatArrowTypes.Length - 1)];
					}
					while (randomArrow == RepeatArrowBlock.ArrowType.ExplosiveArrow);
				}
				data = RepeatCrossbowBlock.SetArrowType(data, randomArrow);
			}
			int loadCount = RepeatCrossbowBlock.GetLoadCount(slotValue);
			if (loadCount < 1) loadCount = 1;
			int newValue = Terrain.MakeBlockValue(RepeatCrossbowBlock.Index, loadCount, data);
			inventory.RemoveSlotItems(slotIndex, 1);
			inventory.AddSlotItems(slotIndex, newValue, 1);
		}

		BulletBlock.BulletType GetRandomBulletType()
		{
			int index = m_random.Int(0, 2);
			return (BulletBlock.BulletType)index;
		}

		bool IsTargetInFront(ComponentCreature target)
		{
			Vector3 toTarget = target.ComponentBody.BoundingBox.Center() - m_componentCreature.ComponentBody.Position;
			Vector3 forward = m_componentCreature.ComponentBody.Matrix.Forward;
			return Vector3.Dot(forward, Vector3.Normalize(toTarget)) > 0.5f;
		}

		bool IsTargetVisible(ComponentCreature target)
		{
			Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
			Vector3 targetCenter = target.ComponentBody.BoundingBox.Center();
			float distance = Vector3.Distance(eyePos, targetCenter);
			Ray3 ray = new Ray3(eyePos, Vector3.Normalize(targetCenter - eyePos));
			BodyRaycastResult? bodyResult = m_componentMiner.Raycast<BodyRaycastResult>(ray, RaycastMode.Interaction, true, true, true, distance + 1f);
			return bodyResult != null && bodyResult.Value.ComponentBody == target.ComponentBody;
		}

		int FindMusketSlot(IInventory inventory)
		{
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (Terrain.ExtractContents(slotValue) == MusketBlock.Index && inventory.GetSlotCount(i) > 0) return i;
			}
			return -1;
		}

		int FindDoubleMusketSlot(IInventory inventory)
		{
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (Terrain.ExtractContents(slotValue) == DoubleMusketBlock.Index && inventory.GetSlotCount(i) > 0) return i;
			}
			return -1;
		}

		int FindFlameThrowerSlot(IInventory inventory)
		{
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (Terrain.ExtractContents(slotValue) == FlameThrowerBlock.Index && inventory.GetSlotCount(i) > 0) return i;
			}
			return -1;
		}

		int FindBowSlot(IInventory inventory)
		{
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (Terrain.ExtractContents(slotValue) == BowBlock.Index && inventory.GetSlotCount(i) > 0) return i;
			}
			return -1;
		}

		int FindCrossbowSlot(IInventory inventory)
		{
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (Terrain.ExtractContents(slotValue) == CrossbowBlock.Index && inventory.GetSlotCount(i) > 0) return i;
			}
			return -1;
		}

		int FindRepeatCrossbowSlot(IInventory inventory)
		{
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (Terrain.ExtractContents(slotValue) == RepeatCrossbowBlock.Index && inventory.GetSlotCount(i) > 0) return i;
			}
			return -1;
		}

		int FindMeleeSlot(IInventory inventory)
		{
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				int contents = Terrain.ExtractContents(slotValue);
				if (contents != 0 && contents != MusketBlock.Index && contents != DoubleMusketBlock.Index && contents != FlameThrowerBlock.Index && contents != CannonBlock.Index && contents != BowBlock.Index && contents != CrossbowBlock.Index && contents != RepeatCrossbowBlock.Index && contents != SlingshotBlock.Index && contents != BulletBlock.Index && !IsThrowable(contents) && !FirearmIsFirearm(contents) && inventory.GetSlotCount(i) > 0)
					return i;
			}
			return -1;
		}

		void EquipSlot(IInventory inventory, int slotIndex)
		{
			if (inventory.ActiveSlotIndex != slotIndex)
			{
				inventory.ActiveSlotIndex = slotIndex;
				CancelAiming(inventory);
				m_cooldownTimer = 0f;
			}
		}

		// ========== NUEVO MÉTODO: Detener montura completamente ==========
		private void StopMountCompletely()
		{
			if (m_componentRider == null || m_componentRider.Mount == null) return;

			ComponentMount mountComp = m_componentRider.Mount;
			Entity mountEntity = mountComp.Entity;
			ComponentSteedBehavior steed = mountEntity.FindComponent<ComponentSteedBehavior>();
			if (steed != null)
			{
				// Forzar parada inmediata - establecer directamente los valores internos
				// m_speedLevels = { -0.33f, 0f, 0.33f, 0.66f, 1f }
				// Nivel 1 = velocidad 0 (completamente parado)
				steed.m_speedLevel = 1;
				steed.m_speed = 0f;
				steed.m_turnSpeed = 0f;
				steed.SpeedOrder = 0;
				steed.TurnOrder = 0f;
				steed.JumpOrder = 0f;
			}

			// Resetear flag de combate montado
			m_mountedCombatActive = false;
		}

		IInventory FindClothingInventory()
		{
			ComponentCreatureClothing creatureClothing = Entity.FindComponent<ComponentCreatureClothing>();
			if (creatureClothing != null) return creatureClothing;
			ComponentClothing playerClothing = Entity.FindComponent<ComponentClothing>();
			if (playerClothing != null) return playerClothing;
			return null;
		}

		// NUEVO: Destruye bloques verticalmente cuando la criatura está atascada.
		// No depende de herramientas. Usa DestroyCell (partículas + pickables + drops)
		// y PlayImpactSound (sonido según material del bloque).
		private void TryDestroyBlocksWhenStuck()
		{
			if (m_blockDestroyTimer > 0f) return;
			if (m_subsystemTerrain == null) return;

			m_blockDestroyTimer = BlockDestroyInterval;

			// Índices por NOMBRE (sin números hardcodeados, sin diccionarios nuevos)
			int airBlockIndex = BlocksManager.GetBlockIndex("AirBlock", false);
			int bedrockBlockIndex = BlocksManager.GetBlockIndex("BedrockBlock", false);

			Vector3 pos = m_componentCreature.ComponentBody.Position;
			Vector3 forward = m_componentCreature.ComponentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() < 0.0001f) forward = Vector3.UnitZ;
			forward = Vector3.Normalize(forward);

			// Decidir la dirección según la presa
			ComponentCreature target = m_chaseBehavior?.Target;

			// 0 = frente, +1 = arriba, -1 = abajo
			int verticalDir = 0;
			const float VerticalThreshold = 1.5f;

			if (target != null)
			{
				float dy = target.ComponentBody.Position.Y - pos.Y;
				if (dy > VerticalThreshold)
					verticalDir = 1;          // presa arriba
				else if (dy < -VerticalThreshold)
					verticalDir = -1;         // presa abajo
				else
					verticalDir = 0;          // presa al frente (mismo nivel)
			}

			// Celda base según la dirección elegida
			Point3 baseCell;
			if (verticalDir > 0)
			{
				// Arriba: empezar justo por encima de la cabeza
				baseCell = Terrain.ToCell(pos + new Vector3(0f, 1.5f, 0f));
			}
			else if (verticalDir < 0)
			{
				// Abajo: empezar justo por debajo de los pies
				baseCell = Terrain.ToCell(pos + new Vector3(0f, -1.5f, 0f));
			}
			else
			{
				// Frente: 1 celda hacia adelante a la altura del cuerpo
				baseCell = Terrain.ToCell(pos + forward * 1.1f);
			}

			// Destruir 2 bloques consecutivos en la dirección elegida
			for (int i = 0; i < 2; i++)
			{
				int x = baseCell.X;
				int y = baseCell.Y;
				int z = baseCell.Z;

				if (verticalDir > 0)
				{
					// Hacia arriba: y + i
					y = baseCell.Y + i;
				}
				else if (verticalDir < 0)
				{
					// Hacia abajo: y - i
					y = baseCell.Y - i;
				}
				else
				{
					// Frente: el bloque de enfrente (i=0) y el de arriba de ese (i=1)
					y = baseCell.Y + i;
				}

				if (!m_subsystemTerrain.Terrain.IsCellValid(x, y, z)) continue;

				int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
				int contents = Terrain.ExtractContents(cellValue);

				// NO destruir aire ni bedrock (comprobado por nombre)
				if (contents == airBlockIndex || contents == bedrockBlockIndex)
					continue;
				if (contents == 0) continue; // seguridad extra (por si GetBlockIndex devolviera -1)

				Vector3 blockPos = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);

				// Sonido según material (impacto / destrucción)
				if (m_subsystemSoundMaterials != null)
				{
					try { m_subsystemSoundMaterials.PlayImpactSound(cellValue, blockPos, 1.4f); }
					catch { }
				}

				// toolLevel 15 (cualquier bloque), newValue 0 (aire),
				// noDrop=false -> suelta pickables, noParticleSystem=false -> partículas
				try
				{
					m_subsystemTerrain.DestroyCell(15, x, y, z, 0, false, false);
				}
				catch (Exception) { }
			}
		}

		int FindSlingshotSlot(IInventory inventory)
		{
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int slotValue = inventory.GetSlotValue(i);
				if (Terrain.ExtractContents(slotValue) == SlingshotBlock.Index && inventory.GetSlotCount(i) > 0) return i;
			}
			return -1;
		}

		void EnsureSlingshotLoaded(IInventory inventory)
		{
			int slotIndex = inventory.ActiveSlotIndex;
			int slotValue = inventory.GetSlotValue(slotIndex);
			if (slotValue == 0 || Terrain.ExtractContents(slotValue) != SlingshotBlock.Index) return;
			int data = Terrain.ExtractData(slotValue);
			SlingshotBlock.AmmoType currentAmmo = SlingshotBlock.GetAmmoType(data);
			int currentDraw = SlingshotBlock.GetDraw(data);
			if (currentAmmo != SlingshotBlock.AmmoType.Empty && currentDraw == 15) return;

			SlingshotBlock.AmmoType[] ammoTypes = new SlingshotBlock.AmmoType[]
			{
				SlingshotBlock.AmmoType.Stone,
				SlingshotBlock.AmmoType.Snowball,
				SlingshotBlock.AmmoType.BuckshotBall
			};
			SlingshotBlock.AmmoType randomAmmo = ammoTypes[m_random.Int(0, ammoTypes.Length - 1)];

			data = SlingshotBlock.SetAmmoType(data, randomAmmo);
			data = SlingshotBlock.SetDraw(data, 15);
			int newValue = Terrain.MakeBlockValue(SlingshotBlock.Index, 0, data);
			inventory.RemoveSlotItems(slotIndex, 1);
			inventory.AddSlotItems(slotIndex, newValue, 1);
		}
	}
}
