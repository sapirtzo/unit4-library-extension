using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Unit4.CollectionsLib;

namespace Unit4.CanvasCore;

/// <summary>What kind of thing a value is, for drawing purposes.</summary>
internal enum ValueKind
{
	Value,
	List,
	Tree,
	Queue
}

/// <summary>
/// Reads Node&lt;T&gt;, BinNode&lt;T&gt; and Queue&lt;T&gt; of any T through reflection,
/// so a structure can hold another structure of a type unknown at compile time.
/// </summary>
internal static class Inspect
{
	private static readonly Dictionary<Type, MethodInfo[]> methods = new Dictionary<Type, MethodInfo[]>();
	private static readonly Dictionary<Type, FieldInfo> queueFirst = new Dictionary<Type, FieldInfo>();
	private static readonly object locker = new object();

	internal static ValueKind KindOf(object o)
	{
		if (o == null)
		{
			return ValueKind.Value;
		}
		Type t = o.GetType();
		if (!t.IsGenericType)
		{
			return ValueKind.Value;
		}
		Type d = t.GetGenericTypeDefinition();
		if (d == typeof(Node<>))
		{
			return ValueKind.List;
		}
		if (d == typeof(BinNode<>))
		{
			return ValueKind.Tree;
		}
		if (d == typeof(Unit4.CollectionsLib.Queue<>))
		{
			return ValueKind.Queue;
		}
		return ValueKind.Value;
	}

	private static MethodInfo[] Methods(Type t, params string[] names)
	{
		lock (locker)
		{
			if (!methods.TryGetValue(t, out MethodInfo[] m))
			{
				m = new MethodInfo[names.Length];
				for (int i = 0; i < names.Length; i++)
				{
					m[i] = t.GetMethod(names[i], Type.EmptyTypes);
				}
				methods[t] = m;
			}
			return m;
		}
	}

	// Node<T>: [0]=GetValue [1]=GetNext
	internal static object ListValue(object node) => Methods(node.GetType(), "GetValue", "GetNext")[0].Invoke(node, null);

	internal static object ListNext(object node) => Methods(node.GetType(), "GetValue", "GetNext")[1].Invoke(node, null);

	// BinNode<T>: [0]=GetValue [1]=GetLeft [2]=GetRight
	internal static object TreeValue(object node) => Methods(node.GetType(), "GetValue", "GetLeft", "GetRight")[0].Invoke(node, null);

	internal static object TreeLeft(object node) => Methods(node.GetType(), "GetValue", "GetLeft", "GetRight")[1].Invoke(node, null);

	internal static object TreeRight(object node) => Methods(node.GetType(), "GetValue", "GetLeft", "GetRight")[2].Invoke(node, null);

	/// <summary>The queue's private first node (a Node&lt;T&gt;); its chain holds the items from head to tail.</summary>
	internal static object QueueFirstNode(object queue)
	{
		Type t = queue.GetType();
		FieldInfo f;
		lock (locker)
		{
			if (!queueFirst.TryGetValue(t, out f))
			{
				f = t.GetField("first", BindingFlags.Instance | BindingFlags.NonPublic);
				queueFirst[t] = f;
			}
		}
		return f.GetValue(queue);
	}

	internal static string Text(object value)
	{
		if (value == null)
		{
			return "null";
		}
		string s = value.ToString();
		return s ?? "";
	}
}

/// <summary>Compares by object identity, never by Equals.</summary>
internal sealed class RefEq : IEqualityComparer<object>
{
	public static readonly RefEq Instance = new RefEq();

	public new bool Equals(object a, object b) => ReferenceEquals(a, b);

	public int GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
}
