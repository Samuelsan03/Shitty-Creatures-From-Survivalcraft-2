using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Engine;
using Engine.Graphics;
using Engine.Media;
using Game;

namespace Game
{
	public class AchievementsWidget : CanvasWidget
	{
		private BevelledButtonWidget m_festivalButton;
		public static string fName = "AchievementsWidget";
		private ComponentPlayer m_componentPlayer;
		private BevelledButtonWidget m_closeButton;
		private StackPanelWidget m_achievementsStack;
		private LabelWidget m_titleLabel;
		private LabelWidget m_progressLabel;
		private LabelWidget m_unlockedLabel;
		private BevelledRectangleWidget m_background;
		private RectangleWidget m_backgroundImageWidget;
		private BevelledButtonWidget m_paintButton;

		private BevelledButtonWidget m_filterAllButton;
		private BevelledButtonWidget m_filterCompletedButton;
		private BevelledButtonWidget m_filterPendingButton;
		private BevelledButtonWidget m_filterClaimableButton;
		private LabelWidget m_emptyLabel;

		private enum AchievementFilter
		{
			All,
			Completed,
			Pending,
			Claimable
		}

		private AchievementFilter m_currentFilter = AchievementFilter.All;

		private Color m_originalCenterColor;
		private Color m_originalBevelColor;
		private int m_backgroundState = 0;
		private float m_bgTransitionFactor = 1f;
		private int m_pendingBgState = -1;
		private bool m_isBgTransitioning = false;

		private Dictionary<int, AchievementItemData> m_achievementItems = new Dictionary<int, AchievementItemData>();
		private List<AchievementSortData> m_sortData = new List<AchievementSortData>();
		private bool m_needsReorder = false;
		private int m_totalAchievements = 0;

		// ===== RESPONSIVE MOVIL (misma idea que VitalStats) =====
		// VitalStats es 614x382 y deja aire para botones tactiles + inventario.
		// Estos dialogos eran 660-720 x 520-560 y en celular tapaban el inventario (CERRAR / CONTRATAR).
		// En PC (pantalla grande) no se toca nada. En celular se encoge el dialogo para que quepa
		// en: ancho - 100 (botones laterales) x alto - 140 (HUD arriba + inventario abajo).
		// API REAL verificada en ButtonWidget.cs / ComponentGui.cs:
		// - ComponentGui NO tiene GuiWidget. El que existe es ComponentPlayer.GuiWidget (ContainerWidget).
		// - Widget NO tiene Children ni Size. Children es de ContainerWidget, Size es de CanvasWidget.
		// - El tamano de pantalla es GuiWidget.ActualSize (lo usa ComponentGui para posicionar controles).
		// - FontScale NO existe en ButtonWidget abstracto (solo Font/Text/Color). Solo existe en LabelWidget y BevelledButtonWidget.
		private float m_scaleX = 1f;
		private float m_scaleY = 1f;
		private float m_fontScale = 1f;

		private Vector2 GetScreenSize()
		{
			ContainerWidget guiWidget = m_componentPlayer != null ? m_componentPlayer.GuiWidget : null;
			if (guiWidget != null && guiWidget.ActualSize.X > 100f && guiWidget.ActualSize.Y > 100f)
				return guiWidget.ActualSize;
			return new Vector2(1280f, 720f);
		}

		private void ApplyResponsiveLayout()
		{
			Vector2 screen = GetScreenSize();
			float availW = screen.X - 100f;
			float availH = screen.Y - 140f;
			float sx = availW / Size.X;
			float sy = availH / Size.Y;
			if (sx >= 0.98f && sy >= 0.98f) { m_scaleX = 1f; m_scaleY = 1f; m_fontScale = 1f; return; }
			m_scaleX = Math.Max(0.62f, Math.Min(1f, sx));
			m_scaleY = Math.Max(0.55f, Math.Min(1f, sy));
			m_fontScale = Math.Max(0.72f, Math.Min(m_scaleX, m_scaleY));
			Size = new Vector2(Size.X * m_scaleX, Size.Y * m_scaleY);
			ScaleWidgetTree(this);
		}

		private void ScaleWidgetTree(ContainerWidget widget)
		{
			foreach (Widget child in widget.Children)
			{
				// Size solo en CanvasWidget (Label, botones, rectangulos, Canvas...), no en Widget ni en ContainerWidget/StackPanel/ScrollPanel.
				if (child is CanvasWidget canvas)
				{
					float ox = canvas.Size.X;
					float oy = canvas.Size.Y;
					float nx = ox;
					float ny = oy;
					if (ox > 0f && ox < 10000f) nx = ox * m_scaleX;
					if (oy > 0f && oy < 10000f) ny = oy * m_scaleY;
					if (nx != ox || ny != oy) canvas.Size = new Vector2(nx, ny);
					// MarginLeft/Right/Top/Bottom via CanvasWidget (BevelledButtonWidget los usa, ej. boton BG)
					if (canvas.MarginLeft != 0f) canvas.MarginLeft *= m_scaleX;
					if (canvas.MarginRight != 0f) canvas.MarginRight *= m_scaleX;
					if (canvas.MarginTop != 0f) canvas.MarginTop *= m_scaleY;
					if (canvas.MarginBottom != 0f) canvas.MarginBottom *= m_scaleY;
				}
				// Margin (Vector2) es de ContainerWidget (lo usa ComponentGui: m_moveContainerWidget.Margin, GuiWidget.MarginLeft).
				// Como CanvasWidget tambien es ContainerWidget, esto cubre Canvas + StackPanel + ScrollPanel sin duplicar.
				if (child is ContainerWidget containerForMargin)
				{
					if (containerForMargin.Margin.X != 0f || containerForMargin.Margin.Y != 0f)
						containerForMargin.Margin = new Vector2(containerForMargin.Margin.X * m_scaleX, containerForMargin.Margin.Y * m_scaleY);
				}
				// FontScale SOLO en LabelWidget y BevelledButtonWidget. ButtonWidget abstracto NO lo tiene.
				if (child is LabelWidget label)
					label.FontScale = Math.Max(0.6f, label.FontScale * m_fontScale);
				else if (child is BevelledButtonWidget bevelled)
					bevelled.FontScale = Math.Max(0.6f, bevelled.FontScale * m_fontScale);
				// Recursion solo si es contenedor, porque Widget no tiene Children.
				if (child is ContainerWidget container)
					ScaleWidgetTree(container);
			}
		}



