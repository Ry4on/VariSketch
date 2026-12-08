using System;
using System.Collections.Generic;

namespace VariSketch.Core
{
    /// <summary>Changes are solved on a copy and committed atomically. Failed solves preserve document and history.</summary>
    public sealed class SketchDocument
    {
        public Sketch Sketch { get; private set; }
        public SolveResult Result { get; private set; }
        public readonly Solver Solver = new Solver();
        private readonly List<Sketch> undo = new List<Sketch>(), redo = new List<Sketch>();
        public bool CanUndo { get { return undo.Count > 0; } }
        public bool CanRedo { get { return redo.Count > 0; } }
        public SketchDocument() { Sketch = new Sketch(); Result = Solver.Inspect(Sketch); }
        public void Replace(Sketch sketch)
        {
            Sketch candidate = sketch.Copy(); SolveResult result = Solver.Solve(candidate);
            if (!result.Success) throw new InvalidOperationException(result.Message);
            Sketch = candidate; Result = result; undo.Clear(); redo.Clear();
        }
        public bool Edit(Action<Sketch> mutation, out string error)
        {
            error = null;
            try
            {
                Sketch candidate = Sketch.Copy(); mutation(candidate); SolveResult result = Solver.Solve(candidate);
                if (!result.Success) { error = result.Message; return false; }
                PushUndo(Sketch); Sketch = candidate; Result = result; redo.Clear(); return true;
            }
            catch (Exception ex)
            { error = ex.Message; return false; }
        }
        private void PushUndo(Sketch s) { undo.Add(s.Copy()); if (undo.Count > 100) undo.RemoveAt(0); }
        public void Undo()
        {
            if (!CanUndo) return; redo.Add(Sketch.Copy()); Sketch = undo[undo.Count - 1]; undo.RemoveAt(undo.Count - 1); Result = Solver.Inspect(Sketch);
        }
        public void Redo()
        {
            if (!CanRedo) return; PushUndo(Sketch); Sketch = redo[redo.Count - 1]; redo.RemoveAt(redo.Count - 1); Result = Solver.Inspect(Sketch);
        }
        public bool PreviewMove(int id, double x, double y, out string error)
        {
            error = null; Sketch candidate = Sketch.Copy();
            Constraint target = new Constraint { Id = -1, Kind = ConstraintKind.Fixed, A = id, X = x, Y = y };
            try
            {
                SolveResult result = Solver.Solve(candidate, new[] { target });
                if (!result.Success) { error = result.Message; return false; }
                Sketch = candidate; Result = Solver.Inspect(candidate); Result.Iterations = result.Iterations; Result.Milliseconds = result.Milliseconds; return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }
        public void CommitMove(Sketch before)
        {
            PushUndo(before); redo.Clear(); SolveResult last = Result; Result = Solver.Inspect(Sketch);
            Result.Iterations = last.Iterations; Result.Milliseconds = last.Milliseconds;
        }
        public void CancelMove(Sketch before) { Sketch = before.Copy(); Result = Solver.Inspect(Sketch); }
    }

    public static class Demo
    {
        public static Sketch Rectangle()
        {
            Sketch s = new Sketch { Name = "Параметрическая рамка" };
            s.AddPoint(0, 0); s.AddPoint(120, 0); s.AddPoint(120, 80); s.AddPoint(0, 80); s.AddPoint(60, 80);
            s.AddSegment(1, 2); s.AddSegment(2, 3); s.AddSegment(3, 4); s.AddSegment(4, 1);
            s.AddConstraint(ConstraintKind.Fixed, 1, 0, 0);
            s.AddConstraint(ConstraintKind.Horizontal, 1, 0, 0);
            s.AddConstraint(ConstraintKind.Vertical, 2, 0, 0);
            s.AddConstraint(ConstraintKind.Horizontal, 3, 0, 0);
            s.AddConstraint(ConstraintKind.Vertical, 4, 0, 0);
            s.AddConstraint(ConstraintKind.Distance, 1, 2, 120);
            s.AddConstraint(ConstraintKind.Distance, 2, 3, 80);
            s.AddConstraint(ConstraintKind.PointOnLine, 5, 3, 0);
            return s;
        }
    }
}
