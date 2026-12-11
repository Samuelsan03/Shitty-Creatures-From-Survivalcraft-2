using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Engine;
using Engine.Graphics;

namespace Game
{
	public class ShittyCreaturesReleasesScreen : Screen
	{
		private LabelWidget m_versionsCountLabel;
		private CanvasWidget m_latestBadge;
		private LabelWidget m_changesCountLabel;
		private ListPanelWidget m_releasesListPanel;
		private ScrollPanelWidget m_scrollPanel;
		private LabelWidget m_titleLabel;
		private LabelWidget m_infoLabel;
		private LabelWidget m_textLabel;

		private BevelledRectangleWidget m_rainbowBackButton;
		private BevelledRectangleWidget m_rainbowSideBar;
		private float m_rainbowTime;

		private List<ModVersionInfo> m_versions;

		public ShittyCreaturesReleasesScreen()
		{
			XElement node = ContentManager.Get<XElement>("Screens/ShittyCreaturesReleasesScreen");
			LoadContents(this, node);

			m_titleLabel = Children.Find<LabelWidget>("ReleaseTitle", true);
			m_textLabel = Children.Find<LabelWidget>("ReleaseText", true);
			m_scrollPanel = Children.Find<ScrollPanelWidget>("ScrollPanel", true);
			m_releasesListPanel = Children.Find<ListPanelWidget>("ReleasesList", true);
			m_infoLabel = Children.Find<LabelWidget>("ReleaseInfo", true);

			m_rainbowBackButton = Children.Find<BevelledRectangleWidget>("BevelledButton.Rectangle", true);
			m_rainbowSideBar = Children.Find<BevelledRectangleWidget>("RainbowSideBar", true);
			m_versionsCountLabel = Children.Find<LabelWidget>("VersionsCount", true);
			m_latestBadge = Children.Find<CanvasWidget>("LatestBadge", true);
			m_changesCountLabel = Children.Find<LabelWidget>("ReleaseChangesCount", true);

			m_releasesListPanel.ItemWidgetFactory = (item) =>
			{
				var versionInfo = item as ModVersionInfo;
				if (versionInfo == null)
				{
					return new Widget();
				}
				var panel = new StackPanelWidget
				{
					Direction = LayoutDirection.Vertical,
					Margin = new Vector2(10f, 4f)
				};
				var versionLabel = new LabelWidget
				{
					Text = "v" + versionInfo.DisplayName,
					FontScale = 1.15f,
					Color = versionInfo.IsLatest ? new Color(120, 255, 140) : new Color(255, 255, 255),
					HorizontalAlignment = WidgetAlignment.Near,
					VerticalAlignment = WidgetAlignment.Center
				};
				string dateText = string.IsNullOrEmpty(versionInfo.ReleaseDate)
					? LanguageControl.GetContentWidgets("ShittyCreaturesReleasesScreen", "4")
					: versionInfo.ReleaseDate;
				var dateLabel = new LabelWidget
				{
					Text = dateText,
					FontScale = 0.8f,
					Color = new Color(180, 180, 180),
					HorizontalAlignment = WidgetAlignment.Near,
					VerticalAlignment = WidgetAlignment.Center
				};
				panel.Children.Add(versionLabel);
				panel.Children.Add(dateLabel);
				return panel;
			};

			m_releasesListPanel.ItemClicked += (obj) => DisplayVersionInfo(obj as ModVersionInfo);

			LoadVersionData();
		}

		private void LoadVersionData()
		{
			m_versions = new List<ModVersionInfo>
			{
				new ModVersionInfo { Version = "1.0.7", DisplayName = "1.0.7", ReleaseDate = "" },
				new ModVersionInfo { Version = "1.0.6", DisplayName = "1.0.6", ReleaseDate = "2026-10-31" },
				new ModVersionInfo { Version = "1.0.5", DisplayName = "1.0.5", ReleaseDate = "2026-01-08" },
				new ModVersionInfo { Version = "1.0.4", DisplayName = "1.0.4", ReleaseDate = "2025-11-15" },
				new ModVersionInfo { Version = "1.0.3", DisplayName = "1.0.3", ReleaseDate = "2025-11-07" },
				new ModVersionInfo { Version = "1.0.2", DisplayName = "1.0.2", ReleaseDate = "2025-11-06" },
				new ModVersionInfo { Version = "1.0.1", DisplayName = "1.0.1", ReleaseDate = "2025-11-04" },
				new ModVersionInfo { Version = "1.0.0", DisplayName = "1.0.0", ReleaseDate = "2025-11-04" }
			};

			foreach (var version in m_versions)
			{
				version.DetailedChanges = BuildDetailedChanges(version.Version);
			}

			if (m_versions.Count > 0)
			{
				m_versions[0].IsLatest = true;
			}

			m_releasesListPanel.ClearItems();
			foreach (var version in m_versions)
			{
				m_releasesListPanel.AddItem(version);
			}
		}

