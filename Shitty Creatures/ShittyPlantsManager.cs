using System;
using System.Collections.Generic;
using System.Linq;
using Engine;
using Game;

namespace Game
{
	// El enum ShittyTreeType NO va aqui: dejalo en su archivo tal como lo pasaste
	// (Apple, Pear, Orange, Cherry, Banana). Este archivo solo lo usa.
	//
	// QUE CAMBIA EN ESTA VERSION:
	// 1. Una sola tabla de perfiles por tipo (clima, altitud, peso, densidad, fruta).
	//    Antes el clima estaba duplicado en 3 switches distintos y se desincronizaba.
	// 2. Sorteo con peso (ruleta) en vez de "max(random * prob)".
	//    Antes el tipo con prob mas alta ganaba casi siempre y el doble sorteo
	//    (elegir tipo + Bool(densidad)) hacia que casi nunca spawneara nada.
	// 3. Huertos / groves: ruido suave -> en algunas zonas salen juntos (huerto),
	//    fuera de ellas salen sueltos. Sin esto salian repartidos al azar y sin gracia.
	// 4. Separacion minima garantizada para el modo por-columna (1 arbol cada 5x5,
	//    slot 1..3 para que nunca queden pegados). El modo por-chunk no la aplica,
	//    porque ahi el llamador ya elige una sola posicion aleatoria por chunk.
	// 5. Frutas: un solo calculo de cuantas frutas (antes 3 copias). Se arregla el bug
	//    de la pera: (int)(1 * 0.9f) = 0 frutas en baja densidad. Ahora hay minimo.
	//    Solo en hojas de borde inferior (debajo hay aire), sin frutas pegadas entre
	//    si (excepto banana, que va en racimo) y con tope por copa.
	// 6. Indices de fruta cacheados: antes GetFruitIndexFromType() llamaba a
	//    BlocksManager.GetBlockIndex() por cada hoja. Ahora se cachea en Initialize().
	// 7. CalculateTreeDensity() ya no puede devolver > 1 (banana tenia * 1.5f).
	public static class ShittyPlantsManager
	{
		public static List<TerrainBrush>[] m_treeBrushesByType;
		public static int[] m_treeTrunksByType;
		public static int[] m_treeLeavesByType;

		private static int[] m_fruitByType;
		private static int[] m_groundByType;
		private static bool m_initialized = false;
		private static readonly object m_lock = new object();

		// --- Ajustes globales del spawn (toca aqui, no en los switches) ---
		private const int SpacingCell = 5;      // celda de separacion para modo por-columna
		private const float GroveScale = 28f;   // tamano de las manchas de huerto
		private const float GroveBoostMax = 2f; // x2 densidad dentro del huerto
		private const float GroveBoostMin = 0.4f; // x0.4 fuera del huerto (sueltos)

		// Un perfil por tipo. Temp/Hum en escala 0..15 de Survivalcraft.
		// Temp/Hum: a = empieza a subir, b..c = optimo (prob 1), d = cae a 0.
		// AltMax = altitud donde empieza a caer, cae a 0 en AltMax + 12.
		private struct SpawnProfile
		{
			public float TempA, TempB, TempC, TempD;
			public float HumA, HumB, HumC, HumD;
			public float AltMax;
			public float Weight;      // peso en la ruleta cuando varios tipos valen
			public float Density;     // densidad base 0..1 (puerta final)
			public float FruitMult;   // multiplicador de fruta
			public int FruitMin;      // frutas min con densidad 0
			public int FruitMax;      // frutas max con densidad 1
		}

