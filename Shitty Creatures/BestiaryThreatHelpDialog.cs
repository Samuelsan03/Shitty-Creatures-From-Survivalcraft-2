using System.Xml.Linq;
using Engine;

namespace Game
{
	public class BestiaryThreatHelpDialog : Dialog
	{
		private ButtonWidget m_okButton;
		private LabelWidget m_titleWidget;
		private LabelWidget m_introWidget;
		private LabelWidget m_footerWidget;
		private StackPanelWidget m_threatListWidget;
		private ScrollPanelWidget m_scrollPanel;

		public BestiaryThreatHelpDialog()
		{
			XElement node = ContentManager.Get<XElement>("Dialogs/BestiaryThreatHelpDialog");
			LoadContents(this, node);

			m_titleWidget = Children.Find<LabelWidget>("BestiaryThreatHelpDialog.Title", true);
			m_introWidget = Children.Find<LabelWidget>("BestiaryThreatHelpDialog.Intro", true);
			m_footerWidget = Children.Find<LabelWidget>("BestiaryThreatHelpDialog.Footer", true);
			m_threatListWidget = Children.Find<StackPanelWidget>("BestiaryThreatHelpDialog.ThreatList", true);
			m_okButton = Children.Find<ButtonWidget>("BestiaryThreatHelpDialog.OkButton", true);
			m_scrollPanel = Children.Find<ScrollPanelWidget>("BestiaryThreatHelpDialog.ScrollPanel", true);
			m_scrollPanel.ScrollPosition = 0f;

			m_titleWidget.Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", 10);
			m_introWidget.Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", 11);
			m_footerWidget.Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", 18);
			m_okButton.Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", 12);

			m_threatListWidget.Children.Clear();
			for (int i = 0; i < 5; i++)
			{
				BestiaryThreatLevel level = (BestiaryThreatLevel)i;

				LabelWidget nameWidget = new LabelWidget
				{
					Text = BestiaryInfectedScreen.GetThreatName(level),
					Color = BestiaryInfectedScreen.GetThreatColor(level),
					Margin = new Vector2(0f, 6f),
					HorizontalAlignment = WidgetAlignment.Near,
					VerticalAlignment = WidgetAlignment.Center
				};

				LabelWidget descriptionWidget = new LabelWidget
				{
					// CAMBIO AQUÍ: Lee del array "ThreatDescriptions" usando el índice (i)
					Text = LanguageControl.Get("ContentWidgets", "BestiaryInfectedScreen", "ThreatDescriptions", i.ToString()),
					Color = new Color(210, 230, 210, 255),
					Margin = new Vector2(12f, 0f),
					HorizontalAlignment = WidgetAlignment.Stretch,
					VerticalAlignment = WidgetAlignment.Center,
					WordWrap = true
				};

				StackPanelWidget row = new StackPanelWidget
				{
					Direction = LayoutDirection.Vertical,
					HorizontalAlignment = WidgetAlignment.Stretch,
					Children =
					{
						nameWidget,
						descriptionWidget
					}
				};

				m_threatListWidget.Children.Add(row);
			}
		}

		public override void Update()
		{
			if (base.Input.Cancel || base.Input.Back || m_okButton.IsClicked)
			{
				DialogsManager.HideDialog(this);
				return;
			}

			if (base.Input.Ok)
			{
				DialogsManager.HideDialog(this);
			}
		}
	}
}