		private string BuildDetailedChanges(string version)
		{
			const string category = "ShittyCreaturesLog";

			// Acceder directamente al jsonNode mediante reflexión
			var jsonNode = typeof(LanguageControl).GetField("jsonNode",
				System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)
				?.GetValue(null) as System.Text.Json.Nodes.JsonNode;

			if (jsonNode != null)
			{
				var shittyNode = jsonNode[category];
				if (shittyNode is System.Text.Json.Nodes.JsonObject obj)
				{
					// Buscar directamente por la clave de versión, ej: "1.0.6"
					var versionNode = obj[version];
					if (versionNode is System.Text.Json.Nodes.JsonArray array && array.Count > 0)
					{
						var lines = new List<string>(array.Count);
						foreach (var node in array)
						{
							string translated = node?.ToString();
							if (!string.IsNullOrEmpty(translated))
								lines.Add(translated);
						}

						if (lines.Count > 0)
							return string.Join(Environment.NewLine, lines);
					}
				}
			}

			// Fallback si no se encontró nada
			var info = m_versions.Find(v => v.Version == version);
			return info?.Description ?? LanguageControl.GetContentWidgets("ShittyCreaturesReleasesScreen", "6");
		}

		private void DisplayVersionInfo(ModVersionInfo versionInfo)
		{
			if (versionInfo == null) return;

			m_titleLabel.Text = "v" + versionInfo.DisplayName;
			string dateText = string.IsNullOrEmpty(versionInfo.ReleaseDate)
				? LanguageControl.GetContentWidgets("ShittyCreaturesReleasesScreen", 4)
				: LanguageControl.GetContentWidgets("ShittyCreaturesReleasesScreen", "3") + " " + versionInfo.ReleaseDate;
			m_infoLabel.Text = dateText;

			string changes = versionInfo.DetailedChanges ?? versionInfo.Description;
			m_textLabel.Text = changes;

			int count = CountChanges(changes);
			m_changesCountLabel.Text = LanguageControl.GetContentWidgets("ShittyCreaturesReleasesScreen", "5") + " (" + count.ToString() + ")";

			if (m_latestBadge != null)
			{
				m_latestBadge.IsVisible = versionInfo.IsLatest;
			}

			m_scrollPanel.ScrollPosition = 0f;
		}

		private int CountChanges(string text)
		{
			if (string.IsNullOrEmpty(text)) return 0;
			string[] lines = text.Split(new string[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
			int count = 0;
			foreach (string line in lines)
			{
				if (!string.IsNullOrWhiteSpace(line)) count++;
			}
			return count;
		}

		private void UpdateRainbowEffect()
		{
			m_rainbowTime += Time.FrameDuration;

			// 60 grados por segundo = ciclo completo en 6 segundos
			float hue = (m_rainbowTime * 60f) % 360f;

			// Convertir HSV a RGB (valores 0-1)
			Vector3 rgb = Color.HsvToRgb(new Vector3(hue, 1f, 1f));

			// Crear color
			Color rainbowColor = new Color(rgb.X, rgb.Y, rgb.Z);

			if (m_rainbowBackButton != null)
			{
				m_rainbowBackButton.CenterColor = rainbowColor;
				m_rainbowBackButton.BevelColor = rainbowColor;
			}

			if (m_rainbowSideBar != null)
			{
				m_rainbowSideBar.CenterColor = rainbowColor;
				m_rainbowSideBar.BevelColor = rainbowColor;
			}
		}

		public override void Update()
		{
			UpdateRainbowEffect();

			if (Input.Back || Input.Cancel || Children.Find<ButtonWidget>("TopBar.Back", true).IsClicked)
			{
				ScreensManager.SwitchScreen("MainMenu", Array.Empty<object>());
			}
		}

		private class ModVersionInfo
		{
			public string Version { get; set; }
			public string DisplayName { get; set; }
			public string ReleaseDate { get; set; }
			public string Description { get; set; }
			public string DetailedChanges { get; set; }
			public bool IsLatest { get; set; }
		}
	}
}
