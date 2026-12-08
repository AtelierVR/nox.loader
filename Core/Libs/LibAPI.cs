using System;
using System.IO;
using System.Linq;
using Nox.CCK.Mods.Libs;
using Nox.ModLoader.Mods;

namespace Nox.ModLoader.Core.Libs {
	public class LibAPI : ILibAPI {
		private readonly Mod _mod;
		private string MId
			=> _mod.Metadata.Id;

		public LibAPI(Mod mod)
			=> _mod = mod;

		public string[] GetFolders() {
			var subFolders = GetSubFolders();

			// Helper: build a Plugins/{subPath} list from a mod root folder (only existing dirs).
			// Sub-paths are ordered most-specific-first (<platform>/<arch>, <platform>, the <arch>
			// folder of a player build) and the empty sub-path resolves to the Plugins folder itself,
			// so the list always ends with Plugins as the last-resort fallback.
			string[] Build(string root) {
				var pluginsRoot = Path.Combine(root, "Plugins");
				return subFolders
					.Select(sub => Path.Combine(pluginsRoot, sub))
					.Where(Directory.Exists)
					.ToArray();
			}

			string[] folders;

			#if UNITY_EDITOR
			// Editor: plugins live next to the mod's asmdef/folder
			var folder = _mod.GetData<string>("folder");
			if (string.IsNullOrEmpty(folder)) {
				_mod.CoreAPI.LoggerAPI.LogWarning($"Mod {_mod.Metadata.Id} does not have a folder path. Native plugins will not be loaded. This may indicate an issue with the mod's structure or packaging.");
				folders = Array.Empty<string>();
			} else {
				folders = Build(folder);
			}
			#else
			if (_mod is KernelMod) {
				// Kernel mods ship their native plugins into the game's Plugins/<platform>/<arch>/ folder
				folders = Build(UnityEngine.Application.dataPath);
			} else {
				// External (folder) mods keep plugins next to their bundle
				var folder = _mod.GetData<string>("folder");
				if (string.IsNullOrEmpty(folder)) {
					_mod.CoreAPI.LoggerAPI.LogWarning($"Mod {_mod.Metadata.Id} does not have a folder path. Native plugins will not be loaded. This may indicate an issue with the mod's structure or packaging.");
					folders = Array.Empty<string>();
				} else {
					folders = Build(folder);
				}
			}
			#endif

			// The libraries the project ships (the CCK and its kind) are not a mod: the mod that needs one of their
			// native libraries reaches it here instead of carrying a copy of the binary.
			return folders
				.Concat(LibraryPlugins.Folders)
				.Distinct()
				.ToArray();
		}

		public string[] GetLibraries()
			=> LibManager.GetLibraries(MId);

		public string GetExtension()
			=> LibManager.GetExtension();

		public string[] GetSubFolders()
			=> LibManager.GetSubFolders();

		public string ToPath(string name)
			=> LibManager.ToPath(name, GetFolders());


		// ── Delegated to LibManager ──

		public void Load(string name)
			=> LibManager.Load(name, MId, GetFolders());

		public void Unload(string name)
			=> LibManager.Unload(name, MId);

		public IntPtr GetHandle(string name)
			=> LibManager.GetHandle(name, MId);

		public IntPtr GetSymbol(string name, string symbol)
			=> LibManager.GetSymbol(name, symbol, MId);

		public T GetDelegate<T>(string name, string symbol)
			where T : Delegate
			=> LibManager.GetDelegate<T>(name, symbol, MId);

		public void Unload() {
			var libs = LibManager.GetLibraries(MId);
			foreach (var lib in libs)
				Unload(lib);
		}
	}
}
