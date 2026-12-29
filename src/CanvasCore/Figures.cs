using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Unit4.CanvasCore;

// ============================================================================
//  A "figure" is anything that can be drawn: a plain value, a list, a queue,
//  a tree, or one cell of them. Figures nest: the value inside a cell can be
//  another list/queue/tree, which is how "a tree of lists" etc. are drawn.
//
//  Life of a figure:  build (measure W,H)  ->  Place(x, y)  ->  Draw(ctx)
//  X,Y are the final positions; DX,DY hold (old - new) so that during an
//  animation a figure is drawn at X + DX*(1-t).
// ============================================================================

internal sealed class DrawCtx
{
	public Graphics G;
	public float T = 1f;                                   // animation progress 0..1
	public Dictionary<object, Fig> FigOf;                  // identity -> its figure
	public Dictionary<object, Color> Tint;                 // identity -> pointer colour
}

internal abstract class Fig
{
	public float W, H;
	public float X, Y;
	public float DX, DY;
	public object Id;
	public bool IsNew;

	public float CX(DrawCtx c) => X + DX * (1f - c.T);

	public float CY(DrawCtx c) => Y + DY * (1f - c.T);

	public RectangleF CurRect(DrawCtx c) => new RectangleF(CX(c), CY(c), W, H);

	public abstract void Place(float x, float y);

	public abstract void Draw(DrawCtx c);

	public virtual IEnumerable<Fig> Children()
	{
		yield break;
	}

	/// <summary>Where a caption arrow should point (relative to X,Y). Null = no arrow.</summary>
	public virtual PointF? EntryPoint => null;
}

// ---------------------------------------------------------------------------
internal static class Style
{
	public static readonly Font Value = new Font("Arial", 14f, FontStyle.Bold);
	public static readonly Font SmallValue = new Font("Arial", 11f, FontStyle.Bold);
	public static readonly Font Caption = new Font("Arial", 14f, FontStyle.Bold);
	public static readonly Font Pointer = new Font("Consolas", 13f, FontStyle.Bold);
	public static readonly Font Message = new Font("Arial", 16f, FontStyle.Bold);
	public static readonly Font Tag = new Font("Arial", 9f, FontStyle.Regular);

	public static readonly Color CellFill = Color.FromArgb(247, 246, 236);
	public static readonly Color TreeFill = Color.FromArgb(236, 244, 252);
	public static readonly Color NewBorder = Color.FromArgb(30, 160, 60);
	public static readonly Color LinkRed = Color.FromArgb(200, 40, 40);
	public static readonly Color QueueLine = Color.FromArgb(70, 110, 160);
	public static readonly Color QueueFill = Color.FromArgb(238, 244, 252);

	public const float NextW = 26f;

	public static SizeF Measure(string s, Font f)
	{
		Size z = TextRenderer.MeasureText(s, f);
		return new SizeF(z.Width, z.Height);
	}
}

internal static class Paint
{
	/// <summary>A filled triangle at <paramref name="tip"/>, pointing away from <paramref name="from"/>.</summary>
	public static void ArrowHead(Graphics g, Color color, PointF from, PointF tip, float size = 11f)
	{
		float dx = tip.X - from.X, dy = tip.Y - from.Y;
		float len = (float)Math.Sqrt(dx * dx + dy * dy);
		if (len < 0.001f)
		{
			return;
		}
		dx /= len;
		dy /= len;
		float w = size / 2f;
		PointF[] pts =
		{
			tip,
			new PointF(tip.X - dx * size - dy * w, tip.Y - dy * size + dx * w),
			new PointF(tip.X - dx * size + dy * w, tip.Y - dy * size - dx * w)
		};
		using var brush = new SolidBrush(color);
		g.FillPolygon(brush, pts);
	}

	/// <summary>A straight line with an arrow head at <paramref name="to"/>.</summary>
	public static void Arrow(Graphics g, Color color, float width, PointF from, PointF to)
	{
		float dx = to.X - from.X, dy = to.Y - from.Y;
		float len = (float)Math.Sqrt(dx * dx + dy * dy);
		if (len < 1f)
		{
			return;
		}
		var neck = new PointF(to.X - dx / len * 9f, to.Y - dy / len * 9f);
		using (var pen = new Pen(color, width))
		{
			g.DrawLine(pen, from, neck);
		}
		ArrowHead(g, color, from, to);
	}

