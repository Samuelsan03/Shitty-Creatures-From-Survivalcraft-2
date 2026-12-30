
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

		public GuideScreen()
		{
			XElement node = ContentManager.Get<XElement>("Screens/GuideScreen");
			this.LoadContents(this, node);
			this.m_scrollPanel = this.Children.Find<ScrollPanelWidget>("ScrollPanel", true);
			this.m_guideListPanel = this.Children.Find<ListPanelWidget>("GuideList", true);
			this.m_infoPanel = this.Children.Find<StackPanelWidget>("GuideInfoPanel", true);

			this.m_guideListPanel.ItemWidgetFactory = delegate (object item)
			{
				return new LabelWidget
				{
					Text = item as string,
					FontScale = 0.9f,
					VerticalAlignment = WidgetAlignment.Center,
					Margin = new Vector2(15f, 0f)
				};
			};

			this.m_guideListPanel.AddItem("Las Tumbas Moradas");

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

		private void AddTitle(string text)
		{
			this.m_infoPanel.Children.Add(new LabelWidget
			{
				Text = text,
				FontScale = 1.8f,
				HorizontalAlignment = WidgetAlignment.Center,
				TextAnchor = TextAnchor.HorizontalCenter,
				WordWrap = true
			});

			this.m_infoPanel.Children.Add(new CanvasWidget { Size = new Vector2(0f, 10f) });
		}

		private void AddHeading(string text)
		{
			this.m_infoPanel.Children.Add(new CanvasWidget { Size = new Vector2(0f, 18f) });

			this.m_infoPanel.Children.Add(new LabelWidget
			{
				Text = text,
				FontScale = 1.3f,
				Color = new Color(200, 160, 255),
				WordWrap = true
			});

			this.m_infoPanel.Children.Add(new CanvasWidget { Size = new Vector2(0f, 6f) });
		}

		private void AddText(string text)
		{
			this.m_infoPanel.Children.Add(new LabelWidget
			{
				Text = text,
				Color = new Color(224, 224, 224),
				WordWrap = true
			});
		}

		private void AddImage(string texture, float width, float height)
		{
			this.m_infoPanel.Children.Add(new CanvasWidget { Size = new Vector2(0f, 8f) });

			this.m_infoPanel.Children.Add(new RectangleWidget
			{
				Size = new Vector2(width, height),
				HorizontalAlignment = WidgetAlignment.Center,
				TextureLinearFilter = true,
				Subtexture = ContentManager.Get<Subtexture>(texture),
				OutlineColor = Color.Transparent,
				FillColor = Color.White,
				BlendState = BlendState.NonPremultiplied
			});

			this.m_infoPanel.Children.Add(new CanvasWidget { Size = new Vector2(0f, 8f) });
		}

		private void AddImagePlaceholder(string text, float width, float height)
		{
			this.m_infoPanel.Children.Add(new CanvasWidget { Size = new Vector2(0f, 8f) });

			CanvasWidget placeholder = new CanvasWidget
			{
				Size = new Vector2(width, height),
				HorizontalAlignment = WidgetAlignment.Center,
				Children =
				{
					new LabelWidget
					{
						Text = text,
						HorizontalAlignment = WidgetAlignment.Center,
						VerticalAlignment = WidgetAlignment.Center,
						TextAnchor = TextAnchor.HorizontalCenter,
						WordWrap = true,
						Color = new Color(180, 180, 180)
					}
				}
			};

			this.m_infoPanel.Children.Add(placeholder);
			this.m_infoPanel.Children.Add(new CanvasWidget { Size = new Vector2(0f, 8f) });
		}

		private void BuildTumbasMoradas()
		{
			this.m_infoPanel.Children.Clear();

			this.AddTitle("Las Tumbas Moradas");

			this.AddText("Las Tumbas Moradas son otra dimension: un mundo de marmol, arcilla y basalto morado, lleno de lapidas y con su propia faccion esperandote adentro. No se entra muriendo. Se entra construyendo el portal, y se vuelve por el mismo portal cuando quieras.");

			this.AddImage("Textures/Tutorial/tumba morada", 560f, 315f);

			this.AddHeading("Como hacer el portal");

			this.AddText("Primero el marco: un cuadrado de marmol de 5x5, hueco por dentro, con 4 lapidas normales encima del marco, una en cada punto cardinal: norte, sur, este y oeste.");
			this.AddImage("Textures/Tutorial/portal 2", 420f, 420f);

			this.AddText("Despues el centro: rellena el hueco de 3x3 con bloques cubo pintables y pintalos de morado con la cubeta de pintura morada. Al completarse el ritual, el centro se convierte en un charco morado.");
			this.AddImage("Textures/Tutorial/portal 1", 420f, 420f);

			this.AddText("Metete al charco y dejate hundir: asi cruzas. El portal funciona en los dos sentidos, no se gasta, y las criaturas y los objetos tirados tambien pueden cruzar si caen al charco. Al llegar apareces junto al portal del otro lado, en la superficie.");

			this.AddHeading("Las zonas");

			this.AddText("El suelo te dice en que zona estas:\n\n- Marmol: la zona de entrada, donde aparece el portal. Ahi manda el Lider Calaverico Supremo.\n- Arcilla: el cementerio. Ahi manda La Muerte X.\n- Basalto: la zona dura. Ahi manda El Senor de las Tumbas Moradas.\n\nAdemas, cada zona tiene sus minions, versiones debilitadas del jefe de la zona que aparecen cerca de ti.");

			this.AddText("Zona de marmol:");
			this.AddImage("Textures/Tutorial/marmol", 560f, 315f);

			this.AddText("Zona de arcilla:");
			this.AddImage("Textures/Tutorial/arcilla", 560f, 315f);

			this.AddText("Zona de basalto:");
			this.AddImage("Textures/Tutorial/basalto", 560f, 315f);

			this.AddHeading("La hora del susurro");

			this.AddText("Cada 5 a 7 minutos llega la hora del susurro: un minuto de oscuridad y niebla cerrada, con aura morada alrededor tuyo. Fuera del evento queda una niebla suave permanente. Si no ves nada, no es tu pantalla: es el susurro.");

			this.AddHeading("Las lapidas");

			this.AddText("Romper lapidas dentro de las Tumbas Moradas tiene consecuencias: puede salir un epitafio, un drop, una emboscada o una marca. Es una sola vez por lapida, asi que poner y romper lapidas no farmea nada.");

			this.AddHeading("Los sellos");

			this.AddText("Cada jefe guarda el sello de su zona. Para romperlo hay que matar al jefe dentro de su propia zona: el Lider en el marmol, La Muerte X en la arcilla y El Senor en el basalto. Matarlo fuera de su zona no cuenta. Son 3 sellos en total.");

			this.AddHeading("El altar final");

			this.AddText("En la zona de basalto hay un altar: una plataforma de 3x3 de basalto morado rodeada de piso morado.");
			this.AddImage("Textures/Tutorial/altar 1", 560f, 315f);

			this.AddText("Con los 3 sellos rotos, pon 4 lapidas en los puntos cardinales sobre el piso morado que rodea la plataforma. El altar consume los sellos y las lapidas, e invoca al Lider Calaverico Supremo Alfa encima de la plataforma. Para repetirlo hay que romper los sellos otra vez.");
			this.AddImage("Textures/Tutorial/altar 2", 560f, 315f);

			this.AddHeading("Morir y dormir");

			this.AddText("Tu spawn es de cada mundo y cruzar el portal no lo cambia.\n\nSi mueres en las Tumbas Moradas sin haber dormido ahi, las tumbas te expulsan: regresas muerto a tu spawn del mundo original y reapareces como siempre.\n\nSi duermes en una cama dentro de las Tumbas Moradas, ese pasa a ser tu spawn ahi: al morir reapareces en esa cama y ya no te expulsan.\n\nEn modo Cruel no hay expulsion ni regreso: morir es morir.");

			this.m_infoPanel.Children.Add(new CanvasWidget { Size = new Vector2(0f, 24f) });
		}
	}
}
