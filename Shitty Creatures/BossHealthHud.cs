using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;

namespace Game
{
	// HUD de jefes: un panel por jefe cerca del jugador.
	// Contenedor centrado arriba. Si hay mas jefes, aparece otro panel debajo del anterior.
	// Solo se muestran jefes dentro del radio y con vida > 0.
	public class BossHealthHud
	{
		// Jefes que tienen barra. Se compara con Entity.ValuesDictionary.DatabaseObject.Name.
		public static readonly HashSet<string> BossNames = new HashSet<string>
		{
			"Tank1",
			"Tank2",
			"Tank3",
			"TankGhost1",
			"TankGhost2",
			"TankGhost3",
			"MachineGunInfected",
			"FlyingInfectedBoss",
			"FrozenTank",
			"FrozenTankGhost",
			"LaBandida"
		};

		// Radio en bloques desde el jugador para ver el HUD.
		public const float Radius = 48f;

		public Dictionary<ComponentPlayer, StackPanelWidget> m_containers = new Dictionary<ComponentPlayer, StackPanelWidget>();

		public Dictionary<ComponentPlayer, Dictionary<ComponentCreature, BossHealthBarWidget>> m_bars = new Dictionary<ComponentPlayer, Dictionary<ComponentCreature, BossHealthBarWidget>>();