		private static readonly SpawnProfile[] s_profiles = new SpawnProfile[]
		{
			// Apple: templado, tolerante. El frutal mas comun.
			new SpawnProfile { TempA = 4, TempB = 6, TempC = 12, TempD = 14, HumA = 4, HumB = 6, HumC = 12, HumD = 14, AltMax = 80, Weight = 1.0f, Density = 0.55f, FruitMult = 1.0f, FruitMin = 2, FruitMax = 8 },
			// Pear: parecido al manzano pero pide mas humedad. Un poco mas raro.
			new SpawnProfile { TempA = 5, TempB = 7, TempC = 13, TempD = 15, HumA = 6, HumB = 8, HumC = 14, HumD = 15, AltMax = 80, Weight = 0.9f, Density = 0.50f, FruitMult = 0.9f, FruitMin = 2, FruitMax = 7 },
			// Orange: calido y humedo, mas bajo (no sube tanto a montana).
			new SpawnProfile { TempA = 6, TempB = 8, TempC = 14, TempD = 15, HumA = 8, HumB = 10, HumC = 15, HumD = 15, AltMax = 70, Weight = 1.0f, Density = 0.50f, FruitMult = 1.2f, FruitMin = 3, FruitMax = 10 },
			// Cherry: el mas frio, aguanta mas altitud.
			new SpawnProfile { TempA = 3, TempB = 5, TempC = 11, TempD = 13, HumA = 3, HumB = 6, HumC = 11, HumD = 13, AltMax = 85, Weight = 0.9f, Density = 0.50f, FruitMult = 1.0f, FruitMin = 3, FruitMax = 10 },
			// Banana: solo tropical muy humedo. Nicho estrecho, asi que peso alto
			// cuando PUEDE spawnear, para que no lo aplasten naranja/pera en su zona.
			new SpawnProfile { TempA = 8, TempB = 10, TempC = 15, TempD = 15, HumA = 9, HumB = 11, HumC = 15, HumD = 15, AltMax = 95, Weight = 1.15f, Density = 0.60f, FruitMult = 1.3f, FruitMin = 4, FruitMax = 12 },
		};

		private static SpawnProfile Profile(ShittyTreeType type) => s_profiles[(int)type];

		public static void EnsureInitialized()
		{
			if (!m_initialized || m_treeTrunksByType == null || m_treeTrunksByType.Any(i => i < 0) || m_treeLeavesByType == null || m_treeLeavesByType.Any(i => i < 0))
			{
				Initialize();
			}
		}

		public static void Initialize()
		{
			lock (m_lock)
			{
				try
				{
					m_treeTrunksByType = new int[]
					{
						BlocksManager.GetBlockIndex(typeof(AppleWoodBlock), false, false),
						BlocksManager.GetBlockIndex(typeof(PearWoodBlock), false, false),
						BlocksManager.GetBlockIndex(typeof(OrangeWoodBlock), false, false),
						BlocksManager.GetBlockIndex(typeof(CherryWoodBlock), false, false),
						BlocksManager.GetBlockIndex(typeof(BananaWoodBlock), false, false)
					};

					m_treeLeavesByType = new int[]
					{
						BlocksManager.GetBlockIndex(typeof(AppleLeavesBlock), false, false),
						BlocksManager.GetBlockIndex(typeof(PearLeavesBlock), false, false),
						BlocksManager.GetBlockIndex(typeof(OrangeLeavesBlock), false, false),
						BlocksManager.GetBlockIndex(typeof(CherryLeavesBlock), false, false),
						BlocksManager.GetBlockIndex(typeof(BananaLeavesBlock), false, false)
					};

					// Frutas cacheadas: antes se buscaban por cada hoja.
					m_fruitByType = new int[]
					{
						BlocksManager.GetBlockIndex(typeof(AppleBlock), true, true),
						BlocksManager.GetBlockIndex(typeof(PearBlock), true, true),
						BlocksManager.GetBlockIndex(typeof(OrangeBlock), true, true),
						BlocksManager.GetBlockIndex(typeof(CherryBlock), true, true),
						BlocksManager.GetBlockIndex(typeof(BananaBlock), true, true)
					};
					for (int i = 0; i < m_fruitByType.Length; i++)
					{
						if (m_fruitByType[i] < 0) m_fruitByType[i] = 0; // 0 = sin fruta, no crashear
					}

					// Suelo valido para frutales (si no se resuelve, se acepta todo
					// para no romper mundos con terreno custom).
					m_groundByType = new int[]
					{
						BlocksManager.GetBlockIndex(typeof(GrassBlock), false, false),
						BlocksManager.GetBlockIndex(typeof(DirtBlock), false, false),
					};

					for (int i = 0; i < m_treeTrunksByType.Length; i++)
					{
						if (m_treeTrunksByType[i] < 0)
						{
							Log.Warning($"ShittyPlantsManager: Tree trunk block for {((ShittyTreeType)i)} not found! Using OakWood (9).");
							m_treeTrunksByType[i] = 9;
						}
						if (m_treeLeavesByType[i] < 0)
						{
							Log.Warning($"ShittyPlantsManager: Tree leaves block for {((ShittyTreeType)i)} not found! Using OakLeaves (12).");
							m_treeLeavesByType[i] = 12;
						}
					}

					int maxTreeType = Enum.GetValues(typeof(ShittyTreeType)).Cast<int>().Max();
					m_treeBrushesByType = new List<TerrainBrush>[maxTreeType + 1];

					Random random = new Random(33);

					CreateAppleBrushes(random);
					CreatePearBrushes(random);
					CreateOrangeBrushes(random);
					CreateCherryBrushes(random);
					CreateBananaBrushes(random);

					m_initialized = true;
					Log.Information("ShittyPlantsManager re-initialized successfully.");
				}
				catch (Exception e)
				{
					Log.Error($"ShittyPlantsManager initialization failed: {e}");
					m_treeBrushesByType = new List<TerrainBrush>[Enum.GetValues(typeof(ShittyTreeType)).Cast<int>().Max() + 1];
					for (int i = 0; i < m_treeBrushesByType.Length; i++)
					{
						m_treeBrushesByType[i] = new List<TerrainBrush>();
					}
					m_initialized = true;
				}
			}
		}

