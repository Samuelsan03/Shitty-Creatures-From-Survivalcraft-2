using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Engine;

namespace Game
{
	public class GuideScreen : Screen
	{
		private class GuideTopic
		{
			public string Title;
			public string Text;
		}

		private List<GuideTopic> m_topics = new List<GuideTopic>
		{
			new GuideTopic
			{
				Title = "Las Tumbas Moradas",
				Text = "Las Tumbas Moradas son otra dimension: un mundo de marmol, arcilla y basalto cubierto de lapidas, con su propia faccion esperandote adentro.\n\nNo se entra muriendo. Se entra construyendo el portal, y se puede volver cuando quieras por el mismo portal."
			},
			new GuideTopic
			{
				Title = "Como hacer el portal",
				Text = "Necesitas:\n\n- 9 bloques cubo pintables, pintados de morado con la cubeta de pintura morada. Van en un cuadrado de 3x3, ese es el centro.\n- Un marco cuadrado de marmol alrededor del centro, a la misma altura.\n- 4 lapidas normales encima del marco, una en cada punto cardinal: norte, sur, este y oeste.\n\nAl completar el ritual, el centro se convierte en un charco morado. Metete al charco y dejate hundir: asi cruzas.\n\nLas lapidas pueden quedar a distinta altura entre si, no tienen que estar parejas."
			},
			new GuideTopic
			{
				Title = "Cruzar y volver",
				Text = "El portal funciona en los dos sentidos y no se gasta. Puedes cruzar las veces que quieras.\n\nLas criaturas y los objetos tirados tambien pueden cruzar si caen al charco.\n\nAl llegar apareces junto al portal del otro lado, en la superficie. Nada de caer del cielo."
			},
			new GuideTopic
			{
				Title = "Morir y dormir",
				Text = "Tu spawn es de cada mundo y cruzar el portal no lo cambia.\n\nSi mueres en las Tumbas Moradas sin haber dormido ahi, regresas a tu spawn del mundo original.\n\nSi duermes en una cama dentro de las Tumbas Moradas, ese pasa a ser tu spawn ahi: al morir reapareces en esa cama.\n\nEn modo Cruel no hay regreso: morir es morir, como siempre."
			},
			new GuideTopic
			{
				Title = "Las zonas",
				Text = "Las Tumbas Moradas se dividen en tres zonas segun el suelo:\n\n- Marmol: la zona de entrada, donde aparece el portal. La mas tranquila.\n- Arcilla: el cementerio. Ahi manda La Muerte X.\n- Basalto: la zona dura. Ahi manda El Senor.\n\nEl Lider patrulla el marmol y el Alfa recorre marmol y basalto. Si el suelo cambia de material, cambiaste de zona."
			}
		};

		private LabelWidget m_titleLabel;
		private MarkdownWidget m_textLabel;
		private ScrollPanelWidget m_scrollPanel;
		private ListPanelWidget m_guideListPanel;

		public GuideScreen()
		{
			XElement node = ContentManager.Get<XElement>("Screens/GuideScreen");
			this.LoadContents(this, node);
			this.m_titleLabel = this.Children.Find<LabelWidget>("GuideTitle", true);
			this.m_textLabel = this.Children.Find<MarkdownWidget>("GuideText", true);
			this.m_scrollPanel = this.Children.Find<ScrollPanelWidget>("ScrollPanel", true);
			this.m_guideListPanel = this.Children.Find<ListPanelWidget>("GuideList", true);
			this.m_guideListPanel.ItemWidgetFactory = delegate (object item)
			{
				GuideTopic topic = item as GuideTopic;
				if (topic == null)
				{
					return new Widget();
				}
				return new LabelWidget
				{
					Text = topic.Title,
					VerticalAlignment = WidgetAlignment.Center,
					Margin = new Vector2(15f, 0f)
				};
			};
			ListPanelWidget guideListPanel = this.m_guideListPanel;
			guideListPanel.ItemClicked = (Action<object>)Delegate.Combine(guideListPanel.ItemClicked, new Action<object>(this.DisplayTopic));
			foreach (GuideTopic topic in this.m_topics)
			{
				this.m_guideListPanel.AddItem(topic);
			}
		}

		public override void Enter(object[] parameters)
		{
			this.DisplayTopic(this.m_topics[0]);
			this.m_scrollPanel.ScrollPosition = 0f;
		}

		private void DisplayTopic(object item)
		{
			GuideTopic topic = item as GuideTopic;
			if (topic == null)
			{
				return;
			}
			this.m_titleLabel.Text = topic.Title;
			this.m_textLabel.Markdown = topic.Text;
			this.m_scrollPanel.ScrollPosition = 0f;
		}

		public override void Update()
		{
			if (base.Input.Back || base.Input.Cancel || this.Children.Find<ButtonWidget>("TopBar.Back", true).IsClicked)
			{
				ScreensManager.SwitchScreen(ScreensManager.PreviousScreen, Array.Empty<object>());
			}
		}
	}
}
