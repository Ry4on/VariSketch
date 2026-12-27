import Foundation

struct EquationSystem {
    var residual = [Double](); var jacobian = [[Double]](); var owners = [Int](); var variables: Int
    var maxError: Double { residual.reduce(0) { max($0, abs($1)) } }
    var cost: Double { residual.reduce(0) { $0 + $1 * $1 } / 2 }
}

// Direct port of VariSketch.Core/Equations.cs. Every derivative is explicit and analytic.
enum Equations {
    static let angularScale = 50.0
    static func wrap(_ value: Double) -> Double {
        var angle = value
        while angle > .pi { angle -= 2 * .pi }
        while angle <= -.pi { angle += 2 * .pi }
        return angle
    }
    static func modPi(_ value: Double) -> Double {
        var angle = value
        while angle > .pi / 2 { angle -= .pi }
        while angle <= -.pi / 2 { angle += .pi }
        return angle
    }
    static func coordinates(_ s: Sketch) -> [Double] { s.points.flatMap { [$0.x, $0.y] } }
    static func setCoordinates(_ s: inout Sketch, _ x: [Double]) {
        for i in s.points.indices { s.points[i].x = x[2 * i]; s.points[i].y = x[2 * i + 1] }
    }
    static func build(_ s: Sketch, _ x: [Double], extra: [Constraint] = []) throws -> EquationSystem {
        let index = Dictionary(uniqueKeysWithValues: s.points.enumerated().map { ($0.element.id, 2 * $0.offset) })
        var system = EquationSystem(variables: x.count)
        func add(_ c: Constraint, _ f: Double, _ row: [Double]) {
            system.residual.append(f); system.jacobian.append(row); system.owners.append(c.id)
        }
        for c in s.constraints + extra {
            var j = [Double](repeating: 0, count: x.count)
            if c.kind == .fixed {
                let a = index[c.a]!; j[a] = 1; add(c, x[a] - c.x, j)
                j = [Double](repeating: 0, count: x.count); j[a + 1] = 1; add(c, x[a + 1] - c.y, j); continue
            }
            if c.kind == .coincident || c.kind == .distance {
                let a = index[c.a]!, b = index[c.b]!, dx = x[b] - x[a], dy = x[b + 1] - x[a + 1]
                if c.kind == .coincident || c.value == 0 {
                    j[a] = -1; j[b] = 1; add(c, dx, j)
                    j = [Double](repeating: 0, count: x.count); j[a + 1] = -1; j[b + 1] = 1; add(c, dy, j)
                } else {
                    let scale = c.value
                    j[a] = -dx / scale; j[a + 1] = -dy / scale; j[b] = dx / scale; j[b + 1] = dy / scale
                    add(c, (dx * dx + dy * dy - c.value * c.value) / (2 * scale), j)
                }
                continue
            }
            if c.kind == .pointOnLine {
                let line = s.line(c.b), a = index[line.a]!, b = index[line.b]!, p = index[c.a]!
                let ux = x[b] - x[a], uy = x[b + 1] - x[a + 1], wx = x[p] - x[a], wy = x[p + 1] - x[a + 1]
                let len = sqrt(ux * ux + uy * uy)
                guard len >= 1e-9 else { throw SketchError.invalid("Невозможно определить прямую по совпадающим точкам.") }
                let cross = ux * wy - uy * wx, inv = 1 / len, inv3 = inv * inv * inv
                let dux = wy * inv - cross * ux * inv3, duy = -wx * inv - cross * uy * inv3
                let dwx = -uy * inv, dwy = ux * inv
                j[b] += dux; j[b + 1] += duy; j[p] += dwx; j[p + 1] += dwy
                j[a] -= dux + dwx; j[a + 1] -= duy + dwy
                add(c, cross * inv, j); continue
            }
            let first = s.line(c.a), ia = index[first.a]!, ib = index[first.b]!
            if c.kind == .horizontal || c.kind == .vertical {
                let offset = c.kind == .horizontal ? 1 : 0
                j[ia + offset] = -1; j[ib + offset] = 1; add(c, x[ib + offset] - x[ia + offset], j); continue
            }
            let second = s.line(c.b), ic = index[second.a]!, id = index[second.b]!
            let u = x[ib] - x[ia], v = x[ib + 1] - x[ia + 1], w = x[id] - x[ic], z = x[id + 1] - x[ic + 1]
            let u2 = u * u + v * v, v2 = w * w + z * z
            guard u2 >= 1e-18 && v2 >= 1e-18 else { throw SketchError.invalid("Угол вырожденного отрезка не определён.") }
            let angle = wrap(atan2(z, w) - atan2(v, u)); var f: Double; var sign = 1.0
            if c.kind == .parallel { f = modPi(angle) }
            else if c.kind == .perpendicular { f = modPi(angle - .pi / 2) }
            else { sign = angle < 0 ? -1 : 1; f = abs(angle) - c.value * .pi / 180 }
            let g = angularScale * sign
            j[ib] += g * v / u2; j[ib + 1] -= g * u / u2
            j[ia] -= g * v / u2; j[ia + 1] += g * u / u2
            j[id] -= g * z / v2; j[id + 1] += g * w / v2
            j[ic] += g * z / v2; j[ic + 1] -= g * w / v2
            add(c, angularScale * f, j)
        }
        return system
    }
}
