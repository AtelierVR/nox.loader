using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Nox.ModLoader.Core.Libs {
	/// <summary>
	/// Plugin folders of the packages that only ship code and native libraries (the "library" packages, like the
	/// CCK). Their binaries belong to the project rather than to a mod, so any mod that needs one loads it through
	/// its own <see cref="Nox.CCK.Mods.Libs.ILibAPI"/> instead of carrying a copy of it.
	/// </summary>
	internal static class LibraryPlugins {
		private static string[] _folders;

		public static string[] Folders
			=> _folders ??= Discover();

		public static void Reset()
			=> _folders = null;

		private static string[] Discover() {
			var subFolders = LibManager.GetSubFolders();
			var roots = new List<string>();

#if UNITY_EDITOR
			roots.AddRange(LibraryRoots());
#endif
			// A player build puts every native plugin of the project in the Plugins folder of the player.
			roots.Add(Path.Combine(Application.dataPath, "Plugins"));

			return roots
				.SelectMany(root => subFolders.Select(sub => Path.Combine(root, sub)))
				.Where(Directory.Exists)
				.Distinct()
				.ToArray();
		}

#if UNITY_EDITOR
		/// <summary>Plugins folder of every package whose manifest declares it as a library.</summary>
		private static IEnumerable<string> LibraryRoots() {
			foreach (var folder in ManifestFolders())
				if (IsLibrary(folder))
					yield return Path.Combine(folder, "Plugins");
		}

		private static bool IsLibrary(string folder) {
			try {
				var json = JObject.Parse(File.ReadAllText(Path.Combine(folder, "nox.mod.json")));

				return string.Equals(json.Value<string>("type"), "library", StringComparison.OrdinalIgnoreCase);
			} catch (Exception) {
				return false;
			}
		}

		private static IEnumerable<string> ManifestFolders() {
			var data = Application.dataPath;
			var roots = new[] {
				data,
				Path.Combine(data, "..", "Packages"),
				Path.Combine(data, "..", "Library", "PackageCache")
			};

			foreach (var root in roots) {
				if (!Directory.Exists(root))
					continue;

				foreach (var manifest in Directory.GetFiles(root, "nox.mod.json", SearchOption.AllDirectories))
					yield return Path.GetDirectoryName(manifest) ?? string.Empty;
			}
		}
#endif
	}
}
