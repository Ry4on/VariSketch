import Foundation

enum SketchError: LocalizedError {
    case invalid(String)
    var errorDescription: String? { if case let .invalid(message) = self { return message }; return nil }
}

enum ConstraintKind: Int, Codable, CaseIterable {
    case coincident, distance, parallel, perpendicular, vertical, horizontal, angle, pointOnLine, fixed
    var title: String {
        ["Совпадение точек", "Расстояние", "Параллельность", "Перпендикулярность", "Вертикальность",
         "Горизонтальность", "Угол", "Точка на прямой", "Фиксация точки"][rawValue]
    }
    var firstIsPoint: Bool { [.coincident, .distance, .pointOnLine, .fixed].contains(self) }
    var secondIsPoint: Bool { self == .coincident || self == .distance }
    var hasSecond: Bool { ![.fixed, .vertical, .horizontal].contains(self) }
    var hasValue: Bool { self == .distance || self == .angle }
}

struct SketchPoint: Codable {
    var id: Int; var x: Double; var y: Double
    enum CodingKeys: String, CodingKey { case id = "Id", x = "X", y = "Y" }
}
struct Segment: Codable {
    var id: Int; var a: Int; var b: Int
    enum CodingKeys: String, CodingKey { case id = "Id", a = "A", b = "B" }
    var title: String { "L\(id) · P\(a) → P\(b)" }
}
struct Constraint: Codable {
    var id: Int; var kind: ConstraintKind; var a: Int; var b = 0
    var value = 0.0; var x = 0.0; var y = 0.0
    enum CodingKeys: String, CodingKey {
        case id = "Id", kind = "Kind", a = "A", b = "B", value = "Value", x = "X", y = "Y"
    }
    var title: String {
        let refs: String
        switch kind {
        case .fixed: refs = "P\(a)"
        case .vertical, .horizontal: refs = "L\(a)"
        case .coincident, .distance: refs = "P\(a), P\(b)"
        case .pointOnLine: refs = "P\(a), L\(b)"
        default: refs = "L\(a), L\(b)"
        }
        let size = kind.hasValue ? " = \(format(value))\(kind == .angle ? "°" : " мм")" : ""
        return "C\(id)  \(kind.title) · \(refs)\(size)"
    }
    func usesPoint(_ id: Int) -> Bool {
        if kind == .fixed || kind == .pointOnLine { return a == id }
        return (kind == .distance || kind == .coincident) && (a == id || b == id)
    }
    func usesLine(_ id: Int) -> Bool {
        if kind == .pointOnLine { return b == id }
        if kind == .vertical || kind == .horizontal { return a == id }
        return [.parallel, .perpendicular, .angle].contains(kind) && (a == id || b == id)
    }
}

func format(_ value: Double) -> String {
    let value = abs(value) < 0.0000005 ? 0 : value
    var text = String(format: "%.6f", locale: Locale(identifier: "en_US_POSIX"), value)
    while text.contains(".") && text.hasSuffix("0") { text.removeLast() }
    if text.hasSuffix(".") { text.removeLast() }
    return text
}
func number(_ text: String) throws -> Double {
    guard let value = Double(text.trimmingCharacters(in: .whitespacesAndNewlines).replacingOccurrences(of: ",", with: ".")), value.isFinite else {
        throw SketchError.invalid("Введите конечное числовое значение.")
    }
    return value
}

