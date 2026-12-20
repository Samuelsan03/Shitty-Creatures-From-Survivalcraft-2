using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class WalterMamadisimoParticleSystem : ParticleSystem<WalterMamadisimoParticleSystem.Particle>, ITrailParticleSystem
	{
		public enum ParticleKind
		{
			Leche,
			Radiacion,
			Cuajo,
			Tos,
			Aterrizaje
		}

		public bool IsStopped { get; set; }
		public Vector3 Position { get; set; }
		public BoundingBox BoundingBox { get; set; }
		public ParticleKind Kind { get; set; }
		public Vector3 Direction { get; set; }
		public float DurationLimit { get; set; }

		public WalterMamadisimoParticleSystem(ParticleKind kind, Vector3 position, BoundingBox boundingBox, Vector3 direction, float durationLimit) : base(90)
		{
			this.Kind = kind;
			this.Position = position;
			this.BoundingBox = boundingBox;
			this.Direction = direction;
			this.DurationLimit = durationLimit;
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;
			this.m_generationSpeed = this.GetMaxGenerationSpeed() * 0.5f;
			if (kind == ParticleKind.Tos || kind == ParticleKind.Aterrizaje)
			{
				this.m_generationSpeed = this.GetMaxGenerationSpeed();
			}
		}

		public override bool Simulate(float dt)
		{
			this.m_age += dt;
			if (this.DurationLimit > 0f && this.m_age >= this.DurationLimit)
			{
				this.IsStopped = true;
			}
			bool flag = false;
			this.m_generationSpeed = MathUtils.Min(this.m_generationSpeed + 40f * dt, this.GetMaxGenerationSpeed());
			if (!this.IsStopped)
			{
				this.m_toGenerate += this.m_generationSpeed * dt;
			}
			else
			{
				this.m_toGenerate = 0f;
			}
			for (int i = 0; i < base.Particles.Length; i++)
			{
				Particle particle = base.Particles[i];
				if (particle.IsActive)
				{
					flag = true;
					particle.Time += dt;
					if (particle.Time <= particle.Duration)
					{
						if (this.Kind == ParticleKind.Tos)
						{
							particle.Velocity *= MathUtils.Saturate(1f - 1.6f * dt);
						}
						else if (this.Kind == ParticleKind.Aterrizaje)
						{
							particle.Velocity.Y -= 3.5f * dt;
						}
						else if (this.Kind == ParticleKind.Cuajo)
						{
							particle.Velocity.Y -= 0.25f * dt;
						}
						else
						{
							particle.Velocity.Y += 0.25f * dt;
						}
						particle.Position += particle.Velocity * dt;
						float life = particle.Time / particle.Duration;
						if (this.Kind == ParticleKind.Radiacion || this.Kind == ParticleKind.Tos)
						{
							particle.FlipX = this.m_random.Bool();
							particle.FlipY = this.m_random.Bool();
						}
						particle.TextureSlot = (int)MathUtils.Min(9.900001f * life, 8f);
						particle.Color = new Color(particle.StartColor, (byte)(255f * (1f - life)));
						particle.Size = new Vector2(particle.StartSize * (1f - 0.35f * life));
					}
					else
					{
						particle.IsActive = false;
					}
				}
				else if (!this.IsStopped && this.m_toGenerate >= 1f)
				{
					this.SpawnParticle(particle);
					this.m_toGenerate -= 1f;
					flag = true;
				}
			}
			this.m_toGenerate = MathUtils.Remainder(this.m_toGenerate, 1f);
			return this.IsStopped && !flag;
		}

		public float GetMaxGenerationSpeed()
		{
			switch (this.Kind)
			{
				case ParticleKind.Radiacion:
					return 22f;
				case ParticleKind.Cuajo:
					return 30f;
				case ParticleKind.Tos:
					return 120f;
				case ParticleKind.Aterrizaje:
					return 100f;
				default:
					return 10f;
			}
		}

		public Color GetKindColor()
		{
			switch (this.Kind)
			{
				case ParticleKind.Radiacion:
					return new Color(168, 255, 138, 255);
				case ParticleKind.Cuajo:
					return new Color(255, 232, 178, 255);
				case ParticleKind.Tos:
					return new Color(196, 255, 170, 255);
				case ParticleKind.Aterrizaje:
					return new Color(232, 224, 196, 255);
				default:
					return new Color(255, 246, 214, 255);
			}
		}

		public void SpawnParticle(Particle particle)
		{
			particle.IsActive = true;
			particle.Position.X = this.m_random.Float(this.BoundingBox.Min.X, this.BoundingBox.Max.X);
			particle.Position.Y = this.m_random.Float(this.BoundingBox.Min.Y, this.BoundingBox.Max.Y);
			particle.Position.Z = this.m_random.Float(this.BoundingBox.Min.Z, this.BoundingBox.Max.Z);
			particle.Time = 0f;
			particle.StartColor = this.GetKindColor();
			particle.Color = particle.StartColor;
			switch (this.Kind)
			{
				case ParticleKind.Radiacion:
					particle.Duration = this.m_random.Float(0.7f, 1.3f);
					particle.StartSize = 0.28f * this.m_random.Float(0.8f, 1.3f);
					particle.Velocity = new Vector3(this.m_random.Float(-0.35f, 0.35f), this.m_random.Float(0.8f, 1.6f), this.m_random.Float(-0.35f, 0.35f));
					break;
				case ParticleKind.Cuajo:
					particle.Duration = this.m_random.Float(1f, 1.8f);
					particle.StartSize = 0.55f * this.m_random.Float(0.8f, 1.3f);
					particle.Velocity = new Vector3(this.m_random.Float(-0.1f, 0.1f), this.m_random.Float(0.15f, 0.45f), this.m_random.Float(-0.1f, 0.1f));
					break;
				case ParticleKind.Tos:
					{
						particle.Duration = this.m_random.Float(0.45f, 0.9f);
						particle.StartSize = 0.42f * this.m_random.Float(0.8f, 1.3f);
						Vector3 direction = this.Direction;
						if (direction.LengthSquared() < 0.001f)
						{
							direction = new Vector3(0f, 0f, 1f);
						}
						direction = Vector3.Normalize(direction);
						Vector3 spread = new Vector3(this.m_random.Float(-1f, 1f), this.m_random.Float(-0.35f, 0.65f), this.m_random.Float(-1f, 1f)) * 0.9f;
						particle.Velocity = direction * this.m_random.Float(5f, 8f) + spread;
						break;
					}
				case ParticleKind.Aterrizaje:
					{
						particle.Duration = this.m_random.Float(0.6f, 1.1f);
						particle.StartSize = 0.38f * this.m_random.Float(0.8f, 1.3f);
						Vector3 offset = particle.Position - this.Position;
						offset.Y = 0f;
						if (offset.LengthSquared() < 0.01f)
						{
							offset = new Vector3(this.m_random.Float(-1f, 1f), 0f, this.m_random.Float(-1f, 1f));
						}
						offset = Vector3.Normalize(offset);
						particle.Velocity = offset * this.m_random.Float(1.5f, 3.5f) + new Vector3(0f, this.m_random.Float(0.5f, 1.5f), 0f);
						break;
					}
				default:
					particle.Duration = this.m_random.Float(1.2f, 2f);
					particle.StartSize = 0.32f * this.m_random.Float(0.8f, 1.3f);
					particle.Velocity = new Vector3(this.m_random.Float(-0.15f, 0.15f), this.m_random.Float(0.35f, 0.8f), this.m_random.Float(-0.15f, 0.15f));
					break;
			}
			particle.Size = new Vector2(particle.StartSize);
			particle.TextureSlot = 0;
		}

		public Random m_random = new Random();
		public float m_generationSpeed;
		public float m_toGenerate;
		public float m_age;

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public Vector3 Velocity;
			public Color StartColor;
			public float StartSize;
		}
	}
}
