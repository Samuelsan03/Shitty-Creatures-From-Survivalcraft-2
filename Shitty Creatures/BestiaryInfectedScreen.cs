using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Engine;
using Engine.Graphics;
using TemplatesDatabase;

namespace Game
{
	public class BestiaryInfectedScreen : Screen
	{
		private static readonly HashSet<string> s_bossTemplates = new HashSet<string>
		{
			"Tank1", "Tank2", "Tank3",
			"TankGhost1", "TankGhost2", "TankGhost3",
			"MachineGunInfected", "FlyingInfectedBoss",
			"FrozenTank", "FrozenTankGhost"
		};

		private static readonly HashSet<string> s_flyingTemplates = new HashSet<string>
		{
			"InfectedFly1", "InfectedFly2", "InfectedFly3",
			"InfectedBird", "FlyingInfectedBoss"
		};

		private static readonly HashSet<string> s_banditTemplates = new HashSet<string>
		{
			"Bandit1", "Bandit2", "Bandit3", "Bandit4", "Bandit5",
			"Bandit6", "Bandit8", "Bandit9", "Bandit10",
			"Bandit13", "Bandit14", "Bandit15", "Bandit16"
		};

		private ListPanelWidget m_creaturesList;
		private LabelWidget m_countWidget;
		private LabelWidget m_titleWidget; // AÑADIDO: Variable para el título superior
		private ButtonWidget m_backButton;
		private ButtonWidget m_filterAllButton;
		private ButtonWidget m_filterInfectedButton;
		private ButtonWidget m_filterBanditButton;
		private LabelWidget m_hintWidget;
		private List<BestiaryCreatureInfo> m_allItems = new List<BestiaryCreatureInfo>();
		private BestiaryCreatureCategory? m_filter;
		private ButtonWidget m_difficultyPrevButton;
		private ButtonWidget m_difficultyNextButton;
		private LabelWidget m_difficultyLabel;
		private ButtonWidget m_threatHelpButton;
		public static DifficultyMode s_selectedDifficulty = DifficultyMode.Normal;
		private bool m_difficultyInitialized;

		public static string GetDifficultyName(DifficultyMode mode)
		{
			return LanguageControl.Get(
					"ContentWidgets", "GreenNightDifficulty",
					"Difficulties", ((int)mode).ToString());
		}

		public static void GetEffectiveStats(BestiaryCreatureInfo info, DifficultyMode mode, out float resilience, out float attack, out float speed)
		{
			string templateName = info.EntityValuesDictionary?.DatabaseObject?.Name ?? "";
			GetDifficultyFactors(templateName, mode, out float resilienceFactor, out float damageMult, out float speedMult);
			resilience = info.AttackResilience * resilienceFactor;
			attack = info.AttackPower * damageMult;
			speed = info.MovementSpeed * speedMult;
		}

		private void UpdateDifficultyLabel()
		{
			if (m_difficultyLabel != null)
			{
				m_difficultyLabel.Text = GetDifficultyName(s_selectedDifficulty);
			}
		}

		public static readonly Dictionary<string, BestiaryCreatureCategory> s_templateCategories
				= new Dictionary<string, BestiaryCreatureCategory>();

