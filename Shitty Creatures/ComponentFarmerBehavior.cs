using System;
using System.Collections.Generic;
using Engine;
using GameEntitySystem;
using Shitty_Creatures.Game;
using TemplatesDatabase;

namespace Game
{
	/// <summary>
	/// Comportamiento de granjero: ara, fertiliza (si tiene salitre), siembra, cosecha, recolecta items/experiencia y vuelve a arar si la tierra se convierte en césped/tierra.
	/// Ciclo con salitre: 1. Rastrilleo → 2. Fertilizante (salitre) → 3. Semilla → repetir
	/// Ciclo sin salitre: 1. Rastrilleo → 2. Semilla → repetir
	/// </summary>
	public class ComponentFarmerBehavior : ComponentBehavior, IUpdateable
	{
		// -----------------------------------------------------------------
		//  Prioridades de tarea (el orden del enum define la prioridad;
		//  los valores más bajos se ejecutan primero).
		// -----------------------------------------------------------------
		private enum TaskPriority
		{
			HarvestMature,   // recoger cultivo maduro
			ClearBadCrop,    // romper cultivo muerto, silvestre o que no crecerá
			RakeTrampled,    // arar tierra pisoteada con planta encima
			Plant,           // sembrar en suelo arado vacío
			Rake             // arar césped/tierra limpia
		}

		// ID del área de cultivo a la que está asignado este granjero (-1 = libre)
		public int FarmAreaId = -1;

		private const float BASE_IMPORTANCE_MIN = 5f;
		private const float BASE_IMPORTANCE_MAX = 10f;
		private const float TASK_IMPORTANCE_MIN = 10f;
		private const float TASK_IMPORTANCE_MAX = 15f;

		// --- FIX persistencia: el granjero NO debe soltar la tarea ---
		// Antes: Inactive bajaba a 0 a los 3s sin trabajo y Wander/Herd (1-50)
		// le robaban el control entre cada siembra, por eso habia que
		// apagar/encender el boton para que volviera.
		// Ahora: mientras FarmerEnabled + area asignada, mantiene 260.
		// 260 > Herd max (250) y > Wander/Idle/Follow, asi que nadie
		// de paseo le quita el control entre tareas. Solo cede ante
		// combate/huida (ShouldYieldToCombat -> 0), que se chequea aparte.
		private const float FARMER_HOLD_IMPORTANCE = 260f;
		private const float FARMER_STANDBY_IMPORTANCE = 260f;
		private const double MOVE_TIMEOUT = 25.0;
		private const double BLACKLIST_DURATION = 30.0;
		private const double PATROL_INTERVAL = 8.0;

		private SubsystemTerrain m_subsystemTerrain;
		private SubsystemTime m_subsystemTime;
		private SubsystemPickables m_subsystemPickables;
		private SubsystemSoundMaterials m_subsystemSoundMaterials;
		private ComponentCreature m_componentCreature;
		private ComponentMiner m_componentMiner;
		private ComponentPathfinding m_componentPathfinding;
		private IInventory m_inventory;

		private readonly Random m_random = new Random();
		private readonly StateMachine m_stateMachine = new StateMachine();

		private float m_importanceLevel;
		private double m_nextScanTime;
		private CellFace? m_targetCellFace;
		private Vector3 m_targetPosition;
		private int m_blockedCount;
		private bool m_farmerEnabled;
		private double m_stateEnterTime;

		// Contador y límite para intentos de rastrillado
		private int m_rakeAttempts;
		private const int MAX_RAKE_ATTEMPTS = 5;

		private const float SCAN_RADIUS = 15f;
		private const double STATE_DELAY = 0.5;
		private const float PICKUP_RADIUS = 2.5f;
		private const double STATE_TIMEOUT = 10.0;

		// Tiempos de acción separados
		private const double TIME_TO_RAKE = 0.5;
		private const double TIME_TO_FERTILIZE = 0.5;
		private const double TIME_TO_PLANT_SEED = 0.5;

		// Radio máximo permitido antes de volver al área (2.5 veces el radio de escaneo)
		private const float MAX_DISTANCE_FROM_AREA = SCAN_RADIUS * 2.5f;

		// Centro del área de cultivos
		private Vector3 m_farmAreaCenter;
		private bool m_hasFarmAreaCenter;

		// Límites del área de cultivo (esquina mínima y máxima del rectángulo marcado)
		private Point3 m_farmAreaMin;
		private Point3 m_farmAreaMax;
		private bool m_hasFarmAreaBounds;

		private bool m_stateMachineBuilt;
		private bool m_initialized;

		// Para detectar cuando se cambió el slot activo externamente (ej. por combate)
		private int m_lastKnownActiveSlotIndex = -1;

		// Última semilla plantada (para rotar entre tipos distintos)
		private int m_lastSeedSlotIndex = -1;
		private int m_lastSeedItemValue = -1;
		private double m_lastToolCheckTime;
		private const double TOOL_CHECK_INTERVAL = 0.5;

		// Tiempo desde que no se encontró trabajo (para periodo de gracia en Inactive)
		private double m_noWorkFoundTime = -1;
		private const double NO_WORK_TIMEOUT = 3.0;

		// Celda imposible (atascado / ocupada / sin accion) -> no reintentarla en bucle
		private CellFace? m_blacklistedCell;
		private double m_blacklistUntil;
		// Patrulla de espera: cuando no hay trabajo, quedarse DENTRO del area
		private Vector3 m_patrolTarget;
		private bool m_hasPatrolTarget;
		private double m_lastPatrolTime;

		public override float ImportanceLevel => m_importanceLevel;

		public bool FarmerEnabled
		{
			get => m_farmerEnabled;
			set
			{
				if (m_farmerEnabled != value)
				{
					m_farmerEnabled = value;

					if (!value)
					{
						if (m_stateMachineBuilt && m_initialized)
							m_stateMachine.TransitionTo("Inactive");

						if (m_componentPathfinding != null && m_initialized)
						{
							m_componentPathfinding.Stop();
							m_componentPathfinding.IsStuck = false;
						}
						m_importanceLevel = 0f;
					}
					else
					{
						m_nextScanTime = 0;
						// NO crear centro/área implícita: si el jugador aún no asignó
						// un área, el farmer debe quedarse esperando en Inactive.
					}
				}
			}
		}

		public override bool IsActive
		{
			get => m_farmerEnabled;
			set
			{
				if (value)
				{
					m_farmerEnabled = true;
					m_nextScanTime = 0;
					// Idem: no auto-crear área.
				}
			}
		}

		public UpdateOrder UpdateOrder => UpdateOrder.Default;

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			base.Load(valuesDictionary, idToEntityMap);

			m_subsystemTerrain = Project.FindSubsystem<SubsystemTerrain>(true);
			m_subsystemTime = Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemPickables = Project.FindSubsystem<SubsystemPickables>(true);
			m_subsystemSoundMaterials = Project.FindSubsystem<SubsystemSoundMaterials>(true);

			m_componentCreature = Entity.FindComponent<ComponentCreature>(true);
			m_componentMiner = Entity.FindComponent<ComponentMiner>(true);
			m_componentPathfinding = Entity.FindComponent<ComponentPathfinding>(true);
			m_inventory = m_componentMiner.Inventory;

			m_farmerEnabled = valuesDictionary.GetValue<bool>("FarmerEnabled", false);
			m_importanceLevel = 0f;

			m_hasFarmAreaCenter = valuesDictionary.GetValue<bool>("HasFarmAreaCenter", false);
			if (m_hasFarmAreaCenter)
			{
				m_farmAreaCenter = valuesDictionary.GetValue<Vector3>("FarmAreaCenter");
			}

			m_hasFarmAreaBounds = valuesDictionary.GetValue<bool>("HasFarmAreaBounds", false);
			if (m_hasFarmAreaBounds)
			{
				m_farmAreaMin = valuesDictionary.GetValue<Point3>("FarmAreaMin");
				m_farmAreaMax = valuesDictionary.GetValue<Point3>("FarmAreaMax");
			}

			FarmAreaId = valuesDictionary.GetValue<int>("FarmAreaId", -1);

