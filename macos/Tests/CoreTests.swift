import Foundation

private struct Fixture: Decodable {
    let sketch: Sketch; let x: [Double]; let residual: [Double]; let jacobian: [[Double]]
    enum CodingKeys: String, CodingKey { case sketch = "Sketch", x = "X", residual = "Residual", jacobian = "Jacobian" }
}
private struct RandomValues {
    var state: UInt64 = 2026
    mutating func next() -> Double { state = state &* 6364136223846793005 &+ 1442695040888963407; return Double(state >> 11) / 9007199254740992.0 }
}
private func check(_ condition: @autoclosure () -> Bool, _ message: String) throws { if !condition() { throw SketchError.invalid(message) } }
private func near(_ a: Double, _ b: Double, _ tolerance: Double = 1e-5, _ message: String = "Values differ") throws {
    try check(abs(a - b) <= tolerance, "\(message): \(a) vs \(b)")
}
private func base() -> Sketch {
    var s = Sketch()
    for (x, y) in [(-20.0, 11.0), (75, 34), (13, 100), (82, 149), (40, 60)] { try! s.addPoint(x, y) }
    s.addLine(1, 2); s.addLine(3, 4); s.addLine(2, 3); return s
}
private func add(_ s: inout Sketch, _ kind: ConstraintKind) {
    switch kind {
    case .fixed, .horizontal, .vertical: s.addConstraint(kind, 1)
    case .pointOnLine: s.addConstraint(kind, 5, 1)
    case .coincident: s.addConstraint(kind, 1, 5)
    case .distance: s.addConstraint(kind, 1, 5, 63)
    case .angle: s.addConstraint(kind, 1, 2, 61)
    default: s.addConstraint(kind, 1, 2)
    }
}
private func solve(_ s: inout Sketch) throws {
    let result = try Solver.solve(&s); try check(result.success, result.message); try check(result.maxError <= Solver.tolerance, "Residual too high"); try s.validate()
}
private func gradient(_ s: Sketch) throws {
    var x = Equations.coordinates(s); let system = try Equations.build(s, x)
    for j in x.indices {
        let value = x[j], h = 1e-5; x[j] = value + h; let plus = try Equations.build(s, x).residual
        x[j] = value - h; let minus = try Equations.build(s, x).residual; x[j] = value
        for i in plus.indices { try near((plus[i] - minus[i]) / (2 * h), system.jacobian[i][j], 2e-6 * max(1, abs(system.jacobian[i][j])), "Jacobian") }
    }
}
private func angle(_ s: Sketch) -> Double {
    let a = s.point(1), b = s.point(2), c = s.point(3), d = s.point(4)
    return abs(Equations.wrap(atan2(d.y - c.y, d.x - c.x) - atan2(b.y - a.y, b.x - a.x))) * 180 / .pi
}

