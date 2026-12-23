using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class FumadorQuimicoBrawnyParticleSystem : ParticleSystem<FumadorQuimicoBrawnyParticleSystem.Particle>
	{
		public enum Kind
		{
			Leak,
			Vent,
			SlamBurst,
			TarTrail,
			TarSplash,
			PoolBubble,
			CorrosionDrip,
			Overpressure
		}

		public enum ColorKind
		{
			Tar,
			Chemical,
			Acid,
			Smoke
		}

		public bool Stopped { get; set; }

		public Vector3 Position { get; set; }

		public BoundingBox BoundingBox { get; set; }

		public float Intensity { get; set; }

		public float Radius { get; set; }

		public FumadorQuimicoBrawnyParticleSystem(Kind kind, Vector3 position, float radius, float duration) : base(CapacityFor(kind))
		{
			this.m_kind = kind;
			this.Position = position;
			this.Radius = radius;
			this.m_duration = duration;
			this.Intensity = 1f;
			BoundingBox boundingBox;
			boundingBox.Min = position - new Vector3(0.5f, 0.5f, 0.5f);
			boundingBox.Max = position + new Vector3(0.5f, 0.5f, 0.5f);
			this.BoundingBox = boundingBox;
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;
		}

		public static int CapacityFor(Kind kind)
		{
			switch (kind)
			{
				case Kind.Leak: return 90;
				case Kind.Vent: return 170;
				case Kind.SlamBurst: return 130;
				case Kind.TarTrail: return 70;
				case Kind.TarSplash: return 100;
				case Kind.PoolBubble: return 80;
				case Kind.CorrosionDrip: return 60;
				case Kind.Overpressure: return 190;
				default: return 60;
			}
		}

		public bool IsBurstKind()
		{
			return this.m_kind == Kind.SlamBurst || this.m_kind == Kind.TarSplash || this.m_kind == Kind.Overpressure;
		}

		public float EmissionRate()
		{
			switch (this.m_kind)
			{
				case Kind.Leak: return (this.Intensity <= 0.01f) ? 0f : 5f + 32f * this.Intensity;
				case Kind.Vent: return 95f;
				case Kind.TarTrail: return 48f;
				case Kind.PoolBubble: return 6f + 5f * this.Radius;
				case Kind.CorrosionDrip: return 16f;
				default: return 0f;
			}
		}

		public int BurstCount()
		{
			switch (this.m_kind)
			{
				case Kind.SlamBurst: return 85;
				case Kind.TarSplash: return 55;
				case Kind.Overpressure: return 135;
				default: return 0;
			}
		}

		public override bool Simulate(float dt)
		{
			this.m_time += dt;
			if (this.m_duration > 0f && this.m_time >= this.m_duration)
			{
				this.Stopped = true;
			}
			if (this.IsBurstKind() && !this.m_burstDone)
			{
				int count = this.BurstCount();
				for (int i = 0; i < base.Particles.Length && count > 0; i++)
				{
					if (!base.Particles[i].IsActive)
					{
						this.SpawnParticle(base.Particles[i]);
						count--;
					}
				}
				this.m_burstDone = true;
				this.Stopped = true;
			}
			else if (!this.Stopped)
			{
				this.m_toGenerate += this.EmissionRate() * dt;
			}
			else
			{
				this.m_toGenerate = 0f;
			}

			bool anyActive = false;
			for (int i = 0; i < base.Particles.Length; i++)
			{
				Particle particle = base.Particles[i];
				if (particle.IsActive)
				{
					particle.Time += dt;
					if (particle.Time >= particle.Duration)
					{
						particle.IsActive = false;
					}
					else
					{
						Vector3 velocity = particle.Velocity;
						velocity.Y += particle.Gravity * dt;
						float drag = MathUtils.Saturate(1f - particle.Drag * dt);
						particle.Velocity = new Vector3(velocity.X * drag, velocity.Y, velocity.Z * drag);
						particle.Position += particle.Velocity * dt;
						float fadeIn = MathUtils.Saturate(particle.Time / (0.15f * particle.Duration));
						float fadeOut = MathUtils.Saturate((particle.Duration - particle.Time) / (0.35f * particle.Duration));
						particle.Color = new Color(particle.BaseColor, (int)(particle.BaseAlpha * fadeIn * fadeOut));
						float size = MathUtils.Lerp(particle.StartSize, particle.EndSize, particle.Time / particle.Duration);
						particle.Size = new Vector2(size);
						anyActive = true;
					}
				}
				else if (!this.Stopped && this.m_toGenerate >= 1f)
				{
					this.SpawnParticle(particle);
					this.m_toGenerate -= 1f;
					anyActive = true;
				}
			}
			this.m_toGenerate = MathUtils.Remainder(this.m_toGenerate, 1f);
			return this.Stopped && !anyActive;
		}

		public void SpawnParticle(Particle particle)
		{
			particle.IsActive = true;
			particle.Time = 0f;
			particle.FlipX = this.m_random.Bool();
			particle.FlipY = this.m_random.Bool();
			particle.TextureSlot = (int)this.m_random.Float(0f, 2.99f);
			Vector3 direction = this.RandomHorizontalDirection();
			switch (this.m_kind)
			{
				case Kind.Leak:
					particle.Position = new Vector3(
							this.m_random.Float(this.BoundingBox.Min.X, this.BoundingBox.Max.X),
							this.m_random.Float(this.BoundingBox.Min.Y, this.BoundingBox.Max.Y),
							this.m_random.Float(this.BoundingBox.Min.Z, this.BoundingBox.Max.Z));
					particle.Velocity = direction * this.m_random.Float(0.05f, 0.35f)
							+ new Vector3(0f, this.m_random.Float(0.45f, 1.15f) * (0.7f + 0.6f * this.Intensity), 0f);
					particle.Duration = this.m_random.Float(0.8f, 1.6f);
					particle.StartSize = this.m_random.Float(0.22f, 0.38f) * (0.7f + 0.6f * this.Intensity);
					particle.EndSize = particle.StartSize * this.m_random.Float(1.8f, 2.6f);
					particle.Gravity = 0.35f;
					particle.Drag = 0.4f;
					particle.BaseAlpha = 70f + 110f * this.Intensity;
					break;
				case Kind.Vent:
					particle.Position = this.Position + direction * this.m_random.Float(0f, 0.35f)
							+ new Vector3(0f, this.m_random.Float(-0.25f, 0.35f), 0f);
					particle.Velocity = direction * this.m_random.Float(2.6f, 5.2f)
							+ new Vector3(0f, this.m_random.Float(0.4f, 1.6f), 0f);
					particle.Duration = this.m_random.Float(0.5f, 1f);
					particle.StartSize = this.m_random.Float(0.34f, 0.55f);
					particle.EndSize = this.m_random.Float(0.95f, 1.35f);
					particle.Gravity = -0.45f;
					particle.Drag = 1.25f;
					particle.BaseAlpha = 175f;
					break;
				case Kind.SlamBurst:
					particle.Position = this.Position + direction * this.m_random.Float(0f, this.Radius)
							+ new Vector3(0f, this.m_random.Float(0f, 0.25f), 0f);
					particle.Velocity = direction * this.m_random.Float(1.8f, 5f)
							+ new Vector3(0f, this.m_random.Float(1f, 3.6f), 0f);
					particle.Duration = this.m_random.Float(0.5f, 1.1f);
					particle.StartSize = this.m_random.Float(0.28f, 0.48f);
					particle.EndSize = this.m_random.Float(0.75f, 1.05f);
					particle.Gravity = -6f;
					particle.Drag = 0.45f;
					particle.BaseAlpha = 205f;
					break;
				case Kind.TarTrail:
					particle.Position = this.Position + direction * this.m_random.Float(0f, 0.16f)
							+ new Vector3(0f, this.m_random.Float(-0.12f, 0.12f), 0f);
					particle.Velocity = direction * this.m_random.Float(0f, 0.25f)
							+ new Vector3(0f, this.m_random.Float(-0.65f, -0.2f), 0f);
					particle.Duration = this.m_random.Float(0.35f, 0.7f);
					particle.StartSize = this.m_random.Float(0.24f, 0.36f);
					particle.EndSize = this.m_random.Float(0.08f, 0.16f);
					particle.Gravity = -2.2f;
					particle.Drag = 0.2f;
					particle.BaseAlpha = 225f;
					break;
				case Kind.TarSplash:
					particle.Position = this.Position + direction * this.m_random.Float(0f, 0.2f);
					particle.Velocity = direction * this.m_random.Float(1.4f, 4.2f)
							+ new Vector3(0f, this.m_random.Float(1.8f, 4.6f), 0f);
					particle.Duration = this.m_random.Float(0.45f, 0.95f);
					particle.StartSize = this.m_random.Float(0.24f, 0.42f);
					particle.EndSize = this.m_random.Float(0.6f, 0.9f);
					particle.Gravity = -7f;
					particle.Drag = 0.35f;
					particle.BaseAlpha = 220f;
					break;
				case Kind.PoolBubble:
					float disc = this.Radius * MathF.Sqrt(this.m_random.Float(0f, 1f)) * 0.92f;
					particle.Position = this.Position + direction * disc + new Vector3(0f, 0.06f, 0f);
					particle.Velocity = direction * this.m_random.Float(0f, 0.12f)
							+ new Vector3(0f, this.m_random.Float(0.16f, 0.48f), 0f);
					particle.Duration = this.m_random.Float(0.6f, 1.3f);
					particle.StartSize = this.m_random.Float(0.16f, 0.3f);
					particle.EndSize = this.m_random.Float(0.36f, 0.55f);
					particle.Gravity = 0.18f;
					particle.Drag = 0.3f;
					particle.BaseAlpha = 155f;
					break;
				case Kind.CorrosionDrip:
					particle.Position = new Vector3(
							this.m_random.Float(this.BoundingBox.Min.X, this.BoundingBox.Max.X),
							this.m_random.Float(this.BoundingBox.Min.Y, this.BoundingBox.Max.Y),
							this.m_random.Float(this.BoundingBox.Min.Z, this.BoundingBox.Max.Z));
					particle.Velocity = direction * 0.08f
							+ new Vector3(0f, this.m_random.Float(-1.7f, -0.8f), 0f);
					particle.Duration = this.m_random.Float(0.4f, 0.8f);
					particle.StartSize = this.m_random.Float(0.14f, 0.24f);
					particle.EndSize = this.m_random.Float(0.06f, 0.12f);
					particle.Gravity = -3f;
					particle.Drag = 0.1f;
					particle.BaseAlpha = 205f;
					break;
				case Kind.Overpressure:
					particle.Position = this.Position + direction * this.m_random.Float(0f, 0.45f)
							+ new Vector3(0f, this.m_random.Float(-0.3f, 0.5f), 0f);
					particle.Velocity = direction * this.m_random.Float(3f, 8.5f)
							+ new Vector3(0f, this.m_random.Float(0.8f, 5.2f), 0f);
					particle.Duration = this.m_random.Float(0.7f, 1.5f);
					particle.StartSize = this.m_random.Float(0.38f, 0.62f);
					particle.EndSize = this.m_random.Float(1.1f, 1.55f);
					particle.Gravity = -2.6f;
					particle.Drag = 1.35f;
					particle.BaseAlpha = 215f;
					break;
			}
			particle.BaseColor = ResolveColor(this.PickColor());
			particle.Color = new Color(particle.BaseColor, (int)particle.BaseAlpha);
			particle.Size = new Vector2(particle.StartSize);
		}

		public Vector3 RandomHorizontalDirection()
		{
			float x = this.m_random.Float(-1f, 1f);
			float z = this.m_random.Float(-1f, 1f);
			float lengthSquared = x * x + z * z;
			if (lengthSquared < 0.01f)
			{
				return new Vector3(1f, 0f, 0f);
			}
			float length = MathF.Sqrt(lengthSquared);
			return new Vector3(x / length, 0f, z / length);
		}

		// Único punto donde se resuelve un ColorKind -> Color.
		public static Color ResolveColor(ColorKind kind)
		{
			switch (kind)
			{
				case ColorKind.Tar:
					return new Color(16, 24, 14, 255);
				case ColorKind.Chemical:
					return new Color(86, 180, 60, 255);
				case ColorKind.Acid:
					return new Color(140, 230, 80, 255);
				case ColorKind.Smoke:
					return new Color(70, 84, 66, 255);
				default:
					return new Color(86, 180, 60, 255);
			}
		}

		public ColorKind PickColor()
		{
			float roll = this.m_random.Float(0f, 1f);
			switch (this.m_kind)
			{
				case Kind.Leak:
					return (roll < 0.55f) ? ColorKind.Smoke
							: ((roll < 0.85f) ? ColorKind.Chemical : ColorKind.Tar);
				case Kind.Vent:
					return (roll < 0.5f) ? ColorKind.Chemical
							: ((roll < 0.8f) ? ColorKind.Tar : ColorKind.Acid);
				case Kind.SlamBurst:
					return (roll < 0.55f) ? ColorKind.Tar
							: ((roll < 0.85f) ? ColorKind.Chemical : ColorKind.Smoke);
				case Kind.TarTrail:
				case Kind.TarSplash:
					return (roll < 0.85f) ? ColorKind.Tar : ColorKind.Chemical;
				case Kind.PoolBubble:
					return (roll < 0.45f) ? ColorKind.Chemical
							: ((roll < 0.75f) ? ColorKind.Acid : ColorKind.Tar);
				case Kind.CorrosionDrip:
					return (roll < 0.6f) ? ColorKind.Acid : ColorKind.Chemical;
				case Kind.Overpressure:
					return (roll < 0.4f) ? ColorKind.Tar
							: ((roll < 0.75f) ? ColorKind.Chemical
							: ((roll < 0.9f) ? ColorKind.Smoke : ColorKind.Acid));
				default:
					return ColorKind.Chemical;
			}
		}

		public Kind m_kind;
		public float m_duration;
		public float m_time;
		public float m_toGenerate;
		public bool m_burstDone;
		public Random m_random = new Random();

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public Vector3 Velocity;
			public Color BaseColor;
			public float BaseAlpha;
			public float StartSize;
			public float EndSize;
			public float Gravity;
			public float Drag;
		}
	}
}
