using Unit4.CanvasCore;
using Unit4.CollectionsLib;

namespace Unit4.ListCanvasLib;

/// <summary>
/// Draws linked lists of <see cref="Node{T}"/> and the reference variables ("pointers") that point into them.
/// The value in a node may itself be a list, a queue or a tree; it is drawn inside the node.
/// ListCanvas, QueueCanvas and BinTreeView share one window, so they can be shown together.
/// The picture changes only when one of these methods is called.
/// </summary>
/// <example>
/// <code>
/// Node&lt;int&gt; lst = new Node&lt;int&gt;(3, new Node&lt;int&gt;(7, new Node&lt;int&gt;(1)));
/// ListCanvas.ShowList("lst", lst);
/// Node&lt;int&gt; p = lst;
/// while (p != null)
/// {
///     ListCanvas.ShowPointer("p", p);
///     p = p.GetNext();
/// }
/// ListCanvas.ShowPointer("p", p);   // p = null
/// </code>
/// </example>
public static class ListCanvas
{
	/// <summary>Shows a list (or updates where it starts). Call it again with the same name after the first node changes.</summary>
	public static void ShowList<T>(string name, Node<T> first) => Scene.SetEntry(name, EntryKind.List, first);

	/// <summary>Removes a list from the picture.</summary>
	public static void HideList(string name) => Scene.RemoveEntry(name);

	/// <summary>Shows a pointer (a reference variable) pointing at a node, or at null. Moving it is animated.</summary>
	public static void ShowPointer<T>(string name, Node<T> node) => Scene.SetPointer(name, node);

	/// <summary>Removes a pointer from the picture.</summary>
	public static void HidePointer(string name) => Scene.RemovePointer(name);

	/// <summary>Redraws everything after you changed the structures (SetNext, SetValue, new nodes...).</summary>
	public static void Refresh() => Scene.Refresh();

	/// <summary>Shows a line of text at the top of the window, e.g. "Deleting the node after p".</summary>
	public static void SetMessage(string text) => Scene.SetMessage(text);

	/// <summary>Pause in milliseconds after each change (default 700). 0 = no pause.</summary>
	public static void SetDelay(int milliseconds) => Scene.SetDelay(milliseconds);

	/// <summary>When true, the program stops after every change until Enter is pressed in the console.</summary>
	public static void SetStepByStep(bool on) => Scene.SetStepByStep(on);

	/// <summary>Removes everything from the window (lists, queues, trees, pointers, message).</summary>
	public static void Clear() => Scene.Clear();
}
