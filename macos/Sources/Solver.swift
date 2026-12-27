import Foundation

struct SolveResult {
    var success: Bool; var iterations: Int; var rank: Int; var variables: Int; var equations: Int
    var maxError: Double; var milliseconds: Double; var message: String
    var freedom: Int { max(0, variables - rank) }
    var redundant: Int { max(0, equations - rank) }
}
enum Solver {
    static let tolerance = 1e-7
    static let maxIterations = 100

    static func linearStep(_ system: EquationSystem, _ damping: Double) -> [Double]? {
        let n = system.variables, m = system.residual.count
        var a = [[Double]](repeating: [Double](repeating: 0, count: n), count: n), b = [Double](repeating: 0, count: n)
        for i in 0..<m {
            for j in 0..<n {
                let v = system.jacobian[i][j]; if v == 0 { continue }
                b[j] -= v * system.residual[i]
                for k in 0...j { a[j][k] += v * system.jacobian[i][k] }
            }
        }
        for i in 0..<n { a[i][i] += damping }
        for i in 0..<n {
            for j in 0...i {
                var v = a[i][j]
                for k in 0..<j { v -= a[i][k] * a[j][k] }
                if i == j { guard v > 0 && v.isFinite else { return nil }; a[i][j] = sqrt(v) }
                else { a[i][j] = v / a[j][j] }
            }
        }
        var y = [Double](repeating: 0, count: n), step = y
        for i in 0..<n { var v = b[i]; for k in 0..<i { v -= a[i][k] * y[k] }; y[i] = v / a[i][i] }
        for i in stride(from: n - 1, through: 0, by: -1) {
            var v = y[i]; if i + 1 < n { for k in (i + 1)..<n { v -= a[k][i] * step[k] } }; step[i] = v / a[i][i]
        }
        return step
    }
    static func numericalRank(_ matrix: [[Double]]) -> Int {
        let m = matrix.count, n = matrix.first?.count ?? 0; var a = matrix; var rank = 0
        for i in 0..<m {
            let norm = sqrt(a[i].reduce(0) { $0 + $1 * $1 })
            if norm > 0 { for j in 0..<n { a[i][j] /= norm } }
        }
        while rank < min(m, n) {
            var pi = rank, pj = rank; var largest = 0.0
            for i in rank..<m { for j in rank..<n { if abs(a[i][j]) > largest { largest = abs(a[i][j]); pi = i; pj = j } } }
            if largest < 1e-8 { break }
            a.swapAt(rank, pi)
            for i in 0..<m { a[i].swapAt(rank, pj) }
            if rank + 1 < m {
                for i in (rank + 1)..<m {
                    let factor = a[i][rank] / a[rank][rank]
                    if rank + 1 < n { for j in (rank + 1)..<n { a[i][j] -= factor * a[rank][j] } }
                    a[i][rank] = 0
                }
            }
            rank += 1
        }
        return rank
    }
    static func describe(_ system: EquationSystem, success: Bool, iterations: Int = 0, ms: Double = 0, message: String? = nil) -> SolveResult {
        SolveResult(success: success, iterations: iterations, rank: numericalRank(system.jacobian), variables: system.variables,
                    equations: system.residual.count, maxError: system.maxError, milliseconds: ms,
                    message: message ?? (success ? "Ограничения согласованы" : "Решение не найдено: возможен конфликт, вырождение или локальный минимум."))
    }
    static func inspect(_ s: Sketch) throws -> SolveResult {
        let system = try Equations.build(s, Equations.coordinates(s)); return describe(system, success: system.maxError <= tolerance)
    }
    static func solve(_ sketch: inout Sketch, extra: [Constraint] = []) throws -> SolveResult {
        let start = Date(); try sketch.validate(geometry: false)
        let original = Equations.coordinates(sketch); var x = original
        let idx = Dictionary(uniqueKeysWithValues: sketch.points.enumerated().map { ($0.element.id, 2 * $0.offset) })
        for c in sketch.constraints where c.kind == .distance && c.value > 0 {
            let a = idx[c.a]!, b = idx[c.b]!
            if abs(x[a] - x[b]) + abs(x[a + 1] - x[b + 1]) < 1e-10 { x[b] += min(c.value * 0.1, 1) }
        }
        var system = try Equations.build(sketch, x, extra: extra), damping = 1e-4, iteration = 0
        while iteration < maxIterations && system.maxError > tolerance {
            var accepted = false
            for _ in 0..<14 {
                guard let step = linearStep(system, damping) else { damping *= 10; continue }
                let candidate = zip(x, step).map(+)
                if let next = try? Equations.build(sketch, candidate, extra: extra), next.cost.isFinite && next.cost < system.cost {
                    x = candidate; system = next; damping = max(1e-10, damping / 3); accepted = true; break
                }
                damping = min(1e14, damping * 10)
            }
            if !accepted { break }; iteration += 1
        }
        var success = system.maxError <= tolerance; var message: String?
        if success {
            Equations.setCoordinates(&sketch, x)
            do { try sketch.validate() } catch { success = false; message = error.localizedDescription }
        }
        if !success { Equations.setCoordinates(&sketch, original) }
        return describe(system, success: success, iterations: iteration, ms: Date().timeIntervalSince(start) * 1000, message: message)
    }
}

final class SketchDocument {
    private(set) var sketch = Sketch()
    private(set) var result: SolveResult
    private var undo = [Sketch](), redo = [Sketch]()
    var canUndo: Bool { !undo.isEmpty }; var canRedo: Bool { !redo.isEmpty }
    init() { result = try! Solver.inspect(Sketch()) }
    private func pushUndo(_ before: Sketch) { undo.append(before); if undo.count > 100 { undo.removeFirst() } }
    func replace(_ sketch: Sketch) throws {
        var candidate = sketch; let solved = try Solver.solve(&candidate)
        guard solved.success else { throw SketchError.invalid(solved.message) }
        self.sketch = candidate; result = solved; undo.removeAll(); redo.removeAll()
    }
    func edit(_ mutation: (inout Sketch) throws -> Void) throws {
        var candidate = sketch; try mutation(&candidate); let solved = try Solver.solve(&candidate)
        guard solved.success else { throw SketchError.invalid(solved.message) }
        pushUndo(sketch); sketch = candidate; result = solved; redo.removeAll()
    }
    func previewMove(_ id: Int, _ x: Double, _ y: Double) throws {
        var candidate = sketch
        let target = Constraint(id: -1, kind: .fixed, a: id, x: x, y: y)
        let solved = try Solver.solve(&candidate, extra: [target])
        guard solved.success else { throw SketchError.invalid(solved.message) }
        sketch = candidate; result = try Solver.inspect(sketch); result.iterations = solved.iterations; result.milliseconds = solved.milliseconds
    }
    func commitMove(_ before: Sketch) { pushUndo(before); redo.removeAll() }
    func cancelMove(_ before: Sketch) { sketch = before; result = try! Solver.inspect(sketch) }
    func undoAction() { guard let before = undo.popLast() else { return }; redo.append(sketch); sketch = before; result = try! Solver.inspect(sketch) }
    func redoAction() { guard let after = redo.popLast() else { return }; pushUndo(sketch); sketch = after; result = try! Solver.inspect(sketch) }
}
