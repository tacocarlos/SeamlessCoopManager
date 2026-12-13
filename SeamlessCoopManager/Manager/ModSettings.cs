using IniParser;
using IniParser.Model;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SeamlessCoopManager.Manager
{
	public enum ModSettingKind
	{
		Toggle,  // 0 / 1
		Choice,  // one of a fixed list of numbered options
		Number,  // an integer, optionally bounded
		Text,    // anything else
	}

	public record ModSettingChoice(string Value, string Label);

	/// <summary>
	/// One key of a mod's settings ini, with the control it should be edited with.
	/// The kind, options and range are inferred from the value and from the comments the mod
	/// writes above each key, so new keys in future mod versions show up without code changes.
	/// </summary>
	public class ModSetting
	{
		public string Section { get; init; } = "";
		public string Key { get; init; } = "";
		public string Label { get; init; } = "";
		public string Description { get; init; } = "";
		public ModSettingKind Kind { get; init; }
		public IReadOnlyList<ModSettingChoice> Choices { get; init; } = Array.Empty<ModSettingChoice>();
		public int? Minimum { get; init; }
		public int? Maximum { get; init; }

		// The value as read from the file; Value is what the user has changed it to.
		public string OriginalValue { get; init; } = "";
		public string Value { get; set; } = "";

		public bool IsModified => Value != OriginalValue;
	}

	public class ModSettingsSection
	{
		public string Name { get; init; } = "";
		public string Label { get; init; } = "";
		public IReadOnlyList<ModSetting> Settings { get; init; } = Array.Empty<ModSetting>();
	}

	public static class ModSettings
	{
		// The session password has its own field in the main window.
		public static readonly IReadOnlySet<string> HiddenSections =
			new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "PASSWORD" };

		// UTF-8 without a BOM: keeps non-ASCII values (e.g. locale names) intact.
		private static readonly Encoding FILE_ENCODING = new UTF8Encoding(false);

		// "0 = Normal", "1=TRUE", "2 = Display player ping": a number, '=', then the label up to the
		// next '|', the next "<number> =" or the end of the line.
		private static readonly Regex CHOICE_PATTERN = new(
			@"(?<![\w.%])(\d+)\s*=\s*(.+?)(?=\s*\||\s+\d+\s*=|$)",
			RegexOptions.Compiled);

		private static readonly Regex RANGE_PATTERN = new(
			@"(?:range\s*(?:=|:)?\s*(\d+)\s*(?:-|to)\s*(\d+))|(?:between\s+(\d+)\s+and\s+(\d+))",
			RegexOptions.Compiled | RegexOptions.IgnoreCase);

		private static readonly Regex TOGGLE_HINT_PATTERN = new(
			@"\b(if enabled|if set to 1|whether to)\b",
			RegexOptions.Compiled | RegexOptions.IgnoreCase);

		private static readonly string[] TRUE_WORDS = { "TRUE", "ON", "ENABLED", "YES" };
		private static readonly string[] FALSE_WORDS = { "FALSE", "OFF", "DISABLED", "NO" };

		public static IReadOnlyList<ModSettingsSection> Load(string iniPath)
		{
			IniData data = new FileIniDataParser().ReadFile(iniPath, FILE_ENCODING);
			return FromIniData(data);
		}

		public static IReadOnlyList<ModSettingsSection> FromIniData(IniData data)
		{
			var sections = new List<ModSettingsSection>();
			foreach (SectionData section in data.Sections)
			{
				if (HiddenSections.Contains(section.SectionName))
					continue;

				var settings = section.Keys
					.Select(key => Describe(section.SectionName, key.KeyName, key.Value ?? "", key.Comments))
					.ToList();

				if (settings.Count == 0)
					continue;

				sections.Add(new ModSettingsSection
				{
					Name = section.SectionName,
					Label = Humanize(section.SectionName),
					Settings = settings,
				});
			}
			return sections;
		}

		/// <summary>
		/// Writes the modified values back into the ini, leaving every other key, section and
		/// comment as it was. Returns the number of values written.
		/// </summary>
		public static int Save(string iniPath, IEnumerable<ModSettingsSection> sections)
		{
			var changed = sections.SelectMany(s => s.Settings).Where(s => s.IsModified).ToList();
			if (changed.Count == 0)
				return 0;

			var parser = new FileIniDataParser();
			IniData data = parser.ReadFile(iniPath, FILE_ENCODING);
			foreach (ModSetting setting in changed)
			{
				data[setting.Section][setting.Key] = setting.Value;
			}
			parser.WriteFile(iniPath, data, FILE_ENCODING);
			return changed.Count;
		}

		public static ModSetting Describe(string section, string key, string value, IEnumerable<string>? comments)
		{
			// Merging mod updates into the user's file can repeat comment lines, so drop duplicates.
			List<string> lines = (comments ?? Enumerable.Empty<string>())
				.Select(c => c.Trim())
				.Where(c => c.Length > 0)
				.Distinct()
				.ToList();

			List<(string Value, string Label, string Line, string Match)> pairs = lines
				.SelectMany(line => CHOICE_PATTERN.Matches(line)
					.Select(m => (m.Groups[1].Value, CleanLabel(m.Groups[2].Value), line, m.Value)))
				.GroupBy(p => p.Item1)
				.Select(g => g.First())
				.ToList();

			bool isInteger = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
			string label = Humanize(key);

			// Numbered options listed in the comment.
			if (pairs.Count >= 2)
			{
				var keys = pairs.Select(p => int.Parse(p.Value, CultureInfo.InvariantCulture)).OrderBy(k => k).ToList();
				bool consecutiveFromZero = keys.Select((k, i) => k == i).All(b => b);

				if (consecutiveFromZero)
				{
					string description = DescribeWithout(lines, pairs.Select(p => p.Match));
					if (keys.Count == 2 && LooksBoolean(pairs))
					{
						return new ModSetting
						{
							Section = section, Key = key, Label = label, Description = description,
							Kind = ModSettingKind.Toggle, OriginalValue = value, Value = value,
						};
					}

					var choices = pairs
						.OrderBy(p => int.Parse(p.Value, CultureInfo.InvariantCulture))
						.Select(p => new ModSettingChoice(p.Value, p.Label))
						.ToList();
					// Keep a value the comment doesn't list, so opening and saving never changes it.
					if (!choices.Any(c => c.Value == value))
						choices.Add(new ModSettingChoice(value, $"Custom ({value})"));

					return new ModSetting
					{
						Section = section, Key = key, Label = label, Description = description,
						Kind = ModSettingKind.Choice, Choices = choices, OriginalValue = value, Value = value,
					};
				}

				// "0 = MUTE 10 = MAX" describes the ends of a range, not a list of options.
				if (isInteger)
				{
					return new ModSetting
					{
						Section = section, Key = key, Label = label, Description = string.Join(" ", lines),
						Kind = ModSettingKind.Number, Minimum = keys.First(), Maximum = keys.Last(),
						OriginalValue = value, Value = value,
					};
				}
			}

			string fullDescription = string.Join(" ", lines);

			if ((value == "0" || value == "1") && lines.Any(l => TOGGLE_HINT_PATTERN.IsMatch(l)))
			{
				return new ModSetting
				{
					Section = section, Key = key, Label = label, Description = fullDescription,
					Kind = ModSettingKind.Toggle, OriginalValue = value, Value = value,
				};
			}

			if (isInteger)
			{
				int? min = null, max = null;
				Match range = lines.Select(l => RANGE_PATTERN.Match(l)).FirstOrDefault(m => m.Success) ?? Match.Empty;
				if (range.Success)
				{
					string lo = range.Groups[1].Success ? range.Groups[1].Value : range.Groups[3].Value;
					string hi = range.Groups[2].Success ? range.Groups[2].Value : range.Groups[4].Value;
					min = int.Parse(lo, CultureInfo.InvariantCulture);
					max = int.Parse(hi, CultureInfo.InvariantCulture);
				}

				return new ModSetting
				{
					Section = section, Key = key, Label = label, Description = fullDescription,
					Kind = ModSettingKind.Number, Minimum = min, Maximum = max,
					OriginalValue = value, Value = value,
				};
			}

			return new ModSetting
			{
				Section = section, Key = key, Label = label, Description = fullDescription,
				Kind = ModSettingKind.Text, OriginalValue = value, Value = value,
			};
		}

		// Keys whose names don't say what they do.
		private static readonly IReadOnlyDictionary<string, string> LABEL_OVERRIDES =
			new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
			{
				{ "allow_evil_guest", "Allow invaders" },
				{ "grave_enemy_phantom_param", "Highlight powerful enemies" },
			};

		// "enemy_health_scaling" -> "Enemy health scaling", "GAMEPLAY" -> "Gameplay"
		public static string Humanize(string name)
		{
			if (LABEL_OVERRIDES.TryGetValue(name, out string? label))
				return label;

			string spaced = name.Replace('_', ' ').Trim().ToLowerInvariant();
			return spaced.Length == 0 ? name : char.ToUpperInvariant(spaced[0]) + spaced[1..];
		}

		private static bool LooksBoolean(IEnumerable<(string Value, string Label, string Line, string Match)> pairs)
		{
			foreach (var (val, lbl, _, _) in pairs)
			{
				string word = lbl.Split(' ', 2)[0].ToUpperInvariant();
				string[] expected = val == "1" ? TRUE_WORDS : FALSE_WORDS;
				if (!expected.Contains(word))
					return false;
			}
			return true;
		}

		// The comment text with the option listings taken out, for settings whose options become a control.
		private static string DescribeWithout(IEnumerable<string> lines, IEnumerable<string> matches)
		{
			var toRemove = matches.ToList();
			var kept = new List<string>();
			foreach (string line in lines)
			{
				string rest = line;
				foreach (string m in toRemove)
					rest = rest.Replace(m, "");
				rest = rest.Replace("|", "").Trim().TrimEnd(':').Trim();
				// Only punctuation left (e.g. "()") means the line was just the option list.
				if (rest.Any(char.IsLetterOrDigit))
					kept.Add(rest);
			}
			return string.Join(" ", kept);
		}

		private static string CleanLabel(string label)
		{
			label = label.Trim();
			// "(0 = Mute | 10 = max)" leaves "max)": drop the unmatched paren.
			while (label.EndsWith(')') && label.Count(c => c == ')') > label.Count(c => c == '('))
				label = label[..^1].TrimEnd();
			return label;
		}
	}
}