			var wandSubsystem = Project.FindSubsystem<SubsystemFarmerWandBlockBehavior>(false);
			if (wandSubsystem != null && FarmAreaId >= 0)
			{
				var area = wandSubsystem.FindAreaById(FarmAreaId);
				if (area != null && area.HasBothPoints)
				{
					ApplyFarmAreaBounds(area.PointA.Value, area.PointB.Value);
				}
				else
				{
					FarmAreaId = -1; // el área ya no existe
				}
			}

			// --- Máquina de estados mudada al Load ---
			m_stateMachine.AddState("Inactive",
				enter: () =>
				{
					m_nextScanTime = 0;

					if (m_componentPathfinding != null && m_initialized)
					{
						m_componentPathfinding.Stop();
						m_componentPathfinding.IsStuck = false;
					}

					if (m_farmerEnabled && HasFarmingTools())
						EnsureFarmingToolEquipped();

					m_importanceLevel = GetHoldImportance();
					m_hasPatrolTarget = false;
					m_stateEnterTime = m_subsystemTime.GameTime;
					m_noWorkFoundTime = -1;
				},
				update: () =>
				{
					if (!m_farmerEnabled)
					{
						m_importanceLevel = 0f;
						return;
					}

					if (FarmAreaId < 0 || !m_hasFarmAreaBounds)
					{
						m_importanceLevel = 0f;
						return;
					}

					// Ceder ante combate/huida: no pelear por el control
					// mientras Chase / huida esten activos.
					if (ShouldYieldToCombat())
					{
						m_importanceLevel = 0f;
						return;
					}

					// >>> CAMBIO <<<
					// Antes aquí había un:
					//   if (!HasFarmingTools()) { m_importanceLevel = 0f; return; }
					// que hacía que el granjero jamás buscara plantas básicas
					// (pasto alto, flores) mientras esperaba rastrillo/semillas.
					//
					// Ahora NO hacemos return aquí. Aunque no tenga herramientas,
					// dejamos que el escaneo corra: FindBestTask ya prioriza
					// HarvestMature (plantas maduras) SIN requerir rastrillo ni
					// semillas, así que el granjero podrá ir a romper pasto alto
					// y flores, recogerlos con CollectPickables, y convertirlos
					// en semillas con TryCraftSeedFromHarvest.
					//
					// El escaneo encontrará:
					//   - Plantas maduras (HarvestMature)        → siempre (sin herramientas)
					//   - Cultivos malos  (ClearBadCrop)        → siempre (romperlos no requiere herramienta)
					//   - RakeTrampled / Plant / Rake           → solo si tiene rastrillo/semillas
					// <<< FIN CAMBIO >>>

					if (m_subsystemTime.GameTime - m_lastToolCheckTime > TOOL_CHECK_INTERVAL)
					{
						m_lastToolCheckTime = m_subsystemTime.GameTime;
						CheckAndRestoreFarmingTool();
					}

					if (IsTooFarFromArea())
					{
						m_importanceLevel = FARMER_HOLD_IMPORTANCE;
						m_stateMachine.TransitionTo("ReturnToArea");
						return;
					}

					if (m_subsystemTime.GameTime > m_nextScanTime)
					{
						m_nextScanTime = m_subsystemTime.GameTime + m_random.Float(0.4f, 0.8f);
						if (FindBestTask(out CellFace target, out TaskPriority priority))
						{
							m_targetCellFace = target;
							m_targetPosition = new Vector3(target.X + 0.5f, target.Y + 0.5f, target.Z + 0.5f);
							m_importanceLevel = FARMER_HOLD_IMPORTANCE;

							if (!m_hasFarmAreaCenter)
								UpdateFarmAreaCenter();

							m_noWorkFoundTime = -1;
							m_hasPatrolTarget = false;
							m_stateMachine.TransitionTo("MoveToTarget");
							return;
						}
						// No había tarea: empezar a contar el periodo de gracia
						if (m_noWorkFoundTime < 0)
							m_noWorkFoundTime = m_subsystemTime.GameTime;
					}

					// FIX: NUNCA bajar a 0 mientras este activado y tenga area.
					// Antes aqui bajaba a 0 a los 3s sin trabajo -> Wander/Herd
					// se lo llevaban y habia que apagar/encender el boton.
					// Ahora se queda en espera DENTRO del area, patrullando
					// lento, con importancia alta, listo para retomar al
					// instante que aparezca trabajo (cultivo maduro, tierra, etc).
					if (ShouldYieldToCombat())
					{
						m_importanceLevel = 0f;
						return;
					}
					m_importanceLevel = FARMER_STANDBY_IMPORTANCE;
					UpdatePatrol();
				},
				leave: null
			);

			m_stateMachine.AddState("ReturnToArea",
				enter: () =>
				{
					m_stateEnterTime = m_subsystemTime.GameTime;
					m_blockedCount = 0;
					m_importanceLevel = FARMER_HOLD_IMPORTANCE;

					EnsureFarmingToolEquipped();

					if (m_componentPathfinding != null && m_initialized)
					{
						m_componentPathfinding.IsStuck = false;

						Vector3 returnTarget = m_farmAreaCenter;
						m_componentPathfinding.SetDestination(
							returnTarget,
							speed: 1.0f,
							range: 2.0f,
							maxPathfindingPositions: 1000,
							useRandomMovements: true,
							ignoreHeightDifference: false,
							raycastDestination: false,
							doNotAvoidBody: null
						);
					}
				},
				update: () =>
				{
					if (!m_farmerEnabled)
					{
						if (m_componentPathfinding != null && m_initialized)
							m_componentPathfinding.Stop();
						m_stateMachine.TransitionTo("Inactive");
						return;
					}

					if (m_subsystemTime.GameTime - m_stateEnterTime > STATE_TIMEOUT * 3)
					{
						UpdateFarmAreaCenter();
						m_stateMachine.TransitionTo("Inactive");
						return;
					}

					if (!IsTooFarFromArea())
					{
						m_stateMachine.TransitionTo("Inactive");
						return;
					}

					if (m_componentPathfinding != null && m_initialized && m_componentPathfinding.IsStuck)
					{
						m_blockedCount++;
						if (m_blockedCount > 5)
						{
							UpdateFarmAreaCenter();
							m_stateMachine.TransitionTo("Inactive");
							return;
						}

						m_componentPathfinding.IsStuck = false;
						Vector3 newTarget = GetRandomPointInArea();
						m_componentPathfinding.SetDestination(
							newTarget,
							1.0f,
							2.0f,
							1000,
							true,
							false,
							false,
							null
						);
					}
				},
				leave: null
			);

			m_stateMachine.AddState("MoveToTarget",
				enter: () =>
				{
					m_stateEnterTime = m_subsystemTime.GameTime;
					m_blockedCount = 0;
					m_importanceLevel = FARMER_HOLD_IMPORTANCE;
					if (m_componentPathfinding != null && m_initialized)
					{
						m_componentPathfinding.IsStuck = false;
						m_componentPathfinding.SetDestination(
							m_targetPosition,
							speed: 0.8f,
							range: 0.8f,
							maxPathfindingPositions: 500,
							useRandomMovements: false,
							ignoreHeightDifference: false,
							raycastDestination: false,
							doNotAvoidBody: null
						);
					}
				},
				update: () =>
				{
					if (!m_farmerEnabled)
					{
						if (m_componentPathfinding != null && m_initialized)
							m_componentPathfinding.Stop();
						TryContinueChain();
						return;
					}

					if (IsTooFarFromArea())
					{
						if (m_componentPathfinding != null && m_initialized)
							m_componentPathfinding.Stop();
						m_stateMachine.TransitionTo("ReturnToArea");
						return;
					}

					if (m_subsystemTime.GameTime - m_stateEnterTime > MOVE_TIMEOUT)
					{
						BlacklistAndContinue();
						return;
					}

					if (m_targetCellFace == null)
					{
						BlacklistAndContinue();
						return;
					}

					float dist = Vector3.Distance(m_componentCreature.ComponentBody.Position, m_targetPosition);
					if (dist < 1.2f)
					{
						int x = m_targetCellFace.Value.X;
						int y = m_targetCellFace.Value.Y;
						int z = m_targetCellFace.Value.Z;
						int value = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
						int contents = Terrain.ExtractContents(value);

						if (IsHarvestable(contents, value))
						{
							m_stateMachine.TransitionTo("Harvest");
						}
						else if (IsBadCrop(contents, value, x, y, z))
						{
							// Cultivo muerto, silvestre o que no crecerá: romperlo
							// y dejar que HarvestCheck decida entre arar o replantar.
							m_stateMachine.TransitionTo("Harvest");
						}
						else if (IsGrassOrDirt(contents) && HasPlantAbove(x, y, z))
						{
							m_stateMachine.TransitionTo("RakeTrampled");
						}
						else if (IsGrassOrDirt(contents))
						{
							m_rakeAttempts = 0;
							m_stateMachine.TransitionTo("Rake");
						}
						else if (IsSoil(contents))
						{
							bool needsFertilizer = !IsSoilAlreadyFertilized(value);

							if (HasAnySeed() && needsFertilizer && HasFertilizer())
							{
								m_stateMachine.TransitionTo("Fertilize");
							}
							else if (HasAnySeed())
							{
								m_stateMachine.TransitionTo("Plant");
							}
							else
							{
								TryContinueChain();
							}
						}
						else
						{
							TryContinueChain();
						}
					}
					else if (m_componentPathfinding != null && m_initialized && m_componentPathfinding.IsStuck)
					{
						m_blockedCount++;
						if (m_blockedCount > 6)
						{
							BlacklistAndContinue();
						}
						else
						{
							m_componentPathfinding.IsStuck = false;
							m_targetPosition += new Vector3(m_random.Float(-0.5f, 0.5f), 0, m_random.Float(-0.5f, 0.5f));
							m_componentPathfinding.SetDestination(m_targetPosition, 0.8f, 0.8f, 500, false, false, false, null);
						}
					}
				},
				leave: null
			);

