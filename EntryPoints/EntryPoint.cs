using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Cysharp.Threading.Tasks;
using Nox.CCK.Mods.Initializers;
using Nox.ModLoader.Loader;
using Nox.ModLoader.Mods;

namespace Nox.ModLoader.EntryPoints {
	// ReSharper disable MethodHasAsyncOverload
	public class EntryPoint : IDisposable {
		public const string MainEntry   = "main";
		public const string ClientEntry = "client";
		public const string ServerEntry = "server";
		public const string EditorEntry = "editor";

		internal readonly Mod              Mod;
		internal readonly string           Name;
		private           bool             _enabled;
		private           Instance[]       _instances;
		private           InitializerState _state = InitializerState.None;

		public EntryPoint(Mod mod, string entry) {
			Mod  = mod;
			Name = entry;
		}

		public bool IsEnabled()
			=> _enabled;

		/// <summary>
		/// First instance of the entry that implements <typeparamref name="TI"/>.
		/// <para>
		/// Written as a loop rather than <c>Select(e =&gt; e.Reference).OfType&lt;TI&gt;().FirstOrDefault()</c>:
		/// the chain allocated a closure, two iterators and a buffer on every call, and the mod API getters
		/// (<c>ControllerAPI</c>, <c>AvatarAPI</c>, <c>UserAPI</c>, ...) look their instance up on every access —
		/// several times per frame.
		/// </para>
		/// </summary>
		public TI GetInstance<TI>() {
			if (_instances == null)
				return default;

			for (var i = 0; i < _instances.Length; i++)
				if (_instances[i].Reference is TI typed)
					return typed;

			return default;
		}

		public TI[] GetInstances<TI>() {
			if (_instances == null)
				return Array.Empty<TI>();

			var found = new List<TI>();
			for (var i = 0; i < _instances.Length; i++)
				if (_instances[i].Reference is TI typed)
					found.Add(typed);

			return found.ToArray();
		}

		public void Disable() {
			if (!_enabled) return;
			_enabled = false;
			Mod.CoreAPI.EventAPI.Emit("mod_disabled", Mod, Name);
		}

		public bool HasUpdate      = true;
		public bool HasFixedUpdate = true;
		public bool HasLateUpdate  = true;

		public void Enable() {
			if (_enabled) return;

			_instances ??= this.Instantiate<IModInitializer>()
				.Select(e => new Instance(this, e))
				.ToArray();

			HasUpdate      = _instances.Any(i => i.HasUpdate);
			HasFixedUpdate = _instances.Any(i => i.HasFixedUpdate);
			HasLateUpdate  = _instances.Any(i => i.HasLateUpdate);

			_enabled = true;
			Mod.CoreAPI.EventAPI.Emit("mod_enabled", Mod, Name);
		}

		// ReSharper disable Unity.PerformanceAnalysis
		public void Dispose() {
			Disable();

			if (_instances != null)
				for (var i = _instances.Length - 1; i >= 0; i--)
					if (_instances[i].Reference is IDisposable disposable)
						disposable.Dispose();

			_instances = null;
		}

		public async UniTask OnInitialize() {
			if (!IsEnabled() || _state != InitializerState.None)
				return;

			var eventCtx = Mod.CoreAPI.EventAPI;
			var profiler = Mod._profiler;
			_state = InitializerState.Initialized;

			eventCtx.Emit(new ModEventContext("mod_initialize", Mod, Name, ExecutionEventStatus.Pre));
			profiler.Set("initialize", Name, Profiler.At.Start, DateTime.UtcNow);

			for (var i = 0; i < _instances.Length; i++) {
				var instance = _instances[i].Reference;

				profiler.Set("initialize", Name, i.ToString(), Profiler.At.Start, DateTime.UtcNow);
				eventCtx.Emit("mod_initialize", Mod, Name, ExecutionEventStatus.Start, instance);

				try {
					instance.OnInitialize(Mod.CoreAPI);
					await instance.OnInitializeAsync(Mod.CoreAPI);

					if (instance is IMainModInitializer m) {
						m.OnInitializeMain(Mod.CoreAPI);
						await m.OnInitializeMainAsync(Mod.CoreAPI);
					}

					if (instance is IEditorModInitializer e) {
						e.OnInitializeEditor(Mod.CoreAPI);
						await e.OnInitializeEditorAsync(Mod.CoreAPI);
					}

					if (instance is IServerModInitializer s) {
						s.OnInitializeServer(Mod.CoreAPI);
						await s.OnInitializeServerAsync(Mod.CoreAPI);
					}

					if (instance is IClientModInitializer c) {
						c.OnInitializeClient(Mod.CoreAPI);
						await c.OnInitializeClientAsync(Mod.CoreAPI);
					}

					eventCtx.Emit("mod_initialize", Mod, Name, ExecutionEventStatus.Success, instance);
				} catch (Exception e) {
					Mod.CoreAPI.LoggerAPI.LogException(new Exception($"Failed to initialize mod {Mod.Metadata.Id}@{Mod.Metadata.Version}", e));
					eventCtx.Emit("mod_initialize", Mod, Name, ExecutionEventStatus.Error, instance, e);
				}

				profiler.Set("initialize", Name, i.ToString(), Profiler.At.End, DateTime.UtcNow);
			}

			profiler.Set("initialize", Name, Profiler.At.End, DateTime.UtcNow);
		}

