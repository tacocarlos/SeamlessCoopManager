using SeamlessCoopManager.Manager;
using Xunit;

namespace SeamlessCoopManager.Tests
{
	public class DesktopShortcutTests : GameStateTestBase
	{
		[Fact]
		public void Create_WritesShortcutThatPointsAtTarget()
		{
			string target = MakeFile("x", "game", "ersc_launcher.exe");
			string desktop = MakeDir("desktop");

			string link = DesktopShortcut.Create(target, "Elden Ring Seamless Co-op", desktop);

			Assert.True(File.Exists(link));
			Assert.Equal(Path.Combine(desktop, "Elden Ring Seamless Co-op.lnk"), link);
			Assert.Equal(target, DesktopShortcut.TryGetTarget(link), ignoreCase: true);
		}

		[Fact]
		public void Exists_FindsShortcutRegardlessOfItsName()
		{
			string target = MakeFile("x", "game", "ersc_launcher.exe");
			string desktop = MakeDir("desktop");
			DesktopShortcut.Create(target, "Something the user renamed", desktop);

			Assert.True(DesktopShortcut.Exists(target, new[] { desktop }));
		}

		[Fact]
		public void Exists_FalseWhenShortcutPointsElsewhere()
		{
			string target = MakeFile("x", "game", "ersc_launcher.exe");
			string other = MakeFile("x", "other", "nrsc_launcher.exe");
			string desktop = MakeDir("desktop");
			DesktopShortcut.Create(other, "Nightreign", desktop);

			Assert.False(DesktopShortcut.Exists(target, new[] { desktop }));
		}

		[Fact]
		public void Exists_FalseForEmptyOrMissingDirectories()
		{
			string target = MakeFile("x", "game", "ersc_launcher.exe");

			Assert.False(DesktopShortcut.Exists(target, new[] { MakeDir("empty"), Path.Combine(TempRoot, "missing") }));
		}

		[Fact]
		public void Exists_IgnoresCorruptShortcutFiles()
		{
			string target = MakeFile("x", "game", "ersc_launcher.exe");
			string desktop = MakeDir("desktop");
			MakeFile("not really a shortcut", "desktop", "broken.lnk");

			Assert.False(DesktopShortcut.Exists(target, new[] { desktop }));
		}

		[Fact]
		public void SanitizeFileName_RemovesInvalidCharacters()
		{
			Assert.Equal("Dark Souls Remastered Seamless Co-op",
				DesktopShortcut.SanitizeFileName("Dark Souls: Remastered Seamless Co-op"));
		}
	}
}