			m_stateMachine.AddState("RakeTrampled",
				enter: () =>
				{
					m_stateEnterTime = m_subsystemTime.GameTime;
					m_importanceLevel = FARMER_HOLD_IMPORTANCE;

					if (m_targetCellFace == null)
					{
						TryContinueChain();
						return;
					}

					int x = m_targetCellFace.Value.X;
					int y = m_targetCellFace.Value.Y;
					int z = m_targetCellFace.Value.Z;

					int currentValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
					int currentContents = Terrain.ExtractContents(currentValue);

					if (IsGrassOrDirt(currentContents))
					{
						int soilIndex = BlocksManager.GetBlockIndex("SoilBlock", false);
						if (soilIndex >= 0)
						{
							int newValue = Terrain.MakeBlockValue(soilIndex, 0, 0);
							m_subsystemTerrain.DestroyCell(0, x, y, z, newValue, true, false, null);

							// Reproducir sonido de impacto del bloque destruido
							m_subsystemSoundMaterials?.PlayImpactSound(
								currentValue,
								new Vector3(x + 0.5f, y + 0.5f, z + 0.5f),
								1f
							);
						}
					}

					if (HasAnySeed())
					{
						if (HasFertilizer())
							m_stateMachine.TransitionTo("Fertilize");
						else
							m_stateMachine.TransitionTo("Plant");
					}
					else
					{
						TryContinueChain();
					}
				},
				update: null,
				leave: null
			);

			m_stateMachine.AddState("Rake",
				enter: () =>
				{
					m_stateEnterTime = m_subsystemTime.GameTime;
					m_importanceLevel = FARMER_HOLD_IMPORTANCE;

					if (!SwitchToTool(typeof(RakeBlock)))
					{
						TryContinueChain();
						return;
					}

					m_lastKnownActiveSlotIndex = m_inventory.ActiveSlotIndex;

					if (m_targetCellFace != null)
					{
						Ray3 ray = GetRayToBlock(m_targetCellFace.Value);
						m_componentMiner.Use(ray);
					}
				},
				update: () =>
				{
					if (m_subsystemTime.GameTime - m_stateEnterTime < STATE_DELAY)
						return;

					if (m_targetCellFace == null)
					{
						TryContinueChain();
						return;
					}

					int x = m_targetCellFace.Value.X;
					int y = m_targetCellFace.Value.Y;
					int z = m_targetCellFace.Value.Z;
					int value = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
					int contents = Terrain.ExtractContents(value);

					if (IsSoil(contents))
					{
						if (HasAnySeed())
						{
							bool needsFertilizer = !IsSoilAlreadyFertilized(value);

							if (needsFertilizer && HasFertilizer())
								m_stateMachine.TransitionTo("Fertilize");
							else
								m_stateMachine.TransitionTo("Plant");
						}
						else
						{
							TryContinueChain();
						}
					}
					else
					{
						m_rakeAttempts++;
						if (m_rakeAttempts < MAX_RAKE_ATTEMPTS)
							m_stateMachine.TransitionTo("Rake");
						else
							BlacklistAndContinue();
					}
				},
				leave: null
			);

			m_stateMachine.AddState("Fertilize",
				enter: () =>
				{
					m_stateEnterTime = m_subsystemTime.GameTime;
					m_importanceLevel = FARMER_HOLD_IMPORTANCE;
				},
				update: () =>
				{
					if (m_subsystemTime.GameTime - m_stateEnterTime < TIME_TO_FERTILIZE)
						return;

					if (m_targetCellFace == null)
					{
						TryContinueChain();
						return;
					}

					if (!SwitchToFertilizer())
					{
						TryContinueChain();
						return;
					}

					m_lastKnownActiveSlotIndex = m_inventory.ActiveSlotIndex;

					Ray3 fertilizeRay = GetRayToBlock(m_targetCellFace.Value);
					m_componentMiner.Use(fertilizeRay);

					if (HasAnySeed())
						m_stateMachine.TransitionTo("Plant");
					else
						TryContinueChain();
				},
				leave: null
			);

			m_stateMachine.AddState("Plant",
				enter: () =>
				{
					m_stateEnterTime = m_subsystemTime.GameTime;
					m_importanceLevel = FARMER_HOLD_IMPORTANCE;
				},
				update: () =>
				{
					if (m_subsystemTime.GameTime - m_stateEnterTime < TIME_TO_PLANT_SEED)
						return;

					if (m_targetCellFace == null)
					{
						TryContinueChain();
						return;
					}

					if (!SwitchToSeed())
					{
						TryContinueChain();
						return;
					}

					m_lastKnownActiveSlotIndex = m_inventory.ActiveSlotIndex;

					int above = m_subsystemTerrain.Terrain.GetCellContents(
						m_targetCellFace.Value.X,
						m_targetCellFace.Value.Y + 1,
						m_targetCellFace.Value.Z
					);
					if (above != 0)
					{
						BlacklistAndContinue();
						return;
					}

					Ray3 plantRay = GetRayToBlock(m_targetCellFace.Value);
					var result = m_componentMiner.Raycast<TerrainRaycastResult>(plantRay, RaycastMode.Interaction, true, true, true, null);
					if (result != null && result.Value.CellFace.Face == 4 && IsSoil(Terrain.ExtractContents(result.Value.Value)))
					{
						m_componentMiner.Place(result.Value);
					}

					TryContinueChain();
				},
				leave: null
			);