		public AchievementsWidget(ComponentPlayer player)
		{
			m_componentPlayer = player;
			XElement node = ContentManager.Get<XElement>("Widgets/AchievementsWidget");
			LoadContents(this, node);
			ClampToBounds = true; // recorta cualquier hijo que se salga de la ventana

			m_closeButton = Children.Find<BevelledButtonWidget>("CloseButton", true);
			m_achievementsStack = Children.Find<StackPanelWidget>("AchievementsStack", true);
			m_titleLabel = Children.Find<LabelWidget>("TitleLabel", true);
			m_progressLabel = Children.Find<LabelWidget>("ProgressLabel", true);
			m_unlockedLabel = Children.Find<LabelWidget>("UnlockedLabel", true);
			m_background = Children.Find<BevelledRectangleWidget>("Background", true);

			m_filterAllButton = Children.Find<BevelledButtonWidget>("FilterAllButton", true);
			m_filterCompletedButton = Children.Find<BevelledButtonWidget>("FilterCompletedButton", true);
			m_filterPendingButton = Children.Find<BevelledButtonWidget>("FilterPendingButton", true);
			m_filterClaimableButton = Children.Find<BevelledButtonWidget>("FilterClaimableButton", true);

			if (m_background != null)
			{
				m_originalCenterColor = m_background.CenterColor;
				m_originalBevelColor = m_background.BevelColor;
			}

			m_backgroundImageWidget = new RectangleWidget
			{
				IsVisible = false,
				Size = new Vector2(720, 560),
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				FillColor = Color.White,
				OutlineColor = new Color(0, 0, 0, 0),
				OutlineThickness = 0f,
				Texcoord1 = Vector2.Zero,
				Texcoord2 = Vector2.One,
				Margin = Vector2.Zero
			};
			Children.Insert(0, m_backgroundImageWidget);

			m_paintButton = new BevelledButtonWidget
			{
				Text = "BG",
				Size = new Vector2(40, 32),
				FontScale = 0.7f * m_fontScale,
				HorizontalAlignment = WidgetAlignment.Far,
				VerticalAlignment = WidgetAlignment.Near,
				MarginLeft = 0,
				MarginTop = 10,
				MarginRight = 12,
				MarginBottom = 0
			};
			Children.Add(m_paintButton);
			ApplyResponsiveLayout();
			CreateFestivalButton();

			if (m_titleLabel != null) m_titleLabel.Text = LanguageControl.Get(fName, 0);
			if (m_closeButton != null) m_closeButton.Text = LanguageControl.Get(fName, 1);
			// Filtros: Completed / Pending / Claim usan claves que ya existen en tu JSON (2, 3, 5). All queda literal.
			if (m_filterAllButton != null) m_filterAllButton.Text = LanguageControl.Get(fName, 9);
			if (m_filterCompletedButton != null) m_filterCompletedButton.Text = LanguageControl.Get(fName, 2);
			if (m_filterPendingButton != null) m_filterPendingButton.Text = LanguageControl.Get(fName, 3);
			if (m_filterClaimableButton != null) m_filterClaimableButton.Text = LanguageControl.Get(fName, 5);
			UpdateFilterButtonStyles();

			// Label de "no hay nada" - se reutiliza, no se crea uno nuevo en cada Reorder.
			m_emptyLabel = new LabelWidget
			{
				Text = "",
				Color = new Color(170, 170, 170),
				FontScale = 0.8f * m_fontScale,
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				WordWrap = true,
				Size = new Vector2(580f * m_scaleX, -1),
				Margin = new Vector2(40, 80)
			};

			SubsystemAchievements.AchievementUnlocked += OnAnyAchievementUnlocked;
			AchievementsManager.OnInfectedCounterChanged += OnInfectedCounterChanged;
			AchievementsManager.OnBossCounterChanged += OnBossCounterChanged;
			AchievementsManager.OnTankCounterChanged += OnTankCounterChanged;
			AchievementsManager.OnGhostCounterChanged += OnGhostCounterChanged;
			AchievementsManager.OnGhostTankCounterChanged += OnGhostTankCounterChanged;
			AchievementsManager.OnBanditCounterChanged += OnBanditCounterChanged;
			AchievementsManager.OnHealCounterChanged += OnHealCounterChanged;
			AchievementsManager.OnPirateCounterChanged += OnPirateCounterChanged;
			AchievementsManager.OnFlyingCounterChanged += OnFlyingCounterChanged;
			AchievementsManager.OnBoomerCounterChanged += OnBoomerCounterChanged;
			AchievementsManager.OnNormalTameCounterChanged += OnNormalTameCounterChanged;
			AchievementsManager.OnBossTameCounterChanged += OnBossTameCounterChanged;
			AchievementsManager.OnGhostTameCounterChanged += OnGhostTameCounterChanged;

			XElement achievementsXml = ContentManager.Get<XElement>("AchievementsData");
			if (achievementsXml == null)
			{
				Log.Error("[AchievementsWidget] No se pudo cargar AchievementsData.xml");
				return;
			}

			m_totalAchievements = 0;
			foreach (XElement elem in achievementsXml.Elements("Achievement"))
			{
				m_totalAchievements++;
				int number = (int)elem.Attribute("AchievementNumber");
				int titleKey = (int)elem.Attribute("TitleKey");
				int descKey = (int)elem.Attribute("DescriptionKey");
				int reward = (int)elem.Attribute("Reward");
				string typeOfAchievement = elem.Attribute("TypeOfAchievement")?.Value ?? "Combat";
				bool hidden = elem.Attribute("Hidden")?.Value == "true";
				bool isPremium = elem.Attribute("IsTheAchievementPremium")?.Value == "true";
				bool isCounter = elem.Attribute("IsCounter")?.Value == "true";
				int counterTarget = 0;
				if (isCounter && elem.Attribute("CounterTarget") != null)
					int.TryParse(elem.Attribute("CounterTarget").Value, out counterTarget);

				bool unlocked = AchievementsManager.IsAchievementUnlocked(m_componentPlayer, number);
				if (hidden && !unlocked) continue;

				CreateAchievementItem(
	title: LanguageControl.Get(fName, "Titles", titleKey.ToString()),
	baseDescription: LanguageControl.Get(fName, "Descriptions", descKey.ToString()),
	achievementNumber: number,
	rewardAmount: reward,
	unlocked: unlocked,
	rewardClaimed: AchievementsManager.IsRewardClaimed(m_componentPlayer, number),
	typeOfAchievement: typeOfAchievement,
	isPremium: isPremium,
	isCounter: isCounter,
	counterTarget: counterTarget
);
			}

			var subsystemAchievements = m_componentPlayer.Project.FindSubsystem<SubsystemAchievements>(true);
			if (subsystemAchievements != null && !subsystemAchievements.HasBaseOrder)
			{
				int worldSeed = m_componentPlayer.Project.FindSubsystem<SubsystemGameInfo>(true)?.WorldSeed ?? 0;
				var rng = new Random(worldSeed);
				var numbers = new List<int>(m_achievementItems.Keys);
				for (int i = numbers.Count - 1; i > 0; i--)
				{
					int j = rng.Int(i + 1);
					int tmp = numbers[i]; numbers[i] = numbers[j]; numbers[j] = tmp;
				}
				var baseOrder = new Dictionary<int, int>();
				for (int i = 0; i < numbers.Count; i++) baseOrder[numbers[i]] = i;
				subsystemAchievements.SetBaseOrder(baseOrder);
			}
			if (subsystemAchievements != null)
			{
				m_backgroundState = subsystemAchievements.GetBackgroundState();
				ApplyBackgroundState();
			}

			ReorderAchievements();
			UpdateStatistics();
		}

