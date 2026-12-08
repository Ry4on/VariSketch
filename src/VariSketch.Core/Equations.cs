using System;
using System.Collections.Generic;

namespace VariSketch.Core
{
    public sealed class EquationSystem
    {
        public readonly double[] Residual;
        public readonly double[,] Jacobian;
        public readonly int[] Owners;
        public EquationSystem(double[] r, double[,] j, int[] owners) { Residual = r; Jacobian = j; Owners = owners; }
        public double MaxError { get { double m = 0; foreach (double f in Residual) m = Math.Max(m, Math.Abs(f)); return m; } }
        public double Cost { get { double s = 0; foreach (double f in Residual) s += f * f; return s / 2; } }
    }

    /// <summary>All Jacobian entries below are explicit analytical expressions. No numerical differentiation.</summary>
    public static class Equations
    {
        public const double AngularScale = 50; // mm per radian: balances angular and positional residuals.
        public static double Wrap(double angle)
        {
            while (angle > Math.PI) angle -= 2 * Math.PI;
            while (angle <= -Math.PI) angle += 2 * Math.PI;
            return angle;
        }
        private static double ModPi(double angle)
        {
            while (angle > Math.PI / 2) angle -= Math.PI;
            while (angle <= -Math.PI / 2) angle += Math.PI;
            return angle;
        }
        public static double[] Coordinates(Sketch s)
        {
            double[] x = new double[2 * s.Points.Count];
            for (int i = 0; i < s.Points.Count; i++) { x[2 * i] = s.Points[i].X; x[2 * i + 1] = s.Points[i].Y; } return x;
        }
        public static void SetCoordinates(Sketch s, double[] x)
        {
            for (int i = 0; i < s.Points.Count; i++) { s.Points[i].X = x[2 * i]; s.Points[i].Y = x[2 * i + 1]; }
        }
        public static EquationSystem Build(Sketch s, double[] x, IList<Constraint> extra)
        {
            Dictionary<int, int> index = new Dictionary<int, int>();
            for (int i = 0; i < s.Points.Count; i++) index[s.Points[i].Id] = 2 * i;
            List<Constraint> constraints = new List<Constraint>(s.Constraints);
            if (extra != null) constraints.AddRange(extra);
            List<double> residuals = new List<double>(); List<double[]> rows = new List<double[]>(); List<int> owners = new List<int>();
            Action<Constraint, double, double[]> add = (c, f, row) => { residuals.Add(f); rows.Add(row); owners.Add(c.Id); };
            foreach (Constraint c in constraints)
            {
                double[] j = new double[x.Length];
                if (c.Kind == ConstraintKind.Fixed)
                {
                    int a = index[c.A]; j[a] = 1; add(c, x[a] - c.X, j);
                    j = new double[x.Length]; j[a + 1] = 1; add(c, x[a + 1] - c.Y, j); continue;
                }
                if (c.Kind == ConstraintKind.Coincident || c.Kind == ConstraintKind.Distance)
                {
                    int a = index[c.A], b = index[c.B]; double dx = x[b] - x[a], dy = x[b + 1] - x[a + 1];
                    if (c.Kind == ConstraintKind.Coincident || c.Value == 0)
                    {
                        j[a] = -1; j[b] = 1; add(c, dx, j);
                        j = new double[x.Length]; j[a + 1] = -1; j[b + 1] = 1; add(c, dy, j);
                    }
                    else
                    {
                        // f=(|b-a|^2-d^2)/(2d); d is a positive constant parameter.
                        double scale = c.Value;
                        j[a] = -dx / scale; j[a + 1] = -dy / scale; j[b] = dx / scale; j[b + 1] = dy / scale;
                        add(c, (dx * dx + dy * dy - c.Value * c.Value) / (2 * scale), j);
                    }
                    continue;
                }
                if (c.Kind == ConstraintKind.PointOnLine)
                {
                    Segment line = s.Line(c.B); int a = index[line.A], b = index[line.B], p = index[c.A];
                    double ux = x[b] - x[a], uy = x[b + 1] - x[a + 1], wx = x[p] - x[a], wy = x[p + 1] - x[a + 1];
                    double len = Math.Sqrt(ux * ux + uy * uy);
                    if (len < 1e-9) throw new InvalidOperationException("Невозможно определить прямую по совпадающим точкам.");
                    double cross = ux * wy - uy * wx, inv = 1 / len, inv3 = inv * inv * inv;
                    // f=cross(u,w)/|u|. Differentiate both numerator and denominator.
                    double dux = wy * inv - cross * ux * inv3, duy = -wx * inv - cross * uy * inv3;
                    double dwx = -uy * inv, dwy = ux * inv;
                    j[b] += dux; j[b + 1] += duy; j[p] += dwx; j[p + 1] += dwy;
                    j[a] -= dux + dwx; j[a + 1] -= duy + dwy;
                    add(c, cross * inv, j); continue;
                }
                Segment first = s.Line(c.A); int ia = index[first.A], ib = index[first.B];
                if (c.Kind == ConstraintKind.Horizontal || c.Kind == ConstraintKind.Vertical)
                {
                    int offset = c.Kind == ConstraintKind.Horizontal ? 1 : 0;
                    j[ia + offset] = -1; j[ib + offset] = 1; add(c, x[ib + offset] - x[ia + offset], j); continue;
                }
                Segment second = s.Line(c.B); int ic = index[second.A], id = index[second.B];
                double u = x[ib] - x[ia], v = x[ib + 1] - x[ia + 1], w = x[id] - x[ic], z = x[id + 1] - x[ic + 1];
                double u2 = u * u + v * v, v2 = w * w + z * z;
                if (u2 < 1e-18 || v2 < 1e-18) throw new InvalidOperationException("Угол вырожденного отрезка не определён.");
                double angle = Wrap(Math.Atan2(z, w) - Math.Atan2(v, u)), f, sign = 1;
                if (c.Kind == ConstraintKind.Parallel) f = ModPi(angle);
                else if (c.Kind == ConstraintKind.Perpendicular) f = ModPi(angle - Math.PI / 2);
                else { sign = angle < 0 ? -1 : 1; f = Math.Abs(angle) - c.Value * Math.PI / 180; }
                // d(arg(v)-arg(u))/du=(uy,-ux)/|u|^2; /dv=(-vy,vx)/|v|^2.
                double g = AngularScale * sign;
                j[ib] += g * v / u2; j[ib + 1] -= g * u / u2;
                j[ia] -= g * v / u2; j[ia + 1] += g * u / u2;
                j[id] -= g * z / v2; j[id + 1] += g * w / v2;
                j[ic] += g * z / v2; j[ic + 1] -= g * w / v2;
                add(c, AngularScale * f, j);
            }
            double[,] matrix = new double[rows.Count, x.Length];
            for (int i = 0; i < rows.Count; i++) for (int k = 0; k < x.Length; k++) matrix[i, k] = rows[i][k];
            return new EquationSystem(residuals.ToArray(), matrix, owners.ToArray());
        }
    }
}
