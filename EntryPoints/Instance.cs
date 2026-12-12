using System;
using System.Linq;
using System.Reflection;
using Nox.CCK.Mods.Initializers;

namespace Nox.ModLoader.EntryPoints {
	public class Instance {
		private static readonly string[] UpdateMethods = {
			nameof(IModInitializer.OnUpdate),
			nameof(IEditorModInitializer.OnUpdateEditor),
			nameof(IMainModInitializer.OnUpdateMain),
			nameof(IClientModInitializer.OnUpdateClient),
			nameof(IServerModInitializer.OnUpdateServer),
		};

		private static readonly string[] FixedUpdateMethods = {
			nameof(IModInitializer.OnFixedUpdate),
			nameof(IEditorModInitializer.OnFixedUpdateEditor),
			nameof(IMainModInitializer.OnFixedUpdateMain),
			nameof(IClientModInitializer.OnFixedUpdateClient),
			nameof(IServerModInitializer.OnFixedUpdateServer),
		};

		private static readonly string[] LateUpdateMethods = {
			nameof(IModInitializer.OnLateUpdate),
			nameof(IEditorModInitializer.OnLateUpdateEditor),
			nameof(IMainModInitializer.OnLateUpdateMain),
			nameof(IClientModInitializer.OnLateUpdateClient),
			nameof(IServerModInitializer.OnLateUpdateServer),
		};

		/// <summary>Interfaces d'initialisation implémentées par l'instance (testé à chaque phase, chaque frame).</summary>
		[Flags]
		public enum Kinds {
			None   = 0,
			Main   = 1 << 0,
			Editor = 1 << 1,
			Server = 1 << 2,
			Client = 1 << 3,
		}

		public readonly IModInitializer Reference;

		public readonly Kinds Kind;

		public readonly bool HasUpdate;
		public readonly bool HasFixedUpdate;
		public readonly bool HasLateUpdate;

		public Instance(EntryPoint _, IModInitializer reference) {
			Reference      = reference;
			Kind           = KindsOf(reference);
			HasUpdate      = HasOneMethod(UpdateMethods);
			HasFixedUpdate = HasOneMethod(FixedUpdateMethods);
			HasLateUpdate  = HasOneMethod(LateUpdateMethods);
		}

		private static Kinds KindsOf(IModInitializer reference) {
			var kinds = Kinds.None;
			if (reference is IMainModInitializer) kinds |= Kinds.Main;
			if (reference is IEditorModInitializer) kinds |= Kinds.Editor;
			if (reference is IServerModInitializer) kinds |= Kinds.Server;
			if (reference is IClientModInitializer) kinds |= Kinds.Client;
			return kinds;
		}

		private bool HasOneMethod(string[] names) {
			var type = Reference.GetType();
			return names
				.Select(methodName => type.GetMethod(methodName))
				.Any(method => method != null && !IsMethodEmpty(method));
		}

		private static bool IsMethodEmpty(MethodInfo method) {
			try {
				if (method == null) return true;
				var body = method.GetMethodBody();
				if (body == null) return true;
				var il = body.GetILAsByteArray();
				return il.Length == 1 && il[0] == 0x2A;
			} catch {
				return false;
			}
		}
	}
}