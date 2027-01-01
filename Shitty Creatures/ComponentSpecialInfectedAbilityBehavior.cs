using System;
using System.Collections.Generic;
using System.Linq;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentSpecialInfectedAbilityBehavior : ComponentBehavior, IUpdateable
	{
		// ==================== Boomer: tipos y criaturas ====================
		public enum BoomerExplosionType
		{
			Normal,
			Fire,
			Poison,
			Frozen
		}

		public static class BoomerExplosionCreatures
		{
			public static readonly string[] NormalExplosion = { "Boomer1", "BoomerTamed1", "GhostBoomer1", "GhostBoomerTamed1" };
			public static readonly string[] FireExplosion = { "Boomer2", "BoomerTamed2", "GhostBoomer2", "GhostBoomerTamed2" };
			public static readonly string[] PoisonExplosion = { "Boomer3", "GhostBoomer3", "GhostBoomerTamed3" };
			public static readonly string[] FrozenExplosion = { "BoomerFrozen", "BoomerFrozenTamed", "FrozenGhostBoomer", "FrozenGhostBoomerTamed" };

			public static BoomerExplosionType GetExplosionType(string creatureName)
			{
				if (NormalExplosion.Contains(creatureName)) return BoomerExplosionType.Normal;
				if (FireExplosion.Contains(creatureName)) return BoomerExplosionType.Fire;
				if (PoisonExplosion.Contains(creatureName)) return BoomerExplosionType.Poison;
				if (FrozenExplosion.Contains(creatureName)) return BoomerExplosionType.Frozen;
				return BoomerExplosionType.Normal;
			}
		}

		public SpecialInfectedType AbilityType { get; set; }

		// ==================== Tank ====================
		public string m_itemsToLaunch = "";
		public List<int> m_launchItemIndices = new List<int>();
		public int m_currentItemIndex = 0;
		public double m_nextUpdateTime;
		public double m_ChargeTime;
		public float m_distance = 5f;
		public Vector2 m_minimumLaunchDistance = new Vector2(5f, 100f); // X = min, Y = max
		public float m_launchAnimationTimer = 0f;
		public bool m_isLaunching = false;

		// ==================== Tank: cerebro de combate estilo Left 4 Dead ====================
		// El chase behavior (Zombie/New/normal) sigue siendo el dueño del objetivo y del
		// movimiento: este componente solo añade, ENCIMA de esa persecución, un repertorio de
		// habilidades con fases telegrafiadas, recargas e ira. Ninguna mecánica rompe el
		// lanzamiento de objetos original (ItemsToLaunch) ni sus animaciones.
		private enum TankPhase
		{
			None,           // Sin objetivo
			Combat,         // Persecución normal + toma de decisiones periódica
			RockWindup,     // Armando el lanzamiento de roca (telegrafiado y esquivable, como en L4D)
			RockRelease,    // Liberación del proyectil
			RockRecover,    // Recuperación tras lanzar
			SlamWindup,     // Preparación del golpe al suelo (respuesta al ser rodeado)
			SlamImpact,     // Impacto del golpe al suelo
			SlamRecover,    // Recuperación del golpe al suelo
			ChargeWindup,   // Preparación de la embestida
			ChargeDash,     // Sprint de embestida hacia el objetivo
			ChargeAir,      // Salto de derribo de la embestida
			ChargeRecover   // Recuperación tras la embestida (ventana de vulnerabilidad)
		}

		// --- Lanzamiento de rocas (mecánica original mejorada: telegrafiado + predicción) ---
		public float MinRockThrowRange = 6f;
		public float MaxRockThrowRange = 100f;
		public float RockWindupDuration = 0.8f;
		public float RockRecoverDuration = 0.5f;
		public float RockCooldownMin = 4.5f;
		public float RockCooldownMax = 7f;
		public bool RipRocksFromTerrain = true;    // Arranca rocas del propio terreno si no hay ItemsToLaunch

		// --- Golpe al suelo (contra grupos que lo rodean) ---
		public float SlamRadius = 4f;
		public float SlamDamage = 0.16f;           // La vida del ComponentHealth es normalizada (0..1)
		public float SlamForce = 34f;
		public float SlamCooldown = 14f;
		public float SlamMinTargets = 2f;
		public bool SlamBreaksBlocks = true;       // Solo rompe bloques frágiles (cristal, plantas...)
		public float SlamWindupDuration = 0.6f;
		public float SlamRecoverDuration = 0.6f;

		// --- Embestida con salto y puño demoledor ---
		public float ChargeCooldown = 12f;
		public float ChargeMinRange = 7f;
		public float ChargeMaxRange = 20f;
		public float ChargeWindupDuration = 0.4f;
		public float ChargeDashForce = 140f;
		public float ChargeDashDuration = 1.2f;
		public float ChargeLeapRange = 3.8f;
		public float ChargeLeapForce = 12f;
		public float ChargeRecoverDuration = 0.9f;
		public float MegaPunchForce = 42f;

		// --- Puños mejorados (el puño del Tank manda a la víctima por los aires, como en L4D) ---
		public bool EnhancedPunches = true;
		public float PunchKnockbackForce = 24f;

		// --- Derribo de barricadas (el Tank NO rodea: atraviesa muros y puertas) ---
		public bool BreaksBarricades = true;
		public float BarricadePunchInterval = 0.55f;

		// --- Ira (frustración acumulada cuando no puede alcanzar al objetivo) ---
		public float RageDuration = 10f;

		// --- Estado interno del Tank ---
		private TankPhase m_tankPhase = TankPhase.None;
		private float m_tankPhaseTimer;
		private float m_decisionTimer;
		private float m_rockCooldown;
		private float m_slamCooldown;
		private float m_chargeCooldown;
		private float m_retargetCooldown;
		private float m_roarCooldown;
		private float m_frustration;                // 0..100
		private float m_frustrationProbeTimer;
		private Vector3 m_frustrationLastPosition;
		private float m_rageTimer;
		private float m_rageSprintTimer;
		private float m_barricadeTimer;
		private int m_rockBlockIndex;               // 0 = sin resolver aún
		private bool m_chargeSpeedBoosted;
		private float m_chargeSavedMaxSpeed;

		// ==================== Charger ====================
		// Identidad L4D2: ariete de una sola vía. Telegrafía (Windup) -> embestida en línea
		// recta sin giro (Charge) -> agarra a la primera criatura contraria que toca y la
		// arrastra (carry, mecánica nativa ParentBody) -> al chocar contra un muro la estrella
		// contra él (slam) y la machaca repetidamente (Pummel). Si falla y golpea un muro sin
		// víctima queda aturdido: ventana de vulnerabilidad. La garra original se conserva
		// como ataque de respaldo cuerpo a cuerpo. Nombres con prefijo Charger* para no
		// chocar con los sintonizables del Tank.
		//
		// Daño del agarre (CORREGIDO, valores de la wiki de L4D2): el slam contra el muro
		// quita 10 de 100 de vida (15 en Avanzado/Versus, 20 en Experto) y el pummel machaca
		// repetidamente hasta agotar los PummelMaxHits golpes. El daño se expresa como
		// fracción de vida y el AttackResilience de la víctima lo amortigua por proporción
		// (ver InjureChargerGrabVictim): una víctima muy resistente SOBREVIVE al agarre y
		// ningún golpe del agarre puede quitar más del 75 % de la vida de una sola vez.
		// Antes el slam hacía Injure(30) directo y el pummel multiplicaba por el
		// AttackResilience: ambas cosas mataban en el primer golpe aunque la víctima
		// tuviera una resistencia altísima, porque ComponentHealth.Injure resta el monto
		// tal cual de la vida normalizada (0..1) SIN dividir entre AttackResilience.

		// Sintonizables por plantilla (todos opcionales: valores por defecto seguros).
		public float Probability = 1f;
		public float Force = 10f;
		public float ChargeSpeed = 17f;          // velocidad de embestida (m/s)
		public float ChargerMinRange = 5f;       // por debajo de esto usa la garra cuerpo a cuerpo
		public float ChargerMaxRange = 30f;      // alcance máximo para decidir cargar
		public float WindupTime = 0.7f;          // telegrafía antes de lanzarse
		public float ChargeMaxDistance = 35f;   // distancia máxima de carrera
		public float ChargeMaxDuration = 4f;    // duración máxima de carrera (segundos)
		public float CaptureRadius = 1.5f;      // radio de agarre frontal
												// Daño del estrellamiento contra el muro, como FRACCIÓN de vida (L4D2: 10 de 100 en
												// Fácil/Normal, 15 en Avanzado/Versus, 20 en Experto). El AttackResilience de la
												// víctima lo amortigua (ratio ChargerResilienceReference / AttackResilience con
												// topes; ver InjureChargerGrabVictim). OJO: antes era un "poder" absoluto (30) que
												// se pasaba directo a ComponentHealth.Injure y mataba de un golpe a cualquiera.
		public float ChargerSlamDamage = 0.10f;
		// AttackResilience de referencia para amortiguar el daño del agarre: una víctima con
		// esta resistencia recibe el daño base tal cual; el doble de resistente, la mitad;
		// la mitad de resistente, el doble (acotado entre 0.25x y 2x). Ajústala al
		// AttackResilience típico de los jugadores/criaturas de tu mod para calibrar.
		public float ChargerResilienceReference = 8f;
		public float PummelInterval = 0.65f;    // intervalo entre machacones
		public int PummelMaxHits = 5;           // machacones antes de soltar
		public float RecoverDuration = 1.3f;    // aturdimiento al fallar la carga
		public float ChargerCooldown = 8f;      // recarga entre cargas

		// Estado en tiempo de ejecución (no se persiste: se auto-limpia).
		private double m_lastHitTime;
		private bool m_hasHit;
		private float m_originalMaxSpeed;
		private ComponentBody m_currentVictimBody;
		private Vector3 m_chargeDirection;
		private Vector3 m_chargeStartPosition;
		private double m_chargeStartTime;
		private double m_windupEndTime;
		private double m_nextChargeTime;
		private double m_nextPummelTime;
		private double m_recoverEndTime;
		private int m_pummelHits;
		private ComponentCreature m_chargeAimTarget;
		private ComponentCreature m_chargeVictim;
		private ComponentBody m_chargeVictimBody;
		private bool m_chargeHadInputDisabled;
		private bool m_chargeTookControl;
		private ChargerDustParticleSystem m_chargerDustSystem;
		private readonly HashSet<ComponentBody> m_shovedBodies = new HashSet<ComponentBody>();
		private readonly DynamicArray<ComponentBody> m_chargerFoundBodies = new DynamicArray<ComponentBody>();

		// ==================== Boomer ====================
		private BoomerExplosionType m_boomerExplosionType;

		public float ActivationRange = 3f;
		public bool UseStandardExplosion = true;
		public bool UseCustomShockwave = false;
		public float ExplosionPressure = 80f;
		public bool IsIncendiary = false;
		public float ExplosionRadius = 10f;
		public float BlockDamageRadius = 8f;
		public float EntityDamageRadius = 10f;
		public float ShockwaveDamage = 100f;
		public float ShockwaveForce = 50f;
		public bool DestroyBlocks = true;
		public bool PreventExplosion = false;

		public float FireSpreadChance = 0.4f;
		public float FireDuration = 10f;

		public float PoisonRadius = 15f;
		public float PoisonIntensity = 300f;
		public float CloudDuration = 20.0f;
		public float CloudRadius = 12f;

		public float FreezePressure = 50f;
		public float FluDuration = 300f;
		public bool NoExplosionSound = false;

		public bool m_boomerExploded = false;
		public float m_boomerLastHealth = 0f;

		// ==================== Aquatic ====================
		// Infectado de agua, no jefe. Vive en el agua y ahi es peligroso,
		// fuera del agua solo puede escupir. El chase behavior sigue siendo el dueno
		// del objetivo y del movimiento: esto solo anade 3 habilidades encima.
		// 1) Torpedo: embestida en el agua, golpea y empuja.
		// 2) Chorro: proyectil NUESTRO de agua, no bloque. Viaja con particulas
		//    WaterSplashParticleSystem y al pegar hace dano en area + empuje.
		// 3) Remolino: tira hacia el centro a los que esten cerca en el agua y los deja lentos.
		// Pasiva: Ahogo: si te tiene a melee en el agua, te vacia el Air mas rapido.
		private enum AquaticPhase
		{
			None,
			Combat,
			SpitWindup,
			SpitRelease,
			SpitRecover,
			TorpedoWindup,
			TorpedoDash,
			TorpedoRecover,
			WhirlpoolWindup,
			WhirlpoolImpact,
			WhirlpoolRecover,
			BreachWindup,
			BreachLeap,
			BreachDrag,
			BreachRecover
		}

		public float AquaticSpitMinRange = 5f;
		public float AquaticSpitMaxRange = 22f;
		public float AquaticSpitWindupDuration = 0.7f;
		public float AquaticSpitRecoverDuration = 0.5f;
		public float AquaticSpitCooldownMin = 4f;
		public float AquaticSpitCooldownMax = 7f;
		public float AquaticSpitSpeed = 26f;
		public float AquaticSpitDamage = 0.12f;
		public float AquaticSpitForce = 14f;
		public float AquaticSpitRadius = 1.6f;
		public float AquaticSpitTrailInterval = 0.08f;

		public float AquaticTorpedoMinRange = 4f;
		public float AquaticTorpedoMaxRange = 18f;
		public float AquaticTorpedoWindupDuration = 0.6f;
		public float AquaticTorpedoDashDuration = 0.9f;
		public float AquaticTorpedoDashForce = 90f;
		public float AquaticTorpedoCooldown = 7f;
		public float AquaticTorpedoDamage = 0.08f;
		public float AquaticTorpedoForce = 18f;
		public float AquaticTorpedoRecoverDuration = 0.8f;

		public float AquaticWhirlpoolRadius = 5f;
		public float AquaticWhirlpoolDamage = 0.06f;
		public float AquaticWhirlpoolPullForce = 22f;
		public float AquaticWhirlpoolCooldown = 12f;
		public float AquaticWhirlpoolWindupDuration = 0.8f;
		public float AquaticWhirlpoolRecoverDuration = 0.7f;
		public float AquaticWhirlpoolSlowFactor = 0.35f;
		public float AquaticWhirlpoolSlowDuration = 1.5f;

		public float AquaticDrownRate = 0.35f;
		public float AquaticWhirlpoolDuration = 2f;
		public float AquaticSpitGravity = 9f;
		public float AquaticTorpedoTurnSpeed = 3f;
		public float AquaticRegenInWater = 0.015f;
		public float AquaticBreachMinRange = 3f;
		public float AquaticBreachMaxRange = 8f;
		public float AquaticBreachWindupDuration = 0.7f;
		public float AquaticBreachLeapDuration = 0.7f;
		public float AquaticBreachLeapForce = 14f;
		public float AquaticBreachCooldown = 10f;
		public float AquaticBreachDamage = 0.08f;
		public float AquaticBreachGrabRadius = 1.9f;
		public float AquaticBreachDragDuration = 0.9f;
		public float AquaticBreachRecoverDuration = 0.8f;
		public float AquaticBreachAirSteal = 0.3f;
		public float AquaticBreachMaxFallSpeed = 5f;

		private float m_aquaticBreachCooldown;
		private Vector3 m_aquaticBreachDirection;
		private Vector3 m_aquaticBreachWaterPosition;
		private ComponentCreature m_aquaticBreachTarget;
		private ComponentCreature m_aquaticBreachVictim;
		private ComponentBody m_aquaticBreachVictimBody;
		private float m_aquaticBreachFxTimer;
		private float m_aquaticBreachSavedFallFactor = 1f;
		private bool m_aquaticBreachFallShield;

		private AquaticPhase m_aquaticPhase = AquaticPhase.None;
		private float m_aquaticPhaseTimer;
		private float m_aquaticDecisionTimer;
		private float m_aquaticSpitCooldown;
		private float m_aquaticTorpedoCooldown;
		private float m_aquaticWhirlpoolCooldown;
		private Vector3 m_aquaticTorpedoDirection;
		private ComponentCreature m_aquaticTorpedoTarget;
		private float m_aquaticTorpedoOutOfWaterTime;
		private float m_aquaticWhirlpoolElapsed;
		private float m_aquaticWhirlpoolFxTimer;
		private Dictionary<ComponentBody, float> m_aquaticSlowedBodies = new Dictionary<ComponentBody, float>();
		private double m_aquaticSlowEndTime;
		private bool m_aquaticSpitActive;
		private Vector3 m_aquaticSpitPosition;
		private Vector3 m_aquaticSpitVelocity;
		private ComponentCreature m_aquaticSpitTarget;
		private float m_aquaticSpitLife;
		private float m_aquaticSpitMaxLife;
		private float m_aquaticSpitTrailTimer;

		// ==================== Chameleon ====================
		// Depredador no-jefe inspirado en camaleones reales:
		// 1) Lengua balistica: telegrafia breve, extension rapida con particulas
		//    (ChameleonTongueParticleSystem), enganche y ARRASTRE CONTINUO de la presa
		//    hasta la boca durante toda la retraccion. Si la presa es mas pesada que
		//    el camaleon (criatura grande / jefe), la lengua hace lo inverso: arrastra
		//    el CUERPO del camaleon hacia la presa, como un gancho.
		// 2) Emboscada / salto oportunista: al acercarse o romper el acecho, salta y
		//    golpea con bonus de emboscada sin convertirse en jefe.
		// 3) Camuflaje / acecho: quieto sin objetivo, se camufla y su siguiente golpe
		//    (lengua o emboscada) hace daño extra. Pegar al camaleon durante el agarre
		//    rompe la lengua y libera a la presa.
		private enum ChameleonPhase
		{
			None,
			Combat,
			TongueWindup,
			TongueExtend,
			TongueRetract,
			TongueRecover,
			AmbushLeap,
			AmbushRecover
		}

		public float ChameleonTongueMinRange = 4.5f;
		public float ChameleonTongueMaxRange = 14f;
		public float ChameleonTongueWindupDuration = 0.45f;
		public float ChameleonTongueSpeed = 34f;
		public float ChameleonTongueDamage = 0.10f;
		public float ChameleonTonguePullForce = 11f; // Legado: impulso inicial al enganchar. El arrastre real es PullSpeed.
		public float ChameleonTonguePullSpeed = 13f; // Velocidad real de arrastre: presa -> boca (o camaleon -> presa si es pesada)
		public float ChameleonTongueGrabMaxTime = 1.6f; // Si en este tiempo no llega, suelta.
		public float ChameleonTongueArriveDistance = 1.7f; // Distancia boca-presa para morder.
		public float ChameleonTongueBreakDistance = 20f; // Si se aleja mas, la lengua se rompe.
		public float ChameleonTongueDevourDamage = 0.16f; // Mordida final cuando la presa llega a la boca.
		public float ChameleonTongueHealOnDevour = 0.05f; // Vida que recupera el camaleon al morder.
		public float ChameleonTongueHeavyMassRatio = 1.5f; // Presa > camaleon * esto = arrastra al camaleon, no a la presa.
		public float ChameleonTongueBreakDamage = 0.05f; // Daño que debe recibir el camaleon para que la presa se libere.
		public float ChameleonTongueRecoverDuration = 0.65f;
		public float ChameleonTongueCooldownMin = 4.5f;
		public float ChameleonTongueCooldownMax = 7.5f;

		public float ChameleonAmbushMinRange = 3.5f;
		public float ChameleonAmbushMaxRange = 8.5f;
		public float ChameleonAmbushLeapForce = 10.5f;
		public float ChameleonAmbushDamage = 0.14f;
		public float ChameleonAmbushCooldown = 8f;
		public float ChameleonAmbushRecoverDuration = 0.55f;

		public float ChameleonCamoTime = 3f; // Quieto sin objetivo este tiempo = camuflado.
		public float ChameleonCamoBonusDamage = 0.08f; // Daño extra del primer golpe saliendo del camuflaje.
		public float ChameleonCamoOpacity = 0.18f; // Transparencia final en camuflaje: 1 = opaco, 0 = invisible. 0.18 deja silueta.
		public float ChameleonCamoFadeDuration = 0.6f; // Tiempo de fundido al entrar / salir del camuflaje.

		private ChameleonPhase m_chameleonPhase = ChameleonPhase.None;
		private float m_chameleonPhaseTimer;
		private float m_chameleonDecisionTimer;
		private float m_chameleonTongueCooldown;
		private float m_chameleonAmbushCooldown;
		private Vector3 m_chameleonTongueStart;
		private Vector3 m_chameleonTongueCurrentTip;
		private Vector3 m_chameleonTongueTargetPoint;
		private Vector3 m_chameleonTongueDirection;
		private ComponentCreature m_chameleonTongueTarget;
		private bool m_chameleonTongueHitApplied;
		private bool m_chameleonAmbushHitApplied;
		private ChameleonTongueParticleSystem m_chameleonTongueSystem;
		// --- Agarre de lengua (ESTE era el bug: antes no se guardaba a quien se habia pegado) ---
		private ComponentCreature m_chameleonGrabbedCreature;
		private ComponentBody m_chameleonGrabbedBody;
		private float m_chameleonGrabbedOriginalMaxSpeed;
		private float m_chameleonOwnOriginalMaxSpeed;
		private bool m_chameleonGrabbedIsHeavy;
		private float m_chameleonGrabTimer;
		private float m_chameleonGrabStartHealth;
		private bool m_chameleonHasGrab;
		// --- Camuflaje ---
		private float m_chameleonCamoTimer;
		private bool m_chameleonIsCamouflaged; // Bonus pendiente, no el estado visual.
		private bool m_chameleonCamoBonusPending;
		private float m_chameleonCamoFade; // 0 = opaco, 1 = camuflaje completo. Esto es lo que se ve.
		private float m_chameleonBaseTransparent = 1f; // Transparent original del XML, capturado la primera vez.
		private bool m_chameleonBaseTransparentCaptured;
		private float m_chameleonLastHealth;

		// --- Camuflaje: RenderingMode base (para restaurar) ---
		private ModelRenderingMode m_chameleonBaseRenderingMode = ModelRenderingMode.Solid;
		private bool m_chameleonBaseRenderingModeCaptured;

		// ==================== Flying / Volador ====================
		// Vuela con el locomotion original. Este componente solo decide CUANDO
		// picar, agarrar, tirar plumas o chillar, y escribe FlyOrder / impulsos.
		private enum FlyingPhase
		{
			None,
			Combat,
			DiveWindup,
			DiveDash,
			DiveRecover,
			GrabWindup,
			GrabDash,
			GrabCarry,
			GrabRecover,
			FeatherWindup,
			FeatherRelease,
			FeatherRecover,
			ScreechWindup,
			ScreechRelease,
			ScreechRecover
		}

		public float FlyingDiveMinRange = 6f;
		public float FlyingDiveMaxRange = 26f;
		public float FlyingDiveWindupDuration = 0.55f;
		public float FlyingDiveDashDuration = 0.9f;
		public float FlyingDiveRecoverDuration = 0.7f;
		public float FlyingDiveDashForce = 55f;
		public float FlyingDiveDamage = 0.12f;
		public float FlyingDiveForce = 16f;
		public float FlyingDiveCooldown = 4f;
		public float FlyingDivePredictTime = 0.35f;

		public float FlyingGrabMinRange = 3f;
		public float FlyingGrabMaxRange = 18f;
		public float FlyingGrabWindupDuration = 0.4f;
		public float FlyingGrabDashDuration = 1f;
		public float FlyingGrabCarryDuration = 1.6f;
		public float FlyingGrabRecoverDuration = 0.6f;
		public float FlyingGrabDashForce = 45f;
		public float FlyingGrabLiftForce = 30f;
		public float FlyingGrabCarryHeight = 7f;
		public float FlyingGrabDamage = 0.06f;
		public float FlyingGrabCooldown = 7f;
		public float FlyingGrabMaxVictimMass = 120f;

		public float FlyingFeatherMinRange = 8f;
		public float FlyingFeatherMaxRange = 28f;
		public float FlyingFeatherWindupDuration = 0.5f;
		public float FlyingFeatherRecoverDuration = 0.5f;
		public float FlyingFeatherCount = 3f;
		public float FlyingFeatherSpeed = 28f;
		public float FlyingFeatherDamage = 0.05f;
		public float FlyingFeatherRadius = 1.2f;
		public float FlyingFeatherForce = 8f;
		public float FlyingFeatherCooldownMin = 3f;
		public float FlyingFeatherCooldownMax = 5f;
		public float FlyingFeatherGravity = 9f;
		public float FlyingFeatherMaxLife = 1.6f;
		// Estallido PROPIO de la pluma: sin depender de la explosion original.
		public float FlyingFeatherExplosionRadius = 1.45f;
		public float FlyingFeatherExplosionCut = 12f;
		public bool FlyingFeatherExplosionBreaksBlocks = true;

		public float FlyingScreechRadius = 6f;
		public float FlyingScreechDamage = 0.04f;
		public float FlyingScreechForce = 18f;
		public float FlyingScreechStunTime = 0.6f;
		public float FlyingScreechMinTargets = 2f;
		public float FlyingScreechCooldown = 8f;
		public float FlyingScreechWindupDuration = 0.45f;
		public float FlyingScreechRecoverDuration = 0.6f;

		private FlyingPhase m_flyingPhase = FlyingPhase.None;
		private float m_flyingPhaseTimer;
		private float m_flyingDecisionTimer;
		private float m_flyingDiveCooldown;
		private float m_flyingGrabCooldown;
		private float m_flyingFeatherCooldown;
		private float m_flyingScreechCooldown;
		private Vector3 m_flyingDiveDirection;
		private ComponentCreature m_flyingDiveTarget;
		private FlyingParticleSystem m_flyingDiveSystem;
		private ComponentCreature m_flyingGrabVictim;
		private ComponentBody m_flyingGrabVictimBody;
		private float m_flyingGrabStartHeight;
		private float m_flyingSavedFallFactor = 1f;
		private bool m_flyingFallShield;
		private List<FlyingFeather> m_flyingFeathers = new List<FlyingFeather>();

		private class FlyingFeather
		{
			public Vector3 Position;
			public Vector3 Velocity;
			public float Life;
			public float TrailTimer;
			public ComponentCreature Target;
		}

		// ==================== Componentes ====================
		public ComponentCreature m_componentCreature;
		public ComponentHealth m_componentHealth;
		public ComponentBody m_componentBody;
		public ComponentMiner m_miner;
		public ComponentLocomotion m_componentLocomotion;
		public ComponentZombieChaseBehavior m_componentZombieChaseBehavior;
		public ComponentChaseBehavior m_componentChaseBehavior;
		public ComponentNewChaseBehavior m_componentNewChaseBehavior;
		public ComponentPathfinding m_componentPathfinding;
		public ComponentOnFire m_componentOnFire;

		// ==================== Subsistemas ====================
		public SubsystemProjectiles m_subsystemProjectiles;
		public SubsystemTime m_subsystemTime;
		public SubsystemBodies m_subsystemBodies;
		public SubsystemAudio m_subsystemAudio;
		public SubsystemParticles m_subsystemParticles;

		public SubsystemAttractNoise m_subsystemAttractNoise;
		public SubsystemExplosions m_subsystemExplosions;
		public SubsystemTerrain m_subsystemTerrain;
		public SubsystemFireBlockBehavior m_subsystemFire;
		public SubsystemFreezeExplosions m_subsystemFreezeExplosions;
		public SubsystemPoisonExplosions m_subsystemPoisonExplosions;
		public SubsystemNoise m_subsystemNoise;
		public SubsystemSoundMaterials m_subsystemSoundMaterials;

		public Random m_random = new Random();
		public StateMachine m_stateMachine = new StateMachine();

		public override float ImportanceLevel => 0f;
		public UpdateOrder UpdateOrder => UpdateOrder.Default;

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			base.Load(valuesDictionary, idToEntityMap);

			m_subsystemTime = base.Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemProjectiles = base.Project.FindSubsystem<SubsystemProjectiles>(true);
			m_subsystemBodies = base.Project.FindSubsystem<SubsystemBodies>(true);

			m_componentCreature = base.Entity.FindComponent<ComponentCreature>(true);
			m_componentHealth = base.Entity.FindComponent<ComponentHealth>(false);
			m_componentBody = base.Entity.FindComponent<ComponentBody>(false);
			m_componentZombieChaseBehavior = base.Entity.FindComponent<ComponentZombieChaseBehavior>(false);
			m_componentChaseBehavior = base.Entity.FindComponent<ComponentChaseBehavior>(false);
			m_componentNewChaseBehavior = base.Entity.FindComponent<ComponentNewChaseBehavior>(false);
			m_miner = base.Entity.FindComponent<ComponentMiner>(false);

			if (m_componentCreature != null)
				m_componentLocomotion = m_componentCreature.ComponentLocomotion;

			this.AbilityType = valuesDictionary.GetValue<SpecialInfectedType>("AbilityType");

			m_itemsToLaunch = valuesDictionary.GetValue<string>("ItemsToLaunch", "");
			Probability = valuesDictionary.GetValue<float>("Probability", 1f);
			Force = valuesDictionary.GetValue<float>("Force", 10f);

			ParseTankItems();

			// --- Inicialización específica del Boomer ---
			if (AbilityType == SpecialInfectedType.Boomer)
			{
				m_subsystemExplosions = base.Project.FindSubsystem<SubsystemExplosions>(true);
				m_subsystemAttractNoise = base.Project.FindSubsystem<SubsystemAttractNoise>(false);
				m_subsystemTerrain = base.Project.FindSubsystem<SubsystemTerrain>(true);
				m_subsystemFire = base.Project.FindSubsystem<SubsystemFireBlockBehavior>(true);
				m_subsystemFreezeExplosions = base.Project.FindSubsystem<SubsystemFreezeExplosions>(true);
				m_subsystemPoisonExplosions = base.Project.FindSubsystem<SubsystemPoisonExplosions>(false);

				string entityName = Entity.ValuesDictionary.DatabaseObject.Name;
				m_boomerExplosionType = BoomerExplosionCreatures.GetExplosionType(entityName);

				ClampBoomerValues();

				if (m_componentHealth != null)
					m_boomerLastHealth = m_componentHealth.Health;
			}

			// --- Inicialización específica del Tank: cerebro de combate estilo L4D ---
			if (AbilityType == SpecialInfectedType.Tank)
			{
				m_subsystemTerrain = base.Project.FindSubsystem<SubsystemTerrain>(true);
				m_subsystemNoise = base.Project.FindSubsystem<SubsystemNoise>(true);
				m_subsystemSoundMaterials = base.Project.FindSubsystem<SubsystemSoundMaterials>(false);
				m_componentPathfinding = base.Entity.FindComponent<ComponentPathfinding>(false);
				m_componentOnFire = base.Entity.FindComponent<ComponentOnFire>(false);

				// Lanzamiento de rocas (mantiene compatibilidad total con ItemsToLaunch original)
				MinRockThrowRange = valuesDictionary.GetValue<float>("MinRockThrowRange", MinRockThrowRange);
				MaxRockThrowRange = valuesDictionary.GetValue<float>("MaxRockThrowRange", MaxRockThrowRange);
				RockWindupDuration = valuesDictionary.GetValue<float>("RockWindupDuration", RockWindupDuration);
				RockRecoverDuration = valuesDictionary.GetValue<float>("RockRecoverDuration", RockRecoverDuration);
				RockCooldownMin = valuesDictionary.GetValue<float>("RockCooldownMin", RockCooldownMin);
				RockCooldownMax = valuesDictionary.GetValue<float>("RockCooldownMax", RockCooldownMax);
				RipRocksFromTerrain = valuesDictionary.GetValue<bool>("RipRocksFromTerrain", RipRocksFromTerrain);

				// Golpe al suelo
				SlamRadius = valuesDictionary.GetValue<float>("SlamRadius", SlamRadius);
				SlamDamage = valuesDictionary.GetValue<float>("SlamDamage", SlamDamage);
				SlamForce = valuesDictionary.GetValue<float>("SlamForce", SlamForce);
				SlamCooldown = valuesDictionary.GetValue<float>("SlamCooldown", SlamCooldown);
				SlamMinTargets = valuesDictionary.GetValue<float>("SlamMinTargets", SlamMinTargets);
				SlamBreaksBlocks = valuesDictionary.GetValue<bool>("SlamBreaksBlocks", SlamBreaksBlocks);
				SlamWindupDuration = valuesDictionary.GetValue<float>("SlamWindupDuration", SlamWindupDuration);
				SlamRecoverDuration = valuesDictionary.GetValue<float>("SlamRecoverDuration", SlamRecoverDuration);

				// Embestida
				ChargeCooldown = valuesDictionary.GetValue<float>("ChargeCooldown", ChargeCooldown);
				ChargeMinRange = valuesDictionary.GetValue<float>("ChargeMinRange", ChargeMinRange);
				ChargeMaxRange = valuesDictionary.GetValue<float>("ChargeMaxRange", ChargeMaxRange);
				ChargeWindupDuration = valuesDictionary.GetValue<float>("ChargeWindupDuration", ChargeWindupDuration);
				ChargeDashForce = valuesDictionary.GetValue<float>("ChargeDashForce", ChargeDashForce);
				ChargeDashDuration = valuesDictionary.GetValue<float>("ChargeDashDuration", ChargeDashDuration);
				ChargeLeapRange = valuesDictionary.GetValue<float>("ChargeLeapRange", ChargeLeapRange);
				ChargeLeapForce = valuesDictionary.GetValue<float>("ChargeLeapForce", ChargeLeapForce);
				ChargeRecoverDuration = valuesDictionary.GetValue<float>("ChargeRecoverDuration", ChargeRecoverDuration);
				MegaPunchForce = valuesDictionary.GetValue<float>("MegaPunchForce", MegaPunchForce);

				// Puños y barricadas
				EnhancedPunches = valuesDictionary.GetValue<bool>("EnhancedPunches", EnhancedPunches);
				PunchKnockbackForce = valuesDictionary.GetValue<float>("PunchKnockbackForce", PunchKnockbackForce);
				BreaksBarricades = valuesDictionary.GetValue<bool>("BreaksBarricades", BreaksBarricades);
				BarricadePunchInterval = valuesDictionary.GetValue<float>("BarricadePunchInterval", BarricadePunchInterval);

				// Ira
				RageDuration = valuesDictionary.GetValue<float>("RageDuration", RageDuration);

				// Reacción a recibir daño: cambia de objetivo si le pegan desde mucho más cerca
				if (m_componentHealth != null)
					m_componentHealth.Injured += OnTankInjured;

				if (m_componentBody != null)
					m_frustrationLastPosition = m_componentBody.Position;
				m_nextUpdateTime = 0.0;
			}

			// --- Inicialización específica del Charger ---
			if (AbilityType == SpecialInfectedType.Charger)
			{
				m_subsystemTerrain = base.Project.FindSubsystem<SubsystemTerrain>(true);
				m_subsystemAudio = base.Project.FindSubsystem<SubsystemAudio>(true);
				m_subsystemParticles = base.Project.FindSubsystem<SubsystemParticles>(true);

				ChargeSpeed = valuesDictionary.GetValue<float>("ChargeSpeed", ChargeSpeed);
				ChargerMinRange = valuesDictionary.GetValue<float>("ChargerMinRange", ChargerMinRange);
				ChargerMaxRange = valuesDictionary.GetValue<float>("ChargerMaxRange", ChargerMaxRange);
				WindupTime = valuesDictionary.GetValue<float>("WindupTime", WindupTime);
				ChargeMaxDistance = valuesDictionary.GetValue<float>("ChargeMaxDistance", ChargeMaxDistance);
				ChargeMaxDuration = valuesDictionary.GetValue<float>("ChargeMaxDuration", ChargeMaxDuration);
				CaptureRadius = valuesDictionary.GetValue<float>("CaptureRadius", CaptureRadius);
				ChargerSlamDamage = valuesDictionary.GetValue<float>("ChargerSlamDamage", ChargerSlamDamage);
				ChargerResilienceReference = valuesDictionary.GetValue<float>("ChargerResilienceReference", ChargerResilienceReference);
				PummelInterval = valuesDictionary.GetValue<float>("PummelInterval", PummelInterval);
				PummelMaxHits = valuesDictionary.GetValue<int>("PummelMaxHits", PummelMaxHits);
				RecoverDuration = valuesDictionary.GetValue<float>("RecoverDuration", RecoverDuration);
				ChargerCooldown = valuesDictionary.GetValue<float>("ChargerCooldown", ChargerCooldown);

				ClampChargerValues();
				m_nextChargeTime = m_random.Float(2f, 5f); // pequeña tregua tras aparecer
			}

			// --- Inicializacion especifica del Aquatic ---
			if (AbilityType == SpecialInfectedType.Aquatic)
			{
				m_subsystemTerrain = base.Project.FindSubsystem<SubsystemTerrain>(true);
				m_subsystemAudio = base.Project.FindSubsystem<SubsystemAudio>(true);
				m_subsystemParticles = base.Project.FindSubsystem<SubsystemParticles>(true);
				m_subsystemNoise = base.Project.FindSubsystem<SubsystemNoise>(true);
				m_componentPathfinding = base.Entity.FindComponent<ComponentPathfinding>(false);
				AquaticSpitMinRange = valuesDictionary.GetValue<float>("AquaticSpitMinRange", AquaticSpitMinRange);
				AquaticSpitMaxRange = valuesDictionary.GetValue<float>("AquaticSpitMaxRange", AquaticSpitMaxRange);
				AquaticSpitWindupDuration = valuesDictionary.GetValue<float>("AquaticSpitWindupDuration", AquaticSpitWindupDuration);
				AquaticSpitRecoverDuration = valuesDictionary.GetValue<float>("AquaticSpitRecoverDuration", AquaticSpitRecoverDuration);
				AquaticSpitCooldownMin = valuesDictionary.GetValue<float>("AquaticSpitCooldownMin", AquaticSpitCooldownMin);
				AquaticSpitCooldownMax = valuesDictionary.GetValue<float>("AquaticSpitCooldownMax", AquaticSpitCooldownMax);
				AquaticSpitSpeed = valuesDictionary.GetValue<float>("AquaticSpitSpeed", AquaticSpitSpeed);
				AquaticSpitDamage = valuesDictionary.GetValue<float>("AquaticSpitDamage", AquaticSpitDamage);
				AquaticSpitForce = valuesDictionary.GetValue<float>("AquaticSpitForce", AquaticSpitForce);
				AquaticSpitRadius = valuesDictionary.GetValue<float>("AquaticSpitRadius", AquaticSpitRadius);
				AquaticSpitTrailInterval = valuesDictionary.GetValue<float>("AquaticSpitTrailInterval", AquaticSpitTrailInterval);
				AquaticTorpedoMinRange = valuesDictionary.GetValue<float>("AquaticTorpedoMinRange", AquaticTorpedoMinRange);
				AquaticTorpedoMaxRange = valuesDictionary.GetValue<float>("AquaticTorpedoMaxRange", AquaticTorpedoMaxRange);
				AquaticTorpedoWindupDuration = valuesDictionary.GetValue<float>("AquaticTorpedoWindupDuration", AquaticTorpedoWindupDuration);
				AquaticTorpedoDashDuration = valuesDictionary.GetValue<float>("AquaticTorpedoDashDuration", AquaticTorpedoDashDuration);
				AquaticTorpedoDashForce = valuesDictionary.GetValue<float>("AquaticTorpedoDashForce", AquaticTorpedoDashForce);
				AquaticTorpedoCooldown = valuesDictionary.GetValue<float>("AquaticTorpedoCooldown", AquaticTorpedoCooldown);
				AquaticTorpedoDamage = valuesDictionary.GetValue<float>("AquaticTorpedoDamage", AquaticTorpedoDamage);
				AquaticTorpedoForce = valuesDictionary.GetValue<float>("AquaticTorpedoForce", AquaticTorpedoForce);
				AquaticTorpedoRecoverDuration = valuesDictionary.GetValue<float>("AquaticTorpedoRecoverDuration", AquaticTorpedoRecoverDuration);
				AquaticWhirlpoolRadius = valuesDictionary.GetValue<float>("AquaticWhirlpoolRadius", AquaticWhirlpoolRadius);
				AquaticWhirlpoolDamage = valuesDictionary.GetValue<float>("AquaticWhirlpoolDamage", AquaticWhirlpoolDamage);
				AquaticWhirlpoolPullForce = valuesDictionary.GetValue<float>("AquaticWhirlpoolPullForce", AquaticWhirlpoolPullForce);
				AquaticWhirlpoolCooldown = valuesDictionary.GetValue<float>("AquaticWhirlpoolCooldown", AquaticWhirlpoolCooldown);
				AquaticWhirlpoolWindupDuration = valuesDictionary.GetValue<float>("AquaticWhirlpoolWindupDuration", AquaticWhirlpoolWindupDuration);
				AquaticWhirlpoolRecoverDuration = valuesDictionary.GetValue<float>("AquaticWhirlpoolRecoverDuration", AquaticWhirlpoolRecoverDuration);
				AquaticWhirlpoolSlowFactor = valuesDictionary.GetValue<float>("AquaticWhirlpoolSlowFactor", AquaticWhirlpoolSlowFactor);
				AquaticWhirlpoolSlowDuration = valuesDictionary.GetValue<float>("AquaticWhirlpoolSlowDuration", AquaticWhirlpoolSlowDuration);
				AquaticDrownRate = valuesDictionary.GetValue<float>("AquaticDrownRate", AquaticDrownRate);
				AquaticWhirlpoolDuration = valuesDictionary.GetValue<float>("AquaticWhirlpoolDuration", AquaticWhirlpoolDuration);
				AquaticSpitGravity = valuesDictionary.GetValue<float>("AquaticSpitGravity", AquaticSpitGravity);
				AquaticTorpedoTurnSpeed = valuesDictionary.GetValue<float>("AquaticTorpedoTurnSpeed", AquaticTorpedoTurnSpeed);
				AquaticRegenInWater = valuesDictionary.GetValue<float>("AquaticRegenInWater", AquaticRegenInWater);
				AquaticBreachMinRange = valuesDictionary.GetValue<float>("AquaticBreachMinRange", AquaticBreachMinRange);
				AquaticBreachMaxRange = valuesDictionary.GetValue<float>("AquaticBreachMaxRange", AquaticBreachMaxRange);
				AquaticBreachWindupDuration = valuesDictionary.GetValue<float>("AquaticBreachWindupDuration", AquaticBreachWindupDuration);
				AquaticBreachLeapDuration = valuesDictionary.GetValue<float>("AquaticBreachLeapDuration", AquaticBreachLeapDuration);
				AquaticBreachLeapForce = valuesDictionary.GetValue<float>("AquaticBreachLeapForce", AquaticBreachLeapForce);
				AquaticBreachCooldown = valuesDictionary.GetValue<float>("AquaticBreachCooldown", AquaticBreachCooldown);
				AquaticBreachDamage = valuesDictionary.GetValue<float>("AquaticBreachDamage", AquaticBreachDamage);
				AquaticBreachGrabRadius = valuesDictionary.GetValue<float>("AquaticBreachGrabRadius", AquaticBreachGrabRadius);
				AquaticBreachDragDuration = valuesDictionary.GetValue<float>("AquaticBreachDragDuration", AquaticBreachDragDuration);
				AquaticBreachRecoverDuration = valuesDictionary.GetValue<float>("AquaticBreachRecoverDuration", AquaticBreachRecoverDuration);
				AquaticBreachAirSteal = valuesDictionary.GetValue<float>("AquaticBreachAirSteal", AquaticBreachAirSteal);
				AquaticBreachMaxFallSpeed = valuesDictionary.GetValue<float>("AquaticBreachMaxFallSpeed", AquaticBreachMaxFallSpeed);
				m_aquaticBreachCooldown = m_random.Float(2f, 4f);
				m_aquaticSpitCooldown = m_random.Float(1f, 3f);
			}

			// --- Inicializacion especifica del Chameleon ---
			if (AbilityType == SpecialInfectedType.Chameleon)
			{
				m_subsystemTerrain = base.Project.FindSubsystem<SubsystemTerrain>(true);
				m_subsystemAudio = base.Project.FindSubsystem<SubsystemAudio>(true);
				m_subsystemParticles = base.Project.FindSubsystem<SubsystemParticles>(true);
				m_subsystemNoise = base.Project.FindSubsystem<SubsystemNoise>(true);
				m_componentPathfinding = base.Entity.FindComponent<ComponentPathfinding>(false);

				ChameleonTongueMinRange = valuesDictionary.GetValue<float>("ChameleonTongueMinRange", ChameleonTongueMinRange);
				ChameleonTongueMaxRange = valuesDictionary.GetValue<float>("ChameleonTongueMaxRange", ChameleonTongueMaxRange);
				ChameleonTongueWindupDuration = valuesDictionary.GetValue<float>("ChameleonTongueWindupDuration", ChameleonTongueWindupDuration);
				ChameleonTongueSpeed = valuesDictionary.GetValue<float>("ChameleonTongueSpeed", ChameleonTongueSpeed);
				ChameleonTongueDamage = valuesDictionary.GetValue<float>("ChameleonTongueDamage", ChameleonTongueDamage);
				ChameleonTonguePullForce = valuesDictionary.GetValue<float>("ChameleonTonguePullForce", ChameleonTonguePullForce);
				ChameleonTonguePullSpeed = valuesDictionary.GetValue<float>("ChameleonTonguePullSpeed", ChameleonTonguePullSpeed);
				ChameleonTongueGrabMaxTime = valuesDictionary.GetValue<float>("ChameleonTongueGrabMaxTime", ChameleonTongueGrabMaxTime);
				ChameleonTongueArriveDistance = valuesDictionary.GetValue<float>("ChameleonTongueArriveDistance", ChameleonTongueArriveDistance);
				ChameleonTongueBreakDistance = valuesDictionary.GetValue<float>("ChameleonTongueBreakDistance", ChameleonTongueBreakDistance);
				ChameleonTongueDevourDamage = valuesDictionary.GetValue<float>("ChameleonTongueDevourDamage", ChameleonTongueDevourDamage);
				ChameleonTongueHealOnDevour = valuesDictionary.GetValue<float>("ChameleonTongueHealOnDevour", ChameleonTongueHealOnDevour);
				ChameleonTongueHeavyMassRatio = valuesDictionary.GetValue<float>("ChameleonTongueHeavyMassRatio", ChameleonTongueHeavyMassRatio);
				ChameleonTongueBreakDamage = valuesDictionary.GetValue<float>("ChameleonTongueBreakDamage", ChameleonTongueBreakDamage);
				ChameleonTongueRecoverDuration = valuesDictionary.GetValue<float>("ChameleonTongueRecoverDuration", ChameleonTongueRecoverDuration);
				ChameleonTongueCooldownMin = valuesDictionary.GetValue<float>("ChameleonTongueCooldownMin", ChameleonTongueCooldownMin);
				ChameleonTongueCooldownMax = valuesDictionary.GetValue<float>("ChameleonTongueCooldownMax", ChameleonTongueCooldownMax);

				ChameleonAmbushMinRange = valuesDictionary.GetValue<float>("ChameleonAmbushMinRange", ChameleonAmbushMinRange);
				ChameleonAmbushMaxRange = valuesDictionary.GetValue<float>("ChameleonAmbushMaxRange", ChameleonAmbushMaxRange);
				ChameleonAmbushLeapForce = valuesDictionary.GetValue<float>("ChameleonAmbushLeapForce", ChameleonAmbushLeapForce);
				// CORREGIDO: antes usaba ChameleonTongueDamage como default y pisaba el 0.14 con 0.10
				ChameleonAmbushDamage = valuesDictionary.GetValue<float>("ChameleonAmbushDamage", ChameleonAmbushDamage);
				ChameleonAmbushCooldown = valuesDictionary.GetValue<float>("ChameleonAmbushCooldown", ChameleonAmbushCooldown);
				ChameleonAmbushRecoverDuration = valuesDictionary.GetValue<float>("ChameleonAmbushRecoverDuration", ChameleonAmbushRecoverDuration);

				ChameleonCamoTime = valuesDictionary.GetValue<float>("ChameleonCamoTime", ChameleonCamoTime);
				ChameleonCamoBonusDamage = valuesDictionary.GetValue<float>("ChameleonCamoBonusDamage", ChameleonCamoBonusDamage);
				ChameleonCamoOpacity = valuesDictionary.GetValue<float>("ChameleonCamoOpacity", ChameleonCamoOpacity);
				ChameleonCamoFadeDuration = valuesDictionary.GetValue<float>("ChameleonCamoFadeDuration", ChameleonCamoFadeDuration);

				m_chameleonTongueCooldown = m_random.Float(1.5f, 3.5f);
				m_chameleonAmbushCooldown = m_random.Float(2f, 4.5f);
				m_chameleonLastHealth = (m_componentHealth != null) ? m_componentHealth.Health : 0f;
			}

			if (AbilityType == SpecialInfectedType.Flying)
			{
				m_subsystemTerrain = base.Project.FindSubsystem<SubsystemTerrain>(true);
				m_subsystemAudio = base.Project.FindSubsystem<SubsystemAudio>(true);
				m_subsystemParticles = base.Project.FindSubsystem<SubsystemParticles>(true);
				m_subsystemNoise = base.Project.FindSubsystem<SubsystemNoise>(true);

				FlyingDiveMinRange = valuesDictionary.GetValue<float>("FlyingDiveMinRange", FlyingDiveMinRange);
				FlyingDiveMaxRange = valuesDictionary.GetValue<float>("FlyingDiveMaxRange", FlyingDiveMaxRange);
				FlyingDiveWindupDuration = valuesDictionary.GetValue<float>("FlyingDiveWindupDuration", FlyingDiveWindupDuration);
				FlyingDiveDashDuration = valuesDictionary.GetValue<float>("FlyingDiveDashDuration", FlyingDiveDashDuration);
				FlyingDiveRecoverDuration = valuesDictionary.GetValue<float>("FlyingDiveRecoverDuration", FlyingDiveRecoverDuration);
				FlyingDiveDashForce = valuesDictionary.GetValue<float>("FlyingDiveDashForce", FlyingDiveDashForce);
				FlyingDiveDamage = valuesDictionary.GetValue<float>("FlyingDiveDamage", FlyingDiveDamage);
				FlyingDiveForce = valuesDictionary.GetValue<float>("FlyingDiveForce", FlyingDiveForce);
				FlyingDiveCooldown = valuesDictionary.GetValue<float>("FlyingDiveCooldown", FlyingDiveCooldown);
				FlyingDivePredictTime = valuesDictionary.GetValue<float>("FlyingDivePredictTime", FlyingDivePredictTime);

				FlyingGrabMinRange = valuesDictionary.GetValue<float>("FlyingGrabMinRange", FlyingGrabMinRange);
				FlyingGrabMaxRange = valuesDictionary.GetValue<float>("FlyingGrabMaxRange", FlyingGrabMaxRange);
				FlyingGrabWindupDuration = valuesDictionary.GetValue<float>("FlyingGrabWindupDuration", FlyingGrabWindupDuration);
				FlyingGrabDashDuration = valuesDictionary.GetValue<float>("FlyingGrabDashDuration", FlyingGrabDashDuration);
				FlyingGrabCarryDuration = valuesDictionary.GetValue<float>("FlyingGrabCarryDuration", FlyingGrabCarryDuration);
				FlyingGrabRecoverDuration = valuesDictionary.GetValue<float>("FlyingGrabRecoverDuration", FlyingGrabRecoverDuration);
				FlyingGrabDashForce = valuesDictionary.GetValue<float>("FlyingGrabDashForce", FlyingGrabDashForce);
				FlyingGrabLiftForce = valuesDictionary.GetValue<float>("FlyingGrabLiftForce", FlyingGrabLiftForce);
				FlyingGrabCarryHeight = valuesDictionary.GetValue<float>("FlyingGrabCarryHeight", FlyingGrabCarryHeight);
				FlyingGrabDamage = valuesDictionary.GetValue<float>("FlyingGrabDamage", FlyingGrabDamage);
				FlyingGrabCooldown = valuesDictionary.GetValue<float>("FlyingGrabCooldown", FlyingGrabCooldown);
				FlyingGrabMaxVictimMass = valuesDictionary.GetValue<float>("FlyingGrabMaxVictimMass", FlyingGrabMaxVictimMass);

				FlyingFeatherMinRange = valuesDictionary.GetValue<float>("FlyingFeatherMinRange", FlyingFeatherMinRange);
				FlyingFeatherMaxRange = valuesDictionary.GetValue<float>("FlyingFeatherMaxRange", FlyingFeatherMaxRange);
				FlyingFeatherWindupDuration = valuesDictionary.GetValue<float>("FlyingFeatherWindupDuration", FlyingFeatherWindupDuration);
				FlyingFeatherRecoverDuration = valuesDictionary.GetValue<float>("FlyingFeatherRecoverDuration", FlyingFeatherRecoverDuration);
				FlyingFeatherCount = valuesDictionary.GetValue<float>("FlyingFeatherCount", FlyingFeatherCount);
				FlyingFeatherSpeed = valuesDictionary.GetValue<float>("FlyingFeatherSpeed", FlyingFeatherSpeed);
				FlyingFeatherDamage = valuesDictionary.GetValue<float>("FlyingFeatherDamage", FlyingFeatherDamage);
				FlyingFeatherRadius = valuesDictionary.GetValue<float>("FlyingFeatherRadius", FlyingFeatherRadius);
				FlyingFeatherForce = valuesDictionary.GetValue<float>("FlyingFeatherForce", FlyingFeatherForce);
				FlyingFeatherCooldownMin = valuesDictionary.GetValue<float>("FlyingFeatherCooldownMin", FlyingFeatherCooldownMin);
				FlyingFeatherCooldownMax = valuesDictionary.GetValue<float>("FlyingFeatherCooldownMax", FlyingFeatherCooldownMax);
				FlyingFeatherGravity = valuesDictionary.GetValue<float>("FlyingFeatherGravity", FlyingFeatherGravity);
				FlyingFeatherMaxLife = valuesDictionary.GetValue<float>("FlyingFeatherMaxLife", FlyingFeatherMaxLife);
				FlyingFeatherExplosionRadius = valuesDictionary.GetValue<float>("FlyingFeatherExplosionRadius", FlyingFeatherExplosionRadius);
				FlyingFeatherExplosionCut = valuesDictionary.GetValue<float>("FlyingFeatherExplosionCut", FlyingFeatherExplosionCut);
				FlyingFeatherExplosionBreaksBlocks = valuesDictionary.GetValue<bool>("FlyingFeatherExplosionBreaksBlocks", FlyingFeatherExplosionBreaksBlocks);

				FlyingScreechRadius = valuesDictionary.GetValue<float>("FlyingScreechRadius", FlyingScreechRadius);
				FlyingScreechDamage = valuesDictionary.GetValue<float>("FlyingScreechDamage", FlyingScreechDamage);
				FlyingScreechForce = valuesDictionary.GetValue<float>("FlyingScreechForce", FlyingScreechForce);
				FlyingScreechStunTime = valuesDictionary.GetValue<float>("FlyingScreechStunTime", FlyingScreechStunTime);
				FlyingScreechMinTargets = valuesDictionary.GetValue<float>("FlyingScreechMinTargets", FlyingScreechMinTargets);
				FlyingScreechCooldown = valuesDictionary.GetValue<float>("FlyingScreechCooldown", FlyingScreechCooldown);
				FlyingScreechWindupDuration = valuesDictionary.GetValue<float>("FlyingScreechWindupDuration", FlyingScreechWindupDuration);
				FlyingScreechRecoverDuration = valuesDictionary.GetValue<float>("FlyingScreechRecoverDuration", FlyingScreechRecoverDuration);
			}

			m_stateMachine.AddState("Idle", null, null, null);
			m_stateMachine.AddState("Hit", null, null, null);
			m_stateMachine.AddState("Windup", null, null, null);
			m_stateMachine.AddState("Charge", null, null, null);
			m_stateMachine.AddState("Pummel", null, null, null);
			m_stateMachine.AddState("Recover", null, null, null);
			m_stateMachine.TransitionTo("Idle");

			IsActive = true;
		}

		private void ClampBoomerValues()
		{
			switch (m_boomerExplosionType)
			{
				case BoomerExplosionType.Normal:
				case BoomerExplosionType.Fire:
					ActivationRange = MathUtils.Clamp(ActivationRange, 0.5f, 20f);
					ExplosionRadius = MathUtils.Clamp(ExplosionRadius, 1f, 50f);
					BlockDamageRadius = MathUtils.Clamp(BlockDamageRadius, 0f, ExplosionRadius);
					EntityDamageRadius = MathUtils.Clamp(EntityDamageRadius, 0f, ExplosionRadius * 1.5f);
					if (ExplosionRadius > 15f) ExplosionPressure = MathUtils.Max(ExplosionPressure, 60f);
					else if (ExplosionRadius > 8f) ExplosionPressure = MathUtils.Max(ExplosionPressure, 40f);
					ExplosionPressure = MathUtils.Clamp(ExplosionPressure, 10f, 200f);
					ShockwaveDamage = MathUtils.Clamp(ShockwaveDamage, 0f, 1000f);
					ShockwaveForce = MathUtils.Clamp(ShockwaveForce, 0f, 300f);
					if (m_boomerExplosionType == BoomerExplosionType.Fire)
					{
						FireSpreadChance = MathUtils.Clamp(FireSpreadChance, 0f, 1f);
						FireDuration = MathUtils.Clamp(FireDuration, 1f, 60f);
					}
					break;

				case BoomerExplosionType.Poison:
					PoisonRadius = MathUtils.Clamp(PoisonRadius, 1f, 20f);
					PoisonIntensity = MathUtils.Clamp(PoisonIntensity, 10f, 600f);
					CloudDuration = MathUtils.Clamp(CloudDuration, 2f, 60f);
					CloudRadius = MathUtils.Clamp(CloudRadius, 2f, 15f);
					ExplosionPressure = MathUtils.Clamp(ExplosionPressure, 10f, 100f);
					break;

				case BoomerExplosionType.Frozen:
					FreezePressure = MathUtils.Clamp(FreezePressure, 10f, 200f);
					FluDuration = MathUtils.Clamp(FluDuration, 0f, 600f);
					break;
			}
		}

		private void ParseTankItems()
		{
			m_launchItemIndices.Clear();
			if (!string.IsNullOrEmpty(m_itemsToLaunch))
			{
				string[] items = m_itemsToLaunch.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
				foreach (string item in items)
				{
					string trimmedItem = item.Trim();
					if (string.IsNullOrEmpty(trimmedItem)) continue;
					if (trimmedItem.Contains(":"))
					{
						string[] parts = trimmedItem.Split(':');
						string blockName = parts[0].Trim();
						string variantStr = parts[1].Trim();
						int blockIndex = BlocksManager.GetBlockIndex(blockName, false);
						if (blockIndex <= 0) continue;
						if (int.TryParse(variantStr, out int variant))
							m_launchItemIndices.Add(Terrain.MakeBlockValue(blockIndex, 0, variant));
						else
							m_launchItemIndices.Add(Terrain.MakeBlockValue(blockIndex, 0, 0));
					}
					else
					{
						if (int.TryParse(trimmedItem, out int directIndex))
						{
							if (directIndex <= 0) continue;
							if (Terrain.ExtractContents(directIndex) <= 0) continue;
							m_launchItemIndices.Add(directIndex);
						}
						else
						{
							int blockIndex = BlocksManager.GetBlockIndex(trimmedItem, false);
							if (blockIndex <= 0) continue;
							m_launchItemIndices.Add(Terrain.MakeBlockValue(blockIndex, 0, 0));
						}
					}
				}
			}
			// Sin fallback a 0: si no hay items validos, la lista queda vacia y el Tank no lanza nada.
			m_currentItemIndex = 0;
		}

		public void Update(float dt)
		{
			if (AchievementsManager.IsCelebrationActive) return;
			if (m_componentCreature == null) return;

			switch (AbilityType)
			{
				case SpecialInfectedType.Tank:
					UpdateTank(dt);
					break;
				case SpecialInfectedType.Charger:
					UpdateCharger(dt);
					break;
				case SpecialInfectedType.Boomer:
					UpdateBoomer();
					break;
				case SpecialInfectedType.Aquatic:
					UpdateAquatic(dt);
					break;
				case SpecialInfectedType.Chameleon:
					UpdateChameleon(dt);
					break;
				case SpecialInfectedType.Flying:
					UpdateFlying(dt);
					break;
			}

			// Poses de los infectados NO jefes (Chameleon / Aquatic): overlay sobre el modelo
			// zombie. Dentro solo se acepta ComponentNewZombieModel; los humanos ni se enteran.
			DriveSpecialInfectedAnimations();
		}

		private void UpdateFlying(float dt)
		{
			if (m_componentBody == null) return;
			if (m_componentHealth != null && m_componentHealth.Health <= 0f)
			{
				ReleaseFlyingGrab(false);
				ResetFlyingCombat();
				return;
			}

			m_flyingDiveCooldown -= dt;
			m_flyingGrabCooldown -= dt;
			m_flyingFeatherCooldown -= dt;
			m_flyingScreechCooldown -= dt;

			// Las plumas siguen volando aunque el volador ya este en recover.
			UpdateFlyingFeathers(dt);

			ComponentCreature target = GetTarget();
			bool targetValid = (target != null &&
				target.ComponentHealth != null && target.ComponentHealth.Health > 0f);

			switch (m_flyingPhase)
			{
				case FlyingPhase.None:
					if (targetValid) EnterFlyingPhase(FlyingPhase.Combat);
					break;

				case FlyingPhase.Combat:
					if (!targetValid) { EnterFlyingPhase(FlyingPhase.None); break; }
					m_flyingDecisionTimer += dt;
					if (m_flyingDecisionTimer < 0.25f) break;
					m_flyingDecisionTimer = 0f;
					float dist = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);
					if (ShouldFlyingScreech(target)) EnterFlyingPhase(FlyingPhase.ScreechWindup);
					else if (ShouldFlyingGrab(target, dist)) EnterFlyingPhase(FlyingPhase.GrabWindup);
					else if (ShouldFlyingDive(target, dist)) EnterFlyingPhase(FlyingPhase.DiveWindup);
					else if (ShouldFlyingFeather(target, dist)) EnterFlyingPhase(FlyingPhase.FeatherWindup);
					break;

				case FlyingPhase.DiveWindup:
					if (!targetValid) { EnterFlyingPhase(FlyingPhase.DiveRecover); break; }
					HoverFlying(0.25f);
					TrackTarget(target);
					m_flyingPhaseTimer += dt;
					if (m_flyingPhaseTimer >= FlyingDiveWindupDuration)
					{
						Vector3 aim = target.ComponentBody.Position +
							new Vector3(0f, target.ComponentBody.StanceBoxSize.Y * 0.5f, 0f);
						aim += target.ComponentBody.Velocity * FlyingDivePredictTime;
						Vector3 toAim = aim - m_componentBody.Position;
						if (toAim.LengthSquared() < 0.001f) { EnterFlyingPhase(FlyingPhase.DiveRecover); break; }
						m_flyingDiveDirection = Vector3.Normalize(toAim);
						m_flyingDiveTarget = target;
						EnableFlyingFallShield();
						StartFlyingDiveTrail();
						EnterFlyingPhase(FlyingPhase.DiveDash);
					}
					break;

				case FlyingPhase.DiveDash:
					m_flyingPhaseTimer += dt;
					if (m_flyingDiveTarget == null || m_flyingDiveTarget.ComponentHealth == null ||
						m_flyingDiveTarget.ComponentHealth.Health <= 0f)
					{ EnterFlyingPhase(FlyingPhase.DiveRecover); break; }
					if (m_componentBody.StandingOnValue != null || m_componentBody.StandingOnBody != null)
					{ EnterFlyingPhase(FlyingPhase.DiveRecover); break; }
					// Correccion leve hacia el objetivo, como el torpedo acuatico.
					if (m_flyingDiveTarget.ComponentBody != null)
					{
						Vector3 desired = m_flyingDiveTarget.ComponentBody.Position - m_componentBody.Position;
						if (desired.LengthSquared() > 0.001f)
						{
							desired = Vector3.Normalize(desired);
							float turn = MathUtils.Clamp(3f * dt, 0f, 1f);
							m_flyingDiveDirection = Vector3.Normalize(m_flyingDiveDirection * (1f - turn) + desired * turn);
						}
					}
					if (m_componentLocomotion != null) m_componentLocomotion.FlyOrder = m_flyingDiveDirection;
					m_componentBody.ApplyImpulse(m_flyingDiveDirection * FlyingDiveDashForce * dt);
					UpdateFlyingDiveTrail();
					if (IsTargetInAttackRange(m_flyingDiveTarget.ComponentBody))
					{
						ComponentHealth victimHealth = m_flyingDiveTarget.ComponentHealth;
						if (victimHealth != null && victimHealth.Health > 0f)
							victimHealth.Injure(FlyingDiveDamage, m_componentCreature, false,
								string.Format(LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 12), m_componentCreature?.DisplayName));
						Vector3 push = m_flyingDiveDirection;
						push.Y -= 0.35f;
						if (push.LengthSquared() > 0.001f) push = Vector3.Normalize(push);
						m_flyingDiveTarget.ComponentBody.ApplyImpulse(push * FlyingDiveForce);
						EnterFlyingPhase(FlyingPhase.DiveRecover);
						break;
					}
					if (m_flyingPhaseTimer >= FlyingDiveDashDuration) EnterFlyingPhase(FlyingPhase.DiveRecover);
					break;

				case FlyingPhase.DiveRecover:
					HoverFlying(0.3f);
					m_flyingPhaseTimer += dt;
					if (m_flyingPhaseTimer >= FlyingDiveRecoverDuration)
					{
						DisableFlyingFallShield();
						m_flyingDiveCooldown = FlyingDiveCooldown;
						m_flyingDiveTarget = null;
						EnterFlyingPhase(FlyingPhase.Combat);
					}
					break;

				case FlyingPhase.GrabWindup:
					if (!targetValid) { EnterFlyingPhase(FlyingPhase.GrabRecover); break; }
					HoverFlying(0.1f);
					TrackTarget(target);
					m_flyingPhaseTimer += dt;
					if (m_flyingPhaseTimer >= FlyingGrabWindupDuration) EnterFlyingPhase(FlyingPhase.GrabDash);
					break;

				case FlyingPhase.GrabDash:
					m_flyingPhaseTimer += dt;
					if (!targetValid) { EnterFlyingPhase(FlyingPhase.GrabRecover); break; }
					{
						Vector3 toTarget = target.ComponentBody.Position - m_componentBody.Position;
						if (toTarget.LengthSquared() > 0.001f)
						{
							toTarget = Vector3.Normalize(toTarget);
							if (m_componentLocomotion != null) m_componentLocomotion.FlyOrder = toTarget;
							m_componentBody.ApplyImpulse(toTarget * FlyingGrabDashForce * dt);
						}
					}
					if (TryFlyingGrab(target)) { EnterFlyingPhase(FlyingPhase.GrabCarry); break; }
					if (m_flyingPhaseTimer >= FlyingGrabDashDuration) EnterFlyingPhase(FlyingPhase.GrabRecover);
					break;

				case FlyingPhase.GrabCarry:
					m_flyingPhaseTimer += dt;
					if (m_flyingGrabVictim == null || m_flyingGrabVictimBody == null ||
						m_flyingGrabVictim.ComponentHealth == null || m_flyingGrabVictim.ComponentHealth.Health <= 0f)
					{ ReleaseFlyingGrab(false); EnterFlyingPhase(FlyingPhase.GrabRecover); break; }
					if (m_componentLocomotion != null) m_componentLocomotion.FlyOrder = new Vector3(0f, 1f, 0f);
					m_componentBody.ApplyImpulse(new Vector3(0f, 1f, 0f) * FlyingGrabLiftForce * dt);
					float gained = m_componentBody.Position.Y - m_flyingGrabStartHeight;
					if (gained >= FlyingGrabCarryHeight || m_flyingPhaseTimer >= FlyingGrabCarryDuration)
					{
						ReleaseFlyingGrab(true);
						EnterFlyingPhase(FlyingPhase.GrabRecover);
					}
					break;

				case FlyingPhase.GrabRecover:
					HoverFlying(0.2f);
					m_flyingPhaseTimer += dt;
					if (m_flyingPhaseTimer >= FlyingGrabRecoverDuration)
					{
						m_flyingGrabCooldown = FlyingGrabCooldown;
						EnterFlyingPhase(FlyingPhase.Combat);
					}
					break;

				case FlyingPhase.FeatherWindup:
					if (!targetValid) { EnterFlyingPhase(FlyingPhase.FeatherRecover); break; }
					HoverFlying(0.1f);
					TrackTarget(target);
					m_flyingPhaseTimer += dt;
					if (m_flyingPhaseTimer >= FlyingFeatherWindupDuration)
					{
						FireFlyingFeathers(target);
						EnterFlyingPhase(FlyingPhase.FeatherRelease);
					}
					break;

				case FlyingPhase.FeatherRelease:
					m_flyingPhaseTimer += dt;
					if (m_flyingPhaseTimer >= 0.2f) EnterFlyingPhase(FlyingPhase.FeatherRecover);
					break;

				case FlyingPhase.FeatherRecover:
					m_flyingPhaseTimer += dt;
					if (m_flyingPhaseTimer >= FlyingFeatherRecoverDuration) EnterFlyingPhase(FlyingPhase.Combat);
					break;

				case FlyingPhase.ScreechWindup:
					HoverFlying(0.1f);
					if (targetValid) TrackTarget(target);
					m_flyingPhaseTimer += dt;
					if (m_flyingPhaseTimer >= FlyingScreechWindupDuration)
					{
						DoFlyingScreech();
						EnterFlyingPhase(FlyingPhase.ScreechRelease);
					}
					break;

				case FlyingPhase.ScreechRelease:
					m_flyingPhaseTimer += dt;
					if (m_flyingPhaseTimer >= 0.25f) EnterFlyingPhase(FlyingPhase.ScreechRecover);
					break;

				case FlyingPhase.ScreechRecover:
					m_flyingPhaseTimer += dt;
					if (m_flyingPhaseTimer >= FlyingScreechRecoverDuration)
					{
						m_flyingScreechCooldown = FlyingScreechCooldown;
						EnterFlyingPhase(FlyingPhase.Combat);
					}
					break;
			}
		}

		private void EnterFlyingPhase(FlyingPhase phase)
		{
			m_flyingPhase = phase;
			m_flyingPhaseTimer = 0f;
			if (phase == FlyingPhase.Combat) m_flyingDecisionTimer = 0f;
			if (phase == FlyingPhase.DiveRecover || phase == FlyingPhase.GrabRecover ||
				phase == FlyingPhase.FeatherRecover || phase == FlyingPhase.ScreechRecover)
				StopFlyingDiveTrail();
		}

		private void ResetFlyingCombat()
		{
			m_flyingPhase = FlyingPhase.None;
			m_flyingPhaseTimer = 0f;
			m_flyingDecisionTimer = 0f;
			m_flyingDiveTarget = null;
			m_flyingFeathers.Clear();
			ReleaseFlyingGrab(false);
			StopFlyingDiveTrail();
			DisableFlyingFallShield();
		}

		private void HoverFlying(float lift)
		{
			if (m_componentLocomotion == null) return;
			m_componentLocomotion.WalkOrder = null;
			m_componentLocomotion.SwimOrder = null;
			m_componentLocomotion.FlyOrder = new Vector3(0f, lift, 0f);
		}

		private bool IsFlyingAlly(ComponentCreature other)
		{
			if (other == null || m_componentCreature == null) return false;
			return (Convert.ToInt32(other.Category) & Convert.ToInt32(m_componentCreature.Category)) != 0;
		}

		private bool ShouldFlyingScreech(ComponentCreature target)
		{
			if (m_flyingScreechCooldown > 0f) return false;
			return CountFlyingHostiles(FlyingScreechRadius * 0.95f) >= FlyingScreechMinTargets;
		}

		private bool ShouldFlyingGrab(ComponentCreature target, float dist)
		{
			if (m_flyingGrabCooldown > 0f) return false;
			if (target == null || target.ComponentBody == null) return false;
			if (dist < FlyingGrabMinRange || dist > FlyingGrabMaxRange) return false;
			float dy = m_componentBody.Position.Y - target.ComponentBody.Position.Y;
			if (dy < 1.5f || dy > 9f) return false;
			if (target.ComponentBody.Mass > FlyingGrabMaxVictimMass) return false;
			if (!HasLineOfSightToTarget(m_componentBody.BoundingBox.Center(), target.ComponentBody.BoundingBox.Center())) return false;
			return m_random.Float(0f, 1f) < 0.7f;
		}

		private bool ShouldFlyingDive(ComponentCreature target, float dist)
		{
			if (m_flyingDiveCooldown > 0f) return false;
			if (dist < FlyingDiveMinRange || dist > FlyingDiveMaxRange) return false;
			float dy = target.ComponentBody.Position.Y - m_componentBody.Position.Y;
			if (dy > 6f) return false;
			if (!HasLineOfSightToTarget(m_componentBody.BoundingBox.Center(), target.ComponentBody.BoundingBox.Center())) return false;
			return m_random.Float(0f, 1f) < 0.75f;
		}

		private bool ShouldFlyingFeather(ComponentCreature target, float dist)
		{
			if (m_flyingFeatherCooldown > 0f) return false;
			if (dist < FlyingFeatherMinRange || dist > FlyingFeatherMaxRange) return false;
			if (!HasLineOfSightToTarget(m_componentBody.BoundingBox.Center(), target.ComponentBody.BoundingBox.Center())) return false;
			return true;
		}

		private int CountFlyingHostiles(float radius)
		{
			int count = 0;
			if (m_subsystemBodies == null || m_componentBody == null) return 0;
			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == null || body == m_componentBody || body.Entity == null || body.Entity == base.Entity) continue;
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (creature != null && IsFlyingAlly(creature)) continue;
				ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
				if (health != null && health.Health <= 0f) continue;
				if (Vector3.Distance(m_componentBody.Position, body.Position) <= radius) count++;
			}
			return count;
		}

		private void FireFlyingFeathers(ComponentCreature target)
		{
			if (target == null || target.ComponentBody == null || m_componentBody == null) return;
			Vector3 from = m_componentBody.Position + new Vector3(0f, 0.3f, 0f);
			Vector3 aimPoint = target.ComponentBody.Position +
				new Vector3(0f, target.ComponentBody.StanceBoxSize.Y * 0.5f, 0f);
			Vector3 baseDir = aimPoint - from;
			if (baseDir.LengthSquared() < 0.001f) return;
			baseDir = Vector3.Normalize(baseDir);
			Vector3 right = Vector3.Cross(baseDir, Vector3.UnitY);
			if (right.LengthSquared() < 0.001f) right = Vector3.UnitX;
			right = Vector3.Normalize(right);
			int count = MathUtils.Max((int)FlyingFeatherCount, 1);
			for (int i = 0; i < count; i++)
			{
				float t = count == 1 ? 0f : (float)i / (count - 1) * 2f - 1f;
				Vector3 dir = Vector3.Normalize(baseDir + right * t * 0.22f + new Vector3(0f, 0.03f, 0f));
				m_flyingFeathers.Add(new FlyingFeather
				{
					Position = from,
					Velocity = dir * FlyingFeatherSpeed,
					Life = 0f,
					TrailTimer = 0f,
					Target = target
				});
			}
			m_flyingFeatherCooldown = m_random.Float(FlyingFeatherCooldownMin, FlyingFeatherCooldownMax);
			if (m_componentCreature != null) m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
		}

		private void UpdateFlyingFeathers(float dt)
		{
			for (int i = m_flyingFeathers.Count - 1; i >= 0; i--)
			{
				FlyingFeather feather = m_flyingFeathers[i];
				feather.Life += dt;
				if (feather.Life > FlyingFeatherMaxLife)
				{
					DoFlyingFeatherImpact(feather.Position);
					m_flyingFeathers.RemoveAt(i);
					continue;
				}
				feather.Velocity.Y -= FlyingFeatherGravity * dt;
				feather.Position += feather.Velocity * dt;
				feather.TrailTimer -= dt;
				if (feather.TrailTimer <= 0f)
				{
					feather.TrailTimer = 0.06f;
					SpawnFlyingFeatherBurst(feather.Position, -feather.Velocity, 1, 1f, 0.22f);
				}
				bool hit = false;
				if (feather.Target != null && feather.Target.ComponentBody != null &&
					feather.Target.ComponentHealth != null && feather.Target.ComponentHealth.Health > 0f)
				{
					Vector3 center = feather.Target.ComponentBody.Position +
						new Vector3(0f, feather.Target.ComponentBody.StanceBoxSize.Y * 0.5f, 0f);
					if (Vector3.Distance(feather.Position, center) < FlyingFeatherRadius) hit = true;
				}
				if (!hit && m_subsystemTerrain != null)
				{
					int x = Terrain.ToCell(feather.Position.X);
					int y = Terrain.ToCell(feather.Position.Y);
					int z = Terrain.ToCell(feather.Position.Z);
					int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
					int contents = Terrain.ExtractContents(cellValue);
					if (contents != 0 && BlocksManager.Blocks[contents].IsCollidable_(cellValue)) hit = true;
				}
				if (hit)
				{
					DoFlyingFeatherImpact(feather.Position);
					m_flyingFeathers.RemoveAt(i);
				}
			}
		}

		private void DoFlyingFeatherImpact(Vector3 position)
		{
			SpawnFlyingFeatherBurst(position, Vector3.UnitY, 10, 5f, 0.28f);
			// Estallido PROPIO del volador: sin presion, sin fuego
			// y sin cadena de explosiones del sistema original.
			DoFlyingFeatherBurst(position);
			if (m_subsystemBodies == null) return;
			// La salud llega un poco mas lejos que el corte de bloques:
			// las particulas del estallido salen mas alla de 1.45 y
			// estar cerca a ojo quedaba fuera del radio de daño.
			float radius = MathUtils.Max(FlyingFeatherRadius, MathUtils.Clamp(FlyingFeatherExplosionRadius, 0f, 4f)) + 1f;
			if (radius <= 0f) return;
			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == null || body == m_componentBody || body.Entity == null || body.Entity == base.Entity) continue;
				// La explosion no distingue aliados: afecta a quien este
				// cerca, sea o no el objetivo de la pluma. Solo se excluye
				// el propio volador, arriba.
				// Distancia al punto mas cercano del cuerpo, no a su centro:
				// si explota en el suelo junto a los pies, tambien afecta.
				BoundingBox box = body.BoundingBox;
				Vector3 closest = new Vector3(
					MathUtils.Clamp(position.X, box.Min.X, box.Max.X),
					MathUtils.Clamp(position.Y, box.Min.Y, box.Max.Y),
					MathUtils.Clamp(position.Z, box.Min.Z, box.Max.Z));
				float dist = Vector3.Distance(position, closest);
				if (dist > radius) continue;
				float falloff = 1f - (dist / radius);
				ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
				if (health != null && health.Health > 0f)
				{
					// Injury.Process resta el monto directo de Health (0..1),
					// sin dividir entre AttackResilience. El monto va en
					// fraccion de vida: 0.05 en el centro, 0.025 en el borde.
					float amount = FlyingFeatherDamage * (0.5f + 0.5f * falloff);
					health.Injure(amount, m_componentCreature, false,
						string.Format(LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 14), m_componentCreature?.DisplayName));
				}
				if (FlyingFeatherForce > 0f)
				{
					Vector3 dir = box.Center() - position;
					dir.Y += 0.2f;
					dir = (dir.LengthSquared() > 0.001f) ? Vector3.Normalize(dir) : Vector3.UnitY;
					body.ApplyImpulse(dir * FlyingFeatherForce * (0.4f + 0.6f * falloff));
				}
			}
		}

		// ---------- Estallido propio de la pluma ----------
		// Regla nuestra, no la del juego: esfera de corte dorada.
		// Sin propagacion de presion, sin prender fuego, sin explotar
		// bloques explosivos en cadena y sin escombros-proyectil.
		private void DoFlyingFeatherBurst(Vector3 position)
		{
			float radius = MathUtils.Clamp(FlyingFeatherExplosionRadius, 0f, 4f);
			if (radius <= 0f) return;
			SpawnFlyingFeatherExplosion(position, radius);
			if (m_subsystemAudio != null)
				m_subsystemAudio.PlaySound("Audio/Shapeshift", 1f, m_random.Float(-0.1f, 0.1f), position, 14f, true);
			if (m_subsystemNoise != null)
				m_subsystemNoise.MakeNoise(position, 0.55f, 16f);
			if (FlyingFeatherExplosionBreaksBlocks)
				BreakFlyingFeatherBlocks(position, radius);
		}

		private void BreakFlyingFeatherBlocks(Vector3 position, float radius)
		{
			if (m_subsystemTerrain == null || m_subsystemTerrain.Terrain == null) return;
			float cut = MathUtils.Max(FlyingFeatherExplosionCut, 0f);
			if (cut <= 0f) return;
			int cx = Terrain.ToCell(position.X);
			int cy = Terrain.ToCell(position.Y);
			int cz = Terrain.ToCell(position.Z);
			int r = (int)MathUtils.Ceiling(radius);
			for (int dx = -r; dx <= r; dx++)
			{
				for (int dy = -r; dy <= r; dy++)
				{
					for (int dz = -r; dz <= r; dz++)
					{
						int x = cx + dx;
						int y = cy + dy;
						int z = cz + dz;
						Vector3 cellCenter = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
						float dist = Vector3.Distance(position, cellCenter);
						if (dist > radius) continue;
						if (!m_subsystemTerrain.Terrain.IsCellValid(x, y, z)) continue;
						int value = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
						if (value == 0) continue;
						Block block = BlocksManager.Blocks[Terrain.ExtractContents(value)];
						// Solo solidos rompibles: no borra agua/lava ni indestructibles.
						if (!block.IsCollidable_(value)) continue;
						if (block.DigResilience < 0f) continue;
						float falloff = 1f - (dist / radius);
						float localCut = cut * (0.25f + 0.75f * falloff);
						if (block.DigResilience > localCut) continue;
						m_subsystemTerrain.DestroyCell(0, x, y, z, 0, false, false);
					}
				}
			}
		}

		private void DoFlyingScreech()
		{
			if (m_componentBody == null) return;
			Vector3 center = m_componentBody.Position;
			SpawnFlyingScreechRing(center, FlyingScreechRadius);
			if (m_subsystemAudio != null)
				m_subsystemAudio.PlaySound("Audio/Shapeshift", 1f, m_random.Float(-0.1f, 0.1f), center, 18f, true);
			if (m_subsystemNoise != null) m_subsystemNoise.MakeNoise(m_componentBody, 0.8f, 18f);
			if (m_componentCreature != null) m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			if (m_subsystemBodies == null) return;
			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == null || body == m_componentBody || body.Entity == null || body.Entity == base.Entity) continue;
				ComponentCreature victimCreature = body.Entity.FindComponent<ComponentCreature>();
				if (victimCreature != null && IsFlyingAlly(victimCreature)) continue;
				float dist = Vector3.Distance(center, body.Position);
				if (dist > FlyingScreechRadius || dist < 0.001f) continue;
				float falloff = 1f - (dist / FlyingScreechRadius);
				ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
				if (health != null && health.Health > 0f)
					health.Injure(FlyingScreechDamage * (0.5f + 0.5f * falloff), m_componentCreature, false,
						string.Format(LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 15), m_componentCreature?.DisplayName));
				Vector3 dir = (body.Position - center) / dist;
				dir.Y += 0.45f;
				if (dir.LengthSquared() > 0.001f) dir = Vector3.Normalize(dir);
				body.ApplyImpulse(dir * FlyingScreechForce * (0.4f + 0.6f * falloff));
				if (victimCreature != null && victimCreature.ComponentLocomotion != null)
					victimCreature.ComponentLocomotion.StunTime =
						MathUtils.Max(victimCreature.ComponentLocomotion.StunTime, FlyingScreechStunTime);
			}
		}

		private bool TryFlyingGrab(ComponentCreature target)
		{
			if (target == null || target.ComponentBody == null) return false;
			if (target.ComponentHealth == null || target.ComponentHealth.Health <= 0f) return false;
			if (Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) > 2.2f &&
				!IsTargetInAttackRange(target.ComponentBody)) return false;
			GrabFlyingVictim(target);
			return true;
		}

		private void GrabFlyingVictim(ComponentCreature victim)
		{
			m_flyingGrabVictim = victim;
			m_flyingGrabVictimBody = victim.ComponentBody;
			m_flyingGrabStartHeight = m_componentBody.Position.Y;
			StopVictimChaseBehaviors(victim);
			m_flyingGrabVictimBody.ParentBody = m_componentBody;
			m_flyingGrabVictimBody.ParentBodyPositionOffset = new Vector3(0f, -1.5f, 0f);
			if (victim.ComponentHealth != null && victim.ComponentHealth.Health > 0f)
				victim.ComponentHealth.Injure(FlyingGrabDamage, m_componentCreature, false,
					string.Format(LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 13), m_componentCreature?.DisplayName));
			if (m_componentCreature != null) m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
		}

		private void ReleaseFlyingGrab(bool drop)
		{
			if (m_flyingGrabVictimBody != null && m_flyingGrabVictimBody.ParentBody == m_componentBody)
				m_flyingGrabVictimBody.ParentBody = null;
			if (drop && m_flyingGrabVictimBody != null)
			{
				// Sin dano extra: la caida la cobra el ComponentHealth original.
				m_flyingGrabVictimBody.ApplyImpulse(new Vector3(0f, -2f, 0f));
				SpawnFlyingFeatherBurst(m_flyingGrabVictimBody.Position, Vector3.UnitY, 8, 4f, 0.3f);
			}
			m_flyingGrabVictim = null;
			m_flyingGrabVictimBody = null;
		}

		private void EnableFlyingFallShield()
		{
			if (m_componentHealth == null || m_flyingFallShield) return;
			m_flyingSavedFallFactor = m_componentHealth.FallResilienceFactor;
			m_componentHealth.FallResilienceFactor = MathUtils.Max(m_flyingSavedFallFactor, 50f);
			m_flyingFallShield = true;
		}

		private void DisableFlyingFallShield()
		{
			if (!m_flyingFallShield) return;
			if (m_componentHealth != null) m_componentHealth.FallResilienceFactor = m_flyingSavedFallFactor;
			m_flyingFallShield = false;
		}

		private void StartFlyingDiveTrail()
		{
			if (m_subsystemParticles == null || m_componentBody == null) return;
			if (m_flyingDiveSystem != null) return;
			m_flyingDiveSystem = new FlyingParticleSystem(FlyingParticleSystem.Effect.Dive);
			m_flyingDiveSystem.Direction = m_flyingDiveDirection;
			m_subsystemParticles.AddParticleSystem(m_flyingDiveSystem, false);
		}

		private void UpdateFlyingDiveTrail()
		{
			if (m_flyingDiveSystem == null || m_componentBody == null) return;
			Vector3 p = m_componentBody.Position;
			m_flyingDiveSystem.BoundingBox = new BoundingBox(p - new Vector3(0.4f), p + new Vector3(0.4f, 0.6f, 0.4f));
			m_flyingDiveSystem.Direction = m_flyingDiveDirection;
		}

		private void StopFlyingDiveTrail()
		{
			if (m_flyingDiveSystem != null) m_flyingDiveSystem.Stopped = true;
			m_flyingDiveSystem = null;
		}

		private void SpawnFlyingFeatherBurst(Vector3 position, Vector3 direction, int count, float speed, float size)
		{
			if (m_subsystemParticles == null) return;
			FlyingParticleSystem system = new FlyingParticleSystem(FlyingParticleSystem.Effect.Feather);
			system.EmitFeatherBurst(position, direction, count, speed, size);
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		private void SpawnFlyingFeatherExplosion(Vector3 position, float radius)
		{
			if (m_subsystemParticles == null) return;
			FlyingParticleSystem system = new FlyingParticleSystem(FlyingParticleSystem.Effect.FeatherExplosion);
			system.EmitExplosion(position, radius);
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		private void SpawnFlyingScreechRing(Vector3 center, float radius)
		{
			if (m_subsystemParticles == null) return;
			FlyingParticleSystem system = new FlyingParticleSystem(FlyingParticleSystem.Effect.Screech);
			system.EmitScreechRing(center, radius);
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		// ==================== Chameleon ====================
		private void UpdateChameleon(float dt)
		{
			if (m_componentBody == null) return;
			if (m_componentHealth != null && m_componentHealth.Health <= 0f)
			{
				ReleaseChameleonGrab();
				ResetChameleonCombat();
				return;
			}

			m_chameleonTongueCooldown -= dt;
			m_chameleonAmbushCooldown -= dt;

			ComponentCreature target = GetTarget();
			bool targetValid = (target != null && target.ComponentHealth != null && target.ComponentHealth.Health > 0f);

			// Recibir daño rompe el camuflaje y pierde el bonus.
			if (m_componentHealth != null)
			{
				if (m_chameleonLastHealth > 0f && m_componentHealth.Health < m_chameleonLastHealth - 0.001f && m_chameleonIsCamouflaged)
				{
					m_chameleonIsCamouflaged = false;
					m_chameleonCamoBonusPending = false;
					m_chameleonCamoTimer = 0f;
				}
				m_chameleonLastHealth = m_componentHealth.Health;
			}

			// Camuflaje: solo se carga quieto, sin objetivo, sin agarre, en None / Combat.
			// Si se mueve, aparece un objetivo o ataca, el timer se resetea, no se queda a 2.9 / 3.
			bool canChargeCamo = !targetValid && !m_chameleonHasGrab
				&& (m_chameleonPhase == ChameleonPhase.None || m_chameleonPhase == ChameleonPhase.Combat);
			if (!m_chameleonIsCamouflaged && canChargeCamo && IsChameleonStill())
			{
				m_chameleonCamoTimer += dt;
				if (m_chameleonCamoTimer >= ChameleonCamoTime)
				{
					m_chameleonIsCamouflaged = true;
					m_chameleonCamoBonusPending = true;
				}
			}
			else if (!m_chameleonIsCamouflaged)
			{
				m_chameleonCamoTimer = 0f;
			}

			switch (m_chameleonPhase)
			{
				case ChameleonPhase.None:
					if (targetValid)
						EnterChameleonPhase(ChameleonPhase.Combat);
					break;

				case ChameleonPhase.Combat:
					if (!targetValid)
					{
						EnterChameleonPhase(ChameleonPhase.None);
						break;
					}
					m_chameleonDecisionTimer += dt;
					if (m_chameleonDecisionTimer < 0.25f) break;
					m_chameleonDecisionTimer = 0f;

					float dist = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);
					if (ShouldChameleonAmbush(target, dist))
						StartChameleonAmbush(target);
					else if (ShouldChameleonTongue(target, dist))
						StartChameleonTongueWindup(target);
					break;

				case ChameleonPhase.TongueWindup:
					if (!targetValid)
					{
						ReleaseChameleonGrab();
						m_chameleonTongueCooldown = m_random.Float(ChameleonTongueCooldownMin, ChameleonTongueCooldownMax);
						EnterChameleonPhase(ChameleonPhase.TongueRecover);
						break;
					}
					SuppressMovementFrame();
					TrackTarget(target);
					m_chameleonPhaseTimer += dt;
					if (m_chameleonPhaseTimer >= ChameleonTongueWindupDuration)
					{
						BeginChameleonTongueExtend(target);
						EnterChameleonPhase(ChameleonPhase.TongueExtend);
					}
					break;

				case ChameleonPhase.TongueExtend:
					SuppressMovementFrame();
					if (targetValid) TrackTarget(target);
					m_chameleonPhaseTimer += dt;
					UpdateChameleonTongueExtend(dt);
					break;

				case ChameleonPhase.TongueRetract:
					SuppressMovementFrame();
					if (m_chameleonHasGrab && m_chameleonGrabbedCreature != null) TrackTarget(m_chameleonGrabbedCreature);
					m_chameleonPhaseTimer += dt;
					UpdateChameleonTongueRetract(dt);
					break;

				case ChameleonPhase.TongueRecover:
					SuppressMovementFrame();
					m_chameleonPhaseTimer += dt;
					if (m_chameleonPhaseTimer >= ChameleonTongueRecoverDuration)
						EnterChameleonPhase(ChameleonPhase.Combat);
					break;

				case ChameleonPhase.AmbushLeap:
					m_chameleonPhaseTimer += dt;
					if (targetValid) TrackTarget(target);
					if (targetValid && !m_chameleonAmbushHitApplied && IsTargetInAttackRange(target.ComponentBody))
					{
						DoChameleonAmbushHit(target);
						EnterChameleonPhase(ChameleonPhase.AmbushRecover);
						break;
					}
					bool landed = (m_componentBody.StandingOnValue != null || m_componentBody.StandingOnBody != null);
					if ((landed && m_chameleonPhaseTimer > 0.2f) || m_chameleonPhaseTimer >= 1.1f)
					{
						if (targetValid && !m_chameleonAmbushHitApplied && Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) <= 3.0f)
							DoChameleonAmbushHit(target);
						EnterChameleonPhase(ChameleonPhase.AmbushRecover);
					}
					break;

				case ChameleonPhase.AmbushRecover:
					SuppressMovementFrame();
					m_chameleonPhaseTimer += dt;
					if (m_chameleonPhaseTimer >= ChameleonAmbushRecoverDuration)
						EnterChameleonPhase(ChameleonPhase.Combat);
					break;
			}

			UpdateChameleonCamoVisual(dt, targetValid);
		}

		private bool IsChameleonStill()
		{
			if (m_componentBody == null) return false;
			if (m_componentBody.StandingOnValue == null && m_componentBody.StandingOnBody == null) return false;
			Vector3 v = m_componentBody.Velocity;
			float horizontalSpeed = new Vector3(v.X, 0f, v.Z).Length();
			return horizontalSpeed < 0.4f && MathF.Abs(v.Y) < 0.5f;
		}

		// Lo visual va por separado del bonus.
		// m_chameleonIsCamouflaged = bonus pendiente, sobrevive hasta el primer golpe.
		// m_chameleonCamoFade = lo que se ve, se apaga al moverse, ver objetivo, atacar o agarrar.
		// REGLA: solo tocamos ComponentNewZombieModel. Nunca HumanModel ni el RenderingMode base
		// de ComponentCreatureModel. Capturamos el RenderingMode original del zombie para poder
		// restaurarlo, y forzamos tanto Transparent como RenderingMode, porque Animate puede
		// reescribir Transparent a 1 antes de calcular Opacity y dejarnos con RenderingMode = Solid.
		private void UpdateChameleonCamoVisual(float dt, bool targetValid)
		{
			ComponentCreatureModel baseModel = (m_componentCreature != null) ? m_componentCreature.ComponentCreatureModel : null;
			if (baseModel == null) return;

			// Solo nuestro zombie personalizado participa del camuflaje.
			ComponentNewZombieModel zombieModel = baseModel as ComponentNewZombieModel;
			if (zombieModel == null) return;

			if (!m_chameleonBaseTransparentCaptured)
			{
				m_chameleonBaseTransparent = zombieModel.Transparent;
				// Si por algún motivo arranca a 0 (spawn), no lo usamos como base: forzamos 1.
				if (m_chameleonBaseTransparent < 0.99f) m_chameleonBaseTransparent = 1f;
				m_chameleonBaseTransparentCaptured = true;
			}
			if (!m_chameleonBaseRenderingModeCaptured)
			{
				m_chameleonBaseRenderingMode = zombieModel.RenderingMode;
				m_chameleonBaseRenderingModeCaptured = true;
			}

			bool wantCamo = m_chameleonIsCamouflaged && !targetValid && !m_chameleonHasGrab
				&& (m_chameleonPhase == ChameleonPhase.None || m_chameleonPhase == ChameleonPhase.Combat)
				&& IsChameleonStill();

			float step = dt / MathUtils.Max(ChameleonCamoFadeDuration, 0.05f);
			if (wantCamo)
				m_chameleonCamoFade = MathUtils.Min(1f, m_chameleonCamoFade + step);
			else
				m_chameleonCamoFade = MathUtils.Max(0f, m_chameleonCamoFade - step);

			float targetTransparent = m_chameleonBaseTransparent
				+ (m_chameleonBaseTransparent * ChameleonCamoOpacity - m_chameleonBaseTransparent) * m_chameleonCamoFade;

			// Forzamos AMBOS: Transparent alimenta Opacity, RenderingMode decide la pasada.
			zombieModel.Transparent = targetTransparent;
			zombieModel.RenderingMode = (targetTransparent < 0.99f)
				? ModelRenderingMode.TransparentAfterWater
				: m_chameleonBaseRenderingMode;
		}

		private void RestoreChameleonCamoVisual()
		{
			m_chameleonCamoFade = 0f;
			ComponentNewZombieModel zombieModel = (m_componentCreature != null)
				? (m_componentCreature.ComponentCreatureModel as ComponentNewZombieModel)
				: null;
			if (zombieModel == null) return;
			if (m_chameleonBaseTransparentCaptured)
				zombieModel.Transparent = m_chameleonBaseTransparent;
			if (m_chameleonBaseRenderingModeCaptured)
				zombieModel.RenderingMode = m_chameleonBaseRenderingMode;
		}

		private void EnterChameleonPhase(ChameleonPhase phase)
		{
			m_chameleonPhase = phase;
			m_chameleonPhaseTimer = 0f;
			if (phase == ChameleonPhase.Combat)
			{
				m_chameleonDecisionTimer = 0f;
				StopChameleonTongueParticles();
			}
		}

		private void ResetChameleonCombat()
		{
			m_chameleonPhase = ChameleonPhase.None;
			m_chameleonPhaseTimer = 0f;
			m_chameleonDecisionTimer = 0f;
			m_chameleonTongueTarget = null;
			m_chameleonTongueHitApplied = false;
			m_chameleonAmbushHitApplied = false;
			m_chameleonCamoTimer = 0f;
			m_chameleonIsCamouflaged = false;
			m_chameleonCamoBonusPending = false;
			if (m_componentHealth != null)
				m_chameleonLastHealth = m_componentHealth.Health;
			ReleaseChameleonGrab();
			RestoreChameleonCamoVisual();
			StopChameleonTongueParticles();
			if (m_componentCreature != null && m_componentCreature.ComponentCreatureModel != null)
				m_componentCreature.ComponentCreatureModel.LookAtOrder = null;
		}

		private bool ShouldChameleonTongue(ComponentCreature target, float dist)
		{
			if (m_chameleonTongueCooldown > 0f) return false;
			if (dist < ChameleonTongueMinRange || dist > ChameleonTongueMaxRange) return false;
			if (target == null || target.ComponentBody == null) return false;
			if (!HasLineOfSightToTarget(m_componentBody.BoundingBox.Center(), target.ComponentBody.BoundingBox.Center())) return false;
			return m_random.Float(0f, 1f) <= Probability * 0.75f;
		}

		private void StartChameleonTongueWindup(ComponentCreature target)
		{
			m_chameleonTongueTarget = target;
			m_chameleonTongueHitApplied = false;
			// Si venia de un agarre anterior sin liberar (no deberia pasar), liberarlo antes de empezar otro.
			ReleaseChameleonGrab();
			EnterChameleonPhase(ChameleonPhase.TongueWindup);
			if (m_componentCreature != null && m_componentCreature.ComponentCreatureModel != null)
				m_componentCreature.ComponentCreatureModel.AttackOrder = true;
			PlayChameleonSound("Audio/Shapeshift", 1.15f, 10f);
		}

		private Vector3 GetChameleonMouthPosition()
		{
			Vector3 eyePos = (m_componentCreature != null && m_componentCreature.ComponentCreatureModel != null)
				? m_componentCreature.ComponentCreatureModel.EyePosition
				: (m_componentBody.Position + new Vector3(0f, m_componentBody.StanceBoxSize.Y * 0.75f, 0f));
			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() < 0.001f) forward = Vector3.UnitZ;
			else forward = Vector3.Normalize(forward);
			return eyePos + forward * 0.35f;
		}

		private void BeginChameleonTongueExtend(ComponentCreature target)
		{
			Vector3 eyePos = (m_componentCreature != null && m_componentCreature.ComponentCreatureModel != null)
				? m_componentCreature.ComponentCreatureModel.EyePosition
				: (m_componentBody.Position + new Vector3(0f, m_componentBody.StanceBoxSize.Y * 0.75f, 0f));

			Vector3 forward = m_componentBody.Matrix.Forward;
			forward.Y = 0f;
			if (forward.LengthSquared() < 0.001f) forward = Vector3.UnitZ;
			else forward = Vector3.Normalize(forward);

			m_chameleonTongueStart = eyePos + forward * 0.35f;
			m_chameleonTongueCurrentTip = m_chameleonTongueStart;

			Vector3 aimPoint = m_chameleonTongueStart + forward * ChameleonTongueMaxRange;
			if (target != null && target.ComponentBody != null)
			{
				Vector3 targetCenter = target.ComponentBody.Position + new Vector3(0f, target.ComponentBody.StanceBoxSize.Y * 0.6f, 0f);
				float dist = Vector3.Distance(m_chameleonTongueStart, targetCenter);
				float flightTime = dist / MathUtils.Max(ChameleonTongueSpeed, 1f);
				Vector3 predicted = target.ComponentBody.Position + target.ComponentBody.Velocity * flightTime * 0.6f + new Vector3(0f, target.ComponentBody.StanceBoxSize.Y * 0.6f, 0f);
				aimPoint = predicted;
			}

			Vector3 delta = aimPoint - m_chameleonTongueStart;
			float desiredDist = MathUtils.Clamp(delta.Length(), 1f, ChameleonTongueMaxRange);
			m_chameleonTongueDirection = (delta.LengthSquared() > 0.001f) ? Vector3.Normalize(delta) : forward;
			m_chameleonTongueTargetPoint = m_chameleonTongueStart + m_chameleonTongueDirection * desiredDist;

			EnsureChameleonTongueParticles();
			m_chameleonTongueSystem?.SetTongueSpan(m_chameleonTongueStart, m_chameleonTongueCurrentTip, true);
			PlayChameleonSound("Audio/Splashes/Splash1", 1.35f, 12f);
		}

		private void UpdateChameleonTongueExtend(float dt)
		{
			// CORREGIDO: la base de la lengua sigue a la boca, no queda congelada en el punto del disparo.
			m_chameleonTongueStart = GetChameleonMouthPosition();

			float step = ChameleonTongueSpeed * dt;
			Vector3 toGoal = m_chameleonTongueTargetPoint - m_chameleonTongueCurrentTip;
			float distToGoal = toGoal.Length();

			if (distToGoal <= step)
			{
				m_chameleonTongueCurrentTip = m_chameleonTongueTargetPoint;
			}
			else
			{
				m_chameleonTongueCurrentTip += m_chameleonTongueDirection * step;
			}

			// Colision con terreno
			if (IsPointBlockedByTerrain(m_chameleonTongueCurrentTip))
			{
				m_chameleonTongueSystem?.SetTongueSpan(m_chameleonTongueStart, m_chameleonTongueCurrentTip, true);
				m_chameleonTongueCooldown = m_random.Float(ChameleonTongueCooldownMin, ChameleonTongueCooldownMax) * 0.7f;
				EnterChameleonPhase(ChameleonPhase.TongueRetract);
				return;
			}

			// CORREGIDO: colision por SEGMENTO completo (boca -> punta), no solo por la punta.
			// Antes, si la lengua pasaba entre frames por al lado del cuerpo, no pegaba nunca.
			if (!m_chameleonTongueHitApplied && TrySnareCreatureAlongTongue(m_chameleonTongueStart, m_chameleonTongueCurrentTip, out ComponentCreature hitCreature))
			{
				m_chameleonTongueHitApplied = true;
				ApplyChameleonTongueSnare(hitCreature);
				// La punta se queda pegada a la presa, no sigue hasta el punto de mira.
				if (hitCreature != null && hitCreature.ComponentBody != null)
					m_chameleonTongueCurrentTip = hitCreature.ComponentBody.BoundingBox.Center();
				m_chameleonTongueSystem?.SetTongueSpan(m_chameleonTongueStart, m_chameleonTongueCurrentTip, true);
				m_chameleonTongueCooldown = m_random.Float(ChameleonTongueCooldownMin, ChameleonTongueCooldownMax);
				EnterChameleonPhase(ChameleonPhase.TongueRetract);
				return;
			}

			m_chameleonTongueSystem?.SetTongueSpan(m_chameleonTongueStart, m_chameleonTongueCurrentTip, true);

			if (distToGoal <= step || Vector3.Distance(m_chameleonTongueStart, m_chameleonTongueCurrentTip) >= ChameleonTongueMaxRange)
			{
				m_chameleonTongueCooldown = m_random.Float(ChameleonTongueCooldownMin, ChameleonTongueCooldownMax);
				EnterChameleonPhase(ChameleonPhase.TongueRetract);
			}
		}

		private void UpdateChameleonTongueRetract(float dt)
		{
			m_chameleonTongueStart = GetChameleonMouthPosition();

			// La presa despawneo en mitad del agarre: no dejar HasGrab en true para siempre.
			if (m_chameleonHasGrab && (m_chameleonGrabbedCreature == null || m_chameleonGrabbedBody == null))
			{
				ReleaseChameleonGrab();
				StopChameleonTongueParticles();
				EnterChameleonPhase(ChameleonPhase.TongueRecover);
				return;
			}

			if (m_chameleonHasGrab && m_chameleonGrabbedCreature != null && m_chameleonGrabbedBody != null)
			{
				ComponentHealth grabbedHealth = m_chameleonGrabbedCreature.ComponentHealth;
				Vector3 mouth = m_chameleonTongueStart;
				Vector3 victimCenter = m_chameleonGrabbedBody.BoundingBox.Center();
				float distToMouth = Vector3.Distance(victimCenter, mouth);

				m_chameleonGrabTimer += dt;

				bool grabBroken = (grabbedHealth != null && grabbedHealth.Health <= 0f)
					|| distToMouth > ChameleonTongueBreakDistance
					|| m_chameleonGrabTimer >= ChameleonTongueGrabMaxTime;
				if (m_componentHealth != null && m_componentHealth.Health < m_chameleonGrabStartHealth - ChameleonTongueBreakDamage)
					grabBroken = true;

				if (grabBroken)
				{
					ReleaseChameleonGrab();
					StopChameleonTongueParticles();
					EnterChameleonPhase(ChameleonPhase.TongueRecover);
					return;
				}

				if (distToMouth <= ChameleonTongueArriveDistance)
				{
					DoChameleonDevourBite(m_chameleonGrabbedCreature);
					ReleaseChameleonGrab();
					StopChameleonTongueParticles();
					EnterChameleonPhase(ChameleonPhase.TongueRecover);
					return;
				}

				Vector3 pullDir = mouth - victimCenter;
				if (pullDir.LengthSquared() > 0.001f)
					pullDir = Vector3.Normalize(pullDir);
				else
					pullDir = Vector3.UnitX;

				if (m_chameleonGrabbedIsHeavy)
				{
					// Presa pesada: la lengua arrastra al camaleon hacia la presa.
					// Aturdir SU propia locomocion, si no su chase pelea contra el tiron.
					if (m_componentLocomotion != null)
					{
						m_componentLocomotion.StunTime = 0.15f;
						m_componentLocomotion.WalkOrder = null;
						m_componentLocomotion.FlyOrder = null;
						m_componentLocomotion.SwimOrder = null;
					}
					Vector3 toVictim = victimCenter - m_componentBody.Position;
					toVictim.Y = 0f;
					if (toVictim.LengthSquared() > 0.001f)
					{
						toVictim = Vector3.Normalize(toVictim);
						Vector3 myVel = m_componentBody.Velocity;
						m_componentBody.Velocity = new Vector3(toVictim.X * ChameleonTonguePullSpeed, myVel.Y, toVictim.Z * ChameleonTonguePullSpeed);
					}
					m_chameleonTongueCurrentTip = victimCenter;
				}
				else
				{
					if (m_chameleonGrabbedCreature.ComponentLocomotion != null)
					{
						m_chameleonGrabbedCreature.ComponentLocomotion.StunTime = 0.15f;
						m_chameleonGrabbedCreature.ComponentLocomotion.WalkOrder = null;
						m_chameleonGrabbedCreature.ComponentLocomotion.FlyOrder = null;
						m_chameleonGrabbedCreature.ComponentLocomotion.SwimOrder = null;
					}
					Vector3 desired = pullDir * ChameleonTonguePullSpeed;
					// Levantar solo si la presa esta POR DEBAJO de la boca y en suelo.
					// Antes la empujaba hacia arriba incluso si ya estaba por encima.
					bool victimBelowMouth = victimCenter.Y < mouth.Y;
					bool victimGrounded = m_chameleonGrabbedBody.StandingOnValue != null || m_chameleonGrabbedBody.StandingOnBody != null;
					if (victimBelowMouth && victimGrounded)
						desired.Y = MathUtils.Max(desired.Y, 2.5f);
					m_chameleonGrabbedBody.Velocity = desired;
					m_chameleonGrabbedBody.ApplyImpulse(pullDir * ChameleonTonguePullForce * dt * 2f);

					m_chameleonTongueCurrentTip = victimCenter;
				}

				m_chameleonTongueSystem?.SetTongueSpan(m_chameleonTongueStart, m_chameleonTongueCurrentTip, true);
				return;
			}

			// SIN PRESA: retraccion visual normal (fallo)
			float retractSpeed = ChameleonTongueSpeed * 1.25f;
			Vector3 toStart = m_chameleonTongueStart - m_chameleonTongueCurrentTip;
			float dist = toStart.Length();
			if (dist <= retractSpeed * dt || dist < 0.1f)
			{
				m_chameleonTongueCurrentTip = m_chameleonTongueStart;
				StopChameleonTongueParticles();
				EnterChameleonPhase(ChameleonPhase.TongueRecover);
				return;
			}

			m_chameleonTongueCurrentTip += Vector3.Normalize(toStart) * (retractSpeed * dt);
			m_chameleonTongueSystem?.SetTongueSpan(m_chameleonTongueStart, m_chameleonTongueCurrentTip, true);
		}

		private bool TrySnareCreatureAlongTongue(Vector3 start, Vector3 tip, out ComponentCreature hitCreature)
		{
			hitCreature = null;
			if (m_subsystemBodies == null) return false;

			Vector3 segment = tip - start;
			float segmentLength = segment.Length();
			// La lengua aun no salio de la boca: no puede haber pegado a nadie a 1 m.
			if (segmentLength < 1.2f) return false;
			float segmentLenSq = segmentLength * segmentLength;
			float hitRadius = 1.15f;

			ComponentCreature best = null;
			float bestT = float.MaxValue;

			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == null || body == m_componentBody || body.Entity == null || body.Entity == base.Entity) continue;
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (creature == null) continue;
				if ((Convert.ToInt32(creature.Category) & Convert.ToInt32(m_componentCreature.Category)) != 0) continue;
				ComponentHealth health = creature.ComponentHealth;
				if (health == null || health.Health <= 0f) continue;

				Vector3 center = body.BoundingBox.Center();
				float t = Vector3.Dot(center - start, segment) / segmentLenSq;
				t = MathUtils.Clamp(t, 0f, 1f);
				Vector3 closest = start + segment * t;
				float distSq = Vector3.DistanceSquared(closest, center);
				float radius = hitRadius + body.BoxSize.X * 0.35f;
				// Menor t = primera criatura que la lengua toca en su camino.
				if (distSq <= radius * radius && t < bestT)
				{
					bestT = t;
					best = creature;
				}
			}

			if (best != null)
			{
				hitCreature = best;
				return true;
			}
			return false;
		}

		private void ApplyChameleonTongueSnare(ComponentCreature victim)
		{
			if (victim == null || victim.ComponentBody == null) return;
			ComponentHealth health = victim.ComponentHealth;
			float bonus = ConsumeChameleonCamoBonus();
			if (health != null && health.Health > 0f)
			{
				health.Injure(
					ChameleonTongueDamage + bonus,
					m_componentCreature,
					false,
					string.Format(LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 9), m_componentCreature?.DisplayName)
				);
			}

			// ===== GUARDAR EL AGARRE (antes se perdia aqui) =====
			ReleaseChameleonGrab();
			m_chameleonGrabbedCreature = victim;
			m_chameleonGrabbedBody = victim.ComponentBody;
			m_chameleonHasGrab = true;
			m_chameleonGrabTimer = 0f;
			m_chameleonGrabStartHealth = (m_componentHealth != null) ? m_componentHealth.Health : 1f;

			// Presa pesada? Si su masa supera al camaleon * ratio, el camaleon va hacia ella.
			float myMass = (m_componentBody != null) ? MathUtils.Max(m_componentBody.Mass, 0.01f) : 1f;
			m_chameleonGrabbedIsHeavy = m_chameleonGrabbedBody.Mass > myMass * ChameleonTongueHeavyMassRatio;

			// Subir MaxSpeed temporalmente: Velocity en ComponentBody se recorta por MaxSpeed.
			// Sin esto, el arrastre se recortaba a la velocidad normal de caminar de la victima.
			m_chameleonGrabbedOriginalMaxSpeed = m_chameleonGrabbedBody.MaxSpeed;
			m_chameleonGrabbedBody.MaxSpeed = MathUtils.Max(m_chameleonGrabbedOriginalMaxSpeed, ChameleonTonguePullSpeed + 2f);
			if (m_chameleonGrabbedIsHeavy && m_componentBody != null)
			{
				m_chameleonOwnOriginalMaxSpeed = m_componentBody.MaxSpeed;
				m_componentBody.MaxSpeed = MathUtils.Max(m_chameleonOwnOriginalMaxSpeed, ChameleonTonguePullSpeed + 2f);
			}

			// Congelar a la victima en el instante del enganche.
			if (victim.ComponentLocomotion != null)
				victim.ComponentLocomotion.StunTime = 0.5f;

			// Tiron inicial (se mantiene el impulso original como "latigazo").
			Vector3 pullDir = m_componentBody.Position - victim.ComponentBody.Position;
			pullDir.Y = 0.25f;
			if (pullDir.LengthSquared() > 0.001f)
			{
				pullDir = Vector3.Normalize(pullDir);
				victim.ComponentBody.ApplyImpulse(pullDir * ChameleonTonguePullForce);
			}

			victim.ComponentBody.ApplyShaking(0.6f);
			if (m_componentCreature != null)
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			PlayChameleonSound("Audio/Splashes/Splash2", 1.1f, 12f);
		}

		private void ReleaseChameleonGrab()
		{
			if (m_chameleonHasGrab && m_chameleonGrabbedBody != null)
			{
				// Restaurar velocidad de la presa.
				m_chameleonGrabbedBody.MaxSpeed = m_chameleonGrabbedOriginalMaxSpeed;
			}
			if (m_chameleonGrabbedIsHeavy && m_componentBody != null)
			{
				m_componentBody.MaxSpeed = m_chameleonOwnOriginalMaxSpeed;
			}
			m_chameleonGrabbedCreature = null;
			m_chameleonGrabbedBody = null;
			m_chameleonHasGrab = false;
			m_chameleonGrabbedIsHeavy = false;
			m_chameleonGrabTimer = 0f;
		}

		private void DoChameleonDevourBite(ComponentCreature victim)
		{
			if (victim == null || victim.ComponentBody == null) return;
			float bonus = ConsumeChameleonCamoBonus();
			ComponentHealth health = victim.ComponentHealth;
			if (health != null && health.Health > 0f)
			{
				health.Injure(
					ChameleonTongueDevourDamage + bonus,
					m_componentCreature,
					false,
					string.Format(LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 9), m_componentCreature?.DisplayName)
				);
			}
			// La presa queda aturdida un momento tras la mordida, no huye al instante.
			if (victim.ComponentLocomotion != null)
				victim.ComponentLocomotion.StunTime = 0.6f;
			victim.ComponentBody.ApplyShaking(1f);

			// El camaleon se cura un poco al devorar.
			if (m_componentHealth != null && ChameleonTongueHealOnDevour > 0f)
				m_componentHealth.Heal(ChameleonTongueHealOnDevour);

			if (m_componentCreature != null)
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			PlayChameleonSound("Audio/Splashes/Splash2", 1.1f, 12f);
		}

		private float ConsumeChameleonCamoBonus()
		{
			if (!m_chameleonCamoBonusPending) return 0f;
			m_chameleonCamoBonusPending = false;
			m_chameleonIsCamouflaged = false;
			m_chameleonCamoTimer = 0f;
			return ChameleonCamoBonusDamage;
		}

		private bool ShouldChameleonAmbush(ComponentCreature target, float dist)
		{
			if (m_chameleonAmbushCooldown > 0f) return false;
			if (dist < ChameleonAmbushMinRange || dist > ChameleonAmbushMaxRange) return false;
			if (target == null || target.ComponentBody == null) return false;
			bool grounded = (m_componentBody.StandingOnValue != null || m_componentBody.StandingOnBody != null);
			if (!grounded) return false;
			float dy = MathF.Abs(target.ComponentBody.Position.Y - m_componentBody.Position.Y);
			if (dy > 3f) return false;
			if (!HasLineOfSightToTarget(m_componentBody.BoundingBox.Center(), target.ComponentBody.BoundingBox.Center())) return false;
			return m_random.Float(0f, 1f) <= Probability * 0.45f;
		}

		private void StartChameleonAmbush(ComponentCreature target)
		{
			m_chameleonAmbushHitApplied = false;
			// Cooldown desde el salto, no solo al golpear: si falla, no spamea saltos.
			m_chameleonAmbushCooldown = ChameleonAmbushCooldown;
			EnterChameleonPhase(ChameleonPhase.AmbushLeap);
			TrackTarget(target);

			Vector3 dir = target.ComponentBody.Position - m_componentBody.Position;
			dir.Y = 0f;
			if (dir.LengthSquared() > 0.001f)
			{
				dir = Vector3.Normalize(dir);
				Vector3 leapImpulse = dir * ChameleonAmbushLeapForce + new Vector3(0f, 6.2f, 0f);
				m_componentBody.ApplyImpulse(leapImpulse);
			}

			if (m_componentCreature != null && m_componentCreature.ComponentCreatureModel != null)
				m_componentCreature.ComponentCreatureModel.AttackOrder = true;
			PlayChameleonSound("Audio/Shapeshift", 1.25f, 10f);
		}

		private void DoChameleonAmbushHit(ComponentCreature target)
		{
			if (target == null || target.ComponentBody == null) return;
			m_chameleonAmbushHitApplied = true;
			m_chameleonAmbushCooldown = ChameleonAmbushCooldown;
			float bonus = ConsumeChameleonCamoBonus();

			ComponentHealth health = target.ComponentHealth;
			if (health != null && health.Health > 0f)
			{
				health.Injure(
					ChameleonAmbushDamage + bonus,
					m_componentCreature,
					false,
					string.Format(LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 10), m_componentCreature?.DisplayName)
				);
			}

			Vector3 push = target.ComponentBody.Position - m_componentBody.Position;
			push.Y = 0.35f;
			if (push.LengthSquared() > 0.001f)
				target.ComponentBody.ApplyImpulse(Vector3.Normalize(push) * 8f);

			if (m_componentCreature != null)
				m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			if (m_subsystemNoise != null)
				m_subsystemNoise.MakeNoise(m_componentBody, 0.45f, 12f);
		}

		private bool IsPointBlockedByTerrain(Vector3 point)
		{
			if (m_subsystemTerrain == null || m_subsystemTerrain.Terrain == null) return false;
			int x = Terrain.ToCell(point.X);
			int y = Terrain.ToCell(point.Y);
			int z = Terrain.ToCell(point.Z);
			if (!m_subsystemTerrain.Terrain.IsCellValid(x, y, z)) return false;
			int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
			int contents = Terrain.ExtractContents(cellValue);
			if (contents == 0) return false;
			return BlocksManager.Blocks[contents].IsCollidable_(cellValue);
		}

		private void EnsureChameleonTongueParticles()
		{
			if (m_subsystemParticles == null) return;
			if (m_chameleonTongueSystem == null)
			{
				m_chameleonTongueSystem = new ChameleonTongueParticleSystem();
				m_subsystemParticles.AddParticleSystem(m_chameleonTongueSystem, false);
			}
			m_chameleonTongueSystem.Stopped = false;
		}

		private void StopChameleonTongueParticles()
		{
			if (m_chameleonTongueSystem != null)
			{
				m_chameleonTongueSystem.IsActiveBeam = false;
				m_chameleonTongueSystem.Stopped = true;
				m_chameleonTongueSystem = null;
			}
		}

		private void PlayChameleonSound(string sound, float pitch, float range)
		{
			if (m_subsystemAudio == null || string.IsNullOrEmpty(sound) || m_componentBody == null) return;
			m_subsystemAudio.PlaySound(sound, pitch, m_random.Float(-0.12f, 0.12f), m_componentBody.Position, range, true);
		}

		// ==================== Aquatic ====================
		private void UpdateAquatic(float dt)
		{
			if (m_componentBody == null) return;
			if (m_componentHealth != null && m_componentHealth.Health <= 0f)
			{
				ResetAquaticCombat();
				RestoreAquaticSlow();
				return;
			}
			m_aquaticSpitCooldown -= dt;
			m_aquaticTorpedoCooldown -= dt;
			m_aquaticBreachCooldown -= dt;
			m_aquaticWhirlpoolCooldown -= dt;
			UpdateAquaticSlowTimer();
			UpdateAquaticSpit(dt);

			// Ahogo siempre activo mientras exista un objetivo válido.
			ComponentCreature targetEarly = GetTarget();
			bool targetEarlyValid = targetEarly != null &&
				targetEarly.ComponentHealth != null &&
				targetEarly.ComponentHealth.Health > 0f;

			if (targetEarlyValid)
			{
				UpdateAquaticDrown(targetEarly, dt);
			}

			// Regeneración pasiva mientras está dentro del agua.
			if (IsAquaticInWater() &&
				m_componentHealth != null &&
				m_componentHealth.Health > 0f &&
				m_componentHealth.Health < 1f)
			{
				m_componentHealth.Health = MathUtils.Min(
					1f,
					m_componentHealth.Health + AquaticRegenInWater * dt
				);
			}

			ComponentCreature target = GetTarget();
			bool targetValid = (target != null &&
				target.ComponentHealth != null &&
				target.ComponentHealth.Health > 0f);
			switch (m_aquaticPhase)
			{
				case AquaticPhase.None:
					if (targetValid) EnterAquaticPhase(AquaticPhase.Combat);
					break;
				case AquaticPhase.Combat:
					if (!targetValid) { EnterAquaticPhase(AquaticPhase.None); break; }
					m_aquaticDecisionTimer += dt;
					if (m_aquaticDecisionTimer < 0.25f) break;
					m_aquaticDecisionTimer = 0f;
					float dist = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);

					if (ShouldAquaticWhirlpool(target))
						EnterAquaticPhase(AquaticPhase.WhirlpoolWindup);
					else if (ShouldAquaticBreach(target, dist))
						EnterAquaticPhase(AquaticPhase.BreachWindup);
					else if (ShouldAquaticTorpedo(target, dist))
						EnterAquaticPhase(AquaticPhase.TorpedoWindup);
					else if (ShouldAquaticSpit(target, dist))
						EnterAquaticPhase(AquaticPhase.SpitWindup);
					break;
				case AquaticPhase.SpitWindup:
					if (!targetValid) { EnterAquaticPhase(AquaticPhase.SpitRecover); break; }
					SuppressMovementFrame();
					TrackTarget(target);
					m_aquaticPhaseTimer += dt;
					if (m_aquaticPhaseTimer >= AquaticSpitWindupDuration)
					{
						if (FireAquaticSpitAt(target)) m_aquaticSpitCooldown = m_random.Float(AquaticSpitCooldownMin, AquaticSpitCooldownMax);
						else m_aquaticSpitCooldown = 1.5f;
						EnterAquaticPhase(AquaticPhase.SpitRelease);
					}
					break;
				case AquaticPhase.SpitRelease:
					SuppressMovementFrame();
					if (targetValid) TrackTarget(target);
					m_aquaticPhaseTimer += dt;
					if (m_aquaticPhaseTimer >= 0.25f) EnterAquaticPhase(AquaticPhase.SpitRecover);
					break;
				case AquaticPhase.SpitRecover:
					m_aquaticPhaseTimer += dt;
					if (m_aquaticPhaseTimer >= AquaticSpitRecoverDuration) EnterAquaticPhase(AquaticPhase.Combat);
					break;
				case AquaticPhase.TorpedoWindup:
					if (!targetValid) { EnterAquaticPhase(AquaticPhase.TorpedoRecover); break; }
					SuppressMovementFrame();
					TrackTarget(target);
					m_aquaticPhaseTimer += dt;
					if (m_aquaticPhaseTimer >= AquaticTorpedoWindupDuration)
					{
						Vector3 toTarget = target.ComponentBody.Position - m_componentBody.Position;
						if (toTarget.LengthSquared() < 0.001f) { EnterAquaticPhase(AquaticPhase.TorpedoRecover); break; }
						m_aquaticTorpedoDirection = Vector3.Normalize(toTarget);
						m_aquaticTorpedoTarget = target;
						m_aquaticTorpedoOutOfWaterTime = 0f;

						SpawnAquaticSplash(
							m_componentBody.Position,
							false,
							AquaticWaterParticleSystem.AquaticAbilityEffectType.Torpedo,
							m_aquaticTorpedoDirection
						);
						PlayAquaticWaterSound("Audio/Splashes/Splash1", m_componentBody.Position, 14f, 1f);
						EnterAquaticPhase(AquaticPhase.TorpedoDash);
					}
					break;
				case AquaticPhase.TorpedoDash:
					{
						m_aquaticPhaseTimer += dt;
						if (m_aquaticTorpedoTarget == null || m_aquaticTorpedoTarget.ComponentHealth == null || m_aquaticTorpedoTarget.ComponentHealth.Health <= 0f)
						{ EnterAquaticPhase(AquaticPhase.TorpedoRecover); break; }
						if (!IsAquaticInWater())
						{
							m_aquaticTorpedoOutOfWaterTime += dt;
							if (m_aquaticTorpedoOutOfWaterTime > 0.35f) { EnterAquaticPhase(AquaticPhase.TorpedoRecover); break; }
						}
						else m_aquaticTorpedoOutOfWaterTime = 0f;
						if (m_aquaticTorpedoTarget.ComponentBody != null)
						{
							Vector3 desired = m_aquaticTorpedoTarget.ComponentBody.Position - m_componentBody.Position;
							if (desired.LengthSquared() > 0.001f)
							{
								desired = Vector3.Normalize(desired);
								float turn = MathUtils.Clamp(AquaticTorpedoTurnSpeed * dt, 0f, 1f);
								m_aquaticTorpedoDirection = Vector3.Normalize(m_aquaticTorpedoDirection * (1f - turn) + desired * turn);
							}
						}
						Vector3 vel = m_componentBody.Velocity;
						float forwardSpeed = vel.X * m_aquaticTorpedoDirection.X + vel.Y * m_aquaticTorpedoDirection.Y + vel.Z * m_aquaticTorpedoDirection.Z;
						if (m_aquaticPhaseTimer > 0.12f && forwardSpeed < AquaticTorpedoDashForce * 0.02f)
						{ EnterAquaticPhase(AquaticPhase.TorpedoRecover); break; }
						m_componentBody.ApplyImpulse(m_aquaticTorpedoDirection * AquaticTorpedoDashForce * dt);
						if (m_aquaticPhaseTimer % 0.12f < dt) SpawnAquaticSplash(m_componentBody.Position, false, AquaticWaterParticleSystem.AquaticAbilityEffectType.Torpedo, m_aquaticTorpedoDirection);
						if (IsTargetInAttackRange(m_aquaticTorpedoTarget.ComponentBody))
						{
							ComponentHealth victimHealth = m_aquaticTorpedoTarget.ComponentHealth;
							if (victimHealth != null && victimHealth.Health > 0f)
								victimHealth.Injure(AquaticTorpedoDamage, m_componentCreature, false, LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 6));
							Vector3 push = m_aquaticTorpedoDirection;
							push.Y += 0.25f;
							if (push.LengthSquared() > 0.001f) push = Vector3.Normalize(push);
							m_aquaticTorpedoTarget.ComponentBody.ApplyImpulse(push * AquaticTorpedoForce);
							EnterAquaticPhase(AquaticPhase.TorpedoRecover);
							break;
						}
						if (m_aquaticPhaseTimer >= AquaticTorpedoDashDuration) EnterAquaticPhase(AquaticPhase.TorpedoRecover);
						break;
					}
				case AquaticPhase.TorpedoRecover:
					SuppressMovementFrame();
					m_aquaticPhaseTimer += dt;
					if (m_aquaticPhaseTimer >= AquaticTorpedoRecoverDuration)
					{
						m_aquaticTorpedoCooldown = AquaticTorpedoCooldown;
						m_aquaticTorpedoTarget = null;
						EnterAquaticPhase(AquaticPhase.Combat);
					}
					break;
				case AquaticPhase.WhirlpoolWindup:
					SuppressMovementFrame();

					if (targetValid)
						TrackTarget(target);

					m_aquaticPhaseTimer += dt;

					if (m_aquaticPhaseTimer >= AquaticWhirlpoolWindupDuration)
					{
						m_aquaticWhirlpoolElapsed = 0f;
						m_aquaticWhirlpoolFxTimer = 0f;

						m_aquaticWhirlpoolCooldown = AquaticWhirlpoolCooldown;

						EnterAquaticPhase(AquaticPhase.WhirlpoolImpact);
					}
					break;

				case AquaticPhase.WhirlpoolImpact:
					SuppressMovementFrame();

					m_aquaticPhaseTimer += dt;
					m_aquaticWhirlpoolElapsed += dt;

					DoAquaticWhirlpoolTick(dt);

					m_aquaticWhirlpoolFxTimer -= dt;

					if (m_aquaticWhirlpoolFxTimer <= 0f)
					{
						m_aquaticWhirlpoolFxTimer = 0.3f;

						SpawnAquaticSplash(
							m_componentBody.Position,
							true,
							AquaticWaterParticleSystem.AquaticAbilityEffectType.Whirlpool
						);
					}

					if (m_aquaticWhirlpoolElapsed >= AquaticWhirlpoolDuration)
						EnterAquaticPhase(AquaticPhase.WhirlpoolRecover);

					break;

				case AquaticPhase.WhirlpoolRecover:
					m_aquaticPhaseTimer += dt;

					if (m_aquaticPhaseTimer >= AquaticWhirlpoolRecoverDuration)
						EnterAquaticPhase(AquaticPhase.Combat);

					break;

				case AquaticPhase.BreachWindup:
					if (!targetValid) { EnterAquaticPhase(AquaticPhase.BreachRecover); break; }
					SuppressMovementFrame();
					TrackTarget(target);
					m_aquaticPhaseTimer += dt;
					if (m_aquaticPhaseTimer >= AquaticBreachWindupDuration)
					{
						m_aquaticBreachWaterPosition = m_componentBody.Position;
						m_aquaticBreachTarget = target;
						Vector3 toTarget = target.ComponentBody.Position - m_componentBody.Position;
						toTarget.Y = 0f;
						if (toTarget.LengthSquared() < 0.001f) { EnterAquaticPhase(AquaticPhase.BreachRecover); break; }
						toTarget = Vector3.Normalize(toTarget);
						m_aquaticBreachDirection = Vector3.Normalize(toTarget + new Vector3(0f, 0.55f, 0f));
						m_aquaticBreachFxTimer = 0f;
						EnableAquaticBreachFallShield();
						Vector3 v = m_componentBody.Velocity;
						m_componentBody.Velocity = new Vector3(v.X * 0.2f, 0f, v.Z * 0.2f);
						m_componentBody.ApplyImpulse(m_aquaticBreachDirection * AquaticBreachLeapForce);
						SpawnAquaticSplash(m_componentBody.Position, false, AquaticWaterParticleSystem.AquaticAbilityEffectType.Torpedo, m_aquaticBreachDirection);
						PlayAquaticWaterSound("Audio/Splashes/Splash1", m_componentBody.Position, 14f, 1f);
						EnterAquaticPhase(AquaticPhase.BreachLeap);
					}
					break;
				case AquaticPhase.BreachLeap:
					{
						m_aquaticPhaseTimer += dt;
						if (m_aquaticBreachTarget == null || m_aquaticBreachTarget.ComponentHealth == null || m_aquaticBreachTarget.ComponentHealth.Health <= 0f)
						{ EnterAquaticPhase(AquaticPhase.BreachRecover); break; }
						SuppressMovementFrame();
						ClampAquaticBreachFall();
						m_aquaticBreachFxTimer -= dt;
						if (m_aquaticBreachFxTimer <= 0f)
						{
							m_aquaticBreachFxTimer = 0.12f;
							SpawnAquaticSplash(m_componentBody.Position, false, AquaticWaterParticleSystem.AquaticAbilityEffectType.Torpedo, m_aquaticBreachDirection);
						}
						if (TryAquaticBreachGrab(m_aquaticBreachTarget))
						{
							EnterAquaticPhase(AquaticPhase.BreachDrag);
							break;
						}
						if (m_aquaticPhaseTimer > 0.15f && (m_componentBody.StandingOnValue != null || m_componentBody.StandingOnBody != null))
						{ EnterAquaticPhase(AquaticPhase.BreachRecover); break; }
						if (Vector3.Distance(m_componentBody.Position, m_aquaticBreachWaterPosition) > AquaticBreachMaxRange + 3f)
						{ EnterAquaticPhase(AquaticPhase.BreachRecover); break; }
						if (m_aquaticPhaseTimer >= AquaticBreachLeapDuration) EnterAquaticPhase(AquaticPhase.BreachRecover);
						break;
					}
				case AquaticPhase.BreachDrag:
					{
						m_aquaticPhaseTimer += dt;
						if (m_aquaticBreachVictim == null || m_aquaticBreachVictimBody == null || m_aquaticBreachVictim.ComponentHealth == null || m_aquaticBreachVictim.ComponentHealth.Health <= 0f)
						{
							ReleaseAquaticBreachVictim(false);
							EnterAquaticPhase(AquaticPhase.BreachRecover);
							break;
						}
						SuppressMovementFrame();
						ClampAquaticBreachFall();
						Vector3 toWater = m_aquaticBreachWaterPosition - m_componentBody.Position;
						if (toWater.LengthSquared() > 0.001f)
						{
							toWater = Vector3.Normalize(toWater);
							m_componentBody.ApplyImpulse((toWater + new Vector3(0f, -0.25f, 0f)) * 22f * dt);
						}
						if (IsBodyInWater(m_aquaticBreachVictimBody) && m_aquaticBreachVictim.ComponentHealth.Air > 0f)
						{
							m_aquaticBreachVictim.ComponentHealth.Air = MathUtils.Max(0f, m_aquaticBreachVictim.ComponentHealth.Air - AquaticDrownRate * 2f * dt);
						}
						if (IsAquaticInWater() && IsBodyInWater(m_aquaticBreachVictimBody))
						{
							ReleaseAquaticBreachVictim(true);
							EnterAquaticPhase(AquaticPhase.BreachRecover);
							break;
						}
						if (m_aquaticPhaseTimer >= AquaticBreachDragDuration)
						{
							ReleaseAquaticBreachVictim(IsBodyInWater(m_aquaticBreachVictimBody));
							EnterAquaticPhase(AquaticPhase.BreachRecover);
						}
						break;
					}
				case AquaticPhase.BreachRecover:
					{
						m_aquaticPhaseTimer += dt;
						ClampAquaticBreachFall();
						if (!IsAquaticInWater())
						{
							Vector3 back = m_aquaticBreachWaterPosition - m_componentBody.Position;
							if (back.LengthSquared() > 2.25f) m_componentBody.ApplyImpulse(Vector3.Normalize(back) * 22f * dt);
						}
						if (m_aquaticPhaseTimer >= AquaticBreachRecoverDuration)
						{
							DisableAquaticBreachFallShield();
							m_aquaticBreachCooldown = AquaticBreachCooldown;
							m_aquaticBreachTarget = null;
							EnterAquaticPhase(AquaticPhase.Combat);
						}
						break;
					}
			}
		}

		private void DoAquaticWhirlpoolTick(float dt)
		{
			Vector3 center = m_componentBody.Position;
			if (m_subsystemBodies != null)
			{
				foreach (ComponentBody body in m_subsystemBodies.Bodies)
				{
					if (body == null || body == m_componentBody || body.Entity == null || body.Entity == base.Entity) continue;
					ComponentCreature victimCreature = body.Entity.FindComponent<ComponentCreature>();
					if (victimCreature != null && IsAquaticAlly(victimCreature)) continue;
					Vector3 offset = body.Position - center;
					float dist = offset.Length();
					if (dist > AquaticWhirlpoolRadius || dist < 0.001f) continue;
					if (!IsBodyInWater(body)) continue;
					float falloff = 1f - (dist / AquaticWhirlpoolRadius);
					ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
					if (health != null && health.Health > 0f)
						health.Injure(AquaticWhirlpoolDamage * dt * (0.45f + 0.55f * falloff), m_componentCreature, false, LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 7));
					Vector3 dir = (center - body.Position) / dist;
					dir.Y -= 0.2f;
					if (dir.LengthSquared() > 0.001f) dir = Vector3.Normalize(dir);
					body.ApplyImpulse(dir * AquaticWhirlpoolPullForce * dt * (0.4f + 0.6f * falloff));
					ApplyAquaticSlow(body);
				}
			}
			if (m_componentCreature != null) m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			if (m_subsystemNoise != null) m_subsystemNoise.MakeNoise(m_componentBody, 0.6f, 14f);
			PlayAquaticWaterSound("Audio/WaterFallin/WaterFallIn1", center, 16f, 1f);
		}

		private bool ShouldAquaticBreach(ComponentCreature target, float dist)
		{
			if (m_aquaticBreachCooldown > 0f) return false;
			if (!IsAquaticInWater()) return false;
			if (target == null || target.ComponentBody == null) return false;
			if (IsBodyInWater(target.ComponentBody)) return false;
			if (dist < AquaticBreachMinRange || dist > AquaticBreachMaxRange) return false;
			float dy = target.ComponentBody.Position.Y - m_componentBody.Position.Y;
			if (dy < -1f || dy > 4f) return false;
			if (!HasLineOfSightToTarget(m_componentBody.BoundingBox.Center(), target.ComponentBody.BoundingBox.Center())) return false;
			return m_random.Float(0f, 1f) < 0.7f;
		}

		private bool TryAquaticBreachGrab(ComponentCreature target)
		{
			if (target == null || target.ComponentBody == null) return false;
			if (target.ComponentHealth == null || target.ComponentHealth.Health <= 0f) return false;
			float grabDist = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);
			if (grabDist > AquaticBreachGrabRadius && !IsTargetInAttackRange(target.ComponentBody)) return false;
			GrabAquaticBreachVictim(target);
			return true;
		}

		private void GrabAquaticBreachVictim(ComponentCreature victim)
		{
			m_aquaticBreachVictim = victim;
			m_aquaticBreachVictimBody = victim.ComponentBody;
			StopVictimChaseBehaviors(victim);
			m_aquaticBreachVictimBody.ParentBody = m_componentBody;
			m_aquaticBreachVictimBody.ParentBodyPositionOffset = new Vector3(0f, 0.4f, -1.1f);
			if (victim.ComponentHealth != null && victim.ComponentHealth.Health > 0f)
				victim.ComponentHealth.Injure(AquaticBreachDamage, m_componentCreature, false, LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 11));
			SpawnAquaticSplash(m_componentBody.Position, true, AquaticWaterParticleSystem.AquaticAbilityEffectType.Spit);
			PlayAquaticWaterSound("Audio/Splashes/Splash2", m_componentBody.Position, 16f, 1f);
			if (m_componentCreature != null) m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
		}

		private void ReleaseAquaticBreachVictim(bool dropInWater)
		{
			if (m_aquaticBreachVictimBody != null && m_aquaticBreachVictimBody.ParentBody == m_componentBody)
				m_aquaticBreachVictimBody.ParentBody = null;
			if (dropInWater && m_aquaticBreachVictim != null && m_aquaticBreachVictimBody != null)
			{
				if (m_aquaticBreachVictim.ComponentHealth != null && m_aquaticBreachVictim.ComponentHealth.Health > 0f)
				{
					ApplyAquaticSlow(m_aquaticBreachVictimBody);
					m_aquaticBreachVictim.ComponentHealth.Air = MathUtils.Max(0f, m_aquaticBreachVictim.ComponentHealth.Air - AquaticBreachAirSteal);
				}
				m_aquaticBreachVictimBody.ApplyImpulse(new Vector3(0f, -4f, 0f));
				SpawnAquaticSplash(m_aquaticBreachVictimBody.Position, true, AquaticWaterParticleSystem.AquaticAbilityEffectType.Whirlpool);
				PlayAquaticWaterSound("Audio/Splashes/Splash3", m_aquaticBreachVictimBody.Position, 16f, 1f);
			}
			m_aquaticBreachVictim = null;
			m_aquaticBreachVictimBody = null;
		}

		private void EnableAquaticBreachFallShield()
		{
			if (m_componentHealth == null || m_aquaticBreachFallShield) return;
			m_aquaticBreachSavedFallFactor = m_componentHealth.FallResilienceFactor;
			m_componentHealth.FallResilienceFactor = MathUtils.Max(m_aquaticBreachSavedFallFactor, 50f);
			m_aquaticBreachFallShield = true;
		}

		private void DisableAquaticBreachFallShield()
		{
			if (!m_aquaticBreachFallShield) return;
			if (m_componentHealth != null) m_componentHealth.FallResilienceFactor = m_aquaticBreachSavedFallFactor;
			m_aquaticBreachFallShield = false;
		}

		private void ClampAquaticBreachFall()
		{
			if (m_componentBody == null) return;
			Vector3 v = m_componentBody.Velocity;
			if (v.Y < -AquaticBreachMaxFallSpeed) m_componentBody.Velocity = new Vector3(v.X, -AquaticBreachMaxFallSpeed, v.Z);
		}

		private void EnterAquaticPhase(AquaticPhase phase)
		{
			m_aquaticPhase = phase;
			m_aquaticPhaseTimer = 0f;
			if (phase == AquaticPhase.Combat) m_aquaticDecisionTimer = 0f;
			if (phase == AquaticPhase.WhirlpoolWindup && m_componentBody != null) PlayAquaticWaterSound("Audio/Sinking", m_componentBody.Position, 14f, 1f);
			if (phase == AquaticPhase.BreachWindup && m_componentBody != null) PlayAquaticWaterSound("Audio/Sinking", m_componentBody.Position, 14f, 1f);
		}

		private void ResetAquaticCombat()
		{
			m_aquaticPhase = AquaticPhase.None;
			m_aquaticPhaseTimer = 0f;
			m_aquaticDecisionTimer = 0f;
			m_aquaticTorpedoTarget = null;
			m_aquaticSpitActive = false;
			m_aquaticSpitTarget = null;
			ReleaseAquaticBreachVictim(false);
			m_aquaticBreachTarget = null;
			DisableAquaticBreachFallShield();
		}

		private bool IsAquaticInWater()
		{
			if (m_componentBody == null) return false;
			return m_componentBody.ImmersionFactor > 0.25f;
		}

		private bool IsBodyInWater(ComponentBody body)
		{
			if (body == null) return false;
			return body.ImmersionFactor > 0.25f;
		}

		private bool ShouldAquaticSpit(ComponentCreature target, float dist)
		{
			if (m_aquaticSpitCooldown > 0f) return false;
			if (dist < AquaticSpitMinRange || dist > AquaticSpitMaxRange) return false;
			if (m_subsystemTerrain == null) return false;
			if (target == null || target.ComponentBody == null) return false;
			Vector3 fromEye = m_componentCreature.ComponentCreatureModel.EyePosition;
			Vector3 toCenter = target.ComponentBody.BoundingBox.Center();
			if (!HasLineOfSightToTarget(fromEye, toCenter))
			{
				if (!HasLineOfSightToTarget(fromEye + new Vector3(0f, 1f, 0f), toCenter + new Vector3(0f, 0.5f, 0f))) return false;
			}
			if (m_random.Float(0f, 1f) > Probability) return false;
			return true;
		}

		private bool ShouldAquaticWhirlpool(ComponentCreature target)
		{
			if (m_aquaticWhirlpoolCooldown > 0f) return false;
			if (!IsAquaticInWater()) return false;
			if (target == null || target.ComponentBody == null) return false;
			if (!IsBodyInWater(target.ComponentBody)) return false;
			if (Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) > AquaticWhirlpoolRadius) return false;
			return CountHostilesInWaterAround(AquaticWhirlpoolRadius) >= 1;
		}

		private bool ShouldAquaticTorpedo(ComponentCreature target, float dist)
		{
			if (m_aquaticTorpedoCooldown > 0f) return false;
			if (!IsAquaticInWater()) return false;
			if (!IsBodyInWater(target.ComponentBody)) return false;
			if (dist < AquaticTorpedoMinRange || dist > AquaticTorpedoMaxRange) return false;
			float dy = target.ComponentBody.Position.Y - m_componentBody.Position.Y;
			if (MathF.Abs(dy) > 6f) return false;
			return m_random.Float(0f, 1f) < 0.6f;
		}

		private int CountHostilesInWaterAround(float radius)
		{
			if (m_componentBody == null || m_subsystemBodies == null) return 0;
			int count = 0;
			float radiusSq = radius * radius;
			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == null || body == m_componentBody || body.Entity == null || body.Entity == base.Entity) continue;
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (creature == null) continue;
				if (IsAquaticAlly(creature)) continue;
				ComponentHealth health = creature.ComponentHealth;
				if (health == null || health.Health <= 0f) continue;
				if (!IsBodyInWater(body)) continue;
				if (Vector3.DistanceSquared(m_componentBody.Position, body.Position) <= radiusSq) count++;
			}
			return count;
		}


		private bool FireAquaticSpitAt(ComponentCreature target)
		{
			if (target == null || target.ComponentBody == null) return false;
			if (m_subsystemTerrain == null) return false;

			Vector3 launchPosition = m_componentCreature.ComponentCreatureModel.EyePosition
				+ m_componentCreature.ComponentBody.Matrix.Forward * 0.4f;

			bool targetInWater = IsBodyInWater(target.ComponentBody);

			float aimHeight = target.ComponentBody.StanceBoxSize.Y * 0.75f
				+ (targetInWater ? 0f : 0.5f);

			Vector3 aimPoint = target.ComponentBody.Position
				+ new Vector3(0f, aimHeight, 0f);

			Vector3 direction = aimPoint - launchPosition;

			for (int pass = 0; pass < 2; pass++)
			{
				float flightTime = (direction.Length() + 1f)
					/ MathUtils.Max(AquaticSpitSpeed, 1f);

				Vector3 predicted = target.ComponentBody.Position
					+ target.ComponentBody.Velocity * flightTime * 0.85f
					+ new Vector3(0f, aimHeight, 0f);

				direction = predicted - launchPosition;
			}

			if (direction.LengthSquared() < 0.001f) return false;

			float finalFlightTime = direction.Length()
				/ MathUtils.Max(AquaticSpitSpeed, 1f);

			float extraLift = targetInWater ? 0f : 2.5f;

			Vector3 velocity = Vector3.Normalize(direction) * AquaticSpitSpeed
				+ new Vector3(
					0f,
					AquaticSpitGravity * finalFlightTime * 0.5f + 1f + extraLift,
					0f
				);

			m_aquaticSpitActive = true;
			m_aquaticSpitPosition = launchPosition;
			m_aquaticSpitVelocity = velocity;
			m_aquaticSpitTarget = target;
			m_aquaticSpitLife = 0f;
			m_aquaticSpitMaxLife = direction.Length()
				/ MathUtils.Max(AquaticSpitSpeed, 1f) + 0.6f;
			m_aquaticSpitTrailTimer = 0f;

			SpawnAquaticSplash(
				launchPosition,
				false,
				AquaticWaterParticleSystem.AquaticAbilityEffectType.Spit,
				velocity
			);

			PlayAquaticWaterSound("Audio/Splashes/Splash1", launchPosition, 12f, 1f);

			return true;
		}

		private void UpdateAquaticSpit(float dt)
		{
			if (!m_aquaticSpitActive) return;
			m_aquaticSpitLife += dt;
			if (m_aquaticSpitLife > m_aquaticSpitMaxLife)
			{
				DoAquaticSpitImpact(m_aquaticSpitPosition);
				m_aquaticSpitActive = false;
				m_aquaticSpitTarget = null;
				return;
			}
			m_aquaticSpitVelocity.Y -= AquaticSpitGravity * dt;
			m_aquaticSpitPosition += m_aquaticSpitVelocity * dt;
			m_aquaticSpitTrailTimer -= dt;
			if (m_aquaticSpitTrailTimer <= 0f)
			{
				m_aquaticSpitTrailTimer = AquaticSpitTrailInterval;
				SpawnAquaticSplash(m_aquaticSpitPosition, false, AquaticWaterParticleSystem.AquaticAbilityEffectType.Spit, m_aquaticSpitVelocity);
			}
			if (m_aquaticSpitTarget != null && m_aquaticSpitTarget.ComponentBody != null && m_aquaticSpitTarget.ComponentHealth != null && m_aquaticSpitTarget.ComponentHealth.Health > 0f)
			{
				Vector3 targetCenter = m_aquaticSpitTarget.ComponentBody.Position + new Vector3(0f, m_aquaticSpitTarget.ComponentBody.StanceBoxSize.Y * 0.5f, 0f);
				if (Vector3.Distance(m_aquaticSpitPosition, targetCenter) < AquaticSpitRadius)
				{
					DoAquaticSpitImpact(m_aquaticSpitPosition);
					m_aquaticSpitActive = false;
					m_aquaticSpitTarget = null;
					return;
				}
			}
			if (m_subsystemTerrain != null)
			{
				int x = Terrain.ToCell(m_aquaticSpitPosition.X);
				int y = Terrain.ToCell(m_aquaticSpitPosition.Y);
				int z = Terrain.ToCell(m_aquaticSpitPosition.Z);
				int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
				int contents = Terrain.ExtractContents(cellValue);
				if (contents != 0)
				{
					Block block = BlocksManager.Blocks[contents];
					if (block.IsCollidable_(cellValue))
					{
						Vector3 impactPos = m_aquaticSpitPosition;
						if (m_aquaticSpitTarget != null && m_aquaticSpitTarget.ComponentBody != null)
						{
							Vector3 targetCenter = m_aquaticSpitTarget.ComponentBody.BoundingBox.Center();
							if (Vector3.Distance(impactPos, targetCenter) < AquaticSpitRadius + 1f) impactPos = targetCenter;
						}
						DoAquaticSpitImpact(impactPos);
						m_aquaticSpitActive = false;
						m_aquaticSpitTarget = null;
						return;
					}
				}
			}
		}

		private void DoAquaticSpitImpact(Vector3 position)
		{
			SpawnAquaticSplash(position, true, AquaticWaterParticleSystem.AquaticAbilityEffectType.Spit);
			PlayAquaticWaterSound(m_random.Float(0f, 1f) < 0.5f ? "Audio/Splashes/Splash2" : "Audio/Splashes/Splash3", position, 16f, 1f);
			if (m_subsystemBodies == null || AquaticSpitRadius <= 0f) return;
			float radiusSq = AquaticSpitRadius * AquaticSpitRadius;
			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == null || body == m_componentBody || body.Entity == null || body.Entity == base.Entity) continue;
				ComponentCreature victimCreature = body.Entity.FindComponent<ComponentCreature>();
				if (victimCreature != null && IsAquaticAlly(victimCreature)) continue;
				Vector3 center = body.BoundingBox.Center();
				Vector3 offset = center - position;
				float distSq = offset.LengthSquared();
				if (distSq > radiusSq) continue;
				float dist = MathUtils.Sqrt(distSq);
				Vector3 from = position + new Vector3(0f, 0.6f, 0f);
				if (dist > 0.9f && !HasLineOfSightToTarget(from, center)) continue;
				float falloff = 1f - (dist / MathUtils.Max(AquaticSpitRadius, 0.001f));
				ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
				if (health != null && health.Health > 0f)
					health.Injure(AquaticSpitDamage * (0.5f + 0.5f * falloff), m_componentCreature, false, LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 8));
				if (dist > 0.001f && AquaticSpitForce > 0f)
				{
					Vector3 dir = offset / dist;
					dir.Y += 0.35f;
					if (dir.LengthSquared() > 0.001f) dir = Vector3.Normalize(dir);
					body.ApplyImpulse(dir * AquaticSpitForce * (0.4f + 0.6f * falloff));
				}
			}
		}

		private void SpawnAquaticSplash(Vector3 position, bool large, AquaticWaterParticleSystem.AquaticAbilityEffectType effectType)
		{
			SpawnAquaticSplash(position, large, effectType, null);
		}

		private void SpawnAquaticSplash(Vector3 position, bool large, AquaticWaterParticleSystem.AquaticAbilityEffectType effectType, Vector3? direction)
		{
			if (m_subsystemParticles == null || m_subsystemTerrain == null) return;
			// Cuota PROPIA del acuatico, ya no la del splash original.
			if (!AquaticWaterParticleSystem.TryBeginInstantiation()) return;
			m_subsystemParticles.AddParticleSystem(
				new AquaticWaterParticleSystem(m_subsystemTerrain, position, large, effectType, direction),
				false
			);
		}

		private void PlayAquaticWaterSound(string sound, Vector3 position, float range, float pitch)
		{
			if (m_subsystemAudio == null || string.IsNullOrEmpty(sound)) return;
			m_subsystemAudio.PlaySound(sound, pitch, m_random.Float(-0.15f, 0.15f), position, range, true);
		}

		private void DoAquaticWhirlpool()
		{
			Vector3 center = m_componentBody.Position;
			if (m_subsystemBodies != null)
			{
				foreach (ComponentBody body in m_subsystemBodies.Bodies)
				{
					if (body == null || body == m_componentBody || body.Entity == null || body.Entity == base.Entity) continue;
					Vector3 offset = body.Position - center;
					float dist = offset.Length();
					if (dist > AquaticWhirlpoolRadius || dist < 0.001f) continue;
					if (!IsBodyInWater(body)) continue;
					float falloff = 1f - (dist / AquaticWhirlpoolRadius);
					ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
					if (health != null && health.Health > 0f)
						health.Injure(AquaticWhirlpoolDamage * (0.45f + 0.55f * falloff), m_componentCreature, false, LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 7));
					Vector3 dir = (center - body.Position) / dist;
					dir.Y -= 0.2f;
					if (dir.LengthSquared() > 0.001f) dir = Vector3.Normalize(dir);
					body.ApplyImpulse(dir * AquaticWhirlpoolPullForce * (0.4f + 0.6f * falloff));
				}
			}
			ComponentCreature target = GetTarget();
			if (target != null && target.ComponentBody != null && IsBodyInWater(target.ComponentBody))
			{
				if (Vector3.Distance(center, target.ComponentBody.Position) <= AquaticWhirlpoolRadius) ApplyAquaticSlow(target.ComponentBody);
			}
			if (m_componentCreature != null) m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			if (m_subsystemNoise != null) m_subsystemNoise.MakeNoise(m_componentBody, 0.6f, 14f);
			SpawnAquaticSplash(center, true, AquaticWaterParticleSystem.AquaticAbilityEffectType.Whirlpool);
			PlayAquaticWaterSound("Audio/WaterFallin/WaterFallIn1", center, 16f, 1f);
		}

		private void ApplyAquaticSlow(ComponentBody body)
		{
			if (body == null) return;
			if (m_aquaticSlowedBodies.ContainsKey(body))
			{
				if (m_subsystemTime != null) m_aquaticSlowEndTime = m_subsystemTime.GameTime + AquaticWhirlpoolSlowDuration;
				return;
			}
			m_aquaticSlowedBodies[body] = body.MaxSpeed;
			body.MaxSpeed = MathUtils.Max(body.MaxSpeed * AquaticWhirlpoolSlowFactor, 0.5f);
			if (m_subsystemTime != null) m_aquaticSlowEndTime = m_subsystemTime.GameTime + AquaticWhirlpoolSlowDuration;
		}

		private void UpdateAquaticSlowTimer()
		{
			if (m_aquaticSlowedBodies.Count == 0 || m_subsystemTime == null) return;
			if (m_subsystemTime.GameTime >= m_aquaticSlowEndTime) RestoreAquaticSlow();
		}

		private void RestoreAquaticSlow()
		{
			foreach (KeyValuePair<ComponentBody, float> pair in m_aquaticSlowedBodies)
			{
				if (pair.Key != null) pair.Key.MaxSpeed = pair.Value;
			}
			m_aquaticSlowedBodies.Clear();
		}

		private bool IsAquaticAlly(ComponentCreature other)
		{
			if (other == null || m_componentCreature == null) return false;
			return (Convert.ToInt32(other.Category) & Convert.ToInt32(m_componentCreature.Category)) != 0;
		}

		private void UpdateAquaticDrown(ComponentCreature target, float dt)
		{
			if (target == null || target.ComponentHealth == null) return;
			if (!IsAquaticInWater()) return;
			if (!IsBodyInWater(target.ComponentBody)) return;
			if (target.ComponentHealth.BreathingMode == BreathingMode.Water) return;
			if (!IsTargetInAttackRange(target.ComponentBody)) return;
			if (target.ComponentHealth.Air <= 0f) return;
			target.ComponentHealth.Air = MathUtils.Max(0f, target.ComponentHealth.Air - AquaticDrownRate * dt);
		}

		// ==================== Animaciones de los infectados NO jefes ====================
		// Escribe cada frame el overlay de pose del ComponentNewZombieModel mientras duran
		// las fases de las habilidades (camaleon depredador e infectado acuatico).
		// REGLA DE ORO: solo se toca el modelo ZOMBIE. Si la entidad usa ComponentHumanModel
		// u otro modelo, el cast devuelve null y salimos sin tocar absolutamente nada.
		// El Tank y el Charger siguen usando sus canales historicos (DriveTankAnimation /
		// SetChargerHandAngles), que aqui no se modifican.

		private static float SpecialPoseEase01(float t)
		{
			float k = MathUtils.Saturate(t);
			return k * k * (3f - 2f * k);
		}

		private void DriveSpecialInfectedAnimations()
		{
			if (m_componentCreature == null) return;
			ComponentNewZombieModel zombieModel = (m_componentCreature.ComponentCreatureModel as ComponentNewZombieModel);
			if (zombieModel == null) return; // humanos y demas modelos: intactos

			switch (AbilityType)
			{
				case SpecialInfectedType.Chameleon:
					DriveChameleonAnimation(zombieModel);
					break;
				case SpecialInfectedType.Aquatic:
					DriveAquaticAnimation(zombieModel);
					break;
			}
		}

		// --- Camaleon depredador: pose fase por fase ---
		// El modelo del camaleon es HUMANOIDE (cuerpo, cabeza, 2 brazos y 2 piernas,
		// como el del humano): las poses mueven brazos y piernas de PERSONA,
		// nunca una postura cuadrupeda de 4 patas.
		// Convenciones verificadas contra el codigo original del juego:
		//   pitch < 0 = cuerpo inclinado hacia DELANTE (buceo / boca abajo),
		//   pitch > 0 = cuerpo echado ATRAS (boca arriba, la rotacion de morir).
		//   head.Y > 0 = mirar arriba. hand.X < 0 = brazo adelante. leg.X > 0 = pierna adelante.
		private void DriveChameleonAnimation(ComponentNewZombieModel model)
		{
			if (m_componentHealth != null && m_componentHealth.Health <= 0f)
			{
				model.ClearAbilityPose();
				return;
			}

			bool active = false;
			bool fullPose = true;
			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			Vector2 leg1 = Vector2.Zero;
			Vector2 leg2 = Vector2.Zero;
			Vector2 head = Vector2.Zero;
			float pitch = 0f;
			float roll = 0f;
			float drop = 0f;
			float forward = 0f;

			switch (m_chameleonPhase)
			{
				case ChameleonPhase.None:
				case ChameleonPhase.Combat:
					{
						// Acecho: la pose sigue al fade visual, no al bonus.
						// Asi al ver objetivo o moverse, se endereza aunque el bonus siga pendiente hasta el primer golpe.
						float camoK = m_chameleonCamoFade;
						if (camoK > 0.01f)
						{
							active = true;
							fullPose = false;
							float t = (float)m_subsystemTime.GameTime;
							float scan = MathF.Sin(t * 0.65f);
							float breath = MathF.Sin(t * 1.15f);
							drop = (0.2f + 0.02f * breath) * camoK;
							pitch = (-0.07f + 0.015f * breath) * camoK;
							head = new Vector2(0.24f * scan, 0.08f + 0.04f * breath) * camoK;
						}
						break;
					}

				case ChameleonPhase.TongueWindup:
					{
						// Se echa ATRAS apuntando (pitch > 0 = atras): carga de la lengua.
						// La cabeza ya mira a la presa via LookAtOrder; solo alza el menton.
						float k = SpecialPoseEase01(m_chameleonPhaseTimer / MathUtils.Max(ChameleonTongueWindupDuration, 0.05f));
						active = true;
						pitch = 0.16f * k;
						drop = 0.12f * k;
						head = new Vector2(0f, 0.18f * k);
						hand1 = new Vector2(0.42f * k, 0.16f * k);   // mano derecha recogida junto al cuello
						hand2 = new Vector2(-0.3f * k, -0.12f * k);  // mano izquierda apuntando a la presa
						leg1 = new Vector2(0.3f * k, 0.06f * k);     // base: pierna derecha adelantada
						leg2 = new Vector2(-0.24f * k, -0.06f * k);  // base: pierna izquierda atras
						break;
					}

				case ChameleonPhase.TongueExtend:
					{
						// Latigazo: lanza el cuerpo ADELANTE (pitch < 0) tras la presa.
						float k = SpecialPoseEase01(m_chameleonPhaseTimer / 0.3f);
						active = true;
						pitch = -0.28f * k;
						forward = 0.28f * k;
						head = new Vector2(0f, 0.12f * k);
						hand1 = new Vector2(-1.15f * k, 0.14f * k);  // brazo derecho disparado al frente
						hand2 = new Vector2(0.45f * k, -0.14f * k);  // brazo izquierdo atras de contrapeso
						leg1 = new Vector2(0.42f * k, 0.05f * k);    // zancada adelante
						leg2 = new Vector2(-0.38f * k, -0.05f * k);  // pierna trasera estirada
						break;
					}

				case ChameleonPhase.TongueRetract:
					{
						active = true;
						float tug = MathF.Sin(m_chameleonPhaseTimer * 11f);
						if (m_chameleonGrabbedIsHeavy)
						{
							// Presa pesada: la lengua lo arrastra a EL hacia la presa. Humanoide
							// arrastrado: cuerpo cayendo hacia delante, brazos extendidos
							// agarrando la lengua, pies quedandose atras.
							pitch = -0.3f;
							forward = 0.12f;
							head = new Vector2(0f, 0.28f);
							hand1 = new Vector2(-1.05f - 0.1f * tug, 0.16f);
							hand2 = new Vector2(-1.05f - 0.1f * tug, -0.16f);
							leg1 = new Vector2(-0.22f, 0.07f);
							leg2 = new Vector2(-0.38f, -0.07f);
						}
						else
						{
							// Presa ligera: echado ATRAS recogiendola tirada a tirada,
							// mano sobre mano (una tira mientras la otra va a por el siguiente agarre).
							pitch = 0.2f;
							drop = 0.1f;
							head = new Vector2(0f, -0.12f);
							hand1 = new Vector2(0.5f + 0.3f * tug, 0.14f);
							hand2 = new Vector2(0.5f - 0.3f * tug, -0.14f);
							leg1 = new Vector2(0.28f, 0.06f);
							leg2 = new Vector2(-0.28f, -0.06f);
						}
						break;
					}

				case ChameleonPhase.TongueRecover:
					{
						// Bajon tras el ataque: cabeza gacha, la pose se va deshaciendo sola.
						float k = 1f - SpecialPoseEase01(m_chameleonPhaseTimer / MathUtils.Max(ChameleonTongueRecoverDuration, 0.05f));
						active = k > 0.01f;
						pitch = -0.08f * k;
						drop = 0.1f * k;
						head = new Vector2(0f, -0.22f * k);
						hand1 = new Vector2(0.16f * k, 0.12f * k);
						hand2 = new Vector2(0.16f * k, -0.12f * k);
						break;
					}

				case ChameleonPhase.AmbushLeap:
					{
						// Placaje humanoide en el aire: manos al frente para agarrar,
						// piernas recogidas detras, cuerpo en picado hacia la presa.
						active = true;
						pitch = -0.3f;
						forward = 0.2f;
						head = new Vector2(0f, 0.18f);
						hand1 = new Vector2(-1.35f, 0.16f);
						hand2 = new Vector2(-1.2f, -0.16f);
						leg1 = new Vector2(-0.68f, 0.06f);
						leg2 = new Vector2(-0.48f, -0.06f);
						break;
					}

				case ChameleonPhase.AmbushRecover:
					{
						// Aterrizaje humanoide: flexion profunda de piernas, una mano
						// baja amortiguando y la otra mantiene el equilibrio.
						float k = 1f - SpecialPoseEase01(m_chameleonPhaseTimer / MathUtils.Max(ChameleonAmbushRecoverDuration, 0.05f));
						active = k > 0.01f;
						pitch = -0.16f * k;
						drop = 0.3f * k;
						head = new Vector2(0f, -0.24f * k);
						hand1 = new Vector2(-0.5f * k, 0.18f * k);
						hand2 = new Vector2(-0.3f * k, -0.18f * k);
						leg1 = new Vector2(0.5f * k, 0.1f * k);
						leg2 = new Vector2(0.12f * k, -0.1f * k);
						break;
					}
			}

			if (active)
				model.SetAbilityPose(hand1, hand2, leg1, leg2, head, pitch, roll, drop, forward, fullPose);
			else
				model.ClearAbilityPose();
		}

		// --- Infectado acuatico: pose fase por fase ---
		// Mismo modelo humanoide del zombie. CORREGIDO: el torpedo ahora va
		// boca ABAJO (pitch negativo = inclinacion hacia delante). Pitch
		// positivo es echarse atras / boca arriba (la rotacion de morir).
		private void DriveAquaticAnimation(ComponentNewZombieModel model)
		{
			if (m_componentHealth != null && m_componentHealth.Health <= 0f)
			{
				model.ClearAbilityPose();
				return;
			}

			bool active = false;
			bool fullPose = true;
			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			Vector2 leg1 = Vector2.Zero;
			Vector2 leg2 = Vector2.Zero;
			Vector2 head = Vector2.Zero;
			float pitch = 0f;
			float roll = 0f;
			float drop = 0f;
			float forward = 0f;

			switch (m_aquaticPhase)
			{
				case AquaticPhase.None:
				case AquaticPhase.Combat:
					// Solo animar durante las habilidades. Sin pose pasiva en combate:
					// la "animación de nada" (inclinación de nado) confundía y no aportaba.
					break;

				case AquaticPhase.SpitWindup:
					{
						// Carga de agua: echado ATRAS con la cabeza arriba, manos a la boca.
						float k = SpecialPoseEase01(m_aquaticPhaseTimer / MathUtils.Max(AquaticSpitWindupDuration, 0.05f));
						active = true;
						pitch = 0.26f * k;
						drop = 0.08f * k;
						head = new Vector2(0f, 0.25f * k);
						hand1 = new Vector2(-0.38f * k, 0.2f * k);
						hand2 = new Vector2(-0.38f * k, -0.2f * k);
						break;
					}

				case AquaticPhase.SpitRelease:
					{
						// Escupitajo: cuerpo lanzado ADELANTE, brazos latigueando al frente.
						active = true;
						pitch = -0.3f;
						forward = 0.15f;
						head = new Vector2(0f, -0.15f);
						hand1 = new Vector2(-1.05f, 0.18f);
						hand2 = new Vector2(-0.95f, -0.18f);
						break;
					}

				case AquaticPhase.SpitRecover:
					{
						float k = 1f - SpecialPoseEase01(m_aquaticPhaseTimer / MathUtils.Max(AquaticSpitRecoverDuration, 0.05f));
						active = k > 0.01f;
						pitch = -0.1f * k;
						head = new Vector2(0f, -0.18f * k);
						hand1 = new Vector2(0.14f * k, 0.2f * k);
						hand2 = new Vector2(0.14f * k, -0.2f * k);
						break;
					}

				case AquaticPhase.TorpedoWindup:
					{
						// Se enrosca: agachado y echado ATRAS antes de soltarse (muelle).
						float k = SpecialPoseEase01(m_aquaticPhaseTimer / MathUtils.Max(AquaticTorpedoWindupDuration, 0.05f));
						active = true;
						pitch = 0.22f * k;
						drop = 0.26f * k;
						head = new Vector2(0f, 0.15f * k);
						hand1 = new Vector2(0.55f * k, 0.14f * k);
						hand2 = new Vector2(0.55f * k, -0.14f * k);
						leg1 = new Vector2(0.5f * k, 0.08f * k);
						leg2 = new Vector2(0.3f * k, -0.08f * k);
						break;
					}

				case AquaticPhase.TorpedoDash:
					{
						// TORPEDO: cuerpo casi horizontal BOCA ABAJO siguiendo la direccion
						// real del embolso (mas vertical si bucea, mas plano si va a ras).
						// CORREGIDO: pitch NEGATIVO = inclinacion hacia delante / boca
						// abajo. Antes iba con pitch positivo y quedaba boca arriba.
						active = true;
						float vert = m_aquaticTorpedoDirection.Y;
						pitch = -MathUtils.Clamp(1.15f - vert * 0.5f, 0.4f, 1.5f);
						float kick = MathF.Sin((float)m_subsystemTime.GameTime * 16f) * 0.35f;
						// La cabeza es relativa al cuerpo inclinado: se alza para que la
						// mirada siga hacia delante y no se clave en el fondo.
						head = new Vector2(0f, MathUtils.Clamp(-pitch * 0.65f, 0.15f, 1f));
						hand1 = new Vector2(-1.4f, 0.12f);   // flecha: brazos pegados al frente
						hand2 = new Vector2(-1.4f, -0.12f);
						leg1 = new Vector2(kick, 0.04f);     // aletazo rapido alternado
						leg2 = new Vector2(-kick, -0.04f);
						break;
					}

				case AquaticPhase.TorpedoRecover:
					{
						// Frenada: aun boca abajo, el cuerpo se endereza solo con el suavizado.
						float k = 1f - SpecialPoseEase01(m_aquaticPhaseTimer / MathUtils.Max(AquaticTorpedoRecoverDuration, 0.05f));
						active = k > 0.01f;
						pitch = -0.45f * k;
						head = new Vector2(0f, 0.3f * k);
						hand1 = new Vector2(-0.35f * k, 0.35f * k);
						hand2 = new Vector2(-0.35f * k, -0.35f * k);
						break;
					}

				case AquaticPhase.WhirlpoolWindup:
					{
						// Remolino: brazos girando en circulos, cuerpo balanceandose.
						active = true;
						float k = SpecialPoseEase01(m_aquaticPhaseTimer / MathUtils.Max(AquaticWhirlpoolWindupDuration, 0.05f));
						float spin = (float)m_subsystemTime.GameTime * 7f;
						hand1 = new Vector2(MathF.Sin(spin) * 0.9f, 0.35f + MathF.Cos(spin) * 0.55f);
						hand2 = new Vector2(MathF.Sin(spin + MathF.PI) * 0.9f, -0.35f + MathF.Cos(spin + MathF.PI) * 0.55f);
						pitch = -0.15f * k;
						roll = MathF.Sin(spin * 0.5f) * 0.12f * k;
						drop = 0.15f * k;
						head = new Vector2(0f, 0.15f * k);
						leg1 = new Vector2(0.28f * k, 0.1f * k);
						leg2 = new Vector2(0.05f * k, -0.1f * k);
						break;
					}

				case AquaticPhase.WhirlpoolImpact:
					{
						// El remolino estalla: brazos abiertos de golpe, cuerpo echado ATRAS.
						active = true;
						hand1 = new Vector2(0.2f, 1.5f);
						hand2 = new Vector2(0.2f, -1.5f);
						pitch = 0.18f;
						head = new Vector2(0f, 0.35f);
						break;
					}

				case AquaticPhase.WhirlpoolRecover:
					{
						// Mareo post-remolino: cabeza gacha y balanceo suave.
						float k = 1f - SpecialPoseEase01(m_aquaticPhaseTimer / MathUtils.Max(AquaticWhirlpoolRecoverDuration, 0.05f));
						active = k > 0.01f;
						head = new Vector2(0f, -0.25f * k);
						hand1 = new Vector2(0.1f * k, 0.35f * k);
						hand2 = new Vector2(0.1f * k, -0.35f * k);
						roll = MathF.Sin(m_aquaticPhaseTimer * 9f) * 0.06f * k;
						break;
					}

				case AquaticPhase.BreachWindup:
					{
						float k = SpecialPoseEase01(m_aquaticPhaseTimer / MathUtils.Max(AquaticBreachWindupDuration, 0.05f));
						active = true;
						pitch = 0.3f * k;
						drop = 0.3f * k;
						head = new Vector2(0f, 0.2f * k);
						hand1 = new Vector2(0.6f * k, 0.2f * k);
						hand2 = new Vector2(0.6f * k, -0.2f * k);
						leg1 = new Vector2(0.55f * k, 0.08f * k);
						leg2 = new Vector2(0.55f * k, -0.08f * k);
						break;
					}
				case AquaticPhase.BreachLeap:
					{
						active = true;
						pitch = -1.05f;
						forward = 0.12f;
						head = new Vector2(0f, 0.55f);
						hand1 = new Vector2(-1.4f, 0.12f);
						hand2 = new Vector2(-1.4f, -0.12f);
						float kick = MathF.Sin((float)m_subsystemTime.GameTime * 18f) * 0.4f;
						leg1 = new Vector2(kick, 0.04f);
						leg2 = new Vector2(-kick, -0.04f);
						break;
					}
				case AquaticPhase.BreachDrag:
					{
						active = true;
						pitch = -0.45f;
						head = new Vector2(0f, 0.25f);
						hand1 = new Vector2(-0.9f, 0.35f);
						hand2 = new Vector2(-0.9f, -0.35f);
						leg1 = new Vector2(-0.3f, 0.05f);
						leg2 = new Vector2(-0.3f, -0.05f);
						break;
					}
				case AquaticPhase.BreachRecover:
					{
						float k = 1f - SpecialPoseEase01(m_aquaticPhaseTimer / MathUtils.Max(AquaticBreachRecoverDuration, 0.05f));
						active = k > 0.01f;
						pitch = 0.15f * k;
						head = new Vector2(0f, -0.2f * k);
						hand1 = new Vector2(0.2f * k, 0.4f * k);
						hand2 = new Vector2(0.2f * k, -0.4f * k);
						roll = MathF.Sin(m_aquaticPhaseTimer * 10f) * 0.08f * k;
						break;
					}
			}

			if (active)
				model.SetAbilityPose(hand1, hand2, leg1, leg2, head, pitch, roll, drop, forward, fullPose);
			else
				model.ClearAbilityPose();
		}

		// ==================== Tank ====================
		// Sustituye el antiguo "lanzar cada segundo" por un cerebro de combate con fases
		// telegrafiadas, recargas e ira. El chase behavior (Zombie/New/normal) sigue
		// controlando la persecución y el melee básico (AttackOrder + m_miner.Hit);
		// este componente añade el repertorio L4D encima, sin pelearse con él.
		private void UpdateTank(float dt)
		{
			if (m_componentBody == null) return;
			if (m_componentHealth != null && m_componentHealth.Health <= 0f)
			{
				ResetTankCombat();
				return;
			}

			// Enfriamiento global de recargas
			m_roarCooldown -= dt;
			m_retargetCooldown -= dt;
			m_rockCooldown -= dt;
			m_slamCooldown -= dt;
			m_chargeCooldown -= dt;

			ComponentCreature target = GetTarget();
			bool targetValid = (target != null && target.ComponentHealth != null && target.ComponentHealth.Health > 0f);

			// La ira activa acelera las recargas mientras dura
			if (m_rageTimer > 0f)
			{
				m_rageTimer -= dt;
				m_rockCooldown -= dt * 1.2f;
				m_slamCooldown -= dt * 0.5f;
				m_chargeCooldown -= dt * 0.6f;
				if (m_rageTimer <= 0f)
					m_frustration = MathUtils.Min(m_frustration, 25f);
			}

			switch (m_tankPhase)
			{
				case TankPhase.None:
					{
						if (targetValid)
						{
							EnterPhase(TankPhase.Combat);
							// Rugido de entrada en combate (limitado para no saturar el audio)
							if (m_roarCooldown <= 0f)
							{
								m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
								if (m_subsystemNoise != null)
									m_subsystemNoise.MakeNoise(m_componentBody, 0.6f, 18f);
								m_roarCooldown = 10f;
							}
						}
						break;
					}
				case TankPhase.Combat:
					{
						if (!targetValid)
						{
							EnterPhase(TankPhase.None);
							break;
						}
						// Toma de decisiones periódica (no cada frame: impredecible pero estable)
						m_decisionTimer += dt;
						if (m_decisionTimer < 0.25f) break;
						m_decisionTimer = 0f;
						m_distance = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);
						// Prioridad de decisión: grupo (slam) > embestida > roca
						if (ShouldGroundSlam())
							EnterPhase(TankPhase.SlamWindup);
						else if (ShouldCharge(target, m_distance))
							EnterPhase(TankPhase.ChargeWindup);
						else if (ShouldThrowRock(target, m_distance))
							EnterPhase(TankPhase.RockWindup);
						break;
					}
				case TankPhase.RockWindup:
					{
						if (!targetValid)
						{
							EnterPhase(TankPhase.RockRecover);
							break;
						}
						// El Tank se planta para lanzar (deja de avanzar un instante)
						SuppressMovementFrame();
						TrackTarget(target);
						m_tankPhaseTimer += dt;
						// Si el objetivo se cuela a melee, el puño gana (como en L4D)
						float distNow = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);
						if (distNow < 3.2f)
						{
							EnterPhase(TankPhase.RockRecover);
							break;
						}
						float windup = (m_rageTimer > 0f) ? RockWindupDuration * 0.6f : RockWindupDuration;
						if (m_tankPhaseTimer >= windup)
						{
							if (FireRockAt(target))
								m_rockCooldown = m_random.Float(RockCooldownMin, RockCooldownMax);
							else
								m_rockCooldown = 1.5f; // Sin roca disponible: reintento pronto
							EnterPhase(TankPhase.RockRelease);
						}
						break;
					}
				case TankPhase.RockRelease:
					{
						SuppressMovementFrame();
						if (targetValid) TrackTarget(target);
						m_tankPhaseTimer += dt;
						if (m_tankPhaseTimer >= 0.25f)
							EnterPhase(TankPhase.RockRecover);
						break;
					}
				case TankPhase.RockRecover:
					{
						m_tankPhaseTimer += dt;
						if (m_tankPhaseTimer >= RockRecoverDuration)
							EnterPhase(TankPhase.Combat);
						break;
					}
				case TankPhase.SlamWindup:
					{
						SuppressMovementFrame();
						m_tankPhaseTimer += dt;
						if (m_tankPhaseTimer >= SlamWindupDuration)
						{
							DoGroundSlam();
							m_slamCooldown = SlamCooldown;
							EnterPhase(TankPhase.SlamImpact);
						}
						break;
					}
				case TankPhase.SlamImpact:
					{
						SuppressMovementFrame();
						m_tankPhaseTimer += dt;
						if (m_tankPhaseTimer >= 0.2f)
							EnterPhase(TankPhase.SlamRecover);
						break;
					}
				case TankPhase.SlamRecover:
					{
						m_tankPhaseTimer += dt;
						if (m_tankPhaseTimer >= SlamRecoverDuration)
							EnterPhase(TankPhase.Combat);
						break;
					}
				case TankPhase.ChargeWindup:
					{
						m_tankPhaseTimer += dt;
						if (!targetValid)
						{
							EnterPhase(TankPhase.ChargeRecover);
							break;
						}
						// Baja el hombro mientras el pathfinding sigue girándolo hacia el objetivo
						if (m_tankPhaseTimer >= ChargeWindupDuration)
						{
							BeginChargeSpeedBoost();
							EnterPhase(TankPhase.ChargeDash);
						}
						break;
					}
				case TankPhase.ChargeDash:
					{
						if (!targetValid)
						{
							EnterPhase(TankPhase.ChargeRecover);
							break;
						}
						m_tankPhaseTimer += dt;
						// Sprint directo hacia el objetivo: impulsos por frame, mientras el
						// pathfinding (sin suprimir) sigue girando el cuerpo y animando las piernas
						Vector3 toTarget = target.ComponentBody.Position - m_componentBody.Position;
						toTarget.Y = 0f;
						float flat = toTarget.Length();
						if (flat > 0.01f)
							m_componentBody.ApplyImpulse(toTarget / flat * ChargeDashForce * dt);
						float d3 = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);
						if (d3 <= ChargeLeapRange)
						{
							// Salto de derribo hacia el objetivo
							Vector3 leapDir = target.ComponentBody.Position + Vector3.UnitY * 0.6f - m_componentBody.Position;
							if (leapDir.LengthSquared() > 0.01f)
								m_componentBody.ApplyImpulse(Vector3.Normalize(leapDir) * ChargeLeapForce);
							EnterPhase(TankPhase.ChargeAir);
						}
						else if (m_tankPhaseTimer >= ChargeDashDuration)
						{
							EnterPhase(TankPhase.ChargeRecover);
						}
						break;
					}
				case TankPhase.ChargeAir:
					{
						m_tankPhaseTimer += dt;
						bool landed = (m_componentBody.StandingOnValue != null || m_componentBody.StandingOnBody != null);
						if (targetValid)
						{
							float d3 = Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position);
							if (d3 <= 2.8f)
							{
								MegaPunch(target);
								EnterPhase(TankPhase.ChargeRecover);
								break;
							}
						}
						if (landed && m_tankPhaseTimer > 0.25f)
						{
							if (targetValid && Vector3.Distance(m_componentBody.Position, target.ComponentBody.Position) <= 3.4f)
								MegaPunch(target);
							EnterPhase(TankPhase.ChargeRecover);
						}
						else if (m_tankPhaseTimer >= 1.3f)
						{
							EnterPhase(TankPhase.ChargeRecover);
						}
						break;
					}
				case TankPhase.ChargeRecover:
					{
						// Ventana deliberada de vulnerabilidad tras la embestida (equilibrio)
						SuppressMovementFrame();
						m_tankPhaseTimer += dt;
						if (m_tankPhaseTimer >= ChargeRecoverDuration)
						{
							FinishCharge();
							EnterPhase(TankPhase.Combat);
						}
						break;
					}
			}

			DriveTankAnimation();
			UpdateFrustration(dt, targetValid ? target : null);
			UpdateBarricadeBreaking(dt);
			UpdateMeleePunchEnhancer();
			UpdateRageSprint(dt, targetValid ? target : null);
		}

		// ---------- Tank: gestión de fases ----------

		private void EnterPhase(TankPhase phase)
		{
			m_tankPhase = phase;
			m_tankPhaseTimer = 0f;
			if (phase == TankPhase.Combat)
				m_decisionTimer = 0f;
		}

		private void ResetTankCombat()
		{
			m_tankPhase = TankPhase.None;
			m_tankPhaseTimer = 0f;
			m_decisionTimer = 0f;
			m_frustration = 0f;
			m_rageTimer = 0f;
			m_barricadeTimer = 0f;
			m_rageSprintTimer = 0f;
			EndChargeSpeedBoost();
		}

		private void TrackTarget(ComponentCreature target)
		{
			if (target != null && m_componentCreature.ComponentCreatureModel != null && target.ComponentCreatureModel != null)
				m_componentCreature.ComponentCreatureModel.LookAtOrder = new Vector3?(target.ComponentCreatureModel.EyePosition);
		}

		// Detiene el avance durante los windups/recuperaciones: para el pathfinding y
		// limpia las órdenes de movimiento del frame. El chase behavior vuelve a fijar
		// destino en su siguiente tick, pero el efecto neto es que el Tank "se planta".
		private void SuppressMovementFrame()
		{
			if (m_componentPathfinding != null)
				m_componentPathfinding.Stop();
			if (m_componentLocomotion != null)
			{
				m_componentLocomotion.WalkOrder = null;
				m_componentLocomotion.FlyOrder = null;
				m_componentLocomotion.SwimOrder = null;
			}
		}

		// ---------- Tank: decisiones ----------

		private bool ShouldGroundSlam()
		{
			if (m_slamCooldown > 0f) return false;
			return CountHostilesAround(SlamRadius * 0.95f) >= SlamMinTargets;
		}

		private bool ShouldCharge(ComponentCreature target, float dist)
		{
			if (m_chargeCooldown > 0f) return false;
			if (dist < ChargeMinRange || dist > ChargeMaxRange) return false;
			float dy = target.ComponentBody.Position.Y - m_componentBody.Position.Y;
			if (MathF.Abs(dy) > 6f) return false;
			// No embestir contra una pared: si está atascado, mejor roca o derribar la barricada
			if (m_componentPathfinding != null && m_componentPathfinding.IsStuck) return false;
			// Con probabilidad: cada enfrentamiento debe sentirse distinto
			return m_rageTimer > 0f || m_random.Float(0f, 1f) < 0.55f;
		}

		private bool ShouldThrowRock(ComponentCreature target, float dist)
		{
			if (m_rockCooldown > 0f) return false;
			if (!HasRockAmmo()) return false;
			// Respeta los rangos originales de m_minimumLaunchDistance si son más estrictos
			float minRange = MathUtils.Max(MinRockThrowRange, m_minimumLaunchDistance.X);
			float maxRange = MathUtils.Min(MaxRockThrowRange, MathUtils.Max(m_minimumLaunchDistance.Y, minRange + 5f));
			if (dist > maxRange) return false;
			float dy = target.ComponentBody.Position.Y - m_componentBody.Position.Y;
			bool elevated = dy > 2.5f;
			// Objetivo en altura (inalcansable a puño): la roca vuela aunque esté cerca
			if (elevated && dist >= MathUtils.Max(4f, minRange * 0.6f)) return true;
			if (dist < minRange) return false;
			bool stuck = m_componentPathfinding != null && m_componentPathfinding.IsStuck;
			// Lejos, atascado o enfurecido: la roca es la respuesta natural del Tank
			if (dist > 14f || stuck || m_rageTimer > 0f) return true;
			// Rango medio: no siempre (evita el patrón repetitivo de antes)
			return m_random.Float(0f, 1f) < 0.55f;
		}

		private int CountHostilesAround(float radius)
		{
			if (m_componentBody == null || m_subsystemBodies == null) return 0;
			int count = 0;
			float radiusSq = radius * radius;
			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == null || body == m_componentBody || body.Entity == null || body.Entity == base.Entity) continue;
				ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
				if (health == null || health.Health <= 0f) continue;
				if (Vector3.DistanceSquared(m_componentBody.Position, body.Position) <= radiusSq)
					count++;
			}
			return count;
		}

		// ---------- Tank: lanzamiento de rocas (mecánica original mejorada) ----------

		private bool HasRockAmmo()
		{
			if (m_launchItemIndices != null && m_launchItemIndices.Count > 0) return true;
			if (!RipRocksFromTerrain || m_subsystemTerrain == null) return false;
			return GetRockBlockIndex() > 0;
		}

		private int GetRockBlockIndex()
		{
			if (m_rockBlockIndex != 0) return m_rockBlockIndex;
			string[] rockNames = new string[] { "Stone", "Basalt", "Granite", "Sandstone", "Gravel" };
			foreach (string name in rockNames)
			{
				int idx = BlocksManager.GetBlockIndex(name, false);
				if (idx > 0)
				{
					m_rockBlockIndex = idx;
					break;
				}
			}
			return m_rockBlockIndex;
		}

		// Interacción con el entorno: si no hay ItemsToLaunch configurados, el Tank
		// ARRANCA un bloque de roca del propio terreno y lo usa como proyectil.
		private int TryRipRockFromTerrain()
		{
			int rockIndex = GetRockBlockIndex();
			if (rockIndex <= 0 || m_subsystemTerrain == null) return 0;
			Vector3 pos = m_componentBody.Position;
			int cx = Terrain.ToCell(pos.X);
			int cy = Terrain.ToCell(pos.Y);
			int cz = Terrain.ToCell(pos.Z);
			// Escanea un pequeño volumen alrededor del Tank: primero a la altura del pecho
			// (muros), luego a los pies y por último el suelo (para no socavarse antes de tiempo)
			for (int dy = 1; dy >= -2; dy--)
			{
				for (int dx = -2; dx <= 2; dx++)
				{
					for (int dz = -2; dz <= 2; dz++)
					{
						int x = cx + dx;
						int y = cy + dy;
						int z = cz + dz;
						if (!m_subsystemTerrain.Terrain.IsCellValid(x, y, z)) continue;
						int value = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
						if (Terrain.ExtractContents(value) == rockIndex)
						{
							m_subsystemTerrain.DestroyCell(0, x, y, z, 0, false, false);
							PlayBlockBreakSound(value, x, y, z);
							return value;
						}
					}
				}
			}
			return 0;
		}

		private bool FireRockAt(ComponentCreature target)
		{
			if (target == null || target.ComponentBody == null) return false;
			int itemToLaunch = 0;
			if (m_launchItemIndices != null && m_launchItemIndices.Count > 0)
			{
				// Validar el item ANTES de animar o disparar (misma regla que el código original)
				if (m_currentItemIndex < 0 || m_currentItemIndex >= m_launchItemIndices.Count)
					m_currentItemIndex = 0;
				itemToLaunch = m_launchItemIndices[m_currentItemIndex];
				if (Terrain.ExtractContents(itemToLaunch) <= 0)
				{
					m_currentItemIndex = (m_currentItemIndex + 1) % m_launchItemIndices.Count;
					return false;
				}
				m_currentItemIndex = (m_currentItemIndex + 1) % m_launchItemIndices.Count;
			}
			else if (RipRocksFromTerrain)
			{
				itemToLaunch = TryRipRockFromTerrain();
				if (itemToLaunch == 0) return false;
			}
			else
			{
				return false;
			}

			// Misma posición de lanzamiento que la implementación original
			Vector3 launchPosition = m_componentCreature.ComponentCreatureModel.EyePosition
											+ m_componentCreature.ComponentBody.Matrix.Right * 0.3f
											- m_componentCreature.ComponentBody.Matrix.Up * 0.2f
											+ m_componentCreature.ComponentBody.Matrix.Forward * 0.2f;

			Vector3 aimPoint = target.ComponentBody.Position + new Vector3(0f, target.ComponentBody.StanceBoxSize.Y * 0.75f, 0f);
			m_distance = (aimPoint - launchPosition).Length();
			float speed = MathUtils.Lerp(20f, 35f, m_distance / 20f) * ((m_rageTimer > 0f) ? 1.15f : 1f);

			// Predicción de movimiento (dos pasadas): la roca ya no sale "a ciegas"
			Vector3 direction = aimPoint - launchPosition;
			for (int pass = 0; pass < 2; pass++)
			{
				float flightTime = (direction.Length() + 1f) / MathUtils.Max(speed, 1f);
				Vector3 predicted = target.ComponentBody.Position
						+ target.ComponentBody.Velocity * flightTime * 0.85f
						+ new Vector3(0f, target.ComponentBody.StanceBoxSize.Y * 0.75f, 0f);
				direction = predicted - launchPosition;
			}
			if (direction.LengthSquared() < 0.001f) return false;
			Vector3 velocity = Vector3.Normalize(direction) * speed + new Vector3(0f, 2f, 0f);

			m_subsystemProjectiles.FireProjectile(itemToLaunch, launchPosition, velocity, Vector3.Zero, m_componentCreature);
			return true;
		}

		// ---------- Tank: golpe al suelo ----------

		private void DoGroundSlam()
		{
			Vector3 center = m_componentBody.Position;
			if (m_subsystemBodies != null)
			{
				foreach (ComponentBody body in m_subsystemBodies.Bodies)
				{
					if (body == null || body == m_componentBody || body.Entity == null || body.Entity == base.Entity) continue;
					Vector3 offset = body.Position - center;
					float dist = offset.Length();
					if (dist > SlamRadius || dist < 0.001f) continue;
					float falloff = 1f - (dist / SlamRadius);
					ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
					if (health != null && health.Health > 0f)
						health.Injure(SlamDamage * (0.45f + 0.55f * falloff), m_componentCreature, false, string.Format(LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 1), m_componentCreature?.DisplayName));
					Vector3 dir = offset / dist;
					dir.Y += 0.45f;
					dir = (dir.LengthSquared() > 0.001f) ? Vector3.Normalize(dir) : Vector3.UnitY;
					body.ApplyImpulse(dir * SlamForce * (0.4f + 0.6f * falloff));
				}
			}
			m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			if (m_subsystemNoise != null)
				m_subsystemNoise.MakeNoise(m_componentBody, 0.6f, 16f);
			if (SlamBreaksBlocks)
				BreakFragileBlocksAround(center);
		}

		// Solo revienta bloques frágiles (cristal, hojas, decorativos): no socava el terreno
		private void BreakFragileBlocksAround(Vector3 center)
		{
			if (m_subsystemTerrain == null) return;
			int cx = Terrain.ToCell(center.X);
			int cy = Terrain.ToCell(center.Y);
			int cz = Terrain.ToCell(center.Z);
			for (int dx = -2; dx <= 2; dx++)
			{
				for (int dz = -2; dz <= 2; dz++)
				{
					for (int dy = 0; dy <= 1; dy++)
					{
						int x = cx + dx;
						int y = cy + dy;
						int z = cz + dz;
						if (!m_subsystemTerrain.Terrain.IsCellValid(x, y, z)) continue;
						int value = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
						if (value == 0) continue;
						Block block = BlocksManager.Blocks[Terrain.ExtractContents(value)];
						if (block.IsCollidable_(value) && block.DigResilience >= 0f && block.DigResilience <= 0.1f && block.GetExplosionResilience(value) < float.MaxValue)
						{
							m_subsystemTerrain.DestroyCell(0, x, y, z, 0, false, false);
							PlayBlockBreakSound(value, x, y, z);
						}
					}
				}
			}
		}

		// ---------- Tank: embestida ----------

		private void BeginChargeSpeedBoost()
		{
			if (m_componentBody == null || m_chargeSpeedBoosted) return;
			m_chargeSavedMaxSpeed = m_componentBody.MaxSpeed;
			m_componentBody.MaxSpeed = MathUtils.Max(m_componentBody.MaxSpeed, 11f);
			m_chargeSpeedBoosted = true;
		}

		private void EndChargeSpeedBoost()
		{
			if (!m_chargeSpeedBoosted) return;
			if (m_componentBody != null)
				m_componentBody.MaxSpeed = m_chargeSavedMaxSpeed;
			m_chargeSpeedBoosted = false;
		}

		private void FinishCharge()
		{
			EndChargeSpeedBoost();
			m_chargeCooldown = ChargeCooldown;
		}

		// El puño demoledor: daño melee estándar (m_miner.Hit) + impulso enorme, como
		// el puño del Tank de L4D que manda al superviviente por los aires.
		private void MegaPunch(ComponentCreature target)
		{
			if (target == null || target.ComponentBody == null) return;
			Vector3 dir = target.ComponentBody.Position - m_componentBody.Position;
			dir.Y = MathUtils.Max(dir.Y, 0.55f);
			dir = (dir.LengthSquared() > 0.001f) ? Vector3.Normalize(dir) : Vector3.UnitY;
			if (m_miner != null)
				m_miner.Hit(target.ComponentBody, target.ComponentBody.Position, dir);
			target.ComponentBody.ApplyImpulse(dir * MegaPunchForce);
			ComponentTankModel tankModel = (m_componentCreature.ComponentCreatureModel as ComponentTankModel);
			if (tankModel != null)
				tankModel.FireMainCannon(); // usa el retroceso de torreta ya existente en el modelo
			m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			if (m_subsystemNoise != null)
				m_subsystemNoise.MakeNoise(m_componentBody, 0.5f, 12f);
		}

		// ---------- Tank: puños mejorados (melee del chase, amplificado) ----------

		// El chase behavior ya daña en IsAttackHitMoment (m_miner.Hit). Aquí solo se añade
		// el envío por los aires característico del Tank, sin duplicar daño.
		private void UpdateMeleePunchEnhancer()
		{
			if (!EnhancedPunches) return;
			bool meleeAllowed = (m_tankPhase == TankPhase.Combat ||
								 m_tankPhase == TankPhase.RockRecover ||
								 m_tankPhase == TankPhase.SlamRecover ||
								 m_tankPhase == TankPhase.ChargeRecover);
			if (!meleeAllowed) return;
			if (m_componentCreature.ComponentCreatureModel == null || !m_componentCreature.ComponentCreatureModel.IsAttackHitMoment) return;
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f) return;
			if (!IsBodyInAttackRange(target.ComponentBody)) return;
			Vector3 dir = target.ComponentBody.Position - m_componentBody.Position;
			dir.Y = MathUtils.Max(dir.Y, 0.6f);
			dir = (dir.LengthSquared() > 0.001f) ? Vector3.Normalize(dir) : Vector3.UnitY;
			target.ComponentBody.ApplyImpulse(dir * PunchKnockbackForce);
			ComponentTankModel tankModel = (m_componentCreature.ComponentCreatureModel as ComponentTankModel);
			if (tankModel != null)
				tankModel.FireMainCannon();
		}

		// ---------- Tank: derribo de barricadas ----------

		// "El Tank NO rodea: atraviesa." Adaptación del patrón de
		// ComponentNewChaseBehavior.TryDestroyBlocksToFree: si está atascado persiguiendo,
		// puñetea los bloques que hay entre él y su objetivo (arriba/abajo/lateral).
		private void UpdateBarricadeBreaking(float dt)
		{
			if (m_tankPhase != TankPhase.Combat || !BreaksBarricades || m_componentPathfinding == null)
			{
				m_barricadeTimer = 0f;
				return;
			}
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null || target.ComponentHealth == null || target.ComponentHealth.Health <= 0f) return;
			if (!m_componentPathfinding.IsStuck)
			{
				m_barricadeTimer = 0f;
				return;
			}
			m_barricadeTimer += dt;
			if (m_barricadeTimer < BarricadePunchInterval) return;
			m_barricadeTimer = 0f;

			Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
			Vector3 toTarget = target.ComponentCreatureModel.EyePosition - eyePos;
			float distance = toTarget.Length();
			if (distance < 0.1f) return;
			toTarget /= distance;
			Vector3 pos = m_componentBody.Position;
			float verticalAngle = (float)Math.Asin(Math.Clamp(toTarget.Y, -1f, 1f));
			float threshold = MathUtils.DegToRad(25f);
			if (verticalAngle > threshold)
			{
				// Objetivo por encima: puñetea hacia arriba y salta
				float headHeight = pos.Y + m_componentBody.BoxSize.Y;
				Vector3 headPos = new Vector3(pos.X, headHeight, pos.Z);
				TankPunchBlock(headPos + Vector3.UnitY * 0.2f);
				TankPunchBlock(headPos + Vector3.UnitY * 1.2f);
				if (m_componentLocomotion != null)
					m_componentLocomotion.JumpOrder = 1f;
			}
			else if (verticalAngle < -threshold)
			{
				// Objetivo por debajo: puñetea el suelo
				float feetY = pos.Y + 0.2f;
				TankPunchBlock(new Vector3(pos.X, feetY, pos.Z) - Vector3.UnitY * 0.5f);
				TankPunchBlock(new Vector3(pos.X, feetY, pos.Z) - Vector3.UnitY * 1.6f);
			}
			else
			{
				// Objetivo lateral: puñetea a la altura de pies y cabeza
				Vector3 horizDir = new Vector3(toTarget.X, 0f, toTarget.Z);
				if (horizDir.LengthSquared() > 0.001f)
				{
					horizDir = Vector3.Normalize(horizDir);
					float feetY = pos.Y + 0.2f;
					float headY = pos.Y + m_componentBody.StanceBoxSize.Y - 0.2f;
					TankPunchBlock(new Vector3(pos.X, feetY, pos.Z) + horizDir * 0.6f);
					TankPunchBlock(new Vector3(pos.X, headY, pos.Z) + horizDir * 0.6f);
				}
			}
			// Animación de golpe (reutiliza el sistema de puño del modelo)
			m_componentCreature.ComponentCreatureModel.AttackOrder = true;
		}

		// Rompe solo bloques rompibles (misma regla que el chase): los indestructibles
		// (resistencia de explosión máxima, p. ej. bedrock) sobreviven al Tank.
		private void TankPunchBlock(Vector3 worldPos)
		{
			if (m_subsystemTerrain == null) return;
			int x = Terrain.ToCell(worldPos.X);
			int y = Terrain.ToCell(worldPos.Y);
			int z = Terrain.ToCell(worldPos.Z);
			if (!m_subsystemTerrain.Terrain.IsCellValid(x, y, z)) return;
			int value = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
			if (value == 0) return;
			int contents = Terrain.ExtractContents(value);
			Block block = BlocksManager.Blocks[contents];
			if (block.GetExplosionResilience(value) < float.MaxValue && block.IsCollidable_(value) && block.DigResilience >= 0f)
			{
				m_subsystemTerrain.DestroyCell(0, x, y, z, 0, false, false);
				PlayBlockBreakSound(value, x, y, z);
			}
		}

		private void PlayBlockBreakSound(int value, int x, int y, int z)
		{
			if (m_subsystemSoundMaterials != null)
				m_subsystemSoundMaterials.PlayImpactSound(value, new Vector3((float)x, (float)y, (float)z), 1f);
		}

		// ---------- Tank: frustración e ira ----------

		// Medidor 0..100: crece si el Tank no progresa (atascado o sin cerrar distancia),
		// si arde o si le pegan sin poder responder. A 100 estalla en IRA: recargas casi
		// nulas, rocas más rápidas, sprints de acoso. Es la respuesta al "kiteo" clásico.
		private void UpdateFrustration(float dt, ComponentCreature target)
		{
			if (m_rageTimer > 0f)
			{
				m_frustration = MathUtils.Max(m_frustration - dt * 8f, 20f);
				return;
			}

			if (target != null && m_tankPhase != TankPhase.None)
			{
				m_frustrationProbeTimer += dt;
				if (m_frustrationProbeTimer >= 3f)
				{
					m_frustrationProbeTimer = 0f;
					Vector3 pos = m_componentBody.Position;
					float moved = Vector3.Distance(pos, m_frustrationLastPosition);
					m_frustrationLastPosition = pos;
					float targetDist = Vector3.Distance(pos, target.ComponentBody.Position);
					if (targetDist > 5f && moved < 0.8f)
						m_frustration += 25f;   // Bloqueado: se frustra rápido
					else if (targetDist > 5f && moved < 1.8f)
						m_frustration += 10f;
					else
						m_frustration = MathUtils.Max(m_frustration - 15f, 0f);
				}
				if (m_componentPathfinding != null && m_componentPathfinding.IsStuck)
					m_frustration += dt * 12f;
				// Un Tank ardiendo se vuelve loco antes (guiño a L4D)
				if (m_componentOnFire != null && m_componentOnFire.IsOnFire)
					m_frustration += dt * 8f;
			}
			else
			{
				m_frustration = MathUtils.Max(m_frustration - dt * 4f, 0f);
			}

			m_frustration = MathUtils.Clamp(m_frustration, 0f, 100f);
			if (m_frustration >= 100f)
				StartRage();
		}

		private void StartRage()
		{
			if (m_rageTimer > 0f) return;
			m_rageTimer = RageDuration;
			m_rockCooldown = MathUtils.Min(m_rockCooldown, 0.5f);
			m_frustration = 100f;
			m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
			if (m_subsystemNoise != null)
				m_subsystemNoise.MakeNoise(m_componentBody, 0.8f, 20f);
		}

		// Durante la ira, si el objetivo sigue lejos, el Tank pega sprints de acoso
		private void UpdateRageSprint(float dt, ComponentCreature target)
		{
			if (m_rageTimer <= 0f || target == null || m_componentBody == null) return;
			if (m_tankPhase != TankPhase.Combat) return;
			m_rageSprintTimer += dt;
			if (m_rageSprintTimer < 0.6f) return;
			m_rageSprintTimer = 0f;
			Vector3 dir = target.ComponentBody.Position - m_componentBody.Position;
			dir.Y = 0f;
			if (dir.LengthSquared() > 36f)
				m_componentBody.ApplyImpulse(Vector3.Normalize(dir) * 4.5f);
		}

		// ---------- Tank: cambio de objetivo inteligente ----------

		// Si alguien le pega desde mucho más cerca que su objetivo actual, el Tank gira
		// su atención hacia él (reutilizando la API Attack del chase behavior activo).
		private void OnTankInjured(Injury injury)
		{
			if (AbilityType != SpecialInfectedType.Tank) return;
			if (injury == null || injury.Attacker == null) return;
			ComponentCreature attacker = injury.Attacker;
			if (attacker == m_componentCreature || attacker.ComponentBody == null) return;
			if (attacker.ComponentHealth == null || attacker.ComponentHealth.Health <= 0f) return;

			// Le pegan sin poder responder: más frustración
			m_frustration = MathUtils.Min(m_frustration + 6f, 100f);

			ComponentCreature current = GetTarget();
			if (current == null || current == attacker) return;
			if (current.ComponentHealth == null || current.ComponentHealth.Health <= 0f)
			{
				RedirectChase(attacker);
				return;
			}
			if (m_retargetCooldown > 0f) return;
			float dAtt = Vector3.Distance(m_componentBody.Position, attacker.ComponentBody.Position);
			float dCur = Vector3.Distance(m_componentBody.Position, current.ComponentBody.Position);
			if (dAtt < dCur * 0.6f)
			{
				RedirectChase(attacker);
				m_retargetCooldown = 5f;
			}
		}

		private void RedirectChase(ComponentCreature target)
		{
			if (target == null) return;
			if (m_componentZombieChaseBehavior != null)
				m_componentZombieChaseBehavior.Attack(target, 40f, 60f, true);
			else if (m_componentNewChaseBehavior != null)
				m_componentNewChaseBehavior.Attack(target, 40f, 60f, true);
			else if (m_componentChaseBehavior != null)
				m_componentChaseBehavior.Attack(target, 40f, 60f, true);
		}

		// ---------- Tank: animaciones ----------

		// Conduce los ángulos de brazos CADA FRAME durante las fases especiales (misma
		// técnica que el lanzamiento original, pero sostenida, para convivir con el
		// suavizado por lerp de ComponentTankModel/ComponentHumanModel sin ser borrada).
		// Fuera de esas fases no se toca nada: el modelo corre con su propia animación.
		private void DriveTankAnimation()
		{
			ComponentHumanModel humanModel = (m_componentCreature.ComponentCreatureModel as ComponentHumanModel);
			if (humanModel == null) return;
			bool driving = false;
			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			switch (m_tankPhase)
			{
				case TankPhase.RockWindup:
					hand1 = new Vector2(4f, 3f);      // Pose original de armado del lanzamiento
					hand2 = new Vector2(4f, -5f);
					driving = true;
					break;
				case TankPhase.RockRelease:
					hand1 = new Vector2(-2.5f, 0f);    // Brazo lanzado hacia delante
					hand2 = new Vector2(-2.5f, 0f);
					driving = true;
					break;
				case TankPhase.SlamWindup:
					hand1 = new Vector2(5f, 4f);       // Ambos brazos en alto
					hand2 = new Vector2(5f, -4f);
					driving = true;
					break;
				case TankPhase.SlamImpact:
					hand1 = new Vector2(-3f, 0f);      // Puñetazo al suelo
					hand2 = new Vector2(-3f, 0f);
					driving = true;
					break;
				case TankPhase.ChargeWindup:
					hand1 = new Vector2(-1.2f, 2.5f);  // Brazos atrás, listo para embestir
					hand2 = new Vector2(-1.2f, -2.5f);
					driving = true;
					break;
			}
			if (driving)
			{
				humanModel.m_handAngles1 = hand1;
				humanModel.m_handAngles2 = hand2;
			}
			// Compatibilidad con el flag histórico de lanzamiento
			m_isLaunching = (m_tankPhase == TankPhase.RockWindup || m_tankPhase == TankPhase.RockRelease);
			if (m_isLaunching)
				m_launchAnimationTimer = m_tankPhaseTimer;
		}

		// ==================== Charger ====================
		// Estados: Idle / Windup / Charge / Pummel / Recover / Hit (garra original).

		// --- Despachador principal del Charger ---
		private void UpdateCharger(float dt)
		{
			// Muerte: liberarlo todo (víctima, velocidades, partículas, locomotion).
			if (m_componentHealth != null && m_componentHealth.Health <= 0f)
			{
				ReleaseCharge();
				if (m_stateMachine.CurrentState != "Idle")
				{
					m_stateMachine.TransitionTo("Idle");
				}
				m_hasHit = false;
				return;
			}

			m_stateMachine.Update();

			// Restauración diferida del MaxSpeed de la víctima golpeada (mecanismo original).
			if (m_currentVictimBody != null && m_subsystemTime.GameTime - m_lastHitTime > 0.2)
			{
				RestoreVictimMaxSpeed();
			}

			if (m_componentBody == null)
			{
				return;
			}

			switch (m_stateMachine.CurrentState)
			{
				case "Windup":
					UpdateChargerWindup(dt);
					break;
				case "Charge":
					UpdateChargerCharge(dt);
					break;
				case "Pummel":
					UpdateChargerPummel(dt);
					break;
				case "Recover":
					UpdateChargerRecover();
					break;
				case "Hit":
					// Recuperación del golpe de garra (comportamiento original).
					if (m_hasHit && m_subsystemTime.GameTime - m_lastHitTime > 0)
					{
						m_stateMachine.TransitionTo("Idle");
						m_hasHit = false;
					}
					else if (!m_hasHit)
					{
						m_stateMachine.TransitionTo("Idle");
					}
					break;
				default:
					UpdateChargerIdle(dt);
					break;
			}
		}

		// --- Idle: garra original como respaldo + decisión de embestir ---
		private void UpdateChargerIdle(float dt)
		{
			// Auto-curación de vínculos padre/hijo huérfanos (p. ej. partidas guardadas en
			// mitad de un arrastre): ninguna criatura debe quedar colgando de nosotros.
			if (m_chargeVictimBody == null && m_componentBody.ChildBodies.Count > 0)
			{
				ComponentBody[] staleChildren = m_componentBody.ChildBodies.ToArray<ComponentBody>();
				foreach (ComponentBody child in staleChildren)
				{
					if (child != null && child.Entity != null && child.Entity.FindComponent<ComponentCreature>() != null)
					{
						child.ParentBody = null;
					}
				}
			}

			// Garra original (golpe cuerpo a cuerpo que lanza por los aires).
			DoChargerSwipe();
			if (m_stateMachine.CurrentState != "Idle")
			{
				return;
			}

			// Decisión de embestir.
			if (m_componentLocomotion == null || m_subsystemTime.GameTime < m_nextChargeTime)
			{
				return;
			}
			ComponentCreature target = GetTarget();
			if (target == null || target.ComponentBody == null)
			{
				return;
			}
			if (target.ComponentHealth != null && target.ComponentHealth.Health <= 0f)
			{
				return;
			}
			Vector3 toTarget = target.ComponentBody.Position - m_componentBody.Position;
			toTarget.Y = 0f;
			float distance = toTarget.Length();
			if (distance < ChargerMinRange || distance > ChargerMaxRange)
			{
				return;
			}
			if (!HasLineOfSightToTarget(m_componentBody.BoundingBox.Center(), target.ComponentBody.BoundingBox.Center()))
			{
				return;
			}
			if (m_random.Float(0f, 1f) > Probability)
			{
				// Oportunidad desaprovechada: reintento pronto.
				m_nextChargeTime = m_subsystemTime.GameTime + 1.0;
				return;
			}
			BeginChargerWindup(target);
		}

		// --- Windup: telegrafía (planta los pies y apunta) ---
		private void UpdateChargerWindup(float dt)
		{
			// Frenar en seco mientras acumula fuerza.
			Vector3 v = m_componentBody.Velocity;
			float damp = 1f - MathUtils.Min(8f * dt, 0.9f);
			m_componentBody.Velocity = new Vector3(v.X * damp, v.Y, v.Z * damp);

			// Apuntar al objetivo: cuerpo (rumbo del dash) + MODELO (cara visible).
			// Sin el LookAtOrder el modelo sigue mirando hacia donde el chase behavior
			// lo dejó, y el Charger aparece "mirando al aire" durante la telegrafía.
			if (m_chargeAimTarget != null
				&& m_chargeAimTarget.ComponentBody != null
				&& m_chargeAimTarget.ComponentCreatureModel != null
				&& m_componentCreature.ComponentCreatureModel != null)
			{
				m_componentCreature.ComponentCreatureModel.LookAtOrder =
					new Vector3?(m_chargeAimTarget.ComponentCreatureModel.EyePosition);
			}

			// Girar el cuerpo hacia el objetivo (rumbo fijo del dash que empieza).
			TrackChargerRotation(dt);

			if (m_subsystemTime.GameTime < m_windupEndTime)
			{
				return;
			}
			LaunchCharge();
		}

		// --- Charge: la embestida. Dirección fija, sin giros (identidad L4D2) ---
		private void UpdateChargerCharge(float dt)
		{
			double now = m_subsystemTime.GameTime;

			// Mantener la supresión de locomotion y el rumbo bloqueado.
			if (m_componentLocomotion != null)
			{
				m_componentLocomotion.DisableInputMovement = true;
			}
			// -Z local = m_chargeDirection => el modelo mira hacia donde corre,
			// la víctima queda delante y el empuje final sale hacia adelante.
			float yaw = MathF.Atan2(-m_chargeDirection.X, -m_chargeDirection.Z);
			m_componentBody.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);

			// Si ya tenemos víctima colgada, el modelo la enfoca a ella (que cuelga justo
			// delante de nuestra cara), reforzando la sensación de "la llevo yo".
			if (m_chargeVictim != null
				&& m_chargeVictim.ComponentCreatureModel != null
				&& m_componentCreature.ComponentCreatureModel != null)
			{
				m_componentCreature.ComponentCreatureModel.LookAtOrder =
					new Vector3?(m_chargeVictim.ComponentCreatureModel.EyePosition);
			}

			// ¿La víctima murió o se fue en brazos? Soltarla y seguir la embestida.
			if (m_chargeVictim != null || m_chargeVictimBody != null)
			{
				bool attached = m_chargeVictimBody != null && m_chargeVictimBody.ParentBody == m_componentBody;
				ComponentHealth victimHealth = (m_chargeVictim != null) ? m_chargeVictim.ComponentHealth : null;
				if (!attached || (victimHealth != null && victimHealth.Health <= 0f))
				{
					if (attached)
					{
						m_chargeVictimBody.ParentBody = null;
						SpawnChargerBurst(m_chargeVictimBody.Position, Vector3.Zero, 8, 4f, new Color(130, 60, 45), 0.3f);
					}
					ClearChargeVictim();
				}
			}

			// Failsafos: distancia o duración máximas de carrera.
			Vector3 traveled = m_componentBody.Position - m_chargeStartPosition;
			traveled.Y = 0f;
			if (traveled.Length() >= ChargeMaxDistance || now - m_chargeStartTime >= (double)ChargeMaxDuration)
			{
				EndChargeOutOfRun();
				return;
			}

			// Contactos: agarrar a la primera víctima válida, arrollar al resto.
			if (ScanChargeContacts())
			{
				// Acabamos de agarrar: reasignar velocidad y seguir arrastrando.
				Vector3 vg = m_componentBody.Velocity;
				m_componentBody.Velocity = new Vector3(m_chargeDirection.X * ChargeSpeed, vg.Y, m_chargeDirection.Z * ChargeSpeed);
				UpdateChargerDustTrail();
				return;
			}

			// Detección de muro: la física anula el eje de avance (leer ANTES de reasignar).
			Vector3 vel = m_componentBody.Velocity;
			float forwardSpeed = vel.X * m_chargeDirection.X + vel.Z * m_chargeDirection.Z;
			if (now - m_chargeStartTime > 0.12 && forwardSpeed < ChargeSpeed * 0.4f)
			{
				EndChargeAtWall();
				return;
			}

			// Velocidad constante de embestida (la gravedad sigue actuando en Y).
			m_componentBody.Velocity = new Vector3(m_chargeDirection.X * ChargeSpeed, vel.Y, m_chargeDirection.Z * ChargeSpeed);
			UpdateChargerDustTrail();
		}

		// --- Pummel: la víctima queda clavada delante y recibe golpes repetidos ---
		private void UpdateChargerPummel(float dt)
		{
			double now = m_subsystemTime.GameTime;

			if (m_componentLocomotion != null)
			{
				m_componentLocomotion.DisableInputMovement = true;
			}
			// Clavar los pies mientras machaca.
			Vector3 v = m_componentBody.Velocity;
			m_componentBody.Velocity = new Vector3(v.X * 0.5f, v.Y, v.Z * 0.5f);
			float yaw = MathF.Atan2(-m_chargeDirection.X, -m_chargeDirection.Z);
			m_componentBody.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);

			// El modelo mantiene el contacto visual con la víctima durante todo el machaqueo.
			if (m_chargeVictim != null
				&& m_chargeVictim.ComponentCreatureModel != null
				&& m_componentCreature.ComponentCreatureModel != null)
			{
				m_componentCreature.ComponentCreatureModel.LookAtOrder =
					new Vector3?(m_chargeVictim.ComponentCreatureModel.EyePosition);
			}

			// ¿La víctima se escapó o murió?
			if (m_chargeVictim == null || m_chargeVictimBody == null || m_chargeVictimBody.ParentBody != m_componentBody)
			{
				FinishPummel();
				return;
			}
			ComponentHealth victimHealth = m_chargeVictim.ComponentHealth;
			if (victimHealth != null && victimHealth.Health <= 0f)
			{
				FinishPummel();
				return;
			}

			if (now < m_nextPummelTime)
			{
				return;
			}

			// ¡Golpe!
			m_pummelHits++;
			m_nextPummelTime = now + PummelInterval;
			Vector3 hitDirection = Vector3.Normalize(new Vector3(m_random.Float(-0.2f, 0.2f), -1f, m_random.Float(-0.2f, 0.2f)));
			Vector3 hitPoint = m_chargeVictimBody.Position;

			// Daño garantizado. No dependemos de m_miner.Hit porque:
			//   1) Puede fallar si el Charger lleva un item con melee power bajo.
			//   2) Puede fallar silenciosamente cuando el victimBody es un ChildBody.
			//   3) Su daño depende de AttackResilience de forma impredecible (5 % vs 100 %).
			//
			// CORREGIDO (bug de la muerte instantánea): antes el monto se MULTIPLICABA por
			// el AttackResilience de la víctima para "compensar" una división que
			// ComponentHealth.Injure nunca hace (esa división la hace
			// Attackment.ProcessAttackment en los ataques melee del juego base). Con
			// resistencias medias o altas el primer machacón se llevaba varias vidas enteras
			// de golpe (p. ej. resistencia 20 => 0.45 * 20 = 9x la vida total).
			//
			// perHitFraction se calcula para que los PummelMaxHits golpes dejen a la víctima
			// con ~5 % de vida (se auto-ajusta a la dificultad, que modifica PummelMaxHits;
			// en L4D2 el pummel no suelta hasta que te rescatan o mueres). El monto pasa por
			// InjureChargerGrabVictim, que lo amortigua con el AttackResilience: con la
			// resistencia de referencia los N golpes dejan ~5 % de vida; con el doble de
			// resistencia la víctima sobrevive con holgura, y NINGÚN golpe puede quitar más
			// del 75 % de la vida de una sola vez.
			if (victimHealth != null && victimHealth.Health > 0f)
			{
				float n = MathUtils.Max(PummelMaxHits, 1);
				float perHitFraction = 1f - (float)Math.Pow(0.05, 1.0 / n);
				InjureChargerGrabVictim(victimHealth, victimHealth.Health * perHitFraction,
					string.Format(LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 3), m_componentCreature?.DisplayName));
			}

			if (m_miner != null)
			{
				m_miner.Hit(m_chargeVictimBody, hitPoint, hitDirection);
			}

			// Animación de brazo alternante (mismo patrón del Tank) + FX por golpe.
			bool alternate = (m_pummelHits % 2) == 0;
			if (alternate)
			{
				SetChargerHandAngles(Vector2.Zero, Vector2.Zero);
			}
			else
			{
				SetChargerHandAngles(new Vector2(4f, 3f), new Vector2(4f, -5f));
			}
			SpawnChargerBurst(hitPoint, Vector3.Zero, 10, 4.5f, new Color(140, 50, 40), 0.32f);
			PlayChargerSound(alternate ? 0.5f : 0.45f, 8f);
			m_chargeVictimBody.ApplyShaking(1.2f);
			m_lastHitTime = now;

			if (m_pummelHits >= PummelMaxHits)
			{
				FinishPummel();
			}
		}

		// ==================== Charger: daño del agarre (modelo corregido) ====================
		// ComponentHealth.Injure resta el monto DIRECTO de la vida normalizada (0..1): no
		// divide entre AttackResilience (esa división la hace Attackment.ProcessAttackment
		// en los ataques melee del juego base, ver ComponentMiner.DoMeleeHit). El agarre del
		// Charger no pasa por Attackment, así que aquí el AttackResilience se aplica a mano:
		//
		//   vidaQueQuita = dañoBase * Clamp(ChargerResilienceReference / AttackResilience, 0.25, 2)
		//
		// dañoBase se expresa como fracción de vida al estilo L4D2 (10 de 100 = 0.10). Con
		// la resistencia de referencia la víctima recibe el daño tal cual; el doble de
		// resistente, la mitad; la mitad de resistente, el doble. Los topes evitan tanto
		// "no hace nada" como "mata de un golpe", y además UN solo golpe del agarre jamás
		// puede quitar más del 75 % de la vida: el agarre mata por acumulación, como el
		// pummel de L4D2 (15 por machacón hasta que te rescaten o mueras).
		private const float ChargerGrabMaxHitFraction = 0.75f; // tope de vida que puede quitar UN golpe del agarre.

		private float ChargerResilienceRatio(ComponentHealth victimHealth)
		{
			if (victimHealth == null) return 1f;
			float resilience = MathUtils.Max(victimHealth.AttackResilience, 1f);
			return MathUtils.Clamp(ChargerResilienceReference / resilience, 0.25f, 2f);
		}

		private void InjureChargerGrabVictim(ComponentHealth victimHealth, float healthFraction, string cause)
		{
			if (victimHealth == null || victimHealth.Health <= 0f || healthFraction <= 0f) return;
			float amount = MathUtils.Min(healthFraction * ChargerResilienceRatio(victimHealth), ChargerGrabMaxHitFraction);
			if (amount <= 0f) return;
			victimHealth.Injure(amount, m_componentCreature, false, cause);
		}

		// L4D2: al estrellarse contra un obstáculo, los testigos cercanos reciben 2 de 100
		// de daño, un empujón y un tropiezo breve ("stumble"). No afecta a la víctima
		// colgada (esa tiene su propio slam) ni a aliados de la misma facción.
		private void ChargerCrashStumble()
		{
			if (m_subsystemBodies == null || m_componentBody == null) return;
			Vector3 center = m_componentBody.Position;
			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == null || body == m_componentBody || body.Entity == null || body.Entity == base.Entity) continue;
				if (body == m_chargeVictimBody) continue;
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (creature != null && (Convert.ToInt32(creature.Category) & Convert.ToInt32(m_componentCreature.Category)) != 0) continue;
				float dist = Vector3.Distance(center, body.Position);
				if (dist > 2.5f || dist < 0.001f) continue;
				Vector3 dir = (body.Position - center) / dist;
				dir.Y += 0.45f;
				if (dir.LengthSquared() > 0.001f) dir = Vector3.Normalize(dir);
				body.ApplyImpulse(dir * 8f);
				if (creature != null && creature.ComponentLocomotion != null)
					creature.ComponentLocomotion.StunTime = MathUtils.Max(creature.ComponentLocomotion.StunTime, 0.5f);
				ComponentHealth health = (creature != null) ? creature.ComponentHealth : body.Entity.FindComponent<ComponentHealth>();
				if (health != null && health.Health > 0f)
					InjureChargerGrabVictim(health, 0.02f,
						string.Format(LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 2), m_componentCreature?.DisplayName));
			}
		}

		// --- Recover: aturdido y vulnerable tras fallar (o agotarse) ---
		private void UpdateChargerRecover()
		{
			if (m_subsystemTime.GameTime < m_recoverEndTime)
			{
				return;
			}
			if (m_componentLocomotion == null || m_componentLocomotion.StunTime <= 0f)
			{
				m_stateMachine.TransitionTo("Idle");
			}
		}

		// --- Transición a Windup ---
		private void BeginChargerWindup(ComponentCreature target)
		{
			m_stateMachine.TransitionTo("Windup");
			m_chargeAimTarget = target;
			m_windupEndTime = m_subsystemTime.GameTime + WindupTime;
			StopAttackBehaviors();

			// Brazo recogido (mismo patrón de animación que el Tank).
			SetChargerHandAngles(new Vector2(4f, 3f), new Vector2(4f, -5f));

			// Fijar la mirada en el objetivo desde el inicio del Windup.
			if (m_componentCreature.ComponentCreatureModel != null && target.ComponentCreatureModel != null)
			{
				// Fijar el LookAt ya en el mismo frame en que empieza la telegrafía,
				// para que el giro de la cabeza sea instantáneo (el cuerpo termina de girar
				// durante el Windup).
				m_componentCreature.ComponentCreatureModel.LookAtOrder =
					new Vector3?(target.ComponentCreatureModel.EyePosition);
			}

			// Polvo al plantar los pies + gruñido grave.
			SpawnChargerBurst(m_componentBody.Position, Vector3.Zero, 14, 3.5f, new Color(100, 95, 85), 0.35f);
			PlayChargerSound(0.55f, 6f);
		}

		// --- Girar suavemente hacia el objetivo durante el windup ---
		private void TrackChargerRotation(float dt)
		{
			if (m_chargeAimTarget == null || m_chargeAimTarget.ComponentBody == null)
			{
				return;
			}
			Vector3 delta = m_chargeAimTarget.ComponentBody.Position - m_componentBody.Position;
			delta.Y = 0f;
			if (delta.LengthSquared() < 0.01f)
			{
				return;
			}
			// El frente visual del modelo es -Z local: usamos (-dx, -dz) para que
			// "mire" al objetivo durante la telegrafía.
			float desiredYaw = MathF.Atan2(-delta.X, -delta.Z);
			Quaternion rotation = m_componentBody.Rotation;
			float currentYaw = MathF.Atan2(2f * rotation.Y * rotation.W - 2f * rotation.X * rotation.Z, 1f - 2f * rotation.Y * rotation.Y - 2f * rotation.Z * rotation.Z);
			float deltaYaw = (float)MathUtils.Remainder((double)(desiredYaw - currentYaw), 6.2831853071795862);
			// 8 rad/s ≈ 458°/s: en los 0.7 s de Windup gira hasta 320°, suficiente incluso
			// si el objetivo está detrás. Con 4 rad/s solo alcanzaba ~160° y no terminaba.
			float maxStep = 8f * dt;
			float step = MathUtils.Clamp(deltaYaw, -maxStep, maxStep);
			m_componentBody.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, currentYaw + step);
		}

		// --- Lanzamiento de la embestida: dirección FIJA, sin giros ---
		private void LaunchCharge()
		{
			Vector3 direction = Vector3.UnitZ;
			if (m_chargeAimTarget != null && m_chargeAimTarget.ComponentBody != null)
			{
				Vector3 delta = m_chargeAimTarget.ComponentBody.Position - m_componentBody.Position;
				delta.Y = 0f;
				if (delta.LengthSquared() > 0.01f)
				{
					direction = Vector3.Normalize(delta);
				}
			}
			else
			{
				Vector3 forward = m_componentBody.Matrix.Forward;
				forward.Y = 0f;
				if (forward.LengthSquared() > 0.01f)
				{
					direction = Vector3.Normalize(forward);
				}
			}
			m_chargeDirection = direction;
			m_chargeAimTarget = null;
			ClearChargeVictim();
			m_chargeStartPosition = m_componentBody.Position;
			m_chargeStartTime = m_subsystemTime.GameTime;
			m_shovedBodies.Clear();
			if (m_componentLocomotion != null)
			{
				// La embestida toma el control directo del cuerpo (mecanismo root-motion del mod).
				m_chargeHadInputDisabled = m_componentLocomotion.DisableInputMovement;
				m_chargeTookControl = true;
				m_componentLocomotion.DisableInputMovement = true;
			}
			m_stateMachine.TransitionTo("Charge");
			StopAttackBehaviors();
			// Salida: chorro de polvo hacia atrás + rugido.
			SpawnChargerBurst(m_componentBody.Position - direction * 0.5f, -direction, 18, 6f, new Color(120, 105, 90), 0.4f);
			StartChargerDustTrail();
			PlayChargerSound(0.8f, 8f);
		}

		// --- Contactos: atrapa enemigos, arrolla aliados (una vez por cuerpo) ---
		private bool ScanChargeContacts()
		{
			Vector3 position = m_componentBody.Position;
			Vector3 myCenter = m_componentBody.BoundingBox.Center();
			m_chargerFoundBodies.Clear();
			m_subsystemBodies.FindBodiesAroundPoint(new Vector2(position.X, position.Z), CaptureRadius + 1.5f, m_chargerFoundBodies);
			for (int i = 0; i < m_chargerFoundBodies.Count; i++)
			{
				ComponentBody body = m_chargerFoundBodies.Array[i];
				if (body == null || body == m_componentBody || body.Entity == null || body.Entity == base.Entity)
				{
					continue;
				}
				if (body.ParentBody != null)
				{
					continue; // ya la lleva otro (o es hijo nuestro)
				}
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (creature == null)
				{
					continue;
				}
				ComponentHealth health = creature.ComponentHealth;
				if (health != null && health.Health <= 0f)
				{
					continue;
				}
				Vector3 center = body.BoundingBox.Center();
				Vector3 delta = center - myCenter;
				float distance = delta.Length();
				if (distance > CaptureRadius || distance < 0.001f)
				{
					continue;
				}
				if (Vector3.Dot(delta, m_chargeDirection) / distance < 0.35f)
				{
					continue; // fuera del cono frontal de agarre
				}
				if ((Convert.ToInt32(creature.Category) & Convert.ToInt32(m_componentCreature.Category)) != 0)
				{
					// Misma facción: lo arrolla con un empujón (una vez por embestida).
					if (m_shovedBodies.Add(body))
					{
						body.ApplyImpulse(m_chargeDirection * 7f + new Vector3(0f, 3f, 0f));
						SpawnChargerBurst(center, Vector3.Zero, 6, 4f, new Color(110, 100, 90), 0.3f);
					}
					continue;
				}
				// ¡Víctima válida: agarrada!
				GrabChargeVictim(creature);
				return true;
			}
			return false;
		}

		// --- Agarre: colgar la víctima de nuestro cuerpo (mecánica nativa ParentBody) ---
		private void GrabChargeVictim(ComponentCreature victim)
		{
			m_chargeVictim = victim;
			m_chargeVictimBody = victim.ComponentBody;
			StopVictimChaseBehaviors(victim);
			// Cuelga delante y algo elevada: la usamos como ariete vivo.
			m_chargeVictimBody.ParentBody = m_componentBody;
			// El ComponentHumanModel mira hacia su -Z local, así que el frente del Charger
			// es -Z en espacio local. El signo positivo dejaba a la víctima detrás.
			m_chargeVictimBody.ParentBodyPositionOffset = new Vector3(0f, 0.6f, -1.1f);
			// La víctima cuelga DELANTE del Charger (−Z local). Con rotación identidad hereda
			// la orientación del Charger y por tanto mira hacia donde corre (lejos de él).
			// Girándola 180° alrededor de Y, su cara apunta al Charger: la cámara del jugador
			// agarrado queda mirando directamente a los ojos del Charger, como en L4D2.
			m_chargeVictimBody.ParentBodyRotationOffset =
				Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathUtils.PI);
			SpawnChargerBurst(m_chargeVictimBody.Position, Vector3.Zero, 10, 4f, new Color(120, 80, 55), 0.35f);
			PlayChargerSound(1.2f, 6f);

			if (m_componentCreature.ComponentCreatureModel != null && victim.ComponentCreatureModel != null)
			{
				m_componentCreature.ComponentCreatureModel.LookAtOrder =
					new Vector3?(victim.ComponentCreatureModel.EyePosition);
			}
		}

		// --- Fin de embestida contra un muro ---
		private void EndChargeAtWall()
		{
			StopChargerDustTrail();
			m_componentBody.ApplyShaking(2f);
			// L4D2: el choque contra el obstáculo también aturde y empuja a los testigos
			// cercanos (2 de 100 de daño + tropiezo en el juego original).
			ChargerCrashStumble();
			if (m_chargeVictim != null && m_chargeVictimBody != null && m_chargeVictimBody.ParentBody == m_componentBody)
			{
				// ¡Estrellar a la víctima contra el muro! (slam)
				// L4D2: 10 de 100 de vida en Fácil/Normal (15 en Avanzado/Versus, 20 en
				// Experto). CORREGIDO: antes era un Injure(ChargerSlamDamage=30) directo
				// sobre la vida normalizada (0..1) — 30 vidas enteras — y la víctima moría
				// en el acto aunque su AttackResilience fuera altísimo, porque Injure no
				// divide entre AttackResilience. Ahora es fracción de vida amortiguada por
				// la resistencia (InjureChargerGrabVictim) y con tope por golpe.
				ComponentHealth victimHealth = m_chargeVictim.ComponentHealth;
				if (victimHealth != null)
				{
					InjureChargerGrabVictim(victimHealth, ChargerSlamDamage,
						string.Format(LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 2), m_componentCreature?.DisplayName));
				}
				if (m_chargeVictim.ComponentLocomotion != null)
				{
					m_chargeVictim.ComponentLocomotion.StunTime = 1.5f;
				}
				m_chargeVictimBody.ApplyShaking(1.5f);
				Vector3 impactPoint = m_componentBody.Position + m_chargeDirection * 0.8f + new Vector3(0f, 0.8f, 0f);
				SpawnChargerBurst(impactPoint, -m_chargeDirection, 24, 7f, new Color(150, 55, 40), 0.45f);
				SpawnChargerBurst(impactPoint, Vector3.Zero, 12, 5f, new Color(110, 100, 90), 0.4f);
				PlayChargerSound(0.4f, 10f);
				BeginPummel();
			}
			else
			{
				// Falló: se estrelló sin víctima -> aturdido y vulnerable (L4D2 puro).
				m_componentBody.Velocity = new Vector3(-m_chargeDirection.X * 3f, 2.5f, -m_chargeDirection.Z * 3f);
				Vector3 wallPoint = m_componentBody.Position + m_chargeDirection * 0.6f + new Vector3(0f, 0.8f, 0f);
				SpawnChargerBurst(wallPoint, -m_chargeDirection, 22, 7f, new Color(110, 100, 90), 0.5f);
				PlayChargerSound(0.35f, 10f);
				BeginRecover(RecoverDuration);
			}
		}

		// --- Fin de embestida por distancia o duración máxima ---
		private void EndChargeOutOfRun()
		{
			StopChargerDustTrail();
			if (m_chargeVictim != null && m_chargeVictimBody != null && m_chargeVictimBody.ParentBody == m_componentBody)
			{
				// L4D2: el superviviente agarrado come el daño del impacto aunque la
				// embestida termine en seco sin chocar contra nada ("regardless if they
				// crash into an obstacle or not", wiki del Charger). Aquí NO va el
				// tropiezo en área de ChargerCrashStumble: eso solo pasa al estrellarse
				// de verdad contra un obstáculo.
				ComponentHealth victimHealth = m_chargeVictim.ComponentHealth;
				if (victimHealth != null)
				{
					InjureChargerGrabVictim(victimHealth, ChargerSlamDamage,
						string.Format(LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 2), m_componentCreature?.DisplayName));
				}
				if (m_chargeVictim.ComponentLocomotion != null)
				{
					m_chargeVictim.ComponentLocomotion.StunTime = 1.5f;
				}
				m_chargeVictimBody.ApplyShaking(1.5f);
				// Sin muro: la suelta al suelo y la machaca ahí mismo.
				BeginPummel();
				return;
			}
			// Sin víctima: derrape y recuperación breve.
			Vector3 v = m_componentBody.Velocity;
			m_componentBody.Velocity = new Vector3(v.X * 0.25f, v.Y, v.Z * 0.25f);
			SpawnChargerBurst(m_componentBody.Position, Vector3.Zero, 12, 4f, new Color(120, 105, 90), 0.4f);
			PlayChargerSound(0.6f, 6f);
			BeginRecover(0.6f);
		}

		// --- Machaqueo: comienza la lluvia de golpes ---
		private void BeginPummel()
		{
			m_stateMachine.TransitionTo("Pummel");
			m_pummelHits = 0;
			m_nextPummelTime = m_subsystemTime.GameTime + 0.35f;

			if (m_chargeVictimBody != null)
			{
				// Fijarla baja, al frente (−Z local = cara del modelo),
				// lista para machacar.
				m_chargeVictimBody.ParentBodyPositionOffset =
					new Vector3(0f, 0.15f, -1f);
			}

			if (m_componentLocomotion != null)
			{
				m_componentLocomotion.DisableInputMovement = true;
			}

			StopAttackBehaviors();

			SetChargerHandAngles(
				new Vector2(4f, 3f),
				new Vector2(4f, -5f)
			);

			if (m_chargeVictimBody != null)
			{
				SpawnChargerBurst(
					m_chargeVictimBody.Position,
					Vector3.Zero,
					8,
					4f,
					new Color(140, 50, 40),
					0.3f
				);
			}
		}

		// --- Soltar a la víctima con un empujón final ---
		private void FinishPummel()
		{
			if (m_chargeVictim != null && m_chargeVictimBody != null && m_chargeVictimBody.ParentBody == m_componentBody)
			{
				m_chargeVictimBody.ParentBody = null;
				// Reutilizar el mecanismo original de MaxSpeed para el empujón.
				if (m_currentVictimBody != null && m_currentVictimBody != m_chargeVictimBody)
				{
					RestoreVictimMaxSpeed();
				}
				m_currentVictimBody = m_chargeVictimBody;
				m_originalMaxSpeed = m_chargeVictimBody.MaxSpeed;
				m_chargeVictimBody.MaxSpeed = 1e9f;
				m_chargeVictimBody.ApplyImpulse(new Vector3(m_chargeDirection.X * 6f, 5f, m_chargeDirection.Z * 6f));
				m_lastHitTime = m_subsystemTime.GameTime;
				if (m_chargeVictim.ComponentLocomotion != null)
				{
					m_chargeVictim.ComponentLocomotion.StunTime = 1f;
				}
				SpawnChargerBurst(m_chargeVictimBody.Position, Vector3.Zero, 12, 5f, new Color(130, 60, 45), 0.35f);
				PlayChargerSound(0.9f, 8f);
			}
			ClearChargeVictim();
			BeginRecover(0.8f);
		}

		// --- Recover: devuelve el control del cuerpo y aplica el aturdimiento ---
		private void BeginRecover(float duration)
		{
			// Limpiar la mirada bloqueada hacia la víctima.
			if (m_componentCreature.ComponentCreatureModel != null)
				m_componentCreature.ComponentCreatureModel.LookAtOrder = null;

			m_stateMachine.TransitionTo("Recover");
			m_recoverEndTime = m_subsystemTime.GameTime + duration;
			RestoreChargerControl();

			if (m_componentLocomotion != null)
			{
				m_componentLocomotion.StunTime = duration; // aturdido de verdad: ventana de vulnerabilidad
			}

			ClearChargerArmPose();

			double cooldownEnd = m_subsystemTime.GameTime + (double)(ChargerCooldown * m_random.Float(0.85f, 1.25f));
			m_nextChargeTime = Math.Max(m_nextChargeTime, cooldownEnd);
		}

		// --- Limpieza total (muerte, despawn, fin de carga): liberar víctima y restaurar todo ---
		private void ReleaseCharge()
		{
			if (m_chargeVictimBody != null && m_chargeVictimBody.ParentBody == m_componentBody)
			{
				m_chargeVictimBody.ParentBody = null;
			}
			ClearChargeVictim();
			m_chargeAimTarget = null;
			RestoreVictimMaxSpeed();
			RestoreChargerControl();
			StopChargerDustTrail();
			ClearChargerArmPose();
			m_shovedBodies.Clear();

			// Evita que un LookAtOrder residual haga que el modelo del Charger siga
			// mirando al cadáver / al jugador tras morir o despawn.
			if (m_componentCreature != null && m_componentCreature.ComponentCreatureModel != null)
				m_componentCreature.ComponentCreatureModel.LookAtOrder = null;
		}

		private void RestoreChargerControl()
		{
			if (m_chargeTookControl && m_componentLocomotion != null)
			{
				m_componentLocomotion.DisableInputMovement = m_chargeHadInputDisabled;
			}
			m_chargeTookControl = false;
		}

		private void ClearChargeVictim()
		{
			m_chargeVictim = null;
			m_chargeVictimBody = null;
		}

		// --- Garra original (se preserva íntegro: golpe que lanza por los aires) ---
		private void DoChargerSwipe()
		{
			if (m_miner == null) return;
			ComponentCreature victim = GetTarget();
			if (victim != null && victim.ComponentBody != null)
			{
				if (victim.ComponentHealth != null && victim.ComponentHealth.Health <= 0f)
					return;
				if (IsTargetInAttackRange(victim.ComponentBody))
				{
					if (m_random.Float(0f, 1f) <= Probability && m_subsystemTime.GameTime - m_lastHitTime > m_miner.HitInterval)
					{
						Vector3 attackerCenter = m_componentBody.BoundingBox.Center();
						Vector3 victimCenter = victim.ComponentBody.BoundingBox.Center();
						Vector3 toVictim = victimCenter - attackerCenter;
						Vector3 direction = (toVictim.LengthSquared() > 0.0001f) ? Vector3.Normalize(toVictim) : Vector3.UnitY;
						direction.Y = Math.Max(direction.Y, 0.5f);
						if (direction.LengthSquared() > 0.001f)
							direction = Vector3.Normalize(direction);

						Vector3 hitPoint = victim.ComponentBody.Position;
						StopAttackBehaviors();
						StopVictimChaseBehaviors(victim);

						if (m_currentVictimBody != null && m_currentVictimBody != victim.ComponentBody)
							RestoreVictimMaxSpeed();

						m_currentVictimBody = victim.ComponentBody;
						m_originalMaxSpeed = m_currentVictimBody.MaxSpeed;
						m_currentVictimBody.MaxSpeed = 1e9f;

						m_miner.Hit(victim.ComponentBody, hitPoint, direction);
						victim.ComponentBody.ApplyImpulse(direction * Force);

						m_lastHitTime = m_subsystemTime.GameTime;
						m_stateMachine.TransitionTo("Hit");
						m_hasHit = true;
					}
				}
			}
		}

		// --- Línea de visión por muestreo de celdas (solo al decidir, no por fotograma) ---
		private bool HasLineOfSightToTarget(Vector3 from, Vector3 to)
		{
			if (m_subsystemTerrain == null || m_subsystemTerrain.Terrain == null)
			{
				return true;
			}
			Vector3 delta = to - from;
			float distance = delta.Length();
			if (distance < 0.5f)
			{
				return true;
			}
			Vector3 direction = delta / distance;
			int steps = (int)(distance / 0.5f);
			for (int i = 1; i <= steps; i++)
			{
				Vector3 p = from + direction * (0.5f * (float)i);
				int x = Terrain.ToCell(p.X);
				int y = Terrain.ToCell(p.Y);
				int z = Terrain.ToCell(p.Z);
				int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
				int contents = Terrain.ExtractContents(cellValue);
				if (contents != 0 && BlocksManager.Blocks[contents].GetIsCollidable(m_componentBody, cellValue))
				{
					return false;
				}
			}
			return true;
		}

		// ==================== Charger: FX (solo familia Shapes/Shapeshift) ====================

		private void PlayChargerSound(float pitch, float range)
		{
			if (m_subsystemAudio == null || m_componentBody == null)
			{
				return;
			}
			m_subsystemAudio.PlaySound("Audio/Shapeshift", pitch, m_random.Float(-0.15f, 0.15f), m_componentBody.Position, range, true);
		}

		private void SpawnChargerBurst(Vector3 position, Vector3 direction, int count, float speed, Color color, float size)
		{
			if (m_subsystemParticles == null)
			{
				return;
			}
			ChargerImpactParticleSystem system = new ChargerImpactParticleSystem();
			system.EmitBurst(position, direction, count, speed, color, size);
			m_subsystemParticles.AddParticleSystem(system, false);
		}

		private void StartChargerDustTrail()
		{
			if (m_subsystemParticles == null)
			{
				return;
			}
			if (m_chargerDustSystem == null)
			{
				m_chargerDustSystem = new ChargerDustParticleSystem();
				m_subsystemParticles.AddParticleSystem(m_chargerDustSystem, false);
			}
			m_chargerDustSystem.Stopped = false;
			m_chargerDustSystem.Direction = new Vector3(-m_chargeDirection.X, 0f, -m_chargeDirection.Z);
			m_chargerDustSystem.BoundingBox = ChargerTrailBox();
		}

		private void UpdateChargerDustTrail()
		{
			if (m_chargerDustSystem != null)
			{
				m_chargerDustSystem.BoundingBox = ChargerTrailBox();
			}
		}

		private void StopChargerDustTrail()
		{
			if (m_chargerDustSystem != null)
			{
				m_chargerDustSystem.Stopped = true;
				m_chargerDustSystem = null; // el subsistema lo retira solo al apagarse las partículas
			}
		}

		private BoundingBox ChargerTrailBox()
		{
			BoundingBox box = m_componentBody.BoundingBox;
			return new BoundingBox(box.Min, new Vector3(box.Max.X, box.Min.Y + 0.4f, box.Max.Z));
		}

		private void SetChargerHandAngles(Vector2 angles1, Vector2 angles2)
		{
			ComponentHumanModel humanModel = (m_componentCreature != null) ? (m_componentCreature.ComponentCreatureModel as ComponentHumanModel) : null;
			if (humanModel != null)
			{
				humanModel.m_handAngles1 = angles1;
				humanModel.m_handAngles2 = angles2;
			}
		}

		private void ClearChargerArmPose()
		{
			SetChargerHandAngles(Vector2.Zero, Vector2.Zero);
		}

		// --- Ajuste y escalado por dificultad (mismo patrón que el Boomer) ---
		private void ClampChargerValues()
		{
			ChargeSpeed = MathUtils.Clamp(ChargeSpeed, 6f, 20f);
			ChargerMinRange = MathUtils.Clamp(ChargerMinRange, 2f, 16f);
			ChargerMaxRange = MathUtils.Clamp(ChargerMaxRange, ChargerMinRange + 4f, 60f);
			WindupTime = MathUtils.Clamp(WindupTime, 0.3f, 2f);
			ChargeMaxDistance = MathUtils.Clamp(ChargeMaxDistance, 10f, 120f);
			ChargeMaxDuration = MathUtils.Clamp(ChargeMaxDuration, 1f, 10f);
			CaptureRadius = MathUtils.Clamp(CaptureRadius, 0.8f, 3f);
			// Fracción de vida (antes 5..100 en "poder" absoluto: mataba de un solo golpe).
			// Plantillas XML viejas con valores absolutos (p. ej. 30) quedan acotadas aquí.
			ChargerSlamDamage = MathUtils.Clamp(ChargerSlamDamage, 0f, 0.35f);
			ChargerResilienceReference = MathUtils.Clamp(ChargerResilienceReference, 1f, 100f);
			PummelInterval = MathUtils.Clamp(PummelInterval, 0.3f, 2f);
			RecoverDuration = MathUtils.Clamp(RecoverDuration, 0.3f, 4f);
			ChargerCooldown = MathUtils.Clamp(ChargerCooldown, 2f, 60f);
			if (PummelMaxHits < 1)
			{
				PummelMaxHits = 1;
			}
			if (PummelMaxHits > 10)
			{
				PummelMaxHits = 10;
			}
		}

		// ==================== Boomer ====================
		private void UpdateBoomer()
		{
			if (m_componentHealth == null || m_componentBody == null) return;
			if (m_boomerExploded) return;
			CheckBoomerDeath();
		}

		private void CheckBoomerDeath()
		{
			if (m_componentHealth == null) return;

			bool isDead = (m_boomerLastHealth > 0 && m_componentHealth.Health <= 0 && !m_boomerExploded)
					   || (m_componentHealth.Health <= 0 && !m_boomerExploded);

			if (!PreventExplosion && isDead)
			{
				switch (m_boomerExplosionType)
				{
					case BoomerExplosionType.Normal: CreateNormalExplosion(); break;
					case BoomerExplosionType.Fire: CreateFireExplosion(); break;
					case BoomerExplosionType.Poison: CreatePoisonExplosion(); break;
					case BoomerExplosionType.Frozen: CreateFrozenExplosion(); break;
				}
			}

			m_boomerLastHealth = m_componentHealth.Health;
		}

		// ---------- Explosión Normal ----------
		public void CreateNormalExplosion()
		{
			if (m_boomerExploded || m_componentBody == null) return;
			m_boomerExploded = true;

			DifficultyMode difficulty = DifficultyMode.Normal;
			if (SubsystemGreenNightSky.Instance != null) difficulty = SubsystemGreenNightSky.Instance.DifficultyMode;

			float pressureMult = 1f, damageMult = 1f, forceMult = 1f, radiusMult = 1f;
			float lureRange = 15f;
			switch (difficulty)
			{
				case DifficultyMode.VeryEasy: pressureMult = 0.4f; damageMult = 0.3f; forceMult = 0.5f; radiusMult = 0.7f; lureRange = 5f; break;
				case DifficultyMode.Easy: pressureMult = 0.6f; damageMult = 0.5f; forceMult = 0.7f; radiusMult = 0.8f; lureRange = 10f; break;
				case DifficultyMode.Normal: pressureMult = 1.0f; damageMult = 1.0f; forceMult = 1.0f; radiusMult = 1.0f; lureRange = 15f; break;
				case DifficultyMode.Medium: pressureMult = 1.2f; damageMult = 1.3f; forceMult = 1.2f; radiusMult = 1.1f; lureRange = 22f; break;
				case DifficultyMode.Hard: pressureMult = 1.5f; damageMult = 1.6f; forceMult = 1.5f; radiusMult = 1.25f; lureRange = 35f; break;
				case DifficultyMode.Extreme: pressureMult = 2.0f; damageMult = 2.0f; forceMult = 2.0f; radiusMult = 1.5f; lureRange = 55f; break;
				case DifficultyMode.Impossible: pressureMult = 3.0f; damageMult = 3.0f; forceMult = 2.5f; radiusMult = 2.0f; lureRange = 100f; break;
			}

			float finalPressure = ExplosionPressure * pressureMult;
			float finalShockwaveDamage = ShockwaveDamage * damageMult;
			float finalShockwaveForce = ShockwaveForce * forceMult;
			float finalEntityRadius = EntityDamageRadius * radiusMult;
			float finalBlockRadius = BlockDamageRadius * radiusMult;

			Vector3 position = m_componentBody.Position;
			int x = (int)MathUtils.Floor(position.X);
			int y = (int)MathUtils.Floor(position.Y);
			int z = (int)MathUtils.Floor(position.Z);

			if (UseStandardExplosion && m_subsystemExplosions != null && finalPressure > 0)
			{
				m_subsystemExplosions.AddExplosion(x, y, z, finalPressure, IsIncendiary, false);
				CreateNormalScaledExplosion(x, y, z, finalPressure);
			}

			if (UseCustomShockwave)
			{
				if (finalShockwaveDamage > 0 && finalEntityRadius > 0)
					DamageNormalNearbyEntities(position, finalShockwaveDamage, finalShockwaveForce, finalEntityRadius);
				if (DestroyBlocks && finalBlockRadius > 0 && m_subsystemTerrain != null)
					DamageNormalNearbyBlocks(position, finalBlockRadius);
			}

			if (m_subsystemAttractNoise != null)
				m_subsystemAttractNoise.MakeLureNoise(position, 10f, lureRange);
		}

		public void CreateNormalScaledExplosion(int centerX, int centerY, int centerZ, float basePressure)
		{
			if (m_subsystemExplosions == null || ExplosionRadius <= 6f) return;
			int extraExplosions = (int)(ExplosionRadius / 4f);
			for (int i = 0; i < extraExplosions; i++)
			{
				float angle = (float)i * (MathUtils.PI * 2f / extraExplosions);
				float distance = MathUtils.Lerp(2f, ExplosionRadius * 0.7f, (float)i / extraExplosions);
				int offsetX = (int)(MathUtils.Cos(angle) * distance);
				int offsetZ = (int)(MathUtils.Sin(angle) * distance);
				float secondaryPressure = basePressure * MathUtils.Lerp(0.7f, 0.3f, distance / ExplosionRadius);
				if (secondaryPressure > 10f)
					m_subsystemExplosions.AddExplosion(centerX + offsetX, centerY, centerZ + offsetZ, secondaryPressure, IsIncendiary, false);
			}
		}

		public void DamageNormalNearbyEntities(Vector3 center, float damage, float force, float radius)
		{
			if (m_subsystemBodies == null || radius <= 0) return;
			float radiusSquared = radius * radius;
			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == m_componentBody || body.Entity == null) continue;
				Vector3 offset = body.Position - center;
				float distanceSquared = offset.LengthSquared();
				if (distanceSquared <= radiusSquared)
				{
					float distance = MathUtils.Sqrt(distanceSquared);
					float finalDamage = damage * (1f - (distance / radius));
					ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
					if (health != null && finalDamage > 1f)
						health.Injure(finalDamage, m_componentCreature, false, string.Format(LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 4), m_componentCreature?.DisplayName));
					if (force > 0 && body.Entity != base.Entity && distance > 0.1f)
					{
						Vector3 forceDirection = offset / distance;
						forceDirection.Y += 0.3f;
						body.ApplyImpulse(forceDirection * force * (1f - (distance / radius)));
					}
				}
			}
		}

		public void DamageNormalNearbyBlocks(Vector3 center, float radius)
		{
			if (m_subsystemTerrain == null || radius <= 0) return;
			int centerX = (int)center.X, centerY = (int)center.Y, centerZ = (int)center.Z, r = (int)MathUtils.Ceiling(radius);
			float radiusSquared = radius * radius;
			for (int dx = -r; dx <= r; dx++) for (int dy = -r; dy <= r; dy++) for (int dz = -r; dz <= r; dz++)
			{
				float distanceSquared = dx * dx + dy * dy + dz * dz;
				if (distanceSquared <= radiusSquared)
				{
					int x = centerX + dx, y = centerY + dy, z = centerZ + dz;
					int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
					if (cellValue != 0)
					{
						float destructionChance = 1f - (MathUtils.Sqrt(distanceSquared) / radius);
						if (destructionChance > 0.5f) m_subsystemTerrain.DestroyCell(0, x, y, z, 0, false, false);
						else if (destructionChance > 0.2f) m_subsystemTerrain.ChangeCell(x, y, z, 0, false);
					}
				}
			}
		}

		// ---------- Explosión Fuego ----------
		public void CreateFireExplosion()
		{
			if (m_boomerExploded || m_componentBody == null) return;
			m_boomerExploded = true;

			DifficultyMode difficulty = DifficultyMode.Normal;
			if (SubsystemGreenNightSky.Instance != null) difficulty = SubsystemGreenNightSky.Instance.DifficultyMode;

			float pressureMult = 1f, damageMult = 1f, forceMult = 1f, radiusMult = 1f;
			float fireChanceMult = 1f, fireDurationMult = 1f;
			float lureRange = 20f;
			switch (difficulty)
			{
				case DifficultyMode.VeryEasy: pressureMult = 0.4f; damageMult = 0.3f; forceMult = 0.5f; radiusMult = 0.7f; fireChanceMult = 0.5f; fireDurationMult = 0.6f; lureRange = 7f; break;
				case DifficultyMode.Easy: pressureMult = 0.6f; damageMult = 0.5f; forceMult = 0.7f; radiusMult = 0.8f; fireChanceMult = 0.7f; fireDurationMult = 0.8f; lureRange = 12f; break;
				case DifficultyMode.Normal: pressureMult = 1.0f; damageMult = 1.0f; forceMult = 1.0f; radiusMult = 1.0f; fireChanceMult = 1.0f; fireDurationMult = 1.0f; lureRange = 20f; break;
				case DifficultyMode.Medium: pressureMult = 1.2f; damageMult = 1.3f; forceMult = 1.2f; radiusMult = 1.1f; fireChanceMult = 1.2f; fireDurationMult = 1.2f; lureRange = 28f; break;
				case DifficultyMode.Hard: pressureMult = 1.5f; damageMult = 1.6f; forceMult = 1.5f; radiusMult = 1.25f; fireChanceMult = 1.5f; fireDurationMult = 1.4f; lureRange = 40f; break;
				case DifficultyMode.Extreme: pressureMult = 2.0f; damageMult = 2.0f; forceMult = 2.0f; radiusMult = 1.5f; fireChanceMult = 2.0f; fireDurationMult = 1.8f; lureRange = 60f; break;
				case DifficultyMode.Impossible: pressureMult = 3.0f; damageMult = 3.0f; forceMult = 2.5f; radiusMult = 2.0f; lureRange = 110f; break;
			}

			float finalPressure = ExplosionPressure * pressureMult;
			float finalDamage = ShockwaveDamage * damageMult;
			float finalForce = ShockwaveForce * forceMult;
			float finalEntityRadius = EntityDamageRadius * radiusMult;
			float finalBlockRadius = BlockDamageRadius * radiusMult;
			float finalFireChance = FireSpreadChance * fireChanceMult;
			float finalFireDuration = FireDuration * fireDurationMult;

			Vector3 position = m_componentBody.Position;
			int x = (int)MathUtils.Floor(position.X);
			int y = (int)MathUtils.Floor(position.Y);
			int z = (int)MathUtils.Floor(position.Z);

			if (UseStandardExplosion && m_subsystemExplosions != null && finalPressure > 0)
			{
				m_subsystemExplosions.AddExplosion(x, y, z, finalPressure, IsIncendiary, false);
				CreateFireScaledExplosion(x, y, z, finalPressure, IsIncendiary);
			}

			if (UseCustomShockwave)
			{
				if (finalDamage > 0 && finalEntityRadius > 0)
					DamageFireNearbyEntities(position, finalDamage, finalForce, finalEntityRadius);
				if (DestroyBlocks && finalBlockRadius > 0 && m_subsystemTerrain != null)
					DamageFireNearbyBlocks(position, finalBlockRadius);
			}

			if (IsIncendiary && m_subsystemFire != null)
				SpreadFire(position, finalFireChance, finalFireDuration);

			if (m_subsystemAttractNoise != null)
				m_subsystemAttractNoise.MakeLureNoise(position, 15f, lureRange);
		}

		public void CreateFireScaledExplosion(int centerX, int centerY, int centerZ, float basePressure, bool isIncendiary)
		{
			if (m_subsystemExplosions == null) return;
			if (ExplosionRadius > 6f)
			{
				int extraExplosions = (int)(ExplosionRadius / 4f);
				for (int i = 0; i < extraExplosions; i++)
				{
					float angle = (float)i * (MathUtils.PI * 2f / extraExplosions);
					float distance = MathUtils.Lerp(2f, ExplosionRadius * 0.7f, (float)i / extraExplosions);
					int offsetX = (int)(MathUtils.Cos(angle) * distance);
					int offsetZ = (int)(MathUtils.Sin(angle) * distance);
					float secondaryPressure = basePressure * MathUtils.Lerp(0.7f, 0.3f, distance / ExplosionRadius);
					if (secondaryPressure > 10f)
						m_subsystemExplosions.AddExplosion(centerX + offsetX, centerY, centerZ + offsetZ, secondaryPressure, isIncendiary, false);
				}
			}
		}

		public void DamageFireNearbyEntities(Vector3 center, float currentDamage, float currentForce, float radius)
		{
			if (m_subsystemBodies == null || radius <= 0) return;
			float radiusSquared = radius * radius;

			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == m_componentBody || body.Entity == null) continue;
				Vector3 offset = body.Position - center;
				float distanceSquared = offset.LengthSquared();
				if (distanceSquared <= radiusSquared)
				{
					float distance = MathUtils.Sqrt(distanceSquared);
					float damageMultiplier = 1f - (distance / radius);
					float damage = currentDamage * damageMultiplier;
					ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
					if (health != null && damage > 1f)
					{
						if (IsIncendiary) damage *= 1.3f;
						health.Injure(damage, m_componentCreature, false, string.Format(LanguageControl.Get("ComponentSpecialInfectedAbilityBehavior", 5), m_componentCreature?.DisplayName));
					}
					if (currentForce > 0 && body.Entity != base.Entity && distance > 0.1f)
					{
						Vector3 forceDirection = offset / distance;
						forceDirection.Y += 0.3f;
						float forceMultiplier = 1f - (distance / radius);
						body.ApplyImpulse(forceDirection * currentForce * forceMultiplier);
					}
				}
			}
		}

		public void DamageFireNearbyBlocks(Vector3 center, float radius)
		{
			if (m_subsystemTerrain == null || radius <= 0) return;
			int centerX = (int)center.X, centerY = (int)center.Y, centerZ = (int)center.Z;
			int r = (int)MathUtils.Ceiling(radius);
			float radiusSquared = radius * radius;

			for (int dx = -r; dx <= r; dx++)
				for (int dy = -r; dy <= r; dy++)
					for (int dz = -r; dz <= r; dz++)
					{
						float distanceSquared = dx * dx + dy * dy + dz * dz;
						if (distanceSquared <= radiusSquared)
						{
							int x = centerX + dx, y = centerY + dy, z = centerZ + dz;
							int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
							if (cellValue != 0)
							{
								float distance = MathUtils.Sqrt(distanceSquared);
								float destructionChance = 1f - (distance / radius);
								if (destructionChance > 0.5f)
									m_subsystemTerrain.DestroyCell(0, x, y, z, 0, false, false);
								else if (destructionChance > 0.2f)
									m_subsystemTerrain.ChangeCell(x, y, z, 0, false);
							}
						}
					}
		}

		public void SpreadFire(Vector3 center, float fireChance, float fireDur)
		{
			if (m_subsystemFire == null || m_subsystemTerrain == null || fireChance <= 0) return;
			int centerX = (int)center.X, centerY = (int)center.Y, centerZ = (int)center.Z;
			int fireRadius = (int)MathUtils.Ceiling(BlockDamageRadius * 1.2f);
			float radiusSquared = fireRadius * fireRadius;

			for (int dx = -fireRadius; dx <= fireRadius; dx++)
				for (int dy = -fireRadius; dy <= fireRadius; dy++)
					for (int dz = -fireRadius; dz <= fireRadius; dz++)
					{
						float distanceSquared = dx * dx + dy * dy + dz * dz;
						if (distanceSquared <= radiusSquared)
						{
							int x = centerX + dx, y = centerY + dy, z = centerZ + dz;
							if (!m_subsystemFire.IsCellOnFire(x, y, z))
							{
								float distance = MathUtils.Sqrt(distanceSquared);
								float chance = fireChance * (1f - (distance / fireRadius));
								if (m_random.Float(0f, 1f) < chance)
								{
									int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
									int blockId = Terrain.ExtractContents(cellValue);
									if (blockId != 0)
									{
										Block block = BlocksManager.Blocks[blockId];
										if (block.GetFireDuration(cellValue) > 0f)
											m_subsystemFire.SetCellOnFire(x, y, z, fireDur);
										else if (IsNextToAir(x, y, z))
											m_subsystemFire.SetCellOnFire(x, y + 1, z, fireDur * 0.5f);
									}
									else
									{
										m_subsystemFire.SetCellOnFire(x, y, z, fireDur);
									}
								}
							}
						}
					}
		}

		private bool IsNextToAir(int x, int y, int z)
		{
			if (m_subsystemTerrain == null) return false;
			return m_subsystemTerrain.Terrain.GetCellContents(x + 1, y, z) == 0 ||
				   m_subsystemTerrain.Terrain.GetCellContents(x - 1, y, z) == 0 ||
				   m_subsystemTerrain.Terrain.GetCellContents(x, y + 1, z) == 0 ||
				   m_subsystemTerrain.Terrain.GetCellContents(x, y - 1, z) == 0 ||
				   m_subsystemTerrain.Terrain.GetCellContents(x, y, z + 1) == 0 ||
				   m_subsystemTerrain.Terrain.GetCellContents(x, y, z - 1) == 0;
		}

		// ---------- Explosión Veneno ----------
		public void CreatePoisonExplosion()
		{
			if (m_boomerExploded || m_componentBody == null) return;
			m_boomerExploded = true;

			DifficultyMode difficulty = DifficultyMode.Normal;
			if (SubsystemGreenNightSky.Instance != null) difficulty = SubsystemGreenNightSky.Instance.DifficultyMode;

			float pressureMult = 1f, poisonIntensityMult = 1f, poisonRadiusMult = 1f;
			float lureRange = 25f;
			switch (difficulty)
			{
				case DifficultyMode.VeryEasy: pressureMult = 0.4f; poisonIntensityMult = 0.3f; poisonRadiusMult = 0.7f; lureRange = 8f; break;
				case DifficultyMode.Easy: pressureMult = 0.6f; poisonIntensityMult = 0.5f; poisonRadiusMult = 0.8f; lureRange = 15f; break;
				case DifficultyMode.Normal: pressureMult = 1.0f; poisonIntensityMult = 1.0f; poisonRadiusMult = 1.0f; lureRange = 25f; break;
				case DifficultyMode.Medium: pressureMult = 1.2f; poisonIntensityMult = 1.3f; poisonRadiusMult = 1.1f; lureRange = 35f; break;
				case DifficultyMode.Hard: pressureMult = 1.5f; poisonIntensityMult = 1.6f; poisonRadiusMult = 1.25f; lureRange = 45f; break;
				case DifficultyMode.Extreme: pressureMult = 2.0f; poisonIntensityMult = 2.0f; poisonRadiusMult = 1.5f; lureRange = 65f; break;
				case DifficultyMode.Impossible: pressureMult = 3.0f; poisonIntensityMult = 3.0f; poisonRadiusMult = 2.0f; lureRange = 120f; break;
			}

			float finalPressure = ExplosionPressure * pressureMult;
			float finalPoisonIntensity = PoisonIntensity * poisonIntensityMult;

			Vector3 position = m_componentBody.Position;
			int x = (int)MathUtils.Floor(position.X);
			int y = (int)MathUtils.Floor(position.Y);
			int z = (int)MathUtils.Floor(position.Z);

			if (m_subsystemPoisonExplosions != null)
			{
				m_subsystemPoisonExplosions.AddPoisonExplosion(x, y, z, finalPressure, finalPoisonIntensity, false);
			}
			else
			{
				CreatePoisonPressureEffect(position);
				float finalPoisonRadius = PoisonRadius * poisonRadiusMult;
				InfectNearbyEntities(position, finalPoisonIntensity, finalPoisonRadius);
			}

			if (m_subsystemAttractNoise != null)
				m_subsystemAttractNoise.MakeLureNoise(position, 20f, lureRange);
		}

		public void CreatePoisonPressureEffect(Vector3 center)
		{
			if (m_subsystemBodies == null) return;

			float radius = CloudRadius;
			float pressure = ExplosionPressure;

			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == m_componentBody || body.Entity == null) continue;

				Vector3 bodyPos = body.Position;
				float distance = Vector3.Distance(bodyPos, center);

				if (distance <= radius && distance > 0.5f)
				{
					float forceMultiplier = 1f - (distance / radius);
					Vector3 direction = Vector3.Normalize(bodyPos - center);

					float force = pressure * forceMultiplier * 3f;
					body.ApplyImpulse(direction * force);
					body.ApplyImpulse(new Vector3(0f, force * 0.3f, 0f));
				}
			}
		}

		public void InfectNearbyEntities(Vector3 center, float poisonIntensity, float poisonRadius)
		{
			if (m_subsystemBodies == null || poisonRadius <= 0) return;

			float radiusSquared = poisonRadius * poisonRadius;

			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == m_componentBody || body.Entity == null) continue;

				Vector3 offset = body.Position - center;
				float distanceSquared = offset.LengthSquared();

				if (distanceSquared <= radiusSquared)
				{
					float distance = MathUtils.Sqrt(distanceSquared);
					float intensityMultiplier = 1f - (distance / poisonRadius);
					float finalIntensity = poisonIntensity * intensityMultiplier;

					ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
					if (creature != null)
					{
						ComponentPoisonInfected poisonInfected = body.Entity.FindComponent<ComponentPoisonInfected>();
						if (poisonInfected != null)
						{
							if (!poisonInfected.IsInfected)
								poisonInfected.StartInfect(finalIntensity);
							else
								poisonInfected.m_InfectDuration = MathUtils.Max(poisonInfected.m_InfectDuration, finalIntensity);
						}
					}
				}
			}
		}

		// ---------- Explosión Congelada ----------
		private void CreateFrozenExplosion()
		{
			if (m_boomerExploded || m_componentBody == null) return;
			m_boomerExploded = true;

			DifficultyMode difficulty = DifficultyMode.Normal;
			if (SubsystemGreenNightSky.Instance != null) difficulty = SubsystemGreenNightSky.Instance.DifficultyMode;

			float pressureMult = 1f, fluDurationMult = 1f;
			float lureRange = 15f;
			switch (difficulty)
			{
				case DifficultyMode.VeryEasy: pressureMult = 0.4f; fluDurationMult = 0.4f; lureRange = 5f; break;
				case DifficultyMode.Easy: pressureMult = 0.6f; fluDurationMult = 0.5f; lureRange = 10f; break;
				case DifficultyMode.Normal: pressureMult = 1.0f; fluDurationMult = 1.0f; lureRange = 15f; break;
				case DifficultyMode.Medium: pressureMult = 1.2f; fluDurationMult = 1.2f; lureRange = 22f; break;
				case DifficultyMode.Hard: pressureMult = 1.5f; fluDurationMult = 1.5f; lureRange = 35f; break;
				case DifficultyMode.Extreme: pressureMult = 2.0f; fluDurationMult = 2.0f; lureRange = 55f; break;
				case DifficultyMode.Impossible: pressureMult = 3.0f; fluDurationMult = 3.0f; lureRange = 100f; break;
			}

			float finalPressure = FreezePressure * pressureMult;
			float finalFluDuration = FluDuration * fluDurationMult;

			Vector3 position = m_componentBody.Position;
			int x = (int)MathUtils.Floor(position.X);
			int y = (int)MathUtils.Floor(position.Y);
			int z = (int)MathUtils.Floor(position.Z);

			if (m_subsystemFreezeExplosions != null)
				m_subsystemFreezeExplosions.AddFreezeExplosion(x, y, z, finalPressure, finalFluDuration, NoExplosionSound);

			if (m_subsystemAttractNoise != null)
				m_subsystemAttractNoise.MakeLureNoise(position, 10f, lureRange);
		}

		// ==================== Utilidades comunes ====================
		private ComponentCreature GetTarget()
		{
			if (m_componentZombieChaseBehavior != null && m_componentZombieChaseBehavior.Target != null)
				return m_componentZombieChaseBehavior.Target;
			if (m_componentNewChaseBehavior != null && m_componentNewChaseBehavior.Target != null)
				return m_componentNewChaseBehavior.Target;
			if (m_componentChaseBehavior != null && m_componentChaseBehavior.Target != null)
				return m_componentChaseBehavior.Target;
			return null;
		}

		private bool IsTargetInAttackRange(ComponentBody target)
		{
			if (target == null) return false;
			if (IsBodyInAttackRange(target)) return true;
			if (target.ParentBody != null && IsTargetInAttackRange(target.ParentBody)) return true;
			if (target.StandingOnBody != null && target.StandingOnBody.Position.Y < target.Position.Y && IsTargetInAttackRange(target.StandingOnBody)) return true;
			return false;
		}

		private bool IsBodyInAttackRange(ComponentBody target)
		{
			BoundingBox myBox = m_componentBody.BoundingBox;
			BoundingBox targetBox = target.BoundingBox;
			Vector3 myCenter = 0.5f * (myBox.Min + myBox.Max);
			Vector3 delta = 0.5f * (targetBox.Min + targetBox.Max) - myCenter;
			float distance = delta.Length();
			if (distance <= 0f) return false;
			Vector3 dir = delta / distance;
			float combinedWidthX = 0.5f * (myBox.Max.X - myBox.Min.X + targetBox.Max.X - targetBox.Min.X);
			float combinedHeightY = 0.5f * (myBox.Max.Y - myBox.Min.Y + targetBox.Max.Y - targetBox.Min.Y);
			if (MathF.Abs(delta.Y) < combinedHeightY * 0.99f)
			{
				if (distance < combinedWidthX + 0.99f && Vector3.Dot(dir, m_componentBody.Matrix.Forward) > 0.25f)
					return true;
			}
			else if (distance < combinedHeightY + 0.3f && MathF.Abs(Vector3.Dot(dir, Vector3.UnitY)) > 0.8f)
			{
				return true;
			}
			return false;
		}

		private void RestoreVictimMaxSpeed()
		{
			if (m_currentVictimBody != null)
			{
				m_currentVictimBody.MaxSpeed = m_originalMaxSpeed;
				m_currentVictimBody = null;
			}
		}

		private void StopAttackBehaviors()
		{
			if (m_componentChaseBehavior != null && m_componentChaseBehavior.IsActive)
				m_componentChaseBehavior.StopAttack();
			if (m_componentNewChaseBehavior != null && m_componentNewChaseBehavior.IsActive)
				m_componentNewChaseBehavior.StopAttack();
			if (m_componentZombieChaseBehavior != null && m_componentZombieChaseBehavior.IsActive)
				m_componentZombieChaseBehavior.StopAttack();
		}

		private void StopVictimChaseBehaviors(ComponentCreature victim)
		{
			var chase = victim.Entity.FindComponent<ComponentChaseBehavior>();
			if (chase != null && chase.IsActive) chase.StopAttack();
			var newChase = victim.Entity.FindComponent<ComponentNewChaseBehavior>();
			if (newChase != null && newChase.IsActive) newChase.StopAttack();
			var zombieChase = victim.Entity.FindComponent<ComponentZombieChaseBehavior>();
			if (zombieChase != null && zombieChase.IsActive) zombieChase.StopAttack();
		}

		public override void OnEntityRemoved()
		{
			base.OnEntityRemoved();

			if (AbilityType == SpecialInfectedType.Boomer && !PreventExplosion && !m_boomerExploded && m_componentBody != null)
			{
				switch (m_boomerExplosionType)
				{
					case BoomerExplosionType.Normal: CreateNormalExplosion(); break;
					case BoomerExplosionType.Fire: CreateFireExplosion(); break;
					case BoomerExplosionType.Poison: CreatePoisonExplosion(); break;
					case BoomerExplosionType.Frozen: CreateFrozenExplosion(); break;
				}
			}

			if (AbilityType == SpecialInfectedType.Charger)
			{
				// Despawn en mitad de una embestida: liberar víctima, velocidades y estela.
				ReleaseCharge();
			}

			if (AbilityType == SpecialInfectedType.Aquatic)
			{
				ReleaseAquaticBreachVictim(false);
				RestoreAquaticSlow();
				m_aquaticSpitActive = false;
				m_aquaticSpitTarget = null;
				DisableAquaticBreachFallShield();
			}

			if (AbilityType == SpecialInfectedType.Chameleon)
			{
				ResetChameleonCombat();
			}
			if (AbilityType == SpecialInfectedType.Flying)
			{
				ReleaseFlyingGrab(false);
				StopFlyingDiveTrail();
				DisableFlyingFallShield();
				m_flyingFeathers.Clear();
			}
		}

		public override void Dispose()
		{
			// Tank: desuscribirse del evento de daño
			if (AbilityType == SpecialInfectedType.Tank && m_componentHealth != null)
			{
				m_componentHealth.Injured -= OnTankInjured;
			}

			if (AbilityType == SpecialInfectedType.Chameleon)
			{
				ResetChameleonCombat();
			}
			RestoreVictimMaxSpeed();
			RestoreAquaticSlow();
			base.Dispose();
		}
	}
}
