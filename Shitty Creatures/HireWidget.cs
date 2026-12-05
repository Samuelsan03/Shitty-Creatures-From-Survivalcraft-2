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
