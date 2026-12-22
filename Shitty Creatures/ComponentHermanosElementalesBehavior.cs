using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentHermanosElementalesBehavior : ComponentBehavior, IUpdateable
	{
		// El enum va DENTRO de la clase, no independiente.
		public enum Tipo
		{
			Agua,
			Lava
		}

		public override float ImportanceLevel
		{
			get { return 0f; }
		}

		public UpdateOrder UpdateOrder
		{
			get { return UpdateOrder.Default; }
		}

		public Tipo TipoActual
		{
			get { return this.m_tipo; }
		}

		// Saturacion si es Agua, Calor si es Lava. Siempre 0 a 100.
		public float Recurso
		{
			get { return this.m_recurso; }
		}

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			this.m_subsystemTerrain = base.Project.FindSubsystem<SubsystemTerrain>(true);
			this.m_subsystemParticles = base.Project.FindSubsystem<SubsystemParticles>(true);
			this.m_subsystemBodies = base.Project.FindSubsystem<SubsystemBodies>(true);
			this.m_subsystemWeather = base.Project.FindSubsystem<SubsystemWeather>(true);
			this.m_componentCreature = base.Entity.FindComponent<ComponentCreature>(true);
			this.m_componentChaseBehavior = base.Entity.FindComponent<ComponentChaseBehavior>();
			this.m_componentHerdBehavior = base.Entity.FindComponent<ComponentHerdBehavior>();
			this.m_componentOnFire = base.Entity.FindComponent<ComponentOnFire>();

			// UNICO diccionario del Load: el Tipo, con el type del enum de arriba.
			// Nada de string, nada de int.
			this.m_tipo = valuesDictionary.GetValue<Tipo>("Tipo");

			this.m_recurso = (this.m_tipo == Tipo.Agua) ? 80f : 70f;
			this.m_cooldownChorro = 1f;
			this.m_cooldownBola = 1.5f;

			// ComponentHealth exige ComponentOnFire, asi que no se quita del xdb:
			// se le esconde la particula vanilla y el aura propia hace el visual.
			if (this.m_componentOnFire != null)
			{
				this.m_componentOnFire.m_hideFireParticle = true;
			}
		}

		public override void OnEntityRemoved()
		{
			this.DetenerTodo();
		}

		public void Update(float dt)
		{
			if (this.m_componentCreature.ComponentHealth.Health <= 0f)
			{
				if (!this.m_muerto)
				{
					this.m_muerto = true;
					this.CancelarCarga();
					this.DetenerTodo();
				}
				return;
			}

			this.m_cooldownChorro = MathUtils.Max(this.m_cooldownChorro - dt, 0f);
			this.m_cooldownOleada = MathUtils.Max(this.m_cooldownOleada - dt, 0f);
			this.m_cooldownEmboscada = MathUtils.Max(this.m_cooldownEmboscada - dt, 0f);
			this.m_cooldownBola = MathUtils.Max(this.m_cooldownBola - dt, 0f);
			this.m_vaporCooldown = MathUtils.Max(this.m_vaporCooldown - dt, 0f);
			this.m_rastroTiempo = MathUtils.Max(this.m_rastroTiempo - dt, 0f);
			this.m_vaporVisualTiempo = MathUtils.Max(this.m_vaporVisualTiempo - dt, 0f);
			this.m_cargaParticulaTiempo = MathUtils.Max(this.m_cargaParticulaTiempo - dt, 0f);

			if (this.m_empapadoTiempo > 0f)
			{
				this.m_empapadoTiempo -= dt;
				if (this.m_empapadoTiempo <= 0f)
				{
					this.m_empapado = 0;
					this.m_empapadoObjetivo = null;
				}
			}

			this.ActualizarRecurso(dt);
			this.ActualizarAura();
			this.ActualizarProyectiles(dt);
			this.ActualizarZonasBrasas(dt);
			this.ActualizarEmboscada(dt);

			ComponentCreature target = this.GetCurrentTarget();

			if (this.m_cargando)
			{
				this.ActualizarCarga(dt);
			}
			else if (target != null)
			{
				if (this.m_tipo == Tipo.Agua)
				{
					this.ActualizarAgua(dt, target);
				}
				else
				{
					this.ActualizarLava(dt, target);
				}
			}

			this.m_vaporCheckTiempo -= dt;
			if (this.m_vaporCheckTiempo <= 0f)
			{
				this.m_vaporCheckTiempo = 0.5f;
				this.IntentarVapor(target);
			}
		}

		// ================= RECURSO: SATURACION / CALOR =================

		private bool EnAgua
		{
			get
			{
				ComponentBody body = this.m_componentCreature.ComponentBody;
				return body.ImmersionFactor > 0.05f && body.ImmersionFluidBlock is WaterBlock;
			}
		}

		private bool EnMagma
		{
			get
			{
				ComponentBody body = this.m_componentCreature.ComponentBody;
				return body.ImmersionFactor > 0.05f && body.ImmersionFluidBlock is MagmaBlock;
			}
		}

		private float IntensidadLluvia()
		{
			if (this.m_subsystemWeather == null)
			{
				return 0f;
			}
			Vector3 position = this.m_componentCreature.ComponentBody.Position;
			PrecipitationShaftInfo info = this.m_subsystemWeather.GetPrecipitationShaftInfo(Terrain.ToCell(position.X), Terrain.ToCell(position.Z));
			if (info.Intensity <= 0f)
			{
				return 0f;
			}
			// Bajo techo el YLimit queda por encima y no le cae la lluvia.
			if (position.Y + 1.6f < (float)info.YLimit)
			{
				return 0f;
			}
			return info.Intensity * ((info.Type == PrecipitationType.Snow) ? 0.5f : 1f);
		}

		private void ActualizarRecurso(float dt)
		{
			bool enAgua = this.EnAgua;
			bool enMagma = this.EnMagma;
			float lluvia = this.IntensidadLluvia();
			bool tocandoFuego = this.m_componentOnFire != null && (this.m_componentOnFire.TouchesFire || this.m_componentOnFire.IsOnFire);
			if (this.m_componentOnFire != null && this.m_componentOnFire.IsOnFire)
			{
				// El fuego no lo quema: lo alimenta o lo evapora, segun el tipo.
				this.m_componentOnFire.Extinguish();
			}

			if (this.m_tipo == Tipo.Agua)
			{
				if (enAgua)
				{
					this.m_recurso += 18f * dt;
				}
				if (lluvia > 0f)
				{
					this.m_recurso += 12f * lluvia * dt;
				}
				if (tocandoFuego || enMagma)
				{
					// En magma/fuego se cura, pero se evapora.
					this.m_componentCreature.ComponentHealth.Heal(0.02f * dt);
					this.m_recurso -= 14f * dt;
					this.VaporVisual();
				}
				else if (!enAgua && lluvia <= 0f)
				{
					this.m_recurso -= 1.2f * dt;
				}
			}
			else
			{
				if (enMagma)
				{
					this.m_recurso += 16f * dt;
					this.m_componentCreature.ComponentHealth.Heal(0.008f * dt);
				}
				if (tocandoFuego)
				{
					this.m_recurso += 10f * dt;
				}
				if (enAgua)
				{
					this.m_recurso -= 26f * dt;
					this.VaporVisual();
					if (this.m_recurso <= 0f && this.m_componentCreature.ComponentBody.ImmersionFactor > 0.5f)
					{
						// Sumergido y sin calor: se apaga a la fuerza.
						this.m_danoPropioTiempo -= dt;
						if (this.m_danoPropioTiempo <= 0f)
						{
							this.m_danoPropioTiempo = 1f;
							this.m_componentCreature.ComponentHealth.Injure(0.01f, null, false, string.Format(LanguageControl.Get("ComponentHermanosElementalesBehavior", 11), this.m_componentCreature.DisplayName));
						}
					}
				}
				if (lluvia > 0f)
				{
					this.m_recurso -= 9f * lluvia * dt;
					this.VaporVisual();
				}
				else if (!enMagma && !tocandoFuego && !enAgua)
				{
					this.m_recurso -= 0.8f * dt;
				}
			}

			this.m_recurso = MathUtils.Min(MathUtils.Max(this.m_recurso, 0f), 100f);
		}

		private void VaporVisual()
		{
			if (this.m_vaporVisualTiempo > 0f)
			{
				return;
			}
			this.m_vaporVisualTiempo = 0.45f;
			this.CrearParticulasAgua(HombreAguaParticleSystem.Mode.Vapor, this.Centro(), Vector3.Zero, 0.45f, 0.7f);
		}

		// ================= AGUA =================

		private void ActualizarAgua(float dt, ComponentCreature target)
		{
			Vector3 centro = this.Centro();
			Vector3 centroTarget = target.ComponentBody.BoundingBox.Center();
			float distancia = Vector3.Distance(centro, centroTarget);

			// Corriente: si el objetivo esta en el agua, lo arrastra hacia el.
			ComponentBody bodyTarget = target.ComponentBody;
			if (bodyTarget.ImmersionFactor > 0.05f && bodyTarget.ImmersionFluidBlock is WaterBlock && distancia < 7f && this.m_recurso >= 10f)
			{
				this.m_tickTiempo -= dt;
				if (this.m_tickTiempo <= 0f)
				{
					this.m_tickTiempo = 0.5f;
					this.m_recurso -= 2f;
					this.Danar(target, 0.008f, string.Format(LanguageControl.Get("ComponentHermanosElementalesBehavior", 5), this.m_componentCreature.DisplayName));
					Vector3 haciaMi = centro - centroTarget;
					haciaMi.Y = 0f;
					if (haciaMi.LengthSquared() > 0.01f)
					{
						bodyTarget.ApplyImpulse(Vector3.Normalize(haciaMi) * 1.4f + new Vector3(0f, -0.4f, 0f));
					}
					this.CrearParticulasAgua(HombreAguaParticleSystem.Mode.Salpicadura, centroTarget, Vector3.Zero, 0.4f, 0f);
				}
			}

			// Oleada: empuje en area si se le acercan.
			if (distancia < 4.5f && this.m_cooldownOleada <= 0f && this.m_recurso >= 30f)
			{
				this.m_recurso -= 30f;
				this.m_cooldownOleada = 6f;
				float radio = this.EnAgua ? 5.5f : 4f;
				Vector3 direccion = centroTarget - centro;
				direccion.Y = 0f;
				direccion = (direccion.LengthSquared() > 0.01f) ? Vector3.Normalize(direccion) : this.m_componentCreature.ComponentBody.Matrix.Forward;
				this.CrearParticulasAgua(HombreAguaParticleSystem.Mode.Oleada, centro, direccion, 1f, 0f);
				this.AplicarArea(centro, radio, 0.04f, 7f, 3f, true, false, string.Format(LanguageControl.Get("ComponentHermanosElementalesBehavior", 3), this.m_componentCreature.DisplayName));
				return;
			}

			// Emboscada: desde el agua salta encima del objetivo.
			if (this.EnAgua && distancia >= 7f && distancia <= 16f && this.m_cooldownEmboscada <= 0f && this.m_recurso >= 25f)
			{
				this.m_recurso -= 25f;
				this.m_cooldownEmboscada = 9f;
				Vector3 direccion = centroTarget - centro;
				direccion.Y = 0f;
				direccion = Vector3.Normalize(direccion);
				this.CrearParticulasAgua(HombreAguaParticleSystem.Mode.Salpicadura, centro, Vector3.Zero, 1f, 0f);
				this.m_componentCreature.ComponentBody.ApplyImpulse(direccion * 12f + new Vector3(0f, 5f, 0f));
				this.m_emboscadaActiva = true;
				this.m_emboscadaTiempo = 0.95f;
				return;
			}

			// Chorro a presion: carga y dispara.
			if (distancia >= 5f && distancia <= 18f && this.m_cooldownChorro <= 0f && this.m_recurso >= 20f)
			{
				this.m_recurso -= 20f;
				this.m_cooldownChorro = 4f;
				this.IniciarCarga(target, 0.7f);
			}
		}

		private void ActualizarEmboscada(float dt)
		{
			if (!this.m_emboscadaActiva)
			{
				return;
			}
			this.m_emboscadaTiempo -= dt;
			if (this.m_emboscadaTiempo > 0f)
			{
				return;
			}
			this.m_emboscadaActiva = false;
			Vector3 centro = this.Centro();
			this.CrearParticulasAgua(HombreAguaParticleSystem.Mode.Salpicadura, centro, Vector3.Zero, 1f, 0f);
			this.AplicarArea(centro, 3.5f, 0.035f, 5f, 2.5f, true, false, string.Format(LanguageControl.Get("ComponentHermanosElementalesBehavior", 4), this.m_componentCreature.DisplayName));
		}

		// ================= LAVA =================

		private void ActualizarLava(float dt, ComponentCreature target)
		{
			Vector3 centro = this.Centro();
			Vector3 centroTarget = target.ComponentBody.BoundingBox.Center();
			float distancia = Vector3.Distance(centro, centroTarget);

			if (distancia < 3f)
			{
				// Peleando de cerca se calienta.
				this.m_recurso = MathUtils.Min(this.m_recurso + 2.5f * dt, 100f);
			}

			// Erupcion: calor al maximo, o una vez por vida si baja de 35%.
			bool porCalor = this.m_recurso >= 100f;
			bool porVida = this.m_componentCreature.ComponentHealth.Health < 0.35f && !this.m_erupcionVidaUsada && distancia < 10f;
			if (porCalor || porVida)
			{
				if (this.m_componentCreature.ComponentHealth.Health < 0.35f)
				{
					this.m_erupcionVidaUsada = true;
				}
				this.m_recurso = 20f;
				this.m_cooldownBola = MathUtils.Max(this.m_cooldownBola, 3f);
				this.CrearParticulasLava(HombreLavaParticleSystem.Mode.Erupcion, centro, Vector3.Zero, 1f, 0f);
				this.AplicarArea(centro, 5f, 0.06f, 8f, 4f, false, true, string.Format(LanguageControl.Get("ComponentHermanosElementalesBehavior", 7), this.m_componentCreature.DisplayName));
				this.CrearZonaBrasas(this.m_componentCreature.ComponentBody.Position, 4f);
				return;
			}

			// Aura quemante: con calor alto quema al que este pegado.
			if (this.m_recurso >= 50f && distancia < 2.6f)
			{
				this.m_tickTiempo -= dt;
				if (this.m_tickTiempo <= 0f)
				{
					this.m_tickTiempo = 0.5f;
					this.Danar(target, 0.01f, string.Format(LanguageControl.Get("ComponentHermanosElementalesBehavior", 8), this.m_componentCreature.DisplayName));
					this.CrearParticulasLava(HombreLavaParticleSystem.Mode.Brasas, centroTarget, Vector3.Zero, 0.35f, 0.5f);
				}
			}

			// Rastro de brasas: con calor alto deja brasas al caminar.
			if (this.m_recurso >= 60f && this.m_rastroTiempo <= 0f && this.m_componentCreature.ComponentBody.Velocity.LengthSquared() > 1f)
			{
				this.m_rastroTiempo = 1.2f;
				this.m_recurso -= 2f;
				this.CrearZonaBrasas(this.m_componentCreature.ComponentBody.Position, 4f);
			}

			// Bola de magma: carga y la lanza en arco.
			if (distancia >= 6f && distancia <= 24f && this.m_cooldownBola <= 0f && this.m_recurso >= 25f)
			{
				this.m_recurso -= 25f;
				this.m_cooldownBola = 4.5f;
				this.IniciarCarga(target, 0.9f);
			}
		}

		private void CrearZonaBrasas(Vector3 posicion, float duracion)
		{
			while (this.m_zonasBrasas.Count >= 6)
			{
				ZonaBrasas vieja = this.m_zonasBrasas[0];
				if (vieja.Particulas != null)
				{
					vieja.Particulas.IsStopped = true;
				}
				this.m_zonasBrasas.RemoveAt(0);
			}
			ZonaBrasas zona = new ZonaBrasas();
			zona.Posicion = posicion;
			zona.TiempoRestante = duracion;
			zona.Tick = 0f;
			zona.Particulas = this.CrearParticulasLava(HombreLavaParticleSystem.Mode.Brasas, posicion + new Vector3(0f, 0.2f, 0f), Vector3.Zero, 0.8f, duracion);
			this.m_zonasBrasas.Add(zona);
		}

		private void ActualizarZonasBrasas(float dt)
		{
			for (int i = this.m_zonasBrasas.Count - 1; i >= 0; i--)
			{
				ZonaBrasas zona = this.m_zonasBrasas[i];
				zona.TiempoRestante -= dt;
				zona.Tick -= dt;
				if (zona.Tick <= 0f)
				{
					zona.Tick = 0.5f;
					this.AplicarArea(zona.Posicion + new Vector3(0f, 0.5f, 0f), 2.2f, 0.008f, 0f, 0f, false, false, string.Format(LanguageControl.Get("ComponentHermanosElementalesBehavior", 9), this.m_componentCreature.DisplayName));
				}
				if (zona.TiempoRestante <= 0f)
				{
					if (zona.Particulas != null)
					{
						zona.Particulas.IsStopped = true;
					}
					this.m_zonasBrasas.RemoveAt(i);
				}
			}
		}

		// ================= CARGA Y PROYECTIL =================

		private void IniciarCarga(ComponentCreature target, float duracion)
		{
			this.m_cargando = true;
			this.m_cargaTiempo = duracion;
			this.m_objetivoCarga = target;
		}

		private void CancelarCarga()
		{
			this.m_cargando = false;
			this.m_objetivoCarga = null;
			if (this.m_componentCreature != null && this.m_componentCreature.ComponentCreatureModel != null)
			{
				this.m_componentCreature.ComponentCreatureModel.AimHandAngleOrder = 0f;
			}
		}

		private void ActualizarCarga(float dt)
		{
			ComponentCreature target = this.m_objetivoCarga;
			if (target == null || target.ComponentHealth.Health <= 0f || !target.Entity.IsAddedToProject)
			{
				this.CancelarCarga();
				return;
			}

			// Solo mira y levanta la mano: no toca caminar ni el Chase.
			this.m_componentCreature.ComponentCreatureModel.LookAtOrder = new Vector3?(target.ComponentCreatureModel.EyePosition);
			this.m_componentCreature.ComponentCreatureModel.AimHandAngleOrder = (this.m_tipo == Tipo.Agua) ? 1.5f : 1.7f;

			if (this.m_cargaParticulaTiempo <= 0f)
			{
				this.m_cargaParticulaTiempo = 0.2f;
				Vector3 mano = this.m_componentCreature.ComponentCreatureModel.EyePosition + this.m_componentCreature.ComponentBody.Matrix.Forward * 0.6f;
				if (this.m_tipo == Tipo.Agua)
				{
					this.CrearParticulasAgua(HombreAguaParticleSystem.Mode.Salpicadura, mano, Vector3.Zero, 0.3f, 0.4f);
				}
				else
				{
					this.CrearParticulasLava(HombreLavaParticleSystem.Mode.Brasas, mano, Vector3.Zero, 0.3f, 0.4f);
				}
			}

			this.m_cargaTiempo -= dt;
			if (this.m_cargaTiempo > 0f)
			{
				return;
			}

			this.m_cargando = false;
			this.m_objetivoCarga = null;
			this.m_componentCreature.ComponentCreatureModel.AimHandAngleOrder = 0f;
			this.LanzarProyectil(target);
		}

		private void LanzarProyectil(ComponentCreature target)
		{
			bool esMagma = this.m_tipo == Tipo.Lava;
			Vector3 origen = this.m_componentCreature.ComponentCreatureModel.EyePosition + this.m_componentCreature.ComponentBody.Matrix.Forward * 0.6f;
			Vector3 destino = target.ComponentBody.BoundingBox.Center();
			float distancia = Vector3.Distance(origen, destino);
			float velocidad = esMagma ? 18f : 22f;
			// Adelanta un poco el tiro segun la velocidad del objetivo.
			destino += target.ComponentBody.Velocity * (distancia / velocidad) * 0.5f;
			if (esMagma)
			{
				// La bola de magma va en arco, el chorro va recto.
				destino.Y += distancia * 0.18f;
			}
			Vector3 direccion = destino - origen;
			direccion = (direccion.LengthSquared() > 0.01f) ? Vector3.Normalize(direccion) : this.m_componentCreature.ComponentBody.Matrix.Forward;

			Proyectil proyectil = new Proyectil();
			proyectil.Posicion = origen;
			proyectil.Velocidad = direccion * velocidad;
			proyectil.EsMagma = esMagma;
			proyectil.Tiempo = 3f;
			if (esMagma)
			{
				proyectil.ParticulasLava = this.CrearParticulasLava(HombreLavaParticleSystem.Mode.BolaMagma, origen, direccion, 1f, 0f);
			}
			else
			{
				proyectil.ParticulasAgua = this.CrearParticulasAgua(HombreAguaParticleSystem.Mode.Chorro, origen, direccion, 1f, 0f);
			}
			this.m_proyectiles.Add(proyectil);
		}

		private void ActualizarProyectiles(float dt)
		{
			for (int i = this.m_proyectiles.Count - 1; i >= 0; i--)
			{
				Proyectil proyectil = this.m_proyectiles[i];
				proyectil.Tiempo -= dt;
				proyectil.Velocidad.Y -= (proyectil.EsMagma ? 14f : 6f) * dt;
				proyectil.Posicion += proyectil.Velocidad * dt;
				if (proyectil.ParticulasAgua != null)
				{
					proyectil.ParticulasAgua.Position = proyectil.Posicion;
				}
				if (proyectil.ParticulasLava != null)
				{
					proyectil.ParticulasLava.Position = proyectil.Posicion;
				}

				ComponentCreature impactoDirecto = null;
				this.m_bodies.Clear();
				this.m_subsystemBodies.FindBodiesAroundPoint(new Vector2(proyectil.Posicion.X, proyectil.Posicion.Z), 2.5f, this.m_bodies);
				for (int j = 0; j < this.m_bodies.Count; j++)
				{
					ComponentCreature creature = this.m_bodies.Array[j].Entity.FindComponent<ComponentCreature>();
					if (creature != null && !this.EsAliado(creature) && creature.ComponentHealth.Health > 0f)
					{
						if (Vector3.Distance(proyectil.Posicion, creature.ComponentBody.BoundingBox.Center()) < 1.2f)
						{
							impactoDirecto = creature;
							break;
						}
					}
				}

				bool impactoTerreno = false;
				int cellValue = this.m_subsystemTerrain.Terrain.GetCellValue(Terrain.ToCell(proyectil.Posicion.X), Terrain.ToCell(proyectil.Posicion.Y), Terrain.ToCell(proyectil.Posicion.Z));
				int contents = Terrain.ExtractContents(cellValue);
				if (contents != 0 && BlocksManager.Blocks[contents].IsCollidable_(cellValue))
				{
					impactoTerreno = true;
				}

				if (impactoDirecto != null || impactoTerreno || proyectil.Tiempo <= 0f)
				{
					if (proyectil.ParticulasAgua != null)
					{
						proyectil.ParticulasAgua.IsStopped = true;
					}
					if (proyectil.ParticulasLava != null)
					{
						proyectil.ParticulasLava.IsStopped = true;
					}
					if (impactoDirecto != null || impactoTerreno)
					{
						this.ImpactoProyectil(proyectil, impactoDirecto);
					}
					this.m_proyectiles.RemoveAt(i);
				}
			}
		}

		private void ImpactoProyectil(Proyectil proyectil, ComponentCreature impactoDirecto)
		{
			if (proyectil.EsMagma)
			{
				this.CrearParticulasLava(HombreLavaParticleSystem.Mode.Erupcion, proyectil.Posicion, Vector3.Zero, 0.6f, 0f);
				this.AplicarArea(proyectil.Posicion, 2.8f, 0.05f, 5f, 2.5f, false, true, string.Format(LanguageControl.Get("ComponentHermanosElementalesBehavior", 6), this.m_componentCreature.DisplayName));
				this.CrearZonaBrasas(proyectil.Posicion, 4f);
				return;
			}

			this.CrearParticulasAgua(HombreAguaParticleSystem.Mode.Salpicadura, proyectil.Posicion, Vector3.Zero, 0.8f, 0f);
			this.AplicarArea(proyectil.Posicion, 1.8f, 0.03f, 4f, 1.5f, true, false, string.Format(LanguageControl.Get("ComponentHermanosElementalesBehavior", 1), this.m_componentCreature.DisplayName));

			// Empapado: al tercer chorro directo revienta.
			if (impactoDirecto != null)
			{
				if (this.m_empapadoObjetivo == impactoDirecto)
				{
					this.m_empapado++;
				}
				else
				{
					this.m_empapadoObjetivo = impactoDirecto;
					this.m_empapado = 1;
				}
				this.m_empapadoTiempo = 6f;
				if (this.m_empapado >= 3)
				{
					this.m_empapado = 0;
					this.m_empapadoObjetivo = null;
					this.m_empapadoTiempo = 0f;
					Vector3 centro = impactoDirecto.ComponentBody.BoundingBox.Center();
					this.CrearParticulasAgua(HombreAguaParticleSystem.Mode.Salpicadura, centro, Vector3.Zero, 1f, 0f);
					this.Danar(impactoDirecto, 0.04f, string.Format(LanguageControl.Get("ComponentHermanosElementalesBehavior", 2), this.m_componentCreature.DisplayName));
					Vector3 direccion = centro - this.Centro();
					direccion.Y = 0f;
					direccion = (direccion.LengthSquared() > 0.01f) ? Vector3.Normalize(direccion) : this.m_componentCreature.ComponentBody.Matrix.Forward;
					impactoDirecto.ComponentBody.ApplyImpulse(direccion * 7f + new Vector3(0f, 3f, 0f));
				}
			}
		}

		// ================= VAPOR ENTRE HERMANOS =================

		private void IntentarVapor(ComponentCreature target)
		{
			if (this.m_vaporCooldown > 0f || target == null || this.m_recurso < 15f)
			{
				return;
			}
			ComponentHermanosElementalesBehavior hermano = null;
			foreach (ComponentBody body in this.m_subsystemBodies.Bodies)
			{
				ComponentHermanosElementalesBehavior otro = body.Entity.FindComponent<ComponentHermanosElementalesBehavior>();
				if (otro != null && otro != this && otro.m_tipo != this.m_tipo && otro.m_componentCreature.ComponentHealth.Health > 0f)
				{
					if (Vector3.Distance(this.Centro(), otro.Centro()) < 10f)
					{
						hermano = otro;
						break;
					}
				}
			}
			if (hermano == null || hermano.m_recurso < 15f || hermano.m_vaporCooldown > 0f)
			{
				return;
			}
			Vector3 centroTarget = target.ComponentBody.BoundingBox.Center();
			if (Vector3.Distance(this.Centro(), centroTarget) >= 7f && Vector3.Distance(hermano.Centro(), centroTarget) >= 7f)
			{
				return;
			}

			// Se pone el cooldown a los dos de una vez para que no se duplique.
			this.m_vaporCooldown = 12f;
			hermano.m_vaporCooldown = 12f;
			this.m_recurso -= 10f;
			hermano.m_recurso -= 10f;
			Vector3 puntoMedio = 0.5f * (this.Centro() + hermano.Centro());
			this.CrearParticulasAgua(HombreAguaParticleSystem.Mode.Vapor, puntoMedio, Vector3.Zero, 1f, 0f);
			this.AplicarArea(puntoMedio, 4.5f, 0.03f, 7f, 2f, false, false, string.Format(LanguageControl.Get("ComponentHermanosElementalesBehavior", 10), this.m_componentCreature.DisplayName));
		}

		// ================= AURA Y PARTICULAS =================

		private void ActualizarAura()
		{
			if (this.m_recurso <= 1f)
			{
				if (this.m_auraAgua != null)
				{
					this.m_auraAgua.IsStopped = true;
					this.m_auraAgua = null;
				}
				if (this.m_auraLava != null)
				{
					this.m_auraLava.IsStopped = true;
					this.m_auraLava = null;
				}
				return;
			}
			if (this.m_tipo == Tipo.Agua)
			{
				if (this.m_auraAgua == null)
				{
					this.m_auraAgua = this.CrearParticulasAgua(HombreAguaParticleSystem.Mode.Aura, this.Centro(), Vector3.Zero, this.m_recurso / 100f, 0f);
				}
				this.m_auraAgua.Position = this.Centro();
				this.m_auraAgua.BoundingBox = this.m_componentCreature.ComponentBody.BoundingBox;
				this.m_auraAgua.Intensidad = this.m_recurso / 100f;
				this.m_auraAgua.IsStopped = false;
			}
			else
			{
				if (this.m_auraLava == null)
				{
					this.m_auraLava = this.CrearParticulasLava(HombreLavaParticleSystem.Mode.Aura, this.Centro(), Vector3.Zero, this.m_recurso / 100f, 0f);
				}
				this.m_auraLava.Position = this.Centro();
				this.m_auraLava.BoundingBox = this.m_componentCreature.ComponentBody.BoundingBox;
				this.m_auraLava.Intensidad = this.m_recurso / 100f;
				this.m_auraLava.IsStopped = false;
			}
		}

		private HombreAguaParticleSystem CrearParticulasAgua(HombreAguaParticleSystem.Mode modo, Vector3 posicion, Vector3 direccion, float intensidad, float duracion)
		{
			HombreAguaParticleSystem sistema = new HombreAguaParticleSystem(modo, posicion, direccion, intensidad, duracion);
			this.m_subsystemParticles.AddParticleSystem(sistema, false);
			return sistema;
		}

		private HombreLavaParticleSystem CrearParticulasLava(HombreLavaParticleSystem.Mode modo, Vector3 posicion, Vector3 direccion, float intensidad, float duracion)
		{
			HombreLavaParticleSystem sistema = new HombreLavaParticleSystem(modo, posicion, direccion, intensidad, duracion);
			this.m_subsystemParticles.AddParticleSystem(sistema, false);
			return sistema;
		}

		private void DetenerTodo()
		{
			if (this.m_auraAgua != null)
			{
				this.m_auraAgua.IsStopped = true;
				this.m_auraAgua = null;
			}
			if (this.m_auraLava != null)
			{
				this.m_auraLava.IsStopped = true;
				this.m_auraLava = null;
			}
			for (int i = 0; i < this.m_proyectiles.Count; i++)
			{
				if (this.m_proyectiles[i].ParticulasAgua != null)
				{
					this.m_proyectiles[i].ParticulasAgua.IsStopped = true;
				}
				if (this.m_proyectiles[i].ParticulasLava != null)
				{
					this.m_proyectiles[i].ParticulasLava.IsStopped = true;
				}
			}
			this.m_proyectiles.Clear();
			for (int i = 0; i < this.m_zonasBrasas.Count; i++)
			{
				if (this.m_zonasBrasas[i].Particulas != null)
				{
					this.m_zonasBrasas[i].Particulas.IsStopped = true;
				}
			}
			this.m_zonasBrasas.Clear();
		}

		// ================= DANO Y OBJETIVO =================

		private ComponentCreature GetCurrentTarget()
		{
			if (this.m_componentChaseBehavior == null || !this.m_componentChaseBehavior.IsActive)
			{
				return null;
			}
			ComponentCreature target = this.m_componentChaseBehavior.Target;
			if (target == null || target.ComponentHealth.Health <= 0f || this.EsAliado(target))
			{
				return null;
			}
			return target;
		}

		private bool EsAliado(ComponentCreature creature)
		{
			if (creature == this.m_componentCreature)
			{
				return true;
			}
			// El hermano nunca recibe dano del otro.
			if (creature.Entity.FindComponent<ComponentHermanosElementalesBehavior>() != null)
			{
				return true;
			}
			if (this.m_componentHerdBehavior != null && !string.IsNullOrEmpty(this.m_componentHerdBehavior.HerdName))
			{
				ComponentHerdBehavior herd = creature.Entity.FindComponent<ComponentHerdBehavior>();
				if (herd != null && herd.HerdName == this.m_componentHerdBehavior.HerdName)
				{
					return true;
				}
			}
			return false;
		}

		private void Danar(ComponentCreature creature, float fraccionVida, string causa)
		{
			if (creature == null || this.EsAliado(creature) || creature.ComponentHealth.Health <= 0f)
			{
				return;
			}
			// Injure quita fraccion directa de vida (la vida va de 0 a 1).
			// NO se multiplica por AttackResilience: eso convertia un chorro
			// de 0.035 en 0.035 * AttackResilience y mataba de un impacto.
			creature.ComponentHealth.Injure(fraccionVida, this.m_componentCreature, false, causa);
		}

		private void AplicarArea(Vector3 centro, float radio, float dano, float empuje, float empujeArriba, bool apagarFuego, bool encenderFuego, string causa)
		{
			this.m_bodies.Clear();
			this.m_subsystemBodies.FindBodiesAroundPoint(new Vector2(centro.X, centro.Z), radio, this.m_bodies);
			for (int i = 0; i < this.m_bodies.Count; i++)
			{
				ComponentBody body = this.m_bodies.Array[i];
				ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
				if (creature == null || this.EsAliado(creature) || creature.ComponentHealth.Health <= 0f)
				{
					continue;
				}
				Vector3 centroCreature = body.BoundingBox.Center();
				float distancia = Vector3.Distance(centro, centroCreature);
				if (distancia > radio)
				{
					continue;
				}
				float falloff = 0.45f + 0.55f * (1f - distancia / radio);
				this.Danar(creature, dano * falloff, causa);
				if (empuje > 0f || empujeArriba > 0f)
				{
					Vector3 direccion = centroCreature - centro;
					direccion.Y = 0f;
					direccion = (direccion.LengthSquared() > 0.01f) ? Vector3.Normalize(direccion) : this.m_componentCreature.ComponentBody.Matrix.Forward;
					body.ApplyImpulse(direccion * empuje * falloff + new Vector3(0f, empujeArriba * falloff, 0f));
				}
				ComponentOnFire onFire = creature.Entity.FindComponent<ComponentOnFire>();
				if (onFire != null)
				{
					if (apagarFuego)
					{
						onFire.Extinguish();
					}
					else if (encenderFuego)
					{
						onFire.SetOnFire(this.m_componentCreature, 3f);
					}
				}
			}
		}

		private Vector3 Centro()
		{
			return this.m_componentCreature.ComponentBody.BoundingBox.Center();
		}

		public class Proyectil
		{
			public Vector3 Posicion;
			public Vector3 Velocidad;
			public bool EsMagma;
			public float Tiempo;
			public HombreAguaParticleSystem ParticulasAgua;
			public HombreLavaParticleSystem ParticulasLava;
		}

		public class ZonaBrasas
		{
			public Vector3 Posicion;
			public float TiempoRestante;
			public float Tick;
			public HombreLavaParticleSystem Particulas;
		}

		public SubsystemTerrain m_subsystemTerrain;
		public SubsystemParticles m_subsystemParticles;
		public SubsystemBodies m_subsystemBodies;
		public SubsystemWeather m_subsystemWeather;
		public ComponentCreature m_componentCreature;
		public ComponentChaseBehavior m_componentChaseBehavior;
		public ComponentHerdBehavior m_componentHerdBehavior;
		public ComponentOnFire m_componentOnFire;

		public Tipo m_tipo;
		public float m_recurso;
		public bool m_muerto;

		public float m_cooldownChorro;
		public float m_cooldownOleada;
		public float m_cooldownEmboscada;
		public float m_cooldownBola;
		public float m_vaporCooldown;
		public float m_vaporCheckTiempo;
		public float m_vaporVisualTiempo;
		public float m_rastroTiempo;
		public float m_tickTiempo;
		public float m_danoPropioTiempo;

		public bool m_cargando;
		public float m_cargaTiempo;
		public float m_cargaParticulaTiempo;
		public ComponentCreature m_objetivoCarga;

		public bool m_emboscadaActiva;
		public float m_emboscadaTiempo;

		public ComponentCreature m_empapadoObjetivo;
		public int m_empapado;
		public float m_empapadoTiempo;

		public bool m_erupcionVidaUsada;

		public HombreAguaParticleSystem m_auraAgua;
		public HombreLavaParticleSystem m_auraLava;
		public List<Proyectil> m_proyectiles = new List<Proyectil>();
		public List<ZonaBrasas> m_zonasBrasas = new List<ZonaBrasas>();
		public DynamicArray<ComponentBody> m_bodies = new DynamicArray<ComponentBody>();
	}

}
