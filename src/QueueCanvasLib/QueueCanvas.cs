using Unit4.CanvasCore;
using Unit4.CollectionsLib;

namespace Unit4.QueueCanvasLib;

/// <summary>
/// Draws <see cref="Queue{T}"/> objects as a pipe: items leave at the head (left) and enter at the tail (right).
/// The items may themselves be lists, queues or trees. After Insert/Remove call <see cref="Refresh"/>
/// (or ShowQueue again): the items slide to their new places.
/// Shares its window with ListCanvas and BinTreeView.
/// </summary>
/// <example>
/// <code>
/// Queue&lt;int&gt; q = new Queue&lt;int&gt;();
/// QueueCanvas.ShowQueue("q", q);
/// q.Insert(5);  QueueCanvas.Refresh();
/// q.Insert(8);  QueueCanvas.Refresh();
/// q.Remove();   QueueCanvas.Refresh();
/// </code>
/// </example>
public static class QueueCanvas
{
	/// <summary>Shows a queue under a name. Calling it again with the same name replaces what is shown.</summary>
	public static void ShowQueue<T>(string name, Queue<T> queue) => Scene.SetEntry(name, EntryKind.Queue, queue);

	/// <summary>Removes a queue from the picture.</summary>
	public static void HideQueue(string name) => Scene.RemoveEntry(name);

	/// <summary>Redraws after Insert / Remove (or any other change).</summary>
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