	public static void Dot(Graphics g, float x, float y)
	{
		g.FillEllipse(Brushes.Black, x - 3.5f, y - 3.5f, 7f, 7f);
	}

	private static PointF Lerp(PointF a, PointF b, float t) => new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

	private static PointF Bezier(PointF p0, PointF p1, PointF p2, PointF p3, float t)
	{
		float u = 1f - t;
		return new PointF(
			u * u * u * p0.X + 3f * u * u * t * p1.X + 3f * u * t * t * p2.X + t * t * t * p3.X,
			u * u * u * p0.Y + 3f * u * u * t * p1.Y + 3f * u * t * t * p2.Y + t * t * t * p3.Y);
	}

	/// <summary>
	/// A red curved arrow from a point to a figure that is drawn somewhere else
	/// (a cycle back in the same list, or a link into another structure).
	/// </summary>
	public static void LinkTo(Graphics g, PointF from, RectangleF target)
	{
		float tx = target.X + target.Width / 2f;
		PointF p0 = from, p1, p2, p3;
		if (from.Y >= target.Top - 5f && from.Y <= target.Bottom + 5f)
		{
			// same height: loop below
			float low = Math.Max(from.Y, target.Bottom) + 45f;
			p1 = new PointF(from.X, low);
			p2 = new PointF(tx, low);
			p3 = new PointF(tx, target.Bottom + 1f);
		}
		else if (target.Bottom < from.Y)
		{
			p1 = new PointF(from.X, from.Y - 45f);
			p2 = new PointF(tx, target.Bottom + 45f);
			p3 = new PointF(tx, target.Bottom + 1f);
		}
		else
		{
			p1 = new PointF(from.X, from.Y + 45f);
			p2 = new PointF(tx, target.Top - 45f);
			p3 = new PointF(tx, target.Top - 1f);
		}
		const float T = 0.93f;
		PointF a1 = Lerp(p0, p1, T), b1 = Lerp(p1, p2, T);
		PointF a2 = Lerp(a1, b1, T);
		PointF end = Bezier(p0, p1, p2, p3, T);
		using (var pen = new Pen(Style.LinkRed, 2f))
		{
			g.DrawBezier(pen, p0, a1, a2, end);
		}
		ArrowHead(g, Style.LinkRed, end, p3);
	}

	public static GraphicsPath RoundRect(RectangleF r, float radius)
	{
		float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
		var path = new GraphicsPath();
		path.AddArc(r.X, r.Y, d, d, 180f, 90f);
		path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
		path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
		path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
		path.CloseFigure();
		return path;
	}
}

// ---------------------------------------------------------------------------
/// <summary>A plain value (number, string, null...).</summary>
internal sealed class ValueFig : Fig
{
	private readonly string text;
	private readonly Font font;
	private readonly Brush brush;

	public bool IsSimple => true;

	public ValueFig(string text, Font font, Brush brush)
	{
		this.text = text;
		this.font = font;
		this.brush = brush;
		SizeF s = Style.Measure(text, font);
		W = s.Width;
		H = s.Height;
	}

	public override void Place(float x, float y)
	{
		X = x;
		Y = y;
	}

	public override void Draw(DrawCtx c)
	{
		var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
		c.G.DrawString(text, font, brush, new RectangleF(CX(c) - 2f, CY(c), W + 4f, H), fmt);
	}
}

/// <summary>
/// A structure whose first node (or root) is already drawn elsewhere:
/// a small dot with a red arrow to it.
/// </summary>
internal sealed class StubFig : Fig
{
	private readonly object target;

	public StubFig(object target)
	{
		this.target = target;
		W = 18f;
		H = 18f;
	}

	public override void Place(float x, float y)
	{
		X = x;
		Y = y;
	}

	public override void Draw(DrawCtx c)
	{
		float x = CX(c) + W / 2f, y = CY(c) + H / 2f;
		Paint.Dot(c.G, x, y);
		if (c.FigOf.TryGetValue(target, out Fig t))
		{
			Paint.LinkTo(c.G, new PointF(x, y), t.CurRect(c));
		}
	}
}

// ---------------------------------------------------------------------------
internal enum CellShape
{
	ListCell,
	QueueCell,
	TreeNode
}

