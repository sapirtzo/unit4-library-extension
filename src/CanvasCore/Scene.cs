using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace Unit4.CanvasCore;

internal enum EntryKind
{
	List,
	Queue,
	Tree
}

/// <summary>
/// The one window shared by ListCanvas, QueueCanvas and BinTreeView.
/// Holds the named structures and pointers, builds a picture (snapshot) of them on the
/// caller's thread, animates what moved, and paints the snapshot on the window's thread.
/// </summary>
internal static class Scene
{
	// ---------- layout ----------
	private const float MARGIN = 20f;
	private const float TOP = 60f;
	private const float LABEL_SPACE = 48f;   // room above a structure for pointer labels
	private const float ROW_GAP = 34f;
	private const float NULL_ROW_H = 50f;
	private const float MIN_WRAP_WIDTH = 700f;
	private const int MAX_DEPTH = 6;

	private static readonly Color[] POINTER_COLORS =
	{
		Color.FromArgb(220, 60, 50), Color.FromArgb(30, 120, 220), Color.FromArgb(30, 150, 70),
		Color.FromArgb(200, 120, 0), Color.FromArgb(140, 60, 180), Color.FromArgb(0, 150, 150)
	};

	// ---------- state (guarded by locker) ----------
	private static readonly object locker = new object();
	private static Control control;

	private sealed class Entry
	{
		public string Name;
		public EntryKind Kind;
		public object Root;
	}

	private static readonly List<Entry> entries = new List<Entry>();
	private static readonly List<string> pointerNames = new List<string>();
	private static readonly Dictionary<string, object> pointerTargets = new Dictionary<string, object>();
	private static readonly Dictionary<string, Color> pointerColors = new Dictionary<string, Color>();
	private static int colorCounter;

	private static int delay = 700;
	private static bool stepByStep;
	private static string message = "";

	private static Snapshot shown = new Snapshot();
	private static float animT = 1f;

	// ======================================================================
	//                         called by the facades
	// ======================================================================

	internal static void SetEntry(string name, EntryKind kind, object root)
	{
		lock (locker)
		{
			Entry e = entries.Find(x => x.Name == name);
			if (e == null)
			{
				entries.Add(new Entry { Name = name, Kind = kind, Root = root });
			}
			else
			{
				e.Kind = kind;
				e.Root = root;
			}
		}
		Redraw();
	}

	internal static void RemoveEntry(string name)
	{
		lock (locker)
		{
			entries.RemoveAll(x => x.Name == name);
		}
		Redraw();
	}

	internal static void SetPointer(string name, object node)
	{
		lock (locker)
		{
			if (!pointerTargets.ContainsKey(name))
			{
				pointerNames.Add(name);
				pointerColors[name] = POINTER_COLORS[colorCounter++ % POINTER_COLORS.Length];
			}
			pointerTargets[name] = node;
		}
		Redraw();
	}

	internal static void RemovePointer(string name)
	{
		lock (locker)
		{
			pointerNames.Remove(name);
			pointerTargets.Remove(name);
			pointerColors.Remove(name);
		}
		Redraw();
	}

	internal static void SetMessage(string text)
	{
		lock (locker)
		{
			message = text ?? "";
		}
		Redraw();
	}

	internal static void SetDelay(int milliseconds) => delay = Math.Max(0, milliseconds);

	internal static void SetStepByStep(bool on) => stepByStep = on;

	internal static void Clear()
	{
		lock (locker)
		{
			entries.Clear();
			pointerNames.Clear();
			pointerTargets.Clear();
			pointerColors.Clear();
			colorCounter = 0;
			message = "";
		}
		Redraw();
	}

	internal static void Refresh() => Redraw();

	// ======================================================================
	//                              Snapshot
	// ======================================================================

	private sealed class Row
	{
		public string Caption = "";
		public Fig Fig;              // null for "name = null"
		public float Y;              // top of the row
	}

	private sealed class PointerView
	{
		public string Name;
		public Color Color;
		public object Target;        // null = points to null
		public Fig TargetFig;
		public bool IsListName;      // a structure name whose first node is inside another structure
		public float TipOffset, LabelDX;
		public PointF NullSpot;      // where "p = null" is written
		public PointF FinalTip;      // tip when the animation is over
		public PointF? StartTip;     // where the tip starts when it moves to another node
	}

	private sealed class Snapshot
	{
		public readonly List<Row> Rows = new List<Row>();
		public readonly List<PointerView> Pointers = new List<PointerView>();
		public readonly Dictionary<object, Fig> FigOf = new Dictionary<object, Fig>(RefEq.Instance);
		public readonly Dictionary<object, Color> Tint = new Dictionary<object, Color>(RefEq.Instance);
		public string Message = "";
		public float StructX;
		public float Width = 400f, Height = 200f;
	}

	/// <summary>Turns objects into figures. One instance per snapshot; remembers which nodes are already drawn.</summary>
	private sealed class Builder
	{
		private readonly HashSet<object> seen = new HashSet<object>(RefEq.Instance);

		public bool Seen(object o) => seen.Contains(o);

		public Fig Make(object v, int depth)
		{
			if (depth > MAX_DEPTH)
			{
				return new ValueFig("…", Style.SmallValue, Brushes.Gray);
			}
			switch (Inspect.KindOf(v))
			{
				case ValueKind.List:
					return seen.Contains(v) ? new StubFig(v) : BuildList(v, depth, float.MaxValue);
				case ValueKind.Tree:
					return seen.Contains(v) ? new StubFig(v) : BuildTree(v, depth);
				case ValueKind.Queue:
					return seen.Contains(v) ? new StubFig(v) : BuildQueue(v, depth);
				default:
					return new ValueFig(Inspect.Text(v), depth <= 1 ? Style.Value : Style.SmallValue, v == null ? Brushes.Gray : Brushes.Black);
			}
		}

		public ListFig BuildList(object first, int depth, float wrapWidth)
		{
			var lf = new ListFig(depth);
			int limit = depth == 0 ? 200 : 40;
			object node = first;
			bool linked = false;
			while (node != null)
			{
				if (seen.Contains(node))
				{
					lf.EndWithLinkTo(node);
					linked = true;
					break;
				}
				if (lf.Cells.Count == limit)
				{
					lf.Cells[lf.Cells.Count - 1].Ellipsis = true;
					linked = true;
					break;
				}
				seen.Add(node);
				lf.AddCell(new CellFig(CellShape.ListCell, Make(Inspect.ListValue(node), depth + 1), depth, node));
				node = Inspect.ListNext(node);
			}
			if (!linked)
			{
				lf.EndWithNull();
			}
			lf.Layout(wrapWidth);
			return lf;
		}

		public QueueFig BuildQueue(object queue, int depth)
		{
			seen.Add(queue);
			var qf = new QueueFig(queue);
			int limit = depth == 0 ? 60 : 30;
			object node = Inspect.QueueFirstNode(queue);
			while (node != null && !seen.Contains(node))
			{
				if (qf.Items.Count == limit)
				{
					qf.Truncated = true;
					break;
				}
				seen.Add(node);
				qf.Items.Add(new CellFig(CellShape.QueueCell, Make(Inspect.ListValue(node), depth + 1), depth, node));
				node = Inspect.ListNext(node);
			}
			qf.Layout(depth);
			return qf;
		}

		public TreeFig BuildTree(object root, int depth)
		{
			var tf = new TreeFig(depth);
			int limit = depth == 0 ? 300 : 60;
			int count = 0;
			tf.Root = B(root);
			tf.Layout();
			return tf;

			TreeFig.TNode B(object node)
			{
				seen.Add(node);
				count++;
				var t = new TreeFig.TNode
				{
					Cell = new CellFig(CellShape.TreeNode, Make(Inspect.TreeValue(node), depth + 1), depth, node)
				};
				object l = Inspect.TreeLeft(node);
				if (l != null)
				{
					if (seen.Contains(l)) t.LinkL = l;
					else if (count >= limit) t.MoreL = true;
					else t.L = B(l);
				}
				object r = Inspect.TreeRight(node);
				if (r != null)
				{
					if (seen.Contains(r)) t.LinkR = r;
					else if (count >= limit) t.MoreR = true;
					else t.R = B(r);
				}
				return t;
			}
		}
	}

