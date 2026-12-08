using System;
using Nox.CCK.Mods.Metadata;
using Nox.CCK.Utils;

namespace Nox.ModLoader.Typing {
	/// <summary>
	/// Target compatibility of a mod metadata, without forcing callers to know the concrete type.
	/// Metadata that does not carry the constraint sections (an older or third-party implementation)
	/// is considered compatible with everything.
	/// </summary>
	public static class ModCompatibility {
		public static bool IsCompatible(this IModMetadata metadata, Platform platform) {
			if (metadata is not ModMetadata mod)
				return true;

			return mod.IsCompatible(platform);
		}

		public static bool IsCompatible(this IModMetadata metadata, Platform platform, Architecture architecture) {
			if (metadata is not ModMetadata mod)
				return true;

			return mod.IsCompatible(platform, architecture);
		}

		/// <summary>
		/// Why the mod cannot run on the target, or <c>null</c> when it can.
		/// </summary>
		public static string IncompatibilityReason(this IModMetadata metadata, Platform platform) {
			if (metadata is not ModMetadata mod)
				return null;

			return mod.IncompatibilityReason(platform);
		}

		/// <summary>
		/// Files and folders the builders have to copy into the output folder, empty when the metadata
		/// does not carry the section.
		/// </summary>
		public static ModOutput[] GetOutput(this IModMetadata metadata)
			=> metadata is ModMetadata mod ? mod.Output : Array.Empty<ModOutput>();
	}
}
