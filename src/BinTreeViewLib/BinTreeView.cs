using Unit4.CanvasCore;
using Unit4.CollectionsLib;

namespace Unit4.BinTreeViewLib;

/// <summary>
/// Draws binary trees of <see cref="BinNode{T}"/> whose values may themselves be trees, lists or queues,
/// plus pointers to tree nodes (handy for traversals). For animated traversals of simple trees
/// the original TreeCanvas is still available.
/// Shares its window with ListCanvas and QueueCanvas.
/// </summary>
/// <example>
/// <code>
/// BinNode&lt;int&gt; t = new BinNode&lt;int&gt;(new BinNode&lt;int&gt;(2), 5, new BinNode&lt;int&gt;(9));
/// BinTreeView.ShowTree("t", t);
/// BinTreeView.ShowPointer("p", t.GetLeft());
/// </code>
/// </example>
public static class BinTreeView
{
	/// <summary>Shows a tree (or updates its root). Call it again with the same name after the root changes.</summary>
	public static void ShowTree<T>(string name, BinNode<T> root) => Scene.SetEntry(name, EntryKind.Tree, root);

	/// <summary>Removes a tree from the picture.</summary>
	public static void HideTree(string name) => Scene.RemoveEntry(name);

	/// <summary>Shows a pointer to a tree node, or to null. Moving it is animated.</summary>
	public static void ShowPointer<T>(string name, BinNode<T> node) => Scene.SetPointer(name, node);

	/// <summary>Removes a pointer from the picture.</summary>
	public static void HidePointer(string name) => Scene.RemovePointer(name);

	/// <summary>Redraws after SetLeft / SetRight / SetValue (or any other change).</summary>
	public static void Refresh() => Scene.Refresh();

	/// <summary>Shows a line of text at the top of the window.</summary>
	public static void SetMessage(string text) => Scene.SetMessage(text);

	/// <summary>Pause in milliseconds after each change (default 700). 0 = no pause.</summary>
	public static void SetDelay(int milliseconds) => Scene.SetDelay(milliseconds);

	/// <summary>When true, the program stops after every change until Enter is pressed in the console.</summary>
	public static void SetStepByStep(bool on) => Scene.SetStepByStep(on);

	/// <summary>Removes everything from the window.</summary>
	public static void Clear() => Scene.Clear();
}
