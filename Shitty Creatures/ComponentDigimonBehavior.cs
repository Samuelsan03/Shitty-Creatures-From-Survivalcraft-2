using System;
using Engine;
using Engine.Graphics;
using GameEntitySystem;
using TemplatesDatabase;
using static Game.VeemonHitParticleSystem;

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

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			m_componentCreature = Entity.FindComponent<ComponentCreature>(true);
			m_componentBody = Entity.FindComponent<ComponentBody>(true);
			m_componentLocomotion = Entity.FindComponent<ComponentLocomotion>(true);
			m_componentCreatureModel = Entity.FindComponent<ComponentCreatureModel>(true);
			m_chase = Entity.FindComponent<ComponentNewChaseBehavior>();
			m_subsystemParticles = Project.FindSubsystem<SubsystemParticles>(true);

			// Unico diccionario: Type como enum, nada de string / int para el tipo.
			Type = valuesDictionary.GetValue<DigimonType>("Type");
		}

		public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap)
		{
			valuesDictionary.SetValue<DigimonType>("Type", Type);
		}

		public void Update(float dt)
		{
			if (Type != DigimonType.Veemon)
			{
				return;
			}
			if (m_componentCreature == null || m_componentCreature.ComponentHealth == null || m_componentCreature.ComponentHealth.Health <= 0f)
			{
				return;
			}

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

			// Solo se activa cuando Chase ya tiene target y ya lo acercó. No busca, no sigue.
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
			m_moveTime += dt;

			// Mantener cada frame, si no HumanModel lo borra y no se ve el golpe.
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
					ApplyVeemonHit(
	2f,
	2.2f,
	VeemonHitParticleSystem.VeemonMove.BoomBoom,
	1f,
	0.5f
);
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
					ApplyVeemonHit(
	8f,
	2.8f,
	VeemonHitParticleSystem.VeemonMove.Headbutt,
	8f,
	3f
);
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
					ApplyVeemonHit(
	6f,
	3f,
	VeemonHitParticleSystem.VeemonMove.HoppingKick,
	5f,
	4f
);
					m_moveHitDone = true;
				}
				if (m_moveTime >= 0.5f)
				{
					EndMove();
				}
			}
		}

		private void EndMove()
		{
			m_currentMove = VeemonHitParticleSystem.VeemonMove.None;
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

			// Daño directo a puño limpio.
			float finalDamage = damage * m_random.Float(0.9f, 1.1f);

			if (target.ComponentHealth != null)
			{
				target.ComponentHealth.Injure(finalDamage, m_componentCreature, true, GetDeathCause(move));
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

		private string GetDeathCause(VeemonMove move)
		{
			switch (move)
			{
				case VeemonMove.BoomBoom:
					return LanguageControl.Get("ComponentDigimonBehavior", 1);
				case VeemonMove.Headbutt:
					return LanguageControl.Get("ComponentDigimonBehavior", 2);
				case VeemonMove.HoppingKick:
					return LanguageControl.Get("ComponentDigimonBehavior", 3);
				default:
					return LanguageControl.Get("ComponentDigimonBehavior", 1);
			}
		}
	}
}
