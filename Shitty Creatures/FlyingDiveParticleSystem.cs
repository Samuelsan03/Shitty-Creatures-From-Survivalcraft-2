using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class FlyingDiveParticleSystem : ParticleSystem<FlyingDiveParticleSystem.Particle>
	{
		public bool Stopped { get; set; }
		public BoundingBox BoundingBox { get; set; }
		public Vector3 Direction { get; set; }

		public FlyingDiveParticleSystem() : base(60)
		{
			// Misma textura que Shapeshift para no inventar un asset.
			// Si tienes tu textura de viento, cambia solo esta linea.
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;
		}

		public override bool Simulate(float dt)
		{
			bool anyActive = false;
			m_generationSpeed = MathUtils.Min(m_generationSpeed + 25f * dt, 60f);
			m_toGenerate += m_generationSpeed * dt;
			for (int i = 0; i < base.Particles.Length; i++)
			{
				Particle particle = base.Particles[i];
				if (particle.IsActive)
				{
					anyActive = true;
					particle.Time += dt;
					if (particle.Time <= particle.Duration)
					{
						particle.Position += particle.Velocity * dt;
						particle.FlipX = m_random.Bool();
						particle.FlipY = m_random.Bool();
						particle.TextureSlot = (int)MathUtils.Min(9.9f * particle.Time / particle.Duration, 8f);
					}
					else particle.IsActive = false;
				}
				else if (!Stopped)
				{
					while (m_toGenerate >= 1f)
					{
						particle.IsActive = true;
						particle.Position.X = m_random.Float(BoundingBox.Min.X, BoundingBox.Max.X);
						particle.Position.Y = m_random.Float(BoundingBox.Min.Y, BoundingBox.Max.Y);
						particle.Position.Z = m_random.Float(BoundingBox.Min.Z, BoundingBox.Max.Z);
						// Estela hacia atras del picado, con dispersion lateral.
						particle.Velocity = -Direction * m_random.Float(2f, 5f) +
							new Vector3(m_random.Float(-1f, 1f), m_random.Float(-0.5f, 0.5f), m_random.Float(-1f, 1f));
						float pick = m_random.Float(0f, 1f);
						particle.Color = pick < 0.5f
							? new Color(25, 170, 255)
							: new Color(0, 235, 205);
						particle.Size = new Vector2(m_random.Float(0.25f, 0.45f));
						particle.Time = 0f;
						particle.Duration = m_random.Float(0.35f, 0.7f);
						m_toGenerate -= 1f;
					}
				}
				else m_toGenerate = 0f;
			}
			m_toGenerate = MathUtils.Remainder(m_toGenerate, 1f);
			return Stopped && !anyActive;
		}

		public Random m_random = new Random();
		public float m_generationSpeed;
		public float m_toGenerate;

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public Vector3 Velocity;
		}
	}
}