		// --- Brushes: misma forma que antes, solo se saco el array de alturas
		// fuera del loop (antes se alocaba 16 veces por tipo). Cada lambda sigue
		// capturando el `height` de su iteracion, asi que la copa no cambia.
		private static void CreateAppleBrushes(Random random)
		{
			m_treeBrushesByType[(int)ShittyTreeType.Apple] = new List<TerrainBrush>();
			int trunk = m_treeTrunksByType[(int)ShittyTreeType.Apple];
			int leaves = m_treeLeavesByType[(int)ShittyTreeType.Apple];
			int[] heights = { 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 13 };
			for (int i = 0; i < 16; i++)
			{
				int height = heights[i];
				int branches = (int)MathUtils.Lerp(8, 18, i / 16f);
				var brush = PlantsManager.CreateTreeBrush(random, trunk, leaves, height, branches, 3,
					(y, _) => {
						float tt = y / (float)height;
						if (tt < 0.3f) return 0f;
						if (tt > 0.8f) return 0.2f * (1f - (tt - 0.8f) / 0.2f);
						return MathUtils.Lerp(0.2f, 0.8f, (tt - 0.3f) / 0.5f);
					},
					(y) => {
						if (y < height * 0.3f || y > height * 0.8f) return 0f;
						return random.Float(0.5f, 1.2f) * (height * 0.4f);
					});
				m_treeBrushesByType[(int)ShittyTreeType.Apple].Add(brush);
			}
		}

		private static void CreatePearBrushes(Random random)
		{
			m_treeBrushesByType[(int)ShittyTreeType.Pear] = new List<TerrainBrush>();
			int trunk = m_treeTrunksByType[(int)ShittyTreeType.Pear];
			int leaves = m_treeLeavesByType[(int)ShittyTreeType.Pear];
			int[] heights = { 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13 };
			for (int i = 0; i < 16; i++)
			{
				int height = heights[i];
				int branches = (int)MathUtils.Lerp(6, 16, i / 16f);
				var brush = PlantsManager.CreateTreeBrush(random, trunk, leaves, height, branches, 3,
					(y, _) => {
						float tt = y / (float)height;
						if (tt < 0.25f) return 0f;
						if (tt > 0.85f) return 0.1f * (1f - (tt - 0.85f) / 0.15f);
						return MathUtils.Lerp(0.1f, 0.7f, (tt - 0.25f) / 0.6f);
					},
					(y) => {
						if (y < height * 0.4f || y > height * 0.75f) return 0f;
						return random.Float(0.4f, 1f) * (height * 0.35f);
					});
				m_treeBrushesByType[(int)ShittyTreeType.Pear].Add(brush);
			}
		}

		private static void CreateOrangeBrushes(Random random)
		{
			m_treeBrushesByType[(int)ShittyTreeType.Orange] = new List<TerrainBrush>();
			int trunk = m_treeTrunksByType[(int)ShittyTreeType.Orange];
			int leaves = m_treeLeavesByType[(int)ShittyTreeType.Orange];
			int[] heights = { 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 14 };
			for (int i = 0; i < 16; i++)
			{
				int height = heights[i];
				int branches = (int)MathUtils.Lerp(10, 20, i / 16f);
				var brush = PlantsManager.CreateTreeBrush(random, trunk, leaves, height, branches, 3,
					(y, _) => {
						float tt = y / (float)height;
						if (tt < 0.35f) return 0f;
						if (tt > 0.9f) return 0.3f * (1f - (tt - 0.9f) / 0.1f);
						return MathUtils.Lerp(0.2f, 0.9f, (tt - 0.35f) / 0.55f);
					},
					(y) => {
						if (y < height * 0.35f || y > height * 0.85f) return 0f;
						return random.Float(0.6f, 1.3f) * (height * 0.45f);
					});
				m_treeBrushesByType[(int)ShittyTreeType.Orange].Add(brush);
			}
		}

