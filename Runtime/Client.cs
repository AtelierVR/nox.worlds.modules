using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Nox.CCK.Mods.Cores;
using Nox.CCK.Mods.Events;
using Nox.CCK.Mods.Initializers;
using Nox.CCK.Utils;
using Nox.CCK.Worlds.CustomMenu;
using Nox.UI;
using Nox.UI.Declarative;
using UnityEngine;

namespace Nox.Worlds.Modules.Runtime {
	/// <summary>
	/// Client side of the custom menu page: registers the document of the loaded world and notifies the
	/// module when a menu shows or hides it.
	/// </summary>
	public class Client : IClientModInitializer {
		/// <summary>Path of the document the world provides.</summary>
		internal const string PAGE_KEY = "world.custom";

		/// <summary>Emitted when a menu shows the custom page (module <c>onMenuShown</c>).</summary>
		internal const string SHOWN_EVENT = "world_custom_shown";

		/// <summary>Emitted when a menu hides the custom page (module <c>onMenuHidden</c>).</summary>
		internal const string HIDDEN_EVENT = "world_custom_hidden";

		private const string MENU_ADDED_EVENT    = "menu_added";
		private const string MENU_REMOVED_EVENT  = "menu_removed";
		private const string SCENE_ADDED_EVENT   = "session_scene_added";
		private const string SCENE_REMOVED_EVENT = "session_scene_removed";

		/// <summary>How often the shown state of the menus is checked.</summary>
		private const int VISIBILITY_POLL_MS = 100;

		internal static IClientModCoreAPI CoreAPI;

		internal static Client Instance;

		internal static IUiAPI UiAPI
			=> CoreAPI?.ModAPI.GetMod("ui")?.GetInstance<IUiAPI>();

		internal static void Emit(string eventName, params object[] data)
			=> CoreAPI?.EventAPI.Emit(eventName, data);

		private EventSubscription[] _events = Array.Empty<EventSubscription>();
		private uint[] _documents = Array.Empty<uint>();

		/// <summary>Menus currently alive, in creation order.</summary>
		private readonly List<IMenu> _menus = new();

		/// <summary>Ids of the menus currently showing the custom page.</summary>
		private readonly HashSet<int> _shown = new();

		/// <summary>Module each shown menu displays, kept to notify it when it disappears.</summary>
		private readonly Dictionary<int, CustomMenuModule> _shownModules = new();

		private CancellationTokenSource _watch;

		/// <summary>
		/// Module of the loaded world, resolved from the world scene descriptor when the scene is
		/// loaded, keyed by scene index (a portal may load another scene).
		/// </summary>
		private readonly Dictionary<int, CustomMenuModule> _modules = new();

		/// <summary>Module of the main loaded scene, or <c>null</c> when the world has no custom menu.</summary>
		internal CustomMenuModule CurrentModule {
			get {
				var bestIndex = int.MaxValue;
				CustomMenuModule module = null;

				foreach (var pair in _modules) {
					if (!pair.Value || pair.Key >= bestIndex)
						continue;
					bestIndex = pair.Key;
					module    = pair.Value;
				}

				return module;
			}
		}

		public void OnInitializeClient(IClientModCoreAPI api) {
			CoreAPI  = api;
			Instance = this;

			_events = new[] {
				api.EventAPI.Subscribe(MENU_ADDED_EVENT, OnMenuAdded),
				api.EventAPI.Subscribe(MENU_REMOVED_EVENT, OnMenuRemoved),
				api.EventAPI.Subscribe(SCENE_ADDED_EVENT, OnSceneAdded),
				api.EventAPI.Subscribe(SCENE_REMOVED_EVENT, OnSceneRemoved),
			};

			var documents = UiAPI?.Documents;

			if (documents != null)
				_documents = new[] {
					documents.Register(new DocumentGenerator(CustomMenuDocument.Create))
				};

			Watch();
		}

