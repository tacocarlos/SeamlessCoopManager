using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace SeamlessCoopManager.Manager
{
	/// <summary>
	/// Finds and creates Windows .lnk shortcuts through the shell's IShellLink COM object.
	/// </summary>
	public static class DesktopShortcut
	{
		// The user's own desktop plus the shared Public desktop, since Steam and installers
		// sometimes put shortcuts in either one.
		public static IEnumerable<string> DesktopDirectories()
		{
			string user = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
			string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
			return new[] { user, common }.Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d));
		}

		// True if any .lnk directly inside one of the directories points at targetPath,
		// whatever the shortcut happens to be named.
		public static bool Exists(string targetPath, IEnumerable<string>? directories = null)
		{
			string wanted = Normalize(targetPath);
			foreach (string dir in directories ?? DesktopDirectories())
			{
				IEnumerable<string> links;
				try
				{
					links = Directory.EnumerateFiles(dir, "*.lnk");
				}
				catch (Exception)
				{
					continue;
				}

				foreach (string link in links)
				{
					string? target = TryGetTarget(link);
					if (target != null && string.Equals(Normalize(target), wanted, StringComparison.OrdinalIgnoreCase))
						return true;
				}
			}
			return false;
		}

		// Creates "<name>.lnk" in the directory (the user's desktop by default) and returns its path.
		public static string Create(string targetPath, string name, string? directory = null)
		{
			directory ??= Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
			string linkPath = Path.Combine(directory, SanitizeFileName(name) + ".lnk");

			var link = (IShellLinkW)new ShellLink();
			try
			{
				link.SetPath(targetPath);
				link.SetWorkingDirectory(Path.GetDirectoryName(targetPath) ?? "");
				link.SetDescription($"Launch {name}");
				link.SetIconLocation(targetPath, 0);
				((IPersistFile)link).Save(linkPath, true);
			}
			finally
			{
				Marshal.FinalReleaseComObject(link);
			}
			return linkPath;
		}

		public static string? TryGetTarget(string linkPath)
		{
			IShellLinkW? link = null;
			try
			{
				link = (IShellLinkW)new ShellLink();
				((IPersistFile)link).Load(linkPath, 0 /* STGM_READ */);
				var buffer = new StringBuilder(1024);
				link.GetPath(buffer, buffer.Capacity, IntPtr.Zero, SLGP_RAWPATH);
				string target = Environment.ExpandEnvironmentVariables(buffer.ToString());
				return string.IsNullOrEmpty(target) ? null : target;
			}
			catch (Exception)
			{
				return null; // unreadable or non-file shortcut (e.g. a URL or shell folder)
			}
			finally
			{
				if (link != null)
					Marshal.FinalReleaseComObject(link);
			}
		}

		// Drops characters Windows forbids in file names, e.g. the colon in "Dark Souls: Remastered".
		public static string SanitizeFileName(string name)
		{
			char[] invalid = Path.GetInvalidFileNameChars();
			string cleaned = new string(name.Where(c => !invalid.Contains(c)).ToArray());
			return string.Join(' ', cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries));
		}

		private static string Normalize(string path)
		{
			try
			{
				return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
			}
			catch (Exception)
			{
				return path;
			}
		}

		private const uint SLGP_RAWPATH = 0x4;

		[ComImport, Guid("00021401-0000-0000-C000-000000000046")]
		private class ShellLink { }

		[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
		private interface IShellLinkW
		{
			void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
			void GetIDList(out IntPtr ppidl);
			void SetIDList(IntPtr pidl);
			void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
			void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
			void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
			void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
			void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
			void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
			void GetHotkey(out short pwHotkey);
			void SetHotkey(short wHotkey);
			void GetShowCmd(out int piShowCmd);
			void SetShowCmd(int iShowCmd);
			void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
			void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
			void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
			void Resolve(IntPtr hwnd, uint fFlags);
			void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
		}
	}
}