		private static void CreateCherryBrushes(Random random)
		{
			m_treeBrushesByType[(int)ShittyTreeType.Cherry] = new List<TerrainBrush>();
			int trunk = m_treeTrunksByType[(int)ShittyTreeType.Cherry];
			int leaves = m_treeLeavesByType[(int)ShittyTreeType.Cherry];
			int[] heights = { 5, 5, 6, 6, 7, 7, 8, 8, 8, 9, 9, 10, 10, 11, 11, 12 };
			for (int i = 0; i < 16; i++)
			{
				int height = heights[i];
				int branches = (int)MathUtils.Lerp(12, 22, i / 16f);
				var brush = PlantsManager.CreateTreeBrush(random, trunk, leaves, height, branches, 3,
					(y, _) => {
						float tt = y / (float)height;
						if (tt < 0.4f) return 0f;
						if (tt > 0.85f) return 0.4f * (1f - (tt - 0.85f) / 0.15f);
						return MathUtils.Lerp(0.15f, 0.8f, (tt - 0.4f) / 0.45f);
					},
					(y) => {
						if (y < height * 0.45f || y > height * 0.8f) return 0f;
						return random.Float(0.5f, 1.1f) * (height * 0.4f);
					});
				m_treeBrushesByType[(int)ShittyTreeType.Cherry].Add(brush);
			}
		}

		private static void CreateBananaBrushes(Random random)
		{
			m_treeBrushesByType[(int)ShittyTreeType.Banana] = new List<TerrainBrush>();
			int trunk = m_treeTrunksByType[(int)ShittyTreeType.Banana];
			int leaves = m_treeLeavesByType[(int)ShittyTreeType.Banana];
			int[] heights = { 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13, 14, 14, 15 };
			for (int i = 0; i < 16; i++)
			{
				int height = heights[i];
				int branches = (int)MathUtils.Lerp(8, 16, i / 16f);
				var brush = PlantsManager.CreateTreeBrush(random, trunk, leaves, height, branches, 2,
					(y, _) => {
						if (y < height * 0.6f) return 0f;
						float tt = (y - (int)(height * 0.6f)) / (height * 0.4f);
						return MathUtils.Lerp(0.1f, 0.9f, tt);
					},
					(y) => {
						if (y < height * 0.7f) return 0f;
						return random.Float(0.8f, 1.5f) * (height * 0.3f);
					});
				m_treeBrushesByType[(int)ShittyTreeType.Banana].Add(brush);
			}
		}

		public static int GetTreeTrunkValue(ShittyTreeType treeType)
		{
			EnsureInitialized();
			return m_treeTrunksByType[(int)treeType];
		}

		public static int GetTreeLeavesValue(ShittyTreeType treeType)
		{
			EnsureInitialized();
			return m_treeLeavesByType[(int)treeType];
		}

		public static ReadOnlyList<TerrainBrush> GetTreeBrushes(ShittyTreeType treeType)
		{
			EnsureInitialized();
			if (m_treeBrushesByType == null || m_treeBrushesByType.Length <= (int)treeType || m_treeBrushesByType[(int)treeType] == null)
			{
				return new ReadOnlyList<TerrainBrush>(new List<TerrainBrush>());
			}
			return new ReadOnlyList<TerrainBrush>(m_treeBrushesByType[(int)treeType]);
		}

		// --- Probabilidades: todo sale de la tabla, no hay switches duplicados ---

		public static float CalculateTreeProbability(ShittyTreeType treeType, int temperature, int humidity, int y)
		{
			SpawnProfile p = Profile(treeType);
			return RangeProb(temperature, p.TempA, p.TempB, p.TempC, p.TempD)
				* RangeProb(humidity, p.HumA, p.HumB, p.HumC, p.HumD)
				* RangeProb(y, 0, 0, p.AltMax, p.AltMax + 12);
		}