		// ================= CARD DESDE 0 =================
		// Estructura vertical en secuencia, sin SetPosition, sin partir la descripcion en labels.
		// Card = Canvas (fondo) + StackPanel vertical:
		//   Estado | Titulo | Categoria | Descripcion (1 Label con WordWrap) | Progreso | Footer (moneda + recompensa + Claim)

		private void CreateAchievementItem(string title, string baseDescription, int achievementNumber, int rewardAmount, bool unlocked, bool rewardClaimed, string typeOfAchievement, bool isPremium, bool isCounter, int counterTarget)
		{
			bool hasProgress = isCounter && counterTarget > 0;
			int current = 0;
			int target = counterTarget;
			if (hasProgress) GetCounterValues(achievementNumber, out current, out target);

			// --- Medir titulo / categoria / descripcion con el font que dibuja (VectorFont) ---
			// Antes se media con BitmapFont y con ancho 620 del StackPanel, no 560/580.
			// Por eso en es-419/zh el texto real era mas ancho y se cortaba.
			BitmapFont font = LabelWidget.BitmapFont;
			float descScale = 0.68f * m_fontScale;
			float descWidth = 560f * m_scaleX;
			List<string> wrapped = WrapText(font, baseDescription, descWidth, descScale);
			float lineHeight = new LabelWidget { FontScale = descScale }.CalculateLineHeight();
			float descHeight = Math.Max(lineHeight, wrapped.Count * lineHeight + (wrapped.Count - 1) * 4f);

			// Titulo: antes era fijo 28 (1 linea). Si en otro idioma necesita 2, se cortaba.
			float titleScale = 0.88f * m_fontScale;
			float titleWidth = 580f * m_scaleX;
			List<string> titleWrapped = WrapText(font, title, titleWidth, titleScale);
			float titleLineHeight = new LabelWidget { FontScale = titleScale }.CalculateLineHeight();
			float titleHeight = Math.Max(titleLineHeight, titleWrapped.Count * titleLineHeight + (titleWrapped.Count - 1) * 4f);

			// Categoria: se calcula antes para que su alto entre en la tarjeta.
			string categoryKeyEarly = "0";
			if (Enum.TryParse<AchievementCategory>(typeOfAchievement, true, out var categoryEarly))
				categoryKeyEarly = ((int)categoryEarly).ToString();
			string typeTextEarly = LanguageControl.Get("TypesOfAchievements", "Type") + ": " + LanguageControl.Get("TypesOfAchievements", "Categories", categoryKeyEarly);
			float categoryScale = 0.62f * m_fontScale;
			List<string> categoryWrapped = WrapText(font, typeTextEarly, titleWidth, categoryScale);
			float categoryLineHeight = new LabelWidget { FontScale = categoryScale }.CalculateLineHeight();
			float categoryHeight = Math.Max(categoryLineHeight, categoryWrapped.Count * categoryLineHeight + (categoryWrapped.Count - 1) * 4f);

			float cardHeight = 30f * m_scaleY + titleHeight + categoryHeight + descHeight + (hasProgress ? 28f * m_scaleY : 0f) + 44f * m_scaleY + 18f * m_scaleY;
			cardHeight = Math.Max(128f, cardHeight);

			var card = new CanvasWidget
			{
				Size = new Vector2(620f * m_scaleX, cardHeight),
				Margin = new Vector2(0, 4)
			};
			var bg = new BevelledRectangleWidget
			{
				Size = new Vector2(620f * m_scaleX, cardHeight),
				BevelSize = 2,
				CenterColor = unlocked ? new Color(0, 40, 0, 200) : new Color(38, 38, 44, 200),
				BevelColor = unlocked ? new Color(0, 110, 0) : new Color(80, 80, 90)
			};
			card.Children.Add(bg);

			var content = new StackPanelWidget
			{
				Direction = LayoutDirection.Vertical,
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center
			};
			card.Children.Add(content);

			// 1. Estado
			string statusText = unlocked ? LanguageControl.Get(fName, 2) : LanguageControl.Get(fName, 3);
			Color statusColor = unlocked ? Color.Green : Color.Red;
			if (!unlocked && hasProgress && current > 0)
			{
				statusText = current + "/" + target;
				statusColor = Color.Yellow;
			}
			float statusHeight = new LabelWidget { FontScale = 0.68f * m_fontScale }.CalculateLineHeight();
			var statusLabel = new LabelWidget
			{
				Text = statusText,
				FontScale = 0.68f * m_fontScale,
				HorizontalAlignment = WidgetAlignment.Near,
				VerticalAlignment = WidgetAlignment.Center,
				Size = new Vector2(560f * m_scaleX, statusHeight),
				Margin = new Vector2(30f * m_scaleX, 0) // mismo margen que la descripción
			};

			// 2. Titulo
			var titleLabel = new LabelWidget
			{
				Text = title,
				Color = unlocked ? Color.White : new Color(180, 180, 180),
				FontScale = titleScale,
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				WordWrap = true,
				Size = new Vector2(580f * m_scaleX, titleHeight),
				Margin = new Vector2(20f * m_scaleX, 0)
			};
			content.Children.Add(titleLabel);

			// 3. Categoria (typeTextEarly ya calculado arriba para medir el alto)
			string typeText = typeTextEarly;
			var categoryLabel = new LabelWidget
			{
				Text = typeText,
				Color = new Color(140, 140, 140),
				FontScale = categoryScale,
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				WordWrap = true,
				Size = new Vector2(580f * m_scaleX, categoryHeight),
				Margin = new Vector2(20f * m_scaleX, 0)
			};
			content.Children.Add(categoryLabel);

			// 4. Descripcion: UN solo Label con WordWrap. El contador NO va dentro del texto.
			var descLabel = new LabelWidget
			{
				Text = baseDescription,
				Color = unlocked ? new Color(205, 205, 205) : new Color(145, 145, 145),
				FontScale = descScale,
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				WordWrap = true,
				Size = new Vector2(560f * m_scaleX, descHeight),
				Margin = new Vector2(30f * m_scaleX, 0)
			};
			content.Children.Add(descLabel);

			// 5. Progreso (solo contadores)
			ProgressBarWidget progressBar = null;
			LabelWidget countLabel = null;
			if (hasProgress)
			{
				var progressRow = new StackPanelWidget
				{
					Direction = LayoutDirection.Horizontal,
					HorizontalAlignment = WidgetAlignment.Center,
					VerticalAlignment = WidgetAlignment.Center
				};
				content.Children.Add(progressRow);

				progressBar = new ProgressBarWidget
				{
					BarSize = new Vector2(380f * m_scaleX, 14f * m_scaleY),
					BackgroundColor = new Color(60, 60, 60),
					HorizontalAlignment = WidgetAlignment.Center,
					VerticalAlignment = WidgetAlignment.Center,
					Value = unlocked ? 1f : (target > 0 ? Math.Clamp((float)current / target, 0f, 1f) : 0f)
				};
				progressRow.Children.Add(progressBar);

				int percent = unlocked ? 100 : (target > 0 ? (int)Math.Round((double)Math.Min(current, target) / target * 100.0) : 0);
				countLabel = new LabelWidget
				{
					Text = Math.Min(current, target) + "/" + target + "  -  " + percent + "%",
					Color = Color.White,
					FontScale = 0.68f * m_fontScale,
					HorizontalAlignment = WidgetAlignment.Center,
					VerticalAlignment = WidgetAlignment.Center,
					Margin = new Vector2(10f * m_scaleX, 0)
				};
				progressRow.Children.Add(countLabel);
			}

			// 6. Footer: moneda + recompensa + Claim
			var footer = new StackPanelWidget
			{
				Direction = LayoutDirection.Horizontal,
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center
			};
			content.Children.Add(footer);

			Block nuclearCoinBlock = BlocksManager.GetBlock<NuclearCoinBlock>(false, false);
			int coinValue = nuclearCoinBlock != null ? nuclearCoinBlock.BlockIndex : 490;
			var coinIcon = new BlockIconWidget
			{
				Value = coinValue,
				Size = new Vector2(20f * m_fontScale, 20f * m_fontScale),
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center
			};
			footer.Children.Add(coinIcon);

			var rewardLabel = new LabelWidget
			{
				Text = string.Format(LanguageControl.Get(fName, 4), rewardAmount),
				Color = unlocked ? new Color(255, 215, 0) : new Color(150, 150, 150),
				FontScale = 0.7f * m_fontScale,
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				Margin = new Vector2(6f * m_scaleX, 0)
			};
			footer.Children.Add(rewardLabel);

			footer.Children.Add(new CanvasWidget { Size = new Vector2(20f * m_scaleX, 0) });

			bool buttonEnabled = unlocked && !rewardClaimed;
			var claimButton = new BevelledButtonWidget
			{
				Name = "ClaimButton_" + achievementNumber,
				Text = LanguageControl.Get(fName, 5),
				Size = new Vector2(100f * m_scaleX, 32f * m_scaleY),
				FontScale = 0.75f * m_fontScale,
				Margin = new Vector2(8f * m_scaleX, 0),
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				IsEnabled = buttonEnabled,
				Color = buttonEnabled ? Color.White : Color.Gray,
				BevelColor = unlocked ? new Color(0, 80, 0) : new Color(80, 80, 80),
				CenterColor = unlocked ? new Color(0, 60, 0) : new Color(60, 60, 60)
			};
			footer.Children.Add(claimButton);
			claimButton.Tag = new AchievementButtonData { AchievementNumber = achievementNumber, RewardAmount = rewardAmount, ClaimButton = claimButton };

			if (m_achievementsStack != null) m_achievementsStack.Children.Add(card);
			m_achievementItems[achievementNumber] = new AchievementItemData
			{
				Container = card,
				TitleLabel = titleLabel,
				StatusLabel = statusLabel,
				DescriptionLabel = descLabel,
				BaseDescription = baseDescription,
				ClaimButton = claimButton,
				ProgressBar = progressBar,
				CountLabel = countLabel,
				IsPremium = isPremium,
				IsCounter = isCounter,
				CounterTarget = counterTarget,
				RewardAmount = rewardAmount
			};
		}

