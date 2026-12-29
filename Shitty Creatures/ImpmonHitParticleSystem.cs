using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class ImpmonHitParticleSystem : ParticleSystem<ImpmonHitParticleSystem.Particle>
	{
		public enum ImpmonMove
		{
			None,
			NightOfFire,
			Summon,
			DadadadaKick,
			DarkSong,
			NightOfBlizzard
		}

		public ImpmonMove Move { get; set; }
		public Color Tint { get; set; }
		public bool Stopped { get; set; }
		public BoundingBox BoundingBox { get; set; }

		private Random m_random = new Random();
		private float m_toGenerate;
		private Vector3 m_spawnCenter;
		private Vector3 m_hitDirection;
		private float m_baseSize;
		private float m_speed;

		// Solo proyectil viajero: centro se mueve.
		private bool m_isTraveling;
		private Vector3 m_travelDir;
		private float m_travelDistance;
		private float m_traveled;

		// 1. Rafaga / impacto.
		public ImpmonHitParticleSystem(Vector3 center, ImpmonMove move, Vector3 hitDirection) : base(32)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;

			Move = move;
			m_spawnCenter = center;
			m_hitDirection = hitDirection.LengthSquared() > 0.001f ? Vector3.Normalize(hitDirection) : Vector3.UnitX;
			BoundingBox = new BoundingBox(center - new Vector3(1f), center + new Vector3(1f));
			SetupMove(move);
		}

		// 2. Proyectil que viaja: mano -> enemigo. Igual que FireBabyFlame / FireSolShot.
		public ImpmonHitParticleSystem(Vector3 start, Vector3 target, Vector3 dir, ImpmonMove move) : base(32)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;

			Move = move;
			m_spawnCenter = start;
			m_hitDirection = dir.LengthSquared() > 0.001f ? Vector3.Normalize(dir) : Vector3.UnitX;
			BoundingBox = new BoundingBox(start - new Vector3(0.5f), start + new Vector3(0.5f));
			SetupMove(move);

			m_isTraveling = true;
			m_travelDir = m_hitDirection;
			m_travelDistance = Vector3.Distance(start, target);
			m_traveled = 0f;
		}

		private void SetupMove(ImpmonMove move)
		{
			switch (move)
			{
				case ImpmonMove.NightOfFire:
					// Fuego negro / morado oscuro, bolitas chiquitas.
					Tint = new Color(140, 40, 200, 255);
					m_toGenerate = 12;
					m_baseSize = 0.35f;
					m_speed = 3.5f;
					break;
				case ImpmonMove.Summon:
					// Bola gigante fuego + hielo. El color se mezcla por particula en Simulate.
					Tint = new Color(255, 120, 0, 255);
					m_toGenerate = 24;
					m_baseSize = 0.55f;
					m_speed = 3f;
					break;
				case ImpmonMove.DadadadaKick:
					// Pataditas rapidas: morado oscuro, chiquitas.
					Tint = new Color(160, 60, 220, 255);
					m_toGenerate = 10;
					m_baseSize = 0.35f;
					m_speed = 3.5f;
					break;
				case ImpmonMove.DarkSong:
					// Nube de oscuridad del grito: grande y lenta.
					Tint = new Color(60, 0, 90, 255);
					m_toGenerate = 22;
					m_baseSize = 0.6f;
					m_speed = 2f;
					break;
				case ImpmonMove.NightOfBlizzard:
					// Fragmentos de hielo oscuro: celeste hielo.
					Tint = new Color(120, 200, 255, 255);
					m_toGenerate = 16;
					m_baseSize = 0.4f;
					m_speed = 3.5f;
					break;
				default:
					Tint = Color.White;
					m_toGenerate = 6;
					m_baseSize = 0.3f;
					m_speed = 2f;
					break;
			}
		}

		public override bool Simulate(float dt)
		{
			bool flag = false;
			if (m_isTraveling)
			{
				m_traveled += 10f * dt;
				if (m_traveled >= m_travelDistance)
				{
					Stopped = true;
				}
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
						if (m_isTraveling)
						{
							// La bola viaja entera: centro + offset fijo de cada particula.
							particle.Position = m_spawnCenter + m_travelDir * m_traveled + particle.Offset;
						}
						else
						{
							particle.Position += particle.Velocity * dt;
							particle.Velocity.Y -= 4f * dt;
						}
						float f = 1f - particle.Time / particle.Duration;
						particle.Size = new Vector2(0.3f * f + 0.05f);
						particle.TextureSlot = (int)MathUtils.Min(9.900001f * particle.Time / particle.Duration, 8f);
						particle.FlipX = m_random.Bool();
						particle.FlipY = m_random.Bool();
					}
					else
					{
						particle.IsActive = false;
					}
				}
				else if (!Stopped && m_toGenerate >= 1f)
				{
					particle.IsActive = true;
					if (m_isTraveling)
					{
						// Nace pegada a la bola, no en cubo al azar.
						particle.Offset = m_random.Vector3(0.3f);
						particle.Position = m_spawnCenter + m_travelDir * m_traveled + particle.Offset;
						particle.Velocity = Vector3.Zero;
					}
					else
					{
						particle.Position = new Vector3(
								m_random.Float(BoundingBox.Min.X, BoundingBox.Max.X),
								m_random.Float(BoundingBox.Min.Y, BoundingBox.Max.Y),
								m_random.Float(BoundingBox.Min.Z, BoundingBox.Max.Z));
						particle.Velocity = m_random.Vector3(2f);
						particle.Velocity.Y += 1f;
						particle.Offset = Vector3.Zero;
					}
					// Color por particula: NightOfFire = negro/morado, Summon = naranja/hielo/blanco.
					if (Move == ImpmonMove.NightOfFire)
					{
						particle.Color = m_random.Bool() ? new Color(30, 0, 50, 255) : Tint;
					}
					else if (Move == ImpmonMove.Summon)
					{
						int pick = m_random.Int(0, 2);
						particle.Color = pick == 0 ? new Color(255, 120, 0, 255) : pick == 1 ? new Color(120, 200, 255, 255) : Color.White;
					}
					else if (Move == ImpmonMove.DarkSong)
					{
						particle.Color = m_random.Bool() ? new Color(20, 0, 35, 255) : Tint;
					}
					else if (Move == ImpmonMove.NightOfBlizzard)
					{
						particle.Color = m_random.Bool() ? Color.White : Tint;
					}
					else
					{
						particle.Color = Tint;
					}
					particle.Size = new Vector2(m_baseSize);
					particle.Time = 0f;
					particle.Duration = m_random.Float(0.25f, 0.5f);
					particle.TextureSlot = 0;
					m_toGenerate -= 1f;
					flag = true;
				}
			}
			if (m_toGenerate < 1f && !m_isTraveling)
			{
				Stopped = true;
			}
			return Stopped && !flag;
		}

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public Vector3 Velocity;
			public Vector3 Offset;
		}
	}

	// Quemadura de oscuridad propia de Impmon. NO usa ComponentOnFire ni SetOnFire:
	// Night of Fire son llamas de oscuridad y Summon es fuego + hielo, no fuego original.
	// El daño lo hace esta particula siguiendo al objetivo, con su color oscuro.
	public class ImpmonDarkFlameParticleSystem : ParticleSystem<ImpmonDarkFlameParticleSystem.Particle>
	{
		public bool Stopped { get; set; }
		public BoundingBox BoundingBox { get; set; }

		private Random m_random = new Random();
		private ComponentCreature m_target;
		private ComponentCreature m_attacker;
		private ImpmonHitParticleSystem.ImpmonMove m_move;
		private float m_duration;
		private float m_tickTimer;
		private float m_toGenerate;

		public ImpmonDarkFlameParticleSystem(ComponentCreature target, ComponentCreature attacker, ImpmonHitParticleSystem.ImpmonMove move, float duration) : base(32)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;

			m_target = target;
			m_attacker = attacker;
			m_move = move;
			m_duration = duration;
			m_tickTimer = 0.5f;
			if (target != null && target.ComponentBody != null)
			{
				BoundingBox = target.ComponentBody.BoundingBox;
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

				// El agua apaga la llama oscura igual que apaga el fuego, pero sin tocar el original.
				if (m_target.ComponentBody.ImmersionFactor > 0.5f && m_target.ComponentBody.ImmersionFluidBlock is WaterBlock)
				{
					Stopped = true;
				}

				BoundingBox = m_target.ComponentBody.BoundingBox;

				// Daño por tick propio: medio tick de fuego original cada 0.5s,
				// usando FireResilience del objetivo, causa 21 o 22 segun la tecnica.
				m_tickTimer -= dt;
				if (!Stopped && m_tickTimer <= 0f)
				{
					m_tickTimer = 0.5f;
					float resilience = Math.Max(1f, m_target.ComponentHealth.FireResilience);
					int key = m_move == ImpmonHitParticleSystem.ImpmonMove.Summon ? 22 : 21;
					m_target.ComponentHealth.Injure(0.5f / resilience, m_attacker, false, LanguageControl.Get("ComponentDigimonBehavior", key));
				}

				m_toGenerate += 14f * dt;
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
						particle.Size = new Vector2(0.35f * f + 0.05f);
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
						m_random.Float(box.Min.Y, box.Min.Y + 0.6f),
						m_random.Float(box.Min.Z, box.Max.Z));
					particle.Velocity = new Vector3(m_random.Float(-0.3f, 0.3f), m_random.Float(1f, 1.8f), m_random.Float(-0.3f, 0.3f));
					// Night of Fire: negro/morado. Summon: morado con hielo, sin naranja de fuego original.
					if (m_move == ImpmonHitParticleSystem.ImpmonMove.Summon)
					{
						particle.Color = m_random.Bool() ? new Color(120, 200, 255, 255) : new Color(140, 40, 200, 255);
					}
					else
					{
						particle.Color = m_random.Bool() ? new Color(30, 0, 50, 255) : new Color(140, 40, 200, 255);
					}
					particle.Size = new Vector2(0.35f);
					particle.Time = 0f;
					particle.Duration = m_random.Float(0.4f, 0.7f);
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
