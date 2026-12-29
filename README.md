# Unit4 Library Extension (C#, .NET)

Visual displays of linked lists, queues and binary trees, for teaching data structures.

Unit4 is a C# library used in Israeli high schools to teach data structures. As a computer science teacher, I wanted
students to see what their code does to a list, a queue or a tree. These classes draw the structure and animate each change.

**C# · .NET Framework 4 · Windows Forms**

## Example

```csharp
Node<int> list = new Node<int>(3, new Node<int>(7, new Node<int>(1)));
ListCanvas.ShowList("list", list);

Node<int> p = list;
while (p != null)
{
    ListCanvas.ShowPointer("p", p);   // the arrow moves to the next node
    p = p.GetNext();
}
```

## What it can do

- Show lists, queues and trees together in one window, with named pointers.
- Animate changes, or wait for Enter after each step.
- Draw nested structures, such as a tree of lists or a queue of trees.
- Mark new nodes, and draw a node that is reached twice only once, including cycles.

## What to look at

| Area | File |
|---|---|
| Finding the structure behind any value | [`CanvasCore/Inspect.cs`](src/CanvasCore/Inspect.cs) |
| Measuring and drawing each structure | [`CanvasCore/Figures.cs`](src/CanvasCore/Figures.cs) |
| The shared window and animation | [`CanvasCore/Scene.cs`](src/CanvasCore/Scene.cs) |
| Classes that students use | [`ListCanvas`](src/ListCanvasLib/ListCanvas.cs), [`QueueCanvas`](src/QueueCanvasLib/QueueCanvas.cs), [`BinTreeView`](src/BinTreeViewLib/BinTreeView.cs) |

## About this repository

It contains only the classes I added. The original Unit4 library was written by V. Pekar and is not included, so this code
needs it in order to compile (`Node<T>`, `Queue<T>`, `BinNode<T>` and `Window`).

I built this extension with Claude as an AI coding assistant.
