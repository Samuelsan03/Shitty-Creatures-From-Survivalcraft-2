using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Engine;
using Engine.Graphics;

namespace Game
{
	// Guia del jugador: libro por capitulos.
	// Sin lista lateral (eso era ReleasesScreen): contenido a pantalla
	// completa y barra inferior de capitulos. Cada capitulo es una pagina.
	public class GuideScreen : Screen
	{
		private ScrollPanelWidget m_scrollPanel;
		private StackPanelWidget m_infoPanel;
		private readonly List<BevelledButtonWidget> m_chapterButtons = new List<BevelledButtonWidget>();
		private int m_chapter = -1;
		private readonly List<GuideTopic> m_topics = new List<GuideTopic>();
		private int m_topic = 0;

		// La guia NO es solo de las Tumbas Moradas: es del mod.
		// Cada tema nuevo se agrega como un GuideTopic mas en el
		// constructor, con sus capitulos y su color. Por ahora hay uno.
		private class GuideChapter
		{
			public int TitleKey;
			public Action Build;
		}

		private class GuideTopic
		{
			public int TitleKey;
			public Color Accent;
			public Color AccentLight;
			public Color AccentDark;
			public readonly List<GuideChapter> Chapters = new List<GuideChapter>();
		}

		private GuideTopic Topic { get { return this.m_topics[this.m_topic]; } }

		private static readonly Color Purple = new Color(128, 0, 255);
		private static readonly Color PurpleLight = new Color(200, 160, 255);
		private static readonly Color PurpleDark = new Color(30, 12, 54);
		private static readonly Color PurpleDeep = new Color(18, 8, 32);
		private static readonly Color TextColor = new Color(232, 226, 245);
		private static readonly Color CaptionColor = new Color(170, 155, 200);


		public GuideScreen()
		{
			XElement node = ContentManager.Get<XElement>("Screens/GuideScreen");
			this.LoadContents(this, node);

			this.Children.Find<LabelWidget>("TopBar.Label", true).Text =
				LanguageControl.Get("GuideScreen", 1);

			this.m_scrollPanel = this.Children.Find<ScrollPanelWidget>("ScrollPanel", true);
			this.m_infoPanel = this.Children.Find<StackPanelWidget>("GuideInfoPanel", true);

			foreach (string name in new[] { "GuideBackground", "ChapterBarBackground" })
			{
				BevelledRectangleWidget background =
					this.Children.Find<BevelledRectangleWidget>(name, true);
				background.BevelColor = Purple;
				background.CenterColor = PurpleDark;
			}

			// Tema 1: Las Tumbas Moradas. Cuando el mod crezca, aqui
			// se registra el tema nuevo y ya.
			GuideTopic tumbas = new GuideTopic
			{
				TitleKey = 2,
				Accent = Purple,
				AccentLight = PurpleLight,
				AccentDark = PurpleDark
			};
			tumbas.Chapters.Add(new GuideChapter { TitleKey = 2, Build = this.BuildIntro });
			tumbas.Chapters.Add(new GuideChapter { TitleKey = 4, Build = this.BuildPortal });
			tumbas.Chapters.Add(new GuideChapter { TitleKey = 10, Build = this.BuildZones });
			tumbas.Chapters.Add(new GuideChapter { TitleKey = 18, Build = this.BuildWhisperAndTombstones });
			tumbas.Chapters.Add(new GuideChapter { TitleKey = 22, Build = this.BuildSealsAndAltar });
			tumbas.Chapters.Add(new GuideChapter { TitleKey = 29, Build = this.BuildDeath });
			this.m_topics.Add(tumbas);

			this.BuildChapterBar();

			this.ShowChapter(0);
		}


