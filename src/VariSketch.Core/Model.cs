using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace VariSketch.Core
{
    [DataContract]
    public enum ConstraintKind
    {
        [EnumMember] Coincident,
        [EnumMember] Distance,
        [EnumMember] Parallel,
        [EnumMember] Perpendicular,
        [EnumMember] Vertical,
        [EnumMember] Horizontal,
        [EnumMember] Angle,
        [EnumMember] PointOnLine,
        [EnumMember] Fixed
    }

    [DataContract]
    public sealed class SketchPoint
    {
        [DataMember] public int Id { get; set; }
        [DataMember] public double X { get; set; }
        [DataMember] public double Y { get; set; }
        public SketchPoint Copy() { return new SketchPoint { Id = Id, X = X, Y = Y }; }
        public override string ToString() { return "P" + Id; }
    }

    [DataContract]
    public sealed class Segment
    {
        [DataMember] public int Id { get; set; }
        [DataMember] public int A { get; set; }
        [DataMember] public int B { get; set; }
        public Segment Copy() { return new Segment { Id = Id, A = A, B = B }; }
        public override string ToString() { return "L" + Id + " · P" + A + " → P" + B; }
    }

    [DataContract]
    public sealed class Constraint
    {
        [DataMember] public int Id { get; set; }
        [DataMember] public ConstraintKind Kind { get; set; }
        // A/B are point IDs or segment IDs according to Kind. PointOnLine: A=point, B=segment.
        [DataMember] public int A { get; set; }
        [DataMember] public int B { get; set; }
        [DataMember] public double Value { get; set; }
        [DataMember] public double X { get; set; }
        [DataMember] public double Y { get; set; }
        public Constraint Copy() { return (Constraint)MemberwiseClone(); }
        public string Name { get { return Names[(int)Kind]; } }
        public static readonly string[] Names = { "Совпадение точек", "Расстояние", "Параллельность", "Перпендикулярность", "Вертикальность", "Горизонтальность", "Угол", "Точка на прямой", "Фиксация точки" };
        public string Description
        {
            get
            {
                string refs;
                switch (Kind)
                {
                    case ConstraintKind.Fixed: refs = "P" + A; break;
                    case ConstraintKind.Horizontal:
                    case ConstraintKind.Vertical: refs = "L" + A; break;
                    case ConstraintKind.Coincident:
                    case ConstraintKind.Distance: refs = "P" + A + ", P" + B; break;
                    case ConstraintKind.PointOnLine: refs = "P" + A + ", L" + B; break;
                    default: refs = "L" + A + ", L" + B; break;
                }
                return "C" + Id + "  " + Name + " · " + refs +
                    (Kind == ConstraintKind.Distance ? " = " + Value.ToString("0.###") + " мм" : Kind == ConstraintKind.Angle ? " = " + Value.ToString("0.###") + "°" : "");
            }
        }
        public override string ToString() { return Description; }
    }

    [DataContract]
    public sealed class Sketch
    {
        public const int MaxPoints = 200;
        [DataMember] public int Version { get; set; }
        [DataMember] public string Name { get; set; }
        [DataMember] public List<SketchPoint> Points { get; set; }
        [DataMember] public List<Segment> Segments { get; set; }
        [DataMember] public List<Constraint> Constraints { get; set; }
        [DataMember] public int NextPoint { get; set; }
        [DataMember] public int NextSegment { get; set; }
        [DataMember] public int NextConstraint { get; set; }
        public Sketch()
        {
            Version = 1; Name = "Новый эскиз";
            Points = new List<SketchPoint>(); Segments = new List<Segment>(); Constraints = new List<Constraint>();
            NextPoint = NextSegment = NextConstraint = 1;
        }
        public SketchPoint Point(int id) { return Points.First(p => p.Id == id); }
        public Segment Line(int id) { return Segments.First(s => s.Id == id); }
        public SketchPoint AddPoint(double x, double y)
        {
            if (Points.Count >= MaxPoints) throw new InvalidOperationException("Лимит учебного решателя: 200 точек.");
            SketchPoint p = new SketchPoint { Id = NextPoint++, X = x, Y = y }; Points.Add(p); return p;
        }
        public Segment AddSegment(int a, int b)
        {
            Segment s = new Segment { Id = NextSegment++, A = a, B = b }; Segments.Add(s); return s;
        }
        public Constraint AddConstraint(ConstraintKind kind, int a, int b, double value)
        {
            Constraint c = new Constraint { Id = NextConstraint++, Kind = kind, A = a, B = b, Value = value };
            if (kind == ConstraintKind.Fixed) { c.X = Point(a).X; c.Y = Point(a).Y; }
            Constraints.Add(c); return c;
        }
        public Sketch Copy()
        {
            return new Sketch { Version = Version, Name = Name, NextPoint = NextPoint, NextSegment = NextSegment, NextConstraint = NextConstraint,
                Points = Points.Select(p => p.Copy()).ToList(), Segments = Segments.Select(s => s.Copy()).ToList(), Constraints = Constraints.Select(c => c.Copy()).ToList() };
        }
        public static bool UsesPoint(Constraint c, int id)
        {
            return (c.Kind == ConstraintKind.Fixed || c.Kind == ConstraintKind.PointOnLine) ? c.A == id :
                (c.Kind == ConstraintKind.Coincident || c.Kind == ConstraintKind.Distance) && (c.A == id || c.B == id);
        }
        public static bool UsesSegment(Constraint c, int id)
        {
            if (c.Kind == ConstraintKind.PointOnLine) return c.B == id;
            if (c.Kind == ConstraintKind.Horizontal || c.Kind == ConstraintKind.Vertical) return c.A == id;
            return (c.Kind == ConstraintKind.Parallel || c.Kind == ConstraintKind.Perpendicular || c.Kind == ConstraintKind.Angle) && (c.A == id || c.B == id);
        }
        public void DeleteSegment(int id)
        {
            Segments.RemoveAll(s => s.Id == id); Constraints.RemoveAll(c => UsesSegment(c, id));
        }
        public void DeletePoint(int id)
        {
            foreach (int sid in Segments.Where(s => s.A == id || s.B == id).Select(s => s.Id).ToArray()) DeleteSegment(sid);
            Constraints.RemoveAll(c => UsesPoint(c, id)); Points.RemoveAll(p => p.Id == id);
        }
        public static bool Finite(double x) { return !Double.IsNaN(x) && !Double.IsInfinity(x); }
        public void Validate(bool geometry)
        {
            if (Version != 1) throw new InvalidDataException("Неподдерживаемая версия эскиза.");
            if (Points == null || Segments == null || Constraints == null || Points.Count > MaxPoints || Segments.Count > 600 || Constraints.Count > 600)
                throw new InvalidDataException("Неверный размер модели (до 200 точек, 600 отрезков и 600 ограничений).");
            if (Name == null || Name.Length > 200) throw new InvalidDataException("Неверное имя эскиза.");
            if (Points.Any(p => p == null) || Segments.Any(s => s == null) || Constraints.Any(c => c == null)) throw new InvalidDataException("Пустой объект в модели.");
            HashSet<int> ps = new HashSet<int>(Points.Select(p => p.Id)), ls = new HashSet<int>(Segments.Select(s => s.Id));
            if (ps.Count != Points.Count || ls.Count != Segments.Count || Constraints.Select(c => c.Id).Distinct().Count() != Constraints.Count ||
                Points.Any(p => p.Id <= 0) || Segments.Any(s => s.Id <= 0) || Constraints.Any(c => c.Id <= 0)) throw new InvalidDataException("Повторяющийся или неверный идентификатор.");
            if (Points.Any(p => !Finite(p.X) || !Finite(p.Y) || Math.Abs(p.X) > 1e6 || Math.Abs(p.Y) > 1e6)) throw new InvalidDataException("Координаты должны быть конечными, в пределах ±1 000 000 мм.");
            foreach (Segment s in Segments)
            {
                if (!ps.Contains(s.A) || !ps.Contains(s.B) || s.A == s.B) throw new InvalidDataException("Отрезок должен соединять две разные существующие точки.");
                if (geometry && Length(s) < 1e-5) throw new InvalidDataException("Отрезок L" + s.Id + " вырожден: длина меньше 0,00001 мм.");
            }
            foreach (Constraint c in Constraints)
            {
                if (!Enum.IsDefined(typeof(ConstraintKind), c.Kind) || !Finite(c.Value) || !Finite(c.X) || !Finite(c.Y)) throw new InvalidDataException("Неверные параметры ограничения.");
                switch (c.Kind)
                {
                    case ConstraintKind.Coincident:
                    case ConstraintKind.Distance:
                        if (!ps.Contains(c.A) || !ps.Contains(c.B) || c.A == c.B) throw new InvalidDataException("Выберите две разные точки."); break;
                    case ConstraintKind.Fixed:
                        if (!ps.Contains(c.A) || Math.Abs(c.X) > 1e6 || Math.Abs(c.Y) > 1e6) throw new InvalidDataException("Неверная фиксация точки."); break;
                    case ConstraintKind.Horizontal:
                    case ConstraintKind.Vertical:
                        if (!ls.Contains(c.A)) throw new InvalidDataException("Выберите отрезок."); break;
                    case ConstraintKind.PointOnLine:
                        if (!ps.Contains(c.A) || !ls.Contains(c.B)) throw new InvalidDataException("Выберите точку и отрезок."); break;
                    default:
                        if (!ls.Contains(c.A) || !ls.Contains(c.B) || c.A == c.B) throw new InvalidDataException("Выберите два разных отрезка."); break;
                }
                if (c.Kind == ConstraintKind.Distance && (c.Value < 0 || c.Value > 1e6)) throw new InvalidDataException("Расстояние: от 0 до 1 000 000 мм.");
                if (c.Kind == ConstraintKind.Angle && (c.Value < 0 || c.Value > 180)) throw new InvalidDataException("Угол: от 0 до 180°.");
            }
            int pmax = Points.Count == 0 ? 0 : Points.Max(p => p.Id), lmax = Segments.Count == 0 ? 0 : Segments.Max(s => s.Id), cmax = Constraints.Count == 0 ? 0 : Constraints.Max(c => c.Id);
            if (pmax >= Int32.MaxValue - 1 || lmax >= Int32.MaxValue - 1 || cmax >= Int32.MaxValue - 1) throw new InvalidDataException("Слишком большой идентификатор.");
            NextPoint = Math.Max(pmax + 1, Math.Min(Math.Max(NextPoint, 1), Int32.MaxValue - 1));
            NextSegment = Math.Max(lmax + 1, Math.Min(Math.Max(NextSegment, 1), Int32.MaxValue - 1));
            NextConstraint = Math.Max(cmax + 1, Math.Min(Math.Max(NextConstraint, 1), Int32.MaxValue - 1));
        }
        public double Length(Segment s)
        {
            SketchPoint a = Point(s.A), b = Point(s.B); return Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
        }
    }

    public static class SketchFile
    {
        public static void Save(Sketch sketch, string path)
        {
            sketch.Validate(true);
            string full = Path.GetFullPath(path), temp = full + ".tmp";
            try
            {
                using (FileStream stream = File.Create(temp)) new DataContractJsonSerializer(typeof(Sketch)).WriteObject(stream, sketch);
                if (File.Exists(full)) File.Replace(temp, full, null); else File.Move(temp, full);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        public static Sketch Load(string path)
        {
            if (new FileInfo(path).Length > 5 * 1024 * 1024) throw new InvalidDataException("Файл эскиза превышает 5 МБ.");
            Sketch sketch;
            using (FileStream stream = File.OpenRead(path)) sketch = (Sketch)new DataContractJsonSerializer(typeof(Sketch)).ReadObject(stream);
            if (sketch == null) throw new InvalidDataException("Пустой файл.");
            sketch.Validate(true); return sketch;
        }
    }
}
