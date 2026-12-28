using System;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentTumbasMoradasShapeshifter : Component, IUpdateable
	{
		// (get) Token: 0x06000EA7 RID: 3751 RVA: 0x00057D59 File Offset: 0x00055F59
		// (set) Token: 0x06000EA8 RID: 3752 RVA: 0x00057D61 File Offset: 0x00055F61
		public bool IsEnabled { get; set; }

		// (get) Token: 0x06000EA9 RID: 3753 RVA: 0x00057D6A File Offset: 0x00055F6A
		public UpdateOrder UpdateOrder
		{
			get
			{
				return UpdateOrder.Default;
			}
		}

		public virtual void Update(float dt)
		{
			bool firstUpdate = this.m_firstUpdate;
			this.m_firstUpdate = false;
			// En su casa la luna no le afecta: ni el normal se vuelve Alfa
			// ni el Alfa revierte a su forma original.
			if (this.m_subsystemGameInfo.DirectoryName.EndsWith(SubsystemTumbasMoradasPortalBehavior.TumbasMoradasFolderName))
			{
				return;
			}
			bool areSupernaturalCreaturesEnabled = this.m_subsystemGameInfo.WorldSettings.AreSupernaturalCreaturesEnabled;
			bool isDay = this.m_subsystemSky.SkyLightIntensity > 0.25f;
			bool isNormalNight = this.m_subsystemSky.SkyLightIntensity < 0.1f && this.m_subsystemSky.MoonPhase != 0 && this.m_subsystemSky.MoonPhase != 4;
			bool isMoonNight = this.m_subsystemSky.SkyLightIntensity < 0.1f && (this.m_subsystemSky.MoonPhase == 0 || this.m_subsystemSky.MoonPhase == 4);
			if (firstUpdate && ((!string.IsNullOrEmpty(this.m_dayEntityTemplateName) && (!areSupernaturalCreaturesEnabled || isDay || isNormalNight)) || (!string.IsNullOrEmpty(this.m_nightEntityTemplateName) && areSupernaturalCreaturesEnabled && isMoonNight)))
			{
				// Recien aparecido, por huevo o como sea, ya nace en la forma
				// que no toca: no espera el timer random ni el cambio de dia.
				this.m_timeToSwitch = 0f;
			}
			if (!this.m_componentSpawn.IsDespawning && this.m_componentHealth.Health > 0f)
			{
				// Volver a la forma normal no depende de la probabilidad:
				// si salio de su casa como Alfa, en el mundo normal revierte.
				if (!areSupernaturalCreaturesEnabled && !string.IsNullOrEmpty(this.m_dayEntityTemplateName))
				{
					this.ShapeshiftTo(this.m_dayEntityTemplateName);
				}
				else if ((isDay || isNormalNight) && !string.IsNullOrEmpty(this.m_dayEntityTemplateName))
				{
					// Dia o noche normal: el Alfa revierte a su forma normal,
					// no se queda Alfa esperando el amanecer.
					this.m_timeToSwitch -= 2f * dt;
					if (this.m_timeToSwitch <= 0f)
					{
						this.ShapeshiftTo(this.m_dayEntityTemplateName);
					}
				}
				else if (areSupernaturalCreaturesEnabled && isMoonNight && !string.IsNullOrEmpty(this.m_nightEntityTemplateName))
				{
					// Solo luna llena (0) o luna nueva (4): el normal se vuelve Alfa.
					// Sin depender de la probabilidad: si nace de huevo en esa
					// noche, se transforma igual que si ya estaba en el mundo.
					this.m_timeToSwitch -= dt;
					if (this.m_timeToSwitch <= 0f)
					{
						this.ShapeshiftTo(this.m_nightEntityTemplateName);
					}
				}
			}
			if (!string.IsNullOrEmpty(this.m_spawnEntityTemplateName))
			{
				if (this.m_particleSystem == null)
				{
					this.m_particleSystem = new ShapeshiftParticleSystem();
					this.m_subsystemParticles.AddParticleSystem(this.m_particleSystem, false);
				}
				this.m_particleSystem.BoundingBox = this.m_componentBody.BoundingBox;
			}
		}

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			this.m_subsystemGameInfo = base.Project.FindSubsystem<SubsystemGameInfo>(true);
			this.m_subsystemSky = base.Project.FindSubsystem<SubsystemSky>(true);
			this.m_subsystemParticles = base.Project.FindSubsystem<SubsystemParticles>(true);
			this.m_subsystemAudio = base.Project.FindSubsystem<SubsystemAudio>(true);
			this.m_componentSpawn = base.Entity.FindComponent<ComponentSpawn>(true);
			this.m_componentBody = base.Entity.FindComponent<ComponentBody>(true);
			this.m_componentHealth = base.Entity.FindComponent<ComponentHealth>(true);
			this.m_dayEntityTemplateName = valuesDictionary.GetValue<string>("DayEntityTemplateName");
			this.m_nightEntityTemplateName = valuesDictionary.GetValue<string>("NightEntityTemplateName");
			float value = valuesDictionary.GetValue<float>("Probability");
			if (!string.IsNullOrEmpty(this.m_dayEntityTemplateName))
			{
				DatabaseManager.FindEntityValuesDictionary(this.m_dayEntityTemplateName, true);
			}
			if (!string.IsNullOrEmpty(this.m_nightEntityTemplateName))
			{
				DatabaseManager.FindEntityValuesDictionary(this.m_nightEntityTemplateName, true);
			}
			this.m_timeToSwitch = ComponentTumbasMoradasShapeshifter.s_random.Float(3f, 15f);
			this.IsEnabled = (ComponentTumbasMoradasShapeshifter.s_random.Float(0f, 1f) < value);
			ComponentSpawn componentSpawn = this.m_componentSpawn;
			componentSpawn.Despawned = (Action<ComponentSpawn>)Delegate.Combine(componentSpawn.Despawned, new Action<ComponentSpawn>(this.ComponentSpawn_Despawned));
		}

		public virtual void ShapeshiftTo(string entityTemplateName)
		{
			if (string.IsNullOrEmpty(this.m_spawnEntityTemplateName))
			{
				this.m_spawnEntityTemplateName = entityTemplateName;
				this.m_componentSpawn.DespawnDuration = 3f;
				this.m_componentSpawn.Despawn();
				this.m_subsystemAudio.PlaySound("Audio/Shapeshift", 1f, 0f, this.m_componentBody.Position, 3f, true);
			}
		}

		public virtual void ComponentSpawn_Despawned(ComponentSpawn componentSpawn)
		{
			if (this.m_componentHealth.Health > 0f && !string.IsNullOrEmpty(this.m_spawnEntityTemplateName))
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

		public SubsystemGameInfo m_subsystemGameInfo;

		public SubsystemSky m_subsystemSky;

		public SubsystemParticles m_subsystemParticles;

		public SubsystemAudio m_subsystemAudio;

		public ComponentSpawn m_componentSpawn;

		public ComponentBody m_componentBody;

		public ComponentHealth m_componentHealth;

		public ShapeshiftParticleSystem m_particleSystem;

		public string m_nightEntityTemplateName;

		public string m_dayEntityTemplateName;

		public float m_timeToSwitch;

		public bool m_firstUpdate = true;

		public string m_spawnEntityTemplateName;

		public static Random s_random = new Random();
	}
}
