using System;
using Engine;
using Engine.Graphics;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentDigimonBehavior : ComponentBehavior, IUpdateable
	{
		public DigimonType Type { get; set; }

		// Nunca pelea por el movimiento: es aditivo, no reemplaza Chase / Summon.
		public override float ImportanceLevel => 0f;
		public UpdateOrder UpdateOrder => UpdateOrder.Default;

		private ComponentCreature m_componentCreature;
		private ComponentBody m_componentBody;
		private ComponentLocomotion m_componentLocomotion;
		private ComponentCreatureModel m_componentCreatureModel;
		private ComponentNewChaseBehavior m_chase;
		private SubsystemParticles m_subsystemParticles;
		private SubsystemBodies m_subsystemBodies;
		private Random m_random = new Random();

		private float m_boomCooldown;
		private float m_headbuttCooldown;
		private float m_kickCooldown;

		private VeemonHitParticleSystem.VeemonMove m_currentMove;
		private float m_moveTime;
		private float m_nextHitTime;
		private int m_boomHitsLeft;
		private bool m_moveHitDone;
		public VeemonHitParticleSystem.VeemonMove CurrentMove => m_currentMove;
		public float MoveTime => m_moveTime;
		public float MoveProgress
		{
			get
			{
				if (m_currentMove == VeemonHitParticleSystem.VeemonMove.BoomBoom) return MathUtils.Saturate(m_moveTime / 0.5f);
				if (m_currentMove == VeemonHitParticleSystem.VeemonMove.Headbutt) return MathUtils.Saturate(m_moveTime / 0.35f);
				if (m_currentMove == VeemonHitParticleSystem.VeemonMove.HoppingKick) return MathUtils.Saturate(m_moveTime / 0.5f);
				return 0f;
			}
		}

		private float m_babyFlameCooldown;
		private float m_sharpClawCooldown;
		private float m_uppercutCooldown;
		private ComponentCreature m_babyFlamePendingTarget;
		private float m_babyFlamePendingTime;
		private Vector3 m_babyFlamePendingPoint;
		private Vector3 m_babyFlamePendingDir;
		private bool m_babyFlamePending;

		private AgumonHitParticleSystem.AgumonMove m_agumonCurrentMove;
		private float m_agumonMoveTime;
		private float m_agumonNextHitTime;
		private int m_sharpClawHitsLeft;
		private bool m_agumonMoveHitDone;

		public AgumonHitParticleSystem.AgumonMove CurrentAgumonMove => m_agumonCurrentMove;
		public float AgumonMoveTime => m_agumonMoveTime;
		public float AgumonMoveProgress
		{
			get
			{
				if (m_agumonCurrentMove == AgumonHitParticleSystem.AgumonMove.BabyFlame) return MathUtils.Saturate(m_agumonMoveTime / 0.45f);
				if (m_agumonCurrentMove == AgumonHitParticleSystem.AgumonMove.SharpClaw) return MathUtils.Saturate(m_agumonMoveTime / 0.5f);
				if (m_agumonCurrentMove == AgumonHitParticleSystem.AgumonMove.ClawUppercut) return MathUtils.Saturate(m_agumonMoveTime / 0.4f);
				return 0f;
			}
		}

		private float m_rockDamashiiCooldown;
		private float m_soulCrusherCooldown;
		private float m_rowdyCooldown;
		private ComponentCreature m_rockDamashiiPendingTarget;
		private float m_rockDamashiiPendingTime;
		private Vector3 m_rockDamashiiPendingPoint;
		private Vector3 m_rockDamashiiPendingDir;
		private bool m_rockDamashiiPending;

		private ShoutmonHitParticleSystem.ShoutmonMove m_shoutmonCurrentMove;
		private float m_shoutmonMoveTime;
		private float m_shoutmonNextHitTime;
		private int m_rowdyHitsLeft;
		private bool m_shoutmonMoveHitDone;

		public ShoutmonHitParticleSystem.ShoutmonMove CurrentShoutmonMove => m_shoutmonCurrentMove;
		public float ShoutmonMoveTime => m_shoutmonMoveTime;
		public float ShoutmonMoveProgress
		{
			get
			{
				if (m_shoutmonCurrentMove == ShoutmonHitParticleSystem.ShoutmonMove.RockDamashii) return MathUtils.Saturate(m_shoutmonMoveTime / 0.45f);
				if (m_shoutmonCurrentMove == ShoutmonHitParticleSystem.ShoutmonMove.RowdyRocker) return MathUtils.Saturate(m_shoutmonMoveTime / 0.5f);
				if (m_shoutmonCurrentMove == ShoutmonHitParticleSystem.ShoutmonMove.SoulCrusher) return MathUtils.Saturate(m_shoutmonMoveTime / 0.4f);
				return 0f;
			}
		}

		private float m_pyroSphereCooldown;
		private float m_rockBreakerCooldown;
		private float m_wildScratchCooldown;
		private ComponentCreature m_pyroSpherePendingTarget;
		private float m_pyroSpherePendingTime;
		private Vector3 m_pyroSpherePendingPoint;
		private Vector3 m_pyroSpherePendingDir;
		private bool m_pyroSpherePending;

		private GuilmonHitParticleSystem.GuilmonMove m_guilmonCurrentMove;
		private float m_guilmonMoveTime;
		private float m_guilmonNextHitTime;
		private int m_wildScratchHitsLeft;
		private bool m_guilmonMoveHitDone;

		public GuilmonHitParticleSystem.GuilmonMove CurrentGuilmonMove => m_guilmonCurrentMove;
		public float GuilmonMoveTime => m_guilmonMoveTime;
		public float GuilmonMoveProgress
		{
			get
			{
				if (m_guilmonCurrentMove == GuilmonHitParticleSystem.GuilmonMove.PyroSphere) return MathUtils.Saturate(m_guilmonMoveTime / 0.45f);
				if (m_guilmonCurrentMove == GuilmonHitParticleSystem.GuilmonMove.WildScratch) return MathUtils.Saturate(m_guilmonMoveTime / 0.5f);
				if (m_guilmonCurrentMove == GuilmonHitParticleSystem.GuilmonMove.RockBreaker) return MathUtils.Saturate(m_guilmonMoveTime / 0.4f);
				return 0f;
			}
		}

		private float m_ranGumCooldown;
		private float m_jackedHammerCooldown;
		private float m_fireVortexCooldown;

		private GumdramonHitParticleSystem.GumdramonMove m_gumdramonCurrentMove;
		private float m_gumdramonMoveTime;
		private float m_gumdramonNextHitTime;
		private int m_ranGumHitsLeft;
		private bool m_gumdramonMoveHitDone;
		// Lengua: el dano espera a que la lengua llegue (0.07s), como BabyFlame.
		private ComponentCreature m_gumdramonPendingTarget;
		private Vector3 m_gumdramonPendingPoint;
		private Vector3 m_gumdramonPendingDir;
		private float m_gumdramonPendingTime;
		private bool m_gumdramonPending;
		private float m_gumdramonPendingDamage;
		private GumdramonHitParticleSystem.GumdramonMove m_gumdramonPendingMove;
		private float m_gumdramonPendingKnockForward;
		private float m_gumdramonPendingKnockUp;
		public GumdramonHitParticleSystem.GumdramonMove CurrentGumdramonMove => m_gumdramonCurrentMove;
		public float GumdramonMoveTime => m_gumdramonMoveTime;
		public float GumdramonMoveProgress
		{
			get
			{
				if (m_gumdramonCurrentMove == GumdramonHitParticleSystem.GumdramonMove.RanGumBreak) return MathUtils.Saturate(m_gumdramonMoveTime / 0.5f);
				if (m_gumdramonCurrentMove == GumdramonHitParticleSystem.GumdramonMove.JackedHammer) return MathUtils.Saturate(m_gumdramonMoveTime / 0.45f);
				if (m_gumdramonCurrentMove == GumdramonHitParticleSystem.GumdramonMove.FireVortex) return MathUtils.Saturate(m_gumdramonMoveTime / 0.5f);
				return 0f;
			}
		}

		// BetelGammamon: excepcion, Type directo, no es digievolucion de Gammamon.
		private float m_solBlowCooldown;
		private float m_solShotCooldown;
		private ComponentCreature m_solShotPendingTarget;
		private float m_solShotPendingTime;
		private Vector3 m_solShotPendingPoint;
		private Vector3 m_solShotPendingDir;
		private bool m_solShotPending;

		private BetelGammamonHitParticleSystem.BetelMove m_betelCurrentMove;
		private float m_betelMoveTime;
		// Perfil canon: el poder se duplica segun sube su emocion. No es tercera tecnica.
		private float m_betelEmotion;
		private float m_betelNextHitTime;
		private int m_solBlowHitsLeft;
		private bool m_betelMoveHitDone;

		public BetelGammamonHitParticleSystem.BetelMove CurrentBetelMove => m_betelCurrentMove;
		public float BetelMoveTime => m_betelMoveTime;
		public float BetelMoveProgress
		{
			get
			{
				if (m_betelCurrentMove == BetelGammamonHitParticleSystem.BetelMove.SolBlow) return MathUtils.Saturate(m_betelMoveTime / 0.5f);
				if (m_betelCurrentMove == BetelGammamonHitParticleSystem.BetelMove.SolShot) return MathUtils.Saturate(m_betelMoveTime / 0.45f);
				return 0f;
			}
		}

		// Gaomon: sin digievolucion, Type directo. Sin proyectil, los 3 son melee.
		private float m_gaoRushCooldown;
		private float m_doubleBackhandCooldown;
		private float m_rollingUpperCooldown;

		private GaomonHitParticleSystem.GaomonMove m_gaomonCurrentMove;
		private float m_gaomonMoveTime;
		private float m_gaomonNextHitTime;
		private int m_gaoRushHitsLeft;
		private bool m_gaomonMoveHitDone;
		private int m_doubleBackhandHitsLeft;
		private float m_tornadoSpawnTimer;
		private float m_tornadoNextDamageTime;
		private DynamicArray<ComponentBody> m_tornadoBodies = new DynamicArray<ComponentBody>();

		public GaomonHitParticleSystem.GaomonMove CurrentGaomonMove => m_gaomonCurrentMove;
		public float GaomonMoveTime => m_gaomonMoveTime;
		public float GaomonMoveProgress
		{
			get
			{
				if (m_gaomonCurrentMove == GaomonHitParticleSystem.GaomonMove.GaoRush) return MathUtils.Saturate(m_gaomonMoveTime / 0.55f);
				if (m_gaomonCurrentMove == GaomonHitParticleSystem.GaomonMove.DoubleBackhand) return MathUtils.Saturate(m_gaomonMoveTime / 0.9f);
				if (m_gaomonCurrentMove == GaomonHitParticleSystem.GaomonMove.RollingUpper) return MathUtils.Saturate(m_gaomonMoveTime / 0.45f);
				return 0f;
			}
		}

		// Impmon: sin digievolucion, Type directo. Nada de Beelzemon ni Darkness Claw.
		private float m_nightOfFireCooldown;
		private float m_summonCooldown;
		private float m_dadadadaKickCooldown;
		private float m_darkSongCooldown;
		private float m_nightOfBlizzardCooldown;
		private ComponentCreature m_nightOfFirePendingTarget;
		private float m_nightOfFirePendingTime;
		private Vector3 m_nightOfFirePendingPoint;
		private Vector3 m_nightOfFirePendingDir;
		private bool m_nightOfFirePending;
		private ComponentCreature m_summonPendingTarget;
		private float m_summonPendingTime;
		private Vector3 m_summonPendingPoint;
		private Vector3 m_summonPendingDir;
		private bool m_summonPending;
		private ComponentCreature m_nightOfBlizzardPendingTarget;
		private float m_nightOfBlizzardPendingTime;
		private Vector3 m_nightOfBlizzardPendingPoint;
		private Vector3 m_nightOfBlizzardPendingDir;
		private bool m_nightOfBlizzardPending;

		private ImpmonHitParticleSystem.ImpmonMove m_impmonCurrentMove;
		private float m_impmonMoveTime;
		private bool m_impmonMoveHitDone;
		private float m_impmonNextHitTime;
		private int m_dadadadaHitsLeft;

		public ImpmonHitParticleSystem.ImpmonMove CurrentImpmonMove => m_impmonCurrentMove;
		public float ImpmonMoveTime => m_impmonMoveTime;
		public float ImpmonMoveProgress
		{
			get
			{
				if (m_impmonCurrentMove == ImpmonHitParticleSystem.ImpmonMove.NightOfFire) return MathUtils.Saturate(m_impmonMoveTime / 0.5f);
				if (m_impmonCurrentMove == ImpmonHitParticleSystem.ImpmonMove.Summon) return MathUtils.Saturate(m_impmonMoveTime / 0.6f);
				if (m_impmonCurrentMove == ImpmonHitParticleSystem.ImpmonMove.DadadadaKick) return MathUtils.Saturate(m_impmonMoveTime / 0.55f);
				if (m_impmonCurrentMove == ImpmonHitParticleSystem.ImpmonMove.DarkSong) return MathUtils.Saturate(m_impmonMoveTime / 0.6f);
				if (m_impmonCurrentMove == ImpmonHitParticleSystem.ImpmonMove.NightOfBlizzard) return MathUtils.Saturate(m_impmonMoveTime / 0.55f);
				return 0f;
			}
		}

		// Hawkmon: sin digievolucion, Type directo. Nada de Aquilamon.
		private float m_beakPeckerCooldown;
		private float m_featherSlashCooldown;
		private float m_loopTheHawkCooldown;
		private ComponentCreature m_featherSlashPendingTarget;
		private float m_featherSlashPendingTime;
		private Vector3 m_featherSlashPendingPoint;
		private Vector3 m_featherSlashPendingDir;
		private bool m_featherSlashPending;

		private HawkmonHitParticleSystem.HawkmonMove m_hawkmonCurrentMove;
		private float m_hawkmonMoveTime;
		private float m_hawkmonNextHitTime;
		private int m_beakPeckerHitsLeft;
		private bool m_hawkmonMoveHitDone;

		public HawkmonHitParticleSystem.HawkmonMove CurrentHawkmonMove => m_hawkmonCurrentMove;
		public float HawkmonMoveTime => m_hawkmonMoveTime;
		public float HawkmonMoveProgress
		{
			get
			{
				if (m_hawkmonCurrentMove == HawkmonHitParticleSystem.HawkmonMove.BeakPecker) return MathUtils.Saturate(m_hawkmonMoveTime / 0.5f);
				if (m_hawkmonCurrentMove == HawkmonHitParticleSystem.HawkmonMove.FeatherSlash) return MathUtils.Saturate(m_hawkmonMoveTime / 0.55f);
				if (m_hawkmonCurrentMove == HawkmonHitParticleSystem.HawkmonMove.LoopTheHawk) return MathUtils.Saturate(m_hawkmonMoveTime / 0.6f);
				return 0f;
			}
		}

		// Gabumon: sin digievolucion, Type directo. Nada de Garurumon.
		private float m_petitFireCooldown;
		private float m_hornAttackCooldown;
		private float m_blueCycloneCooldown;
		private ComponentCreature m_petitFirePendingTarget;
		private float m_petitFirePendingTime;
		private Vector3 m_petitFirePendingPoint;
		private Vector3 m_petitFirePendingDir;
		private bool m_petitFirePending;

		private GabumonHitParticleSystem.GabumonMove m_gabumonCurrentMove;
		private float m_gabumonMoveTime;
		private bool m_gabumonMoveHitDone;
		private bool m_hornDashDone;
		private float m_gabumonNextHitTime;
		private int m_blueCycloneHitsLeft;

		public GabumonHitParticleSystem.GabumonMove CurrentGabumonMove => m_gabumonCurrentMove;
		public float GabumonMoveTime => m_gabumonMoveTime;
		public float GabumonMoveProgress
		{
			get
			{
				if (m_gabumonCurrentMove == GabumonHitParticleSystem.GabumonMove.PetitFire) return MathUtils.Saturate(m_gabumonMoveTime / 0.55f);
				if (m_gabumonCurrentMove == GabumonHitParticleSystem.GabumonMove.HornAttack) return MathUtils.Saturate(m_gabumonMoveTime / 0.45f);
				if (m_gabumonCurrentMove == GabumonHitParticleSystem.GabumonMove.BlueCyclone) return MathUtils.Saturate(m_gabumonMoveTime / 0.9f);
				return 0f;
			}
		}
		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			m_componentCreature = Entity.FindComponent<ComponentCreature>(true);
			m_componentBody = Entity.FindComponent<ComponentBody>(true);
			m_componentLocomotion = Entity.FindComponent<ComponentLocomotion>(true);
			m_componentCreatureModel = Entity.FindComponent<ComponentCreatureModel>(true);
			m_chase = Entity.FindComponent<ComponentNewChaseBehavior>();
			m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
			m_subsystemBodies = Project.FindSubsystem<SubsystemBodies>(true);

			// Unico diccionario: Type como enum, nada de string / int para el tipo.
			Type = valuesDictionary.GetValue<DigimonType>("Type");
		}

		public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap)
		{
			valuesDictionary.SetValue<DigimonType>("Type", Type);
		}

		public void Update(float dt)
		{
			if (m_componentCreature == null || m_componentCreature.ComponentHealth == null || m_componentCreature.ComponentHealth.Health <= 0f)
			{
				return;
			}

			// Petit Fire: el daño llega cuando la llama azul llega, no cuando sale. Igual que Baby Flame.
			if (m_petitFirePending)
			{
				m_petitFirePendingTime -= dt;
				if (m_petitFirePendingTime <= 0f)
				{
					m_petitFirePending = false;
					ComponentCreature pendingTarget = m_petitFirePendingTarget;
					Vector3 pendingPoint = m_petitFirePendingPoint;
					Vector3 pendingDir = m_petitFirePendingDir;
					m_petitFirePendingTarget = null;
					if (pendingTarget != null && pendingTarget.ComponentHealth != null && pendingTarget.ComponentHealth.Health > 0f)
					{
						ApplyPetitFireImpact(pendingTarget, pendingPoint, pendingDir);
					}
				}
			}

			// Feather Slash: el daño llega cuando la pluma boomerang llega, no cuando sale.
			if (m_featherSlashPending)
			{
				m_featherSlashPendingTime -= dt;
				if (m_featherSlashPendingTime <= 0f)
				{
					m_featherSlashPending = false;
					ComponentCreature pendingTarget = m_featherSlashPendingTarget;
					Vector3 pendingPoint = m_featherSlashPendingPoint;
					Vector3 pendingDir = m_featherSlashPendingDir;
					m_featherSlashPendingTarget = null;
					if (pendingTarget != null && pendingTarget.ComponentHealth != null && pendingTarget.ComponentHealth.Health > 0f)
					{
						ApplyFeatherSlashImpact(pendingTarget, pendingPoint, pendingDir);
					}
				}
			}

			// Night of Fire: el daño llega cuando la bolita negra llega, no cuando sale.
			if (m_nightOfFirePending)
			{
				m_nightOfFirePendingTime -= dt;
				if (m_nightOfFirePendingTime <= 0f)
				{
					m_nightOfFirePending = false;
					ComponentCreature pendingTarget = m_nightOfFirePendingTarget;
					Vector3 pendingPoint = m_nightOfFirePendingPoint;
					Vector3 pendingDir = m_nightOfFirePendingDir;
					m_nightOfFirePendingTarget = null;
					if (pendingTarget != null && pendingTarget.ComponentHealth != null && pendingTarget.ComponentHealth.Health > 0f)
					{
						ApplyNightOfFireImpact(pendingTarget, pendingPoint, pendingDir);
					}
				}
			}

			// Summon: el daño llega cuando la bola gigante llega, no cuando sale.
			if (m_summonPending)
			{
				m_summonPendingTime -= dt;
				if (m_summonPendingTime <= 0f)
				{
					m_summonPending = false;
					ComponentCreature pendingTarget = m_summonPendingTarget;
					Vector3 pendingPoint = m_summonPendingPoint;
					Vector3 pendingDir = m_summonPendingDir;
					m_summonPendingTarget = null;
					if (pendingTarget != null && pendingTarget.ComponentHealth != null && pendingTarget.ComponentHealth.Health > 0f)
					{
						ApplySummonImpact(pendingTarget, pendingPoint, pendingDir);
					}
				}
			}

			// Night of Blizzard: el daño llega cuando los fragmentos llegan, no cuando salen.
			if (m_nightOfBlizzardPending)
			{
				m_nightOfBlizzardPendingTime -= dt;
				if (m_nightOfBlizzardPendingTime <= 0f)
				{
					m_nightOfBlizzardPending = false;
					ComponentCreature pendingTarget = m_nightOfBlizzardPendingTarget;
					Vector3 pendingPoint = m_nightOfBlizzardPendingPoint;
					Vector3 pendingDir = m_nightOfBlizzardPendingDir;
					m_nightOfBlizzardPendingTarget = null;
					if (pendingTarget != null && pendingTarget.ComponentHealth != null && pendingTarget.ComponentHealth.Health > 0f)
					{
						ApplyNightOfBlizzardImpact(pendingTarget, pendingPoint, pendingDir);
					}
				}
			}

			// Pyro Sphere: el daño llega cuando el particle llega, no cuando sale.
			if (m_pyroSpherePending)
			{
				m_pyroSpherePendingTime -= dt;
				if (m_pyroSpherePendingTime <= 0f)
				{
					m_pyroSpherePending = false;
					ComponentCreature pendingTarget = m_pyroSpherePendingTarget;
					Vector3 pendingPoint = m_pyroSpherePendingPoint;
					Vector3 pendingDir = m_pyroSpherePendingDir;
					m_pyroSpherePendingTarget = null;
					if (pendingTarget != null && pendingTarget.ComponentHealth != null && pendingTarget.ComponentHealth.Health > 0f)
					{
						ApplyPyroSphereImpact(pendingTarget, pendingPoint, pendingDir);
					}
				}
			}

			// Sol Shot: el daño llega cuando la bola llega, no cuando sale.
			if (m_solShotPending)
			{
				m_solShotPendingTime -= dt;
				if (m_solShotPendingTime <= 0f)
				{
					m_solShotPending = false;
					ComponentCreature pendingTarget = m_solShotPendingTarget;
					Vector3 pendingPoint = m_solShotPendingPoint;
					Vector3 pendingDir = m_solShotPendingDir;
					m_solShotPendingTarget = null;
					if (pendingTarget != null && pendingTarget.ComponentHealth != null && pendingTarget.ComponentHealth.Health > 0f)
					{
						ApplySolShotImpact(pendingTarget, pendingPoint, pendingDir);
					}
				}
			}

			// Rock Damashii: el daño llega cuando el particle llega, no cuando sale.
			if (m_rockDamashiiPending)
			{
				m_rockDamashiiPendingTime -= dt;
				if (m_rockDamashiiPendingTime <= 0f)
				{
					m_rockDamashiiPending = false;
					ComponentCreature pendingTarget = m_rockDamashiiPendingTarget;
					Vector3 pendingPoint = m_rockDamashiiPendingPoint;
					Vector3 pendingDir = m_rockDamashiiPendingDir;
					m_rockDamashiiPendingTarget = null;
					if (pendingTarget != null && pendingTarget.ComponentHealth != null && pendingTarget.ComponentHealth.Health > 0f)
					{
						ApplyRockDamashiiImpact(pendingTarget, pendingPoint, pendingDir);
					}
				}
			}

			// Baby Flame: el daño llega cuando el particle llega, no cuando sale.
			if (m_babyFlamePending)
			{
				m_babyFlamePendingTime -= dt;
				if (m_babyFlamePendingTime <= 0f)
				{
					m_babyFlamePending = false;
					ComponentCreature pendingTarget = m_babyFlamePendingTarget;
					Vector3 pendingPoint = m_babyFlamePendingPoint;
					Vector3 pendingDir = m_babyFlamePendingDir;
					m_babyFlamePendingTarget = null;
					if (pendingTarget != null && pendingTarget.ComponentHealth != null && pendingTarget.ComponentHealth.Health > 0f)
					{
						ApplyBabyFlameImpact(pendingTarget, pendingPoint, pendingDir);
					}
				}
			}

			if (Type == DigimonType.Veemon)
			{
				if (m_boomCooldown > 0f) m_boomCooldown -= dt;
				if (m_headbuttCooldown > 0f) m_headbuttCooldown -= dt;
				if (m_kickCooldown > 0f) m_kickCooldown -= dt;

				if (m_currentMove != VeemonHitParticleSystem.VeemonMove.None)
				{
					UpdateCurrentMove(dt);
					return;
				}

				ComponentCreature target = GetTarget();
				if (target == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f)
				{
					return;
				}

				float distance = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);

				if (m_kickCooldown <= 0f && distance >= 1.8f && distance <= 3.8f)
				{
					StartMove(VeemonHitParticleSystem.VeemonMove.HoppingKick);
				}
				else if (m_headbuttCooldown <= 0f && distance <= 2.6f)
				{
					StartMove(VeemonHitParticleSystem.VeemonMove.Headbutt);
				}
				else if (m_boomCooldown <= 0f && distance <= 2.0f)
				{
					StartMove(VeemonHitParticleSystem.VeemonMove.BoomBoom);
				}
			}
			else if (Type == DigimonType.Agumon)
			{
				if (m_babyFlameCooldown > 0f) m_babyFlameCooldown -= dt;
				if (m_sharpClawCooldown > 0f) m_sharpClawCooldown -= dt;
				if (m_uppercutCooldown > 0f) m_uppercutCooldown -= dt;

				if (m_agumonCurrentMove != AgumonHitParticleSystem.AgumonMove.None)
				{
					UpdateCurrentMove(dt);
					return;
				}

				ComponentCreature target = GetTarget();
				if (target == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f)
				{
					return;
				}

				float distance = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);

				if (m_babyFlameCooldown <= 0f && distance >= 3f && distance <= 7f)
				{
					StartMove(AgumonHitParticleSystem.AgumonMove.BabyFlame);
				}
				else if (m_sharpClawCooldown <= 0f && distance <= 2.2f)
				{
					StartMove(AgumonHitParticleSystem.AgumonMove.SharpClaw);
				}
				else if (m_uppercutCooldown <= 0f && distance <= 2.6f)
				{
					StartMove(AgumonHitParticleSystem.AgumonMove.ClawUppercut);
				}
			}

			else if (Type == DigimonType.Shoutmon)
			{
				if (m_rockDamashiiCooldown > 0f) m_rockDamashiiCooldown -= dt;
				if (m_soulCrusherCooldown > 0f) m_soulCrusherCooldown -= dt;
				if (m_rowdyCooldown > 0f) m_rowdyCooldown -= dt;

				if (m_shoutmonCurrentMove != ShoutmonHitParticleSystem.ShoutmonMove.None)
				{
					UpdateCurrentMove(dt);
					return;
				}

				ComponentCreature target = GetTarget();
				if (target == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f)
				{
					return;
				}

				float distance = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);

				if (m_rockDamashiiCooldown <= 0f && distance >= 3f && distance <= 7f)
				{
					StartMove(ShoutmonHitParticleSystem.ShoutmonMove.RockDamashii);
				}
				else if (m_soulCrusherCooldown <= 0f && distance <= 2.6f)
				{
					StartMove(ShoutmonHitParticleSystem.ShoutmonMove.SoulCrusher);
				}
				else if (m_rowdyCooldown <= 0f && distance <= 2.2f)
				{
					StartMove(ShoutmonHitParticleSystem.ShoutmonMove.RowdyRocker);
				}
			}

			else if (Type == DigimonType.Guilmon)
			{
				if (m_pyroSphereCooldown > 0f) m_pyroSphereCooldown -= dt;
				if (m_rockBreakerCooldown > 0f) m_rockBreakerCooldown -= dt;
				if (m_wildScratchCooldown > 0f) m_wildScratchCooldown -= dt;

				if (m_guilmonCurrentMove != GuilmonHitParticleSystem.GuilmonMove.None)
				{
					UpdateCurrentMove(dt);
					return;
				}

				ComponentCreature target = GetTarget();
				if (target == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f)
				{
					return;
				}

				float distance = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);

				if (m_pyroSphereCooldown <= 0f && distance >= 3f && distance <= 7f)
				{
					StartMove(GuilmonHitParticleSystem.GuilmonMove.PyroSphere);
				}
				else if (m_rockBreakerCooldown <= 0f && distance <= 2.6f)
				{
					StartMove(GuilmonHitParticleSystem.GuilmonMove.RockBreaker);
				}
				else if (m_wildScratchCooldown <= 0f && distance <= 2.2f)
				{
					StartMove(GuilmonHitParticleSystem.GuilmonMove.WildScratch);
				}
			}

			else if (Type == DigimonType.Gumdramon)
			{
				if (m_ranGumCooldown > 0f) m_ranGumCooldown -= dt;
				if (m_jackedHammerCooldown > 0f) m_jackedHammerCooldown -= dt;
				if (m_fireVortexCooldown > 0f) m_fireVortexCooldown -= dt;

				if (m_gumdramonCurrentMove != GumdramonHitParticleSystem.GumdramonMove.None)
				{
					UpdateCurrentMove(dt);
					return;
				}

				ComponentCreature target = GetTarget();
				if (target == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f)
				{
					return;
				}

				float distance = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);

				if (m_jackedHammerCooldown <= 0f && distance >= 1.8f && distance <= 4f)
				{
					StartMove(GumdramonHitParticleSystem.GumdramonMove.JackedHammer);
				}
				else if (m_fireVortexCooldown <= 0f && distance <= 3.5f)
				{
					StartMove(GumdramonHitParticleSystem.GumdramonMove.FireVortex);
				}
				else if (m_ranGumCooldown <= 0f && distance <= 3.5f)
				{
					StartMove(GumdramonHitParticleSystem.GumdramonMove.RanGumBreak);
				}
			}

			else if (Type == DigimonType.BetelGammamon)
			{
				if (m_solBlowCooldown > 0f) m_solBlowCooldown -= dt;
				if (m_solShotCooldown > 0f) m_solShotCooldown -= dt;
				if (m_betelEmotion > 0f) m_betelEmotion = Math.Max(0f, m_betelEmotion - dt * 0.04f);

				if (m_betelCurrentMove != BetelGammamonHitParticleSystem.BetelMove.None)
				{
					UpdateCurrentMove(dt);
					return;
				}

				ComponentCreature target = GetTarget();
				if (target == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f)
				{
					return;
				}

				float distance = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);

				if (m_solShotCooldown <= 0f && distance >= 3f && distance <= 7f)
				{
					StartMove(BetelGammamonHitParticleSystem.BetelMove.SolShot);
				}
				else if (m_solBlowCooldown <= 0f && distance <= 2.6f)
				{
					StartMove(BetelGammamonHitParticleSystem.BetelMove.SolBlow);
				}
			}

			else if (Type == DigimonType.Gaomon)
			{
				if (m_gaoRushCooldown > 0f) m_gaoRushCooldown -= dt;
				if (m_doubleBackhandCooldown > 0f) m_doubleBackhandCooldown -= dt;
				if (m_rollingUpperCooldown > 0f) m_rollingUpperCooldown -= dt;

				if (m_gaomonCurrentMove != GaomonHitParticleSystem.GaomonMove.None)
				{
					UpdateCurrentMove(dt);
					return;
				}

				ComponentCreature target = GetTarget();
				if (target == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f)
				{
					return;
				}

				float distance = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);

				// Finisher primero: Rolling Upper necesita carrera, Double es spin cerca, Gao Rush es combo cerca.
				if (m_rollingUpperCooldown <= 0f && distance >= 1.8f && distance <= 3.5f)
				{
					StartMove(GaomonHitParticleSystem.GaomonMove.RollingUpper);
				}
				else if (m_doubleBackhandCooldown <= 0f && distance <= 2.8f)
				{
					StartMove(GaomonHitParticleSystem.GaomonMove.DoubleBackhand);
				}
				else if (m_gaoRushCooldown <= 0f && distance <= 2.2f)
				{
					StartMove(GaomonHitParticleSystem.GaomonMove.GaoRush);
				}
			}

			else if (Type == DigimonType.Impmon)
			{
				if (m_nightOfFireCooldown > 0f) m_nightOfFireCooldown -= dt;
				if (m_summonCooldown > 0f) m_summonCooldown -= dt;
				if (m_dadadadaKickCooldown > 0f) m_dadadadaKickCooldown -= dt;
				if (m_darkSongCooldown > 0f) m_darkSongCooldown -= dt;
				if (m_nightOfBlizzardCooldown > 0f) m_nightOfBlizzardCooldown -= dt;

				if (m_impmonCurrentMove != ImpmonHitParticleSystem.ImpmonMove.None)
				{
					UpdateCurrentMove(dt);
					return;
				}

				ComponentCreature target = GetTarget();
				if (target == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f)
				{
					return;
				}

				float distance = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);

				// Summon primero: es la signature, mas fuerte, necesita distancia para invocar.
				// Cerca manda la patada, a media distancia el grito que atrae.
				if (m_summonCooldown <= 0f && distance >= 3f && distance <= 7f)
				{
					StartMove(ImpmonHitParticleSystem.ImpmonMove.Summon);
				}
				else if (m_nightOfBlizzardCooldown <= 0f && distance >= 3f && distance <= 7f)
				{
					StartMove(ImpmonHitParticleSystem.ImpmonMove.NightOfBlizzard);
				}
				else if (m_darkSongCooldown <= 0f && distance >= 2.5f && distance <= 5.5f)
				{
					StartMove(ImpmonHitParticleSystem.ImpmonMove.DarkSong);
				}
				else if (m_dadadadaKickCooldown <= 0f && distance <= 2.4f)
				{
					StartMove(ImpmonHitParticleSystem.ImpmonMove.DadadadaKick);
				}
				else if (m_nightOfFireCooldown <= 0f && distance <= 6f)
				{
					StartMove(ImpmonHitParticleSystem.ImpmonMove.NightOfFire);
				}
			}

			else if (Type == DigimonType.Hawkmon)
			{
				if (m_beakPeckerCooldown > 0f) m_beakPeckerCooldown -= dt;
				if (m_featherSlashCooldown > 0f) m_featherSlashCooldown -= dt;
				if (m_loopTheHawkCooldown > 0f) m_loopTheHawkCooldown -= dt;

				if (m_hawkmonCurrentMove != HawkmonHitParticleSystem.HawkmonMove.None)
				{
					UpdateCurrentMove(dt);
					return;
				}

				ComponentCreature target = GetTarget();
				if (target == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f)
				{
					return;
				}

				float distance = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);

				// Feather Slash primero: es la Special, mas fuerte, necesita distancia para tirar el boomerang.
				if (m_featherSlashCooldown <= 0f && distance >= 3f && distance <= 7f)
				{
					StartMove(HawkmonHitParticleSystem.HawkmonMove.FeatherSlash);
				}
				else if (m_loopTheHawkCooldown <= 0f && distance >= 1.8f && distance <= 3.2f)
				{
					StartMove(HawkmonHitParticleSystem.HawkmonMove.LoopTheHawk);
				}
				else if (m_beakPeckerCooldown <= 0f && distance <= 2.2f)
				{
					StartMove(HawkmonHitParticleSystem.HawkmonMove.BeakPecker);
				}
			}

			else if (Type == DigimonType.Gabumon)
			{
				if (m_petitFireCooldown > 0f) m_petitFireCooldown -= dt;
				if (m_hornAttackCooldown > 0f) m_hornAttackCooldown -= dt;
				if (m_blueCycloneCooldown > 0f) m_blueCycloneCooldown -= dt;

				if (m_gabumonCurrentMove != GabumonHitParticleSystem.GabumonMove.None)
				{
					UpdateCurrentMove(dt);
					return;
				}

				ComponentCreature target = GetTarget();
				if (target == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f)
				{
					return;
				}

				float distance = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);

				// Petit Fire primero: es la Signature, mas fuerte, necesita distancia para soplar.
				if (m_petitFireCooldown <= 0f && distance >= 3f && distance <= 7f)
				{
					StartMove(GabumonHitParticleSystem.GabumonMove.PetitFire);
				}
				else if (m_blueCycloneCooldown <= 0f && distance <= 2.8f)
				{
					StartMove(GabumonHitParticleSystem.GabumonMove.BlueCyclone);
				}
				else if (m_hornAttackCooldown <= 0f && distance <= 2.6f)
				{
					StartMove(GabumonHitParticleSystem.GabumonMove.HornAttack);
				}
			}
		}

		private ComponentCreature GetTarget()
		{
			return m_chase != null ? m_chase.Target : null;
		}

		private void StartMove(VeemonHitParticleSystem.VeemonMove move)
		{
			m_currentMove = move;
			m_moveTime = 0f;
			m_moveHitDone = false;

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			if (m_componentCreatureModel != null)
			{
				m_componentCreatureModel.AttackOrder = true;
			}

			if (move == VeemonHitParticleSystem.VeemonMove.BoomBoom)
			{
				// Bunbun Punch: 3 golpes rapidos con ambos puños.
				m_boomCooldown = 3.5f;
				m_boomHitsLeft = 3;
				m_nextHitTime = 0.05f;
			}
			else if (move == VeemonHitParticleSystem.VeemonMove.Headbutt)
			{
				// V-mon Head: embestida + cabezazo.
				m_headbuttCooldown = 6f;
				m_componentBody.ApplyImpulse(forward * 2.5f);
			}
			else if (move == VeemonHitParticleSystem.VeemonMove.HoppingKick)
			{
				// Hopping Kick: salto + patada con ambos pies.
				m_kickCooldown = 5f;
				if (m_componentLocomotion != null)
				{
					m_componentLocomotion.JumpOrder = 1f;
				}
				m_componentBody.ApplyImpulse(forward * 2f + new Vector3(0f, 2f, 0f));
			}
		}

		private void UpdateCurrentMove(float dt)
		{
			if (Type == DigimonType.Veemon)
			{
				m_moveTime += dt;

				if (m_componentCreatureModel != null)
				{
					m_componentCreatureModel.AttackOrder = true;
				}
				if (m_currentMove == VeemonHitParticleSystem.VeemonMove.HoppingKick && m_moveTime < 0.12f && m_componentLocomotion != null)
				{
					m_componentLocomotion.JumpOrder = 1f;
				}

				if (m_currentMove == VeemonHitParticleSystem.VeemonMove.BoomBoom)
				{
					if (m_boomHitsLeft > 0 && m_moveTime >= m_nextHitTime)
					{
						ApplyVeemonHit(0.05f, 2.2f, VeemonHitParticleSystem.VeemonMove.BoomBoom, 1f, 0.5f);
						m_boomHitsLeft--;
						m_nextHitTime += 0.15f;
					}
					if (m_moveTime >= 0.5f)
					{
						EndMove();
					}
				}
				else if (m_currentMove == VeemonHitParticleSystem.VeemonMove.Headbutt)
				{
					if (!m_moveHitDone && m_moveTime >= 0.12f)
					{
						ApplyVeemonHit(0.20f, 2.8f, VeemonHitParticleSystem.VeemonMove.Headbutt, 2.5f, 1.5f);
						m_moveHitDone = true;
					}
					if (m_moveTime >= 0.35f)
					{
						EndMove();
					}
				}
				else if (m_currentMove == VeemonHitParticleSystem.VeemonMove.HoppingKick)
				{
					if (!m_moveHitDone && m_moveTime >= 0.22f)
					{
						ApplyVeemonHit(0.13f, 3f, VeemonHitParticleSystem.VeemonMove.HoppingKick, 2f, 2.5f);
						m_moveHitDone = true;
					}
					if (m_moveTime >= 0.5f)
					{
						EndMove();
					}
				}
			}
			else if (Type == DigimonType.Agumon)
			{
				m_agumonMoveTime += dt;

				if (m_componentCreatureModel != null)
				{
					m_componentCreatureModel.AttackOrder = true;
				}

				if (m_agumonCurrentMove == AgumonHitParticleSystem.AgumonMove.BabyFlame)
				{
					if (!m_agumonMoveHitDone && m_agumonMoveTime >= 0.18f)
					{
						FireBabyFlame();
						m_agumonMoveHitDone = true;
					}
					if (m_agumonMoveTime >= 0.45f)
					{
						EndMove();
					}
				}
				else if (m_agumonCurrentMove == AgumonHitParticleSystem.AgumonMove.SharpClaw)
				{
					if (m_sharpClawHitsLeft > 0 && m_agumonMoveTime >= m_agumonNextHitTime)
					{
						ApplyAgumonHit(0.07f, 2.2f, AgumonHitParticleSystem.AgumonMove.SharpClaw, 1f, 0.5f);
						m_sharpClawHitsLeft--;
						m_agumonNextHitTime += 0.15f;
					}
					if (m_agumonMoveTime >= 0.5f)
					{
						EndMove();
					}
				}
				else if (m_agumonCurrentMove == AgumonHitParticleSystem.AgumonMove.ClawUppercut)
				{
					if (!m_agumonMoveHitDone && m_agumonMoveTime >= 0.15f)
					{
						ApplyAgumonHit(0.18f, 2.8f, AgumonHitParticleSystem.AgumonMove.ClawUppercut, 3f, 6f);
						m_agumonMoveHitDone = true;
					}
					if (m_agumonMoveTime >= 0.4f)
					{
						EndMove();
					}
				}
			}
			else if (Type == DigimonType.Shoutmon)
			{
				m_shoutmonMoveTime += dt;

				if (m_componentCreatureModel != null)
				{
					m_componentCreatureModel.AttackOrder = true;
				}

				if (m_shoutmonCurrentMove == ShoutmonHitParticleSystem.ShoutmonMove.RockDamashii)
				{
					if (!m_shoutmonMoveHitDone && m_shoutmonMoveTime >= 0.18f)
					{
						FireRockDamashii();
						m_shoutmonMoveHitDone = true;
					}
					if (m_shoutmonMoveTime >= 0.45f)
					{
						EndMove();
					}
				}
				else if (m_shoutmonCurrentMove == ShoutmonHitParticleSystem.ShoutmonMove.RowdyRocker)
				{
					if (m_rowdyHitsLeft > 0 && m_shoutmonMoveTime >= m_shoutmonNextHitTime)
					{
						ApplyShoutmonHit(0.06f, 2.2f, ShoutmonHitParticleSystem.ShoutmonMove.RowdyRocker, 1f, 0.5f);
						m_rowdyHitsLeft--;
						m_shoutmonNextHitTime += 0.15f;
					}
					if (m_shoutmonMoveTime >= 0.5f)
					{
						EndMove();
					}
				}
				else if (m_shoutmonCurrentMove == ShoutmonHitParticleSystem.ShoutmonMove.SoulCrusher)
				{
					if (!m_shoutmonMoveHitDone && m_shoutmonMoveTime >= 0.15f)
					{
						ApplyShoutmonHit(0.22f, 2.6f, ShoutmonHitParticleSystem.ShoutmonMove.SoulCrusher, 3f, 1f);
						m_shoutmonMoveHitDone = true;
					}
					if (m_shoutmonMoveTime >= 0.4f)
					{
						EndMove();
					}
				}
			}
			else if (Type == DigimonType.Guilmon)
			{
				m_guilmonMoveTime += dt;

				if (m_componentCreatureModel != null)
				{
					m_componentCreatureModel.AttackOrder = true;
				}

				if (m_guilmonCurrentMove == GuilmonHitParticleSystem.GuilmonMove.PyroSphere)
				{
					if (!m_guilmonMoveHitDone && m_guilmonMoveTime >= 0.18f)
					{
						FirePyroSphere();
						m_guilmonMoveHitDone = true;
					}
					if (m_guilmonMoveTime >= 0.45f)
					{
						EndMove();
					}
				}
				else if (m_guilmonCurrentMove == GuilmonHitParticleSystem.GuilmonMove.WildScratch)
				{
					if (m_guilmonMoveTime < 0.12f && m_componentLocomotion != null)
					{
						m_componentLocomotion.JumpOrder = 1f;
					}
					if (m_wildScratchHitsLeft > 0 && m_guilmonMoveTime >= m_guilmonNextHitTime)
					{
						ApplyGuilmonHit(0.06f, 2.2f, GuilmonHitParticleSystem.GuilmonMove.WildScratch, 1f, 0.5f);
						m_wildScratchHitsLeft--;
						m_guilmonNextHitTime += 0.15f;
					}
					if (m_guilmonMoveTime >= 0.5f)
					{
						EndMove();
					}
				}
				else if (m_guilmonCurrentMove == GuilmonHitParticleSystem.GuilmonMove.RockBreaker)
				{
					if (!m_guilmonMoveHitDone && m_guilmonMoveTime >= 0.15f)
					{
						ApplyGuilmonHit(0.23f, 2.6f, GuilmonHitParticleSystem.GuilmonMove.RockBreaker, 3f, 1f);
						m_guilmonMoveHitDone = true;
					}
					if (m_guilmonMoveTime >= 0.4f)
					{
						EndMove();
					}
				}
			}
			else if (Type == DigimonType.Gumdramon)
			{
				m_gumdramonMoveTime += dt;

				// Si la lengua ya salio, esperamos a que llegue para pegar.
				if (m_gumdramonPending)
				{
					m_gumdramonPendingTime -= dt;
					if (m_gumdramonPendingTime <= 0f)
					{
						m_gumdramonPending = false;
						ApplyGumdramonPendingHit();
					}
				}

				if (m_componentCreatureModel != null)
				{
					m_componentCreatureModel.AttackOrder = true;
				}

				if (m_gumdramonCurrentMove == GumdramonHitParticleSystem.GumdramonMove.RanGumBreak)
				{
					if (m_ranGumHitsLeft > 0 && m_gumdramonMoveTime >= m_gumdramonNextHitTime)
					{
						// Ya no pega directo: dispara la lengua, el dano llega a los 0.07s.
						FireTongue(0.06f, 3.5f, GumdramonHitParticleSystem.GumdramonMove.RanGumBreak, 1f, 0.5f);
						m_ranGumHitsLeft--;
						m_gumdramonNextHitTime += 0.15f;
					}
					if (m_gumdramonMoveTime >= 0.5f)
					{
						EndMove();
					}
				}
				else if (m_gumdramonCurrentMove == GumdramonHitParticleSystem.GumdramonMove.JackedHammer)
				{
					if (m_gumdramonMoveTime < 0.12f && m_componentLocomotion != null)
					{
						m_componentLocomotion.JumpOrder = 1f;
					}
					if (!m_gumdramonMoveHitDone && m_gumdramonMoveTime >= 0.20f)
					{
						FireTongue(0.24f, 4f, GumdramonHitParticleSystem.GumdramonMove.JackedHammer, 3f, 2f);
						m_gumdramonMoveHitDone = true;
					}
					if (m_gumdramonMoveTime >= 0.45f)
					{
						EndMove();
					}
				}
				else if (m_gumdramonCurrentMove == GumdramonHitParticleSystem.GumdramonMove.FireVortex)
				{
					if (m_gumdramonMoveTime < 0.15f && m_componentLocomotion != null)
					{
						m_componentLocomotion.JumpOrder = 1f;
					}
					if (!m_gumdramonMoveHitDone && m_gumdramonMoveTime >= 0.20f)
					{
						FireTongue(0.22f, 3.5f, GumdramonHitParticleSystem.GumdramonMove.FireVortex, 2.5f, 1f);
						m_gumdramonMoveHitDone = true;
					}
					if (m_gumdramonMoveTime >= 0.5f)
					{
						EndMove();
					}
				}
			}

			else if (Type == DigimonType.BetelGammamon)
			{
				m_betelMoveTime += dt;

				if (m_componentCreatureModel != null)
				{
					m_componentCreatureModel.AttackOrder = true;
				}

				if (m_betelCurrentMove == BetelGammamonHitParticleSystem.BetelMove.SolShot)
				{
					if (!m_betelMoveHitDone && m_betelMoveTime >= 0.18f)
					{
						FireSolShot();
						m_betelMoveHitDone = true;
					}
					if (m_betelMoveTime >= 0.45f)
					{
						EndMove();
					}
				}
				else if (m_betelCurrentMove == BetelGammamonHitParticleSystem.BetelMove.SolBlow)
				{
					if (m_solBlowHitsLeft > 0 && m_betelMoveTime >= m_betelNextHitTime)
					{
						ApplyBetelHit(0.15f, 2.6f, BetelGammamonHitParticleSystem.BetelMove.SolBlow, 1.5f, 0.5f);
						m_solBlowHitsLeft--;
						m_betelNextHitTime += 0.15f;
					}
					if (m_betelMoveTime >= 0.5f)
					{
						EndMove();
					}
				}
			}
			else if (Type == DigimonType.Gaomon)
			{
				m_gaomonMoveTime += dt;

				if (m_componentCreatureModel != null)
				{
					m_componentCreatureModel.AttackOrder = true;
				}

				if (m_gaomonCurrentMove == GaomonHitParticleSystem.GaomonMove.GaoRush)
				{
					// Lluvia de puños: 4 golpes rapidos.
					if (m_gaoRushHitsLeft > 0 && m_gaomonMoveTime >= m_gaomonNextHitTime)
					{
						ApplyGaomonHit(0.05f, 2.2f, GaomonHitParticleSystem.GaomonMove.GaoRush, 1f, 0.3f);
						m_gaoRushHitsLeft--;
						m_gaomonNextHitTime += 0.12f;
					}
					if (m_gaomonMoveTime >= 0.55f)
					{
						EndMove();
					}
				}
				else if (m_gaomonCurrentMove == GaomonHitParticleSystem.GaomonMove.DoubleBackhand)
				{
					if (m_componentBody != null)
					{
						m_componentBody.Rotation *= Quaternion.CreateFromAxisAngle(Vector3.UnitY, 13f * dt);
					}

					m_tornadoSpawnTimer -= dt;
					if (m_tornadoSpawnTimer <= 0f)
					{
						SpawnTornado();
						m_tornadoSpawnTimer = 0.08f;
					}

					// DANO DE AREA, no 2 punos: cada 0.15s todo lo que esta DENTRO del tornado toma dano.
					// 6 ticks x 0.04 = 0.24 total, parecido al 0.20 de antes, pero garantizado si se queda adentro.
					if (m_gaomonMoveTime >= m_tornadoNextDamageTime)
					{
						ApplyTornadoDamage();
						m_tornadoNextDamageTime += 0.15f;
					}
					if (m_gaomonMoveTime >= 0.9f)
					{
						EndMove();
					}
				}
				else if (m_gaomonCurrentMove == GaomonHitParticleSystem.GaomonMove.RollingUpper)
				{
					if (m_gaomonMoveTime < 0.12f && m_componentLocomotion != null)
					{
						m_componentLocomotion.JumpOrder = 1f;
					}
					if (!m_gaomonMoveHitDone && m_gaomonMoveTime >= 0.20f)
					{
						ApplyGaomonHit(0.22f, 2.6f, GaomonHitParticleSystem.GaomonMove.RollingUpper, 2f, 6f);
						m_gaomonMoveHitDone = true;
					}
					if (m_gaomonMoveTime >= 0.45f)
					{
						EndMove();
					}
				}
			}
			else if (Type == DigimonType.Impmon)
			{
				m_impmonMoveTime += dt;

				if (m_componentCreatureModel != null)
				{
					m_componentCreatureModel.AttackOrder = true;
				}

				if (m_impmonCurrentMove == ImpmonHitParticleSystem.ImpmonMove.NightOfFire)
				{
					if (!m_impmonMoveHitDone && m_impmonMoveTime >= 0.15f)
					{
						FireNightOfFire();
						m_impmonMoveHitDone = true;
					}
					if (m_impmonMoveTime >= 0.5f)
					{
						EndMove();
					}
				}
				else if (m_impmonCurrentMove == ImpmonHitParticleSystem.ImpmonMove.Summon)
				{
					// Summon tarda mas: invoca elementales y despues tira la bola.
					if (!m_impmonMoveHitDone && m_impmonMoveTime >= 0.25f)
					{
						FireSummon();
						m_impmonMoveHitDone = true;
					}
					if (m_impmonMoveTime >= 0.6f)
					{
						EndMove();
					}
				}
				else if (m_impmonCurrentMove == ImpmonHitParticleSystem.ImpmonMove.DadadadaKick)
				{
					// Pataditas continuas en el aire: 4 golpes chicos, no uno grande.
					if (m_dadadadaHitsLeft > 0 && m_impmonMoveTime >= m_impmonNextHitTime)
					{
						ApplyImpmonHit(0.05f, 2.4f, ImpmonHitParticleSystem.ImpmonMove.DadadadaKick, 0.6f, 0.3f);
						m_dadadadaHitsLeft--;
						m_impmonNextHitTime += 0.12f;
					}
					if (m_impmonMoveTime >= 0.55f)
					{
						EndMove();
					}
				}
				else if (m_impmonCurrentMove == ImpmonHitParticleSystem.ImpmonMove.DarkSong)
				{
					// Grito que atrae: nube de oscuridad y jala al enemigo hacia Impmon.
					if (!m_impmonMoveHitDone && m_impmonMoveTime >= 0.3f)
					{
						ApplyImpmonHit(0.12f, 5.5f, ImpmonHitParticleSystem.ImpmonMove.DarkSong, -2.5f, 0.2f);
						m_impmonMoveHitDone = true;
					}
					if (m_impmonMoveTime >= 0.6f)
					{
						EndMove();
					}
				}
				else if (m_impmonCurrentMove == ImpmonHitParticleSystem.ImpmonMove.NightOfBlizzard)
				{
					if (!m_impmonMoveHitDone && m_impmonMoveTime >= 0.18f)
					{
						FireNightOfBlizzard();
						m_impmonMoveHitDone = true;
					}
					if (m_impmonMoveTime >= 0.55f)
					{
						EndMove();
					}
				}
			}

			else if (Type == DigimonType.Hawkmon)
			{
				m_hawkmonMoveTime += dt;

				if (m_componentCreatureModel != null)
				{
					m_componentCreatureModel.AttackOrder = true;
				}

				if (m_hawkmonCurrentMove == HawkmonHitParticleSystem.HawkmonMove.BeakPecker)
				{
					// Carpintero: 4 picotazos rapidos, no 1 golpe.
					if (m_beakPeckerHitsLeft > 0 && m_hawkmonMoveTime >= m_hawkmonNextHitTime)
					{
						ApplyHawkmonHit(0.06f, 2.2f, HawkmonHitParticleSystem.HawkmonMove.BeakPecker, 0.5f, 0.2f);
						m_beakPeckerHitsLeft--;
						m_hawkmonNextHitTime += 0.12f;
					}
					if (m_hawkmonMoveTime >= 0.5f)
					{
						EndMove();
					}
				}
				else if (m_hawkmonCurrentMove == HawkmonHitParticleSystem.HawkmonMove.FeatherSlash)
				{
					if (!m_hawkmonMoveHitDone && m_hawkmonMoveTime >= 0.18f)
					{
						FireFeatherSlash();
						m_hawkmonMoveHitDone = true;
					}
					if (m_hawkmonMoveTime >= 0.55f)
					{
						EndMove();
					}
				}
				else if (m_hawkmonCurrentMove == HawkmonHitParticleSystem.HawkmonMove.LoopTheHawk)
				{
					// Voltereta en el aire y corta con las garras al bajar.
					if (!m_hawkmonMoveHitDone && m_hawkmonMoveTime >= 0.3f)
					{
						ApplyHawkmonHit(0.24f, 2.4f, HawkmonHitParticleSystem.HawkmonMove.LoopTheHawk, 1.5f, 1.5f);
						m_hawkmonMoveHitDone = true;
					}
					if (m_hawkmonMoveTime >= 0.6f)
					{
						EndMove();
					}
				}
			}

			else if (Type == DigimonType.Gabumon)
			{
				m_gabumonMoveTime += dt;

				if (m_componentCreatureModel != null)
				{
					m_componentCreatureModel.AttackOrder = true;
				}

				if (m_gabumonCurrentMove == GabumonHitParticleSystem.GabumonMove.PetitFire)
				{
					if (!m_gabumonMoveHitDone && m_gabumonMoveTime >= 0.18f)
					{
						FirePetitFire();
						m_gabumonMoveHitDone = true;
					}
					if (m_gabumonMoveTime >= 0.55f)
					{
						EndMove();
					}
				}
				else if (m_gabumonCurrentMove == GabumonHitParticleSystem.GabumonMove.HornAttack)
				{
					// Embestida: un empujon corto al inicio para que se sienta que carga con el cuerno.
					if (!m_hornDashDone && m_gabumonMoveTime >= 0.05f)
					{
						Vector3 forward = m_componentBody.Matrix.Forward;
						forward.Y = 0f;
						if (forward.LengthSquared() > 0.001f)
						{
							m_componentBody.ApplyImpulse(Vector3.Normalize(forward) * 3f);
						}
						m_hornDashDone = true;
					}
					if (!m_gabumonMoveHitDone && m_gabumonMoveTime >= 0.20f)
					{
						ApplyGabumonHit(0.20f, 2.6f, GabumonHitParticleSystem.GabumonMove.HornAttack, 2f, 2f);
						m_gabumonMoveHitDone = true;
					}
					if (m_gabumonMoveTime >= 0.45f)
					{
						EndMove();
					}
				}
				else if (m_gabumonCurrentMove == GabumonHitParticleSystem.GabumonMove.BlueCyclone)
				{
					// Gira escupiendo llama azul: 3 golpes girando, congela.
					if (m_blueCycloneHitsLeft > 0 && m_gabumonMoveTime >= m_gabumonNextHitTime)
					{
						ApplyGabumonHit(0.08f, 2.6f, GabumonHitParticleSystem.GabumonMove.BlueCyclone, 0.8f, 0.4f, true); // freeze
						m_blueCycloneHitsLeft--;
						m_gabumonNextHitTime += 0.25f;
					}
					if (m_gabumonMoveTime >= 0.9f)
					{
						EndMove();
					}
				}
			}
		}

		private void ApplyGaomonHit(float damage, float range, GaomonHitParticleSystem.GaomonMove move, float knockForward, float knockUp)
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null)
			{
				return;
			}
			if (Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) > range)
			{
				return;
			}

			Vector3 hitPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 hitDirection = Vector3.Normalize(target.ComponentBody.Position - m_componentBody.Position);
			float finalDamage = CalcDamage(damage, target) * m_random.Float(0.9f, 1.1f);

			if (target.ComponentHealth != null)
			{
				target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(move));
			}

			// Gaomon no quema, no lleva OnFire.
			target.ComponentBody.ApplyImpulse(hitDirection * knockForward + new Vector3(0f, knockUp, 0f));

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}

			if (move == GaomonHitParticleSystem.GaomonMove.DoubleBackhand)
			{
				// El tornado ya esta spawneando en Gaomon cada 0.08s, no spawnees otra rafaga en el enemigo.
				SpawnTornado();
			}
			else
			{
				SpawnParticles(hitPoint, move, hitDirection);
			}
		}

		private void StartMove(GaomonHitParticleSystem.GaomonMove move)
		{
			m_gaomonCurrentMove = move;
			m_gaomonMoveTime = 0f;
			m_gaomonMoveHitDone = false;

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			if (m_componentCreatureModel != null)
			{
				m_componentCreatureModel.AttackOrder = true;
			}

			if (move == GaomonHitParticleSystem.GaomonMove.GaoRush)
			{
				m_gaoRushCooldown = 3.5f;
				m_gaoRushHitsLeft = 4;
				m_gaomonNextHitTime = 0.05f;
				m_componentBody.ApplyImpulse(forward * 1.5f);
			}
			else if (move == GaomonHitParticleSystem.GaomonMove.DoubleBackhand)
			{
				m_doubleBackhandCooldown = 6f;
				m_tornadoSpawnTimer = 0f;
				m_tornadoNextDamageTime = 0.10f; // Primer tick rapido, para que se sienta que el tornado pega al tocar.
				SpawnTornado();
				m_componentBody.ApplyImpulse(forward * 1f);
			}
			else if (move == GaomonHitParticleSystem.GaomonMove.RollingUpper)
			{
				m_rollingUpperCooldown = 5f;
				if (m_componentLocomotion != null)
				{
					m_componentLocomotion.JumpOrder = 1f;
				}
				m_componentBody.ApplyImpulse(forward * 1f + new Vector3(0f, 2f, 0f));
			}
		}

		private void ApplyTornadoDamage()
		{
			if (m_componentBody == null || m_subsystemBodies == null)
			{
				return;
			}

			bool isFinal = m_gaomonMoveTime >= 0.75f;
			// Solo el último tick expulsa con fuerza. Los intermedios no deben sacar al enemigo.
			float knockForward = isFinal ? 2.5f : 0.1f;
			float knockUp = isFinal ? 1f : 0f;

			m_tornadoBodies.Clear();
			m_subsystemBodies.FindBodiesAroundPoint(new Vector2(m_componentBody.Position.X, m_componentBody.Position.Z), 2.2f, m_tornadoBodies);

			bool hitSomeone = false;
			for (int i = 0; i < m_tornadoBodies.Count; i++)
			{
				ComponentBody body = m_tornadoBodies.Array[i];
				if (body == null || body == m_componentBody) continue;

				// Radio de daño ampliado a 2.5f para que coincida con el área visual
				if (Vector3.Distance(m_componentBody.Position, body.Position) > 2.5f) continue;

				ComponentCreature victim = body.Entity.FindComponent<ComponentCreature>(true);
				if (victim == null || victim.ComponentHealth == null || victim.ComponentHealth.Health <= 0f) continue;

				Vector3 hitDirection = Vector3.Normalize(body.Position - m_componentBody.Position);
				// Daño por tick duplicado: de 0.04f a 0.08f
				float finalDamage = CalcDamage(0.08f, victim) * m_random.Float(0.9f, 1.1f);
				victim.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(GaomonHitParticleSystem.GaomonMove.DoubleBackhand));

				// Solo el tick final aplica el knockback fuerte
				body.ApplyImpulse(hitDirection * knockForward + new Vector3(0f, knockUp, 0f));
				hitSomeone = true;
			}

			if (hitSomeone && m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}
		}
		private void SpawnTornado()
		{
			if (m_subsystemParticles == null || m_componentBody == null)
			{
				return;
			}
			// Centro en GAOMON, no en el enemigo: pies + 0.2f, para que la columna lo envuelva.
			Vector3 center = m_componentBody.Position + new Vector3(0f, 0.2f, 0f);
			Vector3 dir = m_componentBody.Matrix.Forward;
			GaomonHitParticleSystem system = new GaomonHitParticleSystem(center, GaomonHitParticleSystem.GaomonMove.DoubleBackhand, dir);
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		private void SpawnParticles(Vector3 point, GaomonHitParticleSystem.GaomonMove move, Vector3 hitDirection)
		{
			if (m_subsystemParticles == null)
			{
				return;
			}
			GaomonHitParticleSystem system = new GaomonHitParticleSystem(point, move, hitDirection);
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		private string GetDeathCause(GaomonHitParticleSystem.GaomonMove move)
		{
			switch (move)
			{
				case GaomonHitParticleSystem.GaomonMove.GaoRush:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 18), m_componentCreature.DisplayName);
				case GaomonHitParticleSystem.GaomonMove.DoubleBackhand:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 19), m_componentCreature.DisplayName);
				case GaomonHitParticleSystem.GaomonMove.RollingUpper:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 20), m_componentCreature.DisplayName);
				default:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 18), m_componentCreature.DisplayName);
			}
		}

		private void FireSolShot()
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null || m_subsystemParticles == null)
			{
				return;
			}

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			// Mano, no boca: las llamas estan en sus manos.
			Vector3 hand = m_componentBody.Position + forward * 0.9f + new Vector3(0f, 1.1f, 0f);
			Vector3 targetPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 dir = Vector3.Normalize(targetPoint - hand);
			float distance = Vector3.Distance(hand, targetPoint);

			BetelGammamonHitParticleSystem traveling = new BetelGammamonHitParticleSystem(hand, targetPoint, dir);
			m_subsystemParticles.AddParticleSystem(traveling, false);

			m_solShotPendingTarget = target;
			m_solShotPendingPoint = targetPoint;
			m_solShotPendingDir = dir;
			m_solShotPendingTime = distance / 10f;
			m_solShotPending = true;

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}
		}

		private void ApplySolShotImpact(ComponentCreature target, Vector3 hitPoint, Vector3 hitDirection)
		{
			if (target == null || target.ComponentHealth == null || target.ComponentBody == null)
			{
				return;
			}

			// Menos fuerte que Sol Blow, por canon. Emocion: hasta x2.
			float finalDamage = CalcDamage(0.22f, target) * (1f + m_betelEmotion) * m_random.Float(0.9f, 1.1f);
			m_betelEmotion = Math.Min(1f, m_betelEmotion + 0.3f);
			target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(BetelGammamonHitParticleSystem.BetelMove.SolShot));

			ComponentOnFire onFire = target.Entity.FindComponent<ComponentOnFire>();
			if (onFire != null)
			{
				onFire.SetOnFire(m_componentCreature, 1.2f);
			}

			target.ComponentBody.ApplyImpulse(hitDirection * 2f + new Vector3(0f, 1f, 0f));

			SpawnParticles(hitPoint, BetelGammamonHitParticleSystem.BetelMove.SolShot, hitDirection);
		}

		private void ApplyBetelHit(float damage, float range, BetelGammamonHitParticleSystem.BetelMove move, float knockForward, float knockUp)
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null)
			{
				return;
			}
			if (Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) > range)
			{
				return;
			}

			Vector3 hitPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 hitDirection = Vector3.Normalize(target.ComponentBody.Position - m_componentBody.Position);
			// Emocion: cada golpe que conecta la sube, daño hasta x2.
			float finalDamage = CalcDamage(damage, target) * (1f + m_betelEmotion) * m_random.Float(0.9f, 1.1f);
			m_betelEmotion = Math.Min(1f, m_betelEmotion + 0.2f);

			if (target.ComponentHealth != null)
			{
				target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(move));
			}

			// Los 2 son fuego: Sol Blow tambien quema.
			ComponentOnFire onFire = target.Entity.FindComponent<ComponentOnFire>();
			if (onFire != null)
			{
				onFire.SetOnFire(m_componentCreature, 1.5f);
			}

			target.ComponentBody.ApplyImpulse(hitDirection * knockForward + new Vector3(0f, knockUp, 0f));

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}

			SpawnParticles(hitPoint, move, hitDirection);
		}

		private void StartMove(BetelGammamonHitParticleSystem.BetelMove move)
		{
			m_betelCurrentMove = move;
			m_betelMoveTime = 0f;
			m_betelMoveHitDone = false;

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			if (m_componentCreatureModel != null)
			{
				m_componentCreatureModel.AttackOrder = true;
			}

			if (move == BetelGammamonHitParticleSystem.BetelMove.SolShot)
			{
				m_solShotCooldown = 4f;
				// Se queda a lanzar, no embiste.
			}
			else if (move == BetelGammamonHitParticleSystem.BetelMove.SolBlow)
			{
				m_solBlowCooldown = 5f;
				m_solBlowHitsLeft = 2;
				m_betelNextHitTime = 0.05f;
				m_componentBody.ApplyImpulse(forward * 1.5f);
			}
		}

		private void SpawnParticles(Vector3 point, BetelGammamonHitParticleSystem.BetelMove move, Vector3 hitDirection)
		{
			if (m_subsystemParticles == null)
			{
				return;
			}
			BetelGammamonHitParticleSystem system = new BetelGammamonHitParticleSystem(point, move, hitDirection);
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		private string GetDeathCause(BetelGammamonHitParticleSystem.BetelMove move)
		{
			switch (move)
			{
				case BetelGammamonHitParticleSystem.BetelMove.SolBlow:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 16), m_componentCreature.DisplayName);
				case BetelGammamonHitParticleSystem.BetelMove.SolShot:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 17), m_componentCreature.DisplayName);
				default:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 16), m_componentCreature.DisplayName);
			}
		}

		private void FireTongue(float damage, float range, GumdramonHitParticleSystem.GumdramonMove move, float knockForward, float knockUp)
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null || m_subsystemParticles == null)
			{
				return;
			}
			if (Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) > range)
			{
				return;
			}

			Vector3 hitPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 hitDirection = Vector3.Normalize(target.ComponentBody.Position - m_componentBody.Position);

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}
			Vector3 tailBase = m_componentBody.Position - forward * 0.6f + new Vector3(0f, 1f, 0f);

			// 1. Primero sale la lengua.
			GumdramonHitParticleSystem system = new GumdramonHitParticleSystem(tailBase, hitPoint, hitDirection, move);
			m_subsystemParticles.AddParticleSystem(system, false);

			// 2. El dano espera a que la lengua llegue (0.07s = SALIDA).
			m_gumdramonPendingTarget = target;
			m_gumdramonPendingPoint = hitPoint;
			m_gumdramonPendingDir = hitDirection;
			m_gumdramonPendingDamage = damage;
			m_gumdramonPendingMove = move;
			m_gumdramonPendingKnockForward = knockForward;
			m_gumdramonPendingKnockUp = knockUp;
			m_gumdramonPendingTime = 0.07f;
			m_gumdramonPending = true;
		}

		private void ApplyGumdramonPendingHit()
		{
			ComponentCreature target = m_gumdramonPendingTarget;
			if (target == null || target.ComponentBody == null || target.ComponentHealth == null)
			{
				return;
			}

			float finalDamage = CalcDamage(m_gumdramonPendingDamage, target) * m_random.Float(0.9f, 1.1f);
			target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(m_gumdramonPendingMove));

			if (m_gumdramonPendingMove == GumdramonHitParticleSystem.GumdramonMove.FireVortex)
			{
				ComponentOnFire onFire = target.Entity.FindComponent<ComponentOnFire>();
				if (onFire != null)
				{
					onFire.SetOnFire(m_componentCreature, 1.5f);
				}
			}

			target.ComponentBody.ApplyImpulse(m_gumdramonPendingDir * m_gumdramonPendingKnockForward + new Vector3(0f, m_gumdramonPendingKnockUp, 0f));

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}
		}
		private void ApplyGumdramonHit(float damage, float range, GumdramonHitParticleSystem.GumdramonMove move, float knockForward, float knockUp)
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null)
			{
				return;
			}
			if (Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) > range)
			{
				return;
			}

			Vector3 hitPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 hitDirection = Vector3.Normalize(target.ComponentBody.Position - m_componentBody.Position);
			float finalDamage = CalcDamage(damage, target) * m_random.Float(0.9f, 1.1f);

			if (target.ComponentHealth != null)
			{
				target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(move));
			}

			if (move == GumdramonHitParticleSystem.GumdramonMove.FireVortex)
			{
				ComponentOnFire onFire = target.Entity.FindComponent<ComponentOnFire>();
				if (onFire != null)
				{
					onFire.SetOnFire(m_componentCreature, 1.5f);
				}
			}

			target.ComponentBody.ApplyImpulse(hitDirection * knockForward + new Vector3(0f, knockUp, 0f));

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}

			// Cola que se extiende: base de la cola (atras, 1 bloque arriba) -> golpe.
			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}
			Vector3 tailBase = m_componentBody.Position - forward * 0.6f + new Vector3(0f, 1f, 0f);
			SpawnTailParticles(tailBase, hitPoint, move, hitDirection);
		}

		private void SpawnTailParticles(Vector3 tailBase, Vector3 hitPoint, GumdramonHitParticleSystem.GumdramonMove move, Vector3 hitDirection)
		{
			if (m_subsystemParticles == null)
			{
				return;
			}
			// Constructor que se extiende, no el viejo de punto.
			GumdramonHitParticleSystem system = new GumdramonHitParticleSystem(tailBase, hitPoint, hitDirection, move);
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		private void StartMove(GumdramonHitParticleSystem.GumdramonMove move)
		{
			m_gumdramonCurrentMove = move;
			m_gumdramonMoveTime = 0f;
			m_gumdramonMoveHitDone = false;

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			if (m_componentCreatureModel != null)
			{
				m_componentCreatureModel.AttackOrder = true;
			}

			if (move == GumdramonHitParticleSystem.GumdramonMove.RanGumBreak)
			{
				m_ranGumCooldown = 3.5f;
				m_ranGumHitsLeft = 3;
				m_gumdramonNextHitTime = 0.05f;
				m_componentBody.ApplyImpulse(forward * 0.5f); // antes 1.5f, ahora casi no se mueve
			}
			else if (move == GumdramonHitParticleSystem.GumdramonMove.JackedHammer)
			{
				m_jackedHammerCooldown = 6f;
				if (m_componentLocomotion != null)
				{
					m_componentLocomotion.JumpOrder = 1f;
				}
				m_componentBody.ApplyImpulse(forward * 1f + new Vector3(0f, 2f, 0f)); // antes 2f
			}
			else if (move == GumdramonHitParticleSystem.GumdramonMove.FireVortex)
			{
				m_fireVortexCooldown = 5f;
				if (m_componentLocomotion != null)
				{
					m_componentLocomotion.JumpOrder = 1f;
				}
				m_componentBody.ApplyImpulse(forward * 1.5f + new Vector3(0f, 1f, 0f)); // antes 2.5f
			}
		}

		private string GetDeathCause(GumdramonHitParticleSystem.GumdramonMove move)
		{
			switch (move)
			{
				case GumdramonHitParticleSystem.GumdramonMove.RanGumBreak:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 13), m_componentCreature.DisplayName);
				case GumdramonHitParticleSystem.GumdramonMove.JackedHammer:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 14), m_componentCreature.DisplayName);
				case GumdramonHitParticleSystem.GumdramonMove.FireVortex:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 15), m_componentCreature.DisplayName);
				default:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 13), m_componentCreature.DisplayName);
			}
		}

		private void FirePyroSphere()
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null || m_subsystemParticles == null)
			{
				return;
			}

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			// Boca de Guilmon, igual que BabyFlame. Pyro Sphere sale de la boca.
			Vector3 mouth = m_componentBody.Position + forward * 0.9f + new Vector3(0f, 1.2f, 0f);
			Vector3 targetPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 dir = Vector3.Normalize(targetPoint - mouth);
			float distance = Vector3.Distance(mouth, targetPoint);

			GuilmonHitParticleSystem traveling = new GuilmonHitParticleSystem(mouth, targetPoint, dir);
			m_subsystemParticles.AddParticleSystem(traveling, false);

			m_pyroSpherePendingTarget = target;
			m_pyroSpherePendingPoint = targetPoint;
			m_pyroSpherePendingDir = dir;
			m_pyroSpherePendingTime = distance / 10f;
			m_pyroSpherePending = true;

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}
		}

		private void ApplyPyroSphereImpact(ComponentCreature target, Vector3 hitPoint, Vector3 hitDirection)
		{
			if (target == null || target.ComponentHealth == null || target.ComponentBody == null)
			{
				return;
			}

			float finalDamage = CalcDamage(0.32f, target) * m_random.Float(0.9f, 1.1f);
			target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(GuilmonHitParticleSystem.GuilmonMove.PyroSphere));

			ComponentOnFire onFire = target.Entity.FindComponent<ComponentOnFire>();
			if (onFire != null)
			{
				onFire.SetOnFire(m_componentCreature, 1.5f);
			}

			target.ComponentBody.ApplyImpulse(hitDirection * 2f + new Vector3(0f, 1f, 0f));

			SpawnParticles(hitPoint, GuilmonHitParticleSystem.GuilmonMove.PyroSphere, hitDirection);
		}

		private void ApplyGuilmonHit(float damage, float range, GuilmonHitParticleSystem.GuilmonMove move, float knockForward, float knockUp)
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null)
			{
				return;
			}
			if (Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) > range)
			{
				return;
			}

			Vector3 hitPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 hitDirection = Vector3.Normalize(target.ComponentBody.Position - m_componentBody.Position);
			float finalDamage = CalcDamage(damage, target) * m_random.Float(0.9f, 1.1f);

			if (target.ComponentHealth != null)
			{
				target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(move));
			}

			target.ComponentBody.ApplyImpulse(hitDirection * knockForward + new Vector3(0f, knockUp, 0f));

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}

			SpawnParticles(hitPoint, move, hitDirection);
		}

		private void StartMove(GuilmonHitParticleSystem.GuilmonMove move)
		{
			m_guilmonCurrentMove = move;
			m_guilmonMoveTime = 0f;
			m_guilmonMoveHitDone = false;

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			if (m_componentCreatureModel != null)
			{
				m_componentCreatureModel.AttackOrder = true;
			}

			if (move == GuilmonHitParticleSystem.GuilmonMove.PyroSphere)
			{
				m_pyroSphereCooldown = 5f;
			}
			else if (move == GuilmonHitParticleSystem.GuilmonMove.WildScratch)
			{
				m_wildScratchCooldown = 3.5f;
				m_wildScratchHitsLeft = 3;
				m_guilmonNextHitTime = 0.05f;
				if (m_componentLocomotion != null)
				{
					m_componentLocomotion.JumpOrder = 1f;
				}
				m_componentBody.ApplyImpulse(forward * 1.5f + new Vector3(0f, 1f, 0f));
			}
			else if (move == GuilmonHitParticleSystem.GuilmonMove.RockBreaker)
			{
				m_rockBreakerCooldown = 6f;
				m_componentBody.ApplyImpulse(forward * 2f);
			}
		}

		private void SpawnParticles(Vector3 point, GuilmonHitParticleSystem.GuilmonMove move, Vector3 hitDirection)
		{
			if (m_subsystemParticles == null)
			{
				return;
			}
			GuilmonHitParticleSystem system = new GuilmonHitParticleSystem(point, move, hitDirection);
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		private string GetDeathCause(GuilmonHitParticleSystem.GuilmonMove move)
		{
			switch (move)
			{
				case GuilmonHitParticleSystem.GuilmonMove.PyroSphere:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 10), m_componentCreature.DisplayName);
				case GuilmonHitParticleSystem.GuilmonMove.RockBreaker:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 11), m_componentCreature.DisplayName);
				case GuilmonHitParticleSystem.GuilmonMove.WildScratch:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 12), m_componentCreature.DisplayName);
				default:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 10), m_componentCreature.DisplayName);
			}
		}

		private void FireRockDamashii()
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null || m_subsystemParticles == null)
			{
				return;
			}

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			// Mano de Shoutmon, no boca. Sin mic, la bola sale de la mano.
			Vector3 hand = m_componentBody.Position + forward * 0.9f + new Vector3(0f, 1.1f, 0f);
			Vector3 targetPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 dir = Vector3.Normalize(targetPoint - hand);
			float distance = Vector3.Distance(hand, targetPoint);

			// 1. Particle que viaja, se ve la bola de fuego.
			ShoutmonHitParticleSystem traveling = new ShoutmonHitParticleSystem(hand, targetPoint, dir);
			m_subsystemParticles.AddParticleSystem(traveling, false);

			// 2. Daño programado para cuando llega: distancia / velocidad (10).
			m_rockDamashiiPendingTarget = target;
			m_rockDamashiiPendingPoint = targetPoint;
			m_rockDamashiiPendingDir = dir;
			m_rockDamashiiPendingTime = distance / 10f;
			m_rockDamashiiPending = true;

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}
		}

		private void ApplyRockDamashiiImpact(ComponentCreature target, Vector3 hitPoint, Vector3 hitDirection)
		{
			if (target == null || target.ComponentHealth == null || target.ComponentBody == null)
			{
				return;
			}

			// 0.30 = fuerte, pero no one-shot. Ya dividido por AttackResilience.
			float finalDamage = CalcDamage(0.30f, target) * m_random.Float(0.9f, 1.1f);
			target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(ShoutmonHitParticleSystem.ShoutmonMove.RockDamashii));

			ComponentOnFire onFire = target.Entity.FindComponent<ComponentOnFire>();
			if (onFire != null)
			{
				onFire.SetOnFire(m_componentCreature, 1.2f);
			}

			target.ComponentBody.ApplyImpulse(hitDirection * 2f + new Vector3(0f, 1f, 0f));

			SpawnParticles(hitPoint, ShoutmonHitParticleSystem.ShoutmonMove.RockDamashii, hitDirection);
		}

		private void ApplyShoutmonHit(float damage, float range, ShoutmonHitParticleSystem.ShoutmonMove move, float knockForward, float knockUp)
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null)
			{
				return;
			}
			if (Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) > range)
			{
				return;
			}

			Vector3 hitPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 hitDirection = Vector3.Normalize(target.ComponentBody.Position - m_componentBody.Position);
			float finalDamage = CalcDamage(damage, target) * m_random.Float(0.9f, 1.1f);

			if (target.ComponentHealth != null)
			{
				target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(move));
			}

			target.ComponentBody.ApplyImpulse(hitDirection * knockForward + new Vector3(0f, knockUp, 0f));

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}

			SpawnParticles(hitPoint, move, hitDirection);
		}

		private void StartMove(ShoutmonHitParticleSystem.ShoutmonMove move)
		{
			m_shoutmonCurrentMove = move;
			m_shoutmonMoveTime = 0f;
			m_shoutmonMoveHitDone = false;

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			if (m_componentCreatureModel != null)
			{
				m_componentCreatureModel.AttackOrder = true;
			}

			if (move == ShoutmonHitParticleSystem.ShoutmonMove.RockDamashii)
			{
				m_rockDamashiiCooldown = 5f;
			}
			else if (move == ShoutmonHitParticleSystem.ShoutmonMove.RowdyRocker)
			{
				// Sin mic: combo de puños, no baston con objeto.
				m_rowdyCooldown = 3.5f;
				m_rowdyHitsLeft = 3;
				m_shoutmonNextHitTime = 0.05f;
				m_componentBody.ApplyImpulse(forward * 1.5f);
			}
			else if (move == ShoutmonHitParticleSystem.ShoutmonMove.SoulCrusher)
			{
				// Sin mic: grito, no golpe con objeto.
				m_soulCrusherCooldown = 6f;
				m_componentBody.ApplyImpulse(forward * 2f);
			}
		}

		private void SpawnParticles(Vector3 point, ShoutmonHitParticleSystem.ShoutmonMove move, Vector3 hitDirection)
		{
			if (m_subsystemParticles == null)
			{
				return;
			}
			ShoutmonHitParticleSystem system = new ShoutmonHitParticleSystem(point, move, hitDirection);
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		private string GetDeathCause(ShoutmonHitParticleSystem.ShoutmonMove move)
		{
			switch (move)
			{
				case ShoutmonHitParticleSystem.ShoutmonMove.RockDamashii:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 7), m_componentCreature.DisplayName);
				case ShoutmonHitParticleSystem.ShoutmonMove.SoulCrusher:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 8), m_componentCreature.DisplayName);
				case ShoutmonHitParticleSystem.ShoutmonMove.RowdyRocker:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 9), m_componentCreature.DisplayName);
				default:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 7), m_componentCreature.DisplayName);
			}
		}

		private void FireBabyFlame()
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null || m_subsystemParticles == null)
			{
				return;
			}

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			// Boca de Agumon.
			Vector3 mouth = m_componentBody.Position + forward * 0.9f + new Vector3(0f, 1.2f, 0f);
			Vector3 targetPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 dir = Vector3.Normalize(targetPoint - mouth);
			float distance = Vector3.Distance(mouth, targetPoint);

			// 1. Particle que viaja, se ve la lanza de fuego.
			AgumonHitParticleSystem traveling = new AgumonHitParticleSystem(mouth, targetPoint, dir);
			m_subsystemParticles.AddParticleSystem(traveling, false);

			// 2. Daño programado para cuando llega: distancia / velocidad (10).
			m_babyFlamePendingTarget = target;
			m_babyFlamePendingPoint = targetPoint;
			m_babyFlamePendingDir = dir;
			m_babyFlamePendingTime = distance / 10f;
			m_babyFlamePending = true;

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}
		}

		private void ApplyBabyFlameImpact(ComponentCreature target, Vector3 hitPoint, Vector3 hitDirection)
		{
			if (target == null || target.ComponentHealth == null || target.ComponentBody == null)
			{
				return;
			}

			// 0.35 = Baby Flame fuerte, pero no one-shot. Ya dividido por AttackResilience.
			float finalDamage = CalcDamage(0.35f, target) * m_random.Float(0.9f, 1.1f);
			target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(AgumonHitParticleSystem.AgumonMove.BabyFlame));

			ComponentOnFire onFire = target.Entity.FindComponent<ComponentOnFire>();
			if (onFire != null)
			{
				onFire.SetOnFire(m_componentCreature, 1.5f);
			}

			target.ComponentBody.ApplyImpulse(hitDirection * 2f + new Vector3(0f, 1f, 0f));

			// Estallido de impacto en el punto donde llegó.
			SpawnParticles(hitPoint, AgumonHitParticleSystem.AgumonMove.BabyFlame, hitDirection);
		}
		private float CalcDamage(float baseDamage, ComponentCreature target)
		{
			if (target == null || target.ComponentHealth == null)
			{
				return baseDamage;
			}
			float resilience = Math.Max(1f, target.ComponentHealth.AttackResilience);
			return baseDamage / resilience;
		}

		private void EndMove()
		{
			if (Type == DigimonType.Veemon)
			{
				m_currentMove = VeemonHitParticleSystem.VeemonMove.None;
			}
			else if (Type == DigimonType.Agumon)
			{
				m_agumonCurrentMove = AgumonHitParticleSystem.AgumonMove.None;
			}
			else if (Type == DigimonType.Shoutmon)
			{
				m_shoutmonCurrentMove = ShoutmonHitParticleSystem.ShoutmonMove.None;
			}
			else if (Type == DigimonType.Guilmon)
			{
				m_guilmonCurrentMove = GuilmonHitParticleSystem.GuilmonMove.None;
			}
			else if (Type == DigimonType.Gumdramon)
			{
				m_gumdramonCurrentMove = GumdramonHitParticleSystem.GumdramonMove.None;
			}
			else if (Type == DigimonType.BetelGammamon)
			{
				m_betelCurrentMove = BetelGammamonHitParticleSystem.BetelMove.None;
			}
			else if (Type == DigimonType.Gaomon)
			{
				m_gaomonCurrentMove = GaomonHitParticleSystem.GaomonMove.None;
			}
			else if (Type == DigimonType.Impmon)
			{
				m_impmonCurrentMove = ImpmonHitParticleSystem.ImpmonMove.None;
			}
			else if (Type == DigimonType.Hawkmon)
			{
				m_hawkmonCurrentMove = HawkmonHitParticleSystem.HawkmonMove.None;
			}
			else if (Type == DigimonType.Gabumon)
			{
				m_gabumonCurrentMove = GabumonHitParticleSystem.GabumonMove.None;
			}
		}

		private void StartMove(GabumonHitParticleSystem.GabumonMove move)
		{
			m_gabumonCurrentMove = move;
			m_gabumonMoveTime = 0f;
			m_gabumonMoveHitDone = false;
			m_hornDashDone = false;

			if (m_componentCreatureModel != null)
			{
				m_componentCreatureModel.AttackOrder = true;
			}

			if (move == GabumonHitParticleSystem.GabumonMove.PetitFire)
			{
				m_petitFireCooldown = 5.5f;
			}
			else if (move == GabumonHitParticleSystem.GabumonMove.HornAttack)
			{
				m_hornAttackCooldown = 4f;
			}
			else if (move == GabumonHitParticleSystem.GabumonMove.BlueCyclone)
			{
				m_blueCycloneCooldown = 6f;
				m_blueCycloneHitsLeft = 3;
				m_gabumonNextHitTime = 0.15f;
			}
		}

		private void FirePetitFire()
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null || m_subsystemParticles == null)
			{
				return;
			}

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			// Boca, igual que Agumon Baby Flame. Gabumon sopla desde la boca, no desde la mano.
			Vector3 mouth = m_componentBody.Position + forward * 0.9f + new Vector3(0f, 1.2f, 0f);
			Vector3 targetPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 dir = Vector3.Normalize(targetPoint - mouth);
			float distance = Vector3.Distance(mouth, targetPoint);

			GabumonHitParticleSystem traveling = new GabumonHitParticleSystem(mouth, targetPoint, dir, GabumonHitParticleSystem.GabumonMove.PetitFire);
			m_subsystemParticles.AddParticleSystem(traveling, false);

			m_petitFirePendingTarget = target;
			m_petitFirePendingPoint = targetPoint;
			m_petitFirePendingDir = dir;
			m_petitFirePendingTime = distance / 10f;
			m_petitFirePending = true;

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}
		}

		private void ApplyPetitFireImpact(ComponentCreature target, Vector3 hitPoint, Vector3 hitDirection)
		{
			if (target == null || target.ComponentHealth == null || target.ComponentBody == null)
			{
				return;
			}

			// Llama azul de hielo: fuerte, casi como Baby Flame (0.35), pero congela, no quema.
			float finalDamage = CalcDamage(0.32f, target) * m_random.Float(0.9f, 1.1f);
			target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(GabumonHitParticleSystem.GabumonMove.PetitFire));

			if (m_subsystemParticles != null)
			{
				m_subsystemParticles.AddParticleSystem(new DigimonFreezeParticleSystem(target, 2f), false);
			}

			SpawnParticles(hitPoint, GabumonHitParticleSystem.GabumonMove.PetitFire, hitDirection);
		}

		private void ApplyGabumonHit(float damage, float range, GabumonHitParticleSystem.GabumonMove move, float knockForward, float knockUp, bool freeze = false)
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null)
			{
				return;
			}
			if (Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) > range)
			{
				return;
			}

			Vector3 hitPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 hitDirection = Vector3.Normalize(target.ComponentBody.Position - m_componentBody.Position);
			float finalDamage = CalcDamage(damage, target) * m_random.Float(0.9f, 1.1f);

			if (target.ComponentHealth != null)
			{
				target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(move));
			}

			// Horn Attack no congela, es fisico. Blue Cyclone si, es llama azul de hielo.
			// Cada golpe renueva 1s, asi queda parado mientras gira.
			if (freeze && m_subsystemParticles != null)
			{
				m_subsystemParticles.AddParticleSystem(new DigimonFreezeParticleSystem(target, 1f), false);
			}

			target.ComponentBody.ApplyImpulse(hitDirection * knockForward + new Vector3(0f, knockUp, 0f));

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}

			SpawnParticles(hitPoint, move, hitDirection);
		}

		private string GetDeathCause(GabumonHitParticleSystem.GabumonMove move)
		{
			switch (move)
			{
				case GabumonHitParticleSystem.GabumonMove.PetitFire:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 25), m_componentCreature.DisplayName);
				case GabumonHitParticleSystem.GabumonMove.HornAttack:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 26), m_componentCreature.DisplayName);
				case GabumonHitParticleSystem.GabumonMove.BlueCyclone:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 31), m_componentCreature.DisplayName);
				default:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 25), m_componentCreature.DisplayName);
			}
		}

		private void SpawnParticles(Vector3 point, GabumonHitParticleSystem.GabumonMove move, Vector3 hitDirection)
		{
			if (m_subsystemParticles == null)
			{
				return;
			}
			GabumonHitParticleSystem system = new GabumonHitParticleSystem(point, move, hitDirection);
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		private void StartMove(HawkmonHitParticleSystem.HawkmonMove move)
		{
			m_hawkmonCurrentMove = move;
			m_hawkmonMoveTime = 0f;
			m_hawkmonMoveHitDone = false;

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			if (m_componentCreatureModel != null)
			{
				m_componentCreatureModel.AttackOrder = true;
			}

			if (move == HawkmonHitParticleSystem.HawkmonMove.BeakPecker)
			{
				m_beakPeckerCooldown = 3.5f;
				m_beakPeckerHitsLeft = 4;
				m_hawkmonNextHitTime = 0.05f;
			}
			else if (move == HawkmonHitParticleSystem.HawkmonMove.FeatherSlash)
			{
				m_featherSlashCooldown = 5.5f;
			}
			else if (move == HawkmonHitParticleSystem.HawkmonMove.LoopTheHawk)
			{
				m_loopTheHawkCooldown = 4.5f;
				// Salta hacia el enemigo: la voltereta es en el aire.
				m_componentBody.ApplyImpulse(forward * 1.5f + new Vector3(0f, 2.5f, 0f));
			}
		}

		private void FireFeatherSlash()
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null || m_subsystemParticles == null)
			{
				return;
			}

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			// Cabeza, no mano ni boca: la pluma sale de la cabeza.
			Vector3 head = m_componentBody.Position + forward * 0.9f + new Vector3(0f, 1.5f, 0f);
			Vector3 targetPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 dir = Vector3.Normalize(targetPoint - head);
			float distance = Vector3.Distance(head, targetPoint);

			HawkmonHitParticleSystem traveling = new HawkmonHitParticleSystem(head, targetPoint, dir, HawkmonHitParticleSystem.HawkmonMove.FeatherSlash);
			m_subsystemParticles.AddParticleSystem(traveling, false);

			m_featherSlashPendingTarget = target;
			m_featherSlashPendingPoint = targetPoint;
			m_featherSlashPendingDir = dir;
			m_featherSlashPendingTime = distance / 10f;
			m_featherSlashPending = true;

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}
		}

		private void ApplyFeatherSlashImpact(ComponentCreature target, Vector3 hitPoint, Vector3 hitDirection)
		{
			if (target == null || target.ComponentHealth == null || target.ComponentBody == null)
			{
				return;
			}

			// Boomerang de pluma: fuerte, corta. Sin OnFire, Hawkmon es Viento, no Fuego.
			float finalDamage = CalcDamage(0.30f, target) * m_random.Float(0.9f, 1.1f);
			target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(HawkmonHitParticleSystem.HawkmonMove.FeatherSlash));

			target.ComponentBody.ApplyImpulse(hitDirection * 2f + new Vector3(0f, 1f, 0f));

			SpawnParticles(hitPoint, HawkmonHitParticleSystem.HawkmonMove.FeatherSlash, hitDirection);
		}

		private void ApplyHawkmonHit(float damage, float range, HawkmonHitParticleSystem.HawkmonMove move, float knockForward, float knockUp)
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null)
			{
				return;
			}
			if (Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) > range)
			{
				return;
			}

			Vector3 hitPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 hitDirection = Vector3.Normalize(target.ComponentBody.Position - m_componentBody.Position);
			float finalDamage = CalcDamage(damage, target) * m_random.Float(0.9f, 1.1f);

			if (target.ComponentHealth != null)
			{
				target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(move));
			}

			// Hawkmon no quema, no lleva OnFire. Es Viento.
			target.ComponentBody.ApplyImpulse(hitDirection * knockForward + new Vector3(0f, knockUp, 0f));

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}

			SpawnParticles(hitPoint, move, hitDirection);
		}

		private string GetDeathCause(HawkmonHitParticleSystem.HawkmonMove move)
		{
			switch (move)
			{
				case HawkmonHitParticleSystem.HawkmonMove.BeakPecker:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 23), m_componentCreature.DisplayName);
				case HawkmonHitParticleSystem.HawkmonMove.FeatherSlash:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 24), m_componentCreature.DisplayName);
				case HawkmonHitParticleSystem.HawkmonMove.LoopTheHawk:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 30), m_componentCreature.DisplayName);
				default:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 23), m_componentCreature.DisplayName);
			}
		}

		private void SpawnParticles(Vector3 point, HawkmonHitParticleSystem.HawkmonMove move, Vector3 hitDirection)
		{
			if (m_subsystemParticles == null)
			{
				return;
			}
			HawkmonHitParticleSystem system = new HawkmonHitParticleSystem(point, move, hitDirection);
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		private void StartMove(ImpmonHitParticleSystem.ImpmonMove move)
		{
			m_impmonCurrentMove = move;
			m_impmonMoveTime = 0f;
			m_impmonMoveHitDone = false;

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			if (m_componentCreatureModel != null)
			{
				m_componentCreatureModel.AttackOrder = true;
			}

			if (move == ImpmonHitParticleSystem.ImpmonMove.NightOfFire)
			{
				m_nightOfFireCooldown = 3.5f;
			}
			else if (move == ImpmonHitParticleSystem.ImpmonMove.Summon)
			{
				m_summonCooldown = 6f;
			}
			else if (move == ImpmonHitParticleSystem.ImpmonMove.DadadadaKick)
			{
				m_dadadadaKickCooldown = 4f;
				m_dadadadaHitsLeft = 4;
				m_impmonNextHitTime = 0.05f;
				// Salta hacia el enemigo: las patadas son en el aire.
				m_componentBody.ApplyImpulse(forward * 1.5f + new Vector3(0f, 2f, 0f));
			}
			else if (move == ImpmonHitParticleSystem.ImpmonMove.DarkSong)
			{
				m_darkSongCooldown = 7f;
			}
			else if (move == ImpmonHitParticleSystem.ImpmonMove.NightOfBlizzard)
			{
				m_nightOfBlizzardCooldown = 5f;
			}
		}

		private void FireNightOfFire()
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null || m_subsystemParticles == null)
			{
				return;
			}

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			// Mano, no boca: en canon las tira desde la mano.
			Vector3 hand = m_componentBody.Position + forward * 0.9f + new Vector3(0f, 1.1f, 0f);
			Vector3 targetPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 dir = Vector3.Normalize(targetPoint - hand);
			float distance = Vector3.Distance(hand, targetPoint);

			ImpmonHitParticleSystem traveling = new ImpmonHitParticleSystem(hand, targetPoint, dir, ImpmonHitParticleSystem.ImpmonMove.NightOfFire);
			m_subsystemParticles.AddParticleSystem(traveling, false);

			m_nightOfFirePendingTarget = target;
			m_nightOfFirePendingPoint = targetPoint;
			m_nightOfFirePendingDir = dir;
			m_nightOfFirePendingTime = distance / 10f;
			m_nightOfFirePending = true;

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}
		}

		private void FireSummon()
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null || m_subsystemParticles == null)
			{
				return;
			}

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			// Manos arriba invocando: la bola nace arriba de las manos, no en la boca.
			Vector3 hand = m_componentBody.Position + forward * 0.9f + new Vector3(0f, 1.4f, 0f);
			Vector3 targetPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 dir = Vector3.Normalize(targetPoint - hand);
			float distance = Vector3.Distance(hand, targetPoint);

			ImpmonHitParticleSystem traveling = new ImpmonHitParticleSystem(hand, targetPoint, dir, ImpmonHitParticleSystem.ImpmonMove.Summon);
			m_subsystemParticles.AddParticleSystem(traveling, false);

			m_summonPendingTarget = target;
			m_summonPendingPoint = targetPoint;
			m_summonPendingDir = dir;
			m_summonPendingTime = distance / 10f;
			m_summonPending = true;

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}
		}

		private void ApplyNightOfFireImpact(ComponentCreature target, Vector3 hitPoint, Vector3 hitDirection)
		{
			if (target == null || target.ComponentHealth == null || target.ComponentBody == null)
			{
				return;
			}

			// Bolita chiquita de fuego negro: debil, rapida. Menos que Summon.
			float finalDamage = CalcDamage(0.15f, target) * m_random.Float(0.9f, 1.1f);
			target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(ImpmonHitParticleSystem.ImpmonMove.NightOfFire));

			// Llamas de oscuridad: quemadura propia, no fuego original.
			if (m_subsystemParticles != null)
			{
				m_subsystemParticles.AddParticleSystem(new ImpmonDarkFlameParticleSystem(target, m_componentCreature, ImpmonHitParticleSystem.ImpmonMove.NightOfFire, 1.2f), false);
			}

			target.ComponentBody.ApplyImpulse(hitDirection * 1f + new Vector3(0f, 0.5f, 0f));

			SpawnParticles(hitPoint, ImpmonHitParticleSystem.ImpmonMove.NightOfFire, hitDirection);
		}

		private void ApplySummonImpact(ComponentCreature target, Vector3 hitPoint, Vector3 hitDirection)
		{
			if (target == null || target.ComponentHealth == null || target.ComponentBody == null)
			{
				return;
			}

			// Bola gigante fuego + hielo: fuerte, es la signature.
			float finalDamage = CalcDamage(0.32f, target) * m_random.Float(0.9f, 1.1f);
			target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(ImpmonHitParticleSystem.ImpmonMove.Summon));

			// Fuego + hielo: quemadura propia, no fuego original.
			if (m_subsystemParticles != null)
			{
				m_subsystemParticles.AddParticleSystem(new ImpmonDarkFlameParticleSystem(target, m_componentCreature, ImpmonHitParticleSystem.ImpmonMove.Summon, 1.5f), false);
			}

			target.ComponentBody.ApplyImpulse(hitDirection * 2f + new Vector3(0f, 1f, 0f));

			SpawnParticles(hitPoint, ImpmonHitParticleSystem.ImpmonMove.Summon, hitDirection);
		}

		private void ApplyImpmonHit(float damage, float range, ImpmonHitParticleSystem.ImpmonMove move, float knockForward, float knockUp)
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null)
			{
				return;
			}
			if (Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) > range)
			{
				return;
			}

			Vector3 hitPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 hitDirection = Vector3.Normalize(target.ComponentBody.Position - m_componentBody.Position);
			float finalDamage = CalcDamage(damage, target) * m_random.Float(0.9f, 1.1f);

			if (target.ComponentHealth != null)
			{
				target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(move));
			}

			// Sin SetOnFire: patada y grito no queman. Knock negativo en Dark Song jala.
			target.ComponentBody.ApplyImpulse(hitDirection * knockForward + new Vector3(0f, knockUp, 0f));

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}

			SpawnParticles(hitPoint, move, hitDirection);
		}

		private void FireNightOfBlizzard()
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null || m_subsystemParticles == null)
			{
				return;
			}

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			// Manos adelante: los fragmentos de hielo salen de las manos, no de la boca.
			Vector3 hand = m_componentBody.Position + forward * 0.9f + new Vector3(0f, 1.1f, 0f);
			Vector3 targetPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 dir = Vector3.Normalize(targetPoint - hand);
			float distance = Vector3.Distance(hand, targetPoint);

			ImpmonHitParticleSystem traveling = new ImpmonHitParticleSystem(hand, targetPoint, dir, ImpmonHitParticleSystem.ImpmonMove.NightOfBlizzard);
			m_subsystemParticles.AddParticleSystem(traveling, false);

			m_nightOfBlizzardPendingTarget = target;
			m_nightOfBlizzardPendingPoint = targetPoint;
			m_nightOfBlizzardPendingDir = dir;
			m_nightOfBlizzardPendingTime = distance / 10f;
			m_nightOfBlizzardPending = true;

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}
		}

		private void ApplyNightOfBlizzardImpact(ComponentCreature target, Vector3 hitPoint, Vector3 hitDirection)
		{
			if (target == null || target.ComponentHealth == null || target.ComponentBody == null)
			{
				return;
			}

			// Hielo: mas fuerte que la bolita de Night of Fire, y congela de verdad.
			float finalDamage = CalcDamage(0.2f, target) * m_random.Float(0.9f, 1.1f);
			target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(ImpmonHitParticleSystem.ImpmonMove.NightOfBlizzard));

			if (m_subsystemParticles != null)
			{
				m_subsystemParticles.AddParticleSystem(new DigimonFreezeParticleSystem(target, 2f), false);
			}

			SpawnParticles(hitPoint, ImpmonHitParticleSystem.ImpmonMove.NightOfBlizzard, hitDirection);
		}

		private string GetDeathCause(ImpmonHitParticleSystem.ImpmonMove move)
		{
			switch (move)
			{
				case ImpmonHitParticleSystem.ImpmonMove.NightOfFire:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 21), m_componentCreature.DisplayName);
				case ImpmonHitParticleSystem.ImpmonMove.Summon:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 22), m_componentCreature.DisplayName);
				case ImpmonHitParticleSystem.ImpmonMove.DadadadaKick:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 27), m_componentCreature.DisplayName);
				case ImpmonHitParticleSystem.ImpmonMove.DarkSong:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 28), m_componentCreature.DisplayName);
				case ImpmonHitParticleSystem.ImpmonMove.NightOfBlizzard:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 29), m_componentCreature.DisplayName);
				default:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 21), m_componentCreature.DisplayName);
			}
		}

		private void SpawnParticles(Vector3 point, ImpmonHitParticleSystem.ImpmonMove move, Vector3 hitDirection)
		{
			if (m_subsystemParticles == null)
			{
				return;
			}
			ImpmonHitParticleSystem system = new ImpmonHitParticleSystem(point, move, hitDirection);
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		private void ApplyAgumonHit(float damage, float range, AgumonHitParticleSystem.AgumonMove move, float knockForward, float knockUp)
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null)
			{
				return;
			}
			if (Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) > range)
			{
				return;
			}

			Vector3 hitPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 hitDirection = Vector3.Normalize(target.ComponentBody.Position - m_componentBody.Position);
			float finalDamage = CalcDamage(damage, target) * m_random.Float(0.9f, 1.1f);

			if (target.ComponentHealth != null)
			{
				target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(move));
			}

			if (move == AgumonHitParticleSystem.AgumonMove.BabyFlame)
			{
				ComponentOnFire onFire = target.Entity.FindComponent<ComponentOnFire>();
				if (onFire != null)
				{
					onFire.SetOnFire(m_componentCreature, 1.5f);
				}
			}

			target.ComponentBody.ApplyImpulse(hitDirection * knockForward + new Vector3(0f, knockUp, 0f));

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}

			SpawnParticles(hitPoint, move, hitDirection);
		}

		private void ApplyVeemonHit(float damage, float range, VeemonHitParticleSystem.VeemonMove move, float knockForward, float knockUp)
		{
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null)
			{
				return;
			}

			if (Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) > range)
			{
				return;
			}

			Vector3 hitPoint = target.ComponentBody.BoundingBox.Center();
			Vector3 hitDirection = Vector3.Normalize(target.ComponentBody.Position - m_componentBody.Position);

			// Igual que Agumon: base en escala 0-1 dividido por AttackResilience.
			float finalDamage = CalcDamage(damage, target) * m_random.Float(0.9f, 1.1f);

			if (target.ComponentHealth != null)
			{
				target.ComponentHealth.Injure(finalDamage, m_componentCreature, false, GetDeathCause(move));
			}

			target.ComponentBody.ApplyImpulse(
					hitDirection * knockForward + new Vector3(0f, knockUp, 0f)
			);

			if (m_componentCreature.ComponentCreatureSounds != null)
			{
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			}

			// Generar partículas usando el movimiento correspondiente.
			SpawnParticles(hitPoint, move, hitDirection);
		}

		private void SpawnParticles(Vector3 point, VeemonHitParticleSystem.VeemonMove move, Vector3 hitDirection)
		{
			if (m_subsystemParticles == null)
			{
				return;
			}
			VeemonHitParticleSystem system = new VeemonHitParticleSystem(point, move, hitDirection);
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		private void SpawnParticles(Vector3 point, AgumonHitParticleSystem.AgumonMove move, Vector3 hitDirection)
		{
			if (m_subsystemParticles == null)
			{
				return;
			}
			AgumonHitParticleSystem system = new AgumonHitParticleSystem(point, move, hitDirection);
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		private void StartMove(AgumonHitParticleSystem.AgumonMove move)
		{
			m_agumonCurrentMove = move;
			m_agumonMoveTime = 0f;
			m_agumonMoveHitDone = false;

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() > 0.001f)
			{
				forward = Vector3.Normalize(forward);
			}

			if (m_componentCreatureModel != null)
			{
				m_componentCreatureModel.AttackOrder = true;
			}

			if (move == AgumonHitParticleSystem.AgumonMove.BabyFlame)
			{
				m_babyFlameCooldown = 5f;
			}
			else if (move == AgumonHitParticleSystem.AgumonMove.SharpClaw)
			{
				m_sharpClawCooldown = 3.5f;
				m_sharpClawHitsLeft = 3;
				m_agumonNextHitTime = 0.05f;
				m_componentBody.ApplyImpulse(forward * 1.5f);
			}
			else if (move == AgumonHitParticleSystem.AgumonMove.ClawUppercut)
			{
				m_uppercutCooldown = 6f;
				m_componentBody.ApplyImpulse(forward * 2f);
			}
		}

		private string GetDeathCause(VeemonHitParticleSystem.VeemonMove move)
		{
			switch (move)
			{
				case VeemonHitParticleSystem.VeemonMove.BoomBoom:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 1), m_componentCreature.DisplayName);
				case VeemonHitParticleSystem.VeemonMove.Headbutt:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 2), m_componentCreature.DisplayName);
				case VeemonHitParticleSystem.VeemonMove.HoppingKick:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 3), m_componentCreature.DisplayName);
				default:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 1), m_componentCreature.DisplayName);
			}
		}

		private string GetDeathCause(AgumonHitParticleSystem.AgumonMove move)
		{
			switch (move)
			{
				case AgumonHitParticleSystem.AgumonMove.BabyFlame:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 4), m_componentCreature.DisplayName);
				case AgumonHitParticleSystem.AgumonMove.SharpClaw:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 5), m_componentCreature.DisplayName);
				case AgumonHitParticleSystem.AgumonMove.ClawUppercut:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 6), m_componentCreature.DisplayName);
				default:
					return string.Format(LanguageControl.Get("ComponentDigimonBehavior", 4), m_componentCreature.DisplayName);
			}
		}
	}
}