		public async UniTask OnPostInitialize() {
			if (!IsEnabled() || _state != InitializerState.Initialized)
				return;
			_state = InitializerState.PostInitialized;

			var eventCtx = Mod.CoreAPI.EventAPI;
			var profiler = Mod._profiler;
			eventCtx.Emit(new ModEventContext("mod_post_initialize", Mod, Name, ExecutionEventStatus.Pre));
			profiler.Set("post_initialize", Name, Profiler.At.Start, DateTime.UtcNow);

			for (var i = 0; i < _instances.Length; i++) {
				var instance = _instances[i].Reference;

				profiler.Set("post_initialize", Name, i.ToString(), Profiler.At.Start, DateTime.UtcNow);
				eventCtx.Emit("mod_post_initialize", Mod, Name, ExecutionEventStatus.Start, instance);

				try {
					instance.OnPostInitialize();
					await instance.OnPostInitializeAsync();

					if (instance is IMainModInitializer m) {
						m.OnPostInitializeMain();
						await m.OnPostInitializeMainAsync();
					}

					if (instance is IEditorModInitializer e) {
						e.OnPostInitializeEditor();
						await e.OnPostInitializeEditorAsync();
					}

					if (instance is IServerModInitializer s) {
						s.OnPostInitializeServer();
						await s.OnPostInitializeServerAsync();
					}

					if (instance is IClientModInitializer c) {
						c.OnPostInitializeClient();
						await c.OnPostInitializeClientAsync();
					}

					eventCtx.Emit("mod_post_initialize", Mod, Name, ExecutionEventStatus.Success, instance);
				} catch (Exception e) {
					Mod.CoreAPI.LoggerAPI.LogException(new Exception($"Failed to post-initialize mod {Mod.Metadata.Id}@{Mod.Metadata.Version}", e));
					eventCtx.Emit("mod_post_initialize", Mod, Name, ExecutionEventStatus.Error, instance, e);
				}

				profiler.Set("post_initialize", Name, i.ToString(), Profiler.At.End, DateTime.UtcNow);
			}

			profiler.Set("post_initialize", Name, Profiler.At.End, DateTime.UtcNow);
		}

		public async UniTask OnPreDispose() {
			// Ne dispose que les entrées qui ont été désactivées ou qui n'ont jamais été initialisées
			if (IsEnabled() || _state != InitializerState.PostInitialized)
				return;
			_state = InitializerState.PreDisposed;
			var eventCtx = Mod.CoreAPI.EventAPI;
			var profiler = Mod._profiler;

			eventCtx.Emit(new ModEventContext("mod_pre_dispose", Mod, Name, ExecutionEventStatus.Pre));
			profiler.Set("pre_dispose", Name, Profiler.At.Start, DateTime.UtcNow);

			for (var i = 0; i < _instances.Length; i++) {
				var instance = _instances[i].Reference;

				profiler.Set("pre_dispose", Name, i.ToString(), Profiler.At.Start, DateTime.UtcNow);
				eventCtx.Emit("mod_pre_dispose", Mod, Name, ExecutionEventStatus.Start, instance);

				try {
					if (instance is IClientModInitializer c) {
						c.OnPreDisposeClient();
						await c.OnPreDisposeClientAsync();
					}

					if (instance is IServerModInitializer s) {
						s.OnPreDisposeServer();
						await s.OnPreDisposeServerAsync();
					}

					if (instance is IEditorModInitializer e) {
						e.OnPreDisposeEditor();
						await e.OnPreDisposeEditorAsync();
					}

					if (instance is IMainModInitializer m) {
						m.OnPreDisposeMain();
						await m.OnPreDisposeMainAsync();
					}

					instance.OnPreDispose();
					await instance.OnPreDisposeAsync();

					eventCtx.Emit("mod_pre_dispose", Mod, Name, ExecutionEventStatus.Success, instance);
				} catch (Exception e) {
					Mod.CoreAPI.LoggerAPI.LogException(new Exception($"Failed to pre-dispose mod {Mod.Metadata.Id}@{Mod.Metadata.Version}", e));
					eventCtx.Emit("mod_pre_dispose", Mod, Name, ExecutionEventStatus.Error, instance, e);
				}

				profiler.Set("pre_dispose", Name, i.ToString(), Profiler.At.End, DateTime.UtcNow);
			}

			profiler.Set("pre_dispose", Name, Profiler.At.End, DateTime.UtcNow);
		}


