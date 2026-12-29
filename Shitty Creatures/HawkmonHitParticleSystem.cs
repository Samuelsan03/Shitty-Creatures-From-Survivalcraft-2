using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class HawkmonHitParticleSystem : ParticleSystem<HawkmonHitParticleSystem.Particle>
	{
		public enum HawkmonMove
		{
			None,
			BeakPecker,
			FeatherSlash,
			LoopTheHawk
		}

		public HawkmonMove Move { get; set; }
		public Color Tint { get; set; }
		public bool Stopped { get; set; }
		public BoundingBox BoundingBox { get; set; }

		private Random m_random = new Random();
		private float m_toGenerate;
		private Vector3 m_spawnCenter;
		private Vector3 m_hitDirection;
		private float m_baseSize;
		private float m_speed;

		// Solo boomerang viajero: imita Projectile, pero solo con particulas.
		// Position / Velocity / Spin, igual que Projectile.cs, sin crear Projectile.
		private bool m_isTraveling;
		private Vector3 m_travelDir;
		private float m_travelDistance;
		private Vector3 m_boomerangPos; // = Projectile.Position
		private Vector3 m_boomerangVelocity; // = Projectile.Velocity
		private Vector3 m_boomerangTarget;
		private Vector3 m_spinSide;
		private Vector3 m_spinUp;
		private float m_spinAngle; // = Projectile.Rotation
		private bool m_returning;

		// 1. Rafaga / impacto.
		public HawkmonHitParticleSystem(Vector3 center, HawkmonMove move, Vector3 hitDirection) : base(32)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;

			Move = move;
			m_spawnCenter = center;
			m_hitDirection = hitDirection.LengthSquared() > 0.001f ? Vector3.Normalize(hitDirection) : Vector3.UnitX;
			BoundingBox = new BoundingBox(center - new Vector3(1f), center + new Vector3(1f));
			SetupMove(move);
		}

		// 2. Boomerang que viaja: cabeza -> enemigo -> cabeza. Solo particula, no Projectile.
		public HawkmonHitParticleSystem(Vector3 start, Vector3 target, Vector3 dir, HawkmonMove move) : base(32)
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

			// Imita Projectile: Position + Velocity, sin ser Projectile.
			m_boomerangPos = start;
			m_boomerangTarget = target;
			m_boomerangVelocity = m_travelDir * 10f;
			m_returning = false;
			m_spinAngle = 0f;

			// Ejes para que la pluma gire en el plano perpendicular al vuelo, no solo en XZ.
			Vector3 side = Vector3.Cross(m_travelDir, Vector3.UnitY);
			if (side.LengthSquared() < 0.001f) side = Vector3.UnitX;
			m_spinSide = Vector3.Normalize(side);
			m_spinUp = Vector3.Normalize(Vector3.Cross(m_spinSide, m_travelDir));
		}

		private void SetupMove(HawkmonMove move)
		{
			switch (move)
			{
				case HawkmonMove.BeakPecker:
					// Pico amarillo, picotazos chiquitos y rapidos.
					Tint = new Color(255, 210, 30, 255);
					m_toGenerate = 10;
					m_baseSize = 0.3f;
					m_speed = 3.5f;
					break;
				case HawkmonMove.FeatherSlash:
					// Pluma rojiza/marron, boomerang grande.
					Tint = new Color(180, 60, 40, 255);
					m_toGenerate = 20;
					m_baseSize = 0.5f;
					m_speed = 3f;
					break;
				case HawkmonMove.LoopTheHawk:
					// Garras al voltear en el aire: blanco-amarillo de garra.
					Tint = new Color(255, 240, 180, 255);
					m_toGenerate = 14;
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
				// Igual que Projectile: Position += Velocity * dt
				m_boomerangPos += m_boomerangVelocity * dt;
				// Igual que Projectile: Rotation += AngularVelocity * dt
				m_spinAngle += 15f * dt;

				if (!m_returning)
				{
					// Apex: ya paso el target, invierte Velocity como un rebote y vuelve.
					if (Vector3.Dot(m_boomerangPos - m_boomerangTarget, m_travelDir) >= 0f)
					{
						m_returning = true;
						m_boomerangVelocity = -m_travelDir * 10f;
					}
				}
				else if (Vector3.Distance(m_boomerangPos, m_spawnCenter) <= 0.3f)
				{
					// Volvio a Hawkmon: se recoge la pluma, ahi si termina.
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
							// Boomerang: la pluma gira alrededor de su centro mientras vuela.
							// El giro usa los ejes perpendiculares al vuelo, no el XZ del mundo.
							float spin = m_spinAngle + particle.Offset.X * 10f;
							Vector3 spinOffset = m_spinSide * MathF.Cos(spin) * 0.25f + m_spinUp * MathF.Sin(spin) * 0.25f;
							particle.Position = m_boomerangPos + spinOffset;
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
						particle.Offset = m_random.Vector3(0.3f);
						particle.Position = m_boomerangPos + particle.Offset;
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
					// Color por particula: Beak = amarillo/blanco, Feather = rojizo/marron/blanco.
					if (Move == HawkmonMove.BeakPecker)
					{
						particle.Color = m_random.Bool() ? Tint : Color.White;
					}
					else if (Move == HawkmonMove.FeatherSlash)
					{
						int pick = m_random.Int(0, 2);
						particle.Color = pick == 0 ? Tint : pick == 1 ? new Color(220, 120, 60, 255) : Color.White;
					}
					else
					{
						particle.Color = Tint;
					}
					particle.Size = new Vector2(m_baseSize);
					particle.Time = 0f;
					// Boomerang: tiene que vivir ida + vuelta, no 0.25-0.5s.
					// 7 bloques = 0.7s ida + 0.7s vuelta + 0.2s para que se vea que la recoge.
					particle.Duration = m_isTraveling ? (m_travelDistance * 2f / 10f + 0.2f) : m_random.Float(0.25f, 0.5f);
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
