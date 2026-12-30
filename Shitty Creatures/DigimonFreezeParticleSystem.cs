using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Congelamiento propio: para a la criatura sin tocar ComponentBody ni ComponentPathfinding.
	// Cada frame anula la velocidad horizontal y llama Stop() al pathfinding,
	// porque la IA vuelve a poner destino si solo se para una vez.
	public class DigimonFreezeParticleSystem : ParticleSystem<DigimonFreezeParticleSystem.Particle>
	{
		public bool Stopped { get; set; }
		public BoundingBox BoundingBox { get; set; }

		private Random m_random = new Random();
		private ComponentCreature m_target;
		private ComponentPathfinding m_pathfinding;
		private float m_duration;
		private float m_toGenerate;

		public DigimonFreezeParticleSystem(ComponentCreature target, float duration) : base(32)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;

			m_target = target;
			m_duration = duration;
			if (target != null)
			{
				m_pathfinding = target.Entity.FindComponent<ComponentPathfinding>();
				if (target.ComponentBody != null)
				{
					BoundingBox = target.ComponentBody.BoundingBox;
				}
			}
		}

		public override bool Simulate(float dt)
		{
			if (m_target == null || m_target.ComponentBody == null || m_target.ComponentHealth == null || m_target.ComponentHealth.Health <= 0f)
			{
				Stopped = true;
			}
			else if (!Stopped)
			{
				m_duration -= dt;
				if (m_duration <= 0f)
				{
					Stopped = true;
				}
				else
				{
					// Congelado: no camina ni lo empuja el knock, solo cae por gravedad.
					Vector3 velocity = m_target.ComponentBody.Velocity;
					m_target.ComponentBody.Velocity = new Vector3(0f, Math.Min(velocity.Y, 0f), 0f);
					if (m_pathfinding != null)
					{
						m_pathfinding.Stop();
					}
					BoundingBox = m_target.ComponentBody.BoundingBox;
					m_toGenerate += 16f * dt;
				}
			}

			bool flag = false;
			for (int i = 0; i < base.Particles.Length; i++)
			{
				Particle particle = base.Particles[i];
				if (particle.IsActive)
				{
					flag = true;
					particle.Time += dt;
					if (particle.Time <= particle.Duration)
					{
						particle.Position += particle.Velocity * dt;
						float f = 1f - particle.Time / particle.Duration;
						particle.Size = new Vector2(0.4f * f + 0.05f);
						particle.TextureSlot = (int)MathUtils.Min(9.900001f * particle.Time / particle.Duration, 8f);
						particle.FlipX = m_random.Bool();
						particle.FlipY = m_random.Bool();
					}
					else
					{
						particle.IsActive = false;
					}
				}
				else if (!Stopped && m_toGenerate >= 1f && m_target != null && m_target.ComponentBody != null)
				{
					particle.IsActive = true;
					BoundingBox box = m_target.ComponentBody.BoundingBox;
					particle.Position = new Vector3(
						m_random.Float(box.Min.X, box.Max.X),
						m_random.Float(box.Min.Y, box.Max.Y),
						m_random.Float(box.Min.Z, box.Max.Z));
					particle.Velocity = new Vector3(m_random.Float(-0.2f, 0.2f), m_random.Float(-0.4f, 0.1f), m_random.Float(-0.2f, 0.2f));
					particle.Color = m_random.Bool() ? Color.White : new Color(120, 200, 255, 255);
					particle.Size = new Vector2(0.4f);
					particle.Time = 0f;
					particle.Duration = m_random.Float(0.4f, 0.8f);
					particle.TextureSlot = 0;
					m_toGenerate -= 1f;
					flag = true;
				}
			}
			return Stopped && !flag;
		}

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public Vector3 Velocity;
		}
	}
}
