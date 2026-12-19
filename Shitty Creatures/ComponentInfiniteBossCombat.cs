using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	// Combate de Infinite, SEPARADO de ComponentInfiniteChallenge.
	// Challenge maneja dialogo, countdown, victoria y stats.
	// Este componente maneja SOLO el combate: fases, ataques, proyectiles y efectos.
	//
	// COMO FUNCIONA EN EL JUEGO:
	// - Solo corre cuando ComponentInfiniteChallenge.IsDuelActive es true.
	// - El melee viejo del ChaseBehavior esta APAGADO todo el duelo (StartDuel + SetChaseSuppressed
	//   cada frame): esto NO lo complementa, lo REEMPLAZA. Por eso el AttackPower x2.5 de
	//   ApplyBossStats nunca pega en el duelo; lo que pega de cerca son estos ataques.
	// - Cada ataque tiene AVISO (particulas + sonido + tiempo) para que el jugador pueda esquivar.
	//   Sin aviso seria injusto, con aviso es un boss fight, no un pegarle a un saco.
	//
	// PARA INSTALARLO:
	// 1. Agrega este archivo al mod.
	// 2. En la plantilla de Infinite agrega <ComponentInfiniteBossCombat /> al lado de ComponentInfiniteChallenge.
	// 3. Aplica el parche de ComponentInfiniteChallenge_Patch.txt (expone Challenger y conecta Start/Stop).
	// 4. No necesitas textura nueva: las particulas usan la de Shapeshift tenida de rojo.
	//
	// CAUSAS DE MUERTE CON LANG:
	// La causa que se pasa a Injure es lo que el juego guarda como CauseOfDeath y en el DeathRecord.
	// No es un mensaje extra, es solo la causa. Claves en ComponentInfiniteBossCombat (ver ComponentInfiniteBossCombat_lang.json):
	// 0 Cubos, 1 Lanza, 2 Muro, 3 Tajo, 4 Rift, 5 Overdrive.
	// Si falta la clave en el json, LanguageControl devuelve "ComponentInfiniteBossCombat:N" como fallback.
	public class ComponentInfiniteBossCombat : Component, IUpdateable
	{
		public UpdateOrder UpdateOrder => UpdateOrder.Default;

		// ===== TUNEO RAPIDO: cambia estos numeros sin tocar la logica =====
		public float HomingCubeDamage = 0.12f;
		public float HomingCubeSpeed = 9f;
		// Esquive: giro maximo de los cubos, tiempo que persiguen, y gracia entre golpes del boss.
		public float HomingCubeTurnMaxDegPerSec = 150f;
		public float HomingCubeHomingTime = 1.2f;
		public float PlayerDodgeGraceTime = 0.7f; // i-frames entre golpes del boss, para que una volea no pegue 3 veces el mismo frame
		public float HomingCubeLife = 3.2f;
		public float CubeWallDamage = 0.15f;
		public float CubeWallTelegraphTime = 1.2f;
		public float SpearDamage = 0.10f;
		public float SpearSpeed = 14f;
		public float OverdriveDamage = 0.20f;
		public float RiftDamage = 0.16f;
		public float TeleportSlashDamage = 0.13f;

		public float AttackCooldownPhase1 = 2.8f;
		public float AttackCooldownPhase2 = 2.2f;
		public float AttackCooldownPhase3 = 1.6f;

		// Ventana en la que Infinite queda vendido despues del Overdrive. Ahi el jugador castiga.
		public float OverdriveRecoverTime = 2.0f;
		public bool IsVulnerable => m_overdriveStage == OverdriveStage.Recovering;

		// ===== ANIMACIONES (verificado en Sonic Forces) =====
		// Infinite NO se queda estatico: en Forces levita todo el tiempo, extiende la mano
		// para lanzar cubos / lanza, levanta ambos brazos para el muro, abre los brazos
		// para las Phantom Copies, carga girando antes del V. Maximum Overdrive y hace
		// power-up (ojo convulsionando + aura) al cambiar de fase en Metropolis.
		// Este componente NO dibuja huesos: solo dice QUE pose toca y CUANTO lleva.
		// ComponentMinecraftHumanModel lee CurrentPose / PoseProgress y pone los huesos.
		// Si solo copias este archivo, igual veras algo: DriveLegacyModel() usa
		// AttackOrder (tajo) y AimHandAngleOrder (mano adelante) del modelo vanilla.
		// AimHandAngleOrder mete +1.5 / +0.9 = las dos manos ADELANTE (positivo = adelante,
		// igual que el poke del miner y el apuntar vanilla). El comentario viejo que decia que
		// era manos atras estaba al reves y por eso se habia borrado esta linea.
		public enum InfinitePose { None, LevitateIdle, CastCubes, CastSpear, CastWall, PhantomSplit, TeleportAim, Slash, RiftPush, OverdriveCharge, OverdriveDash, OverdriveRecover, PowerUp }
		public InfinitePose CurrentPose => m_currentPose;
		public float PoseProgress => m_poseDuration > 0.001f ? 1f - MathUtils.Clamp(m_poseTimer / m_poseDuration, 0f, 1f) : 0f;
		public float PoseTimeLeft => m_poseTimer;
		public bool IsPosing => m_currentPose != InfinitePose.None;

		// ===== REFERENCIAS =====
		private SubsystemParticles m_subsystemParticles;
		private SubsystemAudio m_subsystemAudio;
		private SubsystemTime m_subsystemTime;
		private ComponentInfiniteChallenge m_challenge;
		private ComponentCreature m_infinite;
		private ComponentHealth m_infiniteHealth;
		private ComponentBody m_infiniteBody;
		private ComponentChaseBehavior m_baseChase;
		private ComponentNewChaseBehavior m_newChase;
		private ComponentCreatureModel m_creatureModel;
		private ComponentLocomotion m_locomotion;
		private ComponentPathfinding m_pathfinding;
		private float m_hoverTime;
		private float m_hoverStrafeDir = 1f;
		private float m_hoverStrafeTimer = 3f;
		// Ventana de melee: cuando logras pegarte, Infinite se planta para que le pegues.
		private float m_meleeStandTimer;
		// Flanco: la ventana solo se abre al ENTRAR a melee, no por quedarte pegado.
		private bool m_wasInMelee;
		// Lanza / Cubos con delay: el proyectil sale CUANDO la mano ya esta adelante, no antes.
		private bool m_spearPending;
		private float m_spearTimer;
		private Vector3 m_spearDir; // punteria BLOQUEADA al empezar la carga: si no, la carga no sirve para esquivar
		private float m_spearAimTimer;
		private const float SpearChargeTime = 0.6f; // 0.35 era muy poco para salirte de lado a paso normal
		private bool m_cubesPending;
		private float m_cubesTimer;
		private int m_pendingCubesCount;
		private int m_cubesSpawned; // escalonado: 1 cubo cada 0.14s, no toda la volea junta
		private float m_playerGraceTimer; // i-frames entre golpes del boss
		private InfinitePose m_currentPose = InfinitePose.None;
		private float m_poseTimer;
		private float m_poseDuration;

		private ComponentPlayer m_challenger;

		// ===== MODO ALIADO (derrotado, NO muerto) =====
		// Cuando el jugador gana el duelo por umbral, Infinite pasa a manada "player".
		// A partir de ahi BossCombat NO se apaga: sigue vivo como aliado y usa el MISMO kit
		// contra el objetivo del Chase (el enemigo que Infinite esta persiguiendo).
		// Reglas del modo aliado:
		// - El Chase manda el movimiento: NO se suprime, NO hay Hover, NO se para Pathfinding.
		// - Solo se castea si el Chase ya tiene un objetivo valido (no se inventa objetivo).
		// - Nunca al jugador: IsValidAllyTarget rechaza jugador, misma manada y otro Infinite aliado/en duelo.
		// - Cooldown propio, mas lento que el duelo, para que no spamee.
		private ComponentCreature m_allyTarget;
		private float m_allyAttackTimer = 1f;
		public float AllyAttackCooldown = 3.2f;
		public float AllyMaxCastRange = 24f;
		public bool IsAllyMode => m_challenge != null && m_challenge.HasBeenDefeated && !m_challenge.IsDuelActive;
		// En duelo el objetivo es el retador, en modo aliado es el objetivo del Chase.
		private ComponentCreature TargetCreature => IsAllyMode ? m_allyTarget : m_challenger;
		private bool IsValidAllyTarget(ComponentCreature t)
		{
			if (t == null || t == m_infinite) return false;
			if (t.ComponentHealth == null || t.ComponentHealth.Health <= 0f) return false;
			if (t.Entity.FindComponent<ComponentPlayer>() != null) return false;
			try
			{
				ComponentNewHerdBehavior myHerd = Entity.FindComponent<ComponentNewHerdBehavior>();
				if (myHerd != null && myHerd.IsSameHerdOrGuardian(t)) return false;
			}
			catch { }
			try
			{
				ComponentInfiniteChallenge other = t.Entity.FindComponent<ComponentInfiniteChallenge>();
				if (other != null && (other.IsDuelActive || other.HasBeenDefeated)) return false;
			}
			catch { }
			return true;
		}

		private Engine.Random m_random = new Engine.Random();
		private bool m_isActive;

		// ===== FASES =====
		private enum BossPhase { Phase1, Phase2, Phase3 }
		private enum AttackType { HomingCubes, CubeWall, EnergySpear, PhantomCopies, TeleportSlash, NullRift, MaximumOverdrive }

		private BossPhase m_phase = BossPhase.Phase1;
		// Referencia de vida maxima (Health es 0-1, max = 1f). NO es la vida al empezar el duelo.
		private float m_duelStartHealth = 1f;
		private float m_attackTimer = 2f;
		private float m_phaseShiftTimer;
		// Copias garantizadas al cambiar de fase: el mensaje 6 (Fase 2) las
		// anuncia y el 7 (Fase 3) tambien las trae, no quedan a suerte del 15%.
		private bool m_pendingPhantomCopies;
		private AttackType m_lastAttack = AttackType.HomingCubes;
		private float m_overdriveCooldown;

		// ===== PROYECTILES (cubos teledirigidos + lanza) =====
		private class Projectile
		{
			public Vector3 Position;
			public Vector3 Velocity;
			public float Life;
			public float HomingAge;
			public float HomingTime;
			public float Damage;
			public bool IsHoming;
			public float Radius;
			public float TrailTimer;
			public string Cause;
		}
		private List<Projectile> m_projectiles = new List<Projectile>();

		// ===== MURO DE CUBOS =====
		private bool m_wallTelegraphing;
		private float m_wallTelegraphTimer;
		private float m_wallParticleTimer;
		private Vector3 m_wallCenter;
		private Vector3 m_wallDir; // a lo largo del muro
		private Vector3 m_wallNormal; // perpendicular, hacia donde mira Infinite
		private float m_wallGapOffset; // hueco en el muro (+-2.5): hay un sitio seguro visible en el telegrafo

		// ===== NULL SPACE RIFT =====
		private bool m_riftActive;
		private Vector3 m_riftCenter;
		private float m_riftTimer;
		private float m_riftInsideTimer;
		private float m_riftParticleTimer;
		private bool m_riftHasHit;

		// ===== MAXIMUM OVERDRIVE =====
		private enum OverdriveStage { None, Charging, Dashing, Recovering }
		private OverdriveStage m_overdriveStage = OverdriveStage.None;
		private float m_overdriveTimer;
		private Vector3 m_overdriveDir;
		private float m_overdriveParticleTimer;

		// ===== COPIAS FANTASMA (entidades GhostCopy reales, no posiciones) =====
		private List<ComponentCreature> m_phantomCopies = new List<ComponentCreature>();
		private List<PhantomRubyParticleSystem> m_phantomAuras = new List<PhantomRubyParticleSystem>();
		private float m_phantomTimer;
		private float m_phantomParticleTimer;
		private float m_phantomTeleportTimer;
		private bool m_phantomTeleportDone;
		private bool m_orphanCleanupDone;

		// Colores Phantom Ruby
		private static readonly Color PhantomRed = new Color(255, 30, 45);
		private static readonly Color PhantomDark = new Color(180, 0, 25);
		private static readonly Color PhantomPink = new Color(255, 120, 140);

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);
			m_subsystemAudio = Project.FindSubsystem<SubsystemAudio>(true);
			m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
			m_challenge = Entity.FindComponent<ComponentInfiniteChallenge>(true);
			m_infinite = Entity.FindComponent<ComponentCreature>(true);
			m_infiniteHealth = m_infinite != null ? m_infinite.ComponentHealth : null;
			m_infiniteBody = m_infinite != null ? m_infinite.ComponentBody : null;
			m_baseChase = Entity.FindComponent<ComponentChaseBehavior>();
			m_newChase = Entity.FindComponent<ComponentNewChaseBehavior>();
			m_creatureModel = Entity.FindComponent<ComponentCreatureModel>();
			m_locomotion = Entity.FindComponent<ComponentLocomotion>();
			m_pathfinding = Entity.FindComponent<ComponentPathfinding>();
		}

		public void StartCombat(ComponentPlayer challenger)
		{
			m_challenger = challenger;
			m_isActive = true;

			DissolveAllPhantomCopies(false);
			// BUG FIX: no forzar Phase1. La fase inicial se calcula de la barra de vida REAL.
			// Si moriste con Infinite al 40%, la revancha empieza en Fase 2, no en Fase 1.
			// Y NO se usa la vida dañada como denominador: Health en Survivalcraft es 0-1, el max es 1f.
			// Antes: m_duelStartHealth = Health actual -> 0.4 / 0.4 = 100% y creía que estaba full.
			m_duelStartHealth = 1f;
			float startFraction = (m_infiniteHealth != null) ? MathUtils.Clamp(m_infiniteHealth.Health / 1f, 0f, 1f) : 1f;
			m_phase = PhaseForFraction(startFraction);

			// Sin TriggerPhaseShift aquí: no queremos teletransporte ni mensaje al empezar la revancha.
			m_attackTimer = 1.5f;
			m_phaseShiftTimer = 0f;
			m_pendingPhantomCopies = false;
			m_overdriveCooldown = 8f;

			m_projectiles.Clear();
			m_wallTelegraphing = false;
			m_riftActive = false;
			m_overdriveStage = OverdriveStage.None;
			m_slashPending = false;
			m_slashTimer = 0f;
			m_spearPending = false;
			m_cubesPending = false;
			m_cubesSpawned = 0;
			m_playerGraceTimer = 0f;
			SetChaseSuppressed(true);
			try { if (m_pathfinding != null) m_pathfinding.Stop(); } catch { }
			m_faceLocked = false;
			m_hoverTime = 0f;
			m_hoverStrafeTimer = 3f;
			m_meleeStandTimer = 0f;
			m_wasInMelee = false;
			if (m_locomotion != null) { try { m_locomotion.WalkOrder = null; m_locomotion.FlyOrder = null; } catch { } }
			PlayPose(InfinitePose.LevitateIdle, 9999f);
		}

		public void StopCombat()
		{
			m_isActive = false;

			m_pendingPhantomCopies = false;
			DissolveAllPhantomCopies(false);

			m_projectiles.Clear();

			m_projectiles.Clear();
			m_wallTelegraphing = false;
			m_riftActive = false;
			m_overdriveStage = OverdriveStage.None;
			m_slashPending = false;
			m_slashTimer = 0f;
			m_spearPending = false;
			m_cubesPending = false;
			if (m_locomotion != null) { try { m_locomotion.FlyOrder = null; m_locomotion.WalkOrder = null; } catch { } }
			try { if (m_infiniteBody != null) m_infiniteBody.IsGravityEnabled = true; } catch { }
			SetChaseSuppressed(false);
			PlayPose(InfinitePose.None, 0f);
			m_faceLocked = false;
			m_allyTarget = null;
			m_challenger = null;
			// Se resetea en el proximo StartCombat.
		}

		public override void Dispose()
		{
			DissolveAllPhantomCopies(false);
			base.Dispose();
		}

		public void Update(float dt)
		{
			if (!m_orphanCleanupDone)
			{
				m_orphanCleanupDone = true;
				CleanupOrphanPhantomCopies();
			}
			if (m_challenge == null) return;
			if (m_challenge.IsDuelActive) { UpdateDuel(dt); return; }
			// Derrotado (NO muerto) + sin duelo: modo aliado. NO StopCombat, si no se apagarian las habilidades.
			if (IsAllyMode) { UpdateAlly(dt); return; }
			if (m_isActive) StopCombat();
		}

		private void UpdateAlly(float dt)
		{
			if (m_infinite == null || m_infiniteHealth == null || m_infiniteBody == null) return;
			if (m_infiniteHealth.Health <= 0f) return; // muerto de verdad: sin habilidades
			ComponentCreature chaseTarget = m_newChase != null ? m_newChase.Target : null;
			bool busy = m_overdriveStage != OverdriveStage.None || m_riftActive || m_wallTelegraphing || m_slashPending || m_spearPending || m_cubesPending || (m_phantomCopies.Count > 0);
			bool keepTarget = busy || m_projectiles.Count > 0;
			if (IsValidAllyTarget(chaseTarget))
			{
				m_allyTarget = chaseTarget;
			}
			else if (!keepTarget && (m_allyTarget == null || !IsValidAllyTarget(m_allyTarget)))
			{
				// Sin objetivo valido y sin ataque/proyectil en curso: no castear.
				// El Chase sigue buscando / siguiendo a la manada por su cuenta.
				m_allyTarget = null;
				m_allyAttackTimer = 1f;
			}
			// IDLE (sin objetivo): animacion normal. UpdatePose en aliado ya deja la pose en None,
			// asi el modelo usa el vanilla (parado / caminar siguiendo a la manada).
			if (m_allyTarget == null)
			{
				m_faceLocked = false;
				UpdatePose(dt);
				DriveLegacyModel();
				if (m_projectiles.Count > 0) UpdateProjectiles(dt);
				UpdatePhantoms(dt);
				return;
			}
			if (m_overdriveCooldown > 0f) m_overdriveCooldown -= dt;
			if (m_playerGraceTimer > 0f) m_playerGraceTimer -= dt;
			// NO SetChaseSuppressed(true), NO Hover, NO FacePlayerSmooth: el Chase manda movimiento y giro.
			UpdateHeadLook();
			UpdatePose(dt);
			DriveLegacyModel();
			// NO fases en modo aliado: el kit es completo siempre (tras ganar queda al 10% de vida,
			// si usaramos fases seria siempre Fase 3 por vida, pero no queremos mensaje ni teleport de fase).
			// Persiguiendo sin castear: cara libre + pose None = caminar + punch del Chase, no LevitateIdle.
			if (!busy) m_faceLocked = false;
			if (!busy)
			{
				if (!AnyHomingProjectile()) m_allyAttackTimer -= dt;
				if (m_allyAttackTimer <= 0f)
				{
					float dist = Vector3.Distance(m_infiniteBody.Position, m_allyTarget.ComponentBody.Position);
					if (dist <= AllyMaxCastRange)
					{
						AttackType next = PickAllyAttack(dist);
						LockFaceNow();
						ExecuteAttack(next);
						m_lastAttack = next;
						m_allyAttackTimer = AllyAttackCooldown + m_random.Float(-0.3f, 0.4f);
					}
					else m_allyAttackTimer = 0.5f; // el Chase lo esta acercando, re-checar pronto
				}
			}
			UpdateProjectiles(dt);
			UpdateWall(dt);
			UpdateRift(dt);
			UpdateOverdrive(dt);
			UpdatePhantoms(dt);
			UpdatePendingSlash(dt);
			UpdatePendingSpear(dt);
			UpdatePendingCubes(dt);
			// NO UpdateHover() aqui: eso pisaria Velocity y pelearia con el Chase.
		}

		private AttackType PickAllyAttack(float dist)
		{
			// Misma regla que el duelo: de CERCA no salen Cubos ni Tajo (sin ventana de esquiva).
			bool close = dist < 5f;
			for (int tries = 0; tries < 4; tries++)
			{
				AttackType pick;
				int roll = (int)m_random.Float(0f, 100f);
				if (roll < 20) pick = AttackType.HomingCubes;
				else if (roll < 35) pick = AttackType.CubeWall;
				else if (roll < 50) pick = AttackType.EnergySpear;
				else if (roll < 65) pick = AttackType.PhantomCopies;
				else if (roll < 80) pick = AttackType.TeleportSlash;
				else if (roll < 90) pick = AttackType.NullRift;
				else pick = AttackType.MaximumOverdrive;
				if (close && (pick == AttackType.HomingCubes || pick == AttackType.TeleportSlash)) continue;
				if (pick == AttackType.MaximumOverdrive && m_overdriveCooldown > 0f) continue;
				if (pick != m_lastAttack || tries == 3) return pick;
			}
			return close ? AttackType.CubeWall : AttackType.HomingCubes;
		}

		private void UpdateDuel(float dt)
		{
			if (!m_isActive) return;

			// Challenger puede venir del Challenge si StartCombat no se llamo (por compatibilidad).
			if (m_challenger == null)
			{
				try { m_challenger = m_challenge.Challenger; } catch { m_challenger = null; }
				if (m_challenger == null) return;
			}
			if (TargetCreature.ComponentHealth == null || TargetCreature.ComponentHealth.Health <= 0f) return;
			if (m_infinite == null || m_infiniteHealth == null || m_infiniteBody == null) return;
			if (m_infiniteHealth.Health <= 0f) return;

			if (m_overdriveCooldown > 0f) m_overdriveCooldown -= dt;
			if (m_playerGraceTimer > 0f) m_playerGraceTimer -= dt;
			SetChaseSuppressed(true); // PRIMERO: matar Pathfinding/Locomotion antes de que pisen la cara
			UpdateHeadLook();
			UpdatePose(dt);
			DriveLegacyModel();

			// ===== FASES POR VIDA =====
			// Denominador = 1f (max de Health), no la vida al empezar el duelo.
			// Asi la fase siempre refleja la barra real, incluso en revancha.
			float fraction = MathUtils.Clamp(m_infiniteHealth.Health / MathUtils.Max(m_duelStartHealth, 0.01f), 0f, 1f);
			BossPhase newPhase = PhaseForFraction(fraction);
			if (newPhase != m_phase)
			{
				TriggerPhaseShift(newPhase);
			}

			// Pausa de cambio de fase: sin ataques nuevos, solo particulas, y Chase suprimido.
			// Al terminar, se libera el Chase: ahi si puede volver a perseguirte.
			if (m_phaseShiftTimer > 0f)
			{
				m_phaseShiftTimer -= dt;
				if (m_phaseShiftTimer <= 0f) SetChaseSuppressed(true);
				if (m_random.Float(0f, 1f) < 0.5f)
					PhantomRubyParticleSystem.Spawn(m_subsystemParticles, m_infiniteBody.Position + new Vector3(0f, 1f, 0f), PhantomRubyParticleSystem.PhantomEffect.Ring, PhantomRed, 30, 4f, 0.5f, 0.8f);
				if (!m_faceLocked) LockFaceNow(); else HoldFaceLocked();
				UpdateProjectiles(dt);
				return;
			}

			// ===== CICLO DE ATAQUES =====
			// Si esta en Overdrive, Rift o Muro, no lanza otro ataque encima.
			// Mientras las copias vivan tampoco: ellas SON el ataque.
			// Y mientras un cubo teledirigido siga volando no empieza otro ataque encima.
			bool busy = m_overdriveStage != OverdriveStage.None || m_riftActive || m_wallTelegraphing || m_slashPending || m_spearPending || m_cubesPending || (m_phantomCopies.Count > 0);
			if (!busy)
			{
				if (m_pendingPhantomCopies)
				{
					// Recien salio el mensaje 6 o 7 y termino la pausa:
					// copias garantizadas, sin esperar el attackTimer ni el dado.
					m_pendingPhantomCopies = false;
					LockFaceNow();
					ExecuteAttack(AttackType.PhantomCopies);
					m_lastAttack = AttackType.PhantomCopies;
					float cooldown = m_phase == BossPhase.Phase2 ? AttackCooldownPhase2 : AttackCooldownPhase3;
					m_attackTimer = cooldown + m_random.Float(-0.3f, 0.4f);
				}
				else
				{
					if (!AnyHomingProjectile()) m_attackTimer -= dt;
					if (m_attackTimer <= 0f)
					{
						AttackType next = PickNextAttack();
						LockFaceNow();
						ExecuteAttack(next);
						m_lastAttack = next;
						float cooldown = m_phase == BossPhase.Phase1 ? AttackCooldownPhase1 : (m_phase == BossPhase.Phase2 ? AttackCooldownPhase2 : AttackCooldownPhase3);
						m_attackTimer = cooldown + m_random.Float(-0.3f, 0.4f);
					}
				}
			}

			UpdateProjectiles(dt);
			UpdateWall(dt);
			UpdateRift(dt);
			UpdateOverdrive(dt);
			UpdatePhantoms(dt);
			UpdatePendingSlash(dt);
			UpdatePendingSpear(dt);
			UpdatePendingCubes(dt);
			UpdateHover(dt);
			// Cara: en idle te sigue suave, en ataque SE QUEDA mirando (no gira).
			bool busyNow = m_overdriveStage != OverdriveStage.None || m_riftActive || m_wallTelegraphing || m_slashPending || m_spearPending || m_cubesPending || (m_phantomCopies.Count > 0);
			// Overdrive Recover: 0.7s vendido mirando a donde embistio, despues vuelve a mirarte.
			// Si no, se queda quieto dandote la espalda y parece bug de giro.
			bool recoverLate = m_overdriveStage == OverdriveStage.Recovering && m_overdriveTimer < OverdriveRecoverTime - 0.7f;
			bool faceLockedBusy = busyNow && !recoverLate;
			if (faceLockedBusy) { if (!m_faceLocked) LockFaceNow(); else HoldFaceLocked(); }
			else { m_faceLocked = false; FacePlayerSmooth(dt, recoverLate ? 4f : 7f); }
		}

		// ===== SELECCION DE ATAQUE =====
		private AttackType PickNextAttack()
		{
			// De CERCA no salen los dos ataques sin ventana de esquiva. Por que pegaba tan fuerte al acercarte:
			// - Cubos: a < 5 bloques llegan en ~0.5s, no da tiempo a salirte de lado.
			// - Tajo: cae a 2.5 bloques DELANTE de ti, justo donde corres para pegarle en melee.
			// De cerca Infinite usa Muro / Rift / Lanza / Fantasmas: todos con aviso y esquive.
			// Cuando te alejas, vuelve el kit completo. El fallback tambien respeta esto.
			float distToPlayer = Vector3.Distance(m_infiniteBody.Position, TargetCreature.ComponentBody.Position);
			bool closeRange = distToPlayer < 5f;
			// No repetir el mismo ataque dos veces seguidas si hay otra opcion.
			for (int tries = 0; tries < 3; tries++)
			{
				AttackType pick = PickWeighted();
				if (closeRange && (pick == AttackType.HomingCubes || pick == AttackType.TeleportSlash)) continue;
				if (pick != m_lastAttack || tries == 2) return pick;
				if (pick == AttackType.MaximumOverdrive && m_overdriveCooldown > 0f) continue;
				if (pick == AttackType.NullRift && m_phase == BossPhase.Phase1) continue;
			}
			// Fallback: de cerca, Muro (aviso 1.2s, hueco visible). Si no, Cubos como antes.
			return closeRange ? AttackType.CubeWall : AttackType.HomingCubes;
		}

		private AttackType PickWeighted()
		{
			int roll = (int)m_random.Float(0f, 100f);
			if (m_phase == BossPhase.Phase1)
			{
				if (roll < 40) return AttackType.HomingCubes;
				if (roll < 75) return AttackType.CubeWall;
				return AttackType.EnergySpear;
			}
			if (m_phase == BossPhase.Phase2)
			{
				if (roll < 25) return AttackType.HomingCubes;
				if (roll < 50) return AttackType.CubeWall;
				if (roll < 70) return AttackType.EnergySpear;
				if (roll < 85) return AttackType.PhantomCopies;
				return AttackType.TeleportSlash;
			}
			// Phase 3: todo el kit
			if (roll < 20) return AttackType.HomingCubes;
			if (roll < 35) return AttackType.CubeWall;
			if (roll < 50) return AttackType.EnergySpear;
			if (roll < 65) return AttackType.PhantomCopies;
			if (roll < 80) return AttackType.TeleportSlash;
			if (roll < 90) return AttackType.NullRift;
			return AttackType.MaximumOverdrive;
		}

		private void ExecuteAttack(AttackType attack)
		{
			switch (attack)
			{
				case AttackType.HomingCubes: StartHomingCubes(); break;
				case AttackType.CubeWall: StartCubeWall(); break;
				case AttackType.EnergySpear: StartEnergySpear(); break;
				case AttackType.PhantomCopies: StartPhantomCopies(); break;
				case AttackType.TeleportSlash: StartTeleportSlash(); break;
				case AttackType.NullRift: StartRift(); break;
				case AttackType.MaximumOverdrive:
					if (m_overdriveCooldown <= 0f) StartOverdrive();
					else StartHomingCubes();
					break;
			}
		}

		// Fase segun fraccion de vida real: >66% Fase1, >33% Fase2, resto Fase3.
		// Misma regla en StartCombat y en Update, para que no se desincronice.
		private static BossPhase PhaseForFraction(float fraction)
		{
			return fraction > 0.66f ? BossPhase.Phase1 : (fraction > 0.33f ? BossPhase.Phase2 : BossPhase.Phase3);
		}

		private void TriggerPhaseShift(BossPhase newPhase)
		{
			m_phase = newPhase;
			m_phaseShiftTimer = 1.4f;
			PlayPose(InfinitePose.PowerUp, 1.4f);
			m_projectiles.Clear();
			DissolveAllPhantomCopies(true);
			// Cambio de fase: se aleja para que el jugador respire.
			Vector3 playerPos = TargetCreature.ComponentBody.Position;
			// Teletransporte LEJOS, no encima: 11-14 bloques del jugador, a su altura.
			// Antes caia a 4 bloques y el Chase melee te pegaba instantaneo, sin forma de safarte.
			// Ahora tienes 1.4s de gracia con el Chase suprimido para respirar y reposicionarte.
			Vector3 away = m_infiniteBody.Position - playerPos;
			away.Y = 0f;
			if (away.LengthSquared() < 0.01f) away = new Vector3(m_random.Float(-1f, 1f), 0f, m_random.Float(-1f, 1f));
			away = Vector3.Normalize(away);
			float farDist = 11f + m_random.Float(0f, 3f);
			Vector3 safePos = playerPos + away * farDist + new Vector3(0f, 1f, 0f);
			// Limpia ataques en curso para que el cambio de fase no te pegue encima.
			m_wallTelegraphing = false;
			m_riftActive = false;
			m_overdriveStage = OverdriveStage.None;
			m_slashPending = false;
			m_spearPending = false;
			m_cubesPending = false;
			m_cubesSpawned = 0;
			m_playerGraceTimer = 0f;
			SetChaseSuppressed(true);
			Vector3 oldPos = m_infiniteBody.Position;
			m_infiniteBody.Position = safePos;
			FacePlayer();
			m_lockedYaw = m_infiniteBody.Rotation.ToYawPitchRoll().X;
			m_faceLocked = true;
			m_infiniteBody.Velocity = Vector3.Zero;
			PhantomRubyParticleSystem.Spawn(m_subsystemParticles, oldPos + new Vector3(0f, 1f, 0f), PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomRed, 50, 5f, 0.5f, 0.8f);
			PhantomRubyParticleSystem.Spawn(m_subsystemParticles, safePos + new Vector3(0f, 1f, 0f), PhantomRubyParticleSystem.PhantomEffect.Ring, PhantomRed, 40, 5f, 0.5f, 1f);
			PlaySoundAt("Audio/Shapeshift", safePos);
			string msg = newPhase == BossPhase.Phase2
	? LanguageControl.Get("ComponentInfiniteBossCombat", 6)
	: LanguageControl.Get("ComponentInfiniteBossCombat", 7);
			try { if (!IsAllyMode) m_challenger.ComponentGui.DisplaySmallMessage(msg, new Color(255, 60, 60), false, true); } catch { }
			// El mensaje promete copias: quedan en cola y salen como primer
			// ataque al terminar la pausa de 1.4s, no cuando el dado quiera.
			m_pendingPhantomCopies = newPhase != BossPhase.Phase1;
		}

		// ===== 1. CUBOS TELECIRIGIDOS (Metropolis) =====
		// En Forces te persiguen y tienes que correr por debajo / esquivar. Aqui igual:
		// van un poco mas lento que tu sprint, duran 3.2s y luego explotan solos.
		private void StartHomingCubes()
		{
			FacePlayer();
			int count = m_phase == BossPhase.Phase1 ? 2 : (m_phase == BossPhase.Phase2 ? 3 : 4);
			m_pendingCubesCount = count;
			m_cubesSpawned = 0;
			m_cubesPending = true;
			m_cubesTimer = 0.15f; // espera a que la mano llegue adelante antes de soltar los cubos
			PhantomRubyParticleSystem.Spawn(m_subsystemParticles, m_infiniteBody.Position + new Vector3(0f, 1.2f, 0f), PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomRed, 8, 3f, 0.4f, 0.5f);
			PlayPose(InfinitePose.CastCubes, 0.9f);
			PlaySoundAt("Audio/Shapeshift", m_infiniteBody.Position);
			return;
		}
		private void SpawnOneHomingCube()
		{
			// 1 cubo por llamada: UpdatePendingCubes los escalona 0.14s para que no lleguen todos juntos.
			int count = 1;
			Vector3 start = m_infiniteBody.Position + new Vector3(0f, 1.2f, 0f);
			Vector3 playerChest = TargetCreature.ComponentBody.Position + new Vector3(0f, 1f, 0f);
			for (int i = 0; i < count; i++)
			{
				Vector3 offset = new Vector3(m_random.Float(-1f, 1f), m_random.Float(0f, 1f), m_random.Float(-1f, 1f));
				Vector3 dir = playerChest - (start + offset);
				if (dir.LengthSquared() < 0.01f) dir = new Vector3(0f, 0f, 1f);
				dir = Vector3.Normalize(dir);
				m_projectiles.Add(new Projectile
				{
					Position = start + offset,
					Velocity = dir * HomingCubeSpeed,
					Life = HomingCubeLife,
					HomingAge = 0f,
					HomingTime = HomingCubeHomingTime,
					Damage = HomingCubeDamage,
					IsHoming = true,
					Radius = 0.85f, // 1.2 rozaba aunque lo esquivaras
					TrailTimer = 0f,
					Cause = LanguageControl.Get("ComponentInfiniteBossCombat", 0)
				});
			}
			PhantomRubyParticleSystem.Spawn(m_subsystemParticles, start, PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomRed, 20, 4f, 0.4f, 0.6f);
			PlaySoundAt("Audio/Shapeshift", start);
		}

		// ===== 2. LANZA DE ENERGIA =====
		// Proyectil recto y rapido. No persigue: se esquiva con paso lateral.
		private void StartEnergySpear()
		{
			// ANTES: disparaba en p=0, cuando la mano todavia estaba en carga ATRAS. Por eso se veia "lanza atras".
			// AHORA: 0.35s de carga (manos atras) + FacePlayer + Chase suprimido, y dispara JUSTO en el empuje adelante.
			FacePlayer();
			SetChaseSuppressed(true);
			m_spearPending = true;
			m_spearTimer = SpearChargeTime;
			m_spearAimTimer = 0f;
			// Punteria BLOQUEADA aqui: antes FireEnergySpear reapuntaba al disparar,
			// asi que moverte durante la carga no servia de nada.
			Vector3 spearStart = m_infiniteBody.Position + new Vector3(0f, 1.2f, 0f);
			Vector3 spearChest = TargetCreature.ComponentBody.Position + new Vector3(0f, 1f, 0f);
			m_spearDir = spearChest - spearStart;
			if (m_spearDir.LengthSquared() < 0.01f) m_spearDir = new Vector3(0f, 0f, 1f);
			m_spearDir = Vector3.Normalize(m_spearDir);
			FreezeHomingProjectiles();
			Vector3 start = m_infiniteBody.Position + new Vector3(0f, 1.2f, 0f);
			PhantomRubyParticleSystem.Spawn(m_subsystemParticles, start, PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomPink, 8, 3f, 0.4f, 0.5f);
			PlayPose(InfinitePose.CastSpear, 0.8f);
			PlaySoundAt("Audio/Shapeshift", start);
		}
		private void FireEnergySpear()
		{
			// NO FacePlayer() aqui: rompia el lock y pegaba un snap en medio del cast. La cara ya esta bloqueada desde el inicio.
			Vector3 start = m_infiniteBody.Position + new Vector3(0f, 1.2f, 0f);
			// Sin reapuntar: usa la punteria bloqueada al empezar la carga.
			Vector3 dir = m_spearDir;
			m_projectiles.Add(new Projectile
			{
				Position = start,
				Velocity = dir * SpearSpeed,
				Life = 2f,
				HomingAge = 0f,
				HomingTime = 0f,
				Damage = SpearDamage,
				IsHoming = false,
				Radius = 1f,
				TrailTimer = 0f,
				Cause = LanguageControl.Get("ComponentInfiniteBossCombat", 1)
			});
			PhantomRubyParticleSystem.Spawn(m_subsystemParticles, start, PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomPink, 15, 5f, 0.4f, 0.5f);
			PlaySoundAt("Audio/Shapeshift", start);
		}

		// ===== 3. MURO DE CUBOS (Metropolis: particulas en el suelo -> muro) =====
		// Aviso de 1.2s con pilares de particulas en el suelo. Si sigues en la linea, te pega.
		// Si te sales, no pasa nada. Asi el jugador aprende a leer el suelo.
		private void StartCubeWall()
		{
			FacePlayer();
			Vector3 playerPos = TargetCreature.ComponentBody.Position;
			Vector3 toPlayer = playerPos - m_infiniteBody.Position;
			toPlayer.Y = 0f;
			if (toPlayer.LengthSquared() < 0.01f) toPlayer = new Vector3(0f, 0f, 1f);
			toPlayer = Vector3.Normalize(toPlayer);
			m_wallCenter = new Vector3(playerPos.X, playerPos.Y, playerPos.Z);
			m_wallNormal = toPlayer;
			m_wallDir = new Vector3(-toPlayer.Z, 0f, toPlayer.X); // perpendicular
																  // Hueco a un lado (nunca en tu posicion): hay un sitio seguro visible.
			m_wallGapOffset = m_random.Float(0f, 1f) < 0.5f ? -2.5f : 2.5f;
			FreezeHomingProjectiles();
			m_wallTelegraphing = true;
			m_wallTelegraphTimer = CubeWallTelegraphTime;
			m_wallParticleTimer = 0f;
			PlaySoundAt("Audio/Shapeshift", m_wallCenter);
			PlayPose(InfinitePose.CastWall, CubeWallTelegraphTime);
		}

		private void UpdateWall(float dt)
		{
			if (!m_wallTelegraphing) return;
			m_wallTelegraphTimer -= dt;
			m_wallParticleTimer -= dt;
			if (m_wallParticleTimer <= 0f)
			{
				m_wallParticleTimer = 0.15f;
				// Dibuja la linea del muro en el suelo con pilares.
				for (float o = -4f; o <= 4f; o += 2f)
				{
					if (MathF.Abs(o - m_wallGapOffset) < 1.1f) continue; // hueco visible
					Vector3 p = m_wallCenter + m_wallDir * o + new Vector3(0f, 0.5f, 0f);
					PhantomRubyParticleSystem.Spawn(m_subsystemParticles, p, PhantomRubyParticleSystem.PhantomEffect.Pillar, PhantomRed, 6, 1f, 0.35f, 0.6f);
				}
			}
			if (m_wallTelegraphTimer > 0f) return;

			// El muro sube. Solo pega si el jugador sigue en la linea.
			Vector3 playerPos = TargetCreature.ComponentBody.Position;
			Vector3 rel = playerPos - m_wallCenter;
			float along = Vector3.Dot(rel, m_wallDir);
			float perp = MathF.Abs(Vector3.Dot(rel, m_wallNormal));
			for (float o = -4f; o <= 4f; o += 1f)
			{
				if (MathF.Abs(o - m_wallGapOffset) < 1.1f) continue;
				Vector3 p = m_wallCenter + m_wallDir * o + new Vector3(0f, 1f, 0f);
				PhantomRubyParticleSystem.Spawn(m_subsystemParticles, p, PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomRed, 12, 4f, 0.5f, 0.7f);
			}
			// Hueco = no pega. Saltar por encima del muro (1 bloque) tampoco pega.
			bool inGap = MathF.Abs(along - m_wallGapOffset) < 1.1f;
			bool jumpedOver = playerPos.Y - m_wallCenter.Y > 1.0f;
			if (!inGap && !jumpedOver && MathF.Abs(along) <= 4.5f && perp <= 1.4f)
			{
				Vector3 knock = new Vector3(m_wallNormal.X, 0.8f, m_wallNormal.Z);
				DealDamageToPlayer(CubeWallDamage, LanguageControl.Get("ComponentInfiniteBossCombat", 2), knock, 8f);
			}
			PlaySoundAt("Audio/Shapeshift", m_wallCenter);
			m_wallTelegraphing = false;
		}

		// ===== TAJO TELEGRAFIADO =====
		// Antes TeleportSlash pegaba instantaneo al aparecer detras: sin aviso, sin esquive.
		// Ahora avisa 0.8s con particulas en el punto, y solo pega si sigues cerca cuando cae el tajo.
		private bool m_slashPending;
		private float m_slashTimer;
		private Vector3 m_slashPos;

		// ===== 4. COPIAS FANTASMA (Phantom Copies) =====
		// Como en Mystic Jungle: copias reales de si mismo que hay que neutralizar
		// pegandoles, y el real se mezcla entre ellas teletransportandose a una.
		// Fase 2 = 2 copias, Fase 3 = 3 (en Forces el ultimo tramo saca mas).
		// Mientras vivan, Infinite NO castea otra cosa: las copias SON el ataque.
		// Se disuelven al morir, al vencer el tiempo, al cambiar de fase o al
		// terminar el duelo. Sin XP: son proyecciones de la Ruby, no criaturas.
		private void StartPhantomCopies()
		{
			FacePlayer();
			DissolveAllPhantomCopies(false);
			if (TargetCreature == null || TargetCreature.ComponentBody == null) return;

			// La plantilla se busca por NOMBRE: no hay tipo EntityTemplate,
			// DatabaseManager guarda ValuesDictionary por nombre de plantilla.
			// Con throwIfNotFound=false devuelve null si "GhostCopy" no existe.
			if (DatabaseManager.FindEntityValuesDictionary("GhostCopy", false) == null) return;

			int count = IsAllyMode ? 2 : (m_phase == BossPhase.Phase2 ? 2 : 3);
			Vector3 playerPos = TargetCreature.ComponentBody.Position;
			for (int i = 0; i < count; i++)
			{
				float angle = (float)i / (float)count * MathF.PI * 2f + m_random.Float(0f, 1f);
				Vector3 pos = playerPos + new Vector3(MathF.Cos(angle) * 5f, 0f, MathF.Sin(angle) * 5f);

				Entity entity = null;
				try
				{
					// Patron vanilla de SubsystemCreatureSpawn.SpawnCreature:
					// CreateEntity solo construye la entidad en memoria.
					// Recien AddEntity corre el Load de los componentes y la
					// registra en los subsistemas. Sin AddEntity no aparece.
					entity = DatabaseManager.CreateEntity(Project, "GhostCopy", false);
					if (entity == null) return;

					ComponentCreature copy = entity.FindComponent<ComponentCreature>();
					if (copy == null || copy.ComponentBody == null)
					{
						entity.Dispose();
						continue;
					}

					copy.ComponentBody.Position = pos;
					Vector3 toPlayer = playerPos - pos;
					toPlayer.Y = 0f;
					if (toPlayer.LengthSquared() > 0.01f)
					{
						toPlayer = Vector3.Normalize(toPlayer);
						float yaw = MathF.Atan2(-toPlayer.X, -toPlayer.Z);
						copy.ComponentBody.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
					}
					copy.ComponentBody.Velocity = Vector3.Zero;
					copy.ConstantSpawn = true;

					Project.AddEntity(entity);

					// DESPUES de AddEntity: recien aqui herd/chase/health
					// estan cargados y se pueden configurar.
					// Manada: en duelo la misma que Infinite ("duel_enemy"), asi
					// DisableAlliesChase NO la suprime (solo frena player/guardian/
					// contratados) y no se atacan entre ellas. En aliado, "player",
					// para que nunca pegue al jugador ni tus aliados la ataquen.
					ComponentNewHerdBehavior herd = entity.FindComponent<ComponentNewHerdBehavior>();
					if (herd != null) herd.HerdName = IsAllyMode ? "player" : "duel_enemy";

					ComponentNewChaseBehavior chase = entity.FindComponent<ComponentNewChaseBehavior>();
					if (chase != null)
					{
						chase.Suppressed = false;
						// Sin auto-target: el XML trae AutoChaseMask LandOther y
						// probabilidad 1, o sea perseguiria a tus aliados y animales.
						// El objetivo lo ponemos nosotros y UpdatePhantoms lo re-fuerza.
						chase.AttacksPlayer = false;
						chase.AttacksNonPlayerCreature = false;
						chase.DestroyBlocksWhenStuck = false;
						chase.MinHealthToAttackActively = 0f;
						chase.Attack(TargetCreature, 60f, 30f, true, true);
					}

					if (copy.ComponentHealth != null)
						copy.ComponentHealth.StackExperienceOnKill = false;

					m_phantomCopies.Add(copy);
					// Aura Ruby continua pegada al cuerpo, solo las copias.
					m_phantomAuras.Add(PhantomRubyParticleSystem.SpawnAura(m_subsystemParticles, pos + new Vector3(0f, 1f, 0f), PhantomPink));
					PhantomRubyParticleSystem.Spawn(m_subsystemParticles, pos + new Vector3(0f, 1f, 0f), PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomPink, 25, 4f, 0.45f, 0.8f);
				}
				catch (Exception ex)
				{
					// Como el vanilla: loguear, no tragar en silencio. Si la
					// plantilla le falta un componente requerido, aqui se ve cual.
					Log.Error("[InfiniteBossCombat] No se pudo spawnear GhostCopy: " + ex);
					if (entity != null && !entity.IsAddedToProject)
					{
						try { entity.Dispose(); } catch { }
					}
					continue;
				}
			}

			if (m_phantomCopies.Count == 0) return;
			m_phantomTimer = (!IsAllyMode && m_phase == BossPhase.Phase3) ? 9f : 7f;
			m_phantomTeleportTimer = 0.8f;
			m_phantomTeleportDone = false;
			PlaySoundAt("Audio/Shapeshift", playerPos);
			PlayPose(InfinitePose.PhantomSplit, 1.0f);
		}

		private void UpdatePhantoms(float dt)
		{
			if (m_phantomCopies.Count == 0) return;
			m_phantomTimer -= dt;

			// Muerta = disuelta en el acto, sin cadaver esperando CorpseDuration.
			for (int i = m_phantomCopies.Count - 1; i >= 0; i--)
			{
				ComponentCreature copy = m_phantomCopies[i];
				if (copy == null || copy.Entity == null || copy.ComponentHealth == null || copy.ComponentHealth.Health <= 0f)
					DissolvePhantomCopy(i, true);
			}
			if (m_phantomCopies.Count == 0) return;

			// El aura sigue a cada copia viva: emisor continuo tipo fuego,
			// no pulsos de Trail. Asi se lee que son proyecciones Ruby.
			for (int i = 0; i < m_phantomCopies.Count && i < m_phantomAuras.Count; i++)
			{
				if (m_phantomAuras[i] != null && m_phantomCopies[i].ComponentBody != null)
					m_phantomAuras[i].Position = m_phantomCopies[i].ComponentBody.Position + new Vector3(0f, 1f, 0f);
			}

			// El real se mezcla: teletransporte junto a una copia al azar.
			// Offset de 1.3 para no caer encima del cuerpo de la copia.
			if (!m_phantomTeleportDone)
			{
				m_phantomTeleportTimer -= dt;
				if (m_phantomTeleportTimer <= 0f && TargetCreature != null && TargetCreature.ComponentBody != null)
				{
					m_phantomTeleportDone = true;
					ComponentCreature chosen = m_phantomCopies[(int)m_random.Float(0f, (float)m_phantomCopies.Count - 0.001f)];
					if (chosen.ComponentBody != null)
					{
						Vector3 playerPos = TargetCreature.ComponentBody.Position;
						Vector3 copyPos = chosen.ComponentBody.Position;
						Vector3 away = copyPos - playerPos;
						away.Y = 0f;
						if (away.LengthSquared() < 0.01f) away = new Vector3(1f, 0f, 0f);
						away = Vector3.Normalize(away);
						Vector3 target = copyPos + away * 1.3f;
						Vector3 oldPos = m_infiniteBody.Position;
						m_infiniteBody.Position = target;
						FacePlayer();
						m_infiniteBody.Velocity = Vector3.Zero;
						m_attackTimer = MathUtils.Max(m_attackTimer, 1.0f);
						m_allyAttackTimer = MathUtils.Max(m_allyAttackTimer, 1.0f);
						PhantomRubyParticleSystem.Spawn(m_subsystemParticles, oldPos + new Vector3(0f, 1f, 0f), PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomRed, 25, 4f, 0.4f, 0.6f);
						PhantomRubyParticleSystem.Spawn(m_subsystemParticles, target + new Vector3(0f, 1f, 0f), PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomRed, 25, 4f, 0.4f, 0.6f);
						PlaySoundAt("Audio/Shapeshift", target);
					}
				}
			}

			// Objetivo clavado: si un aliado le pega a una copia, el
			// ChaseWhenAttacked del XML la giraria contra el. No: solo
			// persigue a quien Infinite le ordeno.
			if (TargetCreature != null && TargetCreature.ComponentHealth != null && TargetCreature.ComponentHealth.Health > 0f)
			{
				foreach (ComponentCreature copy in m_phantomCopies)
				{
					ComponentNewChaseBehavior chase = copy.Entity.FindComponent<ComponentNewChaseBehavior>();
					if (chase != null && chase.Target != TargetCreature)
						chase.Attack(TargetCreature, 60f, 30f, true, true);
				}
			}

			if (m_phantomTimer <= 0f) DissolveAllPhantomCopies(true);
		}

		private void DissolvePhantomCopy(int index, bool burst)
		{
			ComponentCreature copy = m_phantomCopies[index];
			m_phantomCopies.RemoveAt(index);
			// Apagar el chorro del aura: las particulas vivas terminan de
			// subir y morir solas, como FireParticleSystem con IsStopped.
			if (index < m_phantomAuras.Count)
			{
				if (m_phantomAuras[index] != null) m_phantomAuras[index].Stopped = true;
				m_phantomAuras.RemoveAt(index);
			}
			if (copy == null) return;
			try
			{
				if (burst && copy.ComponentBody != null)
					PhantomRubyParticleSystem.Spawn(m_subsystemParticles, copy.ComponentBody.Position + new Vector3(0f, 1f, 0f), PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomPink, 25, 4f, 0.45f, 0.8f);
				// RemoveEntity directo, no Despawn(): Despawn tarda 2s en
				// remover y la copia seguiria pegando en ese tiempo.
				if (copy.Entity != null && copy.Entity.IsAddedToProject)
					Project.RemoveEntity(copy.Entity, true);
			}
			catch { }
		}

		private void DissolveAllPhantomCopies(bool burst)
		{
			for (int i = m_phantomCopies.Count - 1; i >= 0; i--)
				DissolvePhantomCopy(i, burst);
			m_phantomTimer = 0f;
			m_phantomTeleportDone = true;
		}

		// Si guardaste en medio del duelo, al cargar el Challenge resetea el
		// duelo a Idle pero las copias quedan vivas en el mundo persiguiendote.
		// Se reconocen por la manada "duel_enemy" y se disuelven una vez.
		private void CleanupOrphanPhantomCopies()
		{
			try
			{
				SubsystemCreatureSpawn creatureSpawn = Project.FindSubsystem<SubsystemCreatureSpawn>(true);
				if (creatureSpawn == null) return;
				List<ComponentCreature> orphans = new List<ComponentCreature>();
				foreach (ComponentCreature creature in creatureSpawn.Creatures)
				{
					if (creature == null || creature == m_infinite) continue;
					ComponentNewHerdBehavior herd = creature.Entity.FindComponent<ComponentNewHerdBehavior>();
					if (herd != null && herd.HerdName == "duel_enemy")
						orphans.Add(creature);
				}
				foreach (ComponentCreature orphan in orphans)
				{
					try { Project.RemoveEntity(orphan.Entity, true); } catch { }
				}
			}
			catch { }
		}

		// ===== 5. TELETRANSPORTE + TAJO =====
		// Aparece detras del jugador y corta. El aviso es el burst en la posicion vieja + nueva.
		private void StartTeleportSlash()
		{
			Vector3 playerPos = TargetCreature.ComponentBody.Position;
			Vector3 forward = new Vector3(0f, 0f, 1f);
			try { forward = TargetCreature.ComponentBody.Matrix.Forward; forward.Y = 0f; if (forward.LengthSquared() > 0.01f) forward = Vector3.Normalize(forward); } catch { }
			// Solo AVISA: marca donde va a caer el tajo, no teletransporta todavia.
			// Tienes 0.8s para correr y salir del radio. Si te quedas, ahi si pega.
			// ANTES: detras de ti (-forward*3), invisible. AHORA: delante (+forward*2.5), lo ves venir.
			m_slashPos = playerPos + forward * 2.5f + new Vector3(0f, 0.5f, 0f);
			m_slashTimer = 1.0f;
			FreezeHomingProjectiles();
			m_slashPending = true;
			// Aviso: burst rojo en el punto + Shapeshift (no Attack, no es anuncio).
			PhantomRubyParticleSystem.Spawn(m_subsystemParticles, m_slashPos + new Vector3(0f, 1f, 0f), PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomRed, 30, 5f, 0.45f, 0.7f);
			PlaySoundAt("Audio/Shapeshift", m_slashPos);
			PhantomRubyParticleSystem.Spawn(m_subsystemParticles, playerPos + new Vector3(0f, 0.5f, 0f), PhantomRubyParticleSystem.PhantomEffect.Ring, PhantomRed, 20, 3f, 0.4f, 0.6f);
			PlayPose(InfinitePose.TeleportAim, 1.0f);
		}

		private void UpdatePendingSlash(float dt)
		{
			if (!m_slashPending) return;
			m_slashTimer -= dt;
			// Particulas de aviso mientras esperas: se ve donde va a caer.
			PhantomRubyParticleSystem.Spawn(m_subsystemParticles, m_slashPos + new Vector3(0f, 1f, 0f), PhantomRubyParticleSystem.PhantomEffect.Trail, PhantomRed, 2, 1f, 0.3f, 0.4f);
			if (m_slashTimer > 0f) return;
			m_slashPending = false;
			PlayPose(InfinitePose.Slash, 0.45f);
			// Ahora si teletransporta y pega SOLO si sigues cerca. Si corriste, no te pega.
			Vector3 oldPos = m_infiniteBody.Position;
			m_infiniteBody.Position = m_slashPos;
			FacePlayer();
			m_infiniteBody.Velocity = Vector3.Zero;
			PhantomRubyParticleSystem.Spawn(m_subsystemParticles, oldPos + new Vector3(0f, 1f, 0f), PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomDark, 25, 4f, 0.4f, 0.6f);
			PhantomRubyParticleSystem.Spawn(m_subsystemParticles, m_slashPos + new Vector3(0f, 1f, 0f), PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomRed, 30, 5f, 0.45f, 0.7f);
			PlaySoundAt("Audio/Shapeshift", m_slashPos);
			Vector3 playerPos = TargetCreature.ComponentBody.Position;
			float dist = Vector3.Distance(m_slashPos, playerPos);
			if (dist < 2.6f)
			{
				Vector3 knock = playerPos - m_slashPos;
				knock.Y = 0.4f;
				if (knock.LengthSquared() > 0.01f) knock = Vector3.Normalize(knock);
				DealDamageToPlayer(TeleportSlashDamage, LanguageControl.Get("ComponentInfiniteBossCombat", 3), knock, 7f);
			}
		}

		// ===== 6. NULL SPACE RIFT (agujero negro) =====
		// En el canon abre portales a Null Space. Aqui es un punto que te atrae 3.5s.
		// Si te quedas dentro, te pega y te empuja fuera. La contra es correr en direccion contraria.
		private void StartRift()
		{
			FacePlayer();
			Vector3 playerPos = TargetCreature.ComponentBody.Position;
			// ANTES: nacia encima de ti. AHORA: 3.5 bloques a un lado, empiezas fuera y puedes huir.
			Vector3 riftAway = new Vector3(m_random.Float(-1f, 1f), 0f, m_random.Float(-1f, 1f));
			if (riftAway.LengthSquared() < 0.01f) riftAway = new Vector3(1f, 0f, 0f);
			riftAway = Vector3.Normalize(riftAway);
			m_riftCenter = playerPos + riftAway * 3.5f + new Vector3(0f, 1f, 0f);
			FreezeHomingProjectiles();
			m_riftActive = true;
			m_riftTimer = 3.5f;
			m_riftInsideTimer = 0f;
			m_riftParticleTimer = 0f;
			m_riftHasHit = false;
			PhantomRubyParticleSystem.Spawn(m_subsystemParticles, m_riftCenter, PhantomRubyParticleSystem.PhantomEffect.Vortex, PhantomDark, 40, 4f, 0.5f, 1f);
			PlayPose(InfinitePose.RiftPush, 3.5f);
			PlaySoundAt("Audio/Shapeshift", m_riftCenter);
		}

		private void UpdateRift(float dt)
		{
			if (!m_riftActive) return;
			m_riftTimer -= dt;
			m_riftParticleTimer -= dt;
			if (m_riftParticleTimer <= 0f)
			{
				m_riftParticleTimer = 0.12f;
				PhantomRubyParticleSystem.Spawn(m_subsystemParticles, m_riftCenter, PhantomRubyParticleSystem.PhantomEffect.Vortex, PhantomDark, 8, 3f, 0.4f, 0.8f);
			}
			Vector3 playerPos = TargetCreature.ComponentBody.Position;
			Vector3 toRift = m_riftCenter - playerPos;
			float dist = toRift.Length();
			if (dist > 1.4f)
			{
				// Jalón debil y con tope: si corres en contra, escapas. Antes 12 sin tope te arrastraba si o si.
				if (dist < 10f)
				{
					Vector3 pullDir = Vector3.Normalize(toRift);
					pullDir.Y = 0f;
					float towardSpeed = Vector3.Dot(TargetCreature.ComponentBody.Velocity, pullDir);
					if (towardSpeed < 4f)
						TargetCreature.ComponentBody.Velocity += pullDir * 7f * dt;
				}
				m_riftInsideTimer = 0f;
			}
			else
			{
				m_riftInsideTimer += dt;
				if (!m_riftHasHit && m_riftInsideTimer > 1.0f)
				{
					m_riftHasHit = true;
					Vector3 away = playerPos - m_riftCenter;
					away.Y = 0.6f;
					if (away.LengthSquared() < 0.01f) away = new Vector3(0f, 1f, 0f);
					away = Vector3.Normalize(away);
					DealDamageToPlayer(RiftDamage, LanguageControl.Get("ComponentInfiniteBossCombat", 4), away, 10f);
					PhantomRubyParticleSystem.Spawn(m_subsystemParticles, m_riftCenter, PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomDark, 40, 5f, 0.5f, 0.8f);
					m_riftActive = false;
					return;
				}
			}
			if (m_riftTimer <= 0f) m_riftActive = false;
		}

		// ===== 7. V. MAXIMUM OVERDRIVE (Fortress) =====
		// Carga 0.9s (aviso claro) -> embestida recta -> 2s vendido.
		// Si esquivas a un lado, lo castigas. Si te quedas, te pega fuerte.
		private void StartOverdrive()
		{
			m_overdriveStage = OverdriveStage.Charging;
			m_overdriveTimer = 0.9f;
			m_overdriveParticleTimer = 0f;
			Vector3 playerPos = TargetCreature.ComponentBody.Position;
			Vector3 dir = playerPos - m_infiniteBody.Position;
			dir.Y = 0f;
			if (dir.LengthSquared() < 0.01f) dir = new Vector3(0f, 0f, 1f);
			m_overdriveDir = Vector3.Normalize(dir);
			SetChaseSuppressed(true);
			FreezeHomingProjectiles();
			m_infiniteBody.Velocity = Vector3.Zero;
			PlaySoundAt("Audio/Shapeshift", m_infiniteBody.Position);
			PlayPose(InfinitePose.OverdriveCharge, 0.9f);
		}

		private void UpdateOverdrive(float dt)
		{
			if (m_overdriveStage == OverdriveStage.None) return;
			m_overdriveTimer -= dt;
			m_overdriveParticleTimer -= dt;

			if (m_overdriveStage == OverdriveStage.Charging)
			{
				// Se queda quieto cargando, particulas convergen a el.
				m_infiniteBody.Velocity = Vector3.Zero;
				if (m_overdriveParticleTimer <= 0f)
				{
					m_overdriveParticleTimer = 0.1f;
					PhantomRubyParticleSystem.Spawn(m_subsystemParticles, m_infiniteBody.Position + new Vector3(0f, 1f, 0f), PhantomRubyParticleSystem.PhantomEffect.Vortex, PhantomRed, 10, 4f, 0.45f, 0.6f);
					// Linea de hacia donde va a embestir: la ves durante la carga y te sales de lado.
					for (float d = 2f; d <= 8f; d += 2f)
						PhantomRubyParticleSystem.Spawn(m_subsystemParticles, m_infiniteBody.Position + m_overdriveDir * d + new Vector3(0f, 0.5f, 0f), PhantomRubyParticleSystem.PhantomEffect.Trail, PhantomRed, 2, 1f, 0.3f, 0.4f);
				}
				if (m_overdriveTimer <= 0f)
				{
					m_overdriveStage = OverdriveStage.Dashing;
					PlayPose(InfinitePose.OverdriveDash, 0.5f);
					m_overdriveTimer = 0.5f;
					// SIN reapuntar: direccion bloqueada al empezar la carga. Antes reapuntaba aqui y tu paso lateral no servia.
					m_infiniteBody.Velocity = m_overdriveDir * 18f;
					LockFaceToDir(m_overdriveDir);
					PlaySoundAt("Audio/Shapeshift", m_infiniteBody.Position);
				}
				return;
			}

			if (m_overdriveStage == OverdriveStage.Dashing)
			{
				m_infiniteBody.Velocity = m_overdriveDir * 18f;
				if (m_overdriveParticleTimer <= 0f)
				{
					m_overdriveParticleTimer = 0.05f;
					PhantomRubyParticleSystem.Spawn(m_subsystemParticles, m_infiniteBody.Position + new Vector3(0f, 1f, 0f), PhantomRubyParticleSystem.PhantomEffect.Trail, PhantomRed, 6, 2f, 0.4f, 0.4f);
				}
				float dist = Vector3.Distance(m_infiniteBody.Position, TargetCreature.ComponentBody.Position);
				if (dist < 1.5f)
				{
					Vector3 knock = TargetCreature.ComponentBody.Position - m_infiniteBody.Position;
					knock.Y = 0.5f;
					if (knock.LengthSquared() > 0.01f) knock = Vector3.Normalize(knock);
					DealDamageToPlayer(OverdriveDamage, LanguageControl.Get("ComponentInfiniteBossCombat", 5), knock, 12f);
					EnterOverdriveRecover();
					return;
				}
				if (m_overdriveTimer <= 0f) EnterOverdriveRecover();
				return;
			}

			if (m_overdriveStage == OverdriveStage.Recovering)
			{
				m_infiniteBody.Velocity = Vector3.Zero;
				if (m_overdriveParticleTimer <= 0f)
				{
					m_overdriveParticleTimer = 0.3f;
					PhantomRubyParticleSystem.Spawn(m_subsystemParticles, m_infiniteBody.Position + new Vector3(0f, 1f, 0f), PhantomRubyParticleSystem.PhantomEffect.Trail, PhantomPink, 4, 1f, 0.3f, 0.5f);
				}
				if (m_overdriveTimer <= 0f)
				{
					m_overdriveStage = OverdriveStage.None;
					m_overdriveCooldown = 10f;
					SetChaseSuppressed(true);
				}
				return;
			}
		}

		private void EnterOverdriveRecover()
		{
			PlayPose(InfinitePose.OverdriveRecover, OverdriveRecoverTime);
			m_overdriveStage = OverdriveStage.Recovering;
			m_overdriveTimer = OverdriveRecoverTime;
			m_infiniteBody.Velocity = Vector3.Zero;
			PhantomRubyParticleSystem.Spawn(m_subsystemParticles, m_infiniteBody.Position + new Vector3(0f, 1f, 0f), PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomRed, 30, 4f, 0.45f, 0.7f);
		}

		// ===== PROYECTILES =====
		private void UpdateProjectiles(float dt)
		{
			if (m_projectiles.Count == 0) return;
			Vector3 playerChest = TargetCreature.ComponentBody.Position + new Vector3(0f, 1f, 0f);
			for (int i = m_projectiles.Count - 1; i >= 0; i--)
			{
				Projectile p = m_projectiles[i];
				p.Life -= dt;
				p.TrailTimer -= dt;
				if (p.TrailTimer <= 0f)
				{
					p.TrailTimer = 0.1f;
					PhantomRubyParticleSystem.Spawn(m_subsystemParticles, p.Position, PhantomRubyParticleSystem.PhantomEffect.Trail, PhantomRed, 3, 1f, 0.3f, 0.4f);
				}
				if (p.IsHoming)
				{
					p.HomingAge += dt;
					// 1) 0.35s recto al salir: ves a donde va. 2) Despues de HomingTime deja de perseguir y sigue recto.
					// 3) Giro con TOPE de grados/seg: antes el lerp (desired-Velocity)*3*dt lo hacia girar casi instantaneo
					// y te seguia aunque te echaras a un lado. Ahora un quiebro lateral si lo deja atras.
					if (p.HomingAge > p.HomingTime) p.IsHoming = false;
					else if (p.HomingAge > 0.35f)
					{
						Vector3 toPlayer = playerChest - p.Position;
						if (toPlayer.LengthSquared() > 0.01f)
						{
							// Sesgo horizontal: no pica en picado a tus pies, se queda a altura de pecho.
							toPlayer.Y *= 0.35f;
							Vector3 desiredDir = Vector3.Normalize(toPlayer);
							Vector3 curDir = p.Velocity.LengthSquared() > 0.01f ? Vector3.Normalize(p.Velocity) : desiredDir;
							float dot = MathUtils.Clamp(Vector3.Dot(curDir, desiredDir), -1f, 1f);
							float angle = MathF.Acos(dot);
							float maxTurn = MathUtils.DegToRad(HomingCubeTurnMaxDegPerSec) * dt;
							Vector3 newDir = desiredDir;
							if (angle > maxTurn && angle > 0.001f)
							{
								float tt = maxTurn / angle;
								newDir = Vector3.Normalize(curDir * (1f - tt) + desiredDir * tt);
							}
							p.Velocity = newDir * HomingCubeSpeed;
						}
					}
				}
				p.Position += p.Velocity * dt;

				float dist = Vector3.Distance(p.Position, playerChest);
				if (dist < p.Radius)
				{
					Vector3 knock = playerChest - p.Position;
					knock.Y = 0.3f;
					if (knock.LengthSquared() > 0.01f) knock = Vector3.Normalize(knock);
					DealDamageToPlayer(p.Damage, p.Cause, knock, 6f);
					PhantomRubyParticleSystem.Spawn(m_subsystemParticles, p.Position, PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomRed, 20, 4f, 0.4f, 0.6f);
					m_projectiles.RemoveAt(i);
					continue;
				}
				if (p.Life <= 0f)
				{
					PhantomRubyParticleSystem.Spawn(m_subsystemParticles, p.Position, PhantomRubyParticleSystem.PhantomEffect.Burst, PhantomDark, 12, 3f, 0.35f, 0.5f);
					m_projectiles.RemoveAt(i);
				}
			}
		}

		// ===== ANIMACIONES: maquina de poses =====
		private void PlayPose(InfinitePose pose, float duration)
		{
			m_currentPose = pose;
			m_poseTimer = duration;
			m_poseDuration = MathUtils.Max(duration, 0.01f);
		}

		private void UpdatePose(float dt)
		{
			if (m_currentPose == InfinitePose.None) return;
			// MODO ALIADO: no existe LevitateIdle.
			// Idle = animacion normal vanilla (parado / caminar por Locomotion).
			// Persiguiendo = animacion normal vanilla (caminar + punch del Chase).
			// Solo las poses de CASTEo pisan al vanilla, y al terminar vuelven a None.
			// ANTES: al terminar el primer cast caia a LevitateIdle 9999f y se quedaba ahi para
			// siempre: ApplyInfinitePose pisaba piernas (0,0) y manos, asi que nunca se veia caminar.
			if (IsAllyMode)
			{
				if (m_currentPose == InfinitePose.LevitateIdle) { PlayPose(InfinitePose.None, 0f); return; }
				// En aliado el timer SI corre durante Overdrive/Rift: cada etapa pisa su propia pose
				// (Charge 0.9 / Dash 0.5 / Recover 2.0 / Rift 3.5), y al terminar la etapa la pose
				// ya expiro y vuelve a None = vanilla al instante. Si lo congelaramos como en duelo,
				// Recover se quedaria 2s extra con las manos caidas en vez de volver a perseguir.
				m_poseTimer -= dt;
				if (m_poseTimer <= 0f) PlayPose(InfinitePose.None, 0f);
				return;
			}
			// DUELO: si levita siempre, como en Forces.
			if (m_currentPose == InfinitePose.LevitateIdle) return;
			m_poseTimer -= dt;
			if (m_poseTimer <= 0f)
			{
				if (m_overdriveStage != OverdriveStage.None) return;
				if (m_riftActive) return;
				PlayPose(InfinitePose.LevitateIdle, 9999f);
			}
		}

		private void DriveLegacyModel()
		{
			if (m_creatureModel == null) return;
			try
			{
				// Aliado sin pose = animacion normal: soltar la mano que quedo en +0.9 del ultimo cast.
				// AttackOrder NO se toca: lo usa el Chase para el punch melee persiguiendo.
				if (IsAllyMode && m_currentPose == InfinitePose.None) m_creatureModel.AimHandAngleOrder = 0f;
				if (m_currentPose == InfinitePose.Slash) m_creatureModel.AttackOrder = true;
				// AimHandAngleOrder = mano ADELANTE en vanilla (positivo = adelante, igual que el poke del miner).
				// Cubos / Lanza / Rift salen con la mano adelante en el fallback. La animacion completa
				// la pone ComponentMinecraftHumanModel.ApplyInfinitePose(), esto es solo si no esta ese modelo.
				if (m_currentPose == InfinitePose.CastCubes || m_currentPose == InfinitePose.CastSpear || m_currentPose == InfinitePose.RiftPush) m_creatureModel.AimHandAngleOrder = 0.9f;
			}
			catch { }
		}

		// ===== HOVER (Forces) : flotar, mantener distancia, derivar de lado =====
		// En Forces Infinite NUNCA camina a pegarte. Bout 1: flota delante de Sonic mientras tu lo persigues.
		// Bout 2 Metropolis: flota encima del Avatar, tira cubos teledirigidos y muros, se va al fondo.
		// Bout 3 Fortress: flota delante y a veces se queda flotando sin enemigos alrededor.
		// Por eso "no se mueve" en Fase 1 y 2 ES casi canon. Lo que estaba mal en el mod era:
		// - el Chase lo hacia CORRER a melee (no Forces) y luego frenar en seco en Wall/Rift/PhaseShift,
		// - con Velocity = Zero, sin deriva ni bob, se veia pegado / glitcheado, no flotando.
		// Ahora el Hover corre SIEMPRE (incluso durante Muro y Rift, a mitad de velocidad) y el Chase queda OFF todo el duelo.
		// Solo se pausa en: cambio de fase (power-up quieto, canon), carga de Spear (apuntar quieto) y Overdrive (su propio dash).
		private void UpdateHover(float dt)
		{
			if (TargetCreature == null || m_infiniteBody == null) return;
			if (m_phaseShiftTimer > 0f) return;
			if (m_overdriveStage != OverdriveStage.None) return;
			if (m_spearPending) return;
			m_hoverTime += dt;
			m_hoverStrafeTimer -= dt;
			if (m_hoverStrafeTimer <= 0f) { m_hoverStrafeDir = -m_hoverStrafeDir; m_hoverStrafeTimer = 2.5f + m_random.Float(0f, 2f); }
			Vector3 playerPos = TargetCreature.ComponentBody.Position;
			Vector3 myPos = m_infiniteBody.Position;
			Vector3 toPlayer = playerPos - myPos;
			float dist = new Vector3(toPlayer.X, 0f, toPlayer.Z).Length();
			if (dist < 0.01f) return;
			Vector3 away = new Vector3(-toPlayer.X, 0f, -toPlayer.Z);
			away = Vector3.Normalize(away);
			Vector3 toward = new Vector3(toPlayer.X, 0f, toPlayer.Z);
			toward = Vector3.Normalize(toward);
			Vector3 strafe = new Vector3(-toward.Z, 0f, toward.X);
			// Ventana de melee: cuando logras pegarte (< 3.5), Infinite SE PLANTA 1.2s para que le pegues.
			// Antes, en cuanto te acercabas el Hover lo alejaba y nunca podias quedarte a melee:
			// todo el duelo era correr detras de el sin poder pegar un poke quieto. Solo se abre al
			// ENTRAR a melee: si te quedas pegado no se reabre, asi despues de la ventana si huye
			// y tenes que volver a entrar para otra. Si te empuja fuera con un golpe, tambien cuenta.
			bool inMelee = dist < 3.5f;
			if (inMelee && !m_wasInMelee) m_meleeStandTimer = 1.2f;
			m_wasInMelee = inMelee;
			Vector3 desired = Vector3.Zero;
			if (m_meleeStandTimer > 0f)
			{
				m_meleeStandTimer -= dt;
				// Solo deriva lento de lado + bob, SIN huir ni acercarse. Que se quede ahi para que le pegues.
				desired += strafe * 0.8f;
			}
			else
			{
				// Mas cerca que antes (7 / 6.5 / 6 en vez de 8.5 / 8 / 7): menos carrera para llegar a melee.
				// Huida mas lenta (2.0 en vez de 2.6): si te acercas, lo alcanzas; no te hace correr todo el duelo.
				float ideal = m_phase == BossPhase.Phase1 ? 7f : (m_phase == BossPhase.Phase2 ? 6.5f : 6f);
				if (dist < ideal - 1f) desired += away * 2.0f;
				else if (dist > ideal + 1f) desired += toward * 2.0f;
				desired += strafe * (1.6f * m_hoverStrafeDir);
			}
			float targetY = playerPos.Y + 1f;
			float yDiff = targetY - myPos.Y;
			desired.Y = yDiff * 1.5f + MathF.Sin(m_hoverTime * 2.2f) * 0.6f;
			if (m_wallTelegraphing || m_riftActive) desired *= 0.5f;
			try
			{
				// NO poner Locomotion.FlyOrder: eso le devuelve el giro a Locomotion y
				// Locomotion.Update (despues de nosotros) reescribe Rotation y nos gira.
				// Solo Body.Velocity directo: BossCombat es el unico que mueve.
				if (m_locomotion != null) { m_locomotion.FlyOrder = null; m_locomotion.WalkOrder = null; m_locomotion.TurnOrder = Vector2.Zero; }
				if (m_pathfinding != null) m_pathfinding.Stop();
				m_infiniteBody.Velocity = desired;
				m_infiniteBody.IsGravityEnabled = false;
			}
			catch { }
		}


		// ===== MIRAR AL JUGADOR TODO EL TIEMPO (no solo al castear) =====
		// ANTES: FacePlayer() solo se llamaba al empezar un cast + 0.35s de Spear / 0.15s de Cubos.
		// Entre ataques (2.8s en Fase 1), durante Muro (1.2s), Rift (3.5s) y Hover, NADIE lo giraba.
		// El Hover lo movia de lado, pero la cara quedaba con el yaw viejo -> se veia mirando a otro lado
		// aunque los proyectiles si iban a ti. Despues de cada teleport (PhaseShift, Phantom, Slash)
		// tampoco lo giraba, asi que quedaba mirando para atras.
		// AHORA: FacePlayerSmooth corre CADA frame al final de Update (ultima escritura de Rotation),
		// con giro suave (10 rad/s) para que no haga snap brusco. En Dash de Overdrive mira a la
		// direccion del dash, no al jugador (si no, se ve cruzado mientras embiste).
		// ===== CARA FIJA DURANTE ATAQUES (no girar mientras castea) =====
		// ANTES: FacePlayerSmooth corria CADA frame, tambien durante Muro (1.2s), Rift (3.5s), Overdrive, etc.
		// Si te movias de lado en medio del cast, Infinite te seguia girando el cuerpo entero -> se veia
		// que "se gira cuando hace sus ataques en vez de estar viendo".
		// En Forces cuando castea SE PLANTA: mira al jugador al empezar el cast y SE QUEDA mirando ahi,
		// no lo persigue con la cara. El giro suave solo va en idle / Hover.
		// AHORA: al empezar un ataque se hace LockFaceNow() (snap a ti + guarda ese yaw). Mientras busy,
		// HoldFaceLocked() mantiene ese yaw fijo y pone TurnOrder en Zero para que Locomotion no lo gire.
		// Cuando termina el ataque se desbloquea y vuelve a seguirte suave en idle.
		// Excepcion Overdrive: en Dash el yaw bloqueado es la direccion del dash, no tu posicion,
		// para que no se cruce mientras embiste. En Recover se queda mirando a donde embistio, vendido.
		private bool m_faceLocked;
		private float m_lockedYaw;
		private void LockFaceNow()
		{
			FacePlayer();
			m_lockedYaw = m_infiniteBody.Rotation.ToYawPitchRoll().X;
			m_faceLocked = true;
		}
		private void HoldFaceLocked()
		{
			if (m_infiniteBody == null) return;
			m_infiniteBody.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, m_lockedYaw);
			if (IsAllyMode) { UpdateHeadLook(); return; } // no parar Pathfinding: el Chase sigue persiguiendo
			try { if (m_pathfinding != null) m_pathfinding.Stop(); } catch { }
			try { if (m_locomotion != null) { m_locomotion.TurnOrder = Vector2.Zero; m_locomotion.WalkOrder = null; m_locomotion.FlyOrder = null; } } catch { }
			UpdateHeadLook();
		}
		private void LockFaceToDir(Vector3 dir)
		{
			dir.Y = 0f;
			if (dir.LengthSquared() < 0.01f) return;
			dir = Vector3.Normalize(dir);
			m_lockedYaw = MathF.Atan2(-dir.X, -dir.Z);
			m_faceLocked = true;
			HoldFaceLocked();
		}


		private void FacePlayerSmooth(float dt, float turnSpeed)
		{
			if (TargetCreature == null || m_infiniteBody == null) return;
			Vector3 dir;
			if (m_overdriveStage == OverdriveStage.Dashing)
			{
				dir = m_overdriveDir;
				dir.Y = 0f;
				if (dir.LengthSquared() < 0.01f) return;
				dir = Vector3.Normalize(dir);
			}
			else
			{
				dir = TargetCreature.ComponentBody.Position - m_infiniteBody.Position;
				dir.Y = 0f;
				if (dir.LengthSquared() < 0.01f) return;
				dir = Vector3.Normalize(dir);
			}
			float targetYaw = MathF.Atan2(-dir.X, -dir.Z);
			float currentYaw = m_infiniteBody.Rotation.ToYawPitchRoll().X;
			// Camino corto SIEMPRE: Atan2(sin,cos) da el delta en [-PI,PI].
			// Con Remainder, si el delta salia >PI, giraba casi 360 grados ("se da vuelta")
			// en vez de dar el pasito de 10 grados hacia ti. En cast no se veia porque HoldFaceLocked
			// pone el yaw directo, sin Remainder; en idle si se veia el giro largo.
			float delta = MathF.Atan2(MathF.Sin(targetYaw - currentYaw), MathF.Cos(targetYaw - currentYaw));
			float step = MathUtils.Clamp(delta, -turnSpeed * dt, turnSpeed * dt);
			float newYaw = currentYaw + step;
			m_infiniteBody.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, newYaw);
			if (!IsAllyMode)
			{
				if (!IsAllyMode)
				{
					try { if (m_pathfinding != null) m_pathfinding.Stop(); } catch { }
					try { if (m_locomotion != null) { m_locomotion.TurnOrder = Vector2.Zero; m_locomotion.WalkOrder = null; m_locomotion.FlyOrder = null; } } catch { }
				}
			}
			UpdateHeadLook();
		}


		// ===== CARGA / DISPARO RETRASADO + MIRAR AL JUGADOR =====
		// Si el cuerpo esta girado cuando castea, "adelante" del modelo apunta a otro lado y se ve atras.
		// Por eso cada cast hace FacePlayer() al empezar y, en la lanza, cada frame durante la carga.
		// Forward en Engine = (-sin(yaw), 0, -cos(yaw)), por eso yaw = Atan2(-dx, -dz).
		private void FacePlayer()
		{
			if (TargetCreature == null || m_infiniteBody == null) return;
			try
			{
				Vector3 toPlayer = TargetCreature.ComponentBody.Position - m_infiniteBody.Position;
				toPlayer.Y = 0f;
				if (toPlayer.LengthSquared() < 0.01f) return;
				toPlayer = Vector3.Normalize(toPlayer);
				float yaw = MathF.Atan2(-toPlayer.X, -toPlayer.Z);
				m_infiniteBody.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
				if (!IsAllyMode)
				{
					try { if (m_pathfinding != null) m_pathfinding.Stop(); } catch { }
					try { if (m_locomotion != null) { m_locomotion.TurnOrder = Vector2.Zero; m_locomotion.WalkOrder = null; m_locomotion.FlyOrder = null; } } catch { }
				}
			}
			catch { }
		}
		private void UpdatePendingSpear(float dt)
		{
			if (!m_spearPending) return;
			// No FacePlayer() aqui: si no, gira persiguiendo en medio de la carga. Se queda con la cara del inicio del cast.
			// Linea de punteria: ves por donde va a pasar la lanza antes de que salga.
			m_spearAimTimer -= dt;
			if (m_spearAimTimer <= 0f)
			{
				m_spearAimTimer = 0.1f;
				Vector3 spearStart = m_infiniteBody.Position + new Vector3(0f, 1.2f, 0f);
				for (float d = 1f; d <= 6f; d += 1.5f)
					PhantomRubyParticleSystem.Spawn(m_subsystemParticles, spearStart + m_spearDir * d, PhantomRubyParticleSystem.PhantomEffect.Trail, PhantomPink, 2, 1f, 0.3f, 0.4f);
			}
			m_spearTimer -= dt;
			if (m_spearTimer > 0f) return;
			m_spearPending = false;
			SetChaseSuppressed(true);
			FireEnergySpear();
		}
		private void UpdatePendingCubes(float dt)
		{
			if (!m_cubesPending) return;
			// No FacePlayer() aqui: cara bloqueada durante el cast.
			m_cubesTimer -= dt;
			if (m_cubesTimer > 0f) return;
			// Escalonado: 1 cubo cada 0.14s. Antes salian todos juntos y llegaban como un solo golpe imposible de esquivar.
			SpawnOneHomingCube();
			m_cubesSpawned++;
			if (m_cubesSpawned >= m_pendingCubesCount) m_cubesPending = false;
			else m_cubesTimer = 0.14f;
		}

		// ===== HELPERS =====
		// Devuelve false si la gracia de esquive bloqueo el golpe: el proyectil sigue sin hacer doble dano.
		private bool DealDamageToPlayer(float amount, string cause, Vector3 knockDir, float knockForce)
		{
			if (TargetCreature == null || TargetCreature.ComponentHealth == null) return false;
			if (TargetCreature.ComponentHealth.Health <= 0f) return false;
			if (m_playerGraceTimer > 0f) return false;
			m_playerGraceTimer = PlayerDodgeGraceTime;
			try
			{
				TargetCreature.ComponentHealth.Injure(amount, m_infinite, false, cause);
			}
			catch { }
			if (knockForce > 0f && TargetCreature.ComponentBody != null)
			{
				try { TargetCreature.ComponentBody.Velocity += knockDir * knockForce; } catch { }
			}
			return true;
		}

		// Sin solapamiento: cuando empieza un ataque comprometido (muro/rift/tajo/overdrive/lanza),
		// los cubos que aun vuelan dejan de perseguir y siguen recto. Asi no te cae un cubo encima
		// justo cuando estas esquivando el muro.
		private void FreezeHomingProjectiles()
		{
			for (int i = 0; i < m_projectiles.Count; i++) m_projectiles[i].IsHoming = false;
		}
		private bool AnyHomingProjectile()
		{
			for (int i = 0; i < m_projectiles.Count; i++) if (m_projectiles[i].IsHoming) return true;
			return false;
		}

		// ===== MATAR MOVIMIENTO VANILLA (la causa real del "se gira") =====
		// Antes SetChaseSuppressed solo ponia Suppressed=true. Eso NO basta:
		// - StopAttack() en NewChase NO llama Pathfinding.Stop(). El Destination queda en la
		//   ultima posicion del jugador y Pathfinding.Update sigue poniendo
		//   Locomotion.TurnOrder / WalkOrder cada frame para girar hacia ahi.
		// - Locomotion.Update corre DESPUES de BossCombat (mismo UpdateOrder.Default) y
		//   reescribe Body.Rotation desde ese TurnOrder. Por eso HoldFaceLocked se perdia:
		//   nosotros poniamos Rotation + TurnOrder=Zero, y Pathfinding/Locomotion lo
		//   pisaban despues en el mismo frame.
		// - Hover ponia Locomotion.FlyOrder = strafe, devolviendole el control de giro a Locomotion.
		// AHORA: cada frame se mata todo lo vanilla y solo BossCombat mueve (Body.Velocity directo).
		private void SetChaseSuppressed(bool suppressed)
		{
			// Modo aliado: el Chase manda. Suprimirlo dejaria a Infinite quieto sin perseguir.
			// Solo se permite des-suprimir (false), que es lo que hace StopCombat al terminar el duelo.
			if (IsAllyMode && suppressed) return;
			try { if (m_baseChase != null) m_baseChase.Suppressed = suppressed; } catch { }
			try { if (m_newChase != null) m_newChase.Suppressed = suppressed; } catch { }
			if (!suppressed) return;
			// Si lo suprimimos, que sea de verdad: sin target, sin AttackOrder, sin Pathfinding.
			try { if (m_baseChase != null) m_baseChase.StopAttack(); } catch { }
			try { if (m_newChase != null) m_newChase.StopAttack(); } catch { }
			try { if (m_pathfinding != null) m_pathfinding.Stop(); } catch { }
			try
			{
				if (m_locomotion != null)
				{
					m_locomotion.TurnOrder = Vector2.Zero;
					m_locomotion.WalkOrder = null;
					m_locomotion.FlyOrder = null;
					m_locomotion.SwimOrder = null;
				}
			}
			catch { }
			try { if (m_creatureModel != null) m_creatureModel.AttackOrder = false; } catch { }
		}
		// Cabeza mira al jugador sin girar el cuerpo. Body.Rotation es lo que bloqueamos, LookAtOrder solo mueve la cabeza.
		private void UpdateHeadLook()
		{
			try
			{
				if (m_creatureModel != null && TargetCreature != null && TargetCreature.ComponentBody != null)
					m_creatureModel.LookAtOrder = new Vector3?(TargetCreature.ComponentBody.Position + new Vector3(0f, 1.4f, 0f));
			}
			catch { }
		}

		private void PlaySoundAt(string sound, Vector3 pos)
		{
			if (m_subsystemAudio == null) return;
			try { m_subsystemAudio.PlaySound(sound, 1f, 0f, pos, 3f, true); } catch { }
		}
	}
}
