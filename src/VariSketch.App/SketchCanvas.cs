using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using VariSketch.Core;

namespace VariSketch.App
{
    public enum DrawTool { Select, Point, Segment }
    public sealed class Selection
    {
        public readonly List<int> Points = new List<int>(), Lines = new List<int>();
        public void Clear() { Points.Clear(); Lines.Clear(); }
    }
    public sealed class SketchCanvas : FrameworkElement
    {
        public readonly SketchDocument Document;
        public readonly Selection Selected = new Selection();
        public Action<bool> Changed;
        public Action<string, bool> Notice;
        public Action<double, double> PositionChanged;
        public DrawTool Tool;
        public bool Snap = true;
        public double Scale = 4, OriginX = 250, OriginY = 480;
        private Point? startWorld;
        private int startPoint;
        private Point mouse, panMouse, panOrigin;
        private bool panning, dragged;
        private int dragPoint;
        private Sketch dragBefore;
        private int hoverPoint, hoverLine;
        private readonly Typeface font = new Typeface("Segoe UI");
        public SketchCanvas(SketchDocument document)
        {
            Document = document; Focusable = true; ClipToBounds = true;
            Cursor = Cursors.Arrow;
            MouseDown += Down; MouseMove += Move; MouseUp += Up; MouseWheel += Wheel;
            LostMouseCapture += (s, e) => { if (dragBefore != null) FinishDrag(); panning = false; };
            SizeChanged += (s, e) => InvalidateVisual();
        }
        public void SetTool(DrawTool tool) { Tool = tool; CancelPending(); Cursor = tool == DrawTool.Select ? Cursors.Arrow : Cursors.Cross; InvalidateVisual(); }
        public void CancelPending() { startWorld = null; startPoint = 0; InvalidateVisual(); }
        public Point Screen(double x, double y) { return new Point(OriginX + x * Scale, OriginY - y * Scale); }
        public Point World(Point p) { return new Point((p.X - OriginX) / Scale, (OriginY - p.Y) / Scale); }
        private Point Snapped(Point p) { return Snap ? new Point(Math.Round(p.X / 10) * 10, Math.Round(p.Y / 10) * 10) : p; }
        public void Fit()
        {
            if (ActualWidth < 10 || ActualHeight < 10) return;
            if (Document.Sketch.Points.Count == 0) { Scale = 4; OriginX = ActualWidth / 2; OriginY = ActualHeight / 2; }
            else
            {
                double minX = Document.Sketch.Points.Min(p => p.X), maxX = Document.Sketch.Points.Max(p => p.X), minY = Document.Sketch.Points.Min(p => p.Y), maxY = Document.Sketch.Points.Max(p => p.Y);
                Scale = Math.Max(0.01, Math.Min(8, Math.Min(Math.Max(100, ActualWidth - 180) / Math.Max(60, maxX - minX), Math.Max(100, ActualHeight - 190) / Math.Max(60, maxY - minY))));
                OriginX = ActualWidth / 2 - (maxX + minX) * Scale / 2; OriginY = ActualHeight / 2 + (maxY + minY) * Scale / 2;
            }
            InvalidateVisual();
        }
        public void Zoom(double factor, Point anchor)
        {
            Point w = World(anchor); Scale = Math.Max(0.0001, Math.Min(10000, Scale * factor));
            OriginX = anchor.X - w.X * Scale; OriginY = anchor.Y + w.Y * Scale; InvalidateVisual();
        }
        private int HitPoint(Point p)
        {
            SketchPoint best = null; double distance = 11;
            foreach (SketchPoint q in Document.Sketch.Points)
            {
                double d = (Screen(q.X, q.Y) - p).Length; if (d < distance) { distance = d; best = q; }
            }
            return best == null ? 0 : best.Id;
        }
        private int HitLine(Point p)
        {
            int best = 0; double distance = 8;
            foreach (Segment l in Document.Sketch.Segments)
            {
                SketchPoint a = Document.Sketch.Point(l.A), b = Document.Sketch.Point(l.B); Point sa = Screen(a.X, a.Y), sb = Screen(b.X, b.Y);
                Vector v = sb - sa; double t = Vector.Multiply(p - sa, v) / Math.Max(v.LengthSquared, 1e-12); t = Math.Max(0, Math.Min(1, t));
                double d = (p - (sa + t * v)).Length; if (d < distance) { distance = d; best = l.Id; }
            }
            return best;
        }
        public bool Edit(Action<Sketch> change)
        {
            string error; bool ok = Document.Edit(change, out error);
            if (Notice != null) Notice(ok ? "Эскиз пересчитан" : error, !ok);
            if (ok)
            {
                Selected.Points.RemoveAll(id => !Document.Sketch.Points.Any(p => p.Id == id));
                Selected.Lines.RemoveAll(id => !Document.Sketch.Segments.Any(l => l.Id == id));
                if (Changed != null) Changed(true);
            }
            InvalidateVisual(); return ok;
        }
        private void Down(object sender, MouseButtonEventArgs e)
        {
            Focus(); mouse = e.GetPosition(this);
            if (e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Right)
            { panning = true; panMouse = mouse; panOrigin = new Point(OriginX, OriginY); CaptureMouse(); return; }
            if (e.ChangedButton != MouseButton.Left) return;
            int point = HitPoint(mouse); Point world = point == 0 ? Snapped(World(mouse)) : new Point(Document.Sketch.Point(point).X, Document.Sketch.Point(point).Y);
            if (Tool == DrawTool.Point)
            {
                if (point == 0)
                {
                    int added = 0; if (Edit(s => { added = s.AddPoint(world.X, world.Y).Id; })) { Selected.Clear(); Selected.Points.Add(added); }
                }
                else { Selected.Clear(); Selected.Points.Add(point); }
                if (Changed != null) Changed(false); return;
            }
            if (Tool == DrawTool.Segment)
            {
                if (startWorld == null) { startWorld = world; startPoint = point; }
                else
                {
                    Point from = startWorld.Value; int fromId = startPoint;
                    if ((from - world).Length < 1e-5) { if (Notice != null) Notice("Концы отрезка должны различаться.", true); return; }
                    int added = 0;
                    if (Edit(s =>
                    {
                        int a = fromId != 0 ? fromId : s.AddPoint(from.X, from.Y).Id;
                        int b = point != 0 ? point : s.AddPoint(world.X, world.Y).Id;
                        added = s.AddSegment(a, b).Id;
                    })) { Selected.Clear(); Selected.Lines.Add(added); CancelPending(); if (Changed != null) Changed(false); }
                }
                InvalidateVisual(); return;
            }
            bool multi = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            int line = point == 0 ? HitLine(mouse) : 0;
            if (!multi && !(point > 0 && Selected.Points.Contains(point)) && !(line > 0 && Selected.Lines.Contains(line))) Selected.Clear();
            if (point > 0)
            {
                if (multi && Selected.Points.Contains(point)) Selected.Points.Remove(point); else if (!Selected.Points.Contains(point)) Selected.Points.Add(point);
                if (!multi) { dragPoint = point; dragBefore = Document.Sketch.Copy(); dragged = false; CaptureMouse(); }
            }
            else if (line > 0)
            { if (multi && Selected.Lines.Contains(line)) Selected.Lines.Remove(line); else if (!Selected.Lines.Contains(line)) Selected.Lines.Add(line); }
            else if (!multi) Selected.Clear();
            if (Changed != null) Changed(false); InvalidateVisual();
        }
        private void Move(object sender, MouseEventArgs e)
        {
            mouse = e.GetPosition(this); Point world = World(mouse);
            if (PositionChanged != null) PositionChanged(world.X, world.Y);
            if (panning)
            { OriginX = panOrigin.X + mouse.X - panMouse.X; OriginY = panOrigin.Y + mouse.Y - panMouse.Y; InvalidateVisual(); return; }
            if (dragBefore != null && e.LeftButton == MouseButtonState.Pressed)
            {
                world = Snapped(world); SketchPoint previous = Document.Sketch.Point(dragPoint);
                if (Math.Abs(previous.X - world.X) + Math.Abs(previous.Y - world.Y) < 1e-5) return;
                string error;
                if (Document.PreviewMove(dragPoint, world.X, world.Y, out error))
                { dragged = true; if (Changed != null) Changed(false); if (Notice != null) Notice("Перемещение с соблюдением ограничений", false); }
                else if (Notice != null) Notice("Перемещение недоступно при текущих ограничениях", true);
                InvalidateVisual(); return;
            }
            hoverPoint = HitPoint(mouse); hoverLine = hoverPoint == 0 ? HitLine(mouse) : 0; InvalidateVisual();
        }
        private void FinishDrag()
        {
            if (dragBefore == null) return;
            if (dragged) Document.CommitMove(dragBefore);
            dragBefore = null; dragPoint = 0; if (Changed != null) Changed(dragged); dragged = false;
        }
        private void Up(object sender, MouseButtonEventArgs e) { FinishDrag(); panning = false; ReleaseMouseCapture(); }
        private void Wheel(object sender, MouseWheelEventArgs e) { Zoom(e.Delta > 0 ? 1.15 : 1 / 1.15, e.GetPosition(this)); e.Handled = true; }
        public void Escape()
        {
            if (dragBefore != null) { Document.CancelMove(dragBefore); dragBefore = null; dragPoint = 0; dragged = false; ReleaseMouseCapture(); if (Changed != null) Changed(false); }
            CancelPending(); Selected.Clear(); InvalidateVisual();
        }
        private static Brush B(string hex) { return (Brush)new BrushConverter().ConvertFromString(hex); }
        private void Text(DrawingContext dc, string text, Point p, double size, Brush color)
        {
            dc.DrawText(new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, font, size, color, VisualTreeHelper.GetDpi(this).PixelsPerDip), p);
        }
        private void DrawTag(DrawingContext dc, string text, Point center, Brush color)
        {
            FormattedText ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, font, 12, color, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawRoundedRectangle(B("#F8FAFC"), null, new Rect(center.X - ft.Width / 2 - 7, center.Y - 10, ft.Width + 14, 23), 4, 4);
            dc.DrawText(ft, new Point(center.X - ft.Width / 2, center.Y - 7));
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            Brush grid = B("#E3E9F1"), ink = B("#334155"), lineBrush = B("#446C96"), green = B("#00997E"), amber = B("#D28B22");
            dc.DrawRectangle(B("#F8FAFC"), null, new Rect(RenderSize));
            double step = 10;
            while (step * Scale < 24) step *= 2;
            while (step * Scale > 80) step /= 2;
            double pixels = step * Scale;
            for (double x = OriginX % pixels; x < ActualWidth; x += pixels) dc.DrawLine(new Pen(grid, 0.6), new Point(x, 0), new Point(x, ActualHeight));
            for (double y = OriginY % pixels; y < ActualHeight; y += pixels) dc.DrawLine(new Pen(grid, 0.6), new Point(0, y), new Point(ActualWidth, y));
            dc.DrawLine(new Pen(B("#BCCBD9"), 1), new Point(0, OriginY), new Point(ActualWidth, OriginY));
            dc.DrawLine(new Pen(B("#BCCBD9"), 1), new Point(OriginX, 0), new Point(OriginX, ActualHeight));
            Text(dc, "X", new Point(ActualWidth - 23, Math.Max(4, Math.Min(ActualHeight - 22, OriginY + 7))), 11, B("#94A3B8"));
            Text(dc, "Y", new Point(Math.Max(5, Math.Min(ActualWidth - 22, OriginX + 8)), 9), 11, B("#94A3B8"));
            Sketch sketch = Document.Sketch;
            foreach (Constraint c in sketch.Constraints.Where(c => c.Kind == ConstraintKind.Distance))
            {
                SketchPoint a = sketch.Point(c.A), b = sketch.Point(c.B); Point sa = Screen(a.X, a.Y), sb = Screen(b.X, b.Y);
                Vector delta = sb - sa; if (delta.Length < 1e-5) continue;
                Vector normal = new Vector(-delta.Y, delta.X); normal.Normalize(); normal *= 33;
                // Place horizontal dimensions below the geometry; vertical dimensions to its right.
                if (Math.Abs(delta.X) > Math.Abs(delta.Y) && normal.Y < 0 || Math.Abs(delta.X) <= Math.Abs(delta.Y) && normal.X < 0) normal *= -1;
                Point da = sa + normal, db = sb + normal; Pen dim = new Pen(B("#6B879F"), 0.85);
                dc.DrawLine(dim, sa + normal * 0.3, da + normal * 0.2); dc.DrawLine(dim, sb + normal * 0.3, db + normal * 0.2); dc.DrawLine(dim, da, db);
                Vector tick = new Vector(4, -4); dc.DrawLine(dim, da - tick, da + tick); dc.DrawLine(dim, db - tick, db + tick);
                DrawTag(dc, c.Value.ToString("0.###") + " мм", new Point((da.X + db.X) / 2, (da.Y + db.Y) / 2), B("#617D96"));
            }
            foreach (Segment s in sketch.Segments)
            {
                SketchPoint a = sketch.Point(s.A), b = sketch.Point(s.B); Point sa = Screen(a.X, a.Y), sb = Screen(b.X, b.Y);
                bool selected = Selected.Lines.Contains(s.Id); Brush stroke = selected ? green : s.Id == hoverLine ? B("#328CC0") : lineBrush;
                if (selected) dc.DrawLine(new Pen(B("#D4EFE8"), 10), sa, sb);
                dc.DrawLine(new Pen(stroke, selected ? 2.8 : 2), sa, sb);
                List<string> signs = new List<string>();
                foreach (Constraint c in sketch.Constraints.Where(c => Sketch.UsesSegment(c, s.Id)))
                {
                    if (c.Kind == ConstraintKind.Horizontal) signs.Add("H"); else if (c.Kind == ConstraintKind.Vertical) signs.Add("V");
                    else if (c.Kind == ConstraintKind.Parallel) signs.Add("∥"); else if (c.Kind == ConstraintKind.Perpendicular) signs.Add("⊥");
                    else if (c.Kind == ConstraintKind.Angle) signs.Add(c.Value.ToString("0.#") + "°");
                }
                DrawTag(dc, "L" + s.Id + (signs.Count > 0 ? "  " + String.Join(" ", signs.Distinct()) : ""), new Point(sa.X * .6 + sb.X * .4, sa.Y * .6 + sb.Y * .4 - 18), stroke);
            }
            foreach (SketchPoint p in sketch.Points)
            {
                Point q = Screen(p.X, p.Y); bool selected = Selected.Points.Contains(p.Id), fixedPoint = sketch.Constraints.Any(c => c.Kind == ConstraintKind.Fixed && c.A == p.Id);
                Brush color = selected ? green : fixedPoint ? amber : lineBrush;
                if (selected || hoverPoint == p.Id) dc.DrawEllipse(B("#CFEBE6"), null, q, 12, 12);
                if (fixedPoint) dc.DrawRectangle(null, new Pen(amber, 1.3), new Rect(q.X - 8, q.Y - 8, 16, 16));
                dc.DrawEllipse(Brushes.White, new Pen(color, 2), q, 4.5, 4.5);
                Text(dc, "P" + p.Id, new Point(q.X + 11, q.Y - 21), 12, color);
            }
            if (startWorld != null)
            {
                Point end = Snapped(World(mouse)); int hit = HitPoint(mouse);
                if (hit != 0) { SketchPoint p = sketch.Point(hit); end = new Point(p.X, p.Y); }
                Pen preview = new Pen(green, 1.5) { DashStyle = DashStyles.Dash };
                dc.DrawLine(preview, Screen(startWorld.Value.X, startWorld.Value.Y), Screen(end.X, end.Y));
            }
            if (sketch.Points.Count == 0)
            {
                Text(dc, "Начните с точки или отрезка", new Point(Math.Max(20, ActualWidth / 2 - 155), ActualHeight / 2 - 28), 21, ink);
                Text(dc, "T — точка     L — отрезок     Esc — отменить построение", new Point(Math.Max(20, ActualWidth / 2 - 180), ActualHeight / 2 + 11), 12, B("#8494A8"));
            }
            Text(dc, "XY  /  мм", new Point(20, 17), 11, B("#8799AE"));
            double bar = step * Scale; double by = ActualHeight - 26;
            dc.DrawLine(new Pen(B("#8497AA"), 1), new Point(22, by), new Point(22 + bar, by));
            dc.DrawLine(new Pen(B("#8497AA"), 1), new Point(22, by - 4), new Point(22, by + 4));
            dc.DrawLine(new Pen(B("#8497AA"), 1), new Point(22 + bar, by - 4), new Point(22 + bar, by + 4));
            Text(dc, step.ToString("0.####") + " мм", new Point(26 + bar, by - 8), 11, B("#8497AA"));
            Text(dc, Tool == DrawTool.Segment && startWorld != null ? "Укажите второй конец · Esc для отмены" : Tool == DrawTool.Select ? "Ctrl + клик — несколько объектов" : "Кликните на холсте", new Point(Math.Max(20, ActualWidth - 292), ActualHeight - 34), 11, B("#8799AE"));
        }
    }
}
