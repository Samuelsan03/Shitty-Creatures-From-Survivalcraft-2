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

			// Botón Entendido / Aceptar se adapta al idioma
			BevelledButtonWidget okButton = (BevelledButtonWidget)m_okButton;
			if (okButton.Font != null)
			{
				float textWidth = okButton.Font.MeasureText(okButton.Text, new Vector2(okButton.FontScale), Vector2.Zero).X;
				float buttonWidth = MathUtils.Max(160f, MathUtils.Min(520f, textWidth + 48f));
				okButton.Size = new Vector2(buttonWidth, 60f);
			}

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

			// Sección de jefes, siempre visible en la ayuda, con alerta
			StackPanelWidget bossTitleRow = new StackPanelWidget
			{
				Direction = LayoutDirection.Horizontal,
				HorizontalAlignment = WidgetAlignment.Center,
				VerticalAlignment = WidgetAlignment.Center,
				Margin = new Vector2(0f, 12f),
				Children =
	{
		new RectangleWidget
		{
			Size = new Vector2(28f),
			Subtexture = ContentManager.Get<Subtexture>("Textures/Gui/NeedToUpdate"),
			FillColor = new Color(255, 255, 255, 255),
			OutlineColor = new Color(0, 0, 0, 0),
			TextureLinearFilter = true,
			TextureAnisotropicFilter = true,
			BlendState = Engine.Graphics.BlendState.NonPremultiplied,
			VerticalAlignment = WidgetAlignment.Center
		},
		new CanvasWidget { Size = new Vector2(8f, 0f) },
		new LabelWidget
		{
			Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", 19),
			Color = new Color(255, 60, 60, 255),
			HorizontalAlignment = WidgetAlignment.Center,
			VerticalAlignment = WidgetAlignment.Center
		},
		new CanvasWidget { Size = new Vector2(8f, 0f) },
		new RectangleWidget
		{
			Size = new Vector2(28f),
			Subtexture = ContentManager.Get<Subtexture>("Textures/Gui/NeedToUpdate"),
			FillColor = new Color(255, 255, 255, 255),
			OutlineColor = new Color(0, 0, 0, 0),
			TextureLinearFilter = true,
			TextureAnisotropicFilter = true,
			BlendState = Engine.Graphics.BlendState.NonPremultiplied,
			VerticalAlignment = WidgetAlignment.Center
		}
	}
			};
			m_threatListWidget.Children.Add(bossTitleRow);

			for (int i = 20; i <= 23; i++)
			{
				LabelWidget bossDescriptionWidget = new LabelWidget
				{
					Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", i),
					Color = new Color(210, 230, 210, 255),
					Margin = new Vector2(12f, 4f),
					HorizontalAlignment = WidgetAlignment.Stretch,
					VerticalAlignment = WidgetAlignment.Center,
					WordWrap = true
				};
				m_threatListWidget.Children.Add(bossDescriptionWidget);
			}

			// Sección de dudas del jugador
			LabelWidget doubtsTitleWidget = new LabelWidget
			{
				Text = LanguageControl.GetContentWidgets("BestiaryInfectedScreen", 24),
				Color = new Color(255, 180, 40, 255),
				Margin = new Vector2(0f, 12f),
				HorizontalAlignment = WidgetAlignment.Near,
				VerticalAlignment = WidgetAlignment.Center
			};
			m_threatListWidget.Children.Add(doubtsTitleWidget);

			for (int i = 25; i <= 35; i += 2)
			{
				LabelWidget questionWidget = new LabelWidget
				{
					Text = LanguageControl.Get("ContentWidgets", "BestiaryInfectedScreen", "QuestionAnswerLabels", "0") + ": " + LanguageControl.GetContentWidgets("BestiaryInfectedScreen", i),
					Color = new Color(220, 255, 210, 255),
					Margin = new Vector2(12f, 6f),
					HorizontalAlignment = WidgetAlignment.Stretch,
					VerticalAlignment = WidgetAlignment.Center,
					WordWrap = true
				};
				m_threatListWidget.Children.Add(questionWidget);

				LabelWidget answerWidget = new LabelWidget
				{
					Text = LanguageControl.Get("ContentWidgets", "BestiaryInfectedScreen", "QuestionAnswerLabels", "1") + ": " + LanguageControl.GetContentWidgets("BestiaryInfectedScreen", i + 1),
					Color = new Color(210, 230, 210, 255),
					Margin = new Vector2(12f, 4f),
					HorizontalAlignment = WidgetAlignment.Stretch,
					VerticalAlignment = WidgetAlignment.Center,
					WordWrap = true
				};
				m_threatListWidget.Children.Add(answerWidget);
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