	private static Snapshot Build(Snapshot old)
	{
		float wrapWidth = MIN_WRAP_WIDTH;
		try
		{
			wrapWidth = Math.Max(MIN_WRAP_WIDTH, control.ClientSize.Width - 40f);
		}
		catch (Exception)
		{
		}

		var snap = new Snapshot();
		var b = new Builder();
		lock (locker)
		{
			snap.Message = message;

			// caption column
			float capW = 40f;
			foreach (Entry e in entries)
			{
				capW = Math.Max(capW, Style.Measure(e.Name, Style.Caption).Width);
			}
			snap.StructX = MARGIN + capW + 40f;
			wrapWidth -= snap.StructX;

			float y = TOP;
			var aliases = new List<Entry>();

			// 1. the named structures
			foreach (Entry e in entries)
			{
				if (e.Root == null)
				{
					snap.Rows.Add(new Row { Caption = e.Name, Y = y });
					y += NULL_ROW_H;
					continue;
				}
				if (b.Seen(e.Root))
				{
					aliases.Add(e);
					continue;
				}
				Fig fig = e.Kind == EntryKind.List ? b.BuildList(e.Root, 0, wrapWidth)
					: e.Kind == EntryKind.Queue ? (Fig)b.BuildQueue(e.Root, 0)
					: b.BuildTree(e.Root, 0);
				y = AddRow(snap, e.Name, fig, y);
			}

			// 2. nodes reached only by a pointer (e.g. a new node that is not linked yet)
			foreach (string name in pointerNames)
			{
				object t = pointerTargets[name];
				if (t == null || b.Seen(t))
				{
					continue;
				}
				ValueKind k = Inspect.KindOf(t);
				if (k == ValueKind.List)
				{
					y = AddRow(snap, "", b.BuildList(t, 0, wrapWidth), y);
				}
				else if (k == ValueKind.Tree)
				{
					y = AddRow(snap, "", b.BuildTree(t, 0), y);
				}
			}

			// 3. index every figure that has an identity
			foreach (Row r in snap.Rows)
			{
				if (r.Fig != null)
				{
					Index(snap, r.Fig);
				}
			}

			// 4. pointers (structure names pointing into another structure are drawn as grey pointers)
			var views = new List<PointerView>();
			foreach (Entry e in aliases)
			{
				views.Add(new PointerView { Name = e.Name, Color = Color.DimGray, Target = e.Root, IsListName = true });
			}
			foreach (string name in pointerNames)
			{
				views.Add(new PointerView { Name = name, Color = pointerColors[name], Target = pointerTargets[name] });
			}
			LayoutPointers(snap, views, ref y);

			// size of the picture
			float w = 400f;
			foreach (Row r in snap.Rows)
			{
				if (r.Fig != null)
				{
					w = Math.Max(w, r.Fig.X + r.Fig.W + 30f);
				}
			}
			snap.Width = w;
			snap.Height = y;

			// 5. animation: how far did each figure move since the last picture?
			var oldPos = new Dictionary<object, PointF>(RefEq.Instance);
			foreach (var kv in old.FigOf)
			{
				oldPos[kv.Key] = new PointF(kv.Value.X, kv.Value.Y);
			}
			bool hadOld = old.FigOf.Count > 0;
			foreach (Row r in snap.Rows)
			{
				if (r.Fig != null)
				{
					SetDeltas(r.Fig, 0f, 0f, oldPos, hadOld, snap);
				}
			}
			foreach (PointerView pv in snap.Pointers)
			{
				PointerView before = old.Pointers.Find(o => o.Name == pv.Name && o.IsListName == pv.IsListName);
				if (before != null && !ReferenceEquals(before.Target, pv.Target))
				{
					pv.StartTip = before.FinalTip;
				}
			}
		}
		return snap;
	}

	private static float AddRow(Snapshot snap, string caption, Fig fig, float y)
	{
		fig.Place(snap.StructX, y + LABEL_SPACE);
		snap.Rows.Add(new Row { Caption = caption, Fig = fig, Y = y });
		return y + LABEL_SPACE + fig.H + ROW_GAP;
	}

	private static void Index(Snapshot snap, Fig f)
	{
		if (f.Id != null && !snap.FigOf.ContainsKey(f.Id))
		{
			snap.FigOf[f.Id] = f;
		}
		foreach (Fig c in f.Children())
		{
			Index(snap, c);
		}
	}

