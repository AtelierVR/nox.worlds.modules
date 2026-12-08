using Nox.CCK.Worlds.CustomMenu;
using Nox.UI.Declarative;

namespace Nox.Worlds.Modules.Runtime {
	/// <summary>
	/// Page of the player menu provided by the loaded world (see <see cref="CustomMenuModule"/>): the
	/// content is the declarative tree of the module, resolved when the menu navigates to the page.
	/// </summary>
	internal sealed class CustomMenuDocument : UiDocument {
		private readonly CustomMenuModule _module;

		private CustomMenuDocument(IContext context, CustomMenuModule module) : base(context)
			=> _module = module;

		internal static string GetStaticKey()
			=> Client.PAGE_KEY;

		internal static IDocument Create(IContext context)
			=> context?.Path == GetStaticKey() && Client.Instance?.CurrentModule is { } module
				? new CustomMenuDocument(context, module).Build()
				: null;

		public override string Path
			=> GetStaticKey();

		public override string Title
			=> _module
				? _module.label
				: null;

		public override UiNode Render(IContext context)
			=> _module
				? _module.Content()
				: null;
	}
}
