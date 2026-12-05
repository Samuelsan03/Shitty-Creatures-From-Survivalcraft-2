using System;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentNoiseAttraction : ComponentBehavior, INoiseAttractListener, IUpdateable
	{
		// Importancia dinámica: 0 en Idle (deja ganar a WalkAround/Eat/Chase),
		// 10 cuando realmente está investigando un ruido.
		private float m_importanceLevel = 0f;
		public override float ImportanceLevel { get { return m_importanceLevel; } }

		// ¿Hemos aplicado ya el boost de FlySpeed? (evita dividir por error al cargar)
		private bool m_flyingBoosted = false;

		// Solo es true DURANTE un evento de ruido activo.
		public bool IsInvestigatingNoise
		{
			get
			{
				return m_noisePosition.HasValue && m_stateMachine.CurrentState != "Idle";
			}
		}

		public bool NoiseInterruptsChase = true;

		public UpdateOrder UpdateOrder { get { return UpdateOrder.Default; } }

		// Dependencies
		private SubsystemTime m_subsystemTime;
		private SubsystemAttractNoise m_subsystemAttractNoise;
		private ComponentCreature m_componentCreature;
		private ComponentPathfinding m_componentPathfinding;
		private ComponentBody m_componentBody;
		private ComponentRider m_componentRider;
		private ComponentZombieChaseBehavior m_componentChaseBehavior;

		private StateMachine m_stateMachine = new StateMachine();

		private Vector3? m_noisePosition;
		private double m_investigationEndTime;
		private float m_investigationDuration = 4f;
		private float m_attractRange = 20f;

		// Variables de montura
		private bool m_wasMounted;
		private double m_mountedTravelEndTime;
		private float m_mountedStuckTime;
		private double m_nextMountedSpeedOrderTime;
		private double m_mountedStopEndTime;
		private double m_nextMountedBrakeTime;
		private int m_mountedBrakeCount;
		private ComponentMount m_cachedMount;
		private ComponentLocomotion m_mountLocomotion;

		private float m_mountedMaxTravelTime = 25f;
		private float m_mountedArriveDistanceSq = 9f;
		private float m_mountedSlowDownDistanceSq = 49f;
		private float m_mountedTurnSign = 1f;

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemAttractNoise = Project.FindSubsystem<SubsystemAttractNoise>(true);
			m_componentCreature = Entity.FindComponent<ComponentCreature>(true);
			m_componentPathfinding = Entity.FindComponent<ComponentPathfinding>(true);
			m_componentBody = m_componentCreature.ComponentBody;
			m_componentRider = Entity.FindComponent<ComponentRider>(false);
			m_componentChaseBehavior = Entity.FindComponent<ComponentZombieChaseBehavior>(false);

			// =====================================================
			// Idle: importancia 0 → deja ganar a WalkAround / Eat / Chase
			// =====================================================
			m_stateMachine.AddState("Idle", delegate
			{
				m_importanceLevel = 0f;   // <-- CLAVE DEL FIX
				EndFlyingAttraction();
			}, delegate
			{
				if (m_noisePosition.HasValue)
				{
					m_stateMachine.TransitionTo("Attracted");
				}
			}, null);

			// =====================================================
			// Attracted: importancia 10 → compite con Eat, gana a WalkAround,
			// pierde contra Chase (200)
			// =====================================================
			m_stateMachine.AddState("Attracted", delegate
			{
				m_importanceLevel = 10f;  // <-- sube al empezar a perseguir el ruido

				if (m_noisePosition.HasValue)
				{
					if (IsMounted())
					{
						m_wasMounted = true;
						m_componentPathfinding.Stop();
						m_mountedTravelEndTime = m_subsystemTime.GameTime + m_mountedMaxTravelTime;
						m_mountedStuckTime = 0f;
						m_nextMountedSpeedOrderTime = m_subsystemTime.GameTime;
						m_nextMountedBrakeTime = m_subsystemTime.GameTime;

						ComponentSteedBehavior steed = GetMountSteedBehavior();
						if (steed != null)
						{
							steed.SpeedOrder = 1;
						}
					}
					else if (IsFlyer())
					{
						m_wasMounted = false;
						m_componentPathfinding.Stop();
						BeginFlyingAttraction();
					}
					else
					{
						m_wasMounted = false;
						float speed = m_componentCreature.ComponentLocomotion.WalkSpeed
									  * GetDifficultySpeedMultiplier();

						m_componentPathfinding.SetDestination(
							m_noisePosition, speed, 0.5f, 100,
							false, false, true, null);
					}
				}
				else
				{
					m_stateMachine.TransitionTo("Idle");
				}
			}, delegate
			{
				if (m_noisePosition.HasValue)
				{
					if (IsMounted())
					{
						m_wasMounted = true;
						UpdateMountedMovementToNoise();
					}
					else if (IsFlyer())
					{
						if (m_wasMounted) m_wasMounted = false;
						BeginFlyingAttraction();
						UpdateFlyingAttraction();
					}
					else
					{
						if (m_wasMounted)
						{
							m_wasMounted = false;
							float speed = m_componentCreature.ComponentLocomotion.WalkSpeed
										  * GetDifficultySpeedMultiplier();

							m_componentPathfinding.SetDestination(
								m_noisePosition, speed, 0.5f, 100,
								false, false, true, null);
						}

						float distanceSquared = Vector3.DistanceSquared(m_componentBody.Position, m_noisePosition.Value);

						if (distanceSquared < 2f
							|| m_componentPathfinding.Destination == null
							|| m_componentPathfinding.IsStuck)
						{
							m_stateMachine.TransitionTo("Investigating");
						}
					}
				}
				else
				{
					m_componentPathfinding.Stop();
					m_stateMachine.TransitionTo("Idle");
				}
			}, delegate
			{
				BeginMountedStop();
			});

			// =====================================================
			// Investigating: mantiene importancia 10 (sigue siendo
			// "modo ruido" hasta terminar de mirar)
			// =====================================================
			m_stateMachine.AddState("Investigating", delegate
			{
				m_importanceLevel = 10f;

				m_componentPathfinding.Stop();
				m_investigationEndTime = m_subsystemTime.GameTime + m_investigationDuration;
			}, delegate
			{
				if (IsMounted())
				{
					HoldMountedStill();
				}

				if (m_subsystemTime.GameTime >= m_investigationEndTime)
				{
					m_noisePosition = null;
					m_stateMachine.TransitionTo("Idle");
				}
			}, null);

			m_stateMachine.TransitionTo("Idle");
		}

		public void AttractedToNoise(ComponentBody sourceBody, Vector3 sourcePosition, float lureStrength)
		{
			if (IsBeingRidden()) return;

			if (!NoiseInterruptsChase && IsMounted() && RiderIsPursuing()) return;

			m_noisePosition = sourcePosition;

			// Refrescar viaje si ya estábamos montados persiguiendo otro ruido
			if (IsMounted() && m_stateMachine.CurrentState == "Attracted")
			{
				m_mountedTravelEndTime = m_subsystemTime.GameTime + m_mountedMaxTravelTime;
				m_mountedStuckTime = 0f;
			}

			// Aseguramos que la importancia sube ANTES de que el framework re-evalúe
			m_importanceLevel = 10f;

			if (m_stateMachine.CurrentState == "Idle")
			{
				m_stateMachine.TransitionTo("Attracted");
			}
			else if (m_stateMachine.CurrentState == "Investigating")
			{
				m_stateMachine.TransitionTo("Attracted");
			}
		}

		public void Update(float dt)
		{
			m_stateMachine.Update();
		}

		// ============ Escalado de velocidad por dificultad ============
		private float GetDifficultySpeedMultiplier()
		{
			DifficultyMode difficulty = DifficultyMode.Normal;
			if (SubsystemGreenNightSky.Instance != null)
				difficulty = SubsystemGreenNightSky.Instance.DifficultyMode;

			switch (difficulty)
			{
				case DifficultyMode.VeryEasy: return 0.5f;
				case DifficultyMode.Easy: return 0.7f;
				case DifficultyMode.Normal: return 1.0f;
				case DifficultyMode.Medium: return 1.3f;
				case DifficultyMode.Hard: return 1.6f;
				case DifficultyMode.Extreme: return 2.0f;
				case DifficultyMode.Impossible: return 2.5f;
				default: return 1f;
			}
		}

		private bool IsFlyer()
		{
			ComponentLocomotion loco = m_componentCreature.ComponentLocomotion;
			return loco.FlySpeed > 0f && loco.WalkSpeed <= 0.01f;
		}

		private void BeginFlyingAttraction()
		{
			// Idempotente: no multiplicar dos veces
			if (m_flyingBoosted) return;
			if (!IsFlyer()) return;

			ComponentLocomotion loco = m_componentCreature.ComponentLocomotion;
			loco.FlySpeed *= GetDifficultySpeedMultiplier();
			m_flyingBoosted = true;
		}

		private void EndFlyingAttraction()
		{
			// Sólo deshacemos si realmente lo aplicamos
			if (!m_flyingBoosted) return;

			ComponentLocomotion loco = m_componentCreature.ComponentLocomotion;
			loco.FlySpeed /= GetDifficultySpeedMultiplier();
			loco.FlyOrder = null;
			m_flyingBoosted = false;
		}

		private void UpdateFlyingAttraction()
		{
			Vector3 pos = m_componentBody.Position;
			Vector3 noisePos = m_noisePosition.Value;
			float distanceSquared = Vector3.DistanceSquared(pos, noisePos);

			if (distanceSquared < 2f)
			{
				m_stateMachine.TransitionTo("Investigating");
				return;
			}

			Vector3 direction = noisePos - pos;
			if (direction.LengthSquared() > 0.0001f)
			{
				m_componentCreature.ComponentLocomotion.FlyOrder = Vector3.Normalize(direction);
			}
		}

		private bool IsMounted()
		{
			return m_componentRider != null && m_componentRider.Mount != null;
		}

		private bool IsBeingRidden()
		{
			ComponentMount mount = Entity.FindComponent<ComponentMount>(false);
			return mount != null && mount.Rider != null;
		}

		private bool RiderIsPursuing()
		{
			if (m_componentChaseBehavior == null) return false;
			ComponentCreature target = m_componentChaseBehavior.Target;
			return target != null && target.ComponentHealth != null && target.ComponentHealth.Health > 0f;
		}

		private ComponentSteedBehavior GetMountSteedBehavior()
		{
			ComponentMount mount = (m_componentRider != null) ? m_componentRider.Mount : null;
			if (mount == null || mount.Entity == null) return null;
			return mount.Entity.FindComponent<ComponentSteedBehavior>(false);
		}

		private float GetMountWalkSpeed()
		{
			ComponentMount mount = (m_componentRider != null) ? m_componentRider.Mount : null;
			if (mount == null) return 4f;
			if (m_cachedMount != mount || m_mountLocomotion == null)
			{
				m_cachedMount = mount;
				m_mountLocomotion = mount.Entity.FindComponent<ComponentLocomotion>(false);
			}
			return (m_mountLocomotion != null) ? m_mountLocomotion.WalkSpeed : 4f;
		}

		private void BeginMountedStop()
		{
			if (IsMounted())
			{
				m_mountedStopEndTime = m_subsystemTime.GameTime + 2.0;
				m_mountedBrakeCount = 0;
				m_nextMountedBrakeTime = m_subsystemTime.GameTime + 0.15;
			}
		}

		private void HoldMountedStill()
		{
			ComponentSteedBehavior steed = GetMountSteedBehavior();
			if (steed == null) return;

			steed.TurnOrder = 0f;
			steed.JumpOrder = 0f;
			ComponentZombieSteedBehavior zombieSteed = steed as ComponentZombieSteedBehavior;
			if (zombieSteed != null)
			{
				zombieSteed.ExternalVerticalInput = 0f;
			}
			ComponentBody mountBody = m_componentRider.Mount.ComponentBody;
			float horizontalSpeed = mountBody.Velocity.XZ.Length();
			if (horizontalSpeed > 0.5f
				&& m_mountedBrakeCount < 3
				&& m_subsystemTime.GameTime >= m_nextMountedBrakeTime
				&& m_subsystemTime.GameTime < m_mountedStopEndTime)
			{
				steed.SpeedOrder = -1;
				m_mountedBrakeCount++;
				m_nextMountedBrakeTime = m_subsystemTime.GameTime + 0.5;
			}
		}

		private void UpdateMountedMovementToNoise()
		{
			ComponentMount mount = m_componentRider.Mount;
			ComponentBody mountBody = mount.ComponentBody;
			Vector3 noisePos = m_noisePosition.Value;

			float distanceSquared = Vector3.DistanceSquared(mountBody.Position, noisePos);

			if (distanceSquared < m_mountedArriveDistanceSq
				|| m_subsystemTime.GameTime >= m_mountedTravelEndTime
				|| m_mountedStuckTime > 4f)
			{
				m_stateMachine.TransitionTo("Investigating");
				return;
			}

			ComponentSteedBehavior steed = GetMountSteedBehavior();
			if (steed == null)
			{
				m_stateMachine.TransitionTo("Investigating");
				return;
			}

			Vector3 toNoise = noisePos - mountBody.Position;
			Vector2 flat = toNoise.XZ;
			bool hasHorizontalDirection = flat.LengthSquared() > 0.01f;

			float deltaAngle = 0f;
			if (hasHorizontalDirection)
			{
				Vector2 flatForward = mountBody.Matrix.Forward.XZ;
				if (flatForward.LengthSquared() < 0.01f)
				{
					flatForward = Vector2.UnitY;
				}
				deltaAngle = Vector2.Angle(flatForward, flat);
				steed.TurnOrder = m_mountedTurnSign * Math.Clamp(deltaAngle, -0.5f, 0.5f);
			}

			float heightDiff = noisePos.Y - mountBody.Position.Y;
			ComponentZombieSteedBehavior zombieSteed = steed as ComponentZombieSteedBehavior;
			if (zombieSteed != null)
			{
				zombieSteed.ExternalVerticalInput = Math.Clamp(heightDiff / 8f, -1f, 1f);
			}
			else if (heightDiff > 1.2f && mountBody.StandingOnValue != null
				&& hasHorizontalDirection && MathF.Abs(deltaAngle) < 0.5f)
			{
				steed.JumpOrder = 1f;
			}

			float walkSpeed = GetMountWalkSpeed();
			float horizontalSpeed = mountBody.Velocity.XZ.Length();

			if (!hasHorizontalDirection)
			{
				if (m_subsystemTime.GameTime >= m_nextMountedBrakeTime)
				{
					steed.SpeedOrder = -1;
					m_nextMountedBrakeTime = m_subsystemTime.GameTime + 0.5;
				}
			}
			else if (distanceSquared > m_mountedSlowDownDistanceSq)
			{
				steed.SpeedOrder = 1;
			}
			else
			{
				if (horizontalSpeed < 0.45f * walkSpeed)
				{
					if (m_subsystemTime.GameTime >= m_nextMountedSpeedOrderTime)
					{
						steed.SpeedOrder = 1;
						m_nextMountedSpeedOrderTime = m_subsystemTime.GameTime + 0.5;
					}
				}
				else if (horizontalSpeed > 0.75f * walkSpeed
					&& m_subsystemTime.GameTime >= m_nextMountedBrakeTime)
				{
					steed.SpeedOrder = -1;
					m_nextMountedBrakeTime = m_subsystemTime.GameTime + 0.5;
				}
			}

			if (mountBody.Velocity.Length() > 0.15f * walkSpeed)
			{
				m_mountedStuckTime = 0f;
			}
			else
			{
				m_mountedStuckTime += m_subsystemTime.GameTimeDelta;
			}
		}
	}
}
