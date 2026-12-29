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
}