struct Sketch: Codable {
    var version = 1; var name = "Новый эскиз"
    var points = [SketchPoint](); var segments = [Segment](); var constraints = [Constraint]()
    var nextPoint = 1; var nextSegment = 1; var nextConstraint = 1
    enum CodingKeys: String, CodingKey {
        case version = "Version", name = "Name", points = "Points", segments = "Segments", constraints = "Constraints"
        case nextPoint = "NextPoint", nextSegment = "NextSegment", nextConstraint = "NextConstraint"
    }
    func point(_ id: Int) -> SketchPoint { points.first { $0.id == id }! }
    func line(_ id: Int) -> Segment { segments.first { $0.id == id }! }
    func length(_ line: Segment) -> Double {
        let a = point(line.a), b = point(line.b); return hypot(b.x - a.x, b.y - a.y)
    }
    @discardableResult mutating func addPoint(_ x: Double, _ y: Double) throws -> Int {
        guard points.count < 200 else { throw SketchError.invalid("Лимит учебного решателя: 200 точек.") }
        let id = nextPoint; nextPoint += 1; points.append(SketchPoint(id: id, x: x, y: y)); return id
    }
    @discardableResult mutating func addLine(_ a: Int, _ b: Int) -> Int {
        let id = nextSegment; nextSegment += 1; segments.append(Segment(id: id, a: a, b: b)); return id
    }
    @discardableResult mutating func addConstraint(_ kind: ConstraintKind, _ a: Int, _ b: Int = 0, _ value: Double = 0) -> Int {
        let id = nextConstraint; nextConstraint += 1
        var c = Constraint(id: id, kind: kind, a: a, b: b, value: value)
        if kind == .fixed { c.x = point(a).x; c.y = point(a).y }
        constraints.append(c); return id
    }
    mutating func deleteLine(_ id: Int) {
        segments.removeAll { $0.id == id }; constraints.removeAll { $0.usesLine(id) }
    }
    mutating func deletePoint(_ id: Int) {
        for line in segments.filter({ $0.a == id || $0.b == id }) { deleteLine(line.id) }
        constraints.removeAll { $0.usesPoint(id) }; points.removeAll { $0.id == id }
    }
    mutating func validate(geometry: Bool = true) throws {
        guard version == 1, name.count <= 200 else { throw SketchError.invalid("Неподдерживаемая версия или имя эскиза.") }
        guard points.count <= 200, segments.count <= 600, constraints.count <= 600 else { throw SketchError.invalid("Лимит: 200 точек, 600 отрезков и 600 ограничений.") }
        let ps = Set(points.map(\.id)), ls = Set(segments.map(\.id)), cs = Set(constraints.map(\.id))
        let allIDs = Array(ps) + Array(ls) + Array(cs)
        guard ps.count == points.count, ls.count == segments.count, cs.count == constraints.count,
              allIDs.allSatisfy({ $0 > 0 && $0 < Int(Int32.max) - 1 }) else { throw SketchError.invalid("Повторяющийся или неверный идентификатор.") }
        guard points.allSatisfy({ $0.x.isFinite && $0.y.isFinite && abs($0.x) <= 1e6 && abs($0.y) <= 1e6 }) else {
            throw SketchError.invalid("Координаты должны быть конечными, в пределах ±1 000 000 мм.")
        }
        for line in segments {
            guard ps.contains(line.a), ps.contains(line.b), line.a != line.b else { throw SketchError.invalid("У отрезка должны быть две разные существующие точки.") }
            if geometry && length(line) < 1e-5 { throw SketchError.invalid("Отрезок L\(line.id) вырожден: длина меньше 0,00001 мм.") }
        }
        for c in constraints {
            guard c.value.isFinite, c.x.isFinite, c.y.isFinite else { throw SketchError.invalid("Неверные параметры ограничения.") }
            let valid: Bool
            switch c.kind {
            case .coincident, .distance: valid = ps.contains(c.a) && ps.contains(c.b) && c.a != c.b
            case .fixed: valid = ps.contains(c.a) && abs(c.x) <= 1e6 && abs(c.y) <= 1e6
            case .vertical, .horizontal: valid = ls.contains(c.a)
            case .pointOnLine: valid = ps.contains(c.a) && ls.contains(c.b)
            default: valid = ls.contains(c.a) && ls.contains(c.b) && c.a != c.b
            }
            guard valid else { throw SketchError.invalid("Проверьте объекты ограничения C\(c.id).") }
            if c.kind == .distance && (c.value < 0 || c.value > 1e6) { throw SketchError.invalid("Расстояние: от 0 до 1 000 000 мм.") }
            if c.kind == .angle && (c.value < 0 || c.value > 180) { throw SketchError.invalid("Угол: от 0 до 180°.") }
        }
        nextPoint = max((ps.max() ?? 0) + 1, min(max(nextPoint, 1), Int(Int32.max) - 1))
        nextSegment = max((ls.max() ?? 0) + 1, min(max(nextSegment, 1), Int(Int32.max) - 1))
        nextConstraint = max((cs.max() ?? 0) + 1, min(max(nextConstraint, 1), Int(Int32.max) - 1))
    }
    static func load(_ url: URL) throws -> Sketch {
        let data = try Data(contentsOf: url)
        guard data.count <= 5 * 1024 * 1024 else { throw SketchError.invalid("Размер файла превышает 5 МБ.") }
        var sketch = try JSONDecoder().decode(Sketch.self, from: data); try sketch.validate(); return sketch
    }
    func save(_ url: URL) throws {
        var checked = self; try checked.validate()
        let encoder = JSONEncoder(); encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        try encoder.encode(checked).write(to: url, options: .atomic)
    }
    static func rectangle() -> Sketch {
        var s = Sketch(); s.name = "Параметрическая рамка"
        for (x, y) in [(0.0, 0.0), (120, 0), (120, 80), (0, 80), (60, 80)] { try! s.addPoint(x, y) }
        for (a, b) in [(1, 2), (2, 3), (3, 4), (4, 1)] { s.addLine(a, b) }
        s.addConstraint(.fixed, 1); s.addConstraint(.horizontal, 1); s.addConstraint(.vertical, 2)
        s.addConstraint(.horizontal, 3); s.addConstraint(.vertical, 4)
        s.addConstraint(.distance, 1, 2, 120); s.addConstraint(.distance, 2, 3, 80); s.addConstraint(.pointOnLine, 5, 3)
        return s
    }
}
