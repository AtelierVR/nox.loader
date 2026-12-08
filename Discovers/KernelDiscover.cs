using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Nox.CCK.Utils;
using Nox.ModLoader.Mods;
using Nox.ModLoader.Typing;
using UnityEngine;
using UnityEngine.Networking;
using Logger = Nox.CCK.Utils.Logger;

namespace Nox.ModLoader.Discovers {
	public class KernelDiscover : IDiscover {
		private static IDiscover _instance;

		public static IDiscover Instance
			=> _instance ?? new KernelDiscover();

		public KernelDiscover() {
			_instance = this;
		}

		/// <summary>
		/// Content of <c>game_data.json</c>, fetched ahead of the discovery when the platform cannot read it
		/// synchronously (a browser reaches it over HTTP).
		/// </summary>
		private static string _gameData;

		/// <summary>
		/// Loads <c>Nox/game_data.json</c> before <see cref="FindAllPackages"/> runs. A no-op outside a
		/// browser, where the discovery reads the file itself.
		/// </summary>
		public static UniTask<bool> PreloadAsync() {
#if UNITY_WEBGL && !UNITY_EDITOR
			return PreloadWebAsync();
#else
			return UniTask.FromResult(true);
#endif
		}

#if UNITY_WEBGL && !UNITY_EDITOR
		private static async UniTask<bool> PreloadWebAsync() {
			if (_gameData != null)
				return true;

			var url = GameDataUrl();

			using var request = UnityWebRequest.Get(url);
			try {
				await request.SendWebRequest();
			} catch (Exception e) {
				Logger.LogError(new Exception($"Failed to fetch {url}", e));
				return false;
			}

			if (request.result != UnityWebRequest.Result.Success) {
				Logger.LogError($"Failed to fetch {url}: {request.error}");
				return false;
			}

			_gameData = request.downloadHandler.text;
			return true;
		}

		/// <summary>
		/// URL of the game data: the build writes it next to <c>index.html</c>, and in a browser
		/// <see cref="Application.dataPath"/> is itself a URL (so <see cref="Path.Combine"/> would ruin the
		/// scheme). Resolving it against the page also handles a build served from a sub-folder.
		/// </summary>
		private static string GameDataUrl()
			=> Uri.TryCreate(Application.absoluteURL, UriKind.Absolute, out var page)
				? new Uri(page, "Nox/game_data.json").AbsoluteUri
				: $"{Application.dataPath.TrimEnd('/')}/Nox/game_data.json";
#endif

		/// <summary>
		/// The raw game data: preloaded in a browser, read from disk everywhere else.
		/// </summary>
		private static string ReadGameData() {
			if (_gameData != null)
				return _gameData;
#if UNITY_WEBGL && !UNITY_EDITOR
			return null;
#else
			return File.ReadAllText(Path.Combine(Application.dataPath, "Nox", "game_data.json"));
#endif
		}

		public ModMetadata[] FindAllPackages() {
			#if UNITY_EDITOR
			List<ModMetadata> packages = new();

			Logger.LogDebug("Finding kernel mods with Mod Metadata...");

			foreach (var noxmod in EnumerateModManifests()) {
				try {
					var noxobj = ModMetadata.LoadFromPath(noxmod);
					if (noxobj == null)
						continue;
					var folder                     = Path.GetDirectoryName(noxmod) ?? string.Empty;
					noxobj.InternalData["folder"]   = folder;
					noxobj.InternalData["manifest"] = noxmod;
					noxobj.InternalData["assets"]   = Path.Combine(folder, "Assets");
					noxobj.InternalDDiscover        = this;
					packages.Add(noxobj);
				} catch (Exception e) {
					Logger.LogError(new Exception($"Error loading mod metadata from {noxmod}", e));
					continue;
				}
			}

			if (packages.Count == 0)
				return Array.Empty<ModMetadata>();

			Logger.LogDebug("Found " + packages.Count + " kernel mod(s):");
			foreach (var package in packages)
				Logger.LogDebug(" - " + package.Id);

			return packages.ToArray();
			#else
            List<ModMetadata> packages = new();
            Logger.Log("Finding kernel mods with GameData...");

            try
            {
                var json = ReadGameData();
                if (json == null)
                {
                    Logger.LogError("game_data.json was not preloaded: skipping kernel mods...");
                    return packages.ToArray();
                }

                var dataObject = JObject.Parse(json);

                List<ModMetadata> mods = new();
                foreach (var mod in dataObject.GetValue("mods").ToList())
                {
                    var noxobj = ModMetadata.LoadFromJson(mod.ToObject<JObject>());
                    if (noxobj == null) continue;

                    var kernel = noxobj.GetCustom<JObject>("kernel");
                    if (kernel == null) continue;

                    var active = kernel.GetValue("active").ToObject<bool>();
                    var folder = kernel.GetValue("base_path").ToObject<string>();
                    if (!active || string.IsNullOrEmpty(folder)) continue;

                    noxobj.InternalData["folder"] = folder;
                    noxobj.InternalDDiscover = this;
                    packages.Add(noxobj);
                }
                return packages.ToArray();
            }
            catch (Exception e)
            {
                Logger.LogError(e);
                Logger.LogError("game_data.asset not found! Skipping kernel mods...");
                return packages.ToArray();
            }
			#endif
		}

		/// <summary>
		/// Enumerate every <c>nox.mod.json</c> manifest in the project (Assets and Packages).
		/// </summary>
		private IEnumerable<string> EnumerateModManifests() {
			var modFiles = new List<string>();
#if !(UNITY_WEBGL && !UNITY_EDITOR)
			modFiles.AddRange(Directory.GetFiles(Application.dataPath, "nox.mod.json", SearchOption.AllDirectories));
			#if UNITY_EDITOR
			// Packages/ — local file: packages
			var packagesDir = Path.Combine(Application.dataPath, "..", "Packages");
			if (Directory.Exists(packagesDir))
				modFiles.AddRange(Directory.GetFiles(packagesDir, "nox.mod.json", SearchOption.AllDirectories));
			// Library/PackageCache/ — git/upm packages resolved from manifest.json
			var cacheDir = Path.Combine(Application.dataPath, "..", "Library", "PackageCache");
			if (Directory.Exists(cacheDir))
				try {
					modFiles.AddRange(Directory.GetFiles(cacheDir, "nox.mod.json", SearchOption.AllDirectories));
				} catch (DirectoryNotFoundException e) {
					Logger.LogWarning($"Skipping inaccessible PackageCache directory: {e.Message}");
				}
			#endif
#endif
			return modFiles;
		}

		public ModMetadata FindPackage(string id) {
			foreach (var noxmod in EnumerateModManifests()) {
				try {
					var noxobj = ModMetadata.LoadFromPath(noxmod);
					if (noxobj == null)
						continue;
					if (noxobj.Id != id && !(noxobj.Provides?.Contains(id) ?? false))
						continue;
					var folder                     = Path.GetDirectoryName(noxmod) ?? string.Empty;
					noxobj.InternalData["folder"] = folder;
					noxobj.InternalDDiscover      = this;
					return noxobj;
				} catch {
					// Ignore malformed manifests.
				}
			}
			return null;
		}

		public Mod CreateMod(ModMetadata metadata)
			=> new KernelMod { _metadata = metadata };
	}
}