		public static float CalculateTreeDensity(ShittyTreeType treeType, int temperature, int humidity, int y)
		{
			// Densidad = que tan bueno es el clima, sin el doble castigo de altitud
			// (la altitud ya esta en Probability). Siempre 0..1.
			SpawnProfile p = Profile(treeType);
			float d = RangeProb(temperature, p.TempA, p.TempB, p.TempC, p.TempD)
				* RangeProb(humidity, p.HumA, p.HumB, p.HumC, p.HumD)
				* p.Density;
			return Math.Clamp(d, 0f, 1f);
		}

		public static float CalculateFruitDensity(ShittyTreeType treeType, int temperature, int humidity, int y)
		{
			// Suave, no escalonado: a mejor clima, mas fruta.
			float prob = CalculateTreeProbability(treeType, temperature, humidity, y);
			SpawnProfile p = Profile(treeType);
			return Math.Clamp((0.15f + 0.8f * prob) * p.FruitMult, 0.05f, 0.95f);
		}

		public static float CalculateFruitTreeProbability(ShittyTreeType treeType, int temperature, int humidity, int y)
			=> CalculateTreeProbability(treeType, temperature, humidity, y);

		// --- Sorteo ---

		// Compat: la firma vieja. Sin huerto (x/z desconocidos) y con UNA sola puerta
		// de densidad. Antes eran dos puertas seguidas y casi nunca salia nada.
		public static ShittyTreeType? GenerateRandomTreeType(Random random, int temperature, int humidity, int y, float densityMultiplier = 1f)
		{
			return PickWeighted(random, temperature, humidity, y, groveBoost: 1f, densityMultiplier: densityMultiplier);
		}

		// Nueva: con posicion, para que el huerto funcione. Usala en el
		// TerrainContentsGenerator cuando ya tengas x,z de la columna.
		public static ShittyTreeType? GenerateRandomTreeType(Random random, int temperature, int humidity, int y, int x, int z, float densityMultiplier = 1f)
		{
			float groveBoost = GroveBoost(x, z);
			return PickWeighted(random, temperature, humidity, y, groveBoost, densityMultiplier);
		}

		private static ShittyTreeType? PickWeighted(Random random, int temperature, int humidity, int y, float groveBoost, float densityMultiplier)
		{
			// 1) Ruleta con peso: cada tipo aporta prob * peso.
			float total = 0f;
			foreach (ShittyTreeType type in Enum.GetValues(typeof(ShittyTreeType)))
			{
				total += CalculateTreeProbability(type, temperature, humidity, y) * Profile(type).Weight;
			}
			if (total <= 0f) return null;

			float roll = random.Float(0f, total);
			ShittyTreeType picked = ShittyTreeType.Apple;
			foreach (ShittyTreeType type in Enum.GetValues(typeof(ShittyTreeType)))
			{
				roll -= CalculateTreeProbability(type, temperature, humidity, y) * Profile(type).Weight;
				if (roll <= 0f) { picked = type; break; }
			}

			// 2) Una sola puerta de densidad (con boost de huerto).
			float density = CalculateTreeDensity(picked, temperature, humidity, y);
			float chance = Math.Clamp(density * groveBoost * densityMultiplier, 0f, 1f);
			if (random.Float(0f, 1f) >= chance) return null;
			return picked;
		}

		// Modo por-columna: llamalo por CADA columna (x,z) del chunk.
		// - Separacion: solo 1 candidato por celda de 5x5, slot 1..3 -> min 3 bloques
		//   entre frutales, nunca se pisan las copas.
		// - Huerto: dentro de la mancha, la densidad se multiplica hasta x2.
		// Devuelve false si en esta columna no va arbol (la mayoria de columnas).
		public static bool TryGenerateTreeAtColumn(Random random, int x, int z, int temperature, int humidity, int y, float densityMultiplier, out ShittyTreeType treeType)
		{
			treeType = default;
			if (!PassesSpacing(x, z)) return false;
			ShittyTreeType? picked = GenerateRandomTreeType(random, temperature, humidity, y, x, z, densityMultiplier);
			if (!picked.HasValue) return false;
			treeType = picked.Value;
			return true;
		}

		private static bool PassesSpacing(int x, int z)
		{
			int cellX = FloorDiv(x, SpacingCell);
			int cellZ = FloorDiv(z, SpacingCell);
			uint h = Hash2(cellX, cellZ);
			// Slot 1..3 (nunca 0 ni 4): asi dos celdas vecinas nunca quedan a < 3.
			int slotX = 1 + (int)(h % 3);
			int slotZ = 1 + (int)((h >> 8) % 3);
			return Mod(x, SpacingCell) == slotX && Mod(z, SpacingCell) == slotZ;
		}

