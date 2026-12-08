using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using Nox.CCK.Utils;

namespace Nox.ModLoader.Typing {
	/// <summary>
	/// A file or a folder a mod asks the builders to copy into the build output folder
	/// (<c>output</c> of <c>nox.mod.json</c>): hosting configuration, launcher script, ...
	/// <para>
	/// JSON accepts a bare path, a bare object or an array of both (<c>["nginx.conf", {"from": "web/nginx.conf", "to": "nginx.conf"}]</c>).
	/// <c>from</c> is relative to the mod folder, <c>to</c> is relative to the output folder and defaults
	/// to <c>from</c>. Both a file and a folder (copied recursively) are accepted.
	/// </para>
	/// </summary>
	public class ModOutput {
		public string From { get; private set; }
		public string To { get; private set; }
		public Compatibility Platforms { get; private set; }
		public Compatibility Architectures { get; private set; }

		public bool IsCompatible(Platform platform, Architecture architecture)
			=> Platforms.Allows(platform.GetPlatformName()) && Architectures.Allows(architecture.GetArchitectureName());

		public static ModOutput[] LoadFromJson(JToken token) {
			if (token == null || token.Type is JTokenType.Null or JTokenType.Undefined)
				return Array.Empty<ModOutput>();

			if (token is JArray array)
				return array.Select(LoadEntry).Where(entry => entry != null).ToArray();

			var single = LoadEntry(token);
			return single == null ? Array.Empty<ModOutput>() : new[] { single };
		}

		public JToken ToJson() {
			if (To == From && Platforms.IsEmpty && Architectures.IsEmpty)
				return From;

			var json = new JObject { ["from"] = From };
			if (To != From)
				json["to"] = To;
			if (Platforms.ToJson() is { } platforms)
				json["platforms"] = platforms;
			if (Architectures.ToJson() is { } architectures)
				json["architectures"] = architectures;

			return json;
		}

		private static ModOutput LoadEntry(JToken token) {
			if (token is JValue value && value.Type == JTokenType.String)
				return Create(value.Value<string>(), null, null, null);

			if (token is not JObject obj)
				return null;

			return Create(
				Read(obj, "from", "source", "file", "path"),
				Read(obj, "to", "destination", "target"),
				Compatibility.LoadFromJson(obj["platforms"]),
				Compatibility.LoadFromJson(obj["architectures"])
			);
		}

		private static string Read(JObject obj, params string[] keys) {
			foreach (var key in keys) {
				var value = obj[key]?.Value<string>();
				if (!string.IsNullOrWhiteSpace(value))
					return value;
			}

			return null;
		}

		private static ModOutput Create(string from, string to, Compatibility platforms, Compatibility architectures) {
			if (string.IsNullOrWhiteSpace(from))
				return null;

			from = Normalize(from);

			return new ModOutput {
				From          = from,
				To            = string.IsNullOrWhiteSpace(to) ? from : Normalize(to),
				Platforms     = platforms ?? Compatibility.Empty,
				Architectures = architectures ?? Compatibility.Empty
			};
		}

		private static string Normalize(string path)
			=> path.Trim().Replace('\\', '/').TrimStart('/');

		public override string ToString()
			=> From == To ? From : $"{From} -> {To}";
	}
}