		// ================= FILTROS + ORDEN =================

		private bool PassesFilter(int number)
		{
			if (m_currentFilter == AchievementFilter.All) return true;
			bool unlocked = AchievementsManager.IsAchievementUnlocked(m_componentPlayer, number);
			if (m_currentFilter == AchievementFilter.Completed) return unlocked;
			if (m_currentFilter == AchievementFilter.Pending) return !unlocked;
			if (m_currentFilter == AchievementFilter.Claimable)
				return unlocked && !AchievementsManager.IsRewardClaimed(m_componentPlayer, number);
			return true;
		}

		private void UpdateFilterButtonStyles()
		{
			SetFilterStyle(m_filterAllButton, m_currentFilter == AchievementFilter.All);
			SetFilterStyle(m_filterCompletedButton, m_currentFilter == AchievementFilter.Completed);
			SetFilterStyle(m_filterPendingButton, m_currentFilter == AchievementFilter.Pending);
			SetFilterStyle(m_filterClaimableButton, m_currentFilter == AchievementFilter.Claimable);
		}

		private void SetFilterStyle(BevelledButtonWidget button, bool selected)
		{
			if (button == null) return;
			button.CenterColor = selected ? new Color(0, 70, 0) : new Color(35, 35, 40);
			button.BevelColor = selected ? new Color(0, 120, 0) : new Color(80, 80, 90);
			button.Color = selected ? Color.White : new Color(200, 200, 200);
		}

