import AppKit

enum DrawTool { case select, point, segment }
func color(_ hex: UInt32) -> NSColor {
    NSColor(calibratedRed: CGFloat((hex >> 16) & 255) / 255, green: CGFloat((hex >> 8) & 255) / 255, blue: CGFloat(hex & 255) / 255, alpha: 1)
}

final class SketchCanvas: NSView {
    let document: SketchDocument
    var changed: ((Bool) -> Void)?
    var notice: ((String, Bool) -> Void)?
    var pointerChanged: ((Double, Double) -> Void)?
    var selectedPoints = [Int](), selectedLines = [Int]()
    var tool = DrawTool.select { didSet { cancelPending(); needsDisplay = true } }
    var snap = true
    var scale = 4.0, origin = NSPoint(x: 200, y: 440)
    var pending: NSPoint?; private var pendingID = 0
    private var mouse = NSPoint.zero, panMouse = NSPoint.zero, panOrigin = NSPoint.zero
    private var pan = false, didMove = false, dragID = 0
    private var dragBefore: Sketch?
    private var hoverPoint = 0, hoverLine = 0
    private var tracking: NSTrackingArea?
    override var isFlipped: Bool { true }
    override var acceptsFirstResponder: Bool { true }
    init(_ document: SketchDocument) { self.document = document; super.init(frame: .zero); wantsLayer = true; layer?.backgroundColor = color(0xF8FAFC).cgColor }
    required init?(coder: NSCoder) { fatalError("init(coder:) is not used") }
    override func updateTrackingAreas() {
        super.updateTrackingAreas(); if let tracking = tracking { removeTrackingArea(tracking) }
        tracking = NSTrackingArea(rect: bounds, options: [.activeInKeyWindow, .mouseMoved, .inVisibleRect], owner: self, userInfo: nil)
        addTrackingArea(tracking!)
    }
    func screen(_ x: Double, _ y: Double) -> NSPoint { NSPoint(x: origin.x + x * scale, y: origin.y - y * scale) }
    func world(_ p: NSPoint) -> NSPoint { NSPoint(x: (p.x - origin.x) / scale, y: (origin.y - p.y) / scale) }
    func snapped(_ p: NSPoint) -> NSPoint { snap ? NSPoint(x: (p.x / 10).rounded() * 10, y: (p.y / 10).rounded() * 10) : p }
    func clearSelection() { selectedPoints.removeAll(); selectedLines.removeAll(); needsDisplay = true }
    func cancelPending() { pending = nil; pendingID = 0; needsDisplay = true }
    func fit() {
        guard bounds.width > 10, bounds.height > 10 else { return }
        let points = document.sketch.points
        if points.isEmpty { scale = 4; origin = NSPoint(x: bounds.midX, y: bounds.midY) }
        else {
            let minX = points.map(\.x).min()!, maxX = points.map(\.x).max()!, minY = points.map(\.y).min()!, maxY = points.map(\.y).max()!
            scale = max(0.01, min(8, min(max(100, bounds.width - 170) / max(60, maxX - minX), max(100, bounds.height - 180) / max(60, maxY - minY))))
            origin = NSPoint(x: bounds.midX - (maxX + minX) * scale / 2, y: bounds.midY + (maxY + minY) * scale / 2)
        }
        needsDisplay = true
    }
    func zoom(_ factor: Double, at anchor: NSPoint? = nil) {
        let anchor = anchor ?? NSPoint(x: bounds.midX, y: bounds.midY), w = world(anchor)
        scale = max(0.0001, min(10000, scale * factor)); origin = NSPoint(x: anchor.x - w.x * scale, y: anchor.y + w.y * scale); needsDisplay = true
    }
    private func hitPoint(_ p: NSPoint) -> Int {
        var best = 0, distance = 11.0
        for q in document.sketch.points { let s = screen(q.x, q.y), d = hypot(s.x - p.x, s.y - p.y); if d < distance { distance = d; best = q.id } }
        return best
    }
    private func hitLine(_ p: NSPoint) -> Int {
        var best = 0, distance = 8.0
        for l in document.sketch.segments {
            let a = document.sketch.point(l.a), b = document.sketch.point(l.b), sa = screen(a.x, a.y), sb = screen(b.x, b.y)
            let dx = sb.x - sa.x, dy = sb.y - sa.y
            let t = max(0, min(1, ((p.x - sa.x) * dx + (p.y - sa.y) * dy) / max(dx * dx + dy * dy, 1e-12)))
            let d = hypot(p.x - sa.x - t * dx, p.y - sa.y - t * dy)
            if d < distance { distance = d; best = l.id }
        }
        return best
    }
    @discardableResult func edit(_ mutation: (inout Sketch) throws -> Void) -> Bool {
        do {
            try document.edit(mutation)
            selectedPoints.removeAll { id in !document.sketch.points.contains { $0.id == id } }
            selectedLines.removeAll { id in !document.sketch.segments.contains { $0.id == id } }
            notice?("Эскиз пересчитан", false); changed?(true); needsDisplay = true; return true
        } catch { notice?(error.localizedDescription, true); return false }
    }
    override func mouseDown(with event: NSEvent) {
        window?.makeFirstResponder(self); mouse = convert(event.locationInWindow, from: nil)
        if event.modifierFlags.contains(.option) { beginPan(mouse); return }
        let point = hitPoint(mouse)
        let w = point == 0 ? snapped(world(mouse)) : NSPoint(x: document.sketch.point(point).x, y: document.sketch.point(point).y)
        if tool == .point {
            if point == 0 {
                var id = 0; if edit({ id = try $0.addPoint(w.x, w.y) }) { clearSelection(); selectedPoints = [id] }
            } else { clearSelection(); selectedPoints = [point] }
            changed?(false); return
        }
        if tool == .segment {
            if let from = pending {
                guard hypot(from.x - w.x, from.y - w.y) >= 1e-5 else { notice?("Концы отрезка должны различаться.", true); return }
                let fromID = pendingID; var id = 0
                if edit({ s in
                    let a = fromID != 0 ? fromID : try s.addPoint(from.x, from.y)
                    let b = point != 0 ? point : try s.addPoint(w.x, w.y)
                    id = s.addLine(a, b)
                }) { clearSelection(); selectedLines = [id]; cancelPending(); changed?(false) }
            } else { pending = w; pendingID = point }
            needsDisplay = true; return
        }
        let multi = event.modifierFlags.contains(.command) || event.modifierFlags.contains(.shift), line = point == 0 ? hitLine(mouse) : 0
        if !multi && !selectedPoints.contains(point) && !selectedLines.contains(line) { clearSelection() }
        if point > 0 {
            if multi && selectedPoints.contains(point) { selectedPoints.removeAll { $0 == point } }
            else if !selectedPoints.contains(point) { selectedPoints.append(point) }
            if !multi { dragID = point; dragBefore = document.sketch; didMove = false }
        } else if line > 0 {
            if multi && selectedLines.contains(line) { selectedLines.removeAll { $0 == line } }
            else if !selectedLines.contains(line) { selectedLines.append(line) }
        } else if !multi { clearSelection() }
        changed?(false); needsDisplay = true
    }
    override func mouseDragged(with event: NSEvent) {
        mouse = convert(event.locationInWindow, from: nil)
        if pan { origin = NSPoint(x: panOrigin.x + mouse.x - panMouse.x, y: panOrigin.y + mouse.y - panMouse.y); needsDisplay = true; return }
        guard dragBefore != nil else { return }
        let w = snapped(world(mouse)), previous = document.sketch.point(dragID)
        if abs(previous.x - w.x) + abs(previous.y - w.y) < 1e-5 { return }
        do {
            try document.previewMove(dragID, w.x, w.y); didMove = true
            changed?(false); notice?("Перемещение с соблюдением ограничений", false)
        } catch { notice?("Перемещение недоступно при текущих ограничениях", true) }
        needsDisplay = true
    }
    override func mouseUp(with event: NSEvent) {
        if let before = dragBefore, didMove { document.commitMove(before) }
        dragBefore = nil; dragID = 0; pan = false; changed?(didMove); didMove = false
    }
    override func mouseMoved(with event: NSEvent) {
        mouse = convert(event.locationInWindow, from: nil); let w = world(mouse); pointerChanged?(w.x, w.y)
        hoverPoint = hitPoint(mouse); hoverLine = hoverPoint == 0 ? hitLine(mouse) : 0; needsDisplay = true
    }
    private func beginPan(_ p: NSPoint) { pan = true; panMouse = p; panOrigin = origin }
    override func rightMouseDown(with event: NSEvent) { beginPan(convert(event.locationInWindow, from: nil)) }
    override func rightMouseDragged(with event: NSEvent) { mouseDragged(with: event) }
    override func rightMouseUp(with event: NSEvent) { mouseUp(with: event) }
    override func otherMouseDown(with event: NSEvent) { rightMouseDown(with: event) }
    override func otherMouseDragged(with event: NSEvent) { mouseDragged(with: event) }
    override func otherMouseUp(with event: NSEvent) { mouseUp(with: event) }
    override func scrollWheel(with event: NSEvent) {
        if event.hasPreciseScrollingDeltas && !event.modifierFlags.contains(.command) {
            origin.x += event.scrollingDeltaX; origin.y += event.scrollingDeltaY; needsDisplay = true
        } else { zoom(pow(1.015, Double(event.scrollingDeltaY)), at: convert(event.locationInWindow, from: nil)) }
    }
    override func magnify(with event: NSEvent) { zoom(1 + Double(event.magnification), at: convert(event.locationInWindow, from: nil)) }
    override func keyDown(with event: NSEvent) {
        let key = event.charactersIgnoringModifiers?.lowercased() ?? ""
        if event.keyCode == 53 {
            if let before = dragBefore { document.cancelMove(before); dragBefore = nil; didMove = false }
            cancelPending(); clearSelection(); changed?(false)
        } else if event.keyCode == 51 || event.keyCode == 117 { deleteSelection() }
        else if key == "v" { tool = .select; changed?(false) }
        else if key == "t" { tool = .point; changed?(false) }
        else if key == "l" { tool = .segment; changed?(false) }
        else if key == "f" { fit() }
        else { super.keyDown(with: event) }
    }
    func deleteSelection() {
        let points = selectedPoints, lines = selectedLines
        guard !points.isEmpty || !lines.isEmpty else { notice?("Выберите объекты для удаления.", true); return }
        edit { s in for id in lines { s.deleteLine(id) }; for id in points { s.deletePoint(id) } }
    }
    private func line(_ a: NSPoint, _ b: NSPoint, _ stroke: NSColor, _ width: CGFloat = 1, dash: Bool = false) {
        let path = NSBezierPath(); path.move(to: a); path.line(to: b); path.lineWidth = width
        if dash { path.setLineDash([5, 4], count: 2, phase: 0) }; stroke.setStroke(); path.stroke()
    }
    private func text(_ text: String, _ p: NSPoint, _ size: CGFloat = 12, _ color: NSColor = .secondaryLabelColor) {
        (text as NSString).draw(at: p, withAttributes: [.font: NSFont.systemFont(ofSize: size), .foregroundColor: color])
    }
    private func tag(_ title: String, _ p: NSPoint, _ color: NSColor) {
        let attrs: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 12), .foregroundColor: color]
        let size = (title as NSString).size(withAttributes: attrs)
        colorForBackground.setFill(); NSBezierPath(roundedRect: NSRect(x: p.x - size.width / 2 - 5, y: p.y - 9, width: size.width + 10, height: 22), xRadius: 4, yRadius: 4).fill()
        (title as NSString).draw(at: NSPoint(x: p.x - size.width / 2, y: p.y - 7), withAttributes: attrs)
    }
    private var colorForBackground: NSColor { color(0xF8FAFC) }
    override func draw(_ dirtyRect: NSRect) {
        colorForBackground.setFill(); bounds.fill()
        var step = 10.0
        while step * scale < 24 { step *= 2 }; while step * scale > 80 { step /= 2 }
        let spacing = step * scale, grid = color(0xE2E9F1), ink = color(0x446C96), green = color(0x00997E), amber = color(0xC58B2B)
        var gx = origin.x.truncatingRemainder(dividingBy: spacing)
        while gx < bounds.width { line(NSPoint(x: gx, y: 0), NSPoint(x: gx, y: bounds.height), grid, 0.6); gx += spacing }
        var gy = origin.y.truncatingRemainder(dividingBy: spacing)
        while gy < bounds.height { line(NSPoint(x: 0, y: gy), NSPoint(x: bounds.width, y: gy), grid, 0.6); gy += spacing }
        line(NSPoint(x: 0, y: origin.y), NSPoint(x: bounds.width, y: origin.y), color(0xBBCBD9))
        line(NSPoint(x: origin.x, y: 0), NSPoint(x: origin.x, y: bounds.height), color(0xBBCBD9))
        let s = document.sketch
        for c in s.constraints where c.kind == .distance {
            let a = s.point(c.a), b = s.point(c.b), sa = screen(a.x, a.y), sb = screen(b.x, b.y)
            let dx = sb.x - sa.x, dy = sb.y - sa.y, length = hypot(dx, dy); if length < 1e-5 { continue }
            var nx = -dy / length * 32, ny = dx / length * 32
            if (abs(dx) > abs(dy) && ny < 0) || (abs(dx) <= abs(dy) && nx < 0) { nx = -nx; ny = -ny }
            let da = NSPoint(x: sa.x + nx, y: sa.y + ny), db = NSPoint(x: sb.x + nx, y: sb.y + ny), stroke = color(0x7890A6)
            line(NSPoint(x: sa.x + nx * 0.3, y: sa.y + ny * 0.3), NSPoint(x: da.x + nx * 0.2, y: da.y + ny * 0.2), stroke, 0.8)
            line(NSPoint(x: sb.x + nx * 0.3, y: sb.y + ny * 0.3), NSPoint(x: db.x + nx * 0.2, y: db.y + ny * 0.2), stroke, 0.8)
            line(da, db, stroke, 0.8)
            for p in [da, db] { line(NSPoint(x: p.x - 4, y: p.y + 4), NSPoint(x: p.x + 4, y: p.y - 4), stroke) }
            tag("\(format(c.value)) мм", NSPoint(x: (da.x + db.x) / 2, y: (da.y + db.y) / 2), stroke)
        }
        for l in s.segments {
            let a = s.point(l.a), b = s.point(l.b), sa = screen(a.x, a.y), sb = screen(b.x, b.y)
            let selected = selectedLines.contains(l.id), stroke = selected ? green : l.id == hoverLine ? color(0x328CC0) : ink
            if selected { line(sa, sb, color(0xCFEBE6), 10) }; line(sa, sb, stroke, selected ? 2.8 : 2)
            let signs = s.constraints.filter { $0.usesLine(l.id) }.compactMap { c -> String? in
                switch c.kind { case .horizontal: return "H"; case .vertical: return "V"; case .parallel: return "∥"; case .perpendicular: return "⊥"; case .angle: return "\(format(c.value))°"; default: return nil }
            }
            tag("L\(l.id)" + (signs.isEmpty ? "" : "  " + signs.joined(separator: " ")), NSPoint(x: sa.x * 0.6 + sb.x * 0.4, y: sa.y * 0.6 + sb.y * 0.4 - 18), stroke)
        }
        for p in s.points {
            let q = screen(p.x, p.y), selected = selectedPoints.contains(p.id), fixed = s.constraints.contains { $0.kind == .fixed && $0.a == p.id }
            let stroke = selected ? green : fixed ? amber : ink
            if selected || hoverPoint == p.id { color(0xCFEBE6).setFill(); NSBezierPath(ovalIn: NSRect(x: q.x - 12, y: q.y - 12, width: 24, height: 24)).fill() }
            if fixed { stroke.setStroke(); let box = NSBezierPath(rect: NSRect(x: q.x - 8, y: q.y - 8, width: 16, height: 16)); box.lineWidth = 1.3; box.stroke() }
            let circle = NSBezierPath(ovalIn: NSRect(x: q.x - 4.5, y: q.y - 4.5, width: 9, height: 9)); NSColor.white.setFill(); circle.fill(); stroke.setStroke(); circle.lineWidth = 2; circle.stroke()
            text("P\(p.id)", NSPoint(x: q.x + 11, y: q.y - 22), 12, stroke)
        }
        if let from = pending {
            var end = snapped(world(mouse)); let hit = hitPoint(mouse)
            if hit != 0 { let p = s.point(hit); end = NSPoint(x: p.x, y: p.y) }
            line(screen(from.x, from.y), screen(end.x, end.y), green, 1.5, dash: true)
        }
        if s.points.isEmpty {
            text("Начните с точки или отрезка", NSPoint(x: max(20, bounds.midX - 160), y: bounds.midY - 24), 22, color(0x334155))
            text("T — точка    L — отрезок    Esc — отменить", NSPoint(x: max(20, bounds.midX - 150), y: bounds.midY + 10), 12)
        }
        text("XY / мм", NSPoint(x: 20, y: 18), 11, color(0x8699AD))
        let barY = bounds.height - 25
        line(NSPoint(x: 22, y: barY), NSPoint(x: 22 + spacing, y: barY), color(0x8497AA))
        text("\(format(step)) мм", NSPoint(x: spacing + 29, y: barY - 8), 11, color(0x8497AA))
        text(pending == nil ? "⌘ + клик — несколько объектов" : "Укажите второй конец · Esc — отменить", NSPoint(x: max(18, bounds.width - 270), y: barY - 8), 11, color(0x8699AD))
    }
}