		// --- Huertos: ruido de valor suave 0..1 ---

		private static float GroveBoost(int x, int z)
		{
			float n = GroveNoise(x, z); // 0..1
										// Fuera del huerto 0.4x, centro del huerto 2x, transicion suave.
			float t = SmoothStep(0.5f, 0.8f, n);
			return GroveBoostMin + (GroveBoostMax - GroveBoostMin) * t;
		}

		private static float GroveNoise(int x, int z)
		{
			float fx = x / GroveScale;
			float fz = z / GroveScale;
			int x0 = (int)Math.Floor(fx);
			int z0 = (int)Math.Floor(fz);
			float tx = fx - x0;
			float tz = fz - z0;
			tx = tx * tx * (3f - 2f * tx);
			tz = tz * tz * (3f - 2f * tz);
			float n00 = Hash01(x0, z0);
			float n10 = Hash01(x0 + 1, z0);
			float n01 = Hash01(x0, z0 + 1);
			float n11 = Hash01(x0 + 1, z0 + 1);
			return MathUtils.Lerp(
				MathUtils.Lerp(n00, n10, tx),
				MathUtils.Lerp(n01, n11, tx),
				tz);
		}

		private static float Hash01(int x, int z) => Hash2(x, z) / 4294967295f;

		private static uint Hash2(int x, int z)
		{
			long h = ((long)x * 374761393L) ^ ((long)z * 668265263L);
			return MathUtils.Hash((uint)h);
		}

		private static float SmoothStep(float a, float b, float v)
		{
			if (v <= a) return 0f;
			if (v >= b) return 1f;
			float t = (v - a) / (b - a);
			return t * t * (3f - 2f * t);
		}

		private static int FloorDiv(int v, int d)
		{
			int q = v / d;
			if (v % d != 0 && ((v < 0) != (d < 0))) q--;
			return q;
		}

		private static int Mod(int v, int d)
		{
			int r = v % d;
			return r < 0 ? r + d : r;
		}

		// --- Ayudas para el TerrainContentsGenerator ---

		public static bool IsSuitableGround(int groundContents)
		{
			EnsureInitialized();
			if (m_groundByType == null) return true;
			foreach (int g in m_groundByType)
			{
				if (g >= 0 && g == groundContents) return true;
			}
			// Si no se resolvio pasto/tierra (terreno custom), no bloquear el spawn.
			bool anyResolved = false;
			foreach (int g in m_groundByType) if (g >= 0) anyResolved = true;
			return !anyResolved;
		}

		// true si ya hay un tronco frutal a <= radius (para no pintar encima).
		public static bool IsTooCloseToFruitTree(Terrain terrain, int x, int y, int z, int radius = 3)
		{
			EnsureInitialized();
			for (int dx = -radius; dx <= radius; dx++)
			{
				for (int dz = -radius; dz <= radius; dz++)
				{
					if (dx == 0 && dz == 0) continue;
					if (dx * dx + dz * dz > radius * radius) continue;
					int contents = Terrain.ExtractContents(terrain.GetCellValueFast(x + dx, y, z + dz));
					for (int i = 0; i < m_treeTrunksByType.Length; i++)
					{
						if (contents == m_treeTrunksByType[i]) return true;
					}
				}
			}
			return false;
		}

		private static float RangeProb(float v, float a, float b, float c, float d)
		{
			if (v < a) return 0f;
			if (b <= a) return 1f; // sin rampa de subida
			if (v < b) return (v - a) / (b - a);
			if (v <= c) return 1f;
			if (d <= c) return 0f; // sin rampa de bajada
			if (v <= d) return 1f - (v - c) / (d - c);
			return 0f;
		}

		public static bool IsLeafBlock(int blockContents)
		{
			EnsureInitialized();
			foreach (int leaf in m_treeLeavesByType)
				if (blockContents == leaf) return true;
			return false;
		}

		private static int GetFruitIndexFromType(ShittyTreeType type)
		{
			EnsureInitialized();
			if (m_fruitByType == null || m_fruitByType.Length <= (int)type) return 0;
			return m_fruitByType[(int)type];
		}

		// --- Frutas: un solo calculo de cuantas ---

