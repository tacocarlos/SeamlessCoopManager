using IniParser;
using IniParser.Model;
using SeamlessCoopManager.Manager;
using Xunit;

namespace SeamlessCoopManager.Tests
{
	public class ModSettingsTests : GameStateTestBase
	{
		// Trimmed from real Seamless Co-op settings files, including the repeated comments
		// that merging mod updates leaves behind.
		private const string EldenRingIni =
			"[GAMEPLAY]\r\n" +
			"; Invaders are other players that will join your world uninvited and try to kill you and your party.  0=FALSE  1=TRUE\r\n" +
			"; Invaders are other players that will join your world uninvited and try to kill you and your party.  0=FALSE  1=TRUE\r\n" +
			"allow_invaders = 0\r\n" +
			"; 0 = Normal | 1 = None | 2 = Display player ping | 3 = Display player soul level | 4 = Display player death count | 5 = Soul level AND ping\r\n" +
			"overhead_player_display = 2\r\n" +
			"; Game volume before initial save load. 0 = MUTE 10 = MAX\r\n" +
			"default_boot_master_volume = 5\r\n" +
			"[SCALING]\r\n" +
			"; Amount of enemy health (%) per player for each enemy. (Default: 35 = 35% more enemy health per player)\r\n" +
			"enemy_health_scaling = 40\r\n" +
			"[PASSWORD]\r\n" +
			"; Session password\r\n" +
			"cooppassword = secret\r\n" +
			"[SAVE]\r\n" +
			";Your save file extension (in the vanilla game this is .sl2). Use any alphanumeric characters (limit = 120)\r\n" +
			"save_file_extension = co2\r\n" +
			"[LANGUAGE]\r\n" +
			";Leave this blank unless you want to load a custom locale file.\r\n" +
			"mod_language_override = \r\n";

		private static ModSetting Find(IReadOnlyList<ModSettingsSection> sections, string key) =>
			sections.SelectMany(s => s.Settings).Single(s => s.Key == key);

		private IReadOnlyList<ModSettingsSection> LoadSample(string contents = EldenRingIni) =>
			ModSettings.Load(MakeFile(contents, "settings.ini"));

		[Fact]
		public void ZeroOneFalseTrueCommentIsAToggle()
		{
			ModSetting s = Find(LoadSample(), "allow_invaders");

			Assert.Equal(ModSettingKind.Toggle, s.Kind);
			Assert.Equal("Allow invaders", s.Label);
			Assert.Equal("0", s.Value);
			Assert.Equal("Invaders are other players that will join your world uninvited and try to kill you and your party.", s.Description);
		}

		[Fact]
		public void NumberedOptionListIsAChoice()
		{
			ModSetting s = Find(LoadSample(), "overhead_player_display");

			Assert.Equal(ModSettingKind.Choice, s.Kind);
			Assert.Equal(6, s.Choices.Count);
			Assert.Equal(new ModSettingChoice("2", "Display player ping"), s.Choices[2]);
			Assert.Equal(new ModSettingChoice("5", "Soul level AND ping"), s.Choices[5]);
		}

		[Fact]
		public void RangeEndpointsInCommentBecomeNumberBounds()
		{
			ModSetting s = Find(LoadSample(), "default_boot_master_volume");

			Assert.Equal(ModSettingKind.Number, s.Kind);
			Assert.Equal(0, s.Minimum);
			Assert.Equal(10, s.Maximum);
		}

		[Fact]
		public void DefaultNoteDoesNotBecomeAChoice()
		{
			ModSetting s = Find(LoadSample(), "enemy_health_scaling");

			Assert.Equal(ModSettingKind.Number, s.Kind);
			Assert.Null(s.Minimum);
			Assert.Null(s.Maximum);
		}

		[Fact]
		public void NonNumericAndBlankValuesAreText()
		{
			var sections = LoadSample();

			Assert.Equal(ModSettingKind.Text, Find(sections, "save_file_extension").Kind);
			Assert.Equal(ModSettingKind.Text, Find(sections, "mod_language_override").Kind);
			Assert.Equal("", Find(sections, "mod_language_override").Value);
		}