		public void Update(GameWidget gameWidget)
		{
			if (gameWidget == null)
			{
				return;
			}
			ComponentPlayer player = gameWidget.PlayerData != null ? gameWidget.PlayerData.ComponentPlayer : null;
			if (player == null || player.GuiWidget == null || player.ComponentBody == null || player.ComponentHealth == null)
			{
				return;
			}

			// Config: barra de jefes on/off. Si esta apagada, quitar paneles
			// que ya esten puestos y no crear nuevos. Al volver a encender,
			// Update() los vuelve a crear solo.
			if (!ShittyCreaturesSettingsManager.BossHealthBarEnabled)
			{
				ClearPlayer(player);
				return;
			}

			// Si el jugador murio, ocultar todo.
			if (player.ComponentHealth.Health <= 0f)
			{
				StackPanelWidget hidden;
				if (this.m_containers.TryGetValue(player, out hidden))
				{
					hidden.IsVisible = false;
				}
				return;
			}

			Project project = player.Project;
			if (project == null)
			{
				return;
			}
			SubsystemCreatureSpawn creatureSpawn = project.FindSubsystem<SubsystemCreatureSpawn>(true);
			if (creatureSpawn == null)
			{
				return;
			}

			// Contenedor principal: centrado arriba.
			StackPanelWidget container;
			if (!this.m_containers.TryGetValue(player, out container) || container == null)
			{
				container = new StackPanelWidget
				{
					Name = "BossHealthHud",
					Direction = LayoutDirection.Vertical,
					HorizontalAlignment = WidgetAlignment.Center,
					VerticalAlignment = WidgetAlignment.Near,
					Margin = new Vector2(0f, 10f),
					IsHitTestVisible = false
				};
				player.GuiWidget.Children.Add(container);
				this.m_containers[player] = container;
				this.m_bars[player] = new Dictionary<ComponentCreature, BossHealthBarWidget>();
			}
			// Si el contenedor quedo fuera del GuiWidget (cambio de pantalla), volver a agregarlo.
			if (container.ParentWidget == null)
			{
				player.GuiWidget.Children.Add(container);
			}

			Dictionary<ComponentCreature, BossHealthBarWidget> bars = this.m_bars[player];

			// Buscar jefes vivos dentro del radio.
			List<ComponentCreature> found = new List<ComponentCreature>();
			Vector3 playerPosition = player.ComponentBody.Position;
			float radiusSquared = Radius * Radius;
			foreach (ComponentCreature creature in creatureSpawn.Creatures)
			{
				if (creature == null || creature.ComponentHealth == null || creature.ComponentBody == null)
				{
					continue;
				}
				if (creature.ComponentHealth.Health <= 0f)
				{
					continue;
				}
				string templateName = creature.Entity != null && creature.Entity.ValuesDictionary != null && creature.Entity.ValuesDictionary.DatabaseObject != null
	? creature.Entity.ValuesDictionary.DatabaseObject.Name
	: null;

				// Infinite SOLO en duelo. Fuera del duelo es normal o aliado y no debe tener barra.
				ComponentInfiniteChallenge infiniteChallenge = creature.Entity != null
					? creature.Entity.FindComponent<ComponentInfiniteChallenge>()
					: null;

				bool isNormalBoss = !string.IsNullOrEmpty(templateName) && BossNames.Contains(templateName);
				bool isInfiniteDuel = infiniteChallenge != null && infiniteChallenge.IsDuelActive;

				if (!isNormalBoss && !isInfiniteDuel)
				{
					continue;
				}
				float distanceSquared = Vector3.DistanceSquared(creature.ComponentBody.Position, playerPosition);
				if (distanceSquared > radiusSquared)
				{
					continue;
				}
				found.Add(creature);
			}

			// El mas cerca arriba.
			found.Sort(delegate (ComponentCreature a, ComponentCreature b)
			{
				float da = Vector3.DistanceSquared(a.ComponentBody.Position, playerPosition);
				float db = Vector3.DistanceSquared(b.ComponentBody.Position, playerPosition);
				return da.CompareTo(db);
			});

			// Quitar paneles de jefes que ya no estan (murieron, se alejaron, despawnearon).
			List<ComponentCreature> toRemove = new List<ComponentCreature>();
			foreach (KeyValuePair<ComponentCreature, BossHealthBarWidget> kvp in bars)
			{
				if (!found.Contains(kvp.Key))
				{
					toRemove.Add(kvp.Key);
				}
			}
			foreach (ComponentCreature dead in toRemove)
			{
				BossHealthBarWidget oldWidget = bars[dead];
				if (oldWidget != null && oldWidget.ParentWidget != null)
				{
					oldWidget.ParentWidget.Children.Remove(oldWidget);
				}
				bars.Remove(dead);
			}

			// Crear / actualizar / ordenar paneles en el mismo orden que found.
			for (int i = 0; i < found.Count; i++)
			{
				ComponentCreature creature = found[i];
				BossHealthBarWidget barWidget;
				if (!bars.TryGetValue(creature, out barWidget) || barWidget == null)
				{
					string templateName = creature.Entity.ValuesDictionary.DatabaseObject.Name;
					string displayName = !string.IsNullOrEmpty(creature.DisplayName) ? creature.DisplayName : templateName;
					barWidget = new BossHealthBarWidget(templateName, displayName);
					bars[creature] = barWidget;
					container.Children.Add(barWidget);
				}

				// Mantener el orden: el jefe i debe estar en el indice i.
				int currentIndex = container.Children.IndexOf(barWidget);
				if (currentIndex != i)
				{
					container.Children.Remove(barWidget);
					if (i <= container.Children.Count)
					{
						container.Children.Insert(i, barWidget);
					}
					else
					{
						container.Children.Add(barWidget);
					}
				}

				string name = !string.IsNullOrEmpty(creature.DisplayName) ? creature.DisplayName : creature.Entity.ValuesDictionary.DatabaseObject.Name;
				barWidget.Update(creature.ComponentHealth.Health, creature.ComponentHealth.AttackResilience, name);
			}

			container.IsVisible = found.Count > 0;
		}

		public void ClearPlayer(ComponentPlayer player)
		{
			if (player == null)
			{
				return;
			}
			StackPanelWidget container;
			if (this.m_containers.TryGetValue(player, out container) && container != null)
			{
				if (container.ParentWidget != null)
				{
					container.ParentWidget.Children.Remove(container);
				}
			}
			this.m_containers.Remove(player);
			this.m_bars.Remove(player);
		}

		public void ClearAll()
		{
			foreach (KeyValuePair<ComponentPlayer, StackPanelWidget> kvp in this.m_containers)
			{
				if (kvp.Value != null && kvp.Value.ParentWidget != null)
				{
					kvp.Value.ParentWidget.Children.Remove(kvp.Value);
				}
			}
			this.m_containers.Clear();
			this.m_bars.Clear();
		}
	}
}