		private static int GetMaxFruits(ShittyTreeType type, int leafCount, float fruitDensity)
		{
			SpawnProfile p = Profile(type);
			// Escala con la copa pero con tope: un arbol no da 50 frutas.
			int byDensity = (int)Math.Round(MathUtils.Lerp(p.FruitMin, p.FruitMax, Math.Clamp(fruitDensity, 0f, 1f)));
			int byCanopy = (int)Math.Ceiling(leafCount * 0.12f * p.FruitMult);
			return Math.Max(1, Math.Min(byDensity, Math.Max(p.FruitMin, byCanopy)));
		}

		private static void Shuffle<T>(List<T> list, Random random)
		{
			for (int i = 0; i < list.Count; i++)
			{
				int swap = random.Int(i, list.Count - 1);
				T temp = list[i];
				list[i] = list[swap];
				list[swap] = temp;
			}
		}

		// Compat: sin densidad explicita -> densidad media.
		public static void AttachFruitsToTree(SubsystemTerrain subsystemTerrain, int originX, int originY, int originZ, TerrainBrush brush, ShittyTreeType treeType, Random random)
		{
			AttachFruitsToTree(subsystemTerrain, originX, originY, originZ, brush, treeType, random, 0.5f);
		}

		public static void AttachFruitsToTree(SubsystemTerrain subsystemTerrain, int originX, int originY, int originZ, TerrainBrush brush, ShittyTreeType treeType, Random random, float fruitDensity = 0.5f)
		{
			int fruitIndex = GetFruitIndexFromType(treeType);
			if (fruitIndex == 0) return;

			// Solo hojas de borde inferior: debajo hay aire -> la fruta cuelga visible.
			// No frutas a menos de 2 bloques del suelo del arbol (quedarian enterradas).
			List<Point3> leafPositions = new List<Point3>();
			foreach (TerrainBrush.Cell cell in brush.Cells)
			{
				int x = originX + (int)cell.X;
				int y = originY + (int)cell.Y;
				int z = originZ + (int)cell.Z;
				if (y - originY < 2) continue;
				int contents = Terrain.ExtractContents(subsystemTerrain.Terrain.GetCellValueFast(x, y, z));
				if (contents != GetTreeLeavesValue(treeType)) continue;
				int below = Terrain.ExtractContents(subsystemTerrain.Terrain.GetCellValueFast(x, y - 1, z));
				if (below == 0) leafPositions.Add(new Point3(x, y, z));
			}
			if (leafPositions.Count == 0) return;
			Shuffle(leafPositions, random);

			int maxFruits = GetMaxFruits(treeType, leafPositions.Count, fruitDensity);
			int placed = 0;
			foreach (Point3 leaf in leafPositions)
			{
				if (placed >= maxFruits) break;
				// Reparto parejo: si ya pusimos bastantes, baja la prob por hoja.
				float perLeaf = Math.Clamp((float)maxFruits / leafPositions.Count * 1.5f, 0.05f, 0.4f);
				if (random.Float(0f, 1f) >= perLeaf) continue;

				int belowValue = subsystemTerrain.Terrain.GetCellValueFast(leaf.X, leaf.Y - 1, leaf.Z);
				if (Terrain.ExtractContents(belowValue) != 0) continue;

				// Sin frutas pegadas entre si (banana si va en racimo).
				if (treeType != ShittyTreeType.Banana && HasAdjacentFruit(subsystemTerrain, leaf.X, leaf.Y - 1, leaf.Z, fruitIndex)) continue;

				subsystemTerrain.ChangeCell(leaf.X, leaf.Y - 1, leaf.Z, Terrain.MakeBlockValue(fruitIndex), true, null);
				placed++;
			}
		}

		private static bool HasAdjacentFruit(SubsystemTerrain st, int x, int y, int z, int fruitIndex)
		{
			int[] dx = { 1, -1, 0, 0 };
			int[] dz = { 0, 0, 1, -1 };
			for (int i = 0; i < 4; i++)
			{
				if (Terrain.ExtractContents(st.Terrain.GetCellValueFast(x + dx[i], y, z + dz[i])) == fruitIndex) return true;
			}
			return false;
		}

