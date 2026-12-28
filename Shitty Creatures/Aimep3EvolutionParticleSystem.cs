using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// ===== PARTÍCULAS PROPIAS: ESPIRAL QUE SUBE ALREDEDOR DE ELLA =====
	public class Aimep3EvolutionParticleSystem : ParticleSystem<Aimep3EvolutionParticleSystem.Particle>
	{
		// ===== ENUM INTERNO: MODO DE PARTÍCULAS =====
		public enum ParticleMode
		{
			Spiral,
			Burst
		}

		public ParticleMode Mode { get; set; } = ParticleMode.Spiral;
		public bool Stopped { get; set; }
		public Vector3 Position { get; set; }
		public Color Tint { get; set; } = Color.White;
		public float OrbitRadius { get; set; } = 0.9f;

		public Aimep3EvolutionParticleSystem() : base(64)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;
		}

		public override bool Simulate(float dt)
		{
			bool burst = Mode == ParticleMode.Burst;
			float maxGenerationSpeed = burst ? 90f : 45f;
			float generationAcceleration = burst ? 60f : 20f;
			float angleSpeed = burst ? 7f : 4f;
			float riseSpeed = burst ? 2.2f : 1.1f;

			bool flag = false;
			this.m_generationSpeed = MathUtils.Min(this.m_generationSpeed + generationAcceleration * dt, maxGenerationSpeed);
			this.m_toGenerate += this.m_generationSpeed * dt;

			for (int i = 0; i < base.Particles.Length; i++)
			{
				Particle particle = base.Particles[i];
				if (particle.IsActive)
				{
					flag = true;
					particle.Time += dt;
					if (particle.Time <= particle.Duration)
					{
						float f = particle.Time / particle.Duration;
						float angle = particle.Angle + particle.Time * angleSpeed;
						// Spiral se cierra al subir, Burst se abre como onda
						float radius = burst
								? particle.Radius * (1f + 0.8f * f)
								: particle.Radius * (1f - 0.3f * f);
						particle.Position = new Vector3(
										this.Position.X + MathF.Cos(angle) * radius,
										this.Position.Y + 0.2f + particle.Time * riseSpeed,
										this.Position.Z + MathF.Sin(angle) * radius);
						particle.Color = new Color(this.Tint, (byte)(255f * (1f - f)));
						particle.FlipX = this.m_random.Bool();
						particle.FlipY = this.m_random.Bool();
						particle.TextureSlot = Math.Min(2, (int)(3f * f));
					}
					else
					{
						particle.IsActive = false;
					}
				}
				else if (!this.Stopped)
				{
					while (this.m_toGenerate >= 1f)
					{
						particle.IsActive = true;
						particle.Angle = this.m_random.Float(0f, 6.2831855f);
						particle.Radius = this.OrbitRadius * this.m_random.Float(0.6f, 1.15f);
						particle.Position = this.Position;
						particle.Color = this.Tint;
						particle.Size = new Vector2(burst ? 0.45f : 0.35f);
						particle.Time = 0f;
						particle.Duration = burst
								? this.m_random.Float(0.4f, 0.8f)
								: this.m_random.Float(0.7f, 1.3f);
						this.m_toGenerate -= 1f;
					}
				}
				else
				{
					this.m_toGenerate = 0f;
				}
			}

			this.m_toGenerate = MathUtils.Remainder(this.m_toGenerate, 1f);
			return this.Stopped && !flag;
		}

		public Random m_random = new Random();
		public float m_generationSpeed;
		public float m_toGenerate;

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public float Angle;
			public float Radius;
		}
	}
}