		private void ReorderAchievements()
		{
			if (m_achievementsStack == null) return;
			var subsystem = m_componentPlayer?.Project?.FindSubsystem<SubsystemAchievements>(true);
			m_sortData.Clear();
			foreach (var kvp in m_achievementItems)
			{
				int num = kvp.Key;
				bool unlocked = AchievementsManager.IsAchievementUnlocked(m_componentPlayer, num);
				float progress = unlocked ? 1f : GetAchievementProgress(num);
				long unlockTime = unlocked && subsystem != null ? subsystem.GetUnlockTime(num) : 0;
				m_sortData.Add(new AchievementSortData { Number = num, Unlocked = unlocked, Progress = progress, UnlockTime = unlockTime });
			}
			m_sortData.Sort((a, b) =>
			{
				int pa = (a.Progress > 0f && a.Progress < 1f) ? 0 : (a.Progress >= 1f ? 1 : 2);
				int pb = (b.Progress > 0f && b.Progress < 1f) ? 0 : (b.Progress >= 1f ? 1 : 2);
				if (pa != pb) return pa.CompareTo(pb);
				if (pa == 0) return b.Progress.CompareTo(a.Progress);
				if (pa == 1) return b.UnlockTime.CompareTo(a.UnlockTime);
				int ba = subsystem?.GetBaseOrder(a.Number) ?? int.MaxValue;
				int bb = subsystem?.GetBaseOrder(b.Number) ?? int.MaxValue;
				return ba.CompareTo(bb);
			});
			m_achievementsStack.Children.Clear();
			int shown = 0;
			foreach (var s in m_sortData)
			{
				if (!PassesFilter(s.Number)) continue;
				if (m_achievementItems.TryGetValue(s.Number, out var item) && item.Container != null)
				{
					m_achievementsStack.Children.Add(item.Container);
					shown++;
				}
			}
			// Estado vacio: solo COMPLETED / PENDING / CLAIM. All siempre tiene algo.
			if (shown == 0 && m_currentFilter != AchievementFilter.All && m_emptyLabel != null)
			{
				if (m_currentFilter == AchievementFilter.Completed) m_emptyLabel.Text = LanguageControl.Get(fName, 7);
				else if (m_currentFilter == AchievementFilter.Pending) m_emptyLabel.Text = LanguageControl.Get(fName, 8);
				else if (m_currentFilter == AchievementFilter.Claimable) m_emptyLabel.Text = LanguageControl.Get(fName, 6);
				m_emptyLabel.Size = new Vector2(580f * m_scaleX, MeasureWrappedHeight(m_emptyLabel.Text, 0.8f * m_fontScale, 580f * m_scaleX) + 8f);
				m_achievementsStack.Children.Add(m_emptyLabel);
			}
		}

		// ================= CONTADORES / PROGRESO =================

		private void OnAnyAchievementUnlocked(int achievementNumber)
		{
			if (m_achievementItems.TryGetValue(achievementNumber, out var item))
			{
				if (item.ProgressBar != null) item.ProgressBar.Value = 1f;
				if (item.CountLabel != null && item.IsCounter)
					item.CountLabel.Text = item.CounterTarget + "/" + item.CounterTarget + "  -  100%";
				if (item.StatusLabel != null)
				{
					item.StatusLabel.Text = LanguageControl.Get(fName, 2);
					item.StatusLabel.Color = Color.Green;
				}
				if (item.ClaimButton != null && !AchievementsManager.IsRewardClaimed(m_componentPlayer, achievementNumber))
				{
					item.ClaimButton.IsEnabled = true;
					item.ClaimButton.Color = Color.White;
				}
				if (item.Container != null)
				{
					var bg = item.Container.Children.Find<BevelledRectangleWidget>(null, false);
					if (bg != null) { bg.CenterColor = new Color(0, 40, 0, 200); bg.BevelColor = new Color(0, 110, 0); }
				}
			}
			m_needsReorder = true;
		}

		private void UpdateProgressBarAndStatus(int achievementNumber, int current, int target)
		{
			if (!m_achievementItems.TryGetValue(achievementNumber, out var item)) return;
			bool unlocked = AchievementsManager.IsAchievementUnlocked(m_componentPlayer, achievementNumber);
			if (item.ProgressBar != null)
				item.ProgressBar.Value = unlocked ? 1f : (target > 0 ? Math.Clamp((float)current / target, 0f, 1f) : 0f);
			if (item.CountLabel != null)
			{
				int shown = Math.Min(current, target);
				int percent = unlocked ? 100 : (target > 0 ? (int)Math.Round((double)shown / target * 100.0) : 0);
				item.CountLabel.Text = shown + "/" + target + "  -  " + percent + "%";
			}
			if (item.StatusLabel != null)
			{
				if (unlocked) { item.StatusLabel.Text = LanguageControl.Get(fName, 2); item.StatusLabel.Color = Color.Green; }
				else if (current > 0) { item.StatusLabel.Text = current + "/" + target; item.StatusLabel.Color = Color.Yellow; }
				else { item.StatusLabel.Text = LanguageControl.Get(fName, 3); item.StatusLabel.Color = Color.Red; }
			}
		}

