using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using VariSketch.Core;

[DataContract]
public sealed class Fixture
{
    [DataMember] public Sketch Sketch;
    [DataMember] public double[] X;
    [DataMember] public double[] Residual;
    [DataMember] public double[][] Jacobian;
}
public static class ExportCSharpFixtures
{
    public static void Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--validate")
        {
            Sketch s = SketchFile.Load(args[1]); SolveResult r = new Solver().Inspect(s);
            if (!r.Success) throw new Exception("The Mac-written sketch does not satisfy the C# equations.");
            Console.WriteLine("PASS Mac JSON opened by Windows core; residual " + r.MaxError); return;
        }
        List<Fixture> fixtures = new List<Fixture>();
        foreach (ConstraintKind kind in Enum.GetValues(typeof(ConstraintKind)))
        {
            Random random = new Random(14);
            for (int i = 0; i < 20; i++)
            {
                Sketch s = new Sketch(); s.AddPoint(-20,11); s.AddPoint(75,34); s.AddPoint(13,100); s.AddPoint(82,149); s.AddPoint(40,60);
                foreach (SketchPoint p in s.Points) { p.X += random.NextDouble() * 15; p.Y += random.NextDouble() * 15; }
                s.AddSegment(1,2); s.AddSegment(3,4); s.AddSegment(2,3);
                switch (kind)
                {
                    case ConstraintKind.Fixed: case ConstraintKind.Horizontal: case ConstraintKind.Vertical: s.AddConstraint(kind,1,0,0); break;
                    case ConstraintKind.PointOnLine: s.AddConstraint(kind,5,1,0); break;
                    case ConstraintKind.Coincident: s.AddConstraint(kind,1,5,0); break;
                    case ConstraintKind.Distance: s.AddConstraint(kind,1,5,63); break;
                    case ConstraintKind.Angle: s.AddConstraint(kind,1,2,61); break;
                    default: s.AddConstraint(kind,1,2,0); break;
                }
                double[] x = Equations.Coordinates(s); EquationSystem system = Equations.Build(s,x,null);
                double[][] j = new double[system.Residual.Length][];
                for (int row = 0; row < j.Length; row++) { j[row] = new double[x.Length]; for (int k = 0; k < x.Length; k++) j[row][k] = system.Jacobian[row,k]; }
                fixtures.Add(new Fixture { Sketch = s, X = x, Residual = system.Residual, Jacobian = j });
            }
        }
        using (FileStream stream = File.Create(args[0])) new DataContractJsonSerializer(typeof(List<Fixture>)).WriteObject(stream, fixtures);
        Console.WriteLine("Exported " + fixtures.Count + " C# equation fixtures.");
    }
}
