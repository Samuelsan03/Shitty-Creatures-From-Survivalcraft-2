using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Engine;
using TemplatesDatabase;

namespace Game
{
	public class BestiaryInfectedDescriptionScreen : Screen
	{
		private ButtonWidget m_threatHelpButton;
		public ModelWidget m_modelWidget;
		public LabelWidget m_nameWidget;
		public LabelWidget m_categoryWidget;
		public LabelWidget m_threatWidget;
		public LabelWidget m_indexWidget;
		public LabelWidget m_lootLabelWidget; // Añadido
		public ButtonWidget m_leftButtonWidget;
		public ButtonWidget m_rightButtonWidget;
		public LabelWidget m_descriptionWidget;
		public StackPanelWidget m_statsPanel;
		public StackPanelWidget m_traitsPanel;
		public StackPanelWidget m_bossPanel;
		public LabelWidget m_bossTitleWidget;
		public LabelWidget m_bossTextWidget;
		public ContainerWidget m_dropsPanel;
		public LabelWidget m_titleWidget;
		public int m_index;
		public IList<BestiaryCreatureInfo> m_infoList;
		private ButtonWidget m_difficultyPrevButton;
		private ButtonWidget m_difficultyNextButton;
		private LabelWidget m_difficultyLabel;

		private void UpdateDifficultyLabel()
		{
			if (m_difficultyLabel != null)
			{
				m_difficultyLabel.Text = BestiaryInfectedScreen.GetDifficultyName(BestiaryInfectedScreen.s_selectedDifficulty);
			}
		}
		public BestiaryInfectedDescriptionScreen()
		{
			XElement node = ContentManager.Get<XElement>("Screens/BestiaryInfectedDescriptionScreen");
			LoadContents(this, node);
			m_modelWidget = Children.Find<ModelWidget>("Model", true);
			m_nameWidget = Children.Find<LabelWidget>("Name", true);
			m_categoryWidget = Children.Find<LabelWidget>("Category", true);
			m_threatWidget = Children.Find<LabelWidget>("Threat", true);
			m_indexWidget = Children.Find<LabelWidget>("Index", true);
			m_lootLabelWidget = Children.Find<LabelWidget>("LootLabel", true); // Encontrar el label
			m_leftButtonWidget = Children.Find<ButtonWidget>("Left", true);
			m_rightButtonWidget = Children.Find<ButtonWidget>("Right", true);
			m_descriptionWidget = Children.Find<LabelWidget>("Description", true);
			m_statsPanel = Children.Find<StackPanelWidget>("Stats", true);
			m_traitsPanel = Children.Find<StackPanelWidget>("Traits", true);
			m_bossPanel = Children.Find<StackPanelWidget>("Boss", true);
			m_bossTitleWidget = Children.Find<LabelWidget>("BossTitle", true);
			m_bossTextWidget = Children.Find<LabelWidget>("BossText", true);
			m_dropsPanel = Children.Find<ContainerWidget>("Drops", true);
			m_titleWidget = Children.Find<LabelWidget>("TopBar.Label", true);
			m_difficultyPrevButton = Children.Find<ButtonWidget>("DifficultyPrev", true);
			m_difficultyNextButton = Children.Find<ButtonWidget>("DifficultyNext", true);
			m_difficultyLabel = Children.Find<LabelWidget>("DifficultyLabel", true);
			m_threatHelpButton = Children.Find<ButtonWidget>("ThreatHelp", false);
			m_modelWidget.AutoRotationVector = new Vector3(0f, 1f, 0f);
		}

		public override void Enter(object[] parameters)
		{
			BestiaryCreatureInfo item = (BestiaryCreatureInfo)parameters[0];
			m_infoList = (IList<BestiaryCreatureInfo>)parameters[1];
			if (parameters.Length > 2 && parameters[2] is DifficultyMode mode)
			{
				BestiaryInfectedScreen.s_selectedDifficulty = mode;
			}
			m_index = m_infoList.IndexOf(item);
			UpdateCreatureProperties();
		}