/// <summary>One node/item: a box with a value (which may itself be a structure) inside.</summary>
internal sealed class CellFig : Fig
{
	public readonly Fig Content;
	public readonly CellShape Shape;
	public float ValueW;          // width of the value part (ListCell: without the "next" part)
	public bool Ellipsis;          // "…" after this cell: the list was cut here
	private readonly bool round;

	private const float PAD = 7f;

	public CellFig(CellShape shape, Fig content, int depth, object id)
	{
		Shape = shape;
		Content = content;
		Id = id;
		float minW = depth == 0 ? 46f : 34f;
		float minH = depth == 0 ? 40f : 30f;
		ValueW = Math.Max(minW, content.W + 2f * PAD);
		H = Math.Max(minH, content.H + 2f * PAD);
		round = shape == CellShape.TreeNode && content is ValueFig;
		if (round)
		{
			// a circle for small values, an ellipse for long ones
			ValueW = Math.Max(H, content.W + 2f * PAD + 8f);
		}
		W = shape == CellShape.ListCell ? ValueW + Style.NextW : ValueW;
	}

	public override void Place(float x, float y)
	{
		X = x;
		Y = y;
		Content.Place(x + (ValueW - Content.W) / 2f, y + (H - Content.H) / 2f);
	}

	public override IEnumerable<Fig> Children()
	{
		yield return Content;
	}

	public override void Draw(DrawCtx c)
	{
		Graphics g = c.G;
		RectangleF r = CurRect(c);
		Color fill = Shape == CellShape.TreeNode ? Style.TreeFill : Style.CellFill;
		if (Id != null && c.Tint.TryGetValue(Id, out Color tint))
		{
			fill = Color.FromArgb(255, Mix(Color.White, tint, 0.28f));
		}
		using var brush = new SolidBrush(fill);
		using var pen = new Pen(IsNew ? Style.NewBorder : Color.Black, IsNew ? 3.5f : 2f);

		if (round)
		{
			g.FillEllipse(brush, r);
			g.DrawEllipse(pen, r.X, r.Y, r.Width, r.Height);
		}
		else if (Shape == CellShape.TreeNode)
		{
			using GraphicsPath path = Paint.RoundRect(r, 10f);
			g.FillPath(brush, path);
			g.DrawPath(pen, path);
		}
		else
		{
			g.FillRectangle(brush, r);
			g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
			if (Shape == CellShape.ListCell)
			{
				g.DrawLine(pen, r.X + ValueW, r.Y, r.X + ValueW, r.Bottom);
			}
		}
		Content.Draw(c);
		if (Ellipsis)
		{
			g.DrawString("…", Style.Caption, Brushes.Gray, r.Right + 4f, r.Y + r.Height / 2f - 12f);
		}
	}

	private static Color Mix(Color a, Color b, float k) =>
		Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
}

// ---------------------------------------------------------------------------
internal enum LinkKind
{
	Forward,
	Wrap,
	Null,
	ToOther
}

/// <summary>A chain of Node&lt;T&gt; cells with "next" arrows. Long top-level chains wrap onto more lines.</summary>
internal sealed class ListFig : Fig
{
	private sealed class Link
	{
		public int From;
		public LinkKind Kind;
		public object Target;    // ToOther
	}

	public readonly List<CellFig> Cells = new List<CellFig>();
	private readonly List<float> rx = new List<float>(), ry = new List<float>();
	private readonly List<Link> links = new List<Link>();
	private readonly float gap;

	internal const float LINE_GAP = 75f;

	public ListFig(int depth)
	{
		gap = depth == 0 ? 42f : 30f;
	}

	public void AddCell(CellFig cell) => Cells.Add(cell);

	public void EndWithNull() => links.Add(new Link { From = Cells.Count - 1, Kind = LinkKind.Null });

	public void EndWithLinkTo(object target) => links.Add(new Link { From = Cells.Count - 1, Kind = LinkKind.ToOther, Target = target });