		// Barra en 2 filas de 3: en una fila el espanol no cabia
		// (en chino si, por eso ahi se veia bien). Todas las pestanas
		// usan el MISMO FontScale, calculado desde el titulo mas
		// largo del idioma actual, para que la letra quede pareja.
		private void BuildChapterBar()
		{
			StackPanelWidget bar = this.Children.Find<StackPanelWidget>("ChapterBar", true);
			bar.Children.Clear();
			this.m_chapterButtons.Clear();

			int longest = 0;
			foreach (GuideChapter chapter in this.Topic.Chapters)
			{
				longest = Math.Max(longest, LanguageControl.Get("GuideScreen", chapter.TitleKey).Length);
			}
			float fontScale = longest <= 12 ? 0.85f : longest <= 22 ? 0.8f : longest <= 28 ? 0.65f : 0.55f;

			const int perRow = 3;
			for (int rowStart = 0; rowStart < this.Topic.Chapters.Count; rowStart += perRow)
			{
				if (rowStart > 0)
				{
					bar.Children.Add(new CanvasWidget { Size = new Vector2(0f, 8f) });
				}
				StackPanelWidget row = new StackPanelWidget { Direction = LayoutDirection.Horizontal };
				for (int i = rowStart; i < Math.Min(rowStart + perRow, this.Topic.Chapters.Count); i++)
				{
					if (i > rowStart)
					{
						row.Children.Add(new CanvasWidget { Size = new Vector2(8f, 0f) });
					}
					BevelledButtonWidget button = new BevelledButtonWidget
					{
						Size = new Vector2(float.PositiveInfinity, 56f),
						Text = LanguageControl.Get("GuideScreen", this.Topic.Chapters[i].TitleKey),
						FontScale = fontScale
					};
					row.Children.Add(button);
					this.m_chapterButtons.Add(button);
				}
				bar.Children.Add(row);
			}
		}

		public override void Enter(object[] parameters)
		{
			this.m_scrollPanel.ScrollPosition = 0f;
		}

		public override void Update()
		{
			for (int i = 0; i < this.m_chapterButtons.Count; i++)
			{
				if (this.m_chapterButtons[i].IsClicked)
				{
					this.ShowChapter(i);
				}
			}
			if (base.Input.Back || base.Input.Cancel ||
				this.Children.Find<ButtonWidget>("TopBar.Back", true).IsClicked)
			{
				ScreensManager.SwitchScreen(ScreensManager.PreviousScreen, Array.Empty<object>());
			}
		}

		private void ShowChapter(int chapter)
		{
			if (chapter == this.m_chapter)
			{
				return;
			}
			this.m_chapter = chapter;

			// La pestana activa se tiñe morada; el resto queda oscura.
			for (int i = 0; i < this.m_chapterButtons.Count; i++)
			{
				bool active = i == chapter;
				this.m_chapterButtons[i].CenterColor = active ? this.Topic.Accent : PurpleDeep;
				this.m_chapterButtons[i].BevelColor = active ? this.Topic.AccentLight : this.Topic.Accent;
				this.m_chapterButtons[i].Color = active ? Color.White : this.Topic.AccentLight;
			}

			this.m_infoPanel.Children.Clear();
			this.m_scrollPanel.ScrollPosition = 0f;

			this.Topic.Chapters[chapter].Build();
			this.AddSpacer(28f);
		}

		// ---------- Capitulos ----------

		private void BuildIntro()
		{
			this.AddImage("Textures/Tutorial/tumba morada", 760f, 428f, string.Empty);
			this.AddTitle(LanguageControl.Get("GuideScreen", 2));
			this.AddText(LanguageControl.Get("GuideScreen", 3));
		}

		private void BuildPortal()
		{
			this.AddTitle(LanguageControl.Get("GuideScreen", 4));
			this.AddStep(1, LanguageControl.Get("GuideScreen", 5));
			this.AddImage("Textures/Tutorial/portal 2", 420f, 420f, LanguageControl.Get("GuideScreen", 6));
			this.AddStep(2, LanguageControl.Get("GuideScreen", 7));
			this.AddImage("Textures/Tutorial/portal 1", 420f, 420f, LanguageControl.Get("GuideScreen", 8));
			this.AddStep(3, LanguageControl.Get("GuideScreen", 9));
		}

		private void BuildZones()
		{
			this.AddTitle(LanguageControl.Get("GuideScreen", 10));
			this.AddText(LanguageControl.Get("GuideScreen", 11));
			this.AddZone(LanguageControl.Get("GuideScreen", 12), BossName(ComponentTumbasMoradasBehavior.Type.LiderCalavericoSupremo),
				"Textures/Tutorial/marmol", LanguageControl.Get("GuideScreen", 13));
			this.AddZone(LanguageControl.Get("GuideScreen", 14), BossName(ComponentTumbasMoradasBehavior.Type.LaMuerteX),
				"Textures/Tutorial/arcilla", LanguageControl.Get("GuideScreen", 15));
			this.AddZone(LanguageControl.Get("GuideScreen", 16), BossName(ComponentTumbasMoradasBehavior.Type.ElSenorDeLasTumbasMoradas),
				"Textures/Tutorial/basalto", LanguageControl.Get("GuideScreen", 17));
		}