			m_stateMachine.AddState("Harvest",
				enter: () =>
				{
					m_stateEnterTime = m_subsystemTime.GameTime;
					m_importanceLevel = FARMER_HOLD_IMPORTANCE;

					if (m_targetCellFace == null)
					{
						TryContinueChain();
						return;
					}

					CellFace harvestedCell = m_targetCellFace.Value;
					int cellValue = m_subsystemTerrain.Terrain.GetCellValue(harvestedCell.X, harvestedCell.Y, harvestedCell.Z);

					m_subsystemTerrain.DestroyCell(0, harvestedCell.X, harvestedCell.Y, harvestedCell.Z, 0, false, false, null);

					// Reproducir sonido de impacto del bloque destruido
					m_subsystemSoundMaterials?.PlayImpactSound(
						cellValue,
						new Vector3(harvestedCell.X + 0.5f, harvestedCell.Y + 0.5f, harvestedCell.Z + 0.5f),
						1f
					);

					CollectPickables();
				},
				update: () =>
				{
					if (m_subsystemTime.GameTime - m_stateEnterTime > STATE_TIMEOUT)
					{
						BlacklistAndContinue();
						return;
					}

					if (m_subsystemTime.GameTime - m_stateEnterTime < STATE_DELAY)
						return;

					if (m_targetCellFace == null)
					{
						TryContinueChain();
						return;
					}

					int x = m_targetCellFace.Value.X;
					int y = m_targetCellFace.Value.Y;
					int z = m_targetCellFace.Value.Z;

					if (y <= 0)
					{
						BlacklistAndContinue();
						return;
					}

					int groundValue = m_subsystemTerrain.Terrain.GetCellValue(x, y - 1, z);
					int groundContents = Terrain.ExtractContents(groundValue);
					int current = m_subsystemTerrain.Terrain.GetCellContents(x, y, z);

					if (current != 0)
					{
						int currentValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
						int currentContents = Terrain.ExtractContents(currentValue);

						if (IsHarvestable(currentContents, currentValue) ||
							IsBadCrop(currentContents, currentValue, x, y, z))
						{
							m_stateMachine.TransitionTo("Harvest");
							return;
						}
						TryContinueChain();
						return;
					}

					if (IsGrassOrDirt(groundContents))
					{
						if (HasTool(typeof(RakeBlock)))
						{
							m_targetCellFace = new CellFace { X = x, Y = y - 1, Z = z, Face = 4 };
							m_targetPosition = new Vector3(x + 0.5f, (y - 1) + 0.5f, z + 0.5f);
							m_rakeAttempts = 0;
							m_stateMachine.TransitionTo("Rake");
							return;
						}
					}

					if (IsSoil(groundContents))
					{
						if (HasAnySeed())
						{
							m_targetCellFace = new CellFace { X = x, Y = y - 1, Z = z, Face = 4 };
							m_targetPosition = new Vector3(x + 0.5f, (y - 1) + 0.5f, z + 0.5f);

							bool needsFertilizer = !IsSoilAlreadyFertilized(groundValue);

							if (needsFertilizer && HasFertilizer())
								m_stateMachine.TransitionTo("Fertilize");
							else
								m_stateMachine.TransitionTo("Plant");
							return;
						}
					}

					TryContinueChain();
				},
				leave: null
			);
			// --- Fin de la máquina de estados ---

			m_stateMachineBuilt = true;

			m_initialized = false;
		}

		// ================= FIX persistencia =================
		private bool ShouldYieldToCombat()
		{
			// Solo combate/huida le quitan el control al granjero.
			// Wander/Herd/Idle NO: por eso el HOLD es 260.
			var chase = Entity.FindComponent<ComponentChaseBehavior>();
			if (chase != null && chase.Target != null) return true;
			var newChase = Entity.FindComponent<ComponentNewChaseBehavior>();
			if (newChase != null && newChase.Target != null) return true;
			var defensive = Entity.FindComponent<ComponentDefensiveRunAwayBehavior>();
			if (defensive != null && defensive.IsActive) return true;
			return false;
		}

		private float GetHoldImportance()
		{
			if (!m_farmerEnabled) return 0f;
			if (FarmAreaId < 0 || !m_hasFarmAreaBounds) return 0f;
			if (ShouldYieldToCombat()) return 0f;
			return FARMER_HOLD_IMPORTANCE;
		}

		private bool IsBlacklisted(CellFace cell)
		{
			if (m_blacklistedCell == null) return false;
			if (m_subsystemTime == null || m_subsystemTime.GameTime > m_blacklistUntil)
			{
				m_blacklistedCell = null;
				return false;
			}
			var b = m_blacklistedCell.Value;
			return b.X == cell.X && b.Y == cell.Y && b.Z == cell.Z;
		}

		private void BlacklistCurrentCell()
		{
			if (m_targetCellFace != null && m_subsystemTime != null)
			{
				m_blacklistedCell = m_targetCellFace;
				m_blacklistUntil = m_subsystemTime.GameTime + BLACKLIST_DURATION;
			}
		}

		private void BlacklistAndContinue()
		{
			BlacklistCurrentCell();
			TryContinueChain();
		}

		/// <summary>
		/// Encadena la siguiente tarea SIN pasar por Inactive.
		/// Antes cada accion (plantar 1 semilla, rastrillar 1 celda, cosechar 1)
		/// volvia a Inactive, donde la importancia caia y otro comportamiento
		/// podia robar el control. Ahora busca la siguiente tarea y va
		/// directo a MoveToTarget; solo si no hay nada va a Inactive (espera).
		/// </summary>
		private bool TryContinueChain()
		{
			if (!m_farmerEnabled)
			{
				m_stateMachine.TransitionTo("Inactive");
				return false;
			}
			if (ShouldYieldToCombat())
			{
				m_importanceLevel = 0f;
				m_stateMachine.TransitionTo("Inactive");
				return false;
			}
			if (FindBestTask(out CellFace target, out TaskPriority priority))
			{
				m_targetCellFace = target;
				m_targetPosition = new Vector3(target.X + 0.5f, target.Y + 0.5f, target.Z + 0.5f);
				m_importanceLevel = FARMER_HOLD_IMPORTANCE;
				m_noWorkFoundTime = -1;
				m_hasPatrolTarget = false;
				m_stateMachine.TransitionTo("MoveToTarget");
				return true;
			}
			m_stateMachine.TransitionTo("Inactive");
			return false;
		}

		private Vector3 GetRandomPointInFarmBounds()
		{
			if (!m_hasFarmAreaBounds) return m_farmAreaCenter;
			float x = m_random.Float(m_farmAreaMin.X, m_farmAreaMax.X + 1);
			float z = m_random.Float(m_farmAreaMin.Z, m_farmAreaMax.Z + 1);
			return new Vector3(x, m_farmAreaCenter.Y, z);
		}

		/// <summary>
		/// Sin trabajo: quedarse DENTRO del area patrullando lento,
		/// no irse a pasear con Wander/Herd fuera de la granja.
		/// </summary>
		private void UpdatePatrol()
		{
			if (!m_hasFarmAreaBounds) return;
			if (m_componentPathfinding == null || !m_initialized) return;
			Vector3 pos = m_componentCreature.ComponentBody.Position;
			bool needNew = !m_hasPatrolTarget;
			if (m_hasPatrolTarget)
			{
				if (Vector3.Distance(pos, m_patrolTarget) < 1.5f) needNew = true;
				if (m_subsystemTime.GameTime - m_lastPatrolTime > PATROL_INTERVAL) needNew = true;
			}
			if (needNew)
			{
				m_patrolTarget = GetRandomPointInFarmBounds();
				m_hasPatrolTarget = true;
				m_lastPatrolTime = m_subsystemTime.GameTime;
				m_componentPathfinding.IsStuck = false;
				m_componentPathfinding.SetDestination(m_patrolTarget, 0.35f, 1.5f, 500, true, false, false, null);
			}
		}

		/// <summary>Guarda centro y límites del área sin tocar el state machine.</summary>
		private void ApplyFarmAreaBounds(Point3 a, Point3 b)
		{
			int minX = Math.Min(a.X, b.X), maxX = Math.Max(a.X, b.X);
			int minY = Math.Min(a.Y, b.Y), maxY = Math.Max(a.Y, b.Y);
			int minZ = Math.Min(a.Z, b.Z), maxZ = Math.Max(a.Z, b.Z);

			m_farmAreaMin = new Point3(minX, minY, minZ);
			m_farmAreaMax = new Point3(maxX, maxY, maxZ);
			m_hasFarmAreaBounds = true;

			m_farmAreaCenter = new Vector3(
				(minX + maxX + 1) * 0.5f,
				(minY + maxY + 1) * 0.5f,
				(minZ + maxZ + 1) * 0.5f);
			m_hasFarmAreaCenter = true;
		}

		/// <summary>
		/// Asigna al granjero un área de cultivo definida por dos esquinas.
		/// Restringe su escaneo a esos límites y lo reubica si está fuera.
		/// </summary>
		public void SetFarmArea(Point3 a, Point3 b)
		{
			ApplyFarmAreaBounds(a, b);

			m_nextScanTime = 0;
			m_lastSeedSlotIndex = -1;
			m_lastSeedItemValue = -1;
			m_noWorkFoundTime = -1;
			m_blacklistedCell = null;
			m_hasPatrolTarget = false;

			if (m_importanceLevel < BASE_IMPORTANCE_MIN)
				m_importanceLevel = BASE_IMPORTANCE_MIN;

			if (m_stateMachineBuilt && m_initialized)
				TryContinueChain();
		}