	/// <summary>Arranges the cells in lines no wider than <paramref name="wrapWidth"/>.</summary>
	public void Layout(float wrapWidth)
	{
		var lineOf = new int[Cells.Count];
		var lineHeights = new List<float>();
		float x = 0f, maxW = 0f;
		int line = 0;
		lineHeights.Add(0f);
		for (int i = 0; i < Cells.Count; i++)
		{
			CellFig cell = Cells[i];
			if (i > 0 && x + cell.W > wrapWidth)
			{
				line++;
				lineHeights.Add(0f);
				x = 0f;
			}
			if (i > 0)
			{
				links.Add(new Link { From = i - 1, Kind = line != lineOf[i - 1] ? LinkKind.Wrap : LinkKind.Forward });
			}
			lineOf[i] = line;
			rx.Add(x);
			x += cell.W;
			maxW = Math.Max(maxW, x + (cell.Ellipsis ? 24f : 0f));
			x += gap;
			lineHeights[line] = Math.Max(lineHeights[line], cell.H);
		}
		var lineTop = new float[lineHeights.Count];
		float y = 0f;
		for (int l = 0; l < lineHeights.Count; l++)
		{
			lineTop[l] = y;
			y += lineHeights[l] + LINE_GAP;
		}
		for (int i = 0; i < Cells.Count; i++)
		{
			ry.Add(lineTop[lineOf[i]] + (lineHeights[lineOf[i]] - Cells[i].H) / 2f);
		}
		W = maxW;
		H = y - LINE_GAP;
	}

	public override PointF? EntryPoint => Cells.Count == 0 ? (PointF?)null : new PointF(0f, ry[0] + Cells[0].H / 2f);

	public override void Place(float x, float y)
	{
		X = x;
		Y = y;
		for (int i = 0; i < Cells.Count; i++)
		{
			Cells[i].Place(x + rx[i], y + ry[i]);
		}
	}

	public override IEnumerable<Fig> Children() => Cells;

	public override void Draw(DrawCtx c)
	{
		Graphics g = c.G;
		foreach (CellFig cell in Cells)
		{
			cell.Draw(c);
		}
		foreach (Link link in links)
		{
			CellFig a = Cells[link.From];
			RectangleF ar = a.CurRect(c);
			float sx = ar.X + a.ValueW + Style.NextW / 2f;
			float sy = ar.Y + ar.Height / 2f;
			switch (link.Kind)
			{
				case LinkKind.Null:
					using (var pen = new Pen(Color.Black, 2f))
					{
						g.DrawLine(pen, ar.X + a.ValueW + 4f, ar.Bottom - 4f, ar.Right - 4f, ar.Y + 4f);
					}
					break;

				case LinkKind.Forward:
				{
					RectangleF br = Cells[link.From + 1].CurRect(c);
					Paint.Dot(g, sx, sy);
					Paint.Arrow(g, Color.Black, 2f, new PointF(sx, sy), new PointF(br.X - 1f, br.Y + br.Height / 2f));
					break;
				}

				case LinkKind.Wrap:
				{
					RectangleF br = Cells[link.From + 1].CurRect(c);
					float ty = br.Y + br.Height / 2f;
					float midY = ar.Bottom + (br.Y - ar.Bottom) * 0.15f;
					float leftX = br.X - 16f, rightX = ar.Right + 14f;
					Paint.Dot(g, sx, sy);
					using (var pen = new Pen(Color.Black, 2f))
					{
						g.DrawLines(pen, new[]
						{
							new PointF(sx, sy), new PointF(rightX, sy), new PointF(rightX, midY),
							new PointF(leftX, midY), new PointF(leftX, ty), new PointF(br.X - 9f, ty)
						});
					}
					Paint.ArrowHead(g, Color.Black, new PointF(br.X - 10f, ty), new PointF(br.X - 1f, ty));
					break;
				}

				case LinkKind.ToOther:
					Paint.Dot(g, sx, sy);
					if (c.FigOf.TryGetValue(link.Target, out Fig t))
					{
						Paint.LinkTo(g, new PointF(sx, sy), t.CurRect(c));
					}
					break;
			}
		}
	}
}

// ---------------------------------------------------------------------------
/// <summary>A Queue&lt;T&gt;: a pipe with the head on the left (items leave) and the tail on the right (items enter).</summary>
internal sealed class QueueFig : Fig
{
	public readonly List<CellFig> Items = new List<CellFig>();
	public bool Truncated;
	private readonly List<float> rx = new List<float>();
	private float tubeH, innerY;

	private const float ARROW = 30f, TPAD = 7f, GAP = 6f, LABEL_H = 18f, MIN_INNER = 70f;