		private void OnInfectedCounterChanged(ComponentPlayer p, int cur, int t) { if (p != m_componentPlayer) return; UpdateProgressBarAndStatus(16, cur, 10); UpdateProgressBarAndStatus(17, cur, 50); UpdateProgressBarAndStatus(18, cur, 100); m_needsReorder = true; }
		private void OnBossCounterChanged(ComponentPlayer p, int cur, int t) { if (p != m_componentPlayer) return; UpdateProgressBarAndStatus(19, cur, 10); UpdateProgressBarAndStatus(20, cur, 50); UpdateProgressBarAndStatus(21, cur, 100); m_needsReorder = true; }
		private void OnTankCounterChanged(ComponentPlayer p, int cur, int t) { if (p != m_componentPlayer) return; UpdateProgressBarAndStatus(22, cur, 10); UpdateProgressBarAndStatus(23, cur, 50); UpdateProgressBarAndStatus(24, cur, 100); m_needsReorder = true; }
		private void OnGhostCounterChanged(ComponentPlayer p, int cur, int t) { if (p != m_componentPlayer) return; UpdateProgressBarAndStatus(25, cur, 10); UpdateProgressBarAndStatus(26, cur, 50); UpdateProgressBarAndStatus(27, cur, 100); m_needsReorder = true; }
		private void OnGhostTankCounterChanged(ComponentPlayer p, int cur, int t) { if (p != m_componentPlayer) return; UpdateProgressBarAndStatus(28, cur, 10); UpdateProgressBarAndStatus(29, cur, 50); UpdateProgressBarAndStatus(30, cur, 100); m_needsReorder = true; }
		private void OnBanditCounterChanged(ComponentPlayer p, int cur, int t) { if (p != m_componentPlayer) return; UpdateProgressBarAndStatus(31, cur, 10); UpdateProgressBarAndStatus(32, cur, 50); UpdateProgressBarAndStatus(33, cur, 100); m_needsReorder = true; }
		private void OnHealCounterChanged(ComponentPlayer p, int cur, int t) { if (p != m_componentPlayer) return; UpdateProgressBarAndStatus(34, cur, 10); UpdateProgressBarAndStatus(35, cur, 25); UpdateProgressBarAndStatus(75, cur, 50); UpdateProgressBarAndStatus(36, cur, 100); m_needsReorder = true; }
		private void OnPirateCounterChanged(ComponentPlayer p, int cur, int t) { if (p != m_componentPlayer) return; UpdateProgressBarAndStatus(38, cur, 10); UpdateProgressBarAndStatus(39, cur, 50); UpdateProgressBarAndStatus(40, cur, 100); m_needsReorder = true; }
		private void OnFlyingCounterChanged(ComponentPlayer p, int cur, int t) { if (p != m_componentPlayer) return; UpdateProgressBarAndStatus(44, cur, 10); UpdateProgressBarAndStatus(45, cur, 25); UpdateProgressBarAndStatus(46, cur, 50); UpdateProgressBarAndStatus(47, cur, 100); m_needsReorder = true; }
		private void OnBoomerCounterChanged(ComponentPlayer p, int cur, int t) { if (p != m_componentPlayer) return; UpdateProgressBarAndStatus(48, cur, 10); UpdateProgressBarAndStatus(49, cur, 25); UpdateProgressBarAndStatus(50, cur, 55); UpdateProgressBarAndStatus(51, cur, 100); m_needsReorder = true; }
		private void OnNormalTameCounterChanged(ComponentPlayer p, int cur, int t) { if (p != m_componentPlayer) return; UpdateProgressBarAndStatus(57, cur, 10); UpdateProgressBarAndStatus(58, cur, 25); UpdateProgressBarAndStatus(59, cur, 50); UpdateProgressBarAndStatus(60, cur, 100); m_needsReorder = true; }
		private void OnBossTameCounterChanged(ComponentPlayer p, int cur, int t) { if (p != m_componentPlayer) return; UpdateProgressBarAndStatus(61, cur, 10); UpdateProgressBarAndStatus(62, cur, 25); UpdateProgressBarAndStatus(63, cur, 50); UpdateProgressBarAndStatus(64, cur, 100); m_needsReorder = true; }
		private void OnGhostTameCounterChanged(ComponentPlayer p, int cur, int t) { if (p != m_componentPlayer) return; UpdateProgressBarAndStatus(65, cur, 10); UpdateProgressBarAndStatus(66, cur, 25); UpdateProgressBarAndStatus(67, cur, 50); UpdateProgressBarAndStatus(68, cur, 100); m_needsReorder = true; }

		private void GetCounterValues(int achievementNumber, out int current, out int target)
		{
			current = 0; target = 0;
			if (m_achievementItems.TryGetValue(achievementNumber, out var item) && item.IsCounter) target = item.CounterTarget;
			switch (achievementNumber)
			{
				case 16: case 17: case 18: current = AchievementsManager.GetInfectedKills(m_componentPlayer); break;
				case 19: case 20: case 21: current = AchievementsManager.GetBossKills(m_componentPlayer); break;
				case 22: case 23: case 24: current = AchievementsManager.GetTankKills(m_componentPlayer); break;
				case 25: case 26: case 27: current = AchievementsManager.GetGhostKills(m_componentPlayer); break;
				case 28: case 29: case 30: current = AchievementsManager.GetGhostTankKills(m_componentPlayer); break;
				case 31: case 32: case 33: current = AchievementsManager.GetBanditKills(m_componentPlayer); break;
				case 34: case 35: case 36: case 75: current = AchievementsManager.GetHeals(m_componentPlayer); break;
				case 38: case 39: case 40: current = AchievementsManager.GetPirateKills(m_componentPlayer); break;
				case 44: case 45: case 46: case 47: current = AchievementsManager.GetFlyingKills(m_componentPlayer); break;
				case 48: case 49: case 50: case 51: current = AchievementsManager.GetBoomerKills(m_componentPlayer); break;
				case 57: case 58: case 59: case 60: current = AchievementsManager.GetNormalTames(m_componentPlayer); break;
				case 61: case 62: case 63: case 64: current = AchievementsManager.GetBossTames(m_componentPlayer); break;
				case 65: case 66: case 67: case 68: current = AchievementsManager.GetGhostTames(m_componentPlayer); break;
			}
			if (target == 0)
			{
				switch (achievementNumber)
				{
					case 16: case 25: case 31: case 34: case 38: case 44: case 48: case 57: case 61: case 65: target = 10; break;
					case 17: case 26: case 32: case 35: case 39: case 45: case 49: case 58: case 62: case 66: target = 25; break;
					case 18: case 27: case 33: case 36: case 40: case 47: case 51: case 60: case 64: case 68: target = 100; break;
					case 19: case 22: case 28: target = 10; break;
					case 20: case 23: case 29: target = 50; break;
					case 21: case 24: case 30: target = 100; break;
					case 46: target = 50; break;
					case 50: target = 55; break;
					case 59: case 63: case 67: target = 50; break;
					case 75: target = 50; break;
				}
			}
		}

		private float GetAchievementProgress(int number)
		{
			// Misma logica que antes, pero usando el target real del item cuando existe.
			GetCounterValues(number, out int current, out int target);
			if (target <= 0) return 0f;
			if (AchievementsManager.IsAchievementUnlocked(m_componentPlayer, number)) return 1f;
			return Math.Clamp((float)current / target, 0f, 0.999f);
		}