		[Fact]
		public void PasswordSectionIsHidden()
		{
			var sections = LoadSample();

			Assert.DoesNotContain(sections, s => s.Name == "PASSWORD");
			Assert.Equal(new[] { "Gameplay", "Scaling", "Save", "Language" }, sections.Select(s => s.Label));
		}

		[Fact]
		public void EmptySectionsAreSkipped()
		{
			var sections = LoadSample("[GAMEPLAY]\r\n[SCALING]\r\nhealth_scaling = 100\r\n");

			Assert.Single(sections);
			Assert.Equal(ModSettingKind.Number, Find(sections, "health_scaling").Kind);
		}

		[Fact]
		public void OnOffListedOneFirstIsAToggle()
		{
			ModSetting s = ModSettings.Describe("GAMEPLAY", "relative_player_audio", "1", new[]
			{
				"Whether to play game audio relative to the player position. 1 = ON | 0 = OFF (use audio position relative to the camera)",
			});

			Assert.Equal(ModSettingKind.Toggle, s.Kind);
			Assert.Equal("Whether to play game audio relative to the player position.", s.Description);
		}

		[Fact]
		public void OptionsOnSeparateLinesAreAChoice()
		{
			ModSetting s = ModSettings.Describe("GAMEPLAY", "overhead_player_display", "2", new[]
			{
				"The text to display above other player's characters:",
				"0 = Generic", "1 = No overhead display", "2 = Display player ping",
			});

			Assert.Equal(ModSettingKind.Choice, s.Kind);
			Assert.Equal(new[] { "Generic", "No overhead display", "Display player ping" }, s.Choices.Select(c => c.Label));
			Assert.Equal("The text to display above other player's characters", s.Description);
		}

		[Fact]
		public void TwoNonBooleanOptionsAreAChoice()
		{
			ModSetting s = ModSettings.Describe("GAMEPLAY", "always_spectate_on_death", "0", new[]
			{
				"0 = Spectate only during boss fights | 1 = Always spectate other players on death",
			});

			Assert.Equal(ModSettingKind.Choice, s.Kind);
			Assert.Equal(2, s.Choices.Count);
		}

		[Fact]
		public void UnlistedValueIsKeptAsACustomChoice()
		{
			ModSetting s = ModSettings.Describe("SETTINGS", "allow_evil_guest", "7", new[]
			{
				"0 = Disabled | 1 = Allow invaders, only in regular missions | 2 = More invaders, allow in hard missions",
			});

			Assert.Equal(ModSettingKind.Choice, s.Kind);
			Assert.Equal(new ModSettingChoice("7", "Custom (7)"), s.Choices.Last());
		}

		[Theory]
		[InlineData("If enabled, party members can do damage to each other")]
		[InlineData("If set to 1, will skip the bandai namco and fromsoftware logos on game start")]
		[InlineData("Whether to overwrite the \"Fullscreen\" option with \"Borderless Fullscreen\"")]
		public void ZeroOneValueWithEnableWordingIsAToggle(string comment)
		{
			Assert.Equal(ModSettingKind.Toggle, ModSettings.Describe("S", "k", "1", new[] { comment }).Kind);
		}

		[Fact]
		public void ZeroOneValueWithoutEnableWordingIsANumber()
		{
			Assert.Equal(ModSettingKind.Number, ModSettings.Describe("SCALING", "enemy_damage_scaling", "0", new[] { "Damage scaling" }).Kind);
		}

		[Theory]
		[InlineData("Range = 0 - 100", 0, 100)]
		[InlineData("Must be a value between 0 and 500", 0, 500)]
		public void RangeWordingSetsBounds(string comment, int min, int max)
		{
			ModSetting s = ModSettings.Describe("S", "k", "50", new[] { comment });

			Assert.Equal(ModSettingKind.Number, s.Kind);
			Assert.Equal(min, s.Minimum);
			Assert.Equal(max, s.Maximum);
		}