		private void BuildWhisperAndTombstones()
		{
			this.AddTitle(LanguageControl.Get("GuideScreen", 18));
			this.AddText(LanguageControl.Get("GuideScreen", 19));
			this.AddHeading(LanguageControl.Get("GuideScreen", 20));
			this.AddText(LanguageControl.Get("GuideScreen", 21));
		}

		private void BuildSealsAndAltar()
		{
			this.AddTitle(LanguageControl.Get("GuideScreen", 22));
			this.AddText(string.Format(LanguageControl.Get("GuideScreen", 23),
				BossName(ComponentTumbasMoradasBehavior.Type.LiderCalavericoSupremo),
				BossName(ComponentTumbasMoradasBehavior.Type.LaMuerteX),
				BossName(ComponentTumbasMoradasBehavior.Type.ElSenorDeLasTumbasMoradas)));
			this.AddHeading(LanguageControl.Get("GuideScreen", 24));
			this.AddText(LanguageControl.Get("GuideScreen", 25));
			this.AddImage("Textures/Tutorial/altar 1", 560f, 315f, LanguageControl.Get("GuideScreen", 26));
			this.AddText(string.Format(LanguageControl.Get("GuideScreen", 27),
				BossName(ComponentTumbasMoradasBehavior.Type.LiderCalavericoSupremoAlfa)));
			this.AddImage("Textures/Tutorial/altar 2", 560f, 315f, LanguageControl.Get("GuideScreen", 28));
		}

		private void BuildDeath()
		{
			this.AddTitle(LanguageControl.Get("GuideScreen", 29));
			this.AddText(LanguageControl.Get("GuideScreen", 30));
			this.AddText(LanguageControl.Get("GuideScreen", 31));
			this.AddText(LanguageControl.Get("GuideScreen", 32));
			this.AddText(LanguageControl.Get("GuideScreen", 33));
		}

		private static string BossName(ComponentTumbasMoradasBehavior.Type type)
		{
			return LanguageControl.GetDatabase("DisplayName", type.ToString());
		}

		// ---------- Piezas ----------

		private void AddSpacer(float height)
		{
			this.m_infoPanel.Children.Add(new CanvasWidget { Size = new Vector2(0f, height) });
		}

		private void AddTitle(string text)
		{
			this.AddSpacer(6f);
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
			this.AddDivider();
			this.AddSpacer(16f);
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
			this.AddDivider();
			this.AddSpacer(12f);
		}

		private void AddDivider()
		{
			this.m_infoPanel.Children.Add(new RectangleWidget
			{
				Size = new Vector2(760f, 3f),
				HorizontalAlignment = WidgetAlignment.Center,
				FillColor = Purple,
				OutlineColor = Color.Transparent
			});
		}

		private void AddText(string text)
		{
			this.m_infoPanel.Children.Add(new LabelWidget
			{
				Text = text,
				Color = TextColor,
				WordWrap = true
			});
			this.AddSpacer(10f);
		}

		// Paso numerado del portal: numero grande a la izquierda, texto a la derecha.
		private void AddStep(int number, string text)
		{
			StackPanelWidget row = new StackPanelWidget { Direction = LayoutDirection.Horizontal };
			row.Children.Add(new LabelWidget
			{
				Text = number.ToString(),
				FontScale = 2.2f,
				Color = Purple,
				VerticalAlignment = WidgetAlignment.Near
			});
			row.Children.Add(new CanvasWidget { Size = new Vector2(18f, 0f) });
			row.Children.Add(new LabelWidget
			{
				Text = text,
				Color = TextColor,
				WordWrap = true,
				VerticalAlignment = WidgetAlignment.Center
			});
			this.m_infoPanel.Children.Add(row);
			this.AddSpacer(12f);
		}

		private void AddZone(string format, string boss, string texture, string caption)
		{
			this.AddSpacer(10f);
			this.AddText(string.Format(format, boss));
			this.AddImage(texture, 560f, 315f, caption);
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
			this.AddSpacer(14f);
		}
	}
}