		public async UniTask OnDispose() {
			// Ne dispose que les entrées qui ont été désactivées
			if (IsEnabled() || _state != InitializerState.PreDisposed)
				return;
			_state = InitializerState.Disposed;
			var eventCtx = Mod.CoreAPI.EventAPI;
			var profiler = Mod._profiler;

			eventCtx.Emit(new ModEventContext("mod_dispose", Mod, Name, ExecutionEventStatus.Pre));
			profiler.Set("dispose", Name, Profiler.At.Start, DateTime.UtcNow);

			for (var i = _instances.Length - 1; i >= 0; i--) {
				var instance = _instances[i].Reference;

				profiler.Set("dispose", Name, i.ToString(), Profiler.At.Start, DateTime.UtcNow);
				eventCtx.Emit("mod_dispose", Mod, Name, ExecutionEventStatus.Start, instance);

				try {
					if (instance is IClientModInitializer c) {
						c.OnDisposeClient();
						await c.OnDisposeClientAsync();
					}

					if (instance is IServerModInitializer s) {
						s.OnDisposeServer();
						await s.OnDisposeServerAsync();
					}

					if (instance is IEditorModInitializer e) {
						e.OnDisposeEditor();
						await e.OnDisposeEditorAsync();
					}

					if (instance is IMainModInitializer m) {
						m.OnDisposeMain();
						await m.OnDisposeMainAsync();
					}

					instance.OnDispose();
					await instance.OnDisposeAsync();

					eventCtx.Emit("mod_dispose", Mod, Name, ExecutionEventStatus.Success, instance);
				} catch (Exception e) {
					Mod.CoreAPI.LoggerAPI.LogException(new Exception($"Failed to dispose mod {Mod.Metadata.Id}@{Mod.Metadata.Version}", e));
					eventCtx.Emit("mod_dispose", Mod, Name, ExecutionEventStatus.Error, instance, e);
				}

				profiler.Set("dispose", Name, i.ToString(), Profiler.At.End, DateTime.UtcNow);
			}

			profiler.Set("dispose", Name, Profiler.At.End, DateTime.UtcNow);
		}

		/// <summary>
		/// Variante <b>synchrone</b> de <see cref="OnPreDispose"/> : les callbacks synchrones des
		/// initializers sont invoqués, puis leurs variantes asynchrones attendues de façon bornée
		/// (voir <see cref="LoaderManager.WaitSync"/>).
		/// <para>
		/// À utiliser avant un reload de domaine : les continuations UniTask pompées par la player
		/// loop ne tourneront plus. Les variantes <c>*Async</c> sont donc appelées directement et
		/// attendues, sans garantir qu'elles aillent au bout.
		/// </para>
		/// </summary>
		public void OnPreDisposeSync() {
			// Même garde que la version async : il faut que l'entrée soit désactivée.
			if (IsEnabled() || _state != InitializerState.PostInitialized)
				return;
			_state = InitializerState.PreDisposed;

			for (var i = 0; i < _instances.Length; i++) {
				var instance = _instances[i].Reference;
				try {
					if (instance is IClientModInitializer c) {
						c.OnPreDisposeClient();
						WaitSync(c.OnPreDisposeClientAsync(), nameof(c.OnPreDisposeClientAsync));
					}
					if (instance is IServerModInitializer s) {
						s.OnPreDisposeServer();
						WaitSync(s.OnPreDisposeServerAsync(), nameof(s.OnPreDisposeServerAsync));
					}
					if (instance is IEditorModInitializer e) {
						e.OnPreDisposeEditor();
						WaitSync(e.OnPreDisposeEditorAsync(), nameof(e.OnPreDisposeEditorAsync));
					}
					if (instance is IMainModInitializer m) {
						m.OnPreDisposeMain();
						WaitSync(m.OnPreDisposeMainAsync(), nameof(m.OnPreDisposeMainAsync));
					}

					instance.OnPreDispose();
					WaitSync(instance.OnPreDisposeAsync(), nameof(instance.OnPreDisposeAsync));
				} catch (Exception e) {
					Mod.CoreAPI.LoggerAPI.LogException(new Exception($"Failed to pre-dispose mod {Mod.Metadata.Id}@{Mod.Metadata.Version}", e));
				}
			}
		}