		public BestiaryInfectedScreen()
		{
			XElement node = ContentManager.Get<XElement>("Screens/BestiaryInfectedScreen");
			LoadContents(this, node);

			m_creaturesList = Children.Find<ListPanelWidget>("CreaturesList", true);
			m_countWidget = Children.Find<LabelWidget>("Count", true);
			m_titleWidget = Children.Find<LabelWidget>("TopBar.Label", true); // AÑADIDO: Buscar el título
			m_backButton = Children.Find<ButtonWidget>("TopBar.Back", true);
			m_filterAllButton = Children.Find<ButtonWidget>("FilterAll", true);
			m_filterInfectedButton = Children.Find<ButtonWidget>("FilterInfected", true);
			m_filterBanditButton = Children.Find<ButtonWidget>("FilterBandit", true);
			m_hintWidget = Children.Find<LabelWidget>("Hint", true);
			m_difficultyPrevButton = Children.Find<ButtonWidget>("DifficultyPrev", true);
			m_difficultyNextButton = Children.Find<ButtonWidget>("DifficultyNext", true);
			m_difficultyLabel = Children.Find<LabelWidget>("DifficultyLabel", true);
			m_threatHelpButton = Children.Find<ButtonWidget>("ThreatHelp", false);

			// Asignar textos desde ContentWidgets
			m_titleWidget.Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", 1); // AÑADIDO: Texto del título
			m_filterAllButton.Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", 2);
			m_filterInfectedButton.Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", 3);
			m_filterBanditButton.Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", 4);
			m_hintWidget.Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", 8);

			m_filterAllButton.IsAutoCheckingEnabled = false;
			m_filterInfectedButton.IsAutoCheckingEnabled = false;
			m_filterBanditButton.IsAutoCheckingEnabled = false;

			m_creaturesList.ItemWidgetFactory = (object item) =>
			{
				BestiaryCreatureInfo info = (BestiaryCreatureInfo)item;
				XElement itemNode = ContentManager.Get<XElement>("Widgets/BestiaryInfectedItem");
				ContainerWidget container = (ContainerWidget)Widget.LoadWidget(this, itemNode, null);
				ModelWidget model = container.Children.Find<ModelWidget>("Item.Model", true);
				SetupInfectedModelWidget(info, model, new Vector3(-1f, 0f, -1f), false, false);
				container.Children.Find<LabelWidget>("Item.Name", true).Text = info.DisplayName;

				string templateName = info.EntityValuesDictionary.DatabaseObject.Name;
				BestiaryCreatureCategory category = BestiaryCreatureCategory.Infected;
				if (s_templateCategories.TryGetValue(templateName, out BestiaryCreatureCategory cat))
				{
					category = cat;
				}
				LabelWidget categoryWidget = container.Children.Find<LabelWidget>("Item.Category", true);
				categoryWidget.Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", category == BestiaryCreatureCategory.Bandit ? 7 : 6);
				categoryWidget.Color = GetCategoryColor(category);

				BestiaryThreatLevel threat = GetThreatLevel(info, s_selectedDifficulty);
				LabelWidget threatWidget = container.Children.Find<LabelWidget>("Item.Threat", true);
				RectangleWidget bossAlertWidget = container.Children.Find<RectangleWidget>("Item.BossAlert", false);
				if (bossAlertWidget != null)
				{
					bossAlertWidget.IsVisible = IsBoss(info);
				}
				threatWidget.Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", 9) + " " + GetThreatName(threat);
				threatWidget.Color = GetThreatColor(threat);

				container.Children.Find<LabelWidget>("Item.Description", true).Text = info.Description;
				return container;
			};

			m_creaturesList.ItemClicked += (object item) =>
			{
				ScreensManager.SwitchScreen("BestiaryInfectedDescription", new object[]
				{
					item,
					GetFilteredList(),
					s_selectedDifficulty
				});
			};

			HashSet<string> infectedTemplates = new HashSet<string>();
			foreach (var kvp in SubsystemInfectedSpawnEggBlockBehavior.s_spawnTemplates)
			{
				foreach (string template in kvp.Value)
				{
					infectedTemplates.Add(template);
					s_templateCategories[template] = BestiaryCreatureCategory.Infected;
				}
			}

			HashSet<string> banditTemplates = new HashSet<string>(SubsystemBanditEggBlockBehavior.BanditTemplates);
			foreach (string template in banditTemplates)
			{
				s_templateCategories[template] = BestiaryCreatureCategory.Bandit;
			}

			HashSet<string> allTemplates = new HashSet<string>(infectedTemplates);
			allTemplates.UnionWith(banditTemplates);

			foreach (ValuesDictionary dict in DatabaseManager.EntitiesValuesDictionaries)
			{
				ValuesDictionary creatureDict = DatabaseManager.FindValuesDictionaryForComponent(dict, typeof(ComponentCreature));
				if (creatureDict == null) continue;
				string templateName = dict.DatabaseObject.Name;
				if (!allTemplates.Contains(templateName)) continue;
				if (dict.GetValue<ValuesDictionary>("Player", null) != null) continue;

				ValuesDictionary modelDict = DatabaseManager.FindValuesDictionaryForComponent(dict, typeof(ComponentCreatureModel));
				ValuesDictionary bodyDict = DatabaseManager.FindValuesDictionaryForComponent(dict, typeof(ComponentBody));
				ValuesDictionary healthDict = DatabaseManager.FindValuesDictionaryForComponent(dict, typeof(ComponentHealth));
				ValuesDictionary minerDict = DatabaseManager.FindValuesDictionaryForComponent(dict, typeof(ComponentMiner));
				ValuesDictionary locoDict = DatabaseManager.FindValuesDictionaryForComponent(dict, typeof(ComponentLocomotion));
				ValuesDictionary herdDict = DatabaseManager.FindValuesDictionaryForComponent(dict, typeof(ComponentHerdBehavior));
				ValuesDictionary mountDict = DatabaseManager.FindValuesDictionaryForComponent(dict, typeof(ComponentMount));
				ValuesDictionary lootDict = DatabaseManager.FindValuesDictionaryForComponent(dict, typeof(ComponentLoot));
				ValuesDictionary eggDict = dict.GetValue<ValuesDictionary>("CreatureEggData", null);

				string displayName = creatureDict.GetValue<string>("DisplayName");
				if (displayName.StartsWith('[') && displayName.EndsWith(']'))
				{
					string[] parts = displayName.Substring(1, displayName.Length - 2).Split(':', StringSplitOptions.RemoveEmptyEntries);
					displayName = LanguageControl.GetDatabase("DisplayName", parts[1]);
				}
				string description = creatureDict.GetValue<string>("Description");
				if (description.StartsWith('[') && description.EndsWith(']'))
				{
					string[] parts = description.Substring(1, description.Length - 2).Split(':', StringSplitOptions.RemoveEmptyEntries);
					description = LanguageControl.GetDatabase("Description", parts[1]);
				}

				m_allItems.Add(new BestiaryCreatureInfo
				{
					EntityValuesDictionary = dict,
					Order = m_allItems.Count,
					DisplayName = displayName,
					Description = description,
					ModelName = modelDict.GetValue<string>("ModelName"),
					TextureOverride = modelDict.GetValue<string>("TextureOverride"),
					Mass = bodyDict.GetValue<float>("Mass"),
					AttackResilience = healthDict.GetValue<float>("AttackResilience"),
					AttackPower = (minerDict != null) ? minerDict.GetValue<float>("AttackPower") : 0f,
					MovementSpeed = MathUtils.Max(locoDict.GetValue<float>("WalkSpeed"), locoDict.GetValue<float>("FlySpeed"), locoDict.GetValue<float>("SwimSpeed")),
					JumpHeight = MathUtils.Sqr(locoDict.GetValue<float>("JumpSpeed")) / 20f,
					IsHerding = (herdDict != null),
					CanBeRidden = (mountDict != null),
					HasSpawnerEgg = (eggDict != null && eggDict.GetValue<bool>("ShowEgg")),
					Loot = (lootDict != null) ? ComponentLoot.ParseLootList(lootDict.GetValue<ValuesDictionary>("Loot")) : new List<ComponentLoot.Loot>()
				});
			}

			m_allItems = m_allItems.OrderBy(info =>
			{
				string n = info.EntityValuesDictionary.DatabaseObject.Name;
				return s_templateCategories.TryGetValue(n, out BestiaryCreatureCategory c) ? (int)c : int.MaxValue;
			}).ToList();

			RebuildList();

			if (ScreensManager.FindScreen<BestiaryInfectedDescriptionScreen>("BestiaryInfectedDescription") == null)
			{
				ScreensManager.AddScreen("BestiaryInfectedDescription", new BestiaryInfectedDescriptionScreen());
			}
		}

