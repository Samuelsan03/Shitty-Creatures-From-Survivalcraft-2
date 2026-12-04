using System;
using System.Collections.Generic;
using System.Linq;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game
{
	public class ComponentSpecialInfectedAbilityBehavior : ComponentBehavior, IUpdateable
	{
		// ==================== Boomer: tipos y criaturas ====================
		public enum BoomerExplosionType
		{
			Normal,
			Fire,
			Poison,
			Frozen
		}

		public static class BoomerExplosionCreatures
		{
			public static readonly string[] NormalExplosion = { "Boomer1", "BoomerTamed1", "GhostBoomer1", "GhostBoomerTamed1" };
			public static readonly string[] FireExplosion = { "Boomer2", "BoomerTamed2", "GhostBoomer2", "GhostBoomerTamed2" };
			public static readonly string[] PoisonExplosion = { "Boomer3", "GhostBoomer3", "GhostBoomerTamed3" };
			public static readonly string[] FrozenExplosion = { "BoomerFrozen", "BoomerFrozenTamed", "FrozenGhostBoomer", "FrozenGhostBoomerTamed" };

			public static BoomerExplosionType GetExplosionType(string creatureName)
			{
				if (NormalExplosion.Contains(creatureName)) return BoomerExplosionType.Normal;
				if (FireExplosion.Contains(creatureName)) return BoomerExplosionType.Fire;
				if (PoisonExplosion.Contains(creatureName)) return BoomerExplosionType.Poison;
				if (FrozenExplosion.Contains(creatureName)) return BoomerExplosionType.Frozen;
				return BoomerExplosionType.Normal;
			}
		}

		public SpecialInfectedType AbilityType { get; set; }

		// ==================== Tank ====================
		public string m_itemsToLaunch = "";
		public List<int> m_launchItemIndices = new List<int>();
		public int m_currentItemIndex = 0;
		public double m_nextUpdateTime;
		public double m_ChargeTime;
		public float m_distance = 5f;
		public Vector2 m_minimumLaunchDistance = new Vector2(5f, 100f); // X = min, Y = max
		public float m_launchAnimationTimer = 0f;
		public bool m_isLaunching = false;

		// ==================== Charger ====================
		public float Probability = 1f;
		public float Force = 10f;
		private double m_lastHitTime;
		private bool m_hasHit;
		private float m_originalMaxSpeed;
		private ComponentBody m_currentVictimBody;

		// ==================== Boomer ====================
		private BoomerExplosionType m_boomerExplosionType;

		public float ActivationRange = 3f;
		public bool UseStandardExplosion = true;
		public bool UseCustomShockwave = false;
		public float ExplosionPressure = 80f;
		public bool IsIncendiary = false;
		public float ExplosionRadius = 10f;
		public float BlockDamageRadius = 8f;
		public float EntityDamageRadius = 10f;
		public float ShockwaveDamage = 100f;
		public float ShockwaveForce = 50f;
		public bool DestroyBlocks = true;
		public bool PreventExplosion = false;

		public float FireSpreadChance = 0.4f;
		public float FireDuration = 10f;

		public float PoisonRadius = 15f;
		public float PoisonIntensity = 300f;
		public float CloudDuration = 20.0f;
		public float CloudRadius = 12f;

		public float FreezePressure = 50f;
		public float FluDuration = 300f;
		public bool NoExplosionSound = false;

		public bool m_boomerExploded = false;
		public float m_boomerLastHealth = 0f;

		// ==================== Componentes ====================
		public ComponentCreature m_componentCreature;
		public ComponentHealth m_componentHealth;
		public ComponentBody m_componentBody;
		public ComponentMiner m_miner;
		public ComponentLocomotion m_componentLocomotion;
		public ComponentZombieChaseBehavior m_componentZombieChaseBehavior;
		public ComponentChaseBehavior m_componentChaseBehavior;
		public ComponentNewChaseBehavior m_componentNewChaseBehavior;

		// ==================== Subsistemas ====================
		public SubsystemProjectiles m_subsystemProjectiles;
		public SubsystemTime m_subsystemTime;
		public SubsystemBodies m_subsystemBodies;

		public SubsystemAttractNoise m_subsystemAttractNoise;
		public SubsystemExplosions m_subsystemExplosions;
		public SubsystemTerrain m_subsystemTerrain;
		public SubsystemFireBlockBehavior m_subsystemFire;
		public SubsystemFreezeExplosions m_subsystemFreezeExplosions;
		public SubsystemPoisonExplosions m_subsystemPoisonExplosions;

		public Random m_random = new Random();
		public StateMachine m_stateMachine = new StateMachine();

		public override float ImportanceLevel => 0f;
		public UpdateOrder UpdateOrder => UpdateOrder.Default;

		public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap)
		{
			base.Load(valuesDictionary, idToEntityMap);

			m_subsystemTime = base.Project.FindSubsystem<SubsystemTime>(true);
			m_subsystemProjectiles = base.Project.FindSubsystem<SubsystemProjectiles>(true);
			m_subsystemBodies = base.Project.FindSubsystem<SubsystemBodies>(true);

			m_componentCreature = base.Entity.FindComponent<ComponentCreature>(true);
			m_componentHealth = base.Entity.FindComponent<ComponentHealth>(false);
			m_componentBody = base.Entity.FindComponent<ComponentBody>(false);
			m_componentZombieChaseBehavior = base.Entity.FindComponent<ComponentZombieChaseBehavior>(false);
			m_componentChaseBehavior = base.Entity.FindComponent<ComponentChaseBehavior>(false);
			m_componentNewChaseBehavior = base.Entity.FindComponent<ComponentNewChaseBehavior>(false);
			m_miner = base.Entity.FindComponent<ComponentMiner>(false);

			if (m_componentCreature != null)
				m_componentLocomotion = m_componentCreature.ComponentLocomotion;

			this.AbilityType = valuesDictionary.GetValue<SpecialInfectedType>("AbilityType");

			m_itemsToLaunch = valuesDictionary.GetValue<string>("ItemsToLaunch", "");
			Probability = valuesDictionary.GetValue<float>("Probability", 1f);
			Force = valuesDictionary.GetValue<float>("Force", 10f);

			ParseTankItems();

			// --- Inicialización específica del Boomer ---
			if (AbilityType == SpecialInfectedType.Boomer)
			{
				m_subsystemExplosions = base.Project.FindSubsystem<SubsystemExplosions>(true);
				m_subsystemAttractNoise = base.Project.FindSubsystem<SubsystemAttractNoise>(false);
				m_subsystemTerrain = base.Project.FindSubsystem<SubsystemTerrain>(true);
				m_subsystemFire = base.Project.FindSubsystem<SubsystemFireBlockBehavior>(true);
				m_subsystemFreezeExplosions = base.Project.FindSubsystem<SubsystemFreezeExplosions>(true);
				m_subsystemPoisonExplosions = base.Project.FindSubsystem<SubsystemPoisonExplosions>(false);

				string entityName = Entity.ValuesDictionary.DatabaseObject.Name;
				m_boomerExplosionType = BoomerExplosionCreatures.GetExplosionType(entityName);

				ClampBoomerValues();

				if (m_componentHealth != null)
					m_boomerLastHealth = m_componentHealth.Health;
			}

			m_stateMachine.AddState("Idle", null, null, null);
			m_stateMachine.AddState("Hit", null, null, null);
			m_stateMachine.TransitionTo("Idle");

			IsActive = true;
		}

		private void ClampBoomerValues()
		{
			switch (m_boomerExplosionType)
			{
				case BoomerExplosionType.Normal:
				case BoomerExplosionType.Fire:
					ActivationRange = MathUtils.Clamp(ActivationRange, 0.5f, 20f);
					ExplosionRadius = MathUtils.Clamp(ExplosionRadius, 1f, 50f);
					BlockDamageRadius = MathUtils.Clamp(BlockDamageRadius, 0f, ExplosionRadius);
					EntityDamageRadius = MathUtils.Clamp(EntityDamageRadius, 0f, ExplosionRadius * 1.5f);
					if (ExplosionRadius > 15f) ExplosionPressure = MathUtils.Max(ExplosionPressure, 60f);
					else if (ExplosionRadius > 8f) ExplosionPressure = MathUtils.Max(ExplosionPressure, 40f);
					ExplosionPressure = MathUtils.Clamp(ExplosionPressure, 10f, 200f);
					ShockwaveDamage = MathUtils.Clamp(ShockwaveDamage, 0f, 1000f);
					ShockwaveForce = MathUtils.Clamp(ShockwaveForce, 0f, 300f);
					if (m_boomerExplosionType == BoomerExplosionType.Fire)
					{
						FireSpreadChance = MathUtils.Clamp(FireSpreadChance, 0f, 1f);
						FireDuration = MathUtils.Clamp(FireDuration, 1f, 60f);
					}
					break;

				case BoomerExplosionType.Poison:
					PoisonRadius = MathUtils.Clamp(PoisonRadius, 1f, 20f);
					PoisonIntensity = MathUtils.Clamp(PoisonIntensity, 10f, 600f);
					CloudDuration = MathUtils.Clamp(CloudDuration, 2f, 60f);
					CloudRadius = MathUtils.Clamp(CloudRadius, 2f, 15f);
					ExplosionPressure = MathUtils.Clamp(ExplosionPressure, 10f, 100f);
					break;

				case BoomerExplosionType.Frozen:
					FreezePressure = MathUtils.Clamp(FreezePressure, 10f, 200f);
					FluDuration = MathUtils.Clamp(FluDuration, 0f, 600f);
					break;
			}
		}

		private void ParseTankItems()
		{
			m_launchItemIndices.Clear();
			if (!string.IsNullOrEmpty(m_itemsToLaunch))
			{
				string[] items = m_itemsToLaunch.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
				foreach (string item in items)
				{
					string trimmedItem = item.Trim();
					if (string.IsNullOrEmpty(trimmedItem)) continue;
					if (trimmedItem.Contains(":"))
					{
						string[] parts = trimmedItem.Split(':');
						string blockName = parts[0].Trim();
						string variantStr = parts[1].Trim();
						int blockIndex = BlocksManager.GetBlockIndex(blockName, false);
						if (blockIndex <= 0) continue;
						if (int.TryParse(variantStr, out int variant))
							m_launchItemIndices.Add(Terrain.MakeBlockValue(blockIndex, 0, variant));
						else
							m_launchItemIndices.Add(Terrain.MakeBlockValue(blockIndex, 0, 0));
					}
					else
					{
						if (int.TryParse(trimmedItem, out int directIndex))
						{
							if (directIndex <= 0) continue;
							if (Terrain.ExtractContents(directIndex) <= 0) continue;
							m_launchItemIndices.Add(directIndex);
						}
						else
						{
							int blockIndex = BlocksManager.GetBlockIndex(trimmedItem, false);
							if (blockIndex <= 0) continue;
							m_launchItemIndices.Add(Terrain.MakeBlockValue(blockIndex, 0, 0));
						}
					}
				}
			}
			// Sin fallback a 0: si no hay items validos, la lista queda vacia y el Tank no lanza nada.
			m_currentItemIndex = 0;
		}

		public void Update(float dt)
		{
			if (AchievementsManager.IsCelebrationActive) return;
			if (m_componentCreature == null) return;

			switch (AbilityType)
			{
				case SpecialInfectedType.Tank:
					UpdateTank(dt);
					break;
				case SpecialInfectedType.Charger:
					UpdateCharger(dt);
					break;
				case SpecialInfectedType.Boomer:
					UpdateBoomer();
					break;
			}
		}

		// ==================== Tank ====================
		private void UpdateTank(float dt)
		{
			if (m_isLaunching)
			{
				m_launchAnimationTimer += dt;
				if (m_launchAnimationTimer >= 0.5f)
				{
					ComponentHumanModel humanModel = m_componentCreature.ComponentCreatureModel as ComponentHumanModel;
					if (humanModel != null)
					{
						humanModel.m_handAngles2 = Vector2.Zero;
						humanModel.m_handAngles1 = Vector2.Zero;
					}
					m_isLaunching = false;
					m_launchAnimationTimer = 0f;
				}
			}

			if (m_subsystemTime.GameTime < m_nextUpdateTime)
				return;

			// Sin objeto a lanzar: no anima ni dispara, solo espera al siguiente ciclo.
			if (m_launchItemIndices == null || m_launchItemIndices.Count == 0)
			{
				m_ChargeTime = 1.0;
				m_nextUpdateTime = m_subsystemTime.GameTime + m_ChargeTime;
				m_stateMachine.Update();
				return;
			}

			m_distance = 10f;
			ComponentCreature target = GetTarget();
			if (target != null && m_componentCreature.ComponentHealth.Health > 0f)
			{
				Vector3 launchPosition = m_componentCreature.ComponentCreatureModel.EyePosition
								+ m_componentCreature.ComponentBody.Matrix.Right * 0.3f
								- m_componentCreature.ComponentBody.Matrix.Up * 0.2f
								+ m_componentCreature.ComponentBody.Matrix.Forward * 0.2f;

				Vector3 v = target.ComponentBody.Position - launchPosition;
				m_distance = v.Length();

				// Fuera de rango: muy cerca (<= 5) o muy lejos (> 100) -> no dispara.
				if (m_distance <= m_minimumLaunchDistance.X || m_distance > m_minimumLaunchDistance.Y)
				{
					m_ChargeTime = 1.0;
					m_nextUpdateTime = m_subsystemTime.GameTime + m_ChargeTime;
					m_stateMachine.Update();
					return;
				}

				// Validar el item ANTES de animar o disparar.
				if (m_currentItemIndex < 0 || m_currentItemIndex >= m_launchItemIndices.Count)
					m_currentItemIndex = 0;

				int itemToLaunch = m_launchItemIndices[m_currentItemIndex];
				if (Terrain.ExtractContents(itemToLaunch) <= 0)
				{
					m_currentItemIndex = (m_currentItemIndex + 1) % m_launchItemIndices.Count;
					m_ChargeTime = 1.0;
					m_nextUpdateTime = m_subsystemTime.GameTime + m_ChargeTime;
					m_stateMachine.Update();
					return;
				}

				ComponentHumanModel humanModel2 = m_componentCreature.ComponentCreatureModel as ComponentHumanModel;
				if (humanModel2 != null)
				{
					humanModel2.m_handAngles2 = new Vector2(4f, -5f);
					humanModel2.m_handAngles1 = new Vector2(4f, 3f);
					m_isLaunching = true;
					m_launchAnimationTimer = 0f;
				}

				Vector3 aimPoint = target.ComponentBody.Position + new Vector3(0f, target.ComponentBody.StanceBoxSize.Y * 0.75f, 0f);
				Vector3 direction = aimPoint - launchPosition;
				float speed = MathUtils.Lerp(20f, 35f, m_distance / 20f);
				Vector3 velocity = Vector3.Normalize(direction) * speed + new Vector3(0f, 2f, 0f);

				m_currentItemIndex = (m_currentItemIndex + 1) % m_launchItemIndices.Count;
				m_subsystemProjectiles.FireProjectile(itemToLaunch, launchPosition, velocity, Vector3.Zero, m_componentCreature);
			}

			m_ChargeTime = 1.0;
			m_nextUpdateTime = m_subsystemTime.GameTime + m_ChargeTime;
			m_stateMachine.Update();
		}

		// ==================== Charger ====================
		private void UpdateCharger(float dt)
		{
			if (m_componentHealth != null && m_componentHealth.Health <= 0f)
			{
				RestoreVictimMaxSpeed();
				if (m_stateMachine.CurrentState == "Hit")
				{
					m_stateMachine.TransitionTo("Idle");
					m_hasHit = false;
				}
				return;
			}

			m_stateMachine.Update();

			if (m_currentVictimBody != null && m_subsystemTime.GameTime - m_lastHitTime > 0.2)
				RestoreVictimMaxSpeed();

			if (m_miner == null) return;

			ComponentCreature victim = GetTarget();
			if (victim != null && victim.ComponentBody != null)
			{
				if (victim.ComponentHealth != null && victim.ComponentHealth.Health <= 0f)
					return;

				if (IsTargetInAttackRange(victim.ComponentBody))
				{
					if (m_random.Float(0f, 1f) <= Probability && m_subsystemTime.GameTime - m_lastHitTime > m_miner.HitInterval)
					{
						Vector3 attackerCenter = m_componentBody.BoundingBox.Center();
						Vector3 victimCenter = victim.ComponentBody.BoundingBox.Center();
						Vector3 toVictim = victimCenter - attackerCenter;
						Vector3 direction = (toVictim.LengthSquared() > 0.0001f) ? Vector3.Normalize(toVictim) : Vector3.UnitY;
						direction.Y = Math.Max(direction.Y, 0.5f);
						if (direction.LengthSquared() > 0.001f)
							direction = Vector3.Normalize(direction);

						Vector3 hitPoint = victim.ComponentBody.Position;
						StopAttackBehaviors();
						StopVictimChaseBehaviors(victim);

						if (m_currentVictimBody != null && m_currentVictimBody != victim.ComponentBody)
							RestoreVictimMaxSpeed();

						m_currentVictimBody = victim.ComponentBody;
						m_originalMaxSpeed = m_currentVictimBody.MaxSpeed;
						m_currentVictimBody.MaxSpeed = 1e9f;

						m_miner.Hit(victim.ComponentBody, hitPoint, direction);
						victim.ComponentBody.ApplyImpulse(direction * Force);

						m_lastHitTime = m_subsystemTime.GameTime;
						m_stateMachine.TransitionTo("Hit");
						m_hasHit = true;
					}
				}
			}

			if (m_stateMachine.CurrentState == "Hit" && m_hasHit)
			{
				if (m_subsystemTime.GameTime - m_lastHitTime > 0)
				{
					m_stateMachine.TransitionTo("Idle");
					m_hasHit = false;
				}
			}
		}

		// ==================== Boomer ====================
		private void UpdateBoomer()
		{
			if (m_componentHealth == null || m_componentBody == null) return;
			if (m_boomerExploded) return;
			CheckBoomerDeath();
		}

		private void CheckBoomerDeath()
		{
			if (m_componentHealth == null) return;

			bool isDead = (m_boomerLastHealth > 0 && m_componentHealth.Health <= 0 && !m_boomerExploded)
					   || (m_componentHealth.Health <= 0 && !m_boomerExploded);

			if (!PreventExplosion && isDead)
			{
				switch (m_boomerExplosionType)
				{
					case BoomerExplosionType.Normal: CreateNormalExplosion(); break;
					case BoomerExplosionType.Fire: CreateFireExplosion(); break;
					case BoomerExplosionType.Poison: CreatePoisonExplosion(); break;
					case BoomerExplosionType.Frozen: CreateFrozenExplosion(); break;
				}
			}

			m_boomerLastHealth = m_componentHealth.Health;
		}

		// ---------- Explosión Normal ----------
		public void CreateNormalExplosion()
		{
			if (m_boomerExploded || m_componentBody == null) return;
			m_boomerExploded = true;

			DifficultyMode difficulty = DifficultyMode.Normal;
			if (SubsystemGreenNightSky.Instance != null) difficulty = SubsystemGreenNightSky.Instance.DifficultyMode;

			float pressureMult = 1f, damageMult = 1f, forceMult = 1f, radiusMult = 1f;
			float lureRange = 15f;
			switch (difficulty)
			{
				case DifficultyMode.VeryEasy: pressureMult = 0.4f; damageMult = 0.3f; forceMult = 0.5f; radiusMult = 0.7f; lureRange = 5f; break;
				case DifficultyMode.Easy: pressureMult = 0.6f; damageMult = 0.5f; forceMult = 0.7f; radiusMult = 0.8f; lureRange = 10f; break;
				case DifficultyMode.Normal: pressureMult = 1.0f; damageMult = 1.0f; forceMult = 1.0f; radiusMult = 1.0f; lureRange = 15f; break;
				case DifficultyMode.Medium: pressureMult = 1.2f; damageMult = 1.3f; forceMult = 1.2f; radiusMult = 1.1f; lureRange = 22f; break;
				case DifficultyMode.Hard: pressureMult = 1.5f; damageMult = 1.6f; forceMult = 1.5f; radiusMult = 1.25f; lureRange = 35f; break;
				case DifficultyMode.Extreme: pressureMult = 2.0f; damageMult = 2.0f; forceMult = 2.0f; radiusMult = 1.5f; lureRange = 55f; break;
				case DifficultyMode.Impossible: pressureMult = 3.0f; damageMult = 3.0f; forceMult = 2.5f; radiusMult = 2.0f; lureRange = 100f; break;
			}

			float finalPressure = ExplosionPressure * pressureMult;
			float finalShockwaveDamage = ShockwaveDamage * damageMult;
			float finalShockwaveForce = ShockwaveForce * forceMult;
			float finalEntityRadius = EntityDamageRadius * radiusMult;
			float finalBlockRadius = BlockDamageRadius * radiusMult;

			Vector3 position = m_componentBody.Position;
			int x = (int)MathUtils.Floor(position.X);
			int y = (int)MathUtils.Floor(position.Y);
			int z = (int)MathUtils.Floor(position.Z);

			if (UseStandardExplosion && m_subsystemExplosions != null && finalPressure > 0)
			{
				m_subsystemExplosions.AddExplosion(x, y, z, finalPressure, IsIncendiary, false);
				CreateNormalScaledExplosion(x, y, z, finalPressure);
			}

			if (UseCustomShockwave)
			{
				if (finalShockwaveDamage > 0 && finalEntityRadius > 0)
					DamageNormalNearbyEntities(position, finalShockwaveDamage, finalShockwaveForce, finalEntityRadius);
				if (DestroyBlocks && finalBlockRadius > 0 && m_subsystemTerrain != null)
					DamageNormalNearbyBlocks(position, finalBlockRadius);
			}

			if (m_subsystemAttractNoise != null)
				m_subsystemAttractNoise.MakeLureNoise(position, 10f, lureRange);
		}

		public void CreateNormalScaledExplosion(int centerX, int centerY, int centerZ, float basePressure)
		{
			if (m_subsystemExplosions == null || ExplosionRadius <= 6f) return;
			int extraExplosions = (int)(ExplosionRadius / 4f);
			for (int i = 0; i < extraExplosions; i++)
			{
				float angle = (float)i * (MathUtils.PI * 2f / extraExplosions);
				float distance = MathUtils.Lerp(2f, ExplosionRadius * 0.7f, (float)i / extraExplosions);
				int offsetX = (int)(MathUtils.Cos(angle) * distance);
				int offsetZ = (int)(MathUtils.Sin(angle) * distance);
				float secondaryPressure = basePressure * MathUtils.Lerp(0.7f, 0.3f, distance / ExplosionRadius);
				if (secondaryPressure > 10f)
					m_subsystemExplosions.AddExplosion(centerX + offsetX, centerY, centerZ + offsetZ, secondaryPressure, IsIncendiary, false);
			}
		}

		public void DamageNormalNearbyEntities(Vector3 center, float damage, float force, float radius)
		{
			if (m_subsystemBodies == null || radius <= 0) return;
			float radiusSquared = radius * radius;
			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == m_componentBody || body.Entity == null) continue;
				Vector3 offset = body.Position - center;
				float distanceSquared = offset.LengthSquared();
				if (distanceSquared <= radiusSquared)
				{
					float distance = MathUtils.Sqrt(distanceSquared);
					float finalDamage = damage * (1f - (distance / radius));
					ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
					if (health != null && finalDamage > 1f)
						health.Injure(finalDamage, null, false, LanguageControl.Get("DeathByBoomer", "Blown to pieces by a Boomer"));
					if (force > 0 && body.Entity != base.Entity && distance > 0.1f)
					{
						Vector3 forceDirection = offset / distance;
						forceDirection.Y += 0.3f;
						body.ApplyImpulse(forceDirection * force * (1f - (distance / radius)));
					}
				}
			}
		}

		public void DamageNormalNearbyBlocks(Vector3 center, float radius)
		{
			if (m_subsystemTerrain == null || radius <= 0) return;
			int centerX = (int)center.X, centerY = (int)center.Y, centerZ = (int)center.Z, r = (int)MathUtils.Ceiling(radius);
			float radiusSquared = radius * radius;
			for (int dx = -r; dx <= r; dx++) for (int dy = -r; dy <= r; dy++) for (int dz = -r; dz <= r; dz++)
			{
				float distanceSquared = dx * dx + dy * dy + dz * dz;
				if (distanceSquared <= radiusSquared)
				{
					int x = centerX + dx, y = centerY + dy, z = centerZ + dz;
					int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
					if (cellValue != 0)
					{
						float destructionChance = 1f - (MathUtils.Sqrt(distanceSquared) / radius);
						if (destructionChance > 0.5f) m_subsystemTerrain.DestroyCell(0, x, y, z, 0, false, false);
						else if (destructionChance > 0.2f) m_subsystemTerrain.ChangeCell(x, y, z, 0, false);
					}
				}
			}
		}

		// ---------- Explosión Fuego ----------
		public void CreateFireExplosion()
		{
			if (m_boomerExploded || m_componentBody == null) return;
			m_boomerExploded = true;

			DifficultyMode difficulty = DifficultyMode.Normal;
			if (SubsystemGreenNightSky.Instance != null) difficulty = SubsystemGreenNightSky.Instance.DifficultyMode;

			float pressureMult = 1f, damageMult = 1f, forceMult = 1f, radiusMult = 1f;
			float fireChanceMult = 1f, fireDurationMult = 1f;
			float lureRange = 20f;
			switch (difficulty)
			{
				case DifficultyMode.VeryEasy: pressureMult = 0.4f; damageMult = 0.3f; forceMult = 0.5f; radiusMult = 0.7f; fireChanceMult = 0.5f; fireDurationMult = 0.6f; lureRange = 7f; break;
				case DifficultyMode.Easy: pressureMult = 0.6f; damageMult = 0.5f; forceMult = 0.7f; radiusMult = 0.8f; fireChanceMult = 0.7f; fireDurationMult = 0.8f; lureRange = 12f; break;
				case DifficultyMode.Normal: pressureMult = 1.0f; damageMult = 1.0f; forceMult = 1.0f; radiusMult = 1.0f; fireChanceMult = 1.0f; fireDurationMult = 1.0f; lureRange = 20f; break;
				case DifficultyMode.Medium: pressureMult = 1.2f; damageMult = 1.3f; forceMult = 1.2f; radiusMult = 1.1f; fireChanceMult = 1.2f; fireDurationMult = 1.2f; lureRange = 28f; break;
				case DifficultyMode.Hard: pressureMult = 1.5f; damageMult = 1.6f; forceMult = 1.5f; radiusMult = 1.25f; fireChanceMult = 1.5f; fireDurationMult = 1.4f; lureRange = 40f; break;
				case DifficultyMode.Extreme: pressureMult = 2.0f; damageMult = 2.0f; forceMult = 2.0f; radiusMult = 1.5f; fireChanceMult = 2.0f; fireDurationMult = 1.8f; lureRange = 60f; break;
				case DifficultyMode.Impossible: pressureMult = 3.0f; damageMult = 3.0f; forceMult = 2.5f; radiusMult = 2.0f; lureRange = 110f; break;
			}

			float finalPressure = ExplosionPressure * pressureMult;
			float finalDamage = ShockwaveDamage * damageMult;
			float finalForce = ShockwaveForce * forceMult;
			float finalEntityRadius = EntityDamageRadius * radiusMult;
			float finalBlockRadius = BlockDamageRadius * radiusMult;
			float finalFireChance = FireSpreadChance * fireChanceMult;
			float finalFireDuration = FireDuration * fireDurationMult;

			Vector3 position = m_componentBody.Position;
			int x = (int)MathUtils.Floor(position.X);
			int y = (int)MathUtils.Floor(position.Y);
			int z = (int)MathUtils.Floor(position.Z);

			if (UseStandardExplosion && m_subsystemExplosions != null && finalPressure > 0)
			{
				m_subsystemExplosions.AddExplosion(x, y, z, finalPressure, IsIncendiary, false);
				CreateFireScaledExplosion(x, y, z, finalPressure, IsIncendiary);
			}

			if (UseCustomShockwave)
			{
				if (finalDamage > 0 && finalEntityRadius > 0)
					DamageFireNearbyEntities(position, finalDamage, finalForce, finalEntityRadius);
				if (DestroyBlocks && finalBlockRadius > 0 && m_subsystemTerrain != null)
					DamageFireNearbyBlocks(position, finalBlockRadius);
			}

			if (IsIncendiary && m_subsystemFire != null)
				SpreadFire(position, finalFireChance, finalFireDuration);

			if (m_subsystemAttractNoise != null)
				m_subsystemAttractNoise.MakeLureNoise(position, 15f, lureRange);
		}

		public void CreateFireScaledExplosion(int centerX, int centerY, int centerZ, float basePressure, bool isIncendiary)
		{
			if (m_subsystemExplosions == null) return;
			if (ExplosionRadius > 6f)
			{
				int extraExplosions = (int)(ExplosionRadius / 4f);
				for (int i = 0; i < extraExplosions; i++)
				{
					float angle = (float)i * (MathUtils.PI * 2f / extraExplosions);
					float distance = MathUtils.Lerp(2f, ExplosionRadius * 0.7f, (float)i / extraExplosions);
					int offsetX = (int)(MathUtils.Cos(angle) * distance);
					int offsetZ = (int)(MathUtils.Sin(angle) * distance);
					float secondaryPressure = basePressure * MathUtils.Lerp(0.7f, 0.3f, distance / ExplosionRadius);
					if (secondaryPressure > 10f)
						m_subsystemExplosions.AddExplosion(centerX + offsetX, centerY, centerZ + offsetZ, secondaryPressure, isIncendiary, false);
				}
			}
		}

		public void DamageFireNearbyEntities(Vector3 center, float currentDamage, float currentForce, float radius)
		{
			if (m_subsystemBodies == null || radius <= 0) return;
			float radiusSquared = radius * radius;

			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == m_componentBody || body.Entity == null) continue;
				Vector3 offset = body.Position - center;
				float distanceSquared = offset.LengthSquared();
				if (distanceSquared <= radiusSquared)
				{
					float distance = MathUtils.Sqrt(distanceSquared);
					float damageMultiplier = 1f - (distance / radius);
					float damage = currentDamage * damageMultiplier;
					ComponentHealth health = body.Entity.FindComponent<ComponentHealth>();
					if (health != null && damage > 1f)
					{
						if (IsIncendiary) damage *= 1.3f;
						health.Injure(damage, null, false, "Incinerated by a fiery Boomer explosion");
					}
					if (currentForce > 0 && body.Entity != base.Entity && distance > 0.1f)
					{
						Vector3 forceDirection = offset / distance;
						forceDirection.Y += 0.3f;
						float forceMultiplier = 1f - (distance / radius);
						body.ApplyImpulse(forceDirection * currentForce * forceMultiplier);
					}
				}
			}
		}

		public void DamageFireNearbyBlocks(Vector3 center, float radius)
		{
			if (m_subsystemTerrain == null || radius <= 0) return;
			int centerX = (int)center.X, centerY = (int)center.Y, centerZ = (int)center.Z;
			int r = (int)MathUtils.Ceiling(radius);
			float radiusSquared = radius * radius;

			for (int dx = -r; dx <= r; dx++)
				for (int dy = -r; dy <= r; dy++)
					for (int dz = -r; dz <= r; dz++)
					{
						float distanceSquared = dx * dx + dy * dy + dz * dz;
						if (distanceSquared <= radiusSquared)
						{
							int x = centerX + dx, y = centerY + dy, z = centerZ + dz;
							int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
							if (cellValue != 0)
							{
								float distance = MathUtils.Sqrt(distanceSquared);
								float destructionChance = 1f - (distance / radius);
								if (destructionChance > 0.5f)
									m_subsystemTerrain.DestroyCell(0, x, y, z, 0, false, false);
								else if (destructionChance > 0.2f)
									m_subsystemTerrain.ChangeCell(x, y, z, 0, false);
							}
						}
					}
		}

		public void SpreadFire(Vector3 center, float fireChance, float fireDur)
		{
			if (m_subsystemFire == null || m_subsystemTerrain == null || fireChance <= 0) return;
			int centerX = (int)center.X, centerY = (int)center.Y, centerZ = (int)center.Z;
			int fireRadius = (int)MathUtils.Ceiling(BlockDamageRadius * 1.2f);
			float radiusSquared = fireRadius * fireRadius;

			for (int dx = -fireRadius; dx <= fireRadius; dx++)
				for (int dy = -fireRadius; dy <= fireRadius; dy++)
					for (int dz = -fireRadius; dz <= fireRadius; dz++)
					{
						float distanceSquared = dx * dx + dy * dy + dz * dz;
						if (distanceSquared <= radiusSquared)
						{
							int x = centerX + dx, y = centerY + dy, z = centerZ + dz;
							if (!m_subsystemFire.IsCellOnFire(x, y, z))
							{
								float distance = MathUtils.Sqrt(distanceSquared);
								float chance = fireChance * (1f - (distance / fireRadius));
								if (m_random.Float(0f, 1f) < chance)
								{
									int cellValue = m_subsystemTerrain.Terrain.GetCellValue(x, y, z);
									int blockId = Terrain.ExtractContents(cellValue);
									if (blockId != 0)
									{
										Block block = BlocksManager.Blocks[blockId];
										if (block.GetFireDuration(cellValue) > 0f)
											m_subsystemFire.SetCellOnFire(x, y, z, fireDur);
										else if (IsNextToAir(x, y, z))
											m_subsystemFire.SetCellOnFire(x, y + 1, z, fireDur * 0.5f);
									}
									else
									{
										m_subsystemFire.SetCellOnFire(x, y, z, fireDur);
									}
								}
							}
						}
					}
		}

		private bool IsNextToAir(int x, int y, int z)
		{
			if (m_subsystemTerrain == null) return false;
			return m_subsystemTerrain.Terrain.GetCellContents(x + 1, y, z) == 0 ||
				   m_subsystemTerrain.Terrain.GetCellContents(x - 1, y, z) == 0 ||
				   m_subsystemTerrain.Terrain.GetCellContents(x, y + 1, z) == 0 ||
				   m_subsystemTerrain.Terrain.GetCellContents(x, y - 1, z) == 0 ||
				   m_subsystemTerrain.Terrain.GetCellContents(x, y, z + 1) == 0 ||
				   m_subsystemTerrain.Terrain.GetCellContents(x, y, z - 1) == 0;
		}

		// ---------- Explosión Veneno ----------
		public void CreatePoisonExplosion()
		{
			if (m_boomerExploded || m_componentBody == null) return;
			m_boomerExploded = true;

			DifficultyMode difficulty = DifficultyMode.Normal;
			if (SubsystemGreenNightSky.Instance != null) difficulty = SubsystemGreenNightSky.Instance.DifficultyMode;

			float pressureMult = 1f, poisonIntensityMult = 1f, poisonRadiusMult = 1f;
			float lureRange = 25f;
			switch (difficulty)
			{
				case DifficultyMode.VeryEasy: pressureMult = 0.4f; poisonIntensityMult = 0.3f; poisonRadiusMult = 0.7f; lureRange = 8f; break;
				case DifficultyMode.Easy: pressureMult = 0.6f; poisonIntensityMult = 0.5f; poisonRadiusMult = 0.8f; lureRange = 15f; break;
				case DifficultyMode.Normal: pressureMult = 1.0f; poisonIntensityMult = 1.0f; poisonRadiusMult = 1.0f; lureRange = 25f; break;
				case DifficultyMode.Medium: pressureMult = 1.2f; poisonIntensityMult = 1.3f; poisonRadiusMult = 1.1f; lureRange = 35f; break;
				case DifficultyMode.Hard: pressureMult = 1.5f; poisonIntensityMult = 1.6f; poisonRadiusMult = 1.25f; lureRange = 45f; break;
				case DifficultyMode.Extreme: pressureMult = 2.0f; poisonIntensityMult = 2.0f; poisonRadiusMult = 1.5f; lureRange = 65f; break;
				case DifficultyMode.Impossible: pressureMult = 3.0f; poisonIntensityMult = 3.0f; poisonRadiusMult = 2.0f; lureRange = 120f; break;
			}

			float finalPressure = ExplosionPressure * pressureMult;
			float finalPoisonIntensity = PoisonIntensity * poisonIntensityMult;

			Vector3 position = m_componentBody.Position;
			int x = (int)MathUtils.Floor(position.X);
			int y = (int)MathUtils.Floor(position.Y);
			int z = (int)MathUtils.Floor(position.Z);

			if (m_subsystemPoisonExplosions != null)
			{
				m_subsystemPoisonExplosions.AddPoisonExplosion(x, y, z, finalPressure, finalPoisonIntensity, false);
			}
			else
			{
				CreatePoisonPressureEffect(position);
				float finalPoisonRadius = PoisonRadius * poisonRadiusMult;
				InfectNearbyEntities(position, finalPoisonIntensity, finalPoisonRadius);
			}

			if (m_subsystemAttractNoise != null)
				m_subsystemAttractNoise.MakeLureNoise(position, 20f, lureRange);
		}

		public void CreatePoisonPressureEffect(Vector3 center)
		{
			if (m_subsystemBodies == null) return;

			float radius = CloudRadius;
			float pressure = ExplosionPressure;

			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == m_componentBody || body.Entity == null) continue;

				Vector3 bodyPos = body.Position;
				float distance = Vector3.Distance(bodyPos, center);

				if (distance <= radius && distance > 0.5f)
				{
					float forceMultiplier = 1f - (distance / radius);
					Vector3 direction = Vector3.Normalize(bodyPos - center);

					float force = pressure * forceMultiplier * 3f;
					body.ApplyImpulse(direction * force);
					body.ApplyImpulse(new Vector3(0f, force * 0.3f, 0f));
				}
			}
		}

		public void InfectNearbyEntities(Vector3 center, float poisonIntensity, float poisonRadius)
		{
			if (m_subsystemBodies == null || poisonRadius <= 0) return;

			float radiusSquared = poisonRadius * poisonRadius;

			foreach (ComponentBody body in m_subsystemBodies.Bodies)
			{
				if (body == m_componentBody || body.Entity == null) continue;

				Vector3 offset = body.Position - center;
				float distanceSquared = offset.LengthSquared();

				if (distanceSquared <= radiusSquared)
				{
					float distance = MathUtils.Sqrt(distanceSquared);
					float intensityMultiplier = 1f - (distance / poisonRadius);
					float finalIntensity = poisonIntensity * intensityMultiplier;

					ComponentCreature creature = body.Entity.FindComponent<ComponentCreature>();
					if (creature != null)
					{
						ComponentPoisonInfected poisonInfected = body.Entity.FindComponent<ComponentPoisonInfected>();
						if (poisonInfected != null)
						{
							if (!poisonInfected.IsInfected)
								poisonInfected.StartInfect(finalIntensity);
							else
								poisonInfected.m_InfectDuration = MathUtils.Max(poisonInfected.m_InfectDuration, finalIntensity);
						}
					}
				}
			}
		}

		// ---------- Explosión Congelada ----------
		private void CreateFrozenExplosion()
		{
			if (m_boomerExploded || m_componentBody == null) return;
			m_boomerExploded = true;

			DifficultyMode difficulty = DifficultyMode.Normal;
			if (SubsystemGreenNightSky.Instance != null) difficulty = SubsystemGreenNightSky.Instance.DifficultyMode;

			float pressureMult = 1f, fluDurationMult = 1f;
			float lureRange = 15f;
			switch (difficulty)
			{
				case DifficultyMode.VeryEasy: pressureMult = 0.4f; fluDurationMult = 0.4f; lureRange = 5f; break;
				case DifficultyMode.Easy: pressureMult = 0.6f; fluDurationMult = 0.5f; lureRange = 10f; break;
				case DifficultyMode.Normal: pressureMult = 1.0f; fluDurationMult = 1.0f; lureRange = 15f; break;
				case DifficultyMode.Medium: pressureMult = 1.2f; fluDurationMult = 1.2f; lureRange = 22f; break;
				case DifficultyMode.Hard: pressureMult = 1.5f; fluDurationMult = 1.5f; lureRange = 35f; break;
				case DifficultyMode.Extreme: pressureMult = 2.0f; fluDurationMult = 2.0f; lureRange = 55f; break;
				case DifficultyMode.Impossible: pressureMult = 3.0f; fluDurationMult = 3.0f; lureRange = 100f; break;
			}

			float finalPressure = FreezePressure * pressureMult;
			float finalFluDuration = FluDuration * fluDurationMult;

			Vector3 position = m_componentBody.Position;
			int x = (int)MathUtils.Floor(position.X);
			int y = (int)MathUtils.Floor(position.Y);
			int z = (int)MathUtils.Floor(position.Z);

			if (m_subsystemFreezeExplosions != null)
				m_subsystemFreezeExplosions.AddFreezeExplosion(x, y, z, finalPressure, finalFluDuration, NoExplosionSound);

			if (m_subsystemAttractNoise != null)
				m_subsystemAttractNoise.MakeLureNoise(position, 10f, lureRange);
		}

		// ==================== Utilidades comunes ====================
		private ComponentCreature GetTarget()
		{
			if (m_componentZombieChaseBehavior != null && m_componentZombieChaseBehavior.Target != null)
				return m_componentZombieChaseBehavior.Target;
			if (m_componentNewChaseBehavior != null && m_componentNewChaseBehavior.Target != null)
				return m_componentNewChaseBehavior.Target;
			if (m_componentChaseBehavior != null && m_componentChaseBehavior.Target != null)
				return m_componentChaseBehavior.Target;
			return null;
		}

		private bool IsTargetInAttackRange(ComponentBody target)
		{
			if (target == null) return false;
			if (IsBodyInAttackRange(target)) return true;
			if (target.ParentBody != null && IsTargetInAttackRange(target.ParentBody)) return true;
			if (target.StandingOnBody != null && target.StandingOnBody.Position.Y < target.Position.Y && IsTargetInAttackRange(target.StandingOnBody)) return true;
			return false;
		}

		private bool IsBodyInAttackRange(ComponentBody target)
		{
			BoundingBox myBox = m_componentBody.BoundingBox;
			BoundingBox targetBox = target.BoundingBox;
			Vector3 myCenter = 0.5f * (myBox.Min + myBox.Max);
			Vector3 delta = 0.5f * (targetBox.Min + targetBox.Max) - myCenter;
			float distance = delta.Length();
			if (distance <= 0f) return false;
			Vector3 dir = delta / distance;
			float combinedWidthX = 0.5f * (myBox.Max.X - myBox.Min.X + targetBox.Max.X - targetBox.Min.X);
			float combinedHeightY = 0.5f * (myBox.Max.Y - myBox.Min.Y + targetBox.Max.Y - targetBox.Min.Y);
			if (MathF.Abs(delta.Y) < combinedHeightY * 0.99f)
			{
				if (distance < combinedWidthX + 0.99f && Vector3.Dot(dir, m_componentBody.Matrix.Forward) > 0.25f)
					return true;
			}
			else if (distance < combinedHeightY + 0.3f && MathF.Abs(Vector3.Dot(dir, Vector3.UnitY)) > 0.8f)
			{
				return true;
			}
			return false;
		}

		private void RestoreVictimMaxSpeed()
		{
			if (m_currentVictimBody != null)
			{
				m_currentVictimBody.MaxSpeed = m_originalMaxSpeed;
				m_currentVictimBody = null;
			}
		}

		private void StopAttackBehaviors()
		{
			if (m_componentChaseBehavior != null && m_componentChaseBehavior.IsActive)
				m_componentChaseBehavior.StopAttack();
			if (m_componentNewChaseBehavior != null && m_componentNewChaseBehavior.IsActive)
				m_componentNewChaseBehavior.StopAttack();
			if (m_componentZombieChaseBehavior != null && m_componentZombieChaseBehavior.IsActive)
				m_componentZombieChaseBehavior.StopAttack();
		}

		private void StopVictimChaseBehaviors(ComponentCreature victim)
		{
			var chase = victim.Entity.FindComponent<ComponentChaseBehavior>();
			if (chase != null && chase.IsActive) chase.StopAttack();
			var newChase = victim.Entity.FindComponent<ComponentNewChaseBehavior>();
			if (newChase != null && newChase.IsActive) newChase.StopAttack();
			var zombieChase = victim.Entity.FindComponent<ComponentZombieChaseBehavior>();
			if (zombieChase != null && zombieChase.IsActive) zombieChase.StopAttack();
		}

		public override void OnEntityRemoved()
		{
			base.OnEntityRemoved();

			if (AbilityType == SpecialInfectedType.Boomer && !PreventExplosion && !m_boomerExploded && m_componentBody != null)
			{
				switch (m_boomerExplosionType)
				{
					case BoomerExplosionType.Normal: CreateNormalExplosion(); break;
					case BoomerExplosionType.Fire: CreateFireExplosion(); break;
					case BoomerExplosionType.Poison: CreatePoisonExplosion(); break;
					case BoomerExplosionType.Frozen: CreateFrozenExplosion(); break;
				}
			}
		}

		public override void Dispose()
		{
			RestoreVictimMaxSpeed();
			base.Dispose();
		}
	}
}
