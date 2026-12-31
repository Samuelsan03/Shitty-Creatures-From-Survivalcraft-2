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

		// --- Brushes: forma real por especie (solo estructura) ---
		// Antes los 5 salian de PlantsManager.CreateTreeBrush (el roble generico):
		// tronco recto hasta arriba, ramas casi horizontales saliendo del tronco
		// a cualquier altura y hojas por probabilidad segun Y. Solo cambiaban
		// altura y rangos, por eso todos se veian igual y el banano era un arbol.
		//
		// Ahora cada uno tiene su arquitectura real, traducida a bloques:
		// - Apple: tronco corto, sin lider central, 3-5 ramas madre abiertas
		//   (48-62 grados desde la vertical) que se arquean en la punta.
		//   Copa ancha y redondeada, casi tan ancha como alta, centro abierto.
		// - Pear: lider central fuerte y ramas en pisos con angulo estrecho
		//   (40 -> 26 grados), cada piso mas corto que el de abajo. Copa
		//   piramidal/oval, alta y angosta; de grande se redondea un poco.
		// - Orange: horquilla muy baja, sin lider dominante y mucha
		//   ramificacion corta. Copa densa, redonda/aplastada, con falda:
		//   las hojas bajan hasta y=1 y tapan el tronco.
		// - Cherry: lider central fuerte y ramas en verticilos (3 a la misma
		//   altura, girando en cada piso). Piramidal de joven, mas redondo
		//   de grande. Es el mas alto de los cinco.
		// - Banana: no es arbol. Sin ramas: pseudotallo y 9-10 hojas enormes
		//   solo en la punta, en espiral (angulo aureo), las jovenes paradas
		//   y las viejas arqueadas hacia abajo. A veces un hijo al pie.
		//
		// Como se construye: ramas recursivas (madre -> secundarias) y hojas
		// en racimos en las puntas/parte externa + relleno de un perfil de
		// copa (radio segun la altura, distinto por especie). El relleno solo
		// crece pegado a madera u hoja, asi no quedan hojas flotantes, y el
		// interior va hueco: la hoja real va en la cascara de la copa (en el
		// naranjo esa cascara es cerrada y densa). height es la escala:
		// manzano y naranjo no llegan a height porque son mas anchos que
		// altos; pera y cerezo si. Las alturas tambien se reordenaron a
		// proporcion real (antes el cerezo era el mas bajo de todos).

		private enum CanopyMode
		{
			OpenScaffold,   // manzano: ramas madre desde una horquilla, sin lider
			TieredLeader,   // peral: lider + pisos de ramas
			WhorledLeader,  // cerezo: lider + verticilos
			ForkingDense    // naranjo: horquilla baja, muchos lideres cortos
		}

		private struct ShapeProfile
		{
			public CanopyMode Mode;
			public float Radius;        // radio maximo de la copa
			public float CanopyBottom;  // donde empieza la copa, en fraccion de height
			public float CanopyTop;     // donde termina, en fraccion de height
			public float RadiusBottom;  // radio abajo, como fraccion de Radius
			public float RadiusTop;     // radio arriba, como fraccion de Radius
			public float Density;       // que tan cerrada es la cascara de hojas
			public float HollowRadius;  // interior hueco, como fraccion del radio
			public float HollowFactor;  // probabilidad de hoja en ese interior
			public float ClusterRadius; // racimo de hojas en cada punta de rama
			public int BranchDepth;     // 1 = madre + secundarias, 2 = un nivel mas
			public float ForkAngle;     // cuanto se abren las secundarias (grados)
			public float ChildUp;       // cuanto se enderezan las secundarias
			public float Droop;         // cuanto se arquea la punta hacia abajo
			public bool ForkThree;      // a veces horquilla en 3 (naranjo)

			// Por brush, no por especie: asimetria y tope de las ramas.
			public float CenterX;
			public float CenterZ;
			public float Phase;
			public float MaxBranchY;
		}

		private struct LeafPoint
		{
			public Vector3 Pos;
			public float Radius;
		}

		private sealed class TreeBuilder
		{
			public TerrainBrush Brush;
			public Random Random;
			public int Trunk;
			public int Leaves;
			public int Height;
			public ShapeProfile Shape;
			public List<LeafPoint> LeafPoints = new List<LeafPoint>();
		}

		private static void CreateAppleBrushes(Random random)
		{
			CreateFruitBrushes(random, ShittyTreeType.Apple,
				new int[] { 5, 5, 6, 6, 7, 7, 7, 8, 8, 8, 9, 9, 10, 10, 11, 11 },
				(height, maturity) => new ShapeProfile
				{
					Mode = CanopyMode.OpenScaffold,
					Radius = Math.Min(4.8f, 0.43f * height),
					CanopyBottom = 0.30f,
					CanopyTop = 0.98f,
					RadiusBottom = 0.72f,
					RadiusTop = 0.50f,
					Density = 0.78f,
					HollowRadius = 0.5f,
					HollowFactor = 0.25f,
					ClusterRadius = 1.35f,
					BranchDepth = 2,
					ForkAngle = 36f,
					ChildUp = 0.10f,
					Droop = 0.14f
				});
		}

		private static void CreatePearBrushes(Random random)
		{
			CreateFruitBrushes(random, ShittyTreeType.Pear,
				new int[] { 6, 6, 7, 7, 8, 8, 8, 9, 9, 10, 10, 10, 11, 11, 12, 12 },
				(height, maturity) => new ShapeProfile
				{
					Mode = CanopyMode.TieredLeader,
					Radius = Math.Min(3.8f, 0.32f * height),
					CanopyBottom = 0.30f,
					CanopyTop = 1.0f,
					RadiusBottom = 0.60f,
					RadiusTop = MathUtils.Lerp(0.12f, 0.28f, maturity),
					Density = 0.82f,
					HollowRadius = 0.45f,
					HollowFactor = 0.35f,
					ClusterRadius = 1.3f,
					BranchDepth = 1,
					ForkAngle = 24f,
					ChildUp = 0.22f,
					Droop = 0.02f
				});
		}

		private static void CreateOrangeBrushes(Random random)
		{
			CreateFruitBrushes(random, ShittyTreeType.Orange,
				new int[] { 5, 5, 5, 6, 6, 6, 7, 7, 7, 8, 8, 8, 9, 9, 10, 10 },
				(height, maturity) => new ShapeProfile
				{
					Mode = CanopyMode.ForkingDense,
					Radius = Math.Min(4.2f, 0.45f * height),
					CanopyBottom = 0.10f,
					CanopyTop = 0.96f,
					RadiusBottom = 0.55f,
					RadiusTop = 0.42f,
					Density = 0.90f,
					HollowRadius = 0.5f,
					HollowFactor = 0.3f,
					ClusterRadius = 1.25f,
					BranchDepth = 2,
					ForkAngle = 40f,
					ChildUp = 0.06f,
					Droop = 0.11f,
					ForkThree = true
				});
		}

		private static void CreateCherryBrushes(Random random)
		{
			CreateFruitBrushes(random, ShittyTreeType.Cherry,
				new int[] { 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13, 14, 15 },
				(height, maturity) => new ShapeProfile
				{
					Mode = CanopyMode.WhorledLeader,
					Radius = Math.Min(4.6f, 0.35f * height),
					CanopyBottom = 0.32f,
					CanopyTop = 1.0f,
					RadiusBottom = 0.68f,
					RadiusTop = MathUtils.Lerp(0.22f, 0.34f, maturity),
					Density = 0.74f,
					HollowRadius = 0.45f,
					HollowFactor = 0.3f,
					ClusterRadius = 1.3f,
					BranchDepth = 1,
					ForkAngle = 32f,
					ChildUp = 0.12f,
					Droop = 0.05f
				});
		}

		private static void CreateFruitBrushes(Random random, ShittyTreeType type,
			int[] heights, Func<int, float, ShapeProfile> profileFor)
		{
			m_treeBrushesByType[(int)type] = new List<TerrainBrush>();
			int trunk = m_treeTrunksByType[(int)type];
			int leaves = m_treeLeavesByType[(int)type];
			for (int i = 0; i < heights.Length; i++)
			{
				int height = heights[i];
				float maturity = i / (float)(heights.Length - 1);
				var brush = CreateFruitTreeBrush(random, trunk, leaves, height,
					profileFor(height, maturity), maturity);
				m_treeBrushesByType[(int)type].Add(brush);
			}
		}

		private static TerrainBrush CreateFruitTreeBrush(Random random, int trunk,
			int leaves, int height, ShapeProfile shape, float maturity)
		{
			// Asimetria por brush: sin esto la copa es un cono/esfera perfecta.
			shape.CenterX = random.Float(-0.4f, 0.4f);
			shape.CenterZ = random.Float(-0.4f, 0.4f);
			shape.Phase = random.Float(0f, 6.2831855f);
			// En arboles chicos la misma densidad deja la copa pelada.
			shape.Density = Math.Clamp(
				shape.Density + Math.Max(0, 8 - height) * 0.02f, 0f, 0.96f);
			bool hasLeader = shape.Mode == CanopyMode.TieredLeader
				|| shape.Mode == CanopyMode.WhorledLeader;
			shape.MaxBranchY = shape.CanopyTop * height - (hasLeader ? 1.3f : 0.6f);

			var builder = new TreeBuilder
			{
				Brush = new TerrainBrush(),
				Random = random,
				Trunk = trunk,
				Leaves = leaves,
				Height = height,
				Shape = shape
			};

			if (shape.Mode == CanopyMode.OpenScaffold)
			{
				// Tronco corto y ramas madre en espiral, sin lider: el centro
				// de la copa queda abierto y las de abajo son las mas abiertas.
				int forkY = Math.Max(2, (int)MathF.Round(height * 0.28f));
				builder.Brush.AddRay(0, -1, 0, 0, forkY, 0, 1, 1, 1, trunk);
				int scaffolds = height < 7 ? 3 : (maturity > 0.75f ? 5 : 4);
				float baseAzimuth = random.Float(0f, 6.2831855f);
				for (int i = 0; i < scaffolds; i++)
				{
					float t = scaffolds > 1 ? i / (float)(scaffolds - 1) : 0f;
					float angle = MathUtils.Lerp(62f, 48f, t) + random.Float(-4f, 4f);
					float startY = forkY + i * 0.4f;
					float azimuth = baseAzimuth + i * 6.2831855f / scaffolds
						+ random.Float(-0.2f, 0.2f);
					float reach = shape.Radius * random.Float(0.72f, 0.86f);
					GrowBranch(builder, new Vector3(0f, startY, 0f),
						DirFromAngles(azimuth, angle),
						BranchLength(shape, reach, angle, startY), 0);
				}
			}
			else if (shape.Mode == CanopyMode.ForkingDense)
			{
				// Horquilla casi en el suelo y 5 lideres cortos que se siguen
				// bifurcando: por eso la copa es una bola cerrada con falda.
				int forkY = Math.Max(1, (int)MathF.Round(height * 0.18f));
				builder.Brush.AddRay(0, -1, 0, 0, forkY, 0, 1, 1, 1, trunk);
				float baseAzimuth = random.Float(0f, 6.2831855f);
				for (int i = 0; i < 5; i++)
				{
					float angle = random.Float(32f, 56f);
					float startY = forkY + (i % 2) * 0.5f;
					float azimuth = baseAzimuth + i * 6.2831855f / 5f
						+ random.Float(-0.2f, 0.2f);
					float reach = shape.Radius * random.Float(0.68f, 0.82f);
					GrowBranch(builder, new Vector3(0f, startY, 0f),
						DirFromAngles(azimuth, angle),
						BranchLength(shape, reach, angle, startY), 0);
				}
				builder.LeafPoints.Add(new LeafPoint
				{
					Pos = new Vector3(0f, height * 0.8f, 0f),
					Radius = shape.ClusterRadius
				});
			}
			else
			{
				// Peral y cerezo: lider recto hasta arriba. La diferencia esta
				// en los pisos: peral = pisos alternos 3/2, angulo estrecho y
				// ramas que se acortan rapido (piramide); cerezo = verticilos
				// de 3 a la misma altura, mas abiertos abajo (oval).
				builder.Brush.AddRay(0, -1, 0, 0, height - 1, 0, 1, 1, 1, trunk);
				builder.LeafPoints.Add(new LeafPoint
				{
					Pos = new Vector3(0f, height - 0.6f, 0f),
					Radius = 1.0f
				});
				bool cherry = shape.Mode == CanopyMode.WhorledLeader;
				int tiers = Math.Clamp(height / 3, 3, 5);
				for (int tier = 0; tier < tiers; tier++)
				{
					float t = tiers > 1 ? tier / (float)(tiers - 1) : 0f;
					float startY = height * (cherry
						? MathUtils.Lerp(0.38f, 0.80f, t)
						: MathUtils.Lerp(0.34f, 0.78f, t));
					float angle = cherry
						? MathUtils.Lerp(57f, 35f, t) + maturity * 8f * (1f - t)
						: MathUtils.Lerp(40f, 26f, t);
					int count = cherry ? 3 : (tier % 2 == 0 ? 3 : 2);
					float reachFactor = cherry ? 1f - 0.48f * t : 1f - 0.58f * t;
					for (int j = 0; j < count; j++)
					{
						float azimuth = (cherry ? tier * 0.9f : tier * 2.4f)
							+ j * 6.2831855f / count + random.Float(-0.15f, 0.15f);
						float branchAngle = angle + random.Float(-4f, 4f);
						float reach = shape.Radius * reachFactor
							* random.Float(0.8f, 0.95f);
						GrowBranch(builder, new Vector3(0f, startY, 0f),
							DirFromAngles(azimuth, branchAngle),
							BranchLength(shape, reach, branchAngle, startY), 0);
					}
				}
			}

			FillCanopy(builder);
			if (hasLeader)
			{
				// La punta del lider termina en hoja, no en madera pelada.
				builder.Brush.AddCell(0, height, 0, leaves);
			}
			builder.Brush.Compile();
			return builder.Brush;
		}

		// Direccion desde azimut y angulo contra la vertical (0 = para arriba).
		private static Vector3 DirFromAngles(float azimuth, float angleFromVertical)
		{
			float a = MathUtils.DegToRad(angleFromVertical);
			return new Vector3(
				MathF.Sin(a) * MathF.Cos(azimuth),
				MathF.Cos(a),
				MathF.Sin(a) * MathF.Sin(azimuth));
		}

		// Largo de la rama madre para que la punta (madre + secundarias)
		// llegue al alcance horizontal pedido sin pasarse del tope de copa.
		private static float BranchLength(ShapeProfile shape, float reach,
			float angleFromVertical, float startY)
		{
			float a = MathUtils.DegToRad(angleFromVertical);
			float byReach = reach / Math.Max(0.2f, MathF.Sin(a));
			float byHeight = (shape.MaxBranchY - startY)
				/ Math.Max(0.35f, MathF.Cos(a));
			float path = Math.Min(byReach, Math.Max(1f, byHeight));
			float factor = 0f;
			for (int d = 0; d <= shape.BranchDepth; d++)
				factor += MathF.Pow(0.59f, d);
			return path / factor;
		}

		private static void GrowBranch(TreeBuilder builder, Vector3 start,
			Vector3 dir, float length, int depth)
		{
			ShapeProfile shape = builder.Shape;
			Random random = builder.Random;
			Vector3 pos = start;
			dir = Vector3.Normalize(dir);
			// El arqueo va en la punta, no en toda la rama: si no, la rama
			// madre del manzano termina apuntando al suelo.
			float droop = shape.Droop * (depth >= shape.BranchDepth ? 1f : 0.35f);
			for (int segment = 0; segment < 2; segment++)
			{
				Vector3 next = pos + dir * (length * 0.5f);
				float nextY = Math.Min(next.Y, shape.MaxBranchY);
				float nextX = next.X;
				float nextZ = next.Z;
				float horizontal = MathF.Sqrt(nextX * nextX + nextZ * nextZ);
				float maxRadius = shape.Radius * 1.02f;
				if (horizontal > maxRadius)
				{
					nextX *= maxRadius / horizontal;
					nextZ *= maxRadius / horizontal;
				}
				next = new Vector3(nextX, nextY, nextZ);
				AddWoodRay(builder, pos, next);
				pos = next;
				dir = Vector3.Normalize(new Vector3(
					dir.X + random.Float(-0.07f, 0.07f),
					dir.Y - droop,
					dir.Z + random.Float(-0.07f, 0.07f)));
			}

			// Hojas en la parte externa de la rama, no solo en la punta:
			// si no, peral y cerezo quedan con la copa cargada arriba.
			if (depth >= 1)
			{
				builder.LeafPoints.Add(new LeafPoint
				{
					Pos = pos,
					Radius = shape.ClusterRadius * 0.8f
				});
			}
			if (depth >= shape.BranchDepth)
			{
				builder.LeafPoints.Add(new LeafPoint
				{
					Pos = pos,
					Radius = shape.ClusterRadius
				});
				return;
			}

			int children = shape.ForkThree && random.Bool(0.3f) ? 3 : 2;
			for (int i = 0; i < children; i++)
			{
				float spread = MathUtils.DegToRad(shape.ForkAngle)
					* (i - (children - 1) / 2f) * random.Float(0.8f, 1.2f);
				Vector3 childDir = Vector3.Transform(dir,
					Matrix.CreateRotationY(spread));
				childDir = Vector3.Normalize(new Vector3(
					childDir.X, childDir.Y + shape.ChildUp, childDir.Z));
				GrowBranch(builder, pos, childDir,
					length * random.Float(0.52f, 0.66f), depth + 1);
			}
		}

		private static void AddWoodRay(TreeBuilder builder, Vector3 from, Vector3 to)
		{
			// Cara cortada segun el eje dominante, igual que CreateTreeBrush,
			// para que la rama se vea acostada y no como tronco vertical.
			Vector3 d = to - from;
			float ax = MathF.Abs(d.X);
			float ay = MathF.Abs(d.Y);
			float az = MathF.Abs(d.Z);
			int cutFace = 0;
			if (ax >= ay && ax >= az) cutFace = 1;
			else if (ay >= az) cutFace = 4;
			int trunk = builder.Trunk;
			// AddRay recibe TerrainBrush.Brush, no un delegado: Brush tiene
			// conversion implicita desde int y desde Func<int?, int?>, pero
			// un delegate suelto no convierte. Primero a una variable Func
			// tipada, igual que el handler de CountNonDiagonalNeighbors en
			// PlantsManager.CreateTreeBrush, y recien ahi pasa a AddRay.
			Func<int?, int?> handler = delegate (int? v)
			{
				if (v == null)
				{
					return new int?(Terrain.MakeBlockValue(
						trunk, 0, WoodBlock.SetCutFace(0, cutFace)));
				}
				return null;
			};
			builder.Brush.AddRay(
				(int)MathF.Round(from.X), (int)MathF.Round(from.Y),
				(int)MathF.Round(from.Z),
				(int)MathF.Round(to.X), (int)MathF.Round(to.Y),
				(int)MathF.Round(to.Z),
				1, 1, 1, handler);
		}

		// Radio de la copa a una altura t (0 = abajo, 1 = arriba), con un
		// ruido angular para que el contorno no sea un circulo perfecto.
		private static float CanopyRadiusAt(ShapeProfile shape, int x, int z, float t)
		{
			float factor = t < 0.45f
				? MathUtils.Lerp(shape.RadiusBottom, 1f, t / 0.45f)
				: MathUtils.Lerp(1f, shape.RadiusTop, (t - 0.45f) / 0.55f);
			float noise = 1f + 0.08f * MathF.Sin(
				3f * MathF.Atan2(z - shape.CenterZ, x - shape.CenterX)
				+ shape.Phase);
			return shape.Radius * factor * noise;
		}

		private static bool InsideCanopy(TreeBuilder builder, int x, int y, int z,
			float slack)
		{
			ShapeProfile shape = builder.Shape;
			float bottom = shape.CanopyBottom * builder.Height;
			float span = Math.Max(1f,
				(shape.CanopyTop - shape.CanopyBottom) * builder.Height);
			float t = (y - bottom) / span;
			if (t < -0.08f || t > 1.08f) return false;
			float radius = CanopyRadiusAt(shape, x, z,
				Math.Clamp(t, 0f, 1f)) + slack;
			float dx = x - shape.CenterX;
			float dz = z - shape.CenterZ;
			return dx * dx + dz * dz <= radius * radius;
		}

		private static void FillCanopy(TreeBuilder builder)
		{
			ShapeProfile shape = builder.Shape;
			Random random = builder.Random;
			TerrainBrush brush = builder.Brush;

			// 1) Racimos en las puntas de rama, recortados por el perfil.
			foreach (LeafPoint point in builder.LeafPoints)
			{
				int r = (int)MathF.Ceiling(point.Radius);
				int cx = (int)MathF.Round(point.Pos.X);
				int cy = (int)MathF.Round(point.Pos.Y);
				int cz = (int)MathF.Round(point.Pos.Z);
				for (int x = cx - r; x <= cx + r; x++)
					for (int y = cy - r; y <= cy + r; y++)
						for (int z = cz - r; z <= cz + r; z++)
						{
							if (y < 1 || brush.GetValue(x, y, z) != null) continue;
							float dx = x - point.Pos.X;
							float dy = (y - point.Pos.Y) * 1.3f;
							float dz = z - point.Pos.Z;
							if (dx * dx + dy * dy + dz * dz
								> point.Radius * point.Radius) continue;
							if (!InsideCanopy(builder, x, y, z, 0.7f)) continue;
							if (random.Float(0f, 1f) < shape.Density)
								brush.AddCell(x, y, z, builder.Leaves);
						}
			}

			// 2) Relleno del perfil, en rondas y solo pegado a madera/hoja.
			int bound = (int)MathF.Ceiling(shape.Radius) + 2;
			int bottomY = Math.Max(1,
				(int)MathF.Floor(shape.CanopyBottom * builder.Height));
			int topY = (int)MathF.Ceiling(shape.CanopyTop * builder.Height);
			float bottom = shape.CanopyBottom * builder.Height;
			float span = Math.Max(1f,
				(shape.CanopyTop - shape.CanopyBottom) * builder.Height);
			for (int round = 0; round < 3; round++)
			{
				var add = new List<Point3>();
				for (int x = -bound; x <= bound; x++)
					for (int y = bottomY; y <= topY; y++)
						for (int z = -bound; z <= bound; z++)
						{
							if (brush.GetValue(x, y, z) != null) continue;
							float t = (y - bottom) / span;
							if (t < 0f || t > 1f) continue;
							float radius = CanopyRadiusAt(shape, x, z, t);
							float dx = x - shape.CenterX;
							float dz = z - shape.CenterZ;
							float horizontal = MathF.Sqrt(dx * dx + dz * dz);
							if (horizontal > radius) continue;
							if (!HasNeighbor(brush, x, y, z)) continue;
							float ratio = horizontal / radius;
							float probability = shape.Density
								* (1.02f - 0.5f * ratio * ratio);
							if (horizontal < shape.HollowRadius * radius)
								probability *= shape.HollowFactor;
							if (random.Float(0f, 1f) < probability)
								add.Add(new Point3(x, y, z));
						}
				foreach (Point3 p in add)
					brush.AddCell(p.X, p.Y, p.Z, builder.Leaves);
			}
		}

		private static bool HasNeighbor(TerrainBrush brush, int x, int y, int z)
		{
			return brush.GetValue(x + 1, y, z) != null
				|| brush.GetValue(x - 1, y, z) != null
				|| brush.GetValue(x, y + 1, z) != null
				|| brush.GetValue(x, y - 1, z) != null
				|| brush.GetValue(x, y, z + 1) != null
				|| brush.GetValue(x, y, z - 1) != null;
		}

		private static void CreateBananaBrushes(Random random)
		{
			m_treeBrushesByType[(int)ShittyTreeType.Banana] =
				new List<TerrainBrush>();
			int trunk = m_treeTrunksByType[(int)ShittyTreeType.Banana];
			int leaves = m_treeLeavesByType[(int)ShittyTreeType.Banana];
			// height = pseudotallo, no altura total: la corona suma ~2 mas.
			int[] heights = { 4, 4, 5, 5, 5, 6, 6, 6, 7, 7, 7, 8, 8, 8, 9, 9 };
			for (int i = 0; i < heights.Length; i++)
			{
				m_treeBrushesByType[(int)ShittyTreeType.Banana].Add(
					CreateBananaBrush(random, trunk, leaves, heights[i]));
			}
		}

		private static TerrainBrush CreateBananaBrush(Random random, int trunk,
			int leaves, int height)
		{
			var brush = new TerrainBrush();
			// Pseudotallo: una sola columna, sin una sola rama.
			brush.AddRay(0, -1, 0, 0, height, 0, 1, 1, 1, trunk);

			// 9-10 hojas vivas, en espiral de angulo aureo desde la punta.
			// age 0 = hoja joven, parada; age 1 = hoja vieja, arqueada.
			// Cada hoja es un arco: sale hacia arriba y se dobla hacia abajo.
			int fronds = height >= 7 ? 10 : 9;
			float baseAzimuth = random.Float(0f, 6.2831855f);
			for (int i = 0; i < fronds; i++)
			{
				float age = i / (float)(fronds - 1);
				float azimuth = baseAzimuth + i * 2.39996f;
				float length = (1.6f + 0.32f * height)
					* (0.65f + 0.5f * MathF.Sin(
						MathF.PI * (0.15f + 0.7f * age)));
				float angle = MathUtils.DegToRad(12f + 62f * age);
				Vector3 pos = new Vector3(0f, height, 0f);
				int prevX = 0;
				int prevY = height;
				int prevZ = 0;
				float travelled = 0f;
				while (travelled < length)
				{
					Vector3 dir = new Vector3(
						MathF.Sin(angle) * MathF.Cos(azimuth),
						MathF.Cos(angle),
						MathF.Sin(angle) * MathF.Sin(azimuth));
					pos = pos + dir * 0.5f;
					travelled += 0.5f;
					angle += MathUtils.DegToRad(6f + 13f * age);
					int x = (int)MathF.Round(pos.X);
					int y = (int)MathF.Round(pos.Y);
					int z = (int)MathF.Round(pos.Z);
					AddLeafCellConnected(brush, x, y, z, leaves,
						ref prevX, ref prevY, ref prevZ);
					// Ancho de la lamina, solo en el tramo medio de la hoja.
					float along = travelled / length;
					if (along > 0.35f && along < 0.8f && random.Bool(0.25f))
					{
						int sideX = (int)MathF.Round(-MathF.Sin(azimuth));
						int sideZ = (int)MathF.Round(MathF.Cos(azimuth));
						if (sideX != 0 || sideZ != 0)
							AddLeafCell(brush, x + sideX, y, z + sideZ, leaves);
					}
				}
			}

			// Hoja nueva enrollada, parada en el centro de la corona.
			AddLeafCell(brush, 0, height + 1, 0, leaves);
			AddLeafCell(brush, 0, height + 2, 0, leaves);

			// Hijo al pie: el banano crece en mata, no como tronco unico.
			if (height >= 6 && random.Bool(0.6f))
			{
				float azimuth = random.Float(0f, 6.2831855f);
				// Pegado cardinal al pseudotallo, no en diagonal.
				int pupX = 0;
				int pupZ = 0;
				if (MathF.Abs(MathF.Cos(azimuth)) > MathF.Abs(MathF.Sin(azimuth)))
					pupX = Math.Sign(MathF.Cos(azimuth));
				else
					pupZ = Math.Sign(MathF.Sin(azimuth));
				int pupHeight = Math.Max(2, height / 3);
				brush.AddRay(pupX, -1, pupZ, pupX, pupHeight, pupZ,
					1, 1, 1, trunk);
				for (int i = 0; i < 3; i++)
				{
					float frondAzimuth = azimuth + i * 2.1f;
					float angle = MathUtils.DegToRad(35f + 15f * i);
					Vector3 pos = new Vector3(pupX, pupHeight, pupZ);
					int prevX = pupX;
					int prevY = pupHeight;
					int prevZ = pupZ;
					for (int step = 0; step < 3; step++)
					{
						Vector3 dir = new Vector3(
							MathF.Sin(angle) * MathF.Cos(frondAzimuth),
							MathF.Cos(angle),
							MathF.Sin(angle) * MathF.Sin(frondAzimuth));
						pos = pos + dir * 0.5f;
						angle += MathUtils.DegToRad(18f);
						AddLeafCellConnected(brush,
							(int)MathF.Round(pos.X),
							(int)MathF.Round(pos.Y),
							(int)MathF.Round(pos.Z), leaves,
							ref prevX, ref prevY, ref prevZ);
					}
				}
			}

			brush.Compile();
			return brush;
		}

		private static void AddLeafCell(TerrainBrush brush, int x, int y, int z,
			int leaves)
		{
			if (y >= 1 && brush.GetValue(x, y, z) == null)
				brush.AddCell(x, y, z, leaves);
		}

		// Igual, pero sin saltos en diagonal: si la hoja avanza de una celda
		// a otra tocandose solo en la esquina, pone la celda puente. Asi la
		// hoja queda conectada al pseudotallo celda a celda.
		private static void AddLeafCellConnected(TerrainBrush brush,
			int x, int y, int z, int leaves,
			ref int prevX, ref int prevY, ref int prevZ)
		{
			while (Math.Abs(x - prevX) + Math.Abs(y - prevY)
				+ Math.Abs(z - prevZ) > 1)
			{
				if (x != prevX) prevX += Math.Sign(x - prevX);
				else if (y != prevY) prevY += Math.Sign(y - prevY);
				else prevZ += Math.Sign(z - prevZ);
				AddLeafCell(brush, prevX, prevY, prevZ, leaves);
			}
			AddLeafCell(brush, x, y, z, leaves);
			prevX = x;
			prevY = y;
			prevZ = z;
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
