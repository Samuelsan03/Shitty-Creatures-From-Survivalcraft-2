using System;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	// Conversion estilo Minecraft: zombie -> ahogado.
	// En Minecraft la cabeza del zombie debe estar bajo el agua 30 segundos para
	// empezar a temblar, y 15 segundos despues se convierte en ahogado, y una vez
	// empezada la conversion ya no se puede parar aunque salga del agua.
	// Aqui: tu criatura (BreathingMode.Air) -> AquaticInfected (BreathingMode.Water).
	// Ademas tiene el gatillo que pediste: si esta bajo el agua y a punto de morir
	// (vida baja), empieza a convertirse de inmediato sin esperar los 30 segundos.
	// Durante la conversion es invulnerable para que el ahogamiento no la mate
	// antes de terminar, igual que en Minecraft que la conversion la salva.
	public class ComponentAquaticConversion : Component, IUpdateable
	{
		public UpdateOrder UpdateOrder
		{
			get
			{
				return UpdateOrder.Default;
			}
		}

		public virtual void Update(float dt)
		{
			if (this.m_hasTransformed)
			{
				return;
			}
			if (this.m_componentHealth == null || this.m_componentHealth.Health <= 0f)
			{
				return;
			}
			if (this.m_componentSpawn != null && this.m_componentSpawn.IsDespawning)
			{
				return;
			}
			// El jugador nunca se convierte. AquaticInfected ya respira agua, no se reconvierte.
			if (this.m_isPlayer || this.m_componentHealth.BreathingMode == BreathingMode.Water)
			{
				return;
			}

			bool headUnderwater = this.IsHeadUnderwater();

			if (!this.m_isConverting)
			{
				if (headUnderwater)
				{
					this.m_timeUnderwater += dt;
				}
				else
				{
					// Antes de empezar, salir del agua resetea el contador, como en Minecraft.
					this.m_timeUnderwater = 0f;
				}

				bool startByTime = this.m_timeUnderwater >= this.m_timeUnderwaterToStartConversion;
				bool startByLowHealth = headUnderwater && this.m_componentHealth.Health <= this.m_lowHealthThreshold;
				if (startByTime || startByLowHealth)
				{
					this.StartConversion();
				}
			}
			else
			{
				// Una vez empezada, es irreversible aunque salga del agua, como en Minecraft.
				this.m_conversionTimeLeft -= dt;

				// Mantener particulas siguiendo al cuerpo durante el tembleque / conversion.
				if (this.m_particleSystem != null && this.m_componentBody != null)
				{
					this.m_particleSystem.BoundingBox = this.m_componentBody.BoundingBox;
				}

				if (this.m_conversionTimeLeft <= 0f)
				{
					this.Transform();
				}
			}
		}

		public virtual bool IsHeadUnderwater()
		{
			if (this.m_componentBody == null || this.m_componentCreature == null || this.m_subsystemTerrain == null)
			{
				return false;
			}
			Vector3 position = this.m_componentBody.Position;
			float eyeY = this.m_componentCreature.ComponentCreatureModel.EyePosition.Y;
			int contents = this.m_subsystemTerrain.Terrain.GetCellContents(
				Terrain.ToCell(position.X),
				Terrain.ToCell(eyeY),
				Terrain.ToCell(position.Z));
			Block block = BlocksManager.Blocks[contents];
			// Agua si, magma no. Es el mismo chequeo que usa ComponentHealth para quitar Air,
			// pero aqui pedimos la cabeza (EyePosition), no los pies, como en Minecraft.
			return block is FluidBlock && !(block is MagmaBlock);
		}

		public virtual void StartConversion()
		{
			if (this.m_isConverting || this.m_hasTransformed)
			{
				return;
			}
			this.m_isConverting = true;
			this.m_conversionTimeLeft = this.m_conversionDuration;

			// Que no muera ahogada a mitad de la conversion.
			this.m_componentHealth.IsInvulnerable = true;

			if (this.m_particleSystem == null)
			{
				// Mezcla shapes + agua, independiente. Ya no usa el shapes original.
				this.m_particleSystem = new AquaticConversionParticleSystem(this.m_subsystemTerrain, this.m_componentBody.BoundingBox);
				this.m_subsystemParticles.AddParticleSystem(this.m_particleSystem, false);
			}
			this.m_particleSystem.BoundingBox = this.m_componentBody.BoundingBox;
			this.m_subsystemAudio.PlaySound("Audio/Shapeshift", 1f, 0f, this.m_componentBody.Position, 3f, true);
		}

		public virtual void Transform()
		{
			if (this.m_hasTransformed || string.IsNullOrEmpty(this.m_aquaticEntityTemplateName))
			{
				return;
			}
			if (this.m_spawnEntityTemplateName != null)
			{
				return;
			}
			this.m_hasTransformed = true;
			this.m_spawnEntityTemplateName = this.m_aquaticEntityTemplateName;

			// Mismo truco que ComponentShapeshifter: despawn con duracion corta y
			// en Despawned aparece la nueva criatura en la misma posicion.
			// La nueva criatura nace con vida llena, como el ahogado en Minecraft.
			this.m_componentSpawn.DespawnDuration = 0.5f;
			this.m_componentSpawn.Despawn();
		}

		public virtual void ComponentSpawn_Despawned(ComponentSpawn componentSpawn)
		{
			if (!string.IsNullOrEmpty(this.m_spawnEntityTemplateName))
			{
				Entity entity = DatabaseManager.CreateEntity(base.Project, this.m_spawnEntityTemplateName, true);
				ComponentBody componentBody = entity.FindComponent<ComponentBody>(true);
				componentBody.Position = this.m_componentBody.Position;
				componentBody.Rotation = this.m_componentBody.Rotation;
				componentBody.Velocity = this.m_componentBody.Velocity;
				entity.FindComponent<ComponentSpawn>(true).SpawnDuration = 0.5f;
				ModsManager.HookAction("OnDespawned", delegate (ModLoader modLoader)
				{
					modLoader.OnDespawned(entity, componentSpawn);
					return false;
				});
				base.Project.AddEntity(entity);
			}
			if (this.m_particleSystem != null)
			{
				this.m_particleSystem.Stopped = true;
			}
		}

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			this.m_subsystemTerrain = base.Project.FindSubsystem<SubsystemTerrain>(true);
			this.m_subsystemParticles = base.Project.FindSubsystem<SubsystemParticles>(true);
			this.m_subsystemAudio = base.Project.FindSubsystem<SubsystemAudio>(true);
			this.m_componentBody = base.Entity.FindComponent<ComponentBody>(true);
			this.m_componentHealth = base.Entity.FindComponent<ComponentHealth>(true);
			this.m_componentSpawn = base.Entity.FindComponent<ComponentSpawn>(true);
			this.m_componentCreature = base.Entity.FindComponent<ComponentCreature>(true);
			this.m_isPlayer = base.Entity.FindComponent<ComponentPlayer>() != null;

			this.m_aquaticEntityTemplateName = valuesDictionary.GetValue<string>("AquaticEntityTemplateName", "AquaticInfected");
			if (string.IsNullOrEmpty(this.m_aquaticEntityTemplateName))
			{
				this.m_aquaticEntityTemplateName = "AquaticInfected";
			}
			this.m_timeUnderwaterToStartConversion = valuesDictionary.GetValue<float>("TimeUnderwaterToStartConversion", 30f);
			if (this.m_timeUnderwaterToStartConversion <= 0f)
			{
				this.m_timeUnderwaterToStartConversion = 30f;
			}
			this.m_conversionDuration = valuesDictionary.GetValue<float>("ConversionDuration", 15f);
			if (this.m_conversionDuration <= 0f)
			{
				this.m_conversionDuration = 15f;
			}
			this.m_lowHealthThreshold = valuesDictionary.GetValue<float>("LowHealthThreshold", 0.2f);

			// Si se guardo a mitad de la conversion, retomarla al cargar.
			this.m_timeUnderwater = valuesDictionary.GetValue<float>("TimeUnderwater", 0f);
			this.m_isConverting = valuesDictionary.GetValue<bool>("IsConverting", false);
			this.m_conversionTimeLeft = valuesDictionary.GetValue<float>("ConversionTimeLeft", this.m_conversionDuration);
			if (this.m_isConverting)
			{
				this.m_componentHealth.IsInvulnerable = true;
				this.m_particleSystem = new AquaticConversionParticleSystem(this.m_subsystemTerrain, this.m_componentBody.BoundingBox);
				this.m_subsystemParticles.AddParticleSystem(this.m_particleSystem, false);
				this.m_particleSystem.BoundingBox = this.m_componentBody.BoundingBox;
			}

			ComponentSpawn componentSpawn = this.m_componentSpawn;
			componentSpawn.Despawned = (Action<ComponentSpawn>)Delegate.Combine(componentSpawn.Despawned, new Action<ComponentSpawn>(this.ComponentSpawn_Despawned));
		}

		public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap)
		{
			valuesDictionary.SetValue<float>("TimeUnderwater", this.m_timeUnderwater);
			valuesDictionary.SetValue<bool>("IsConverting", this.m_isConverting);
			valuesDictionary.SetValue<float>("ConversionTimeLeft", this.m_conversionTimeLeft);
		}

		public SubsystemTerrain m_subsystemTerrain;
		public SubsystemParticles m_subsystemParticles;
		public SubsystemAudio m_subsystemAudio;
		public ComponentBody m_componentBody;
		public ComponentHealth m_componentHealth;
		public ComponentSpawn m_componentSpawn;
		public ComponentCreature m_componentCreature;
		public bool m_isPlayer;

		public string m_aquaticEntityTemplateName;
		public float m_timeUnderwaterToStartConversion = 30f;
		public float m_conversionDuration = 15f;
		public float m_lowHealthThreshold = 0.2f;

		public float m_timeUnderwater;
		public bool m_isConverting;
		public float m_conversionTimeLeft;
		public bool m_hasTransformed;
		public string m_spawnEntityTemplateName;
		public AquaticConversionParticleSystem m_particleSystem;
	}
}
