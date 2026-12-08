using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace VariSketch.Core
{
    public sealed class SolveResult
    {
        public bool Success;
        public int Iterations, Rank, Variables, Equations;
        public double MaxError, Milliseconds;
        public string Message;
        public int DegreesOfFreedom { get { return Math.Max(0, Variables - Rank); } }
        public int RedundantEquations { get { return Math.Max(0, Equations - Rank); } }
    }

    public sealed class Solver
    {
        public const double Tolerance = 1e-7;
        public const int MaxIterations = 100;

        // Solve damped normal equations by Cholesky; positive damping handles rank deficiency.
        private static double[] LinearStep(EquationSystem system, double damping)
        {
            int n = system.Jacobian.GetLength(1), m = system.Residual.Length;
            double[,] a = new double[n, n]; double[] b = new double[n];
            for (int i = 0; i < m; i++)
                for (int j = 0; j < n; j++)
                {
                    double v = system.Jacobian[i, j]; if (v == 0) continue;
                    b[j] -= v * system.Residual[i];
                    for (int k = 0; k <= j; k++) a[j, k] += v * system.Jacobian[i, k];
                }
            for (int i = 0; i < n; i++) a[i, i] += damping;
            for (int i = 0; i < n; i++)
                for (int j = 0; j <= i; j++)
                {
                    double v = a[i, j];
                    for (int k = 0; k < j; k++) v -= a[i, k] * a[j, k];
                    if (i == j) { if (v <= 0 || !Sketch.Finite(v)) return null; a[i, j] = Math.Sqrt(v); }
                    else a[i, j] = v / a[j, j];
                }
            double[] y = new double[n], step = new double[n];
            for (int i = 0; i < n; i++) { double v = b[i]; for (int k = 0; k < i; k++) v -= a[i, k] * y[k]; y[i] = v / a[i, i]; }
            for (int i = n - 1; i >= 0; i--) { double v = y[i]; for (int k = i + 1; k < n; k++) v -= a[k, i] * step[k]; step[i] = v / a[i, i]; }
            return step;
        }

        // Row-normalized Gaussian elimination with complete pivoting: local numerical rank.
        public static int NumericalRank(double[,] matrix)
        {
            int m = matrix.GetLength(0), n = matrix.GetLength(1), rank = 0; double[,] a = (double[,])matrix.Clone();
            for (int i = 0; i < m; i++)
            {
                double norm = 0; for (int j = 0; j < n; j++) norm += a[i, j] * a[i, j]; norm = Math.Sqrt(norm);
                if (norm > 0) for (int j = 0; j < n; j++) a[i, j] /= norm;
            }
            while (rank < Math.Min(m, n))
            {
                int pi = rank, pj = rank; double max = 0;
                for (int i = rank; i < m; i++) for (int j = rank; j < n; j++) if (Math.Abs(a[i, j]) > max) { max = Math.Abs(a[i, j]); pi = i; pj = j; }
                if (max < 1e-8) break;
                for (int j = 0; j < n; j++) { double t = a[rank, j]; a[rank, j] = a[pi, j]; a[pi, j] = t; }
                for (int i = 0; i < m; i++) { double t = a[i, rank]; a[i, rank] = a[i, pj]; a[i, pj] = t; }
                for (int i = rank + 1; i < m; i++)
                {
                    double factor = a[i, rank] / a[rank, rank];
                    for (int j = rank + 1; j < n; j++) a[i, j] -= factor * a[rank, j]; a[i, rank] = 0;
                }
                rank++;
            }
            return rank;
        }

        public SolveResult Inspect(Sketch sketch)
        {
            EquationSystem system = Equations.Build(sketch, Equations.Coordinates(sketch), null);
            return Describe(system, system.MaxError <= Tolerance, 0, 0, null);
        }
        private static SolveResult Describe(EquationSystem system, bool success, int iterations, double ms, string message)
        {
            int rank = NumericalRank(system.Jacobian);
            return new SolveResult { Success = success, Iterations = iterations, Milliseconds = ms, MaxError = system.MaxError,
                Variables = system.Jacobian.GetLength(1), Equations = system.Residual.Length, Rank = rank,
                Message = message ?? (success ? "Ограничения согласованы" : "Решение не найдено: возможен конфликт, вырождение или локальный минимум.") };
        }
        public SolveResult Solve(Sketch sketch, IList<Constraint> extra)
        {
            Stopwatch watch = Stopwatch.StartNew(); sketch.Validate(false);
            double[] original = Equations.Coordinates(sketch), x = (double[])original.Clone();
            // A positive distance at coincident points has a zero Jacobian. Seed the direction once.
            Dictionary<int, int> idx = new Dictionary<int, int>();
            for (int i = 0; i < sketch.Points.Count; i++) idx[sketch.Points[i].Id] = 2 * i;
            foreach (Constraint c in sketch.Constraints.Where(c => c.Kind == ConstraintKind.Distance && c.Value > 0))
            {
                int a = idx[c.A], b = idx[c.B];
                if (Math.Abs(x[a] - x[b]) + Math.Abs(x[a + 1] - x[b + 1]) < 1e-10) x[b] += Math.Min(c.Value * 0.1, 1);
            }
            EquationSystem system = Equations.Build(sketch, x, extra); double damping = 1e-4; int iteration = 0;
            for (; iteration < MaxIterations && system.MaxError > Tolerance; iteration++)
            {
                bool accepted = false;
                for (int trial = 0; trial < 14; trial++)
                {
                    double[] step = LinearStep(system, damping);
                    if (step == null) { damping *= 10; continue; }
                    double[] candidate = new double[x.Length];
                    for (int i = 0; i < x.Length; i++) candidate[i] = x[i] + step[i];
                    EquationSystem next = null;
                    try { next = Equations.Build(sketch, candidate, extra); } catch (InvalidOperationException) { }
                    if (next != null && Sketch.Finite(next.Cost) && next.Cost < system.Cost)
                    {
                        x = candidate; system = next; damping = Math.Max(1e-10, damping / 3); accepted = true; break;
                    }
                    damping = Math.Min(1e14, damping * 10);
                }
                if (!accepted) break;
            }
            bool success = system.MaxError <= Tolerance; string message = null;
            if (success)
            {
                Equations.SetCoordinates(sketch, x);
                try { sketch.Validate(true); } catch (Exception ex) { success = false; message = ex.Message; }
            }
            if (!success) Equations.SetCoordinates(sketch, original);
            SolveResult result = Describe(system, success, iteration, watch.Elapsed.TotalMilliseconds, message);
            if (!success && message == null)
            {
                var worst = system.Residual.Select((v, i) => new { Value = Math.Abs(v), Owner = system.Owners[i] }).OrderByDescending(v => v.Value).FirstOrDefault();
                if (worst != null) result.Message += " Наибольшая невязка: " + (worst.Owner > 0 ? "C" + worst.Owner : "перемещение") + ".";
            }
            return result;
        }
        public SolveResult Solve(Sketch sketch) { return Solve(sketch, null); }
    }
}
