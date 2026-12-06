using System;
using System.Xml.Linq;
using Engine;
using Engine.Graphics;
using Engine.Media;
using GameEntitySystem;

namespace Game
{
	public class HireWidget : CanvasWidget
	{
		private ComponentPlayer m_player;
		private ComponentHireableNPC m_hireable;
		private SubsystemAudio m_subsystemAudio;

		private BevelledButtonWidget m_hireButton;
		private BevelledButtonWidget m_closeButton;
		private LabelWidget m_titleLabel;
		private LabelWidget m_infoLabel;
		private LabelWidget m_loreLabel;
		private LabelWidget m_playerCoinsLabel;
		private BlockIconWidget m_coinIcon;
		private BlockIconWidget m_playerCoinIcon;
		private ScrollPanelWidget m_loreScrollPanel;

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
			ContainerWidget guiWidget = m_player != null ? m_player.GuiWidget : null;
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



		public HireWidget(ComponentPlayer player, ComponentHireableNPC hireable)
		{
			m_player = player;
			m_hireable = hireable;
			m_subsystemAudio = player.Project.FindSubsystem<SubsystemAudio>(true);

			XElement node = ContentManager.Get<XElement>("Widgets/HireWidget");
			LoadContents(this, node);

			m_titleLabel = Children.Find<LabelWidget>("HireTitleLabel", true);
			m_loreLabel = Children.Find<LabelWidget>("HireLoreLabel", true);
			m_infoLabel = Children.Find<LabelWidget>("HireInfoLabel", true);
			m_playerCoinsLabel = Children.Find<LabelWidget>("PlayerCoinsLabel", true);
			m_hireButton = Children.Find<BevelledButtonWidget>("HireButton", true);
			m_closeButton = Children.Find<BevelledButtonWidget>("CloseButton", true);
			m_coinIcon = Children.Find<BlockIconWidget>("CoinIcon", true);
			m_playerCoinIcon = Children.Find<BlockIconWidget>("PlayerCoinIcon", true);
			m_loreScrollPanel = Children.Find<ScrollPanelWidget>("LoreScrollPanel", true);

			m_titleLabel.Text = LanguageControl.GetContentWidgets("HireWidget", "Title");
			m_hireButton.Text = LanguageControl.GetContentWidgets("HireWidget", "HireButton");

			string loreFormat = LanguageControl.GetContentWidgets("HireWidget", "LoreText");
			m_loreLabel.Text = string.Format(loreFormat, hireable.HirePrice);

			string infoFormat = LanguageControl.GetContentWidgets("HireWidget", "InfoText");
			m_infoLabel.Text = string.Format(infoFormat, hireable.HirePrice);

			int coinBlockIndex = BlocksManager.GetBlockIndex<NuclearCoinBlock>(true);
			int coinValue = Terrain.MakeBlockValue(coinBlockIndex);
			m_coinIcon.Value = coinValue;
			m_playerCoinIcon.Value = coinValue;

			// ScrollPanel por defecto arranca con ScrollPosition = 12 y ScrollSpeed = -70 (auto-scroll inicial).
			// Lo dejamos en 0 para que el lore siempre empiece desde arriba.
			if (m_loreScrollPanel != null)
			{
				m_loreScrollPanel.ScrollPosition = 0f;
				m_loreScrollPanel.ScrollSpeed = 0f;
			}

			ApplyResponsiveLayout();
			UpdatePlayerCoins();
		}

		public override void Update()
		{
			if (!m_hireable.IsAddedToProject || m_player.ComponentHealth.Health == 0f)
			{
				Close();
				return;
			}

			if (m_closeButton.IsClicked)
			{
				Close();
				return;
			}

			UpdatePlayerCoins();

			if (m_hireButton.IsClicked)
			{
				if (m_hireable.TryHire(m_player))
				{
					Close();
				}
			}

			base.Update();
		}

		private void UpdatePlayerCoins()
		{
			int coins = GetPlayerCoins();
			m_playerCoinsLabel.Text = coins.ToString();

			bool canAfford = coins >= m_hireable.HirePrice;
			m_hireButton.IsEnabled = canAfford;

			m_playerCoinsLabel.Color = canAfford ? new Color(255, 210, 80) : new Color(255, 80, 80);
			m_infoLabel.Color = canAfford ? Color.White : new Color(255, 150, 150);
		}

		private int GetPlayerCoins()
		{
			int coinIndex = BlocksManager.GetBlockIndex<NuclearCoinBlock>(true);
			var inventory = m_player.ComponentMiner.Inventory;
			int totalCoins = 0;
			for (int i = 0; i < inventory.SlotsCount; i++)
			{
				int value = inventory.GetSlotValue(i);
				if (Terrain.ExtractContents(value) == coinIndex)
				{
					totalCoins += inventory.GetSlotCount(i);
				}
			}
			return totalCoins;
		}

		private void Close()
		{
			if (ParentWidget != null)
			{
				ParentWidget.Children.Remove(this);
			}
		}
	}
}
