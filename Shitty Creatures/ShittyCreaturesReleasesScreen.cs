using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Engine;

namespace Game
{
	public class ShittyCreaturesReleasesScreen : Screen
	{
		private LabelWidget m_titleLabel;
		private LabelWidget m_infoLabel;
		private LabelWidget m_latestBadge;
		private BevelledRectangleWidget m_latestPillBackground;
		private LabelWidget m_changesCountLabel;
		private LabelWidget m_versionsCountLabel;
		private ListPanelWidget m_releasesListPanel;
		private ScrollPanelWidget m_scrollPanel;
		private StackPanelWidget m_changesListPanel;
		private CanvasWidget m_latestPill;
		private float m_latestBadgeBaseScale = 0.9f;
		private BevelledRectangleWidget m_gradientBar;
		private float m_gradientTime;

		private List<ModVersionInfo> m_versions;

		public ShittyCreaturesReleasesScreen()
		{
			XElement node = ContentManager.Get<XElement>("Screens/ShittyCreaturesReleasesScreen");
			LoadContents(this, node);

			m_titleLabel = Children.Find<LabelWidget>("ReleaseTitle", true);
			m_infoLabel = Children.Find<LabelWidget>("ReleaseInfo", true);
			m_scrollPanel = Children.Find<ScrollPanelWidget>("ScrollPanel", true);
			m_releasesListPanel = Children.Find<ListPanelWidget>("ReleasesList", true);
			m_changesListPanel = Children.Find<StackPanelWidget>("ChangesListPanel", true);

			m_gradientBar = Children.Find<BevelledRectangleWidget>("GradientBar", true);
			m_latestPillBackground = Children.Find<BevelledRectangleWidget>("LatestPillBackground", true);
			m_versionsCountLabel = Children.Find<LabelWidget>("VersionsCount", true);
			m_latestBadge = Children.Find<LabelWidget>("LatestBadge", true);
			m_changesCountLabel = Children.Find<LabelWidget>("ReleaseChangesCount", true);
			m_latestPill = Children.Find<CanvasWidget>("LatestPill", true);
			m_latestBadgeBaseScale = m_latestBadge.FontScale;

			FitLatestPill();
			// Lista: solo version + punto. Sin fecha, sin estado.
			// La fecha solo vive en el hero, en ReleaseInfo.
			m_releasesListPanel.ItemWidgetFactory = (item) =>
			{
				var versionInfo = item as ModVersionInfo;
				if (versionInfo == null)
				{
					return new Widget();
				}
				var row = new StackPanelWidget
				{
					Direction = LayoutDirection.Horizontal,
					HorizontalAlignment = WidgetAlignment.Stretch,
					VerticalAlignment = WidgetAlignment.Center,
					Margin = new Vector2(10f, 0f)
				};
				Color dotColor = versionInfo.IsLatest
						? new Color((byte)255, (byte)90, (byte)180)
						: new Color((byte)120, (byte)120, (byte)120);
				var dot = new BevelledRectangleWidget
				{
					Size = new Vector2(12f, 12f),
					RoundingRadius = 6f,
					BevelSize = 1f,
					CenterColor = dotColor,
					BevelColor = dotColor,
					VerticalAlignment = WidgetAlignment.Center
				};
				var versionLabel = new LabelWidget
				{
					Text = "v" + versionInfo.DisplayName,
					FontScale = 1.05f,
					Color = versionInfo.IsLatest
								? new Color((byte)120, (byte)255, (byte)140)
								: new Color((byte)255, (byte)255, (byte)255),
					HorizontalAlignment = WidgetAlignment.Near,
					VerticalAlignment = WidgetAlignment.Center,
					Margin = new Vector2(10f, 0f)
				};
				row.Children.Add(dot);
				row.Children.Add(versionLabel);
				return row;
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

			if (m_versionsCountLabel != null)
			{
				m_versionsCountLabel.Text = m_versions.Count.ToString();
			}

			m_releasesListPanel.ClearItems();
			foreach (var version in m_versions)
			{
				m_releasesListPanel.AddItem(version);
			}

			if (m_versions.Count > 0)
			{
				DisplayVersionInfo(m_versions[0]);
			}
		}

		private List<string> BuildDetailedChanges(string version)
		{
			const string category = "ShittyCreaturesLog";

			var jsonNode = typeof(LanguageControl).GetField("jsonNode",
							System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)
							?.GetValue(null) as System.Text.Json.Nodes.JsonNode;

			if (jsonNode != null)
			{
				var shittyNode = jsonNode[category];
				if (shittyNode is System.Text.Json.Nodes.JsonObject obj)
				{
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
							return lines;
					}
				}
			}

			var info = m_versions.Find(v => v.Version == version);
			string fallback = info?.Description ?? LanguageControl.GetContentWidgets("ShittyCreaturesReleasesScreen", 6);
			return new List<string> { fallback };
		}