	public QueueFig(object queue)
	{
		Id = queue;
	}

	public void Layout(int depth)
	{
		float innerH = depth == 0 ? 40f : 30f;
		foreach (CellFig it in Items)
		{
			innerH = Math.Max(innerH, it.H);
		}
		float x = ARROW + TPAD;
		foreach (CellFig it in Items)
		{
			rx.Add(x);
			x += it.W + GAP;
		}
		if (Truncated)
		{
			x += 20f;
		}
		float inner = Math.Max(MIN_INNER, x - GAP - ARROW - TPAD);
		W = 2f * ARROW + 2f * TPAD + inner;
		tubeH = innerH + 2f * TPAD;
		innerY = TPAD;
		H = tubeH + LABEL_H;
	}

	public override PointF? EntryPoint => new PointF(0f, tubeH / 2f);

	public override void Place(float x, float y)
	{
		X = x;
		Y = y;
		for (int i = 0; i < Items.Count; i++)
		{
			CellFig it = Items[i];
			it.Place(x + rx[i], y + innerY + (tubeH - 2f * TPAD - it.H) / 2f);
		}
	}

	public override IEnumerable<Fig> Children() => Items;

	public override void Draw(DrawCtx c)
	{
		Graphics g = c.G;
		float x = CX(c), y = CY(c);
		var tube = new RectangleF(x + ARROW, y, W - 2f * ARROW, tubeH);
		using (var fill = new SolidBrush(Style.QueueFill))
		{
			g.FillRectangle(fill, tube);
		}
		using (var pen = new Pen(Style.QueueLine, 3f))
		{
			g.DrawLine(pen, tube.Left, tube.Top, tube.Right, tube.Top);
			g.DrawLine(pen, tube.Left, tube.Bottom, tube.Right, tube.Bottom);
		}
		using (var dash = new Pen(Style.QueueLine, 1f) { DashStyle = DashStyle.Dash })
		{
			g.DrawLine(dash, tube.Left, tube.Top, tube.Left, tube.Bottom);
			g.DrawLine(dash, tube.Right, tube.Top, tube.Right, tube.Bottom);
		}
		float midY = y + tubeH / 2f;
		// out of the head (left), into the tail (right)
		Paint.Arrow(g, Style.QueueLine, 2.5f, new PointF(tube.Left - 2f, midY), new PointF(x + 2f, midY));
		Paint.Arrow(g, Style.QueueLine, 2.5f, new PointF(x + W - 2f, midY), new PointF(tube.Right + 3f, midY));

		foreach (CellFig it in Items)
		{
			it.Draw(c);
		}
		var center = new StringFormat { Alignment = StringAlignment.Center };
		if (Items.Count == 0)
		{
			g.DrawString("empty", Style.Tag, Brushes.Gray, tube.X + tube.Width / 2f, midY - 7f, center);
		}
		else
		{
			RectangleF h = Items[0].CurRect(c);
			RectangleF t = Items[Items.Count - 1].CurRect(c);
			if (Items.Count == 1)
			{
				g.DrawString("head = tail", Style.Tag, Brushes.DimGray, h.X + h.Width / 2f, tube.Bottom + 2f, center);
			}
			else
			{
				g.DrawString("head", Style.Tag, Brushes.DimGray, h.X + h.Width / 2f, tube.Bottom + 2f, center);
				if (!Truncated)
				{
					g.DrawString("tail", Style.Tag, Brushes.DimGray, t.X + t.Width / 2f, tube.Bottom + 2f, center);
				}
			}
			if (Truncated)
			{
				g.DrawString("…", Style.Caption, Brushes.Gray, t.Right + 2f, midY - 12f);
			}
		}
	}
}

// ---------------------------------------------------------------------------
/// <summary>A BinNode&lt;T&gt; tree, root on top.</summary>
internal sealed class TreeFig : Fig
{
	internal sealed class TNode
	{
		public CellFig Cell;
		public TNode L, R;
		public object LinkL, LinkR;     // child that is already drawn elsewhere (shared node / cycle)
		public bool MoreL, MoreR;       // child not drawn because the tree is too big
		public float SubW, RootX, ChildOff, Lw;
		public float RX, RY;            // relative position of the cell
		public bool HasL => L != null || LinkL != null || MoreL;
		public bool HasR => R != null || LinkR != null || MoreR;
	}