		/// <summary>
		/// Variante <b>synchrone</b> de <see cref="OnDispose"/>. Voir <see cref="OnPreDisposeSync"/>.
		/// </summary>
		public void OnDisposeSync() {
			if (IsEnabled() || _state != InitializerState.PreDisposed)
				return;
			_state = InitializerState.Disposed;

			for (var i = 0; i < _instances.Length; i++) {
				var instance = _instances[i].Reference;
				try {
					if (instance is IClientModInitializer c) {
						c.OnDisposeClient();
						WaitSync(c.OnDisposeClientAsync(), nameof(c.OnDisposeClientAsync));
					}
					if (instance is IServerModInitializer s) {
						s.OnDisposeServer();
						WaitSync(s.OnDisposeServerAsync(), nameof(s.OnDisposeServerAsync));
					}
					if (instance is IEditorModInitializer e) {
						e.OnDisposeEditor();
						WaitSync(e.OnDisposeEditorAsync(), nameof(e.OnDisposeEditorAsync));
					}
					if (instance is IMainModInitializer m) {
						m.OnDisposeMain();
						WaitSync(m.OnDisposeMainAsync(), nameof(m.OnDisposeMainAsync));
					}

					instance.OnDispose();
					WaitSync(instance.OnDisposeAsync(), nameof(instance.OnDisposeAsync));
				} catch (Exception e) {
					Mod.CoreAPI.LoggerAPI.LogException(new Exception($"Failed to dispose mod {Mod.Metadata.Id}@{Mod.Metadata.Version}", e));
				}
			}
		}

		/// <summary>
		/// Attend la variante asynchrone d'un callback de dispose, de façon bornée
		/// (voir <see cref="LoaderManager.WaitSync"/>).
		/// </summary>
		private void WaitSync(UniTask task, string callback)
			=> LoaderManager.WaitSync(task, $"{Mod.Metadata.Id}@{Name}.{callback}");

		public void OnUpdate() {
			if (!IsEnabled() || _state != InitializerState.PostInitialized || !HasUpdate)
				return;

			var recording = Profiler.IsRecording;
			var profiler  = Mod._profiler;
			if (recording)
				profiler.Set("update", Name, Profiler.At.Start);

			for (var i = 0; i < _instances.Length; i++) {
				var instance = _instances[i].Reference;
				var kind     = _instances[i].Kind;
				if (recording)
					profiler.Set("update", Name, i, Profiler.At.Start);

				try {
					instance.OnUpdate();

					if ((kind & Instance.Kinds.Main) != 0)
						((IMainModInitializer)instance).OnUpdateMain();

					if ((kind & Instance.Kinds.Editor) != 0)
						((IEditorModInitializer)instance).OnUpdateEditor();

					if ((kind & Instance.Kinds.Server) != 0)
						((IServerModInitializer)instance).OnUpdateServer();

					if ((kind & Instance.Kinds.Client) != 0)
						((IClientModInitializer)instance).OnUpdateClient();
				} catch (Exception e) {
					Mod.CoreAPI.LoggerAPI.LogException(new Exception($"Failed to update mod {Mod.Metadata.Id}@{Mod.Metadata.Version}", e));
				}

				if (recording)
					profiler.Set("update", Name, i, Profiler.At.End);
			}

			if (recording)
				profiler.Set("update", Name, Profiler.At.End);
		}