		// Version rapida por chunk. OJO: chunk.Origin.Y es la Z del chunk
		// (Origin es Point2: X = mundo X, Y = mundo Z). No lo "arregles" a .Z.
		// Solo pinta frutas de celdas dentro de este chunk: el llamador debe
		// llamarla por cada chunk que toque el brush si el arbol esta en el borde.
		public static void AttachFruitsToTreeFast(TerrainChunk chunk, int originX, int originY, int originZ, TerrainBrush brush, ShittyTreeType treeType, Random random, float fruitDensity = 0.5f)
		{
			int fruitIndex = GetFruitIndexFromType(treeType);
			if (fruitIndex == 0) return;

			List<Point3> leafPositions = new List<Point3>(); // locales: lx, y, lz
			foreach (TerrainBrush.Cell cell in brush.Cells)
			{
				int x = originX + (int)cell.X;
				int y = originY + (int)cell.Y;
				int z = originZ + (int)cell.Z;
				if (y - originY < 2) continue;
				int lx = x - chunk.Origin.X;
				int lz = z - chunk.Origin.Y; // <- Y = Z, correcto
				if (lx < 0 || lx >= 16 || lz < 0 || lz >= 16) continue;
				int contents = Terrain.ExtractContents(chunk.GetCellValueFast(lx, y, lz));
				if (contents != GetTreeLeavesValue(treeType)) continue;
				int below = Terrain.ExtractContents(chunk.GetCellValueFast(lx, y - 1, lz));
				if (below == 0) leafPositions.Add(new Point3(lx, y, lz));
			}
			if (leafPositions.Count == 0) return;
			Shuffle(leafPositions, random);

			int maxFruits = GetMaxFruits(treeType, leafPositions.Count, fruitDensity);
			int placed = 0;
			foreach (Point3 leaf in leafPositions)
			{
				if (placed >= maxFruits) break;
				float perLeaf = Math.Clamp((float)maxFruits / leafPositions.Count * 1.5f, 0.05f, 0.4f);
				if (random.Float(0f, 1f) >= perLeaf) continue;
				if (Terrain.ExtractContents(chunk.GetCellValueFast(leaf.X, leaf.Y - 1, leaf.Z)) != 0) continue;
				if (treeType != ShittyTreeType.Banana && HasAdjacentFruit(chunk, leaf.X, leaf.Y - 1, leaf.Z, fruitIndex)) continue;
				chunk.SetCellValueFast(leaf.X, leaf.Y - 1, leaf.Z, Terrain.MakeBlockValue(fruitIndex));
				placed++;
			}
		}

		private static bool HasAdjacentFruit(TerrainChunk chunk, int lx, int y, int lz, int fruitIndex)
		{
			int[] dx = { 1, -1, 0, 0 };
			int[] dz = { 0, 0, 1, -1 };
			for (int i = 0; i < 4; i++)
			{
				int nx = lx + dx[i], nz = lz + dz[i];
				if (nx < 0 || nx >= 16 || nz < 0 || nz >= 16) continue;
				if (Terrain.ExtractContents(chunk.GetCellValueFast(nx, y, nz)) == fruitIndex) return true;
			}
			return false;
		}

		public static void TryRegenerateFruit(SubsystemTerrain subsystemTerrain, int leafX, int leafY, int leafZ, Random random)
		{
			EnsureInitialized();
			int leafContents = Terrain.ExtractContents(subsystemTerrain.Terrain.GetCellValueFast(leafX, leafY, leafZ));
			ShittyTreeType? treeType = GetTreeTypeFromLeaf(leafContents);
			if (!treeType.HasValue) return;
			int fruitIndex = GetFruitIndexFromType(treeType.Value);
			if (fruitIndex == 0) return;
			if (Terrain.ExtractContents(subsystemTerrain.Terrain.GetCellValueFast(leafX, leafY - 1, leafZ)) != 0) return;

			int seasonalTemperature = subsystemTerrain.Terrain.GetSeasonalTemperature(leafX, leafZ);
			int seasonalHumidity = subsystemTerrain.Terrain.GetSeasonalHumidity(leafX, leafZ);
			// Antes: 0.02 * prob (casi nunca). Ahora: segun densidad de fruta del clima.
			float probability = 0.03f * CalculateFruitDensity(treeType.Value, seasonalTemperature, seasonalHumidity, leafY);
			if (random.Float(0f, 1f) < probability)
			{
				subsystemTerrain.ChangeCell(leafX, leafY - 1, leafZ, Terrain.MakeBlockValue(fruitIndex), true, null);
			}
		}

		private static ShittyTreeType? GetTreeTypeFromLeaf(int leafContents)
		{
			EnsureInitialized();
			for (int i = 0; i < m_treeLeavesByType.Length; i++)
			{
				if (m_treeLeavesByType[i] == leafContents)
					return (ShittyTreeType)i;
			}
			return null;
		}
	}
}