	private static void SetDeltas(Fig f, float pdx, float pdy, Dictionary<object, PointF> oldPos, bool hadOld, Snapshot snap)
	{
		bool mine = f.Id != null && ReferenceEquals(snap.FigOf.TryGetValue(f.Id, out Fig owner) ? owner : null, f);
		if (mine && oldPos.TryGetValue(f.Id, out PointF p))
		{
			f.DX = p.X - f.X;
			f.DY = p.Y - f.Y;
		}
		else
		{
			// new, or without identity: move together with the parent
			f.DX = pdx;
			f.DY = pdy;
			f.IsNew = mine && hadOld && f is CellFig;
		}
		foreach (Fig c in f.Children())
		{
			SetDeltas(c, f.DX, f.DY, oldPos, hadOld, snap);
		}
	}

	private static void LayoutPointers(Snapshot snap, List<PointerView> views, ref float y)
	{
		var groups = new Dictionary<object, List<PointerView>>(RefEq.Instance);
		var nulls = new List<PointerView>();
		foreach (PointerView pv in views)
		{
			if (pv.Target != null && snap.FigOf.TryGetValue(pv.Target, out Fig f))
			{
				pv.TargetFig = f;
				if (!groups.TryGetValue(f, out List<PointerView> g))
				{
					groups[f] = g = new List<PointerView>();
				}
				g.Add(pv);
			}
			else
			{
				pv.Target = null;
				nulls.Add(pv);
			}
			snap.Pointers.Add(pv);
		}

		// several pointers on one node: labels side by side, arrows converge
		foreach (var kv in groups)
		{
			List<PointerView> group = kv.Value;
			var widths = new float[group.Count];
			float total = 0f;
			for (int i = 0; i < group.Count; i++)
			{
				widths[i] = Style.Measure(group[i].Name, Style.Pointer).Width + 6f;
				total += widths[i];
			}
			float left = -total / 2f;
			for (int i = 0; i < group.Count; i++)
			{
				group[i].TipOffset = (i - (group.Count - 1) / 2f) * 12f;
				group[i].LabelDX = left + widths[i] / 2f - group[i].TipOffset;
				left += widths[i];
			}
			PointerView first = group.Find(p => !p.IsListName) ?? group[0];
			snap.Tint[first.Target] = first.Color;
		}

		// "p = null" in a line at the bottom
		float nx = MARGIN;
		if (nulls.Count > 0)
		{
			y += 10f;
			foreach (PointerView pv in nulls)
			{
				pv.NullSpot = new PointF(nx, y);
				nx += Style.Measure(pv.Name + " = null", Style.Pointer).Width + 30f;
			}
			y += 30f;
		}

		foreach (PointerView pv in snap.Pointers)
		{
			pv.FinalTip = pv.TargetFig != null ? TipOf(pv, pv.TargetFig.X, pv.TargetFig.Y) : new PointF(pv.NullSpot.X + 40f, pv.NullSpot.Y);
		}
	}

	private static PointF TipOf(PointerView pv, float figX, float figY)
	{
		Fig f = pv.TargetFig;
		float cx = f is CellFig cell ? cell.ValueW / 2f : f.W / 2f;
		return new PointF(figX + cx + pv.TipOffset, figY - 2f);
	}

	// ======================================================================
	//                         redraw + animation
	// ======================================================================

	private static void Redraw()
	{
		EnsureWindow();
		Snapshot old = shown;
		Snapshot snap = Build(old);

		bool moves = snap.Pointers.Exists(p => p.StartTip != null);
		foreach (var kv in snap.FigOf)
		{
			if (Math.Abs(kv.Value.DX) > 0.5f || Math.Abs(kv.Value.DY) > 0.5f)
			{
				moves = true;
				break;
			}
		}

		lock (locker)
		{
			shown = snap;
			animT = moves && delay > 0 ? 0f : 1f;
		}
		control.Invalidate();

		if (moves && delay > 0)
		{
			const int FRAMES = 22;
			for (int f = 1; f <= FRAMES; f++)
			{
				Thread.Sleep(16);
				float t = (float)f / FRAMES;
				lock (locker)
				{
					animT = t * t * (3f - 2f * t);
				}
				control.Invalidate();
			}
		}

		if (stepByStep)
		{
			Console.Write("   [Canvas] Enter ▶ ");
			Console.ReadLine();
		}
		else if (delay > 0)
		{
			Thread.Sleep(delay);
		}
	}

