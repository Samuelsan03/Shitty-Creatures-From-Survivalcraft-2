using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// ===== PARTÍCULAS PROPIAS DE AIMEP3 =====
	public class Aimep3EvolutionParticleSystem : ParticleSystem<Aimep3EvolutionParticleSystem.Particle>
	{
		// ===== ENUM INTERNO: MODO DE PARTÍCULAS =====
		public enum ParticleMode
		{
			Spiral,
			Burst,
			Aura,
			Ring,
			Rain,
			Trail,
			Explosion
		}

		public ParticleMode Mode { get; set; } = ParticleMode.Spiral;
		public bool Stopped { get; set; }
		public Vector3 Position { get; set; }
		public Color Tint { get; set; } = Color.White;
		public float OrbitRadius { get; set; } = 0.9f;

		public Aimep3EvolutionParticleSystem() : base(96)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;
		}

		public override bool Simulate(float dt)
		{
			float maxGenerationSpeed;
			float generationAcceleration;
			float angleSpeed;
			float riseSpeed;
			float baseOffset;
			float size;
			float minDuration;
			float maxDuration;

			switch (Mode)
			{
				case ParticleMode.Burst:
					maxGenerationSpeed = 90f;
					generationAcceleration = 180f;
					angleSpeed = 7f;
					riseSpeed = 2.2f;
					baseOffset = 0.2f;
					size = 0.45f;
					minDuration = 0.4f;
					maxDuration = 0.8f;
					break;
				case ParticleMode.Aura:
					maxGenerationSpeed = 12f;
					generationAcceleration = 6f;
					angleSpeed = 1.5f;
					riseSpeed = 0.3f;
					baseOffset = 0.3f;
					size = 0.25f;
					minDuration = 1.5f;
					maxDuration = 2.5f;
					break;
				case ParticleMode.Ring:
					maxGenerationSpeed = 90f;
					generationAcceleration = 240f;
					angleSpeed = 0f;
					riseSpeed = 0.05f;
					baseOffset = 0.1f;
					size = 0.3f;
					minDuration = 0.5f;
					maxDuration = 0.8f;
					break;
				case ParticleMode.Rain:
					maxGenerationSpeed = 60f;
					generationAcceleration = 40f;
					angleSpeed = 0.5f;
					riseSpeed = -1.8f;
					baseOffset = 2.5f;
					size = 0.3f;
					minDuration = 1.2f;
					maxDuration = 1.8f;
					break;
				case ParticleMode.Trail:
					// Estela de proyectil: nace ya a toda velocidad y muere rápido
					maxGenerationSpeed = 70f;
					generationAcceleration = 700f;
					angleSpeed = 0f;
					riseSpeed = 0.25f;
					baseOffset = 0f;
					size = 0.28f;
					minDuration = 0.35f;
					maxDuration = 0.6f;
					break;
				case ParticleMode.Explosion:
					// Explosión viral: sale disparada en todas direcciones de golpe,
					// se frena con el aire y cae, no gira como el burst
					maxGenerationSpeed = 340f;
					generationAcceleration = 1400f;
					angleSpeed = 0f;
					riseSpeed = 0f;
					baseOffset = 0f;
					size = 0.7f;
					minDuration = 0.45f;
					maxDuration = 0.95f;
					break;
				default:
					maxGenerationSpeed = 45f;
					generationAcceleration = 20f;
					angleSpeed = 4f;
					riseSpeed = 1.1f;
					baseOffset = 0.2f;
					size = 0.35f;
					minDuration = 0.7f;
					maxDuration = 1.3f;
					break;
			}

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
						if (Mode == ParticleMode.Explosion)
						{
							particle.Velocity = new Vector3(particle.Velocity.X,
								particle.Velocity.Y - 9f * dt, particle.Velocity.Z);
							particle.Velocity *= MathUtils.Max(0f, 1f - 2.4f * dt);
							particle.Position += particle.Velocity * dt;
							particle.Size = new Vector2(size * (1f + 1.8f * f) * (1f - 0.55f * f));
						}
						else if (Mode == ParticleMode.Trail)
						{
							// La estela se queda donde nació, no sigue al proyectil
							particle.Position = particle.SpawnPosition +
								new Vector3(0f, particle.Time * riseSpeed, 0f);
							particle.Size = new Vector2(size * (1f - 0.6f * f));
						}
						else
						{
							float angle = particle.Angle + particle.Time * angleSpeed;
							float radius;
							if (Mode == ParticleMode.Burst)
								radius = particle.Radius * (1f + 0.8f * f);
							else if (Mode == ParticleMode.Ring)
								radius = particle.Radius * (1f + 2.5f * f);
							else if (Mode == ParticleMode.Spiral)
								radius = particle.Radius * (1f - 0.3f * f);
							else
								radius = particle.Radius;

							particle.Position = new Vector3(
								this.Position.X + MathF.Cos(angle) * radius,
								this.Position.Y + baseOffset + particle.Time * riseSpeed,
								this.Position.Z + MathF.Sin(angle) * radius);
						}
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
					if (this.m_toGenerate >= 1f)
					{
						particle.IsActive = true;
						particle.Angle = this.m_random.Float(0f, 6.2831855f);
						if (Mode == ParticleMode.Explosion)
						{
							float directionY = this.m_random.Float(-1f, 1f);
							float horizontal = MathF.Sqrt(MathUtils.Max(0f, 1f - directionY * directionY));
							Vector3 direction = new Vector3(
								MathF.Cos(particle.Angle) * horizontal, directionY,
								MathF.Sin(particle.Angle) * horizontal);
							particle.Radius = this.OrbitRadius * this.m_random.Float(0.05f, 0.25f);
							particle.SpawnPosition = this.Position + direction * particle.Radius;
							particle.Velocity = direction * this.OrbitRadius * this.m_random.Float(2f, 3.4f)
								+ Vector3.UnitY * this.m_random.Float(0.5f, 1.5f);
						}
						else
						{
							if (Mode == ParticleMode.Ring)
								particle.Radius = this.OrbitRadius * this.m_random.Float(0.15f, 0.3f);
							else if (Mode == ParticleMode.Aura)
								particle.Radius = this.OrbitRadius * this.m_random.Float(0.85f, 1.15f);
							else if (Mode == ParticleMode.Trail)
								particle.Radius = this.OrbitRadius * this.m_random.Float(0.2f, 1f);
							else
								particle.Radius = this.OrbitRadius * this.m_random.Float(0.6f, 1.15f);
							particle.SpawnPosition = new Vector3(
								this.Position.X + MathF.Cos(particle.Angle) * particle.Radius,
								this.Position.Y + this.m_random.Float(-0.1f, 0.1f),
								this.Position.Z + MathF.Sin(particle.Angle) * particle.Radius);
						}
						particle.Position = (Mode == ParticleMode.Trail || Mode == ParticleMode.Explosion)
							? particle.SpawnPosition : this.Position;
						particle.Color = this.Tint;
						particle.Size = new Vector2(size);
						particle.Time = 0f;
						particle.Duration = this.m_random.Float(minDuration, maxDuration);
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
			public Vector3 SpawnPosition;
			public Vector3 Velocity;
		}
	}
}
