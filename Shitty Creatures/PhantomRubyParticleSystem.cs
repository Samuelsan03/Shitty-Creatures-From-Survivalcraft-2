using System;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Sistema de particulas propio para el Phantom Ruby.
	// No reutiliza ShapeshiftParticleSystem: este es de un solo disparo (burst).
	// Se crea, se lanza y se muere solo, igual que KillParticleSystem en ComponentHealth.
	// Reusa la textura "Textures/ShapeshiftParticle" tenida de rojo, asi no necesitas
	// agregar un archivo de textura nuevo. Si luego tienes un cubo, cambia solo esa linea.
	public class PhantomRubyParticleSystem : ParticleSystem<PhantomRubyParticleSystem.Particle>
	{
		public enum PhantomEffect
		{
			Burst,   // explosion en esfera, para impactos y teletransporte
			Ring,    // anillo horizontal, para cambio de fase
			Pillar,  // columna que sube, para el muro de cubos
			Vortex,  // particulas que convergen al centro, para Null Space Rift
			Trail,    // chispas cortas, para la estela de los proyectiles
			Aura     // emisor continuo tipo FireParticleSystem, SOLO para las copias
		}

		public bool Stopped { get; set; }

		public Vector3 Position
		{
			get { return m_center; }
			set { m_center = value; }
		}

		private Vector3 m_center;
		private float m_toGenerate;
		private PhantomEffect m_effect;
		private Color m_baseColor;
		private int m_count;
		private float m_speed;
		private float m_size;
		private float m_duration;
		private bool m_spawned;
		private Engine.Random m_random = new Engine.Random();

		public PhantomRubyParticleSystem(Vector3 center, PhantomEffect effect, Color color, int count, float speed, float size, float duration)
				: base(120)
		{
			base.Texture = ContentManager.Get<Texture2D>("Textures/ShapeshiftParticle");
			base.TextureSlotsCount = 3;
			m_center = center;
			m_effect = effect;
			m_baseColor = color;
			m_count = MathUtils.Clamp(count, 1, 120);
			m_speed = speed;
			m_size = size;
			m_duration = MathUtils.Max(duration, 0.1f);
		}

		// Atajo para no escribir AddParticleSystem en cada ataque.
		public static void Spawn(SubsystemParticles particles, Vector3 center, PhantomEffect effect, Color color, int count, float speed, float size, float duration)
		{
			if (particles == null) return;
			particles.AddParticleSystem(new PhantomRubyParticleSystem(center, effect, color, count, speed, size, duration), false);
		}

		public static void SpawnBurst(SubsystemParticles particles, Vector3 center, Color color, int count)
		{
			Spawn(particles, center, PhantomEffect.Burst, color, count, 5f, 0.45f, 0.8f);
		}

		// Aura continua de las copias, como el fuego pero tenida Ruby.
		// Devuelve el sistema porque hay que moverlo con la copia y
		// apagarlo con Stopped al disolverla. En Aura, count = particulas
		// por segundo (35, el maximo al que llega ShapeshiftParticleSystem),
		// speed = velocidad de subida, duration = vida de cada particula.
		public static PhantomRubyParticleSystem SpawnAura(SubsystemParticles particles, Vector3 center, Color color)
		{
			if (particles == null) return null;
			PhantomRubyParticleSystem aura = new PhantomRubyParticleSystem(center, PhantomEffect.Aura, color, 35, 1.2f, 0.35f, 0.9f);
			particles.AddParticleSystem(aura, false);
			return aura;
		}

		private void SpawnAuraParticle(Particle p)
		{
			p.IsActive = true;
			p.Time = 0f;
			p.Duration = m_duration * m_random.Float(0.6f, 1.4f);
			// Mezcla rosa con rojo oscuro, como el glitch de las copias en Forces.
			p.Color = m_random.Float(0f, 1f) < 0.35f
				? Color.Lerp(m_baseColor, new Color(180, 0, 25), 0.7f)
				: m_baseColor;
			p.Size = new Vector2(m_size * m_random.Float(0.7f, 1.3f));
			// Nace pegada al cuerpo: anillo de 0.15 a 0.45 de radio y a
			// cualquier altura del cuerpo, y sube como el fuego.
			float angle = m_random.Float(0f, MathF.PI * 2f);
			float radius = m_random.Float(0.15f, 0.45f);
			p.Position = m_center + new Vector3(MathF.Cos(angle) * radius, m_random.Float(-0.9f, 0.7f), MathF.Sin(angle) * radius);
			p.Velocity = new Vector3(m_random.Float(-0.15f, 0.15f), m_speed * m_random.Float(0.7f, 1.4f), m_random.Float(-0.15f, 0.15f));
		}

		private void SpawnAll()
		{
			int spawned = 0;
			for (int i = 0; i < base.Particles.Length && spawned < m_count; i++)
			{
				Particle p = base.Particles[i];
				if (p.IsActive) continue;

				p.IsActive = true;
				p.Time = 0f;
				p.Duration = m_duration * m_random.Float(0.7f, 1.3f);
				p.Color = m_baseColor;
				p.Size = new Vector2(m_size * m_random.Float(0.7f, 1.3f));

				switch (m_effect)
				{
					case PhantomEffect.Ring:
						{
							float angle = m_random.Float(0f, MathF.PI * 2f);
							float radius = m_random.Float(1.2f, 2.2f);
							p.Position = m_center + new Vector3(MathF.Cos(angle) * radius, m_random.Float(-0.2f, 0.5f), MathF.Sin(angle) * radius);
							p.Velocity = new Vector3(MathF.Cos(angle), 0.15f, MathF.Sin(angle)) * m_speed * 0.5f;
							break;
						}
					case PhantomEffect.Pillar:
						{
							p.Position = m_center + new Vector3(m_random.Float(-0.4f, 0.4f), m_random.Float(-0.5f, 0.5f), m_random.Float(-0.4f, 0.4f));
							p.Velocity = new Vector3(m_random.Float(-0.5f, 0.5f), m_random.Float(3f, 6f), m_random.Float(-0.5f, 0.5f));
							break;
						}
					case PhantomEffect.Vortex:
						{
							// Nace en una esfera alrededor del centro y cae hacia el centro.
							Vector3 offset = new Vector3(m_random.Float(-2f, 2f), m_random.Float(-1f, 2f), m_random.Float(-2f, 2f));
							p.Position = m_center + offset;
							Vector3 toCenter = m_center - p.Position;
							if (toCenter.LengthSquared() < 0.01f) toCenter = new Vector3(0f, 1f, 0f);
							toCenter = Vector3.Normalize(toCenter);
							// Un poco de giro para que se vea como remolino, no solo linea recta.
							Vector3 swirl = new Vector3(-toCenter.Z, 0f, toCenter.X);
							p.Velocity = toCenter * m_speed + swirl * (m_speed * 0.6f);
							break;
						}
					case PhantomEffect.Trail:
						{
							p.Position = m_center + new Vector3(m_random.Float(-0.2f, 0.2f), m_random.Float(-0.2f, 0.2f), m_random.Float(-0.2f, 0.2f));
							p.Velocity = new Vector3(m_random.Float(-1f, 1f), m_random.Float(-0.5f, 1f), m_random.Float(-1f, 1f));
							break;
						}
					default: // Burst
						{
							p.Position = m_center + new Vector3(m_random.Float(-0.3f, 0.3f), m_random.Float(-0.3f, 0.3f), m_random.Float(-0.3f, 0.3f));
							Vector3 dir = new Vector3(m_random.Float(-1f, 1f), m_random.Float(-1f, 1f), m_random.Float(-1f, 1f));
							if (dir.LengthSquared() < 0.01f) dir = new Vector3(0f, 1f, 0f);
							dir = Vector3.Normalize(dir);
							p.Velocity = dir * m_speed * m_random.Float(0.4f, 1f);
							break;
						}
				}
				spawned++;
			}
		}

		public override bool Simulate(float dt)
		{
			bool isAura = m_effect == PhantomEffect.Aura;
			if (isAura)
			{
				// Como FireParticleSystem: acumula y va generando de a poco,
				// no todo de golpe. Stopped corta el chorro, no las vivas.
				if (!Stopped) m_toGenerate += m_count * dt;
			}
			else if (!m_spawned)
			{
				SpawnAll();
				m_spawned = true;
			}

			bool anyActive = false;
			for (int i = 0; i < base.Particles.Length; i++)
			{
				Particle p = base.Particles[i];
				if (!p.IsActive)
				{
					if (isAura && !Stopped && m_toGenerate >= 1f)
					{
						m_toGenerate -= 1f;
						SpawnAuraParticle(p);
					}
					else continue;
				}

				anyActive = true;
				p.Time += dt;
				if (p.Time > p.Duration)
				{
					p.IsActive = false;
					continue;
				}

				p.Position += p.Velocity * dt;
				// Freno suave para que no salgan volando para siempre.
				// Aura sin freno: sube parejo como el fuego.
				float damping = 1f;
				if (isAura) damping = 0f;
				else if (m_effect == PhantomEffect.Vortex) damping = 0.4f;
				else if (m_effect == PhantomEffect.Pillar) damping = 0.8f;
				else damping = 2f;
				p.Velocity *= MathUtils.Max(0f, 1f - damping * dt);

				// En Vortex las particulas aceleran hacia el centro en vez de frenar.
				if (m_effect == PhantomEffect.Vortex)
				{
					Vector3 toCenter = m_center - p.Position;
					if (toCenter.LengthSquared() > 0.01f)
						p.Velocity += Vector3.Normalize(toCenter) * (m_speed * 2f) * dt;
				}

				// Se achica al morir y anima la textura como ShapeshiftParticleSystem.
				// Aura se achica poco, tamano casi constante como el fuego.
				float life = 1f - (p.Time / p.Duration);
				p.Size = new Vector2(m_size * (isAura ? (0.6f + 0.4f * life) : MathUtils.Max(life, 0.1f)));
				p.FlipX = m_random.Bool();
				p.FlipY = m_random.Bool();
				p.TextureSlot = (int)MathUtils.Min(9.9f * p.Time / p.Duration, 8f);
			}

			if (isAura)
			{
				m_toGenerate = MathUtils.Remainder(m_toGenerate, 1f);
				// Como Fire/Shapeshift: termina cuando esta apagado Y ya
				// murio la ultima particula. Si no, sigue emitiendo.
				return Stopped && !anyActive;
			}

			// true = ya termino, el SubsystemParticles lo borra solo.
			return !anyActive;
		}

		public class Particle : Game.Particle
		{
			public float Time;
			public float Duration;
			public Vector3 Velocity;
		}
	}
}