		private List<BestiaryCreatureInfo> GetFilteredList()
		{
			if (m_filter == null) return m_allItems.ToList();
			return m_allItems.Where(info =>
			{
				string n = info.EntityValuesDictionary.DatabaseObject.Name;
				return s_templateCategories.TryGetValue(n, out BestiaryCreatureCategory c) && c == m_filter.Value;
			}).ToList();
		}

		private void RebuildList()
		{
			m_creaturesList.ClearItems();
			List<BestiaryCreatureInfo> filtered = GetFilteredList();
			foreach (BestiaryCreatureInfo item in filtered)
			{
				m_creaturesList.AddItem(item);
			}
			m_countWidget.Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", 5) + " " + filtered.Count;
			m_filterAllButton.IsChecked = (m_filter == null);
			m_filterInfectedButton.IsChecked = (m_filter == BestiaryCreatureCategory.Infected);
			m_filterBanditButton.IsChecked = (m_filter == BestiaryCreatureCategory.Bandit);
			UpdateDifficultyLabel();
		}

		public override void Enter(object[] parameters)
		{
			if (!m_difficultyInitialized)
			{
				s_selectedDifficulty = SubsystemGreenNightSky.Instance?.DifficultyMode ?? DifficultyMode.Normal;
				m_difficultyInitialized = true;
			}
			UpdateDifficultyLabel();
			RebuildList();
			m_creaturesList.SelectedItem = null;
		}