		private bool HasFarmingTools()
		{
			return HasTool(typeof(RakeBlock)) || HasAnySeed();
		}

		private bool IsFarmingTool(int contents)
		{
			if (contents <= 0 || contents >= BlocksManager.Blocks.Length) return false;
			Block block = BlocksManager.Blocks[contents];
			if (block == null) return false;

			return block is RakeBlock
				|| block is SeedsBlock
				|| block is SaltpeterChunkBlock
				|| block is ShittySeedsBlock;
		}

		private bool EnsureFarmingToolEquipped()
		{
			if (m_inventory == null) return false;

			int activeSlot = m_inventory.ActiveSlotIndex;
			int activeValue = m_inventory.GetSlotValue(activeSlot);
			int activeContents = Terrain.ExtractContents(activeValue);

			if (IsFarmingTool(activeContents))
			{
				m_lastKnownActiveSlotIndex = activeSlot;
				return true;
			}

			int rakeSlot = FindSlotWithTool(typeof(RakeBlock));
			if (rakeSlot >= 0)
			{
				m_inventory.ActiveSlotIndex = rakeSlot;
				m_lastKnownActiveSlotIndex = rakeSlot;
				return true;
			}

			int seedSlot = FindSlotWithSeed();
			if (seedSlot >= 0)
			{
				m_inventory.ActiveSlotIndex = seedSlot;
				m_lastKnownActiveSlotIndex = seedSlot;
				return true;
			}

			int fertilizerSlot = FindSlotWithFertilizer();
			if (fertilizerSlot >= 0)
			{
				m_inventory.ActiveSlotIndex = fertilizerSlot;
				m_lastKnownActiveSlotIndex = fertilizerSlot;
				return true;
			}

			return false;
		}

		private bool CheckAndRestoreFarmingTool()
		{
			if (m_inventory == null) return false;

			int currentSlot = m_inventory.ActiveSlotIndex;
			int currentValue = m_inventory.GetSlotValue(currentSlot);
			int currentContents = Terrain.ExtractContents(currentValue);

			if (IsFarmingTool(currentContents))
			{
				m_lastKnownActiveSlotIndex = currentSlot;
				return true;
			}

			if (currentSlot != m_lastKnownActiveSlotIndex)
			{
				return EnsureFarmingToolEquipped();
			}

			return false;
		}

