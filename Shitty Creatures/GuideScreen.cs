using System;
using System.Xml.Linq;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class GuideScreen : Screen
	{
		private ScrollPanelWidget m_scrollPanel;
		private ListPanelWidget m_guideListPanel;
		private StackPanelWidget m_infoPanel;

		private static readonly Color Purple = new Color(128, 0, 255);
		private static readonly Color PurpleLight = new Color(200, 160, 255);
		private static readonly Color PurpleDark = new Color(38, 16, 66);
		private static readonly Color TextColor = new Color(232, 226, 245);
		private static readonly Color CaptionColor = new Color(170, 155, 200);

		public GuideScreen()
		{
			XElement node = ContentManager.Get<XElement>("Screens/GuideScreen");
			this.LoadContents(this, node);

			LabelWidget title = this.Children.Find<LabelWidget>("TopBar.Label", true);
			title.Text = LanguageControl.Get("GuideScreen", 1);

			this.m_scrollPanel = this.Children.Find<ScrollPanelWidget>("ScrollPanel", true);
			this.m_guideListPanel = this.Children.Find<ListPanelWidget>("GuideList", true);
			this.m_infoPanel = this.Children.Find<StackPanelWidget>("GuideInfoPanel", true);

			BevelledRectangleWidget listBackground = this.Children.Find<BevelledRectangleWidget>("GuideListBackground", true);
			listBackground.BevelColor = Purple;
			listBackground.CenterColor = PurpleDark;
			BevelledRectangleWidget background = this.Children.Find<BevelledRectangleWidget>("GuideBackground", true);
			background.BevelColor = Purple;
			background.CenterColor = PurpleDark;

			this.m_guideListPanel.ItemWidgetFactory = delegate (object item)
			{
				return new LabelWidget
				{
					Text = item as string,
					FontScale = 0.9f,
					Color = PurpleLight,
					VerticalAlignment = WidgetAlignment.Center,
					Margin = new Vector2(15f, 0f)
				};
			};

			this.m_guideListPanel.AddItem(LanguageControl.Get("GuideScreen", 2));

			this.BuildTumbasMoradas();
		}

		public override void Enter(object[] parameters)
		{
			this.m_scrollPanel.ScrollPosition = 0f;
		}

		public override void Update()
		{
			if (base.Input.Back || base.Input.Cancel || this.Children.Find<ButtonWidget>("TopBar.Back", true).IsClicked)
			{
				ScreensManager.SwitchScreen(ScreensManager.PreviousScreen, Array.Empty<object>());
			}
		}

		private void AddSpacer(float height)
		{
			this.m_infoPanel.Children.Add(new CanvasWidget { Size = new Vector2(0f, height) });
		}

		private void AddTitle(string text)
		{
			this.m_infoPanel.Children.Add(new LabelWidget
			{
				Text = text,
				FontScale = 2f,
				Color = PurpleLight,
				HorizontalAlignment = WidgetAlignment.Center,
				TextAnchor = TextAnchor.HorizontalCenter,
				WordWrap = true
			});
			this.AddSpacer(10f);
		}

		private void AddHeading(string text)
		{
			this.AddSpacer(26f);

			StackPanelWidget header = new StackPanelWidget { Direction = LayoutDirection.Horizontal };
			header.Children.Add(new RectangleWidget
			{
				Size = new Vector2(26f, 26f),
				VerticalAlignment = WidgetAlignment.Center,
				TextureLinearFilter = true,
				Subtexture = ContentManager.Get<Subtexture>("Textures/Gui/RatingStar"),
				OutlineColor = Color.Transparent,
				FillColor = PurpleLight,
				BlendState = BlendState.NonPremultiplied
			});
			header.Children.Add(new CanvasWidget { Size = new Vector2(10f, 0f) });
			header.Children.Add(new LabelWidget
			{
				Text = text,
				FontScale = 1.4f,
				Color = PurpleLight,
				VerticalAlignment = WidgetAlignment.Center,
				WordWrap = true
			});
			this.m_infoPanel.Children.Add(header);

			this.AddSpacer(8f);
			this.m_infoPanel.Children.Add(new RectangleWidget
			{
				Size = new Vector2(760f, 3f),
				HorizontalAlignment = WidgetAlignment.Center,
				FillColor = Purple,
				OutlineColor = Color.Transparent
			});
			this.AddSpacer(12f);
		}

		private void AddText(string text)
		{
			this.m_infoPanel.Children.Add(new LabelWidget
			{
				Text = text,
				Color = TextColor,
				WordWrap = true
			});
			this.AddSpacer(8f);
		}

		private void AddImage(string texture, float width, float height, string caption)
		{
			this.AddSpacer(4f);
			this.m_infoPanel.Children.Add(new RectangleWidget
			{
				Size = new Vector2(width, height),
				HorizontalAlignment = WidgetAlignment.Center,
				TextureLinearFilter = true,
				Subtexture = ContentManager.Get<Subtexture>(texture),
				OutlineColor = Purple,
				FillColor = Color.White,
				BlendState = BlendState.NonPremultiplied
			});
			if (!string.IsNullOrEmpty(caption))
			{
				this.AddSpacer(6f);
				this.m_infoPanel.Children.Add(new LabelWidget
				{
					Text = caption,
					FontScale = 0.85f,
					Color = CaptionColor,
					HorizontalAlignment = WidgetAlignment.Center,
					TextAnchor = TextAnchor.HorizontalCenter,
					WordWrap = true
				});
			}
			this.AddSpacer(12f);
		}

		private void BuildTumbasMoradas()
		{
			this.m_infoPanel.Children.Clear();

			this.AddImage("Textures/Tutorial/tumba morada", 760f, 428f, string.Empty);
			this.AddTitle(LanguageControl.Get("GuideScreen", 2));
			this.AddText(LanguageControl.Get("GuideScreen", 3));

			this.AddHeading(LanguageControl.Get("GuideScreen", 4));
			this.AddText(LanguageControl.Get("GuideScreen", 5));
			this.AddImage("Textures/Tutorial/portal 2", 420f, 420f, LanguageControl.Get("GuideScreen", 6));
			this.AddText(LanguageControl.Get("GuideScreen", 7));
			this.AddImage("Textures/Tutorial/portal 1", 420f, 420f, LanguageControl.Get("GuideScreen", 8));
			this.AddText(LanguageControl.Get("GuideScreen", 9));

			this.AddHeading(LanguageControl.Get("GuideScreen", 10));
			this.AddText(LanguageControl.Get("GuideScreen", 11));
			this.AddText(string.Format(LanguageControl.Get("GuideScreen", 12), LanguageControl.GetDatabase("DisplayName", ComponentTumbasMoradasBehavior.Type.LiderCalavericoSupremo.ToString())));
			this.AddImage("Textures/Tutorial/marmol", 560f, 315f, LanguageControl.Get("GuideScreen", 13));
			this.AddText(string.Format(LanguageControl.Get("GuideScreen", 14), LanguageControl.GetDatabase("DisplayName", ComponentTumbasMoradasBehavior.Type.LaMuerteX.ToString())));
			this.AddImage("Textures/Tutorial/arcilla", 560f, 315f, LanguageControl.Get("GuideScreen", 15));
			this.AddText(string.Format(LanguageControl.Get("GuideScreen", 16), LanguageControl.GetDatabase("DisplayName", ComponentTumbasMoradasBehavior.Type.ElSenorDeLasTumbasMoradas.ToString())));
			this.AddImage("Textures/Tutorial/basalto", 560f, 315f, LanguageControl.Get("GuideScreen", 17));

			this.AddHeading(LanguageControl.Get("GuideScreen", 18));
			this.AddText(LanguageControl.Get("GuideScreen", 19));

			this.AddHeading(LanguageControl.Get("GuideScreen", 20));
			this.AddText(LanguageControl.Get("GuideScreen", 21));

			this.AddHeading(LanguageControl.Get("GuideScreen", 22));
			this.AddText(string.Format(LanguageControl.Get("GuideScreen", 23), LanguageControl.GetDatabase("DisplayName", ComponentTumbasMoradasBehavior.Type.LiderCalavericoSupremo.ToString()), LanguageControl.GetDatabase("DisplayName", ComponentTumbasMoradasBehavior.Type.LaMuerteX.ToString()), LanguageControl.GetDatabase("DisplayName", ComponentTumbasMoradasBehavior.Type.ElSenorDeLasTumbasMoradas.ToString())));

			this.AddHeading(LanguageControl.Get("GuideScreen", 24));
			this.AddText(LanguageControl.Get("GuideScreen", 25));
			this.AddImage("Textures/Tutorial/altar 1", 560f, 315f, LanguageControl.Get("GuideScreen", 26));
			this.AddText(string.Format(LanguageControl.Get("GuideScreen", 27), LanguageControl.GetDatabase("DisplayName", ComponentTumbasMoradasBehavior.Type.LiderCalavericoSupremoAlfa.ToString())));
			this.AddImage("Textures/Tutorial/altar 2", 560f, 315f, LanguageControl.Get("GuideScreen", 28));

			this.AddHeading(LanguageControl.Get("GuideScreen", 29));
			this.AddText(LanguageControl.Get("GuideScreen", 30));
			this.AddText(LanguageControl.Get("GuideScreen", 31));
			this.AddText(LanguageControl.Get("GuideScreen", 32));
			this.AddText(LanguageControl.Get("GuideScreen", 33));

			this.AddSpacer(24f);
		}
	}
}