		public override void Update()
		{
			if (m_filterAllButton.IsClicked)
			{
				m_filter = null;
				RebuildList();
			}

			if (m_filterInfectedButton.IsClicked)
			{
				m_filter = BestiaryCreatureCategory.Infected;
				RebuildList();
			}

			if (m_filterBanditButton.IsClicked)
			{
				m_filter = BestiaryCreatureCategory.Bandit;
				RebuildList();
			}

			if (m_difficultyPrevButton != null && m_difficultyPrevButton.IsClicked)
			{
				s_selectedDifficulty = (DifficultyMode)(((int)s_selectedDifficulty + 6) % 7);
				RebuildList();
			}

			if (m_difficultyNextButton != null && m_difficultyNextButton.IsClicked)
			{
				s_selectedDifficulty = (DifficultyMode)(((int)s_selectedDifficulty + 1) % 7);
				RebuildList();
			}

			if (m_threatHelpButton != null && m_threatHelpButton.IsClicked)
			{
				ShowThreatHelp();
			}

			m_filterAllButton.IsChecked = (m_filter == null);
			m_filterInfectedButton.IsChecked = (m_filter == BestiaryCreatureCategory.Infected);
			m_filterBanditButton.IsChecked = (m_filter == BestiaryCreatureCategory.Bandit);

			if (Input.Back || Input.Cancel || m_backButton.IsClicked)
			{
				ScreensManager.GoBack(Array.Empty<object>());
			}
		}

		public static float GetThreatScore(BestiaryCreatureInfo info, float resilienceFactor, float damageMult, float speedMult)
		{
			float effectiveResilience = info.AttackResilience * resilienceFactor;
			float effectiveAttack = info.AttackPower * damageMult;
			float effectiveSpeed = info.MovementSpeed * speedMult;

			float resilienceScore = MathUtils.Clamp(MathF.Log(effectiveResilience + 1f) * 2.5f, 0f, 10f);
			float attackScore = MathUtils.Clamp(effectiveAttack, 0f, 10f);
			float speedScore = MathUtils.Clamp(effectiveSpeed * 1.4f, 0f, 10f);
			float jumpScore = MathUtils.Clamp(info.JumpHeight * 3f, 0f, 10f);

			return resilienceScore * 0.40f + attackScore * 0.30f + speedScore * 0.20f + jumpScore * 0.10f;
		}

		public static BestiaryThreatLevel GetThreatLevel(BestiaryCreatureInfo info)
		{
			return GetThreatLevel(info, DifficultyMode.Normal);
		}

		public static BestiaryThreatLevel GetThreatLevel(BestiaryCreatureInfo info, DifficultyMode mode)
		{
			string templateName = info.EntityValuesDictionary?.DatabaseObject?.Name ?? "";
			GetDifficultyFactors(templateName, mode, out float resilienceFactor, out float damageMult, out float speedMult);

			float score = GetThreatScore(info, resilienceFactor, damageMult, speedMult);

			if (score < 3.5f) return BestiaryThreatLevel.Low;
			if (score < 5f) return BestiaryThreatLevel.Moderate;
			if (score < 6.5f) return BestiaryThreatLevel.High;
			if (score < 8f) return BestiaryThreatLevel.Severe;
			return BestiaryThreatLevel.Extreme;
		}