		private int FindSlotWithTool(Type toolType)
		{
			if (m_inventory == null) return -1;
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int value = m_inventory.GetSlotValue(i);
				if (value == 0) continue;
				int contents = Terrain.ExtractContents(value);
				if (contents <= 0 || contents >= BlocksManager.Blocks.Length) continue;
				Block block = BlocksManager.Blocks[contents];
				if (block != null && toolType.IsAssignableFrom(block.GetType()))
					return i;
			}
			return -1;
		}

		private int FindSlotWithSeed()
		{
			if (m_inventory == null) return -1;
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int value = m_inventory.GetSlotValue(i);
				if (value == 0) continue;
				int contents = Terrain.ExtractContents(value);
				if (contents <= 0 || contents >= BlocksManager.Blocks.Length) continue;
				Block block = BlocksManager.Blocks[contents];

				if (block != null && (block is SeedsBlock || block is ShittySeedsBlock))
					return i;
			}
			return -1;
		}

		private int FindSlotWithFertilizer()
		{
			if (m_inventory == null) return -1;
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int value = m_inventory.GetSlotValue(i);
				if (value == 0) continue;
				int contents = Terrain.ExtractContents(value);
				if (contents <= 0 || contents >= BlocksManager.Blocks.Length) continue;
				if (BlocksManager.Blocks[contents] is SaltpeterChunkBlock)
					return i;
			}
			return -1;
		}

		private bool IsTooFarFromArea()
		{
			if (!m_hasFarmAreaBounds)
			{
				// Fallback al comportamiento antiguo (por centro/radio)
				if (!m_hasFarmAreaCenter) return false;
				Vector3 pos0 = m_componentCreature.ComponentBody.Position;
				float dx0 = pos0.X - m_farmAreaCenter.X;
				float dz0 = pos0.Z - m_farmAreaCenter.Z;
				return MathF.Sqrt(dx0 * dx0 + dz0 * dz0) > MAX_DISTANCE_FROM_AREA;
			}

			// Distancia horizontal del farmer al punto más cercano del rectángulo.
			Vector3 pos = m_componentCreature.ComponentBody.Position;
			int px = (int)MathF.Floor(pos.X);
			int pz = (int)MathF.Floor(pos.Z);

			int nearestX = Math.Clamp(px, m_farmAreaMin.X, m_farmAreaMax.X);
			int nearestZ = Math.Clamp(pz, m_farmAreaMin.Z, m_farmAreaMax.Z);

			int dx = px - nearestX;
			int dz = pz - nearestZ;
			float distSq = dx * dx + dz * dz;

			return distSq > SCAN_RADIUS * SCAN_RADIUS; // 15 bloques
		}

		private float GetDistanceToAreaCenter()
		{
			if (!m_hasFarmAreaCenter) return 0f;

			Vector3 pos = m_componentCreature.ComponentBody.Position;
			float dx = pos.X - m_farmAreaCenter.X;
			float dz = pos.Z - m_farmAreaCenter.Z;
			return MathF.Sqrt(dx * dx + dz * dz);
		}

		private Vector3 GetRandomPointInArea()
		{
			float angle = m_random.Float(0, MathF.PI * 2);
			float distance = m_random.Float(0, SCAN_RADIUS * 0.8f);
			return new Vector3(
				m_farmAreaCenter.X + MathF.Cos(angle) * distance,
				m_farmAreaCenter.Y,
				m_farmAreaCenter.Z + MathF.Sin(angle) * distance
			);
		}

		private void UpdateFarmAreaCenter()
		{
			m_farmAreaCenter = m_componentCreature.ComponentBody.Position;
			m_hasFarmAreaCenter = true;
		}

		private bool HasPlantAbove(int x, int y, int z)
		{
			if (y + 1 > 255) return false;
			int aboveContents = m_subsystemTerrain.Terrain.GetCellContents(x, y + 1, z);
			return aboveContents != 0;
		}

		private bool IsCropPlant(int contents)
		{
			if (contents <= 0 || contents >= BlocksManager.Blocks.Length) return false;
			Block block = BlocksManager.Blocks[contents];
			return block is RyeBlock || block is CottonBlock || block is BasePumpkinBlock || block is BlueberryBushBlock || block is BaseWatermelonBlock;
		}

		private void CollectPickables()
		{
			if (m_inventory == null || m_subsystemPickables == null)
				return;

			Vector3 pos = m_componentCreature.ComponentBody.Position;
			List<Pickable> toRemove = new List<Pickable>();

			foreach (Pickable pickable in m_subsystemPickables.Pickables)
			{
				float dist = Vector3.Distance(pickable.Position, pos);
				if (dist > PICKUP_RADIUS)
					continue;

				int value = pickable.Value;
				int count = pickable.Count;
				int remaining = count;

				for (int i = 0; i < m_inventory.SlotsCount; i++)
				{
					int slotValue = m_inventory.GetSlotValue(i);
					int slotCount = m_inventory.GetSlotCount(i);
					int capacity = m_inventory.GetSlotCapacity(i, value);

					if (slotValue == 0 || slotValue == value)
					{
						int space = capacity - slotCount;
						if (space > 0)
						{
							int add = Math.Min(space, remaining);
							m_inventory.AddSlotItems(i, value, add);
							remaining -= add;
							if (remaining == 0)
								break;
						}
					}
				}

				if (remaining == 0)
					toRemove.Add(pickable);
				else if (remaining < count)
					pickable.Count = remaining;
			}

			foreach (Pickable p in toRemove)
				p.ToRemove = true;

			// NUEVO: Convertir inmediatamente lo recolectado en semillas si corresponde
			TryCraftSeedFromHarvest();
		}

		private bool FindBestTask(out CellFace bestCell, out TaskPriority bestPriority)
		{
			bestCell = default;
			bestPriority = TaskPriority.Rake; // valor por defecto (no usado si return false)
			TaskPriority? bestPriorityNullable = null;

			Vector3 pos = m_componentCreature.ComponentBody.Position;
			int cx = Terrain.ToCell(pos.X);
			int cy = Terrain.ToCell(pos.Y);
			int cz = Terrain.ToCell(pos.Z);
			int radius = (int)Math.Ceiling(SCAN_RADIUS);

			bool hasRake = HasTool(typeof(RakeBlock));
			bool hasSeeds = HasAnySeed();

			int xMin = cx - radius;
			int xMax = cx + radius;
			int zMin = cz - radius;
			int zMax = cz + radius;
			int yMin = Math.Max(0, cy - 5);
			int yMax = Math.Min(255, cy + 6);

			// Si hay área asignada, restringir el escaneo al rectángulo marcado.
			if (m_hasFarmAreaBounds)
			{
				xMin = Math.Max(xMin, m_farmAreaMin.X);
				xMax = Math.Min(xMax, m_farmAreaMax.X);
				zMin = Math.Max(zMin, m_farmAreaMin.Z);
				zMax = Math.Min(zMax, m_farmAreaMax.Z);
				yMin = Math.Max(yMin, m_farmAreaMin.Y);
				// +2: los cultivos crecen por encima del suelo marcado;
				//     sin este margen nunca serían escaneados.
				yMax = Math.Min(yMax, m_farmAreaMax.Y + 2);
			}

			// Si el rectángulo quedó vacío (fuera del radio del farmer), no hay tareas.
			if (xMin > xMax || zMin > zMax || yMin > yMax)
				return false;

			for (int x = xMin; x <= xMax; x++)
			{
				for (int z = zMin; z <= zMax; z++)
				{
					for (int y = yMin; y <= yMax; y++)
					{
						int value = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
						int contents = Terrain.ExtractContents(value);

						if (contents == 0) continue;

						CellFace cell = new CellFace { X = x, Y = y, Z = z, Face = 4 };
						if (IsBlacklisted(cell)) continue;
						float dist = GetCellDistance(x, y, z, pos);

						if (IsHarvestable(contents, value))
						{
							if (IsBetterTask(TaskPriority.HarvestMature, dist, bestPriorityNullable, bestCell, pos))
							{
								bestPriorityNullable = TaskPriority.HarvestMature;
								bestCell = cell;
							}
							continue;
						}

						if (IsBadCrop(contents, value, x, y, z))
						{
							if (IsBetterTask(TaskPriority.ClearBadCrop, dist, bestPriorityNullable, bestCell, pos))
							{
								bestPriorityNullable = TaskPriority.ClearBadCrop;
								bestCell = cell;
							}
							continue;
						}

						int above = m_subsystemTerrain.Terrain.GetCellContents(x, y + 1, z);

						if (IsGrassOrDirt(contents) && above != 0 && hasRake)
						{
							if (IsBetterTask(TaskPriority.RakeTrampled, dist, bestPriorityNullable, bestCell, pos))
							{
								bestPriorityNullable = TaskPriority.RakeTrampled;
								bestCell = cell;
							}
							continue;
						}

						if (IsSoil(contents) && above == 0 && hasSeeds)
						{
							if (IsBetterTask(TaskPriority.Plant, dist, bestPriorityNullable, bestCell, pos))
							{
								bestPriorityNullable = TaskPriority.Plant;
								bestCell = cell;
							}
							continue;
						}

						if (IsGrassOrDirt(contents) && above == 0 && hasRake)
						{
							if (IsBetterTask(TaskPriority.Rake, dist, bestPriorityNullable, bestCell, pos))
							{
								bestPriorityNullable = TaskPriority.Rake;
								bestCell = cell;
							}
						}
					}
				}
			}

			if (bestPriorityNullable == null)
				return false;

			bestPriority = bestPriorityNullable.Value;
			return true;
		}

		private float GetCellDistance(int x, int y, int z, Vector3 pos)
		{
			return Vector3.Distance(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), pos);
		}

		private bool IsBetterTask(TaskPriority newPriority, float newDist, TaskPriority? currentPriority, CellFace currentCell, Vector3 pos)
		{
			if (currentPriority == null)
				return true;

			if (newPriority < currentPriority.Value)
				return true;

			if (newPriority == currentPriority.Value)
			{
				float currentDist = GetCellDistance(currentCell.X, currentCell.Y, currentCell.Z, pos);
				return newDist < currentDist;
			}

			return false;
		}

		private bool IsGrassOrDirt(int contents)
		{
			if (contents <= 0 || contents >= BlocksManager.Blocks.Length) return false;
			Block block = BlocksManager.Blocks[contents];
			return block is GrassBlock || block is DirtBlock;
		}

		private bool IsSoil(int contents)
		{
			if (contents <= 0 || contents >= BlocksManager.Blocks.Length) return false;
			return BlocksManager.Blocks[contents] is SoilBlock;
		}

		private bool IsHarvestable(int contents, int value)
		{
			if (contents <= 0 || contents >= BlocksManager.Blocks.Length) return false;
			Block block = BlocksManager.Blocks[contents];

			if (block is RyeBlock)
			{
				int data = Terrain.ExtractData(value);
				int size = RyeBlock.GetSize(data);
				return size >= 7;
			}
			if (block is CottonBlock)
			{
				int data = Terrain.ExtractData(value);
				int size = CottonBlock.GetSize(data);
				return size >= 2;
			}
			if (block is BasePumpkinBlock)
			{
				int data = Terrain.ExtractData(value);
				int size = BasePumpkinBlock.GetSize(data);
				bool isDead = BasePumpkinBlock.GetIsDead(data);
				return size >= 7 && !isDead;
			}
			if (block is BaseWatermelonBlock)
			{
				int data = Terrain.ExtractData(value);
				int size = BaseWatermelonBlock.GetSize(data);
				bool isDead = BaseWatermelonBlock.GetIsDead(data);
				return size >= 7 && !isDead;
			}
			if (block is BlueberryBushBlock)
			{
				int data = Terrain.ExtractData(value);
				bool isSmall = BlueberryBushBlock.GetIsSmall(data);
				return !isSmall;
			}

			// NUEVO: pasto alto maduro (2 bloques) — solo los no-small sueltan drop.
			if (block is TallGrassBlock)
			{
				int data = Terrain.ExtractData(value);
				return !TallGrassBlock.GetIsSmall(data);
			}

			// NUEVO: cualquier flor madura (roja / púrpura / blanca) — solo
			// las no-small sueltan drop según FlowerBlock.GetDropValues.
			if (block is FlowerBlock)
			{
				int data = Terrain.ExtractData(value);
				return !FlowerBlock.GetIsSmall(data);
			}

			return false;
		}

		/// <summary>
		/// True si el bloque es un cultivo "inservible": ya no dará fruto aunque
		/// se espere. Incluye:
		///   - Podridos / muertos (pumpkin / watermelon con flag isDead).
		///   - Silvestres (rye / cotton con flag wild): nunca serán cultivo doméstico.
		///   - Arraigados sobre algo que no es tierra arada (SoilBlock): no crecerán.
		/// </summary>
		private bool IsBadCrop(int contents, int value, int x, int y, int z)
		{
			if (contents <= 0 || contents >= BlocksManager.Blocks.Length) return false;
			Block block = BlocksManager.Blocks[contents];

			// 1) Podrido / muerto
			if (block is BasePumpkinBlock)
			{
				int data = Terrain.ExtractData(value);
				if (BasePumpkinBlock.GetIsDead(data)) return true;
			}
			if (block is BaseWatermelonBlock)
			{
				int data = Terrain.ExtractData(value);
				if (BaseWatermelonBlock.GetIsDead(data)) return true;
			}

			// 2) Silvestre (solo rye y cotton tienen flag wild)
			if (block is RyeBlock && RyeBlock.GetIsWild(Terrain.ExtractData(value)))
				return true;
			if (block is CottonBlock && CottonBlock.GetIsWild(Terrain.ExtractData(value)))
				return true;

			// 3) Arraigado en algo que no es SoilBlock → no crecerá bien.
			//    Aplica a cultivos que van directos sobre la tierra (rye, cotton,
			//    blueberry). Pumpkins/watermelons forman tallo + fruto y su bloque
			//    inferior no es necesariamente tierra, así que no se chequean aquí.
			if (block is RyeBlock || block is CottonBlock || block is BlueberryBushBlock)
			{
				if (y > 0)
				{
					int belowContents = m_subsystemTerrain.Terrain.GetCellContents(x, y - 1, z);
					if (!IsSoil(belowContents)) return true;
				}
			}

			return false;
		}

		private bool HasTool(Type toolType)
		{
			return FindSlotWithTool(toolType) >= 0;
		}

		private bool SwitchToTool(Type toolType)
		{
			int slot = FindSlotWithTool(toolType);
			if (slot < 0) return false;
			m_inventory.ActiveSlotIndex = slot;
			return true;
		}

		private bool SwitchToSeed()
		{
			int slot = FindSeedSlotRotating();
			if (slot < 0) return false;

			m_lastSeedSlotIndex = slot;
			m_lastSeedItemValue = m_inventory.GetSlotValue(slot);
			m_inventory.ActiveSlotIndex = slot;
			return true;
		}

		/// <summary>
		/// Busca un slot con semilla, rotando entre tipos distintos cada vez.
		/// - Si solo hay un tipo disponible, devuelve el primer slot de ese tipo.
		/// - Si hay varios tipos, devuelve el primer slot cuyo valor sea DIFERENTE
		///   al de la última semilla plantada (m_lastSeedItemValue).
		/// - Si todos los slots disponibles son del mismo tipo que la última usada
		///   (no hay otra opción), rota al siguiente slot en orden para no
		///   quedarse siempre en el mismo.
		/// </summary>
		private int FindSeedSlotRotating()
		{
			if (m_inventory == null) return -1;

			// Recoger todos los slots con semillas válidas
			var seedSlots = new List<(int slot, int value)>();
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int value = m_inventory.GetSlotValue(i);
				if (value == 0) continue;
				int contents = Terrain.ExtractContents(value);
				if (contents <= 0 || contents >= BlocksManager.Blocks.Length) continue;

				Block block = BlocksManager.Blocks[contents];
				if (block != null &&
					(block is SeedsBlock || block is ShittySeedsBlock))
				{
					seedSlots.Add((i, value));
				}
			}

			if (seedSlots.Count == 0) return -1;
			if (seedSlots.Count == 1) return seedSlots[0].slot;

			// 1) Preferir un slot cuyo tipo sea DIFERENTE al último usado
			for (int i = 0; i < seedSlots.Count; i++)
			{
				if (seedSlots[i].value != m_lastSeedItemValue)
					return seedSlots[i].slot;
			}

			// 2) Todos son del mismo tipo que el último: rotar al siguiente slot
			//    (round-robin) para no quedarse siempre en el mismo slot
			int lastIdx = -1;
			for (int i = 0; i < seedSlots.Count; i++)
			{
				if (seedSlots[i].slot == m_lastSeedSlotIndex)
				{
					lastIdx = i;
					break;
				}
			}

			int nextIdx = (lastIdx < 0) ? 0 : (lastIdx + 1) % seedSlots.Count;
			return seedSlots[nextIdx].slot;
		}

		private bool HasFertilizer()
		{
			return FindSlotWithFertilizer() >= 0;
		}

		private bool SwitchToFertilizer()
		{
			int slot = FindSlotWithFertilizer();
			if (slot < 0) return false;
			m_inventory.ActiveSlotIndex = slot;
			return true;
		}

		private Ray3 GetRayToBlock(CellFace cell)
		{
			Vector3 eyePos = m_componentCreature.ComponentCreatureModel.EyePosition;
			Vector3 target = new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f);
			Vector3 dir = Vector3.Normalize(target - eyePos);
			return new Ray3(eyePos, dir);
		}

		public virtual void Update(float dt)
		{
			if (!m_initialized && m_stateMachineBuilt)
			{
				m_initialized = true;
				m_stateMachine.TransitionTo("Inactive");
			}

			// Si combate/huida tomo el control, ceder: no mover pathfinding
			// ni ejecutar tarea hasta que termine. Inactive mantendra 0.
			if (m_farmerEnabled && ShouldYieldToCombat())
			{
				m_importanceLevel = 0f;
				if (m_stateMachineBuilt && m_stateMachine.CurrentState != "Inactive")
					m_stateMachine.TransitionTo("Inactive");
				m_stateMachine.Update();
				return;
			}

			// Si otro comportamiento nos quito IsActive (no combate), volver
			// a Inactive para re-reclamar con HOLD en el siguiente frame.
			// Antes el state machine seguia corriendo aunque IsActive=false,
			// peleando el pathfinding con Wander/Herd y parecia que
			// "abandonaba" la tarea.
			if (m_farmerEnabled && !IsActive && m_stateMachineBuilt && m_stateMachine.CurrentState != "Inactive")
			{
				m_stateMachine.TransitionTo("Inactive");
			}

			m_stateMachine.Update();

			// Mantener agarre mientras haya tarea activa: evita que
			// Wander/Herd nos roben entre tareas.
			if (m_farmerEnabled && !ShouldYieldToCombat() && m_hasFarmAreaBounds && m_stateMachineBuilt && m_stateMachine.CurrentState != "Inactive")
			{
				m_importanceLevel = FARMER_HOLD_IMPORTANCE;
			}
		}

		public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap)
		{
			base.Save(valuesDictionary, entityToIdMap);
			valuesDictionary.SetValue("FarmAreaId", FarmAreaId);
			valuesDictionary.SetValue<bool>("FarmerEnabled", m_farmerEnabled);
			valuesDictionary.SetValue<bool>("HasFarmAreaCenter", m_hasFarmAreaCenter);
			if (m_hasFarmAreaCenter)
			{
				valuesDictionary.SetValue("FarmAreaCenter", m_farmAreaCenter);
			}

			valuesDictionary.SetValue<bool>("HasFarmAreaBounds", m_hasFarmAreaBounds);
			if (m_hasFarmAreaBounds)
			{
				valuesDictionary.SetValue("FarmAreaMin", m_farmAreaMin);
				valuesDictionary.SetValue("FarmAreaMax", m_farmAreaMax);
			}
		}

		/// <summary>
		/// Llamado por SubsystemFarmerWandBlockBehavior cuando el jugador marca
		/// un área con la varilla del granjero.
		/// </summary>
		public void SetFarmArea(Vector3 center, float radius)
		{
			m_farmAreaCenter = center;
			m_hasFarmAreaCenter = true;

			m_nextScanTime = 0;
			m_noWorkFoundTime = -1;

			if (m_importanceLevel < BASE_IMPORTANCE_MIN)
				m_importanceLevel = BASE_IMPORTANCE_MIN;

			if (m_stateMachineBuilt && m_initialized)
			{
				m_stateMachine.TransitionTo("Inactive");
			}
		}

		private bool IsSoilAlreadyFertilized(int value)
		{
			int contents = Terrain.ExtractContents(value);
			if (!IsSoil(contents)) return false;
			return SoilBlock.GetNitrogen(Terrain.ExtractData(value)) > 0;
		}

		/// <summary>
		/// Olvida el área asignada. El farmer deja de trabajar hasta que se le
		/// vuelva a llamar a SetFarmArea con dos esquinas válidas.
		/// </summary>
		public void ClearFarmArea()
		{
			m_hasFarmAreaBounds = false;
			m_hasFarmAreaCenter = false;
			m_targetCellFace = null;
			m_importanceLevel = 0f;

			m_lastSeedSlotIndex = -1;
			m_lastSeedItemValue = -1;
			m_noWorkFoundTime = -1;
			m_blacklistedCell = null;
			m_hasPatrolTarget = false;

			if (m_componentPathfinding != null && m_initialized)
			{
				m_componentPathfinding.Stop();
				m_componentPathfinding.IsStuck = false;
			}

			if (m_stateMachineBuilt && m_initialized)
				m_stateMachine.TransitionTo("Inactive");
		}

		/// <summary>
		/// True si el granjero tiene CUALQUIER semilla aceptada (SeedsBlock genérico,
		/// WatermelonSeedBlock o BlueberrySeedBlock, que no heredan de SeedsBlock).
		/// Sustituye a HasTool(typeof(SeedsBlock)) en todo el state machine.
		/// Si no tiene semillas, intenta "craftearlas" a partir de lo cosechado
		/// (rodajas de sandía / calabazas / arándanos / flores / pasto alto),
		/// imitando la mesa de crafteo.
		/// </summary>
		private bool HasAnySeed()
		{
			// Craftear productos en semillas siempre que se pregunte,
			// para no acumular sandías/calabazas/flores en el inventario.
			TryCraftSeedFromHarvest();

			return FindSlotWithSeed() >= 0;
		}

		/// <summary>
		/// Imita la receta de mesa de crafteo para los cultivos problemáticos.
		/// Procesa TODAS las unidades de TODOS los productos cosechados, no solo una.
		/// Recetas:
		///   - SliceOfWatermelonBlock → 1x WatermelonSeedBlock        (1:1)
		///   - PumpkinBlock           → 3x SeedsBlock:7 (Pumpkin)     (1:3)
		///   - BlueberryBlock         → 1x BlueberrySeedBlock         (1:1)
		///   - TallGrassBlock         → 2x SeedsBlock:0 (TallGrass)  (1:2)
		///   - RedFlowerBlock         → 4x SeedsBlock:1 (RedFlower)  (1:4)
		///   - PurpleFlowerBlock      → 3x SeedsBlock:2 (PurpleFlower)(1:3)
		///   - WhiteFlowerBlock       → 5x SeedsBlock:3 (WhiteFlower)(1:5)
		/// Solo se invoca cuando el granjero NO tiene semillas.
		/// </summary>
		private bool TryCraftSeedFromHarvest()
		{
			if (m_inventory == null) return false;

			bool craftedAny = false;

			// Recorrer TODOS los slots del inventario
			for (int i = 0; i < m_inventory.SlotsCount; i++)
			{
				int value = m_inventory.GetSlotValue(i);
				if (value == 0) continue;
				int contents = Terrain.ExtractContents(value);
				if (contents <= 0 || contents >= BlocksManager.Blocks.Length) continue;

				Block block = BlocksManager.Blocks[contents];

				int seedValue;
				int seedCount;

				if (block is SliceOfWatermelonBlock)
				{
					seedValue = Terrain.MakeBlockValue(ShittySeedsBlock.Index, 0, (int)ShittySeedsBlock.ShittySeedType.Watermelon);
					seedCount = 1;
				}
				else if (block is PumpkinBlock)
				{
					seedValue = Terrain.MakeBlockValue(SeedsBlock.Index, 0, (int)SeedsBlock.SeedType.Pumpkin);
					seedCount = 3;
				}
				else if (block is BlueberryBlock)
				{
					seedValue = Terrain.MakeBlockValue(ShittySeedsBlock.Index, 0, (int)ShittySeedsBlock.ShittySeedType.Blueberry);
					seedCount = 1;
				}
				else if (block is TallGrassBlock)
				{
					seedValue = Terrain.MakeBlockValue(SeedsBlock.Index, 0, (int)SeedsBlock.SeedType.TallGrass);
					seedCount = 2;
				}
				else if (block is RedFlowerBlock)
				{
					seedValue = Terrain.MakeBlockValue(SeedsBlock.Index, 0, (int)SeedsBlock.SeedType.RedFlower);
					seedCount = 4;
				}
				else if (block is PurpleFlowerBlock)
				{
					seedValue = Terrain.MakeBlockValue(SeedsBlock.Index, 0, (int)SeedsBlock.SeedType.PurpleFlower);
					seedCount = 3;
				}
				else if (block is WhiteFlowerBlock)
				{
					seedValue = Terrain.MakeBlockValue(SeedsBlock.Index, 0, (int)SeedsBlock.SeedType.WhiteFlower);
					seedCount = 5;
				}
				else
				{
					continue; // No es crafteable, probar siguiente slot
				}

				int totalInSlot = m_inventory.GetSlotCount(i);

				for (int j = 0; j < totalInSlot; j++)
				{
					int currentSlotValue = m_inventory.GetSlotValue(i);
					if (currentSlotValue != value) break;
					int currentSlotCount = m_inventory.GetSlotCount(i);
					if (currentSlotCount == 0) break;

					// Consumir 1 unidad del producto
					m_inventory.RemoveSlotItems(i, 1);

					// Intentar añadir las semillas al inventario de forma segura
					if (TryAddItemToInventory(seedValue, seedCount))
					{
						SpawnCraftDebris(seedValue);
						craftedAny = true;
					}
					else
					{
						// Sin espacio para la semilla: rollback y salir del slot
						m_inventory.AddSlotItems(i, value, 1);
						break;
					}
				}
			}

			return craftedAny;
		}

		/// <summary>
		/// Genera el debris del bloque semilla en la posición del granjero para
		/// indicar visualmente que se crafteó una semilla a partir del producto.
		/// Usa la textura estándar del bloque (sin colores personalizados).
		/// Si algo falla, se ignora: el debris es cosmético y no debe romper
		/// la lógica de farming.
		/// </summary>
		private void SpawnCraftDebris(int seedValue)
		{
			if (m_subsystemTerrain == null || m_componentCreature == null) return;

			var particles = Project.FindSubsystem<SubsystemParticles>(false);
			if (particles == null) return;

			int seedContents = Terrain.ExtractContents(seedValue);
			if (seedContents <= 0 || seedContents >= BlocksManager.Blocks.Length) return;

			Block seedBlock = BlocksManager.Blocks[seedContents];
			if (seedBlock == null) return;

			// Altura del pecho del granjero: se ve bien y no tapa la cabeza.
			Vector3 pos = m_componentCreature.ComponentBody.Position + new Vector3(0f, 1.2f, 0f);

			// Usamos la textura del bloque semilla en su cara de inventario (-1)
			// para que el debris se vea como la propia semilla, sin colores extra.
			int textureSlot = seedBlock.GetFaceTextureSlot(-1, seedValue);

			try
			{
				var debris = new BlockDebrisParticleSystem(
					m_subsystemTerrain,
					pos,
					strength: 0.4f,                          // → ~20 partículas
					scale: seedBlock.DestructionDebrisScale, // tamaño natural del bloque
					color: Color.White,                      // multiplicador neutro
					textureSlot: textureSlot);

				particles.AddParticleSystem(debris, false);
			}
			catch (Exception)
			{
				// El debris es solo feedback visual: no debe romper el farming.
			}
		}

		/// <summary>
		/// Intenta añadir items al inventario. Primero apila en slots existentes
		/// con el mismo valor; si no cabe, busca un slot vacío. No modifica el
		/// inventario si no hay espacio suficiente (operación atómica).
		/// </summary>
		private bool TryAddItemToInventory(int value, int count)
		{
			if (m_inventory == null || count <= 0) return false;

			int remaining = count;
			Dictionary<int, int> addedAmounts = new Dictionary<int, int>();

			// 1) Apilar en slots existentes
			for (int i = 0; i < m_inventory.SlotsCount && remaining > 0; i++)
			{
				int slotValue = m_inventory.GetSlotValue(i);
				if (slotValue != value) continue;

				int slotCount = m_inventory.GetSlotCount(i);
				int capacity = m_inventory.GetSlotCapacity(i, value);
				int space = capacity - slotCount;
				if (space > 0)
				{
					int add = Math.Min(space, remaining);
					m_inventory.AddSlotItems(i, value, add);
					addedAmounts[i] = add;
					remaining -= add;
				}
			}

			// 2) Buscar slot vacío
			for (int i = 0; i < m_inventory.SlotsCount && remaining > 0; i++)
			{
				if (m_inventory.GetSlotValue(i) == 0)
				{
					int capacity = m_inventory.GetSlotCapacity(i, value);
					int add = Math.Min(capacity, remaining);
					m_inventory.AddSlotItems(i, value, add);
					addedAmounts[i] = add;
					remaining -= add;
				}
			}

			// Si quedó espacio sobrante, significa que el inventario está lleno
			if (remaining == 0)
			{
				return true;
			}
			else
			{
				// Rollback: quitar lo que añadimos para no perder items y fallar de forma atómica
				foreach (var kvp in addedAmounts)
				{
					m_inventory.RemoveSlotItems(kvp.Key, kvp.Value);
				}
				return false;
			}
		}
	}
}