		// Mide con el mismo font que dibuja el Label (VectorFont/DefaultChain).
		// Antes media con BitmapFont, que es mas angosto, y por eso en es-419/zh
		// el texto real necesitaba mas lineas de las calculadas y se cortaba.
		// No toca el JSON y no usa \n: el JSON sigue sin saltos, el wrap lo hace el engine.
		private List<string> WrapText(BitmapFont font, string text, float maxWidth, float fontScale)
		{
			if (string.IsNullOrEmpty(text)) return new List<string> { "" };
			var probe = new LabelWidget { FontScale = fontScale, WordWrap = true, Text = text };
			probe.UpdateLines(maxWidth, 10000f);
			if (probe.m_lines == null || probe.m_lines.Count == 0) return new List<string> { "" };
			return new List<string>(probe.m_lines);
		}

		private float MeasureWrappedHeight(string text, float fontScale, float wrapWidth)
		{
			if (string.IsNullOrEmpty(text)) return new LabelWidget { FontScale = fontScale }.CalculateLineHeight();
			var probe = new LabelWidget { FontScale = fontScale, WordWrap = true, Text = text };
			probe.UpdateLines(wrapWidth, 10000f);
			if (probe.m_linesSize != null) return probe.m_linesSize.Value.Y;
			return probe.CalculateLineHeight();
		}

		// ================= FONDO / STATS / UPDATE =================

		private void ChangeBackground()
		{
			if (m_isBgTransitioning) return;
			m_pendingBgState = (m_backgroundState + 1) % 3;
			m_bgTransitionFactor = 0f;
			m_isBgTransitioning = true;
		}

		private void UpdateBackgroundTransition()
		{
			if (!m_isBgTransitioning) return;
			m_bgTransitionFactor += 6f * MathUtils.Min(Time.FrameDuration, 0.1f);
			if (m_bgTransitionFactor >= 0.5f && m_pendingBgState >= 0)
			{
				m_backgroundState = m_pendingBgState;
				var sub = m_componentPlayer?.Project?.FindSubsystem<SubsystemAchievements>(true);
				if (sub != null) sub.SetBackgroundState(m_backgroundState);
				ApplyBackgroundState();
				m_pendingBgState = -1;
			}
			if (m_bgTransitionFactor >= 1f)
			{
				m_bgTransitionFactor = 1f; m_isBgTransitioning = false;
				base.ColorTransform = Color.White; base.RenderTransform = Matrix.Identity; return;
			}
			float scale;
			if (m_bgTransitionFactor < 0.5f) { float t = m_bgTransitionFactor * 2f; scale = 0.5f + 0.5f * MathF.Pow(1f - t, 0.1f); }
			else { float t = (m_bgTransitionFactor - 0.5f) * 2f; scale = 0.5f + 0.5f * MathF.Pow(t, 0.1f); }
			Vector2 size = base.ActualSize;
			if (size.X > 0f && size.Y > 0f)
				base.RenderTransform = Matrix.CreateTranslation(-size.X / 2f, -size.Y / 2f, 0f) * Matrix.CreateScale(scale, scale, 1f) * Matrix.CreateTranslation(size.X / 2f, size.Y / 2f, 0f);
		}

		private void ApplyBackgroundState()
		{
			switch (m_backgroundState)
			{
				case 0:
					if (m_background != null) { m_background.IsVisible = true; m_background.CenterColor = m_originalCenterColor; m_background.BevelColor = m_originalBevelColor; }
					m_backgroundImageWidget.IsVisible = false; break;
				case 1:
					if (m_background != null) m_background.IsVisible = false;
					m_backgroundImageWidget.IsVisible = true;
					Texture2D found = ContentManager.Get<Texture2D>("Textures/Wallpapers/found");
					if (found != null) m_backgroundImageWidget.Subtexture = new Subtexture(found, Vector2.Zero, Vector2.One);
					break;
				case 2:
					if (m_background != null) { m_background.IsVisible = true; m_background.CenterColor = new Color(0, 0, 0, 80); m_background.BevelColor = new Color(0, 0, 0, 80); }
					m_backgroundImageWidget.IsVisible = false; break;
			}
		}

		private void UpdateStatistics()
		{
			if (m_componentPlayer?.Project == null) return;
			var sub = m_componentPlayer.Project.FindSubsystem<SubsystemAchievements>(true);
			if (sub == null) return;
			int unlockedCount = sub.GetUnlockedAchievementCount();
			double pct = m_totalAchievements > 0 ? Math.Round((double)unlockedCount / m_totalAchievements * 100.0, 1) : 0.0;
			string pctStr = pct == Math.Truncate(pct) ? ((int)pct) + "%" : pct.ToString("F1") + "%";
			if (m_progressLabel != null) m_progressLabel.Text = LanguageControl.Get("AchievementsMessages", 6) + ": " + pctStr;
			if (m_unlockedLabel != null) m_unlockedLabel.Text = LanguageControl.Get("AchievementsMessages", 7) + ": " + unlockedCount + "/" + m_totalAchievements;
		}

		private void Cleanup()
		{
			SubsystemAchievements.AchievementUnlocked -= OnAnyAchievementUnlocked;
			AchievementsManager.OnInfectedCounterChanged -= OnInfectedCounterChanged;
			AchievementsManager.OnBossCounterChanged -= OnBossCounterChanged;
			AchievementsManager.OnTankCounterChanged -= OnTankCounterChanged;
			AchievementsManager.OnGhostCounterChanged -= OnGhostCounterChanged;
			AchievementsManager.OnGhostTankCounterChanged -= OnGhostTankCounterChanged;
			AchievementsManager.OnBanditCounterChanged -= OnBanditCounterChanged;
			AchievementsManager.OnHealCounterChanged -= OnHealCounterChanged;
			AchievementsManager.OnPirateCounterChanged -= OnPirateCounterChanged;
			AchievementsManager.OnFlyingCounterChanged -= OnFlyingCounterChanged;
			AchievementsManager.OnBoomerCounterChanged -= OnBoomerCounterChanged;
			AchievementsManager.OnNormalTameCounterChanged -= OnNormalTameCounterChanged;
			AchievementsManager.OnBossTameCounterChanged -= OnBossTameCounterChanged;
			AchievementsManager.OnGhostTameCounterChanged -= OnGhostTameCounterChanged;
		}