		public static void GetDifficultyFactors(string templateName, DifficultyMode mode, out float resilienceFactor, out float damageMult, out float speedMult)
		{
			bool isBoss = IsBoss(templateName);
			bool isFlying = s_flyingTemplates.Contains(templateName);
			bool isBandit = s_banditTemplates.Contains(templateName);

			if (isBoss)
			{
				switch (mode)
				{
					case DifficultyMode.VeryEasy: resilienceFactor = 0.6f; damageMult = 0.4f; speedMult = 0.9f; return;
					case DifficultyMode.Easy: resilienceFactor = 0.8f; damageMult = 0.6f; speedMult = 0.95f; return;
					case DifficultyMode.Medium: resilienceFactor = 1.5f; damageMult = 1.4f; speedMult = 1.05f; return;
					case DifficultyMode.Hard: resilienceFactor = 2.0f; damageMult = 1.8f; speedMult = 1.1f; return;
					case DifficultyMode.Extreme: resilienceFactor = 3.0f; damageMult = 2.5f; speedMult = 1.2f; return;
					case DifficultyMode.Impossible: resilienceFactor = 4.0f; damageMult = 3.5f; speedMult = 1.5f; return;
					default: resilienceFactor = 1f; damageMult = 1f; speedMult = 1f; return;
				}
			}
			if (isFlying)
			{
				switch (mode)
				{
					case DifficultyMode.VeryEasy: resilienceFactor = 0.4f; damageMult = 0.3f; speedMult = 0.9f; return;
					case DifficultyMode.Easy: resilienceFactor = 0.5f; damageMult = 0.4f; speedMult = 1.0f; return;
					case DifficultyMode.Medium: resilienceFactor = 1.0f; damageMult = 1.1f; speedMult = 1.2f; return;
					case DifficultyMode.Hard: resilienceFactor = 1.2f; damageMult = 1.3f; speedMult = 1.4f; return;
					case DifficultyMode.Extreme: resilienceFactor = 1.5f; damageMult = 1.6f; speedMult = 1.6f; return;
					case DifficultyMode.Impossible: resilienceFactor = 2.0f; damageMult = 2.5f; speedMult = 2.0f; return;
					default: resilienceFactor = 1f; damageMult = 1f; speedMult = 1f; return;
				}
			}
			if (isBandit)
			{
				switch (mode)
				{
					case DifficultyMode.VeryEasy: resilienceFactor = 0.6f; damageMult = 0.4f; speedMult = 0.8f; return;
					case DifficultyMode.Easy: resilienceFactor = 0.8f; damageMult = 0.6f; speedMult = 0.9f; return;
					case DifficultyMode.Medium: resilienceFactor = 1.3f; damageMult = 1.3f; speedMult = 1.1f; return;
					case DifficultyMode.Hard: resilienceFactor = 1.6f; damageMult = 1.6f; speedMult = 1.2f; return;
					case DifficultyMode.Extreme: resilienceFactor = 2.0f; damageMult = 2.0f; speedMult = 1.4f; return;
					case DifficultyMode.Impossible: resilienceFactor = 3.0f; damageMult = 3.0f; speedMult = 1.8f; return;
					default: resilienceFactor = 1f; damageMult = 1f; speedMult = 1f; return;
				}
			}
			switch (mode)
			{
				case DifficultyMode.VeryEasy: resilienceFactor = 0.5f; damageMult = 0.3f; speedMult = 0.8f; return;
				case DifficultyMode.Easy: resilienceFactor = 0.7f; damageMult = 0.5f; speedMult = 0.9f; return;
				case DifficultyMode.Medium: resilienceFactor = 1.2f; damageMult = 1.2f; speedMult = 1.1f; return;
				case DifficultyMode.Hard: resilienceFactor = 1.5f; damageMult = 1.5f; speedMult = 1.2f; return;
				case DifficultyMode.Extreme: resilienceFactor = 2.0f; damageMult = 2.0f; speedMult = 1.4f; return;
				case DifficultyMode.Impossible: resilienceFactor = 3.0f; damageMult = 3.0f; speedMult = 1.8f; return;
				default: resilienceFactor = 1f; damageMult = 1f; speedMult = 1f; return;
			}
		}