		public override void Update()
		{
			m_leftButtonWidget.IsEnabled = (m_index > 0);
			m_rightButtonWidget.IsEnabled = (m_index < m_infoList.Count - 1);
			if (m_leftButtonWidget.IsClicked || Input.Left)
			{
				m_index = Math.Max(m_index - 1, 0);
				UpdateCreatureProperties();
			}
			if (m_rightButtonWidget.IsClicked || Input.Right)
			{
				m_index = Math.Min(m_index + 1, m_infoList.Count - 1);
				UpdateCreatureProperties();
			}
			if (m_difficultyPrevButton != null && m_difficultyPrevButton.IsClicked)
			{
				BestiaryInfectedScreen.s_selectedDifficulty = (DifficultyMode)(((int)BestiaryInfectedScreen.s_selectedDifficulty + 6) % 7);
				UpdateCreatureProperties();
			}
			if (m_difficultyNextButton != null && m_difficultyNextButton.IsClicked)
			{
				BestiaryInfectedScreen.s_selectedDifficulty = (DifficultyMode)(((int)BestiaryInfectedScreen.s_selectedDifficulty + 1) % 7);
				UpdateCreatureProperties();
			}
			if (m_threatHelpButton != null && m_threatHelpButton.IsClicked)
			{
				BestiaryInfectedScreen.ShowThreatHelp();
			}
			if (Input.Back || Input.Cancel || Children.Find<ButtonWidget>("TopBar.Back", true).IsClicked)
			{
				ScreensManager.SwitchScreen(ScreensManager.PreviousScreen, Array.Empty<object>());
			}
		}

