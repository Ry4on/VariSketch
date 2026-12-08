using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VariSketch.Core;

internal static class Tests
{
    private static int passed, failed;
    private static void Run(string name, Action test)
    {
        try { test(); Console.WriteLine("PASS  " + name); passed++; }
        catch (Exception e) { Console.WriteLine("FAIL  " + name + ": " + e.Message); failed++; }
    }
    private static void Check(bool yes, string message) { if (!yes) throw new Exception(message); }
    private static void Near(double a, double b, double tolerance, string message) { Check(Math.Abs(a - b) <= tolerance, message + " (" + a + " vs " + b + ")"); }
    private static Sketch Base()
    {
        Sketch s = new Sketch(); s.AddPoint(-20, 11); s.AddPoint(75, 34); s.AddPoint(13, 100); s.AddPoint(82, 149); s.AddPoint(40, 60);
        s.AddSegment(1, 2); s.AddSegment(3, 4); s.AddSegment(2, 3); return s;
    }
    private static Constraint Add(Sketch s, ConstraintKind k)
    {
        switch (k)
        {
            case ConstraintKind.Fixed: return s.AddConstraint(k, 1, 0, 0);
            case ConstraintKind.Horizontal:
            case ConstraintKind.Vertical: return s.AddConstraint(k, 1, 0, 0);
            case ConstraintKind.PointOnLine: return s.AddConstraint(k, 5, 1, 0);
            case ConstraintKind.Coincident: return s.AddConstraint(k, 1, 5, 0);
            case ConstraintKind.Distance: return s.AddConstraint(k, 1, 5, 63);
            case ConstraintKind.Angle: return s.AddConstraint(k, 1, 2, 61);
            default: return s.AddConstraint(k, 1, 2, 0);
        }
    }
    private static void Gradient(Sketch s)
    {
        double[] x = Equations.Coordinates(s); EquationSystem actual = Equations.Build(s, x, null);
        for (int j = 0; j < x.Length; j++)
        {
            double h = 1e-5, original = x[j]; x[j] = original + h; double[] plus = Equations.Build(s, x, null).Residual;
            x[j] = original - h; double[] minus = Equations.Build(s, x, null).Residual; x[j] = original;
            for (int i = 0; i < plus.Length; i++)
            {
                double numeric = (plus[i] - minus[i]) / (2 * h), analytic = actual.Jacobian[i, j];
                Near(numeric, analytic, 2e-6 * Math.Max(1, Math.Abs(analytic)), "Jacobian row=" + i + ", col=" + j);
            }
        }
    }
    private static void Solve(Sketch s)
    {
        SolveResult r = new Solver().Solve(s); Check(r.Success, r.Message); Check(r.MaxError <= Solver.Tolerance, "Residual too high"); s.Validate(true);
    }
    private static double Angle(Sketch s, int a, int b)
    {
        Segment l = s.Line(a), m = s.Line(b); SketchPoint p = s.Point(l.A), q = s.Point(l.B), r = s.Point(m.A), t = s.Point(m.B);
        return Math.Abs(Equations.Wrap(Math.Atan2(t.Y - r.Y, t.X - r.X) - Math.Atan2(q.Y - p.Y, q.X - p.X))) * 180 / Math.PI;
    }
    public static int Main(string[] args)
    {
        foreach (ConstraintKind kind in Enum.GetValues(typeof(ConstraintKind)))
        {
            ConstraintKind k = kind;
            Run("Analytical Jacobian: " + k + " (20 geometries)", () =>
            {
                Random random = new Random(14);
                for (int i = 0; i < 20; i++)
                {
                    Sketch s = Base(); foreach (SketchPoint p in s.Points) { p.X += random.NextDouble() * 15; p.Y += random.NextDouble() * 15; } Add(s, k); Gradient(s);
                }
            });
            Run("Solve constraint: " + k, () => { Sketch s = Base(); Add(s, k); if (k == ConstraintKind.Fixed) s.Point(1).X += 27; Solve(s); });
        }
        Run("Shared endpoints and self-incidence Jacobian", () =>
        {
            Sketch s = Base(); s.AddConstraint(ConstraintKind.Angle, 1, 3, 76); s.AddConstraint(ConstraintKind.PointOnLine, 2, 1, 0); Gradient(s); Solve(s);
        });
        Run("Full rectangle: dimensions and fixed origin", () =>
        {
            Sketch s = Demo.Rectangle(); s.Constraints.First(c => c.Kind == ConstraintKind.Distance).Value = 175; Solve(s);
            Near(s.Point(2).X, 175, 1e-5, "Width"); Near(s.Point(3).Y, 80, 1e-5, "Height"); Near(s.Point(1).X, 0, 1e-6, "Fixed X");
            Check(new Solver().Inspect(s).DegreesOfFreedom == 1, "P5 must retain one degree of freedom");
        });
        Run("Constrained drag and a single undo transaction", () =>
        {
            SketchDocument d = new SketchDocument(); d.Replace(Demo.Rectangle()); Sketch before = d.Sketch.Copy(); string error;
            Check(d.PreviewMove(5, 90, 80, out error), error); Check(d.PreviewMove(5, 140, 80, out error), error); d.CommitMove(before);
            Near(d.Sketch.Point(5).X, 140, 1e-5, "Point on infinite line"); d.Undo(); Near(d.Sketch.Point(5).X, 60, 1e-6, "Undo entire drag");
            d.Redo(); Near(d.Sketch.Point(5).X, 140, 1e-5, "Redo entire drag");
        });
        Run("Rigid point cannot be dragged, document unchanged", () =>
        {
            SketchDocument d = new SketchDocument(); d.Replace(Demo.Rectangle()); string error;
            Check(!d.PreviewMove(1, 25, 30, out error), "Conflicting fixed targets accepted"); Near(d.Sketch.Point(1).X, 0, 0, "Rollback"); Check(!d.CanUndo, "Failed drag entered history");
        });
        Run("Conflicting distances are rejected atomically", () =>
        {
            SketchDocument d = new SketchDocument(); d.Replace(Demo.Rectangle()); string error;
            Check(!d.Edit(s => s.AddConstraint(ConstraintKind.Distance, 1, 2, 150), out error), "Conflict accepted");
            Check(d.Sketch.Constraints.Count == 8, "Constraint rollback"); Near(d.Sketch.Point(2).X, 120, 0, "Geometry rollback");
        });
        Run("Removing a constraint restores freedom; undo and redo", () =>
        {
            SketchDocument d = new SketchDocument(); d.Replace(Demo.Rectangle()); int before = d.Result.DegreesOfFreedom; string error;
            Check(d.Edit(s => s.Constraints.RemoveAll(c => c.Kind == ConstraintKind.Distance && c.A == 1), out error), error);
            Check(d.Result.DegreesOfFreedom == before + 1, "DOF after removal"); d.Undo(); Check(d.Result.DegreesOfFreedom == before, "DOF after undo"); d.Redo(); Check(d.Result.DegreesOfFreedom == before + 1, "DOF after redo");
        });
        Run("Redundant constraints: numerical rank", () =>
        {
            Sketch s = Base(); Add(s, ConstraintKind.Horizontal); Add(s, ConstraintKind.Horizontal); Solve(s); SolveResult r = new Solver().Inspect(s);
            Check(r.Rank == 1 && r.RedundantEquations == 1 && r.DegreesOfFreedom == 9, "Rank/DOF/redundancy");
        });
        Run("Delete point cascades through segments and constraints", () =>
        {
            Sketch s = Demo.Rectangle(); s.DeletePoint(1); s.Validate(true);
            Check(s.Points.Count == 4 && s.Segments.Count == 2, "Cascade segment count");
            Check(!s.Constraints.Any(c => Sketch.UsesPoint(c, 1) || Sketch.UsesSegment(c, 1) || Sketch.UsesSegment(c, 4)), "Dangling reference"); Solve(s);
        });
        Run("Delete segment preserves endpoints", () => { Sketch s = Demo.Rectangle(); s.DeleteSegment(3); Check(s.Points.Count == 5 && s.Segments.Count == 3, "Endpoint preservation"); s.Validate(true); Solve(s); });
        Run("Zero-distance points and a positive distance from coincidence", () =>
        {
            Sketch s = new Sketch(); s.AddPoint(0, 0); s.AddPoint(0, 0); s.AddConstraint(ConstraintKind.Fixed, 1, 0, 0); s.AddConstraint(ConstraintKind.Distance, 1, 2, 50); Solve(s);
            Near(s.Point(2).X, 50, 1e-5, "Distance seed"); s.Constraints[1].Value = 0; Solve(s); Near(s.Point(2).X, 0, 1e-6, "Zero distance");
        });
        Run("Angle limits, opposite orientation and collinear start", () =>
        {
            foreach (double target in new[] { 0.0, 30, 90, 135, 180 })
                foreach (double y in new[] { -30.0, 0, 30 })
                {
                    Sketch s = new Sketch(); s.AddPoint(0, 0); s.AddPoint(100, 0); s.AddPoint(0, 60); s.AddPoint(100, 60 + y); s.AddSegment(1, 2); s.AddSegment(3, 4);
                    s.AddConstraint(ConstraintKind.Fixed, 1, 0, 0); s.AddConstraint(ConstraintKind.Fixed, 2, 0, 0);
                    s.AddConstraint(ConstraintKind.Distance, 3, 4, 100); s.AddConstraint(ConstraintKind.Angle, 1, 2, target); Solve(s); Near(Angle(s, 1, 2), target, 1e-5, "Unsigned angle");
                }
        });
        Run("Small and large distance scaling", () =>
        {
            foreach (double distance in new[] { 0.0001, .01, 1, 1000, 100000 })
            {
                Sketch s = new Sketch(); s.AddPoint(0, 0); s.AddPoint(distance * 1.3, distance * .2); s.AddConstraint(ConstraintKind.Fixed, 1, 0, 0); s.AddConstraint(ConstraintKind.Distance, 1, 2, distance); Solve(s);
                double dx = s.Point(2).X - s.Point(1).X, dy = s.Point(2).Y - s.Point(1).Y; Near(Math.Sqrt(dx * dx + dy * dy), distance, 2e-7, "Scaled distance");
            }
        });
        Run("Parallel from perpendicular start", () =>
        {
            Sketch s = new Sketch(); s.AddPoint(0, 0); s.AddPoint(100, 0); s.AddPoint(150, 0); s.AddPoint(150, 100); s.AddSegment(1, 2); s.AddSegment(3, 4);
            s.AddConstraint(ConstraintKind.Parallel, 1, 2, 0); Solve(s); Near(Math.Sin(Angle(s, 1, 2) * Math.PI / 180), 0, 1e-6, "Parallel angle");
        });
        Run("Degenerate segment rejected without damage", () =>
        {
            SketchDocument d = new SketchDocument(); string error;
            Check(!d.Edit(s => { s.AddPoint(0, 0); s.AddPoint(0, 0); s.AddSegment(1, 2); }, out error), "Degenerate segment accepted"); Check(d.Sketch.Points.Count == 0, "Atomic primitive insertion");
        });
        Run("Save/open round trip and invalid files", () =>
        {
            string path = Path.Combine(Path.GetTempPath(), "varisketch-" + Guid.NewGuid().ToString("N") + ".vsketch");
            try
            {
                Sketch s = Demo.Rectangle(); SketchFile.Save(s, path); Sketch read = SketchFile.Load(path); Check(read.Points.Count == 5 && read.Constraints.Count == 8 && read.Name == s.Name, "Serialization round trip"); Solve(read);
                read.Name = "Перезаписанный эскиз"; SketchFile.Save(read, path); Check(SketchFile.Load(path).Name == read.Name, "Atomic overwrite");
                File.WriteAllText(path, "{broken}"); bool rejected = false; try { SketchFile.Load(path); } catch { rejected = true; } Check(rejected, "Malformed JSON accepted");
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        });
        Run("NaN, missing references, duplicate IDs and invalid values", () =>
        {
            foreach (Action<Sketch> change in new Action<Sketch>[] { s => s.Points[0].X = Double.NaN, s => s.Segments[0].A = 999, s => s.Points[1].Id = s.Points[0].Id, s => s.AddConstraint(ConstraintKind.Distance, 1, 2, -1), s => s.AddConstraint(ConstraintKind.Angle, 1, 2, 200) })
            { Sketch s = Base(); change(s); bool rejected = false; try { s.Validate(true); } catch { rejected = true; } Check(rejected, "Invalid model accepted"); }
        });
        Run("Deterministic perturbed rectangle regression (30 starts)", () =>
        {
            Random random = new Random(2026);
            for (int i = 0; i < 30; i++)
            { Sketch s = Demo.Rectangle(); foreach (SketchPoint p in s.Points) { p.X += (random.NextDouble() - .5) * 25; p.Y += (random.NextDouble() - .5) * 25; } Solve(s); Near(s.Point(2).X, 120, 1e-5, "Rectangle convergence"); }
        });
        if (args.Length == 1 && args[0] == "--examples")
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "examples"); Directory.CreateDirectory(dir);
            SketchFile.Save(Demo.Rectangle(), Path.Combine(dir, "Rectangle.vsketch"));
            Sketch s = Base(); s.Name = "Угол 45 градусов"; s.AddConstraint(ConstraintKind.Fixed, 1, 0, 0); s.AddConstraint(ConstraintKind.Fixed, 2, 0, 0); s.AddConstraint(ConstraintKind.Distance, 3, 4, 90); s.AddConstraint(ConstraintKind.Angle, 1, 2, 45); Solve(s); SketchFile.Save(s, Path.Combine(dir, "Angle.vsketch"));
        }
        Console.WriteLine("\n" + passed + " passed; " + failed + " failed."); return failed == 0 ? 0 : 1;
    }
}