		public override void Update()
		{
			UpdateBackgroundTransition();
			UpdateStatistics();
			if (m_needsReorder) { ReorderAchievements(); m_needsReorder = false; }

			float hue = (float)((Time.RealTime * 30.0) % 360.0);
			Color rainbow = new Color(Color.HsvToRgb(new Vector3(hue, 1f, 1f)));
			foreach (var kvp in m_achievementItems)
				if (kvp.Value.IsPremium && kvp.Value.TitleLabel != null) kvp.Value.TitleLabel.Color = rainbow;

			if (m_closeButton != null && m_closeButton.IsClicked)
			{
				Cleanup();
				if (m_componentPlayer?.ComponentGui != null) m_componentPlayer.ComponentGui.ModalPanelWidget = null;
				return;
			}

			if (m_paintButton != null && m_paintButton.IsClicked && !m_isBgTransitioning)
				ChangeBackground();

			if (CheckFilterClick(m_filterAllButton, AchievementFilter.All) ||
				CheckFilterClick(m_filterCompletedButton, AchievementFilter.Completed) ||
				CheckFilterClick(m_filterPendingButton, AchievementFilter.Pending) ||
				CheckFilterClick(m_filterClaimableButton, AchievementFilter.Claimable))
			{
				UpdateFilterButtonStyles();
				ReorderAchievements();
			}

			// FESTIVAL - botón abre diálogo estilo EditSign, no panel encima.
			UpdateFestivalButtonVisibility();
			if (m_festivalButton != null && m_festivalButton.IsVisible && m_festivalButton.IsClicked)
			{
				if (m_componentPlayer?.GuiWidget != null)
					DialogsManager.ShowDialog(m_componentPlayer.GuiWidget, new FestivalConfigDialog(m_componentPlayer));
			}

			// RECOMPENSAS
			if (!m_isBgTransitioning)
			{
				foreach (var kvp in m_achievementItems)
				{
					var btn = kvp.Value.ClaimButton;
					if (btn == null || !btn.IsClicked || !btn.IsEnabled) continue;
					if (!(btn.Tag is AchievementButtonData data)) continue;

					bool success = AchievementsManager.ClaimAchievementReward(
						m_componentPlayer, kvp.Key, data.RewardAmount);

					if (success)
					{
						btn.IsEnabled = false;
						btn.Color = Color.Gray;

						m_componentPlayer.ComponentGui.DisplaySmallMessage(
							LanguageControl.Get("AchievementsMessages", 3),
							Color.Green, false, true);

						var audio = m_componentPlayer.Project.FindSubsystem<SubsystemAudio>(true);
						if (audio != null)
							audio.PlaySound(
								"Audio/UI/success", 1f, 0f,
								m_componentPlayer.ComponentBody.Position, 10f, false);

						m_needsReorder = true;
					}
				}
			}
		}

		private void CreateFestivalButton()
		{
			if (m_festivalButton != null) return;
			m_festivalButton = new BevelledButtonWidget
			{
				Text = LanguageControl.Get(fName, 10),
				Size = new Vector2(110f * m_scaleX, 42f * m_scaleY),
				FontScale = 0.7f * m_fontScale,
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				CenterColor = new Color(100, 0, 150),
				BevelColor = new Color(150, 100, 220),
				IsVisible = false
			};
			var filtersRow = Children.Find<StackPanelWidget>("FiltersRow", true);
			if (filtersRow != null)
			{
				filtersRow.Children.Add(new CanvasWidget { Size = new Vector2(8f * m_scaleX, 0) });
				filtersRow.Children.Add(m_festivalButton);
			}
			else
			{
				Children.Add(m_festivalButton);
			}
		}

		private void UpdateFestivalButtonVisibility()
		{
			if (m_festivalButton == null) return;

			var sub = m_componentPlayer?.Project?.FindSubsystem<SubsystemAchievements>(true);
			if (sub == null) { m_festivalButton.IsVisible = false; return; }

			bool allDone = m_totalAchievements > 0 && sub.GetUnlockedAchievementCount() >= m_totalAchievements;
			bool active = AchievementsManager.IsCelebrationActive;
			bool pending = AchievementsManager.IsFestivalConfigPending;
			bool played = AchievementsManager.FestivalPlayed;
			bool congratsShown = AchievementsManager.FestivalCongratsShown;

			// El botón permanece visible SIEMPRE que:
			//   - todos los logros estén completos, Y
			//   - el ciclo del festival haya empezado en algún momento
			//     (felicitación mostrada, pendiente, activo o ya jugado).
			//
			// Así NO desaparece al pulsar "Empezar fiesta" (antes se ocultaba porque
			// la condición previa era pending && !active, y al pulsar pending pasaba
			// a false y active a true simultáneamente).
			bool cycleStarted = congratsShown || pending || active || played;
			m_festivalButton.IsVisible = allDone && cycleStarted;

			// Color (CenterColor + BevelColor) coherente:
			//   - Durante la fiesta: DORADO.
			//   - Fuera de la fiesta (incluido justo después de que termine la música,
			//     o si se cancela): MORADO ORIGINAL.
			if (active)
			{
				m_festivalButton.CenterColor = new Color(150, 120, 0);
				m_festivalButton.BevelColor = new Color(220, 180, 40);
			}
			else
			{
				m_festivalButton.CenterColor = new Color(100, 0, 150);
				m_festivalButton.BevelColor = new Color(150, 100, 220);
			}
		}

		private bool CheckFilterClick(BevelledButtonWidget button, AchievementFilter filter)
		{
			if (button != null && button.IsClicked && m_currentFilter != filter) { m_currentFilter = filter; return true; }
			return false;
		}

		private class AchievementButtonData { public int AchievementNumber; public int RewardAmount; public BevelledButtonWidget ClaimButton; }
		private class AchievementSortData { public int Number; public bool Unlocked; public float Progress; public long UnlockTime; }

		private class AchievementItemData
		{
			public CanvasWidget Container;
			public LabelWidget TitleLabel;
			public LabelWidget StatusLabel;
			public LabelWidget DescriptionLabel;
			public string BaseDescription;
			public BevelledButtonWidget ClaimButton;
			public ProgressBarWidget ProgressBar;
			public LabelWidget CountLabel;
			public bool IsPremium;
			public bool IsCounter;
			public int CounterTarget;
			public int RewardAmount;
		}

	}
}