		public virtual void UpdateCreatureProperties()
		{
			if (m_index < 0 || m_index >= m_infoList.Count) return;

			BestiaryCreatureInfo info = m_infoList[m_index];

			BestiaryCreatureCategory category = BestiaryCreatureCategory.Infected;
			if (info.EntityValuesDictionary?.DatabaseObject?.Name is string templateName
					&& BestiaryInfectedScreen.s_templateCategories.TryGetValue(templateName, out var cat))
			{
				category = cat;
			}

			m_titleWidget.Text = LanguageControl.GetContentWidgets("BestiaryInfectedDescriptionScreen", category == BestiaryCreatureCategory.Bandit ? 3 : 1);
			m_categoryWidget.Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", category == BestiaryCreatureCategory.Bandit ? 7 : 6);
			m_categoryWidget.Color = BestiaryInfectedScreen.GetCategoryColor(category);
			m_lootLabelWidget.Text = LanguageControl.GetContentWidgets("BestiaryInfectedDescriptionScreen", 2); // Asignar texto al Loot

			BestiaryThreatLevel threat = BestiaryInfectedScreen.GetThreatLevel(info, BestiaryInfectedScreen.s_selectedDifficulty);
			m_threatWidget.Text = LanguageControl.GetContentWidgets("BestiaryInfectedDescriptionScreen", 13) + " " + BestiaryInfectedScreen.GetThreatName(threat);
			m_threatWidget.Color = BestiaryInfectedScreen.GetThreatColor(threat);

			m_indexWidget.Text = LanguageControl.GetContentWidgets("BestiaryInfectedDescriptionScreen", 14) + " " + (m_index + 1) + " / " + m_infoList.Count;

			m_modelWidget.AutoRotationVector = new Vector3(0f, 1f, 0f);
			BestiaryInfectedScreen.SetupInfectedModelWidget(info, m_modelWidget, new Vector3(-1f, 0f, -1f), true, true);

			m_nameWidget.Text = info.DisplayName;
			m_descriptionWidget.Text = string.IsNullOrEmpty(info.Description) ? LanguageControl.Nothing : info.Description;

			UpdateDifficultyLabel();

			BestiaryInfectedScreen.GetEffectiveStats(info, BestiaryInfectedScreen.s_selectedDifficulty, out float effectiveResilience, out float effectiveAttack, out float effectiveSpeed);

			m_statsPanel.Children.Clear();
			AddStatRow(m_statsPanel, LanguageControl.GetContentWidgets("BestiaryInfectedDescriptionScreen", 4), effectiveResilience);
			AddStatRow(m_statsPanel, LanguageControl.GetContentWidgets("BestiaryInfectedDescriptionScreen", 5), effectiveAttack);
			AddStatRow(m_statsPanel, LanguageControl.GetContentWidgets("BestiaryInfectedDescriptionScreen", 6), effectiveSpeed);
			AddStatRow(m_statsPanel, LanguageControl.GetContentWidgets("BestiaryInfectedDescriptionScreen", 7), info.JumpHeight);

			bool isBoss = BestiaryInfectedScreen.IsBoss(info);
			m_bossPanel.IsVisible = isBoss;
			if (isBoss)
			{
				m_bossTitleWidget.Text = LanguageControl.GetContentWidgets("BestiaryInfectedDescriptionScreen", 15);
				m_bossTextWidget.Text = LanguageControl.GetContentWidgets("BestiaryInfectedDescriptionScreen", 16);
			}

			m_traitsPanel.Children.Clear();
			AddTrait(m_traitsPanel, LanguageControl.GetContentWidgets("BestiaryInfectedDescriptionScreen", 8), info.IsHerding);
			AddTrait(m_traitsPanel, LanguageControl.GetContentWidgets("BestiaryInfectedDescriptionScreen", 9), info.CanBeRidden);
			AddTrait(m_traitsPanel, LanguageControl.GetContentWidgets("BestiaryInfectedDescriptionScreen", 10), info.HasSpawnerEgg);

			m_dropsPanel.Children.Clear();
			ValuesDictionary valuesDictionary = DatabaseManager.FindValuesDictionaryForComponent(info.EntityValuesDictionary, typeof(ComponentLoot));
			if (valuesDictionary != null)
			{
				info.Loot = ComponentLoot.ParseLootList(valuesDictionary.GetValue<ValuesDictionary>("Loot"));
			}
			if (info.Loot.Count > 0)
			{
				foreach (ComponentLoot.Loot loot in info.Loot)
				{
					if (loot.MaxCount == 0 || loot.Probability == 0f) continue;
					string text = loot.MinCount < loot.MaxCount ? loot.MinCount + " - " + loot.MaxCount : loot.MinCount.ToString();
					if (loot.Probability < 1f)
					{
						text = text + " (" + (loot.Probability * 100f).ToString("0") + "%)";
					}
					m_dropsPanel.Children.Add(new StackPanelWidget
					{
						Direction = LayoutDirection.Horizontal,
						Margin = new Vector2(0f, 2f),
						Children =
						{
							new BlockIconWidget
							{
								Size = new Vector2(32f),
								Scale = 1.2f,
								VerticalAlignment = WidgetAlignment.Center,
								Value = loot.Value
							},
							new CanvasWidget { Size = new Vector2(10f, 0f) },
							new LabelWidget
							{
								VerticalAlignment = WidgetAlignment.Center,
								Text = text
							}
						}
					});
				}
			}
			else
			{
				m_dropsPanel.Children.Add(new LabelWidget
				{
					Margin = new Vector2(20f, 0f),
					Text = LanguageControl.Nothing
				});
			}
		}

		private void AddStatRow(StackPanelWidget parent, string name, float value)
		{
			parent.Children.Add(new LabelWidget
			{
				HorizontalAlignment = WidgetAlignment.Center,
				Margin = new Vector2(0f, 2f),
				Text = name + ": " + value.ToString("0.0"),
				Color = new Color(235, 255, 225, 255)
			});
		}

		private void AddTrait(StackPanelWidget parent, string name, bool value)
		{
			parent.Children.Add(new LabelWidget
			{
				Margin = new Vector2(8f, 0f),
				Text = name + ": " + LanguageControl.GetContentWidgets("BestiaryInfectedDescriptionScreen", value ? 11 : 12),
				Color = value ? new Color(140, 255, 90, 255) : new Color(160, 190, 160, 255)
			});
		}
	}
}
