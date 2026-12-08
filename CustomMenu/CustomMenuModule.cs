using Nox.UI.Declarative;
using UnityEngine;
using UnityEngine.Events;

namespace Nox.CCK.Worlds.CustomMenu {
	/// <summary>
	/// Custom page of the player menu: while this module exists in the loaded world, the client
	/// registers the page document and adds its entry to every menu. Several menus can open the page at
	/// the same time.
	/// <para>
	/// Pure data holder: the world declares the entry appearance and the declarative content of the page
	/// through <see cref="Content"/>. <see cref="onMenuShown"/>/<see cref="onMenuHidden"/> are invoked
	/// per menu, when the menu showing the page is opened/closed or navigates away.
	/// </para>
	/// </summary>
	public class CustomMenuModule : MonoBehaviour {
		[Tooltip("Localization key (or raw text) of the menu entry.")]
		public string label;

		[Tooltip("Texture of the menu entry icon. Empty uses the default ui icon.")]
		public Texture2D icon;

		[Tooltip("Invoked when a menu shows the page.")]
		public UnityEvent onMenuShown = new();

		[Tooltip("Invoked when a menu hides the page.")]
		public UnityEvent onMenuHidden = new();

		/// <summary>Declarative content of the page, or <c>null</c> when the world provides none.</summary>
		public virtual UiNode Content()
			=> null;
	}
}