	public TNode Root;
	private readonly float hgap, vgap;
	private const float PH = 26f;     // width reserved for a missing child, so left/right stays clear
	private readonly List<TNode> all = new List<TNode>();

	public TreeFig(int depth)
	{
		hgap = depth == 0 ? 24f : 14f;
		vgap = depth == 0 ? 52f : 34f;
	}

	public void Layout()
	{
		Measure(Root);
		Assign(Root, 0f, 0f);
		W = Root.SubW;
		H = 0f;
		foreach (TNode n in all)
		{
			H = Math.Max(H, n.RY + n.Cell.H);
		}
	}

	private float Measure(TNode n)
	{
		CellFig cell = n.Cell;
		if (!n.HasL && !n.HasR)
		{
			n.SubW = cell.W;
			n.RootX = cell.W / 2f;
			n.ChildOff = 0f;
			n.Lw = 0f;
			return n.SubW;
		}
		float lw = n.L != null ? Measure(n.L) : PH;
		float rw = n.R != null ? Measure(n.R) : PH;
		float leftRoot = n.L != null ? n.L.RootX : PH / 2f;
		float rightRoot = lw + hgap + (n.R != null ? n.R.RootX : PH / 2f);
		float rootX = (leftRoot + rightRoot) / 2f;
		float off = 0f;
		if (rootX - cell.W / 2f < 0f)
		{
			off = cell.W / 2f - rootX;
			rootX += off;
		}
		n.RootX = rootX;
		n.ChildOff = off;
		n.Lw = lw;
		n.SubW = Math.Max(off + lw + hgap + rw, rootX + cell.W / 2f);
		return n.SubW;
	}

	private void Assign(TNode n, float ox, float oy)
	{
		all.Add(n);
		n.RX = ox + n.RootX - n.Cell.W / 2f;
		n.RY = oy;
		float cy = oy + n.Cell.H + vgap;
		if (n.L != null)
		{
			Assign(n.L, ox + n.ChildOff, cy);
		}
		if (n.R != null)
		{
			Assign(n.R, ox + n.ChildOff + n.Lw + hgap, cy);
		}
	}

	public override PointF? EntryPoint => new PointF(Root.RX, Root.RY + Root.Cell.H / 2f);

	public override void Place(float x, float y)
	{
		X = x;
		Y = y;
		foreach (TNode n in all)
		{
			n.Cell.Place(x + n.RX, y + n.RY);
		}
	}

	public override IEnumerable<Fig> Children()
	{
		foreach (TNode n in all)
		{
			yield return n.Cell;
		}
	}

	public override void Draw(DrawCtx c)
	{
		Graphics g = c.G;
		using (var pen = new Pen(Color.FromArgb(60, 60, 60), 2f))
		{
			foreach (TNode n in all)
			{
				RectangleF p = n.Cell.CurRect(c);
				var from = new PointF(p.X + p.Width / 2f, p.Bottom);
				DrawEdge(g, pen, from, n.L);
				DrawEdge(g, pen, from, n.R);
				if (n.LinkL != null && c.FigOf.TryGetValue(n.LinkL, out Fig tl))
				{
					Paint.LinkTo(g, new PointF(p.X + p.Width * 0.3f, p.Bottom), tl.CurRect(c));
				}
				if (n.LinkR != null && c.FigOf.TryGetValue(n.LinkR, out Fig tr))
				{
					Paint.LinkTo(g, new PointF(p.X + p.Width * 0.7f, p.Bottom), tr.CurRect(c));
				}
				if (n.MoreL)
				{
					g.DrawString("…", Style.Caption, Brushes.Gray, p.X - 14f, p.Bottom);
				}
				if (n.MoreR)
				{
					g.DrawString("…", Style.Caption, Brushes.Gray, p.Right, p.Bottom);
				}
			}
		}
		foreach (TNode n in all)
		{
			n.Cell.Draw(c);
		}

		void DrawEdge(Graphics gr, Pen pen, PointF from, TNode child)
		{
			if (child == null)
			{
				return;
			}
			RectangleF r = child.Cell.CurRect(c);
			gr.DrawLine(pen, from, new PointF(r.X + r.Width / 2f, r.Y));
		}
	}
}