@main struct CoreTests {
    static func main() {
        var passed = 0, failed = 0
        func run(_ name: String, _ block: () throws -> Void) {
            do { try block(); passed += 1; print("PASS  \(name)") }
            catch { failed += 1; print("FAIL  \(name): \(error.localizedDescription)") }
        }
        let root = URL(fileURLWithPath: CommandLine.arguments.count > 1 ? CommandLine.arguments[1] : ".")
        run("C# / Swift analytical equations parity (180 fixtures)") {
            let fixtures = try JSONDecoder().decode([Fixture].self, from: Data(contentsOf: root.appendingPathComponent("macos/Tests/csharp-fixtures.json")))
            try check(fixtures.count == 180, "Wrong fixture count")
            for fixture in fixtures {
                let result = try Equations.build(fixture.sketch, fixture.x)
                try check(result.residual.count == fixture.residual.count, "Wrong row count")
                for i in result.residual.indices {
                    try near(result.residual[i], fixture.residual[i], 1e-9 * max(1, abs(fixture.residual[i])), "C# residual")
                    for j in fixture.x.indices { try near(result.jacobian[i][j], fixture.jacobian[i][j], 1e-9 * max(1, abs(fixture.jacobian[i][j])), "C# derivative") }
                }
            }
        }
        for kind in ConstraintKind.allCases {
            run("Analytical Jacobian: \(kind) / 20 geometries") {
                var random = RandomValues()
                for _ in 0..<20 {
                    var s = base(); for i in s.points.indices { s.points[i].x += random.next() * 15; s.points[i].y += random.next() * 15 }; add(&s, kind); try gradient(s)
                }
            }
            run("Solve: \(kind)") {
                var s = base(); add(&s, kind); if kind == .fixed { s.points[0].x += 27 }; try solve(&s)
            }
        }
        run("Shared endpoints and self-incidence") {
            var s = base(); s.addConstraint(.angle, 1, 3, 76); s.addConstraint(.pointOnLine, 2, 1); try gradient(s); try solve(&s)
        }
        run("Dimensions, fixed origin and remaining freedom") {
            var s = Sketch.rectangle(); s.constraints[5].value = 175; try solve(&s)
            try near(s.point(2).x, 175); try near(s.point(3).y, 80); try near(s.point(1).x, 0, 1e-6)
            let result = try Solver.inspect(s); try check(result.freedom == 1, "One freedom must remain")
        }
        run("Constrained drag and whole-drag undo/redo") {
            let d = SketchDocument(); try d.replace(.rectangle()); let before = d.sketch
            try d.previewMove(5, 90, 80); try d.previewMove(5, 140, 80); d.commitMove(before); try near(d.sketch.point(5).x, 140)
            d.undoAction(); try near(d.sketch.point(5).x, 60); d.redoAction(); try near(d.sketch.point(5).x, 140)
        }
        run("Fixed point rejects movement without damage") {
            let d = SketchDocument(); try d.replace(.rectangle()); var rejected = false
            do { try d.previewMove(1, 25, 30) } catch { rejected = true }
            try check(rejected, "Fixed point moved"); try near(d.sketch.point(1).x, 0, 0); try check(!d.canUndo, "History changed")
        }
        run("Conflicting distances roll back") {
            let d = SketchDocument(); try d.replace(.rectangle()); var rejected = false
            do { try d.edit { $0.addConstraint(.distance, 1, 2, 150) } } catch { rejected = true }
            try check(rejected && d.sketch.constraints.count == 8, "Conflict was accepted"); try near(d.sketch.point(2).x, 120, 0)
        }
        run("Removing constraints restores freedom and history") {
            let d = SketchDocument(); try d.replace(.rectangle()); let before = d.result.freedom
            try d.edit { $0.constraints.removeAll { $0.kind == .distance && $0.a == 1 } }
            try check(d.result.freedom == before + 1, "DOF after removal"); d.undoAction(); try check(d.result.freedom == before, "DOF after undo")
            d.redoAction(); try check(d.result.freedom == before + 1, "DOF after redo")
        }
        run("Rank and dependent equations") {
            var s = base(); add(&s, .horizontal); add(&s, .horizontal); try solve(&s); let r = try Solver.inspect(s)
            try check(r.rank == 1 && r.redundant == 1 && r.freedom == 9, "Rank/DOF")
        }
        run("Cascade deletion and endpoint preservation") {
            var s = Sketch.rectangle(); s.deletePoint(1); try solve(&s)
            try check(s.points.count == 4 && s.segments.count == 2, "Cascade counts")
            try check(!s.constraints.contains { $0.usesPoint(1) || $0.usesLine(1) || $0.usesLine(4) }, "Dangling reference")
            s = .rectangle(); s.deleteLine(3); try solve(&s); try check(s.points.count == 5 && s.segments.count == 3, "Endpoint preservation")
        }
        run("Zero distance and positive distance at coincident start") {
            var s = Sketch(); try s.addPoint(0, 0); try s.addPoint(0, 0); s.addConstraint(.fixed, 1); s.addConstraint(.distance, 1, 2, 50)
            try solve(&s); try near(s.point(2).x, 50); s.constraints[1].value = 0; try solve(&s); try near(s.point(2).x, 0, 1e-6)
        }
        run("Angle boundaries, negative directions and collinear starts") {
            for target in [0.0, 30, 90, 135, 180] {
                for y in [-30.0, 0, 30] {
                    var s = Sketch(); try s.addPoint(0, 0); try s.addPoint(100, 0); try s.addPoint(0, 60); try s.addPoint(100, 60 + y)
                    s.addLine(1, 2); s.addLine(3, 4); s.addConstraint(.fixed, 1); s.addConstraint(.fixed, 2)
                    s.addConstraint(.distance, 3, 4, 100); s.addConstraint(.angle, 1, 2, target); try solve(&s); try near(angle(s), target)
                }
            }
        }
        run("Small and large distance scaling") {
            for distance in [0.0001, 0.01, 1, 1000, 100000] {
                var s = Sketch(); try s.addPoint(0, 0); try s.addPoint(distance * 1.3, distance * 0.2); s.addConstraint(.fixed, 1); s.addConstraint(.distance, 1, 2, distance); try solve(&s)
                let a = s.point(1), b = s.point(2); try near(hypot(b.x - a.x, b.y - a.y), distance, 2e-7)
            }
        }
        run("Parallel from perpendicular start") {
            var s = Sketch(); for (x, y) in [(0.0, 0.0), (100, 0), (150, 0), (150, 100)] { try s.addPoint(x, y) }
            s.addLine(1, 2); s.addLine(3, 4); s.addConstraint(.parallel, 1, 2); try solve(&s); try near(sin(angle(s) * .pi / 180), 0, 1e-6)
        }
        run("Degenerate primitive insertion is atomic") {
            let d = SketchDocument(); var rejected = false
            do { try d.edit { try $0.addPoint(0, 0); try $0.addPoint(0, 0); $0.addLine(1, 2) } } catch { rejected = true }
            try check(rejected && d.sketch.points.isEmpty, "Degenerate edit accepted")
        }
        run("Windows JSON examples, atomic save/load and malformed file") {
            let temp = FileManager.default.temporaryDirectory.appendingPathComponent("varisketch-\(UUID().uuidString).vsketch")
            defer { try? FileManager.default.removeItem(at: temp) }
            for name in ["Rectangle", "Angle"] { var s = try Sketch.load(root.appendingPathComponent("examples/\(name).vsketch")); try solve(&s); try s.save(temp); let loaded = try Sketch.load(temp); try check(loaded.constraints.count == s.constraints.count, "Roundtrip failed") }
            try Data("{broken}".utf8).write(to: temp); var rejected = false; do { _ = try Sketch.load(temp) } catch { rejected = true }; try check(rejected, "Malformed JSON accepted")
        }
        run("Invalid coordinates, references, identifiers and dimensions") {
            let changes: [(inout Sketch) -> Void] = [ { $0.points[0].x = .nan }, { $0.segments[0].a = 999 }, { $0.points[1].id = $0.points[0].id }, { $0.addConstraint(.distance, 1, 2, -1) }, { $0.addConstraint(.angle, 1, 2, 200) } ]
            for change in changes { var s = base(); change(&s); var rejected = false; do { try s.validate() } catch { rejected = true }; try check(rejected, "Invalid model accepted") }
        }
        run("30 perturbed rectangle starts") {
            var random = RandomValues()
            for _ in 0..<30 {
                var s = Sketch.rectangle(); for i in s.points.indices { s.points[i].x += (random.next() - 0.5) * 25; s.points[i].y += (random.next() - 0.5) * 25 }
                try solve(&s); try near(s.point(2).x, 120)
            }
        }
        print("\n\(passed) passed; \(failed) failed."); exit(failed == 0 ? 0 : 1)
    }
}