		public void OnFixedUpdate() {
			if (!IsEnabled() || _state != InitializerState.PostInitialized || !HasFixedUpdate)
				return;

			var recording = Profiler.IsRecording;
			var profiler  = Mod._profiler;
			if (recording)
				profiler.Set("fixed_update", Name, Profiler.At.Start);

			for (var i = 0; i < _instances.Length; i++) {
				var instance = _instances[i].Reference;
				var kind     = _instances[i].Kind;
				if (recording)
					profiler.Set("fixed_update", Name, i, Profiler.At.Start);

				try {
					instance.OnFixedUpdate();

					if ((kind & Instance.Kinds.Main) != 0)
						((IMainModInitializer)instance).OnFixedUpdateMain();

					if ((kind & Instance.Kinds.Editor) != 0)
						((IEditorModInitializer)instance).OnFixedUpdateEditor();

					if ((kind & Instance.Kinds.Server) != 0)
						((IServerModInitializer)instance).OnFixedUpdateServer();

					if ((kind & Instance.Kinds.Client) != 0)
						((IClientModInitializer)instance).OnFixedUpdateClient();
				} catch (Exception e) {
					Mod.CoreAPI.LoggerAPI.LogException(new Exception($"Failed to fixed-update mod {Mod.Metadata.Id}@{Mod.Metadata.Version}", e));
				}

				if (recording)
					profiler.Set("fixed_update", Name, i, Profiler.At.End);
			}

			if (recording)
				profiler.Set("fixed_update", Name, Profiler.At.End);
		}

		public void OnLateUpdate() {
			if (!IsEnabled() || _state != InitializerState.PostInitialized || !HasLateUpdate)
				return;

			var recording = Profiler.IsRecording;
			var profiler  = Mod._profiler;
			if (recording)
				profiler.Set("late_update", Name, Profiler.At.Start);

			for (var i = 0; i < _instances.Length; i++) {
				var instance = _instances[i].Reference;
				var kind     = _instances[i].Kind;
				if (recording)
					profiler.Set("late_update", Name, i, Profiler.At.Start);

				try {
					instance.OnLateUpdate();

					if ((kind & Instance.Kinds.Main) != 0)
						((IMainModInitializer)instance).OnLateUpdateMain();

					if ((kind & Instance.Kinds.Editor) != 0)
						((IEditorModInitializer)instance).OnLateUpdateEditor();

					if ((kind & Instance.Kinds.Server) != 0)
						((IServerModInitializer)instance).OnLateUpdateServer();

					if ((kind & Instance.Kinds.Client) != 0)
						((IClientModInitializer)instance).OnLateUpdateClient();
				} catch (Exception e) {
					Mod.CoreAPI.LoggerAPI.LogException(new Exception($"Failed to late-update mod {Mod.Metadata.Id}@{Mod.Metadata.Version}", e));
				}

				if (recording)
					profiler.Set("late_update", Name, i, Profiler.At.End);
			}

			if (recording)
				profiler.Set("late_update", Name, Profiler.At.End);
		}

		#if UNITY_EDITOR
		public void OnEnterPlayMode() {
			if (!IsEnabled() || _state != InitializerState.PostInitialized)
				return;

			var profiler = Mod._profiler;
			profiler.Set("enter_play_mode", Name, Profiler.At.Start, DateTime.UtcNow);

			for (var i = 0; i < _instances.Length; i++) {
				var instance = _instances[i].Reference;
				profiler.Set("enter_play_mode", Name, i.ToString(), Profiler.At.Start, DateTime.UtcNow);

				try {
					if (instance is IMainModInitializer m)
						m.OnEnterPlayMode();
				} catch (Exception e) {
					Mod.CoreAPI.LoggerAPI.LogException(new Exception($"Failed to enter play mode for mod {Mod.Metadata.Id}@{Mod.Metadata.Version}", e));
				}

				profiler.Set("enter_play_mode", Name, i.ToString(), Profiler.At.End, DateTime.UtcNow);
			}

			profiler.Set("enter_play_mode", Name, Profiler.At.End, DateTime.UtcNow);
		}

		public void OnExitPlayMode() {
			if (!IsEnabled() || _state != InitializerState.PostInitialized)
				return;

			var profiler = Mod._profiler;
			profiler.Set("exit_play_mode", Name, Profiler.At.Start, DateTime.UtcNow);

			for (var i = 0; i < _instances.Length; i++) {
				var instance = _instances[i].Reference;
				profiler.Set("exit_play_mode", Name, i.ToString(), Profiler.At.Start, DateTime.UtcNow);

				try {
					if (instance is IMainModInitializer m)
						m.OnExitPlayMode();
				} catch (Exception e) {
					Mod.CoreAPI.LoggerAPI.LogException(new Exception($"Failed to exit play mode for mod {Mod.Metadata.Id}@{Mod.Metadata.Version}", e));
				}

				profiler.Set("exit_play_mode", Name, i.ToString(), Profiler.At.End, DateTime.UtcNow);
			}

			profiler.Set("exit_play_mode", Name, Profiler.At.End, DateTime.UtcNow);
		}
		#endif
	}
}