		public void OnDisposeClient() {
			StopWatch();

			foreach (var document in _documents)
				UiAPI?.Documents?.Unregister(document);

			_documents = Array.Empty<uint>();

			if (CoreAPI != null)
				foreach (var subscription in _events)
					CoreAPI.EventAPI.Unsubscribe(subscription);

			_events = Array.Empty<EventSubscription>();
			_menus.Clear();
			_shown.Clear();
			_shownModules.Clear();
			_modules.Clear();
			CoreAPI  = null;
			Instance = null;
		}

		#region Module

		/// <summary>
		/// A world scene was loaded: the module is resolved from the scene descriptor (its
		/// <see cref="IWorldDescriptor.Anchor"/> subtree), not by scanning every object of the process.
		/// The anchor is used as a fallback when the descriptor is not in the event payload.
		/// </summary>
		private void OnSceneAdded(EventData context) {
			if (!context.TryGet(1, out int index))
				return;

			_modules[index] = ResolveModule(context);
		}

		private void OnSceneRemoved(EventData context) {
			if (!context.TryGet(1, out int index))
				return;

			_modules.Remove(index);
		}

		/// <summary>Module of the loaded scene: <c>session_scene_added</c> carries (session, index, descriptor, anchor).</summary>
		private static CustomMenuModule ResolveModule(EventData context) {
			if (context.TryGet(2, out IWorldDescriptor descriptor) && descriptor.Anchor &&
			    descriptor.Anchor.TryGetComponentInChildren(out CustomMenuModule module))
				return module;

			if (context.TryGet(3, out GameObject anchor) && anchor &&
			    anchor.TryGetComponentInChildren(out module))
				return module;

			return null;
		}

		#endregion

		#region Menus

		private void OnMenuAdded(EventData context) {
			if (!context.TryGet(0, out IMenu menu) || menu == null)
				return;
			if (!_menus.Contains(menu))
				_menus.Add(menu);
		}

		private void OnMenuRemoved(EventData context) {
			if (!context.TryGet(0, out IMenu menu) || menu == null)
				return;

			_menus.Remove(menu);
			_shown.Remove(menu.Id);
			_shownModules.Remove(menu.Id);
		}

		#endregion

		#region Visibility

		/// <summary>
		/// Watches the menus: a document has no visibility callback, so the shown state is the path of the
		/// menu tab together with the menu being active. Only the menus showing the custom page run the
		/// loop, and toggling a menu is user driven, so the cost is irrelevant.
		/// </summary>
		private void Watch() {
			StopWatch();
			_watch = new CancellationTokenSource();
			WatchAsync(_watch.Token).Forget();
		}

		private async UniTaskVoid WatchAsync(CancellationToken token) {
			try {
				while (true) {
					await UniTask.Delay(VISIBILITY_POLL_MS, cancellationToken: token);

					foreach (var menu in _menus.ToArray())
						Refresh(menu);
				}
			} catch (OperationCanceledException) {
				// The mod is disposed.
			}
		}

		private void Refresh(IMenu menu) {
			var tabs = menu.Tabs;

			if (tabs.Length == 0 || tabs[0].Context?.Path != PAGE_KEY) {
				SetShown(menu, false);
				return;
			}

			if (!CurrentModule) {
				// The world providing the page is gone: leave the page before it becomes inert.
				SetShown(menu, false);
				tabs[0].History.Back();
				return;
			}

			SetShown(menu, menu.Active);
		}

		private void SetShown(IMenu menu, bool shown) {
			if (_shown.Contains(menu.Id) == shown)
				return;

			var module = CurrentModule;

			if (shown) {
				_shown.Add(menu.Id);
				_shownModules[menu.Id] = module;
			} else {
				_shown.Remove(menu.Id);
				_shownModules.Remove(menu.Id, out module);
			}

			if (module) {
				if (shown)
					module.onMenuShown?.Invoke();
				else
					module.onMenuHidden?.Invoke();
			}

			Emit(
				shown ? SHOWN_EVENT : HIDDEN_EVENT,
				module ? module.gameObject : null,
				menu.Id
			);
		}

		private void StopWatch() {
			if (_watch == null)
				return;
			_watch.Cancel();
			_watch.Dispose();
			_watch = null;
		}

		#endregion
	}
}