		private void DisplayVersionInfo(ModVersionInfo versionInfo)
		{
			if (versionInfo == null) return;

			m_titleLabel.Text = "v" + versionInfo.DisplayName;

			// Unico lugar con fecha: si no tiene fecha es Coming soon, si tiene es Released + fecha.
			string dateText = string.IsNullOrEmpty(versionInfo.ReleaseDate)
							? LanguageControl.GetContentWidgets("ShittyCreaturesReleasesScreen", 4)
							: LanguageControl.GetContentWidgets("ShittyCreaturesReleasesScreen", 3) + " " + versionInfo.ReleaseDate;
			m_infoLabel.Text = dateText;

			List<string> changes = versionInfo.DetailedChanges;
			if (changes == null || changes.Count == 0)
			{
				changes = new List<string> { LanguageControl.GetContentWidgets("ShittyCreaturesReleasesScreen", 6) };
			}

			m_changesCountLabel.Text = LanguageControl.GetContentWidgets("ShittyCreaturesReleasesScreen", 5) + " (" + changes.Count.ToString() + ")";

			if (m_latestBadge != null)
			{
				m_latestBadge.IsVisible = versionInfo.IsLatest;
			}
			if (m_latestPillBackground != null)
			{
				m_latestPillBackground.IsVisible = versionInfo.IsLatest;
			}
			if (m_latestPill != null)
			{
				m_latestPill.IsVisible = versionInfo.IsLatest;
			}

			FitLatestPill();

			m_changesListPanel.Children.Clear();
			foreach (string line in changes)
			{
				if (string.IsNullOrWhiteSpace(line)) continue;
				var changeLabel = new LabelWidget
				{
					Text = line,
					FontScale = 0.95f,
					Color = new Color((byte)220, (byte)220, (byte)220),
					HorizontalAlignment = WidgetAlignment.Stretch,
					VerticalAlignment = WidgetAlignment.Center,
					WordWrap = true,
					Margin = new Vector2(0f, 3f)
				};
				m_changesListPanel.Children.Add(changeLabel);
			}

			m_scrollPanel.ScrollPosition = 0f;
		}

		private static Color LerpColor(Color a, Color b, float t)
		{
			if (t < 0f) t = 0f;
			if (t > 1f) t = 1f;
			byte r = (byte)(a.R + (b.R - a.R) * t);
			byte g = (byte)(a.G + (b.G - a.G) * t);
			byte b2 = (byte)(a.B + (b.B - a.B) * t);
			return new Color(r, g, b2);
		}

		private void UpdateGradientEffect()
		{
			m_gradientTime += Time.FrameDuration;
			float cycle = (m_gradientTime * 0.35f) % 2f;
			float t = cycle < 1f ? cycle : 2f - cycle;

			Color pink = new Color((byte)255, (byte)90, (byte)180);
			Color violet = new Color((byte)150, (byte)80, (byte)255);
			Color blueViolet = new Color((byte)90, (byte)110, (byte)255);

			Color gradient = t < 0.5f
					? LerpColor(pink, violet, t * 2f)
					: LerpColor(violet, blueViolet, (t - 0.5f) * 2f);

			if (m_gradientBar != null)
			{
				m_gradientBar.CenterColor = gradient;
				m_gradientBar.BevelColor = gradient;
			}
			if (m_latestPillBackground != null)
			{
				m_latestPillBackground.CenterColor = gradient;
				m_latestPillBackground.BevelColor = gradient;
			}
		}

		public override void Update()
		{
			UpdateGradientEffect();

			if (Input.Back || Input.Cancel || Children.Find<ButtonWidget>("TopBar.Back", true).IsClicked)
			{
				ScreensManager.SwitchScreen("MainMenu", Array.Empty<object>());
			}
		}

		private void FitLatestPill()
		{
			if (m_latestPill == null || m_latestBadge == null)
			{
				return;
			}
			string text = m_latestBadge.Text;
			if (string.IsNullOrEmpty(text))
			{
				return;
			}

			m_latestBadge.WordWrap = false;
			m_latestBadge.FontScale = m_latestBadgeBaseScale;

			float padding = 36f;
			float maxWidth = 340f;

			Vector2 measured = m_latestBadge.Font.MeasureText(text, new Vector2(m_latestBadge.FontScale), m_latestBadge.FontSpacing);
			float pillWidth = measured.X + padding;

			if (pillWidth > maxWidth)
			{
				float scale = m_latestBadgeBaseScale * (maxWidth - padding) / measured.X;
				if (scale < 0.7f)
				{
					scale = 0.7f;
				}
				m_latestBadge.FontScale = scale;
				measured = m_latestBadge.Font.MeasureText(text, new Vector2(scale), m_latestBadge.FontSpacing);
				pillWidth = measured.X + padding;
			}

			m_latestPill.Size = new Vector2(pillWidth, 36f);
		}

		private class ModVersionInfo
		{
			public string Version { get; set; }
			public string DisplayName { get; set; }
			public string ReleaseDate { get; set; }
			public string Description { get; set; }
			public List<string> DetailedChanges { get; set; }
			public bool IsLatest { get; set; }
		}
	}
}