	private static void EnsureWindow()
	{
		if (control != null)
		{
			return;
		}
		lock (locker)
		{
			if (control == null)
			{
				Control c = new Window("Data Structures Canvas V1.0").m_Instance;
				c.BackColor = Color.White;
				c.Paint += OnPaintControl;
				c.Resize += (s, e) => ((Control)s).Invalidate();
				control = c;
			}
		}
	}

	// ======================================================================
	//                               painting
	// ======================================================================

	private static void OnPaintControl(object sender, PaintEventArgs e)
	{
		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
		Control control = (Control)sender;
		lock (locker)
		{
			Snapshot s = shown;
			float scale = Math.Min(1f, Math.Min(control.ClientSize.Width / s.Width, control.ClientSize.Height / s.Height));
			if (scale <= 0f)
			{
				return;
			}
			g.ScaleTransform(scale, scale);
			var ctx = new DrawCtx { G = g, T = animT, FigOf = s.FigOf, Tint = s.Tint };

			DrawMessage(g, s, control.ClientSize.Width / scale);
			foreach (Row row in s.Rows)
			{
				DrawCaption(ctx, s, row);
				row.Fig?.Draw(ctx);
			}
			foreach (PointerView pv in s.Pointers)
			{
				DrawPointer(ctx, pv);
			}
		}
	}

	private static void DrawMessage(Graphics g, Snapshot s, float width)
	{
		if (s.Message.Length == 0)
		{
			return;
		}
		var fmt = new StringFormat { Alignment = StringAlignment.Center };
		foreach (char ch in s.Message)
		{
			if (ch >= '֐' && ch <= '׿')
			{
				fmt.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
				break;
			}
		}
		g.DrawString(s.Message, Style.Message, Brushes.Black, new RectangleF(0f, 15f, Math.Max(width, s.Width), 40f), fmt);
	}

	private static void DrawCaption(DrawCtx c, Snapshot s, Row row)
	{
		if (row.Caption.Length == 0)
		{
			return;
		}
		Graphics g = c.G;
		if (row.Fig == null)
		{
			g.DrawString(row.Caption + " = null", Style.Caption, Brushes.Gray, MARGIN, row.Y + 10f);
			return;
		}
		PointF? entry = row.Fig.EntryPoint;
		float ay = row.Fig.Y + (entry?.Y ?? row.Fig.H / 2f);
		float capH = Style.Measure(row.Caption, Style.Caption).Height;
		g.DrawString(row.Caption, Style.Caption, Brushes.DimGray, MARGIN, ay - capH / 2f);
		if (entry != null && !(row.Fig is QueueFig))
		{
			float x1 = MARGIN + Style.Measure(row.Caption, Style.Caption).Width + 4f;
			// follow the first node / root if it is moving
			float x2 = row.Fig.X + entry.Value.X - 1f;
			Fig target = row.Fig is ListFig lf && lf.Cells.Count > 0 ? lf.Cells[0]
				: row.Fig is TreeFig tf ? tf.Root.Cell : row.Fig;
			float dy = target.CY(c) - target.Y;
			float dx = target.CX(c) - target.X;
			Paint.Arrow(g, Color.DimGray, 2f, new PointF(x1, ay), new PointF(x2 + dx, ay + dy));
		}
	}

	private static void DrawPointer(DrawCtx c, PointerView pv)
	{
		Graphics g = c.G;
		using var brush = new SolidBrush(pv.Color);
		PointF tip;
		if (pv.TargetFig != null)
		{
			tip = TipOf(pv, pv.TargetFig.CX(c), pv.TargetFig.CY(c));
		}
		else
		{
			tip = pv.FinalTip;
		}
		if (pv.StartTip != null && c.T < 1f)
		{
			PointF a = pv.StartTip.Value;
			tip = new PointF(a.X + (tip.X - a.X) * c.T, a.Y + (tip.Y - a.Y) * c.T);
		}
		else if (pv.TargetFig == null)
		{
			g.DrawString(pv.Name + " = null", Style.Pointer, brush, pv.NullSpot.X, pv.NullSpot.Y);
			return;
		}

		float labelX = tip.X + pv.LabelDX;
		float labelBottom = tip.Y - 34f;
		var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Far };
		g.DrawString(pv.Name, Style.Pointer, brush, labelX, labelBottom, fmt);
		Paint.Arrow(g, pv.Color, 2.5f, new PointF(labelX, labelBottom + 2f), tip);
	}
}
