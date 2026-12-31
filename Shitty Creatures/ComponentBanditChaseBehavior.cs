using System;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentBanditChaseBehavior : ComponentBehavior, IUpdateable
	{
		// Propiedad específica del bandido
		public bool IsDrugTraffickerMode { get; set; }
		public bool IsFinalBoss { get; set; }

		// ===== Animación de LaBandida (solo lectura para el modelo) =====
		// El modelo no decide mecánicas: solo lee este estado.
		public enum LaBandidaGesture
		{
			Ninguno,
			Ordenar,
			CambioFase,
			Liberada
		}
		// ===== Animación de LaBandida vía OnAnimateModel (modloader) =====
		public ComponentHumanModel m_humanModel;
		private bool m_animInitialized;
		private LaBandidaPhase m_animLastPhase;
		private bool m_animWasSuppressed;
		private float m_animLastOrderTimer;
		private int m_animGesture; // 0 ninguno, 1 ordenar, 2 cambio de fase, 3 liberada
		private float m_animGestureTime;
		private float m_animGestureDuration;
		private float m_animFaceBlend;
		private float m_animCoverBlend;
		private float m_animDesperateBlend;
		private float m_animLateral;
		private float m_animRetreat;
		private float m_animAimBlend;
		private LaBandidaGesture m_laBandidaGesture;
		private float m_laBandidaGestureTime;
		private float m_laBandidaGestureDuration;
		private float m_tacticalLateralDistance;
		private float m_tacticalAwayDistance;

		public LaBandidaPhase LaBandidaCurrentPhase => m_laBandidaPhase;
		public float LaBandidaTacticalLateral => IsLaBandida && m_tacticalDestination != null ? m_strafeSide * MathUtils.Clamp(m_tacticalLateralDistance / 5f, 0f, 1f) : 0f;
		private bool IsLaBandida => IsFinalBoss || Entity?.ValuesDictionary?.DatabaseObject?.Name == "LaBandida";
		public bool IsLaBandidaFaceToFace => IsFinalBoss && Suppressed;
		public LaBandidaGesture LaBandidaCurrentGesture => m_laBandidaGestureTime > 0f ? m_laBandidaGesture : LaBandidaGesture.Ninguno;
		public float LaBandidaGesturePhase => m_laBandidaGestureDuration > 0f && m_laBandidaGestureTime > 0f ? 1f - m_laBandidaGestureTime / m_laBandidaGestureDuration : 0f;
		public float LaBandidaTacticalRetreat => IsLaBandida && m_tacticalDestination != null ? MathUtils.Clamp(m_tacticalAwayDistance / 10f, 0f, 1f) : 0f;

		private void StartLaBandidaGesture(LaBandidaGesture gesture, float duration)
		{
			if (!IsFinalBoss)
			{
				return;
			}
			m_laBandidaGesture = gesture;
			m_laBandidaGestureTime = duration;
			m_laBandidaGestureDuration = duration;
		}

		public enum LaBandidaPhase
		{
			Manda,
			SeCubre,
			SinSalida
		}

		private LaBandidaPhase m_laBandidaPhase = LaBandidaPhase.Manda;
		private Vector3? m_tacticalDestination;
		private float m_tacticalTime;
		private float m_tacticalCooldown;
		private float m_orderTimer = 2f;
		private float m_strafeSide = 1f;
		private bool m_orderAnnounced;

		private ComponentBanditHerdBehavior m_banditHerd;
		private SubsystemBanditInvasion m_subsystemBanditInvasion;

		// Campos copiados de ComponentChaseBehavior (sin hooks)
		private SubsystemGameInfo m_subsystemGameInfo;
		private SubsystemPlayers m_subsystemPlayers;
		private SubsystemSky m_subsystemSky;
		private SubsystemBodies m_subsystemBodies;
		private SubsystemTime m_subsystemTime;
		private SubsystemNoise m_subsystemNoise;

		private ComponentCreature m_componentCreature;
		private ComponentPathfinding m_componentPathfinding;
		private ComponentMiner m_componentMiner;
		private ComponentRandomFeedBehavior m_componentFeedBehavior;
		private ComponentCreatureModel m_componentCreatureModel;
		private ComponentFactors m_componentFactors;

		private DynamicArray<ComponentBody> m_componentBodies = new DynamicArray<ComponentBody>();
		private Random m_random = new Random();
		private StateMachine m_stateMachine = new StateMachine();

		private float m_dayChaseRange;
		private float m_nightChaseRange;
		private float m_dayChaseTime;
		private float m_nightChaseTime;
		private float m_chaseNonPlayerProbability;
		private float m_chaseWhenAttackedProbability;
		private float m_chaseOnTouchProbability;
		private CreatureCategory m_autoChaseMask;

		private float m_importanceLevel;
		private float m_targetUnsuitableTime;
		private float m_targetInRangeTime;
		private double m_nextUpdateTime;
		private ComponentCreature m_target;
		private float m_dt;
		private float m_range;
		private float m_chaseTime;
		private bool m_isPersistent;
		private float m_autoChaseSuppressionTime;

		// Parámetros configurables (iguales a los de la clase base)
		public float ImportanceLevelNonPersistent = 200f;
		public float ImportanceLevelPersistent = 200f;
		public float MaxAttackRange = 1.75f;
		public bool AllowAttackingStandingOnBody = true;
		public bool JumpWhenTargetStanding = true;
		public bool AttacksPlayer = true;
		public bool AttacksNonPlayerCreature = true;
		public float ChaseRangeOnTouch = 7f;
		public float ChaseTimeOnTouch = 7f;
		public float? ChaseRangeOnAttacked;
		public float? ChaseTimeOnAttacked;
		public bool? ChasePersistentOnAttacked;
		public float MinHealthToAttackActively = 0.4f;
		public bool Suppressed;
		public bool PlayIdleSoundWhenStartToChase = true;
		public bool PlayAngrySoundWhenChasing = true;
		public float TargetInRangeTimeToChase = 3f;

		// Propiedades IUpdateable
		public UpdateOrder UpdateOrder => UpdateOrder.Default;

		// Propiedad para acceder al objetivo
		public ComponentCreature Target => m_target;

		public override float ImportanceLevel => m_importanceLevel;

		// Métodos principales
		public virtual void Attack(ComponentCreature componentCreature, float maxRange, float maxChaseTime, bool isPersistent)
		{
			if (Suppressed) return;

			m_target = componentCreature;
			m_nextUpdateTime = 0.0;
			m_range = maxRange;
			m_chaseTime = maxChaseTime;
			m_isPersistent = isPersistent;
			m_importanceLevel = isPersistent ? ImportanceLevelPersistent : ImportanceLevelNonPersistent;
		}

		public virtual void StopAttack()
		{
			m_stateMachine.TransitionTo("LookingForTarget");
			IsActive = false;
			m_target = null;
			m_nextUpdateTime = 0.0;
			m_range = 0f;
			m_chaseTime = 0f;
			m_isPersistent = false;
			m_importanceLevel = 0f;
		}

		public void BeginFaceToFace(ComponentCreature target)
		{
			Attack(target, 999f, 999f, true);
			Suppressed = true;
			m_importanceLevel = ImportanceLevelPersistent;
			m_laBandidaGesture = LaBandidaGesture.Ninguno;   // <-- nuevo
			m_laBandidaGestureTime = 0f;                     // <-- nuevo
			m_laBandidaGestureDuration = 0f;                 // <-- nuevo
		}

		public void EndFaceToFace()
		{
			Suppressed = false;
			StartLaBandidaGesture(LaBandidaGesture.Liberada, 0.7f);   // <-- nuevo
			if (m_target != null)
			{
				Attack(m_target, 999f, 999f, true);
			}
		}

		public virtual void Update(float dt)
		{
			if (IsFinalBoss && m_laBandidaGestureTime > 0f)
			{
				m_laBandidaGestureTime -= dt;
				if (m_laBandidaGestureTime <= 0f)
				{
					m_laBandidaGestureTime = 0f;
					m_laBandidaGesture = LaBandidaGesture.Ninguno;
				}
			}
			if (Suppressed && IsFinalBoss && m_target != null)
			{
				m_importanceLevel = ImportanceLevelPersistent;
				m_componentCreature.ComponentCreatureModel.LookAtOrder = new Vector3?(m_target.ComponentCreatureModel.EyePosition);
				return;
			}
			if (Suppressed)
			{
				StopAttack();
			}
			m_autoChaseSuppressionTime -= dt;
			if (IsActive && m_target != null)
			{
				m_chaseTime -= dt;
				m_componentCreature.ComponentCreatureModel.LookAtOrder = new Vector3?(m_target.ComponentCreatureModel.EyePosition);

				if (IsTargetInAttackRange(m_target.ComponentBody))
				{
					m_componentCreatureModel.AttackOrder = true;
				}

				if (m_componentCreatureModel.IsAttackHitMoment)
				{
					Vector3 hitPoint;
					ComponentBody hitBody = GetHitBody(m_target.ComponentBody, out hitPoint);
					if (hitBody != null)
					{
						float chaseTimeBefore = m_chaseTime;
						float x = m_isPersistent ? m_random.Float(8f, 10f) : 2f;
						m_chaseTime = MathUtils.Max(m_chaseTime, x);
						m_componentMiner.Hit(hitBody, hitPoint, m_componentCreature.ComponentBody.Matrix.Forward);
						m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
					}
				}
			}

			if (IsFinalBoss)
			{
				UpdateLaBandidaTactics(dt);
			}

			if (m_subsystemTime.GameTime >= m_nextUpdateTime)
			{
				m_dt = m_random.Float(0.25f, 0.35f) + MathUtils.Min((float)(m_subsystemTime.GameTime - m_nextUpdateTime), 0.1f);
				m_nextUpdateTime = m_subsystemTime.GameTime + (double)m_dt;
				m_stateMachine.Update();
			}
		}

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			// Cargar propiedad del bandido
			IsDrugTraffickerMode = valuesDictionary.GetValue<bool>("IsDrugTraffickerMode", false);
			IsFinalBoss = valuesDictionary.GetValue<bool>("IsFinalBoss", false);

			// Inicializar subsistemas (igual que base)
			m_subsystemGameInfo = Project.FindSubsystem<SubsystemGameInfo>(true);
			m_subsystemPlayers = Project.FindSubsystem<SubsystemPlayers>(true);
			m_subsystemSky = Project.FindSubsystem<SubsystemSky>(true);
			m_subsystemBodies = Project.FindSubsystem<SubsystemBodies>(true);
			m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemNoise = Project.FindSubsystem<SubsystemNoise>(true);

			m_componentCreature = Entity.FindComponent<ComponentCreature>(true);
			m_componentPathfinding = Entity.FindComponent<ComponentPathfinding>(true);
			m_componentMiner = Entity.FindComponent<ComponentMiner>(true);
			m_componentFeedBehavior = Entity.FindComponent<ComponentRandomFeedBehavior>();
			m_componentCreatureModel = Entity.FindComponent<ComponentCreatureModel>(true);
			m_componentFactors = Entity.FindComponent<ComponentFactors>(true);

			// Cargar parámetros de persecución
			m_dayChaseRange = valuesDictionary.GetValue<float>("DayChaseRange");
			m_nightChaseRange = valuesDictionary.GetValue<float>("NightChaseRange");
			m_dayChaseTime = valuesDictionary.GetValue<float>("DayChaseTime");
			m_nightChaseTime = valuesDictionary.GetValue<float>("NightChaseTime");
			m_autoChaseMask = valuesDictionary.GetValue<CreatureCategory>("AutoChaseMask");
			m_chaseNonPlayerProbability = valuesDictionary.GetValue<float>("ChaseNonPlayerProbability");
			m_chaseWhenAttackedProbability = valuesDictionary.GetValue<float>("ChaseWhenAttackedProbability");
			m_chaseOnTouchProbability = valuesDictionary.GetValue<float>("ChaseOnTouchProbability");

			// Evento de colisión (copia exacta sin hooks)
			ComponentBody componentBody = m_componentCreature.ComponentBody;
			componentBody.CollidedWithBody = (Action<ComponentBody>)Delegate.Combine(componentBody.CollidedWithBody, new Action<ComponentBody>(delegate (ComponentBody body)
			{
				if (m_target == null && m_autoChaseSuppressionTime <= 0f && m_random.Float(0f, 1f) < m_chaseOnTouchProbability)
				{
					ComponentCreature componentCreature = body.Entity.FindComponent<ComponentCreature>();
					if (componentCreature != null)
					{
						bool isPlayer = m_subsystemPlayers.IsPlayer(body.Entity);
						bool isAutoChaseTarget = (componentCreature.Category & m_autoChaseMask) > (CreatureCategory)0;
						if ((AttacksPlayer && isPlayer && m_subsystemGameInfo.WorldSettings.GameMode > GameMode.Harmless) || (AttacksNonPlayerCreature && !isPlayer && isAutoChaseTarget))
						{
							Attack(componentCreature, ChaseRangeOnTouch, ChaseTimeOnTouch, false);
						}
					}
				}
				if (m_target != null && JumpWhenTargetStanding && body == m_target.ComponentBody && body.StandingOnBody == m_componentCreature.ComponentBody)
				{
					m_componentCreature.ComponentLocomotion.JumpOrder = 1f;
				}
			}));

			// Evento de daño (copia exacta sin hooks)
			ComponentHealth componentHealth = m_componentCreature.ComponentHealth;
			componentHealth.Injured = (Action<Injury>)Delegate.Combine(componentHealth.Injured, new Action<Injury>(delegate (Injury injury)
			{
				ComponentCreature attacker = injury.Attacker;
				if (m_random.Float(0f, 1f) < m_chaseWhenAttackedProbability)
				{
					bool persistent = false;
					float range, time;
					if (m_chaseWhenAttackedProbability >= 1f)
					{
						range = 30f;
						time = 60f;
						persistent = true;
					}
					else
					{
						range = 7f;
						time = 7f;
					}
					range = ChaseRangeOnAttacked.GetValueOrDefault(range);
					time = ChaseTimeOnAttacked.GetValueOrDefault(time);
					persistent = ChasePersistentOnAttacked.GetValueOrDefault(persistent);
					Attack(attacker, range, time, persistent);
				}
			}));

			// Configurar máquina de estados (sin hooks)
			m_stateMachine.AddState("LookingForTarget",
	delegate
	{
		m_importanceLevel = 0f;
		m_target = null;
	},
	delegate
	{
		if (IsActive)
		{
			m_stateMachine.TransitionTo("Chasing");
			return;
		}
		if (!Suppressed && m_autoChaseSuppressionTime <= 0f && (m_target == null || ScoreTarget(m_target) <= 0f) && (IsFinalBoss || m_componentCreature.ComponentHealth.Health > MinHealthToAttackActively))
		{
			m_range = ((m_subsystemSky.SkyLightIntensity < 0.2f) ? m_nightChaseRange : m_dayChaseRange);
			// ─── LÍNEA FALTANTE (estaba en ComponentChaseBehavior original) ───
			m_range *= m_componentFactors.GetOtherFactorResult("ChaseRange", false, false);
			// ───────────────────────────────────────────────────────────────
			ComponentCreature found = FindTarget();
			if (found != null)
			{
				m_targetInRangeTime += m_dt;
			}
			else
			{
				m_targetInRangeTime = 0f;
			}
			if (m_targetInRangeTime > TargetInRangeTimeToChase)
			{
				bool isDay = m_subsystemSky.SkyLightIntensity >= 0.1f;
				float maxRange = isDay ? (m_dayChaseRange + 6f) : (m_nightChaseRange + 6f);
				float maxChaseTime = isDay ? (m_dayChaseTime * m_random.Float(0.75f, 1f)) : (m_nightChaseTime * m_random.Float(0.75f, 1f));
				Attack(found, maxRange, maxChaseTime, !isDay);
			}
		}
	},
	null
);

			m_stateMachine.AddState("RandomMoving",
				delegate
				{
					m_componentPathfinding.SetDestination(new Vector3?(m_componentCreature.ComponentBody.Position + new Vector3(6f * m_random.Float(-1f, 1f), 0f, 6f * m_random.Float(-1f, 1f))), 1f, 1f, 0, false, true, false, null);
				},
				delegate
				{
					if (m_componentPathfinding.IsStuck || m_componentPathfinding.Destination == null)
					{
						m_stateMachine.TransitionTo("Chasing");
					}
					if (!IsActive)
					{
						m_stateMachine.TransitionTo("LookingForTarget");
					}
				},
				delegate
				{
					m_componentPathfinding.Stop();
				}
			);

			m_stateMachine.AddState("Chasing",
				delegate
				{
					m_subsystemNoise.MakeNoise(m_componentCreature.ComponentBody, 0.25f, 6f);
					if (PlayIdleSoundWhenStartToChase)
					{
						m_componentCreature.ComponentCreatureSounds.PlayIdleSound(false);
					}
					m_nextUpdateTime = 0.0;
				},
				delegate
				{
					if (!IsActive)
					{
						m_stateMachine.TransitionTo("LookingForTarget");
					}
					else if (m_chaseTime <= 0f)
					{
						m_autoChaseSuppressionTime = m_random.Float(10f, 60f);
						m_importanceLevel = 0f;
					}
					else if (m_target == null)
					{
						m_importanceLevel = 0f;
					}
					else if (m_target.ComponentHealth.Health <= 0f)
					{
						if (m_componentFeedBehavior != null)
						{
							m_subsystemTime.QueueGameTimeDelayedExecution(m_subsystemTime.GameTime + (double)m_random.Float(1f, 3f), delegate
							{
								if (m_target != null)
								{
									m_componentFeedBehavior.Feed(m_target.ComponentBody.Position);
								}
							});
						}
						m_importanceLevel = 0f;
					}
					else if (!m_isPersistent && m_componentPathfinding.IsStuck)
					{
						m_importanceLevel = 0f;
					}
					else if (m_isPersistent && m_componentPathfinding.IsStuck)
					{
						m_stateMachine.TransitionTo("RandomMoving");
					}
					else
					{
						if (ScoreTarget(m_target) <= 0f)
						{
							m_targetUnsuitableTime += m_dt;
						}
						else
						{
							m_targetUnsuitableTime = 0f;
						}
						if (m_targetUnsuitableTime > 3f)
						{
							m_importanceLevel = 0f;
						}
						else
						{
							int maxPathfindingPositions = 0;
							if (m_isPersistent)
							{
								maxPathfindingPositions = ((m_subsystemTime.FixedTimeStep != null) ? 2000 : 500);
							}
							BoundingBox bbSelf = m_componentCreature.ComponentBody.BoundingBox;
							BoundingBox bbTarget = m_target.ComponentBody.BoundingBox;
							Vector3 centerSelf = 0.5f * (bbSelf.Min + bbSelf.Max);
							Vector3 centerTarget = 0.5f * (bbTarget.Min + bbTarget.Max);
							float dist = Vector3.Distance(centerSelf, centerTarget);
							float offset = (dist < 4f) ? 0.2f : 0f;
							if (IsFinalBoss && m_tacticalDestination != null)
							{
								m_componentPathfinding.SetDestination(
												m_tacticalDestination,
												1f, 1.5f, maxPathfindingPositions, true, false, true, null);
							}
							else
							{
								m_componentPathfinding.SetDestination(
												new Vector3?(centerTarget + offset * dist * m_target.ComponentBody.Velocity),
												1f, 1.5f, maxPathfindingPositions, true, false, true, m_target.ComponentBody);
							}
							if (PlayAngrySoundWhenChasing && m_random.Float(0f, 1f) < 0.33f * m_dt)
							{
								m_componentCreature.ComponentCreatureSounds.PlayAttackSound();
							}
						}
					}
				},
				null
			);

			m_stateMachine.TransitionTo("LookingForTarget");

			// Inicialización específica del bandido
			m_banditHerd = Entity.FindComponent<ComponentBanditHerdBehavior>();
			m_subsystemBanditInvasion = Project.FindSubsystem<SubsystemBanditInvasion>(true);

			if (m_subsystemBanditInvasion != null)
			{
				bool globalInvasionActive = m_subsystemBanditInvasion.IsInvasionActive;
				if (IsDrugTraffickerMode != globalInvasionActive)
				{
					IsDrugTraffickerMode = globalInvasionActive;
					if (!globalInvasionActive)
						StopAttack();
				}
			}

			if (m_banditHerd != null)
				m_banditHerd.HerdName = "bandits";
		}

		public virtual ComponentCreature FindTarget()
		{
			Vector3 position = m_componentCreature.ComponentBody.Position;
			ComponentCreature result = null;
			float bestScore = 0f;
			m_componentBodies.Clear();
			m_subsystemBodies.FindBodiesAroundPoint(new Vector2(position.X, position.Z), m_range, m_componentBodies);
			for (int i = 0; i < m_componentBodies.Count; i++)
			{
				ComponentCreature componentCreature = m_componentBodies.Array[i].Entity.FindComponent<ComponentCreature>();
				if (componentCreature != null)
				{
					float num2 = ScoreTarget(componentCreature);
					if (num2 > bestScore)
					{
						bestScore = num2;
						result = componentCreature;
					}
				}
			}
			return result;
		}

		public virtual float ScoreTarget(ComponentCreature componentCreature)
		{
			float score = 0f;
			bool isPlayer = componentCreature.Entity.FindComponent<ComponentPlayer>() != null;
			bool isNotWaterCreature = m_componentCreature.Category != CreatureCategory.WaterPredator && m_componentCreature.Category != CreatureCategory.WaterOther;
			bool isPlayerTargetValid = componentCreature == Target || m_subsystemGameInfo.WorldSettings.GameMode > GameMode.Harmless;
			bool matchesAutoChaseMask = (componentCreature.Category & m_autoChaseMask) > (CreatureCategory)0;
			bool isNonPlayerTargetValid = componentCreature == Target || (matchesAutoChaseMask && MathUtils.Remainder(0.004999999888241291 * m_subsystemTime.GameTime + (double)((float)(GetHashCode() % 1000) / 1000f) + (double)((float)(componentCreature.GetHashCode() % 1000) / 1000f), 1.0) < (double)m_chaseNonPlayerProbability);

			// Verificar modo narcotraficante: perseguir jugador obsesivamente
			bool invasionActive = (m_subsystemBanditInvasion != null && m_subsystemBanditInvasion.IsInvasionActive);
			bool drugMode = IsDrugTraffickerMode || invasionActive;

			if (drugMode && isPlayer)
			{
				float num = Vector3.Distance(m_componentCreature.ComponentBody.Position, componentCreature.ComponentBody.Position);
				if (num < m_range)
				{
					return (m_range - num) * 1000f;
				}
				return 0f;
			}

			if (componentCreature != m_componentCreature && ((!isPlayer && isNonPlayerTargetValid) || (isPlayer && isPlayerTargetValid)) && componentCreature.Entity.IsAddedToProject && componentCreature.ComponentHealth.Health > 0f && (isNotWaterCreature || IsTargetInWater(componentCreature.ComponentBody)))
			{
				float num = Vector3.Distance(m_componentCreature.ComponentBody.Position, componentCreature.ComponentBody.Position);
				if (num < m_range)
				{
					score = m_range - num;
				}
			}
			return score;
		}

		public virtual bool IsTargetInWater(ComponentBody target)
		{
			return target.ImmersionDepth > 0f || (target.ParentBody != null && IsTargetInWater(target.ParentBody)) || (target.StandingOnBody != null && target.StandingOnBody.Position.Y < target.Position.Y && IsTargetInWater(target.StandingOnBody));
		}

		public virtual bool IsTargetInAttackRange(ComponentBody target)
		{
			if (IsBodyInAttackRange(target))
				return true;

			BoundingBox bbSelf = m_componentCreature.ComponentBody.BoundingBox;
			BoundingBox bbTarget = target.BoundingBox;
			Vector3 centerSelf = 0.5f * (bbSelf.Min + bbSelf.Max);
			Vector3 centerTarget = 0.5f * (bbTarget.Min + bbTarget.Max) - centerSelf;
			float dist = centerTarget.Length();
			Vector3 dir = centerTarget / dist;
			float halfWidth = 0.5f * (bbSelf.Max.X - bbSelf.Min.X + bbTarget.Max.X - bbTarget.Min.X);
			float halfHeight = 0.5f * (bbSelf.Max.Y - bbSelf.Min.Y + bbTarget.Max.Y - bbTarget.Min.Y);

			if (MathF.Abs(centerTarget.Y) < halfHeight * 0.99f)
			{
				if (dist < halfWidth + 0.99f && Vector3.Dot(dir, m_componentCreature.ComponentBody.Matrix.Forward) > 0.25f)
					return true;
			}
			else if (dist < halfHeight + 0.3f && MathF.Abs(Vector3.Dot(dir, Vector3.UnitY)) > 0.8f)
			{
				return true;
			}

			return (target.ParentBody != null && IsTargetInAttackRange(target.ParentBody)) ||
				   (AllowAttackingStandingOnBody && target.StandingOnBody != null && target.StandingOnBody.Position.Y < target.Position.Y && IsTargetInAttackRange(target.StandingOnBody));
		}

		public virtual bool IsBodyInAttackRange(ComponentBody target)
		{
			BoundingBox bbSelf = m_componentCreature.ComponentBody.BoundingBox;
			BoundingBox bbTarget = target.BoundingBox;
			Vector3 centerSelf = 0.5f * (bbSelf.Min + bbSelf.Max);
			Vector3 centerTarget = 0.5f * (bbTarget.Min + bbTarget.Max) - centerSelf;
			float dist = centerTarget.Length();
			Vector3 dir = centerTarget / dist;
			float halfWidth = 0.5f * (bbSelf.Max.X - bbSelf.Min.X + bbTarget.Max.X - bbTarget.Min.X);
			float halfHeight = 0.5f * (bbSelf.Max.Y - bbSelf.Min.Y + bbTarget.Max.Y - bbTarget.Min.Y);

			if (MathF.Abs(centerTarget.Y) < halfHeight * 0.99f)
			{
				if (dist < halfWidth + 0.99f && Vector3.Dot(dir, m_componentCreature.ComponentBody.Matrix.Forward) > 0.25f)
					return true;
			}
			else if (dist < halfHeight + 0.3f && MathF.Abs(Vector3.Dot(dir, Vector3.UnitY)) > 0.8f)
			{
				return true;
			}
			return false;
		}
		private void UpdateLaBandidaTactics(float dt)
		{
			if (m_target == null || m_componentCreature.ComponentHealth.Health <= 0f || m_target.ComponentHealth.Health <= 0f)
			{
				return;
			}

			float health = m_componentCreature.ComponentHealth.Health;
			ComponentPlayer player = m_target.Entity.FindComponent<ComponentPlayer>();

			if (m_laBandidaPhase == LaBandidaPhase.Manda && health <= 0.66f && health > 0.33f)
			{
				m_laBandidaPhase = LaBandidaPhase.SeCubre;
				if (player != null)
				{
					player.ComponentGui.DisplaySmallMessage(string.Format(LanguageControl.Get("SubsystemBanditInvasion", 3), m_componentCreature.DisplayName), new Color(255, 200, 0), false, true);
				}
				if (m_subsystemBanditInvasion != null)
				{
					m_subsystemBanditInvasion.SpawnFaceToFaceReinforcements();
				}
				OrderNearbyBandits();
				SetTacticalDestination(0f, 12f, 4f);
				StartLaBandidaGesture(LaBandidaGesture.CambioFase, 1.1f);
				m_tacticalCooldown = 4f;
			}
			else if (m_laBandidaPhase != LaBandidaPhase.SinSalida && health <= 0.33f)
			{
				m_laBandidaPhase = LaBandidaPhase.SinSalida;
				if (player != null)
				{
					player.ComponentGui.DisplaySmallMessage(string.Format(LanguageControl.Get("SubsystemBanditInvasion", 4), m_componentCreature.DisplayName), new Color(255, 50, 50), false, true);
				}
				if (m_subsystemBanditInvasion != null)
				{
					m_subsystemBanditInvasion.SpawnFaceToFaceReinforcements();
				}
				OrderNearbyBandits();
				SetTacticalDestination(6f, 0f, 2f);
				StartLaBandidaGesture(LaBandidaGesture.CambioFase, 1.1f);
				m_tacticalCooldown = 2f;
			}

			m_orderTimer -= dt;
			if (m_orderTimer <= 0f)
			{
				int ordered = OrderNearbyBandits();
				if (ordered > 0 && !m_orderAnnounced && player != null)
				{
					player.ComponentGui.DisplaySmallMessage(string.Format(LanguageControl.Get("SubsystemBanditInvasion", 2), m_componentCreature.DisplayName), new Color(255, 50, 50), false, true);
					m_orderAnnounced = true;
				}
				m_orderTimer = m_laBandidaPhase == LaBandidaPhase.SinSalida ? 8f : m_laBandidaPhase == LaBandidaPhase.SeCubre ? 10f : 14f;
			}

			m_tacticalCooldown -= dt;

			if (m_tacticalDestination != null)
			{
				m_tacticalTime -= dt;
				float destinationDistance = Vector3.Distance(m_componentCreature.ComponentBody.Position, m_tacticalDestination.Value);
				if (m_tacticalTime <= 0f || destinationDistance < 2f || m_componentPathfinding.IsStuck)
				{
					m_tacticalDestination = null;
				}
				return;
			}

			if (m_tacticalCooldown > 0f)
			{
				return;
			}

			Vector3 myPosition = m_componentCreature.ComponentBody.Position;
			Vector3 targetPosition = m_target.ComponentBody.Position;
			float distance = Vector3.Distance(myPosition, targetPosition);
			float desiredDistance = m_laBandidaPhase == LaBandidaPhase.SinSalida ? 7f : m_laBandidaPhase == LaBandidaPhase.SeCubre ? 17f : 15f;

			if (targetPosition.Y - myPosition.Y > 3.5f)
			{
				SetTacticalDestination(7f, 6f, 3f);
				m_tacticalCooldown = 4f;
			}
			else if (distance < desiredDistance - 2f)
			{
				SetTacticalDestination(5f, desiredDistance - distance, 2.5f);
				m_tacticalCooldown = m_laBandidaPhase == LaBandidaPhase.SinSalida ? 2f : 3.5f;
			}
			else if (distance <= desiredDistance + 4f)
			{
				SetTacticalDestination(5f, 0f, 2f);
				m_tacticalCooldown = m_laBandidaPhase == LaBandidaPhase.SinSalida ? m_random.Float(2f, 3f) : m_random.Float(3f, 5f);
			}
		}

		private int OrderNearbyBandits()
		{
			int ordered = 0;
			foreach (var body in m_subsystemBodies.Bodies)
			{
				if (body.Entity == null || body.Entity == Entity)
				{
					continue;
				}
				ComponentBanditChaseBehavior banditChase = body.Entity.FindComponent<ComponentBanditChaseBehavior>();
				if (banditChase == null)
				{
					continue;
				}
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (creature == null || creature.ComponentHealth.Health <= 0f)
				{
					continue;
				}
				if (Vector3.Distance(body.Position, m_componentCreature.ComponentBody.Position) > 45f)
				{
					continue;
				}
				banditChase.IsDrugTraffickerMode = true;
				banditChase.Attack(m_target, 999f, 999f, true);
				ordered++;
			}

			if (ordered > 0 && LaBandidaCurrentGesture != LaBandidaGesture.CambioFase)
			{
				StartLaBandidaGesture(LaBandidaGesture.Ordenar, 0.9f);
			}

			return ordered;
		}

		private void SetTacticalDestination(float lateralDistance, float awayDistance, float duration)
		{
			if (m_target == null)
			{
				return;
			}

			Vector3 myPosition = m_componentCreature.ComponentBody.Position;
			Vector3 toTarget = m_target.ComponentBody.Position - myPosition;
			toTarget.Y = 0f;
			if (toTarget.Length() < 0.01f)
			{
				return;
			}
			toTarget = Vector3.Normalize(toTarget);

			Vector3 away = toTarget * -1f;
			Vector3 side = new Vector3(-toTarget.Z, 0f, toTarget.X);
			m_strafeSide = -m_strafeSide;

			Vector3 destination = myPosition + side * (m_strafeSide * lateralDistance) + away * awayDistance;
			destination.Y = myPosition.Y;
			m_tacticalDestination = destination;
			m_tacticalLateralDistance = lateralDistance;
			m_tacticalAwayDistance = awayDistance;
			m_tacticalTime = duration;
		}

		public virtual ComponentBody GetHitBody(ComponentBody target, out Vector3 hitPoint)
		{
			Vector3 origin = m_componentCreature.ComponentBody.BoundingBox.Center();
			Vector3 v = target.BoundingBox.Center();
			Ray3 ray = new Ray3(origin, Vector3.Normalize(v - origin));
			BodyRaycastResult? result = m_componentMiner.Raycast<BodyRaycastResult>(ray, RaycastMode.Interaction, true, true, true, null);
			if (result != null && result.Value.Distance < MaxAttackRange &&
				(result.Value.ComponentBody == target || result.Value.ComponentBody.IsChildOfBody(target) || target.IsChildOfBody(result.Value.ComponentBody) ||
				(target.StandingOnBody == result.Value.ComponentBody && AllowAttackingStandingOnBody)))
			{
				hitPoint = result.Value.HitPoint();
				return result.Value.ComponentBody;
			}
			hitPoint = default(Vector3);
			return null;
		}

		private void StartAnimGesture(int gesture, float duration)
		{
			m_animGesture = gesture;
			m_animGestureTime = duration;
			m_animGestureDuration = duration;
		}

		private void UpdateLaBandidaAnimState(float dt)
		{
			if (!m_animInitialized)
			{
				m_animInitialized = true;
				m_animLastPhase = m_laBandidaPhase;
				m_animWasSuppressed = Suppressed;
				m_animLastOrderTimer = m_orderTimer;
			}
			else
			{
				if (m_laBandidaPhase != m_animLastPhase)
				{
					m_animLastPhase = m_laBandidaPhase;
					StartAnimGesture(2, 1.1f);
				}
				else if (m_animWasSuppressed && !Suppressed)
				{
					StartAnimGesture(3, 0.7f);
				}
				else if (m_orderTimer > m_animLastOrderTimer + 1f && m_animGesture != 2)
				{
					// m_orderTimer se resetea al ordenar: ese salto es la orden.
					StartAnimGesture(1, 0.9f);
				}
				m_animWasSuppressed = Suppressed;
				m_animLastOrderTimer = m_orderTimer;
			}
			if (m_animGestureTime > 0f)
			{
				m_animGestureTime -= dt;
				if (m_animGestureTime <= 0f)
				{
					m_animGestureTime = 0f;
					m_animGesture = 0;
				}
			}

			float lateralTarget = 0f;
			float retreatTarget = 0f;
			if (m_tacticalDestination != null && m_target != null)
			{
				Vector3 toTarget = m_target.ComponentBody.Position - m_componentCreature.ComponentBody.Position;
				toTarget.Y = 0f;
				if (toTarget.Length() > 0.01f)
				{
					toTarget = Vector3.Normalize(toTarget);
					Vector3 side = new Vector3(-toTarget.Z, 0f, toTarget.X);
					Vector3 offset = m_tacticalDestination.Value - m_componentCreature.ComponentBody.Position;
					offset.Y = 0f;
					lateralTarget = MathUtils.Clamp(Vector3.Dot(offset, side) / 5f, -1f, 1f);
					retreatTarget = MathUtils.Clamp(-Vector3.Dot(offset, toTarget) / 10f, 0f, 1f);
				}
			}

			m_animFaceBlend = MathUtils.Lerp(m_animFaceBlend, Suppressed && m_target != null ? 1f : 0f, MathUtils.Min(dt * 6f, 1f));
			m_animCoverBlend = MathUtils.Lerp(m_animCoverBlend, m_laBandidaPhase == LaBandidaPhase.SeCubre ? 1f : 0f, MathUtils.Min(dt * 2.5f, 1f));
			m_animDesperateBlend = MathUtils.Lerp(m_animDesperateBlend, m_laBandidaPhase == LaBandidaPhase.SinSalida ? 1f : 0f, MathUtils.Min(dt * 2.5f, 1f));
			m_animLateral = MathUtils.Lerp(m_animLateral, lateralTarget, MathUtils.Min(dt * 5f, 1f));
			m_animRetreat = MathUtils.Lerp(m_animRetreat, retreatTarget, MathUtils.Min(dt * 5f, 1f));
			m_animAimBlend = MathUtils.Lerp(m_animAimBlend, m_humanModel.m_aimHandAngle != 0f ? 1f : 0f, MathUtils.Min(dt * 8f, 1f));
		}

		public bool AnimateMechanics()
		{
			// Si usa el modelo nuevo, ese se encarga. Dos sistemas
			// peleando por m_*Angles = caminar raro.
			if (m_humanModel is ComponentNewHumanModel)
			{
				return false;
			}
			if (m_humanModel == null || m_componentCreature == null)
			{
				return false;
			}
			if (!IsFinalBoss && Entity?.ValuesDictionary?.DatabaseObject?.Name != "LaBandida")
			{
				return false;
			}
			if (m_humanModel.m_bodyBone == null || m_humanModel.m_headBone == null
					|| m_humanModel.m_hand1Bone == null || m_humanModel.m_hand2Bone == null
					|| m_humanModel.m_leg1Bone == null || m_humanModel.m_leg2Bone == null)
			{
				return false;
			}
			ComponentMount mount = m_humanModel.m_componentRider != null ? m_humanModel.m_componentRider.Mount : null;
			if (mount != null || m_humanModel.m_lieDownFactorModel != 0f
					|| m_componentCreature.ComponentHealth.Health <= 0f
					|| m_componentCreature.ComponentLocomotion.IsCreativeFlyEnabled)
			{
				return false;
			}

			float dt = m_subsystemTime.GameTimeDelta;
			float time = (float)m_subsystemTime.GameTime;
			UpdateLaBandidaAnimState(dt);

			// Pose base vanilla (AnimateCreatureFallback).
			Vector3 position = m_componentCreature.ComponentBody.Position;
			Vector3 rotation = m_componentCreature.ComponentBody.Rotation.ToYawPitchRoll();
			float walkSin = MathF.Sin(6.2831855f * m_humanModel.MovementAnimationPhase);
			position.Y += m_humanModel.Bob;
			rotation.X += m_humanModel.m_headingOffset;
			float noiseTime = (float)MathUtils.Remainder(0.75 * m_subsystemGameInfo.TotalElapsedGameTime + (double)(GetHashCode() & 65535), 10000.0);
			Vector2 head = new Vector2(
					Math.Clamp(MathUtils.Lerp(-0.3f, 0.3f, SimplexNoise.Noise(1.02f * noiseTime - 100f)) + m_componentCreature.ComponentLocomotion.LookAngles.X + m_componentCreature.ComponentLocomotion.LastTurnOrder.X + m_humanModel.m_headingOffset, -MathUtils.DegToRad(80f), MathUtils.DegToRad(80f)),
					Math.Clamp(MathUtils.Lerp(-0.3f, 0.3f, SimplexNoise.Noise(0.96f * noiseTime - 200f)) + m_componentCreature.ComponentLocomotion.LookAngles.Y, -MathUtils.DegToRad(45f), MathUtils.DegToRad(45f)));
			Vector2 hand1 = Vector2.Zero;
			Vector2 hand2 = Vector2.Zero;
			Vector2 leg1 = Vector2.Zero;
			Vector2 leg2 = Vector2.Zero;
			if (m_humanModel.MovementAnimationPhase != 0f)
			{
				hand1.X = -0.5f * walkSin;
				hand2.X = 0.5f * walkSin;
				leg1.X = m_humanModel.m_walkLegsAngle * walkSin;
				leg2.X = -leg1.X;
			}
			if (m_componentMiner != null)
			{
				float poking = MathF.Sin(MathF.Sqrt(m_componentMiner.PokingPhase) * 3.1415927f);
				hand2.X += m_componentMiner.ActiveBlockValue == 0 ? poking : 0.3f + poking;
			}
			float punch = m_humanModel.m_punchPhase != 0f ? -MathUtils.DegToRad(90f) * MathF.Sin(6.2831855f * MathUtils.Sigmoid(m_humanModel.m_punchPhase, 4f)) : 0f;
			if ((m_humanModel.m_punchCounter & 1) == 0)
			{
				hand1.X += punch;
			}
			else
			{
				hand2.X += punch;
			}
			if (m_humanModel.m_aimHandAngle != 0f)
			{
				hand1.X += 1.5f;
				hand1.Y += -0.7f;
				hand2.X += m_humanModel.m_aimHandAngle;
			}
			hand1.X += MathUtils.Lerp(-0.1f, 0.1f, SimplexNoise.Noise(noiseTime));
			hand1.Y += MathUtils.Lerp(0f, 0.15f, SimplexNoise.Noise(1.1f * noiseTime + 100f));
			hand2.X += MathUtils.Lerp(-0.1f, 0.1f, SimplexNoise.Noise(0.9f * noiseTime + 200f));
			hand2.Y -= MathUtils.Lerp(0f, 0.15f, SimplexNoise.Noise(1.05f * noiseTime + 300f));

			// Encima, la pose de LaBandida según sus mecánicas.
			float face = m_animFaceBlend;
			float cover = m_animCoverBlend;
			float desperate = m_animDesperateBlend;
			float lateral = m_animLateral;
			float retreat = m_animRetreat;
			float aim = m_animAimBlend;
			float handScale = 1f - MathUtils.Clamp(m_humanModel.m_punchFactor, 0f, 1f) * 0.7f;
			float breath = MathF.Sin(time * (1.6f + cover * 0.6f + desperate * 1.8f - face * 0.4f));
			float tremble = MathF.Sin(time * 27f) * 0.008f * desperate;
			float bodyPitch = 0.03f;
			float bodyRoll = 0f;

			float legSwingScale = 1f - cover * 0.2f + desperate * 0.2f;
			leg1.X *= legSwingScale;
			leg2.X *= legSwingScale;

			position.Y += breath * 0.008f * (1f + face * 0.5f);
			head.Y += breath * 0.015f - 0.03f;
			hand1.X += (0.15f + breath * 0.03f) * handScale;
			hand1.Y += 0.08f * handScale;
			hand2.X += breath * 0.03f * (1f - aim) * handScale;
			hand2.Y -= 0.08f * (1f - aim) * handScale;
			leg1.Y += 0.08f;
			leg2.Y -= 0.08f;

			if (face > 0.001f)
			{
				float crossed = face * (1f - aim) * handScale;
				bodyPitch -= 0.07f * face;
				rotation.X += 0.12f * face;
				head.X += 0.12f * face;
				head.Y += 0.11f * face;
				hand1.X += 0.55f * crossed;
				hand1.Y -= 0.63f * crossed;
				hand2.X += 0.35f * crossed;
				hand2.Y += 0.43f * crossed;
				leg1.X += 0.06f * face;
				leg2.X -= 0.06f * face;
				leg1.Y += 0.08f * face;
				leg2.Y -= 0.08f * face;
			}
			if (cover > 0.001f)
			{
				bodyPitch += 0.16f * cover;
				position.Y -= 0.07f * cover;
				head.Y += 0.14f * cover;
				hand1.X += 0.60f * cover * (1f - aim * 0.6f) * handScale;
				hand1.Y -= 0.35f * cover * handScale;
				hand2.X += 0.45f * cover * (1f - aim) * handScale;
				hand2.Y += 0.25f * cover * (1f - aim) * handScale;
				leg1.X += 0.18f * cover;
				leg2.X -= 0.14f * cover;
				leg1.Y += 0.06f * cover;
				leg2.Y -= 0.06f * cover;
			}
			if (desperate > 0.001f)
			{
				bodyPitch += 0.12f * desperate;
				position.Y -= 0.03f * desperate;
				position.Y += MathF.Abs(walkSin) * 0.03f * desperate;
				head.Y += 0.06f * desperate + tremble;
				hand1.X += (0.35f + tremble) * desperate * (1f - aim * 0.5f) * handScale;
				hand1.Y += 0.15f * desperate * handScale;
				hand2.X += 0.25f * desperate * (1f - aim) * handScale;
				leg1.Y += 0.04f * desperate;
				leg2.Y -= 0.04f * desperate;
			}
			if (MathF.Abs(lateral) > 0.001f)
			{
				bodyRoll += lateral * 0.09f;
				rotation.X -= lateral * 0.16f;
				head.X -= lateral * 0.16f;
				position.Y -= MathF.Abs(lateral) * 0.02f;
				hand1.Y += lateral * 0.12f * handScale;
				leg1.Y += lateral * 0.08f;
				leg2.Y -= lateral * 0.08f;
			}
			if (retreat > 0.001f)
			{
				bodyPitch -= retreat * 0.08f;
				head.Y -= retreat * 0.05f;
				hand1.X += retreat * 0.30f * (1f - aim * 0.5f) * handScale;
				leg1.X -= retreat * 0.12f;
				leg2.X += retreat * 0.12f;
				position.Y -= retreat * 0.02f;
			}
			if (m_animGesture != 0 && m_animGestureDuration > 0f)
			{
				float envelope = MathF.Sin(MathF.PI * (1f - m_animGestureTime / m_animGestureDuration)) * handScale;
				if (m_animGesture == 1)
				{
					hand1.X = MathUtils.Lerp(hand1.X, 1.9f, envelope * 0.85f);
					hand1.Y = MathUtils.Lerp(hand1.Y, -0.2f, envelope * 0.85f);
					head.Y -= envelope * 0.05f;
					bodyPitch += envelope * 0.05f;
					position.Y += envelope * 0.02f;
				}
				else if (m_animGesture == 2)
				{
					if (m_laBandidaPhase == LaBandidaPhase.SinSalida)
					{
						hand1.X = MathUtils.Lerp(hand1.X, 1.7f, envelope * 0.7f);
						head.Y -= envelope * 0.08f;
						bodyPitch += envelope * 0.14f;
						position.Y += envelope * 0.04f;
					}
					else
					{
						hand1.X = MathUtils.Lerp(hand1.X, 0.9f, envelope * 0.7f);
						head.Y += envelope * 0.16f;
						bodyPitch += envelope * 0.18f;
						position.Y -= envelope * 0.06f;
					}
					leg1.Y += envelope * 0.06f;
					leg2.Y -= envelope * 0.06f;
				}
				else if (m_animGesture == 3)
				{
					hand1.X = MathUtils.Lerp(hand1.X, 1.4f, envelope * 0.8f);
					head.Y += envelope * 0.05f;
					bodyPitch += envelope * 0.10f;
				}
			}

			float s = MathUtils.Min(12f * dt, 1f);
			m_humanModel.m_headAngles += s * (head - m_humanModel.m_headAngles);
			m_humanModel.m_handAngles1 += s * (hand1 - m_humanModel.m_handAngles1);
			m_humanModel.m_handAngles2 += s * (hand2 - m_humanModel.m_handAngles2);
			m_humanModel.m_legAngles1 += s * (leg1 - m_humanModel.m_legAngles1);
			m_humanModel.m_legAngles2 += s * (leg2 - m_humanModel.m_legAngles2);
			if (m_componentCreature.ComponentBody.CrouchFactor == 1f)
			{
				m_humanModel.m_legAngles1 *= 0.5f;
				m_humanModel.m_legAngles2 *= 0.5f;
			}
			float crouch = MathUtils.Sigmoid(m_componentCreature.ComponentBody.CrouchFactor, 4f);
			Vector3 bodyPosition = new Vector3(position.X, position.Y - MathUtils.Lerp(0f, 0.7f, crouch), position.Z);
			Vector3 bodyScale = m_humanModel.m_bodyBone.Transform.Scale;
			Vector3 legPosition = new Vector3(0f, MathUtils.Lerp(0f, 0.16891f / bodyScale.Y, crouch), MathUtils.Lerp(0f, 0.67564f / bodyScale.Z, crouch));
			Vector3 legScale = new Vector3(1f, 1f, MathUtils.Lerp(1f, 0.5f, crouch));
			m_humanModel.SetBoneTransform(m_humanModel.m_bodyBone.Index, new Matrix?(Matrix.CreateRotationY(rotation.X) * Matrix.CreateRotationX(bodyPitch) * Matrix.CreateRotationZ(bodyRoll) * Matrix.CreateTranslation(bodyPosition)));
			m_humanModel.SetBoneTransform(m_humanModel.m_headBone.Index, new Matrix?(Matrix.CreateRotationX(m_humanModel.m_headAngles.Y) * Matrix.CreateRotationZ(-m_humanModel.m_headAngles.X)));
			m_humanModel.SetBoneTransform(m_humanModel.m_hand1Bone.Index, new Matrix?(Matrix.CreateRotationY(m_humanModel.m_handAngles1.Y) * Matrix.CreateRotationX(m_humanModel.m_handAngles1.X)));
			m_humanModel.SetBoneTransform(m_humanModel.m_hand2Bone.Index, new Matrix?(Matrix.CreateRotationY(m_humanModel.m_handAngles2.Y) * Matrix.CreateRotationX(m_humanModel.m_handAngles2.X)));
			m_humanModel.SetBoneTransform(m_humanModel.m_leg1Bone.Index, new Matrix?(Matrix.CreateRotationY(m_humanModel.m_legAngles1.Y) * Matrix.CreateRotationX(m_humanModel.m_legAngles1.X) * Matrix.CreateTranslation(legPosition) * Matrix.CreateScale(legScale)));
			m_humanModel.SetBoneTransform(m_humanModel.m_leg2Bone.Index, new Matrix?(Matrix.CreateRotationY(m_humanModel.m_legAngles2.Y) * Matrix.CreateRotationX(m_humanModel.m_legAngles2.X) * Matrix.CreateTranslation(legPosition) * Matrix.CreateScale(legScale)));
			return true;
		}
	}
}
