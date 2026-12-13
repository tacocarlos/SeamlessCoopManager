using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SeamlessCoopManager.Manager;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Windows.Globalization.NumberFormatting;

namespace SeamlessCoopManager
{
	/// <summary>
	/// Builds the "Mod settings" dialog: one control per key of the game's mod settings ini,
	/// grouped by section. Controls write straight into the ModSetting values; the caller saves
	/// them with ModSettings.Save when the dialog's primary button is pressed.
	/// </summary>
	internal static class GameSettingsDialog
	{
		public static ContentDialog Create(Game game, string iniPath, IReadOnlyList<ModSettingsSection> sections, XamlRoot xamlRoot)
		{
			var dialog = new ContentDialog
			{
				Title = $"{game.Name} settings",
				PrimaryButtonText = "Save",
				CloseButtonText = "Cancel",
				DefaultButton = ContentDialogButton.Primary,
				IsPrimaryButtonEnabled = false,
				XamlRoot = xamlRoot,
			};

			void OnChanged() =>
				dialog.IsPrimaryButtonEnabled = sections.SelectMany(s => s.Settings).Any(s => s.IsModified);

			var root = new StackPanel { Spacing = 16 };
			root.Children.Add(new TextBlock
			{
				Text = $"Saved to {Path.GetFileName(iniPath)}. Restart the game for changes to take effect.",
				TextWrapping = TextWrapping.WrapWholeWords,
				Foreground = SecondaryText(),
				Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
			});

			if (sections.Count == 0)
			{
				root.Children.Add(new TextBlock
				{
					Text = "This mod's settings file has no options to edit.",
					TextWrapping = TextWrapping.WrapWholeWords,
				});
			}

			foreach (ModSettingsSection section in sections)
			{
				var panel = new StackPanel { Spacing = 12 };
				panel.Children.Add(new TextBlock
				{
					Text = section.Label,
					Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
				});

				foreach (ModSetting setting in section.Settings)
				{
					panel.Children.Add(BuildRow(setting, OnChanged));
				}

				root.Children.Add(panel);
			}

			// ContentDialog's template turns vertical scrolling off, so content taller than the
			// window is clipped unless it brings its own ScrollViewer. The right padding keeps the
			// scrollbar from covering the controls.
			root.Padding = new Thickness(0, 0, 16, 0);
			dialog.Content = new ScrollViewer
			{
				Content = root,
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
				HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			};
			return dialog;
		}

		private static FrameworkElement BuildRow(ModSetting setting, Action onChanged)
		{
			FrameworkElement control = setting.Kind switch
			{
				ModSettingKind.Toggle => BuildToggle(setting, onChanged),
				ModSettingKind.Choice => BuildChoice(setting, onChanged),
				ModSettingKind.Number => BuildNumber(setting, onChanged),
				_ => BuildText(setting, onChanged),
			};

			if (string.IsNullOrWhiteSpace(setting.Description))
				return control;

			var row = new StackPanel { Spacing = 2 };
			row.Children.Add(control);
			row.Children.Add(new TextBlock
			{
				Text = setting.Description,
				TextWrapping = TextWrapping.WrapWholeWords,
				Foreground = SecondaryText(),
				Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
			});
			return row;
		}

		private static FrameworkElement BuildToggle(ModSetting setting, Action onChanged)
		{
			var toggle = new ToggleSwitch
			{
				Header = setting.Label,
				IsOn = setting.Value == "1",
				OnContent = "On",
				OffContent = "Off",
			};
			toggle.Toggled += (_, _) =>
			{
				setting.Value = toggle.IsOn ? "1" : "0";
				onChanged();
			};
			return toggle;
		}

		private static FrameworkElement BuildChoice(ModSetting setting, Action onChanged)
		{
			var combo = new ComboBox
			{
				Header = setting.Label,
				HorizontalAlignment = HorizontalAlignment.Stretch,
			};

			// Items carry their ini value in Tag; plain ComboBoxItems avoid reflection-based binding.
			foreach (ModSettingChoice choice in setting.Choices)
			{
				var item = new ComboBoxItem
				{
					Content = new TextBlock { Text = choice.Label, TextTrimming = TextTrimming.CharacterEllipsis },
					Tag = choice.Value,
				};
				ToolTipService.SetToolTip(item, choice.Label);
				combo.Items.Add(item);
				if (choice.Value == setting.Value)
					combo.SelectedItem = item;
			}

			combo.SelectionChanged += (_, _) =>
			{
				if (combo.SelectedItem is ComboBoxItem { Tag: string value })
				{
					setting.Value = value;
					onChanged();
				}
			};
			return combo;
		}

		private static FrameworkElement BuildNumber(ModSetting setting, Action onChanged)
		{
			var box = new NumberBox
			{
				Header = setting.Maximum is int max
					? $"{setting.Label} ({setting.Minimum ?? 0}–{max})"
					: setting.Label,
				Value = double.Parse(setting.Value, CultureInfo.InvariantCulture),
				Minimum = setting.Minimum ?? double.MinValue,
				Maximum = setting.Maximum ?? double.MaxValue,
				SmallChange = 1,
				LargeChange = 10,
				SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
				ValidationMode = NumberBoxValidationMode.InvalidInputOverwritten,
				NumberFormatter = new DecimalFormatter
				{
					FractionDigits = 0,
					IntegerDigits = 1,
					IsGrouped = false,
					NumberRounder = new IncrementNumberRounder { Increment = 1 },
				},
			};

			box.ValueChanged += (_, args) =>
			{
				// Clearing the box gives NaN: put the last valid value back rather than writing nothing.
				if (double.IsNaN(args.NewValue))
				{
					box.Value = double.Parse(setting.Value, CultureInfo.InvariantCulture);
					return;
				}

				setting.Value = ((long)Math.Round(args.NewValue)).ToString(CultureInfo.InvariantCulture);
				onChanged();
			};
			return box;
		}

		private static FrameworkElement BuildText(ModSetting setting, Action onChanged)
		{
			var box = new TextBox
			{
				Header = setting.Label,
				Text = setting.Value,
			};
			box.TextChanged += (_, _) =>
			{
				setting.Value = box.Text.Trim();
				onChanged();
			};
			return box;
		}

		private static Brush SecondaryText() =>
			(Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
	}
}