		[Fact]
		public void SaveWritesOnlyChangedValuesAndKeepsTheRest()
		{
			string path = MakeFile(EldenRingIni, "settings.ini");
			var sections = ModSettings.Load(path);
			Find(sections, "allow_invaders").Value = "1";
			Find(sections, "save_file_extension").Value = "er2";

			Assert.Equal(2, ModSettings.Save(path, sections));

			IniData reread = new FileIniDataParser().ReadFile(path);
			Assert.Equal("1", reread["GAMEPLAY"]["allow_invaders"]);
			Assert.Equal("er2", reread["SAVE"]["save_file_extension"]);
			Assert.Equal("secret", reread["PASSWORD"]["cooppassword"]);
			Assert.Equal("2", reread["GAMEPLAY"]["overhead_player_display"]);
			Assert.Contains(reread["SCALING"].GetKeyData("enemy_health_scaling").Comments, c => c.Contains("Default: 35"));
		}

		[Fact]
		public void SaveWithNoChangesLeavesFileUntouched()
		{
			string path = MakeFile(EldenRingIni, "settings.ini");

			Assert.Equal(0, ModSettings.Save(path, ModSettings.Load(path)));
			Assert.Equal(EldenRingIni, File.ReadAllText(path));
		}

		private const string Ac6Ini =
			"﻿[SCALING]\r\n" +
			";Enemy scaling. Must be a value between 0 and 500\r\n" +
			";Health scaling\r\n" +
			"enemy_health_scaling = 75\r\n" +
			";Posture scaling\r\n" +
			"enemy_posture_scaling = 75\r\n" +
			";Damage scaling - ( Doesn't work at the moment )\r\n" +
			"enemy_damage_scaling = 0\r\n" +
			"[SETTINGS]\r\n" +
			";If enabled, will display party members whilst in a mission on the side panel\r\n" +
			"display_party_members = 1\r\n" +
			";If enabled, party members can do damage to each other\r\n" +
			";0 = Disabled | 1 = Enabled (no lock-on) | 2 = Enabled (with lock-on)\r\n" +
			"enable_friendly_fire = 0\r\n" +
			";If enabled, if any players die the entire party will fail the mission\r\n" +
			"auto_mission_failure_on_death = 0\r\n" +
			";If enabled, other players may invade and attack you and your party at any point in a mission\r\n" +
			";0 = Disabled | 1 = Allow invaders, only in regular missions | 2 = More invaders, allow in hard missions\r\n" +
			"allow_evil_guest = 0\r\n" +
			"[LANGUAGE]\r\n" +
			";Leave this blank unless you want to load a custom locale file.\r\n" +
			"mod_language_override = \r\n";

		[Fact]
		public void Ac6FileListsEveryOptionIncludingInvaders()
		{
			var sections = LoadSample(Ac6Ini);

			Assert.Equal(new[] { "SCALING", "SETTINGS", "LANGUAGE" }, sections.Select(s => s.Name));
			Assert.Equal(8, sections.Sum(s => s.Settings.Count));

			ModSetting invaders = Find(sections, "allow_evil_guest");
			Assert.Equal("Allow invaders", invaders.Label);
			Assert.Equal(ModSettingKind.Choice, invaders.Kind);
			Assert.Equal(3, invaders.Choices.Count);

			Assert.Equal(ModSettingKind.Toggle, Find(sections, "display_party_members").Kind);
			Assert.Equal(ModSettingKind.Toggle, Find(sections, "auto_mission_failure_on_death").Kind);
			Assert.Equal(ModSettingKind.Choice, Find(sections, "enable_friendly_fire").Kind);
			Assert.Equal(500, Find(sections, "enemy_health_scaling").Maximum);
		}

		[Fact]
		public void ReadsFileWithByteOrderMark()
		{
			string path = Path.Combine(TempRoot, "bom.ini");
			File.WriteAllText(path, "[GAMEPLAY]\r\nallow_summons = 1\r\n", new System.Text.UTF8Encoding(true));

			var sections = ModSettings.Load(path);

			Assert.Equal("GAMEPLAY", sections.Single().Name);
		}
	}
}