		public static Color GetCategoryColor(BestiaryCreatureCategory category)
		{
			return category == BestiaryCreatureCategory.Bandit
					? new Color(255, 150, 50, 255)
					: new Color(140, 255, 90, 255);
		}

		public static string GetThreatName(BestiaryThreatLevel level)
		{
			string text;
			if (LanguageControl.TryGet(out text, "BestiaryThreatLevel", ((int)level).ToString()))
			{
				return text;
			}
			return level.ToString();
		}

		public static Color GetThreatColor(BestiaryThreatLevel level)
		{
			if (level == BestiaryThreatLevel.Low) return new Color(120, 220, 120, 255);
			if (level == BestiaryThreatLevel.Moderate) return new Color(210, 220, 80, 255);
			if (level == BestiaryThreatLevel.High) return new Color(255, 180, 40, 255);
			if (level == BestiaryThreatLevel.Severe) return new Color(255, 90, 60, 255);
			return new Color(200, 80, 255, 255);
		}

		public static void SetupInfectedModelWidget(BestiaryCreatureInfo info, ModelWidget modelWidget, Vector3 offset, bool autoRotate, bool autoAspect)
		{
			Model model = ContentManager.Get<Model>(info.ModelName);
			SetModel(model, modelWidget, 0);
			if (!string.IsNullOrEmpty(info.TextureOverride))
			{
				modelWidget.Textures[model] = ContentManager.Get<Texture2D>(info.TextureOverride);
			}
			Matrix[] absoluteTransforms = new Matrix[model.Bones.Count];
			model.CopyAbsoluteBoneTransformsTo(absoluteTransforms);
			BoundingBox boundingBox = model.CalculateAbsoluteBoundingBox(absoluteTransforms);
			float x = MathUtils.Max(boundingBox.Size().X, 1.4f * boundingBox.Size().Y, boundingBox.Size().Z);
			modelWidget.ViewPosition = new Vector3(boundingBox.Center().X, 1.4f, boundingBox.Center().Z) + 2.4f * MathF.Pow(x, 0.75f) * offset;
			modelWidget.ViewTarget = boundingBox.Center();
			modelWidget.ViewFov = 0.38f;
			modelWidget.AutoRotationVector = autoRotate ? new Vector3(0f, Math.Clamp(1.2f / boundingBox.Size().Length(), 0.2f, 1.0f), 0f) : Vector3.Zero;
			if (autoAspect)
			{
				float num = Math.Clamp(boundingBox.Size().XZ.Length() / boundingBox.Size().Y, 1f, 1.5f);
				modelWidget.Size = new Vector2(modelWidget.Size.Y * num, modelWidget.Size.Y);
			}
		}

		private static void SetModel(Model model, ModelWidget widget, int index = 0)
		{
			if (model != null)
			{
				if (widget.Models.Count == 0 || index >= widget.Models.Count)
				{
					widget.Models.Add(model);
				}
				else
				{
					widget.Models[index] = model;
				}
				widget.m_boneTransforms[model] = new Matrix?[model.Bones.Count];
				widget.m_absoluteBoneTransforms[model] = new Matrix[model.Bones.Count];
				return;
			}
			widget.Models.RemoveAt(index);
		}

		public static void ShowThreatHelp()
		{
			if (DialogsManager.HasDialogs(null)) return;
			DialogsManager.ShowDialog(null, new BestiaryThreatHelpDialog());
		}

		public static bool IsBoss(string templateName)
		{
			return !string.IsNullOrEmpty(templateName) && s_bossTemplates.Contains(templateName);
		}

		public static bool IsBoss(BestiaryCreatureInfo info)
		{
			return IsBoss(info?.EntityValuesDictionary?.DatabaseObject?.Name);
		}
	}
}
