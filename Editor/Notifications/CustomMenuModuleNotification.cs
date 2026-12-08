using System;
using System.Linq;
using Nox.Assets.Editor;
using Nox.CCK.Worlds;
using Nox.CCK.Worlds.CustomMenu;
using Nox.Worlds.Runtime.Editor;
using UnityEditor;

namespace Nox.Editor.Worlds.Modules {
	/// <summary>
	/// Custom page of the player menu: a module that does not override <see cref="CustomMenuModule.Content"/>
	/// adds no page, so the world provides no custom menu entry (info).
	/// <para>
	/// <see cref="CustomMenuModule"/> is not an <c>IWorldModule</c> (the client resolves it from the world
	/// anchor), so it is searched in the anchor subtree instead of the module list.
	/// </para>
	/// </summary>
	public static class CustomMenuModuleNotification {
		private const string NO_CONTENT_UID = "worlds.modules.custom_menu.no_content";

		[InitializeOnLoadMethod]
		private static void Initialize() {
			WorldDescriptorHelper.OnWorldSelected.AddListener(Update);
			EditorApplication.hierarchyChanged += OnHierarchyChanged;
			Update(WorldDescriptorHelper.CurrentWorld);
		}

		private static void OnHierarchyChanged()
			=> Update(WorldDescriptorHelper.CurrentWorld);

		private static void Update(WorldDescriptor world) {
			var modules = Find(world);
			if (modules.Length == 0) {
				WorldModuleNotification.Hide(NO_CONTENT_UID);
				return;
			}

			if (modules.All(ProvidesContent))
				WorldModuleNotification.Hide(NO_CONTENT_UID);
			else
				WorldModuleNotification.Show(
					NO_CONTENT_UID,
					AssetNotificationType.Info,
					"worlds.modules.custom_menu.no_content",
					null,
					WorldModuleNotification.Select(modules.First(module => !ProvidesContent(module)))
				);
		}

		private static CustomMenuModule[] Find(WorldDescriptor world)
			=> world && world.Anchor
				? world.Anchor.GetComponentsInChildren<CustomMenuModule>(true)
				: Array.Empty<CustomMenuModule>();

		/// <summary>Only a subclass declaring the declarative content provides a page.</summary>
		internal static bool ProvidesContent(CustomMenuModule module) {
			if (!module)
				return false;

			var method = module.GetType().GetMethod(nameof(CustomMenuModule.Content), Type.EmptyTypes);
			return method != null && method.DeclaringType != typeof(CustomMenuModule);
		}
	}
}
