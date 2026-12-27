import AppKit
import UniformTypeIdentifiers

final class FlippedView: NSView { override var isFlipped: Bool { true } }
final class ActionButton: NSButton {
    var block: () -> Void
    init(_ title: String, _ block: @escaping () -> Void) {
        self.block = block; super.init(frame: .zero); self.title = title; bezelStyle = .rounded
        target = self; action = #selector(invoke); font = .systemFont(ofSize: 12); setAccessibilityLabel(title)
    }
    required init?(coder: NSCoder) { fatalError("init(coder:) is not used") }
    @objc private func invoke() { block() }
}
final class WorkspaceView: NSView {
    override var isFlipped: Bool { true }
    var doLayout: (() -> Void)?
    override func layout() { super.layout(); doLayout?() }
}

final class MainController: NSObject, NSWindowDelegate, NSTableViewDataSource, NSTableViewDelegate {
    let document: SketchDocument
    let window: NSWindow
    let root = WorkspaceView(), header = FlippedView(), rail = FlippedView(), inspector = FlippedView()
    let inspectorScroll = NSScrollView(), tabs = NSTabView()
    let tabSelector = NSSegmentedControl(labels: ["Связи", "Добавить", "Объект"], trackingMode: .selectOne, target: nil, action: nil)
    let canvas: SketchCanvas
    let status = NSTextField(labelWithString: ""), position = NSTextField(labelWithString: "")
    let solveTitle = NSTextField(labelWithString: ""), solveDetail = NSTextField(wrappingLabelWithString: ""), stats = NSTextField(labelWithString: "")
    let constraintsTable = NSTableView()
    let kind = NSPopUpButton(frame: .zero, pullsDown: false), first = NSPopUpButton(frame: .zero, pullsDown: false), second = NSPopUpButton(frame: .zero, pullsDown: false)
    let firstLabel = NSTextField(labelWithString: ""), secondLabel = NSTextField(labelWithString: ""), valueLabel = NSTextField(labelWithString: "")
    let valueField = NSTextField(string: "50"), dimensionField = NSTextField(string: "—")
    let objectTitle = NSTextField(wrappingLabelWithString: ""), xField = NSTextField(string: ""), yField = NSTextField(string: "")
    var pointButton: ActionButton!, lineButton: ActionButton!, selectButton: ActionButton!, undoButton: ActionButton!, redoButton: ActionButton!
    var fileURL: URL?, dirty = false, refreshing = false, activeConstraint = 0

    override init() {
        let coreDocument = SketchDocument(); document = coreDocument; canvas = SketchCanvas(coreDocument)
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1400, height: 900), styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        super.init()
        window.delegate = self; window.minSize = NSSize(width: 1100, height: 730); window.title = "VariSketch"
        window.appearance = NSAppearance(named: .aqua); window.contentView = root; window.isReleasedWhenClosed = false
        root.wantsLayer = true; root.layer?.backgroundColor = color(0xF8FAFC).cgColor
        for view in [header, rail, inspector] { view.wantsLayer = true }
        header.layer?.backgroundColor = color(0x142439).cgColor; rail.layer?.backgroundColor = color(0x1B2B40).cgColor; inspector.layer?.backgroundColor = NSColor.white.cgColor
        for view in [header, rail, canvas, inspectorScroll, status, position] as [NSView] { root.addSubview(view) }
        inspectorScroll.documentView = inspector; inspectorScroll.hasVerticalScroller = true; inspectorScroll.drawsBackground = false
        root.doLayout = { [weak self] in self?.layout() }
        setupHeader(); setupRail(); setupInspector(); setupMenu()
        canvas.changed = { [weak self] changed in guard let self = self else { return }; if changed { self.dirty = true }; self.refresh() }
        canvas.notice = { [weak self] text, error in self?.notify(text, error: error) }
        canvas.pointerChanged = { [weak self] x, y in self?.position.stringValue = "X \(format(x))   Y \(format(y)) мм" }
        status.font = .systemFont(ofSize: 11); status.textColor = .secondaryLabelColor; status.lineBreakMode = .byTruncatingTail
        position.font = .monospacedSystemFont(ofSize: 10, weight: .regular); position.textColor = .secondaryLabelColor; position.alignment = .right
        try! document.replace(.rectangle()); refresh()
        notify("Готово. P5 перемещается вдоль верхней стороны. Размеры изменяются во вкладке «Связи».")
        let visible = NSScreen.main?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1440, height: 950)
        window.setContentSize(NSSize(width: min(1400, max(1100, visible.width - 80)), height: min(900, max(700, visible.height - 70))))
        window.center()
    }
    func show() { window.makeKeyAndOrderFront(nil); root.layoutSubtreeIfNeeded(); canvas.fit(); window.makeFirstResponder(canvas) }
    private func label(_ text: String, size: CGFloat = 12, tint: NSColor = .labelColor) -> NSTextField {
        let label = NSTextField(labelWithString: text); label.font = .systemFont(ofSize: size); label.textColor = tint; return label
    }
    private func place(_ view: NSView, in parent: NSView, _ x: CGFloat, _ y: CGFloat, _ width: CGFloat, _ height: CGFloat) {
        view.frame = NSRect(x: x, y: y, width: width, height: height); parent.addSubview(view)
    }
    private func setupHeader() {
        let brand = label("∠  VariSketch", size: 23, tint: .white); brand.font = .systemFont(ofSize: 23, weight: .semibold); place(brand, in: header, 19, 16, 180, 34)
        undoButton = ActionButton("↶ Отменить") { [weak self] in self?.undo() }; place(undoButton, in: header, 207, 16, 105, 30)
        redoButton = ActionButton("↷ Повторить") { [weak self] in self?.redo() }; place(redoButton, in: header, 317, 16, 105, 30)
        place(ActionButton("Удалить") { [weak self] in self?.canvas.deleteSelection() }, in: header, 427, 16, 87, 30)
        let snap = NSButton(checkboxWithTitle: "Сетка 10 мм", target: self, action: #selector(toggleSnap(_:))); snap.state = .on
        snap.attributedTitle = NSAttributedString(string: "Сетка 10 мм", attributes: [.foregroundColor: NSColor.white, .font: NSFont.systemFont(ofSize: 12)])
        place(snap, in: header, 529, 20, 118, 22)
        let fit = ActionButton("Вписать F") { [weak self] in self?.canvas.fit() }; fit.identifier = NSUserInterfaceItemIdentifier("fit"); header.addSubview(fit)
        let save = ActionButton("Сохранить ⌘S") { [weak self] in _ = self?.save() }; save.identifier = NSUserInterfaceItemIdentifier("save"); header.addSubview(save)
    }
    private func setupRail() {
        let faded = color(0x8FA6BE), white = color(0xD4DFEA)
        place(label("ИНСТРУМЕНТЫ", size: 10, tint: faded), in: rail, 17, 26, 150, 20)
        selectButton = ActionButton("↖  Выбор          V") { [weak self] in self?.setTool(.select) }
        pointButton = ActionButton("•  Точка            T") { [weak self] in self?.setTool(.point) }
        lineButton = ActionButton("╱  Отрезок        L") { [weak self] in self?.setTool(.segment) }
        for (i, button) in [selectButton!, pointButton!, lineButton!].enumerated() { place(button, in: rail, 12, CGFloat(57 + i * 43), 150, 34) }
        place(label("БЫСТРЫЕ СВЯЗИ", size: 10, tint: faded), in: rail, 17, 211, 150, 20)
        for (i, entry) in [("H  Горизонтальность", ConstraintKind.horizontal), ("V  Вертикальность", .vertical), ("▣  Фиксация точки", .fixed)].enumerated() {
            let button = ActionButton(entry.0) { [weak self] in self?.quick(entry.1) }; place(button, in: rail, 12, CGFloat(242 + i * 43), 150, 34)
        }
        place(label("ПРОЕКТ", size: 10, tint: faded), in: rail, 17, 396, 150, 20)
        let actions: [(String, () -> Void)] = [
            ("+  Новый эскиз", { [weak self] in self?.newSketch() }), ("↗  Открыть файл", { [weak self] in self?.openSketch() }),
            ("◇  Пример: рамка", { [weak self] in self?.loadDemo() }), ("?  Справка", { [weak self] in self?.showHelp() })
        ]
        for (i, entry) in actions.enumerated() { place(ActionButton(entry.0, entry.1), in: rail, 12, CGFloat(427 + i * 43), 150, 34) }
        let foot = label("АНАЛИТИЧЕСКОЕ ЯДРО\n9 типов ограничений\nmacOS · Universal", size: 10, tint: white); foot.maximumNumberOfLines = 3; foot.identifier = NSUserInterfaceItemIdentifier("foot"); rail.addSubview(foot)
    }
    private func setupInspector() {
        place(label("Параметры эскиза", size: 19), in: inspector, 18, 20, 292, 27)
        place(label("Геометрия и система ограничений", size: 11, tint: .secondaryLabelColor), in: inspector, 18, 50, 292, 19)
        let card = FlippedView(); card.wantsLayer = true; card.layer?.backgroundColor = color(0xEAF7F2).cgColor; card.layer?.cornerRadius = 8; place(card, in: inspector, 16, 84, 296, 87)
        solveTitle.font = .systemFont(ofSize: 13, weight: .semibold); solveTitle.textColor = color(0x00856D); place(solveTitle, in: card, 12, 12, 275, 22)
        solveDetail.font = .systemFont(ofSize: 11); solveDetail.textColor = color(0x628277); place(solveDetail, in: card, 12, 36, 270, 42)
        stats.font = .systemFont(ofSize: 11); stats.textColor = .secondaryLabelColor; place(stats, in: inspector, 18, 186, 295, 20)
        tabs.tabViewType = .noTabsNoBorder
        tabSelector.target = self; tabSelector.action = #selector(selectTab(_:)); tabSelector.selectedSegment = 0; tabSelector.segmentStyle = .rounded
        place(tabSelector, in: inspector, 20, 219, 289, 31)
        place(tabs, in: inspector, 16, 258, 296, 544)
        let list = FlippedView(), add = FlippedView(), object = FlippedView()
        for (title, view) in [("Связи", list), ("Добавить", add), ("Объект", object)] {
            let item = NSTabViewItem(identifier: title); item.label = title; item.view = view; tabs.addTabViewItem(item)
        }
        place(label("ОГРАНИЧЕНИЯ", size: 10, tint: .secondaryLabelColor), in: list, 8, 15, 260, 20)
        let column = NSTableColumn(identifier: NSUserInterfaceItemIdentifier("constraint")); column.width = 274
        constraintsTable.addTableColumn(column); constraintsTable.headerView = nil; constraintsTable.rowHeight = 32
        constraintsTable.delegate = self; constraintsTable.dataSource = self; constraintsTable.allowsMultipleSelection = false; constraintsTable.selectionHighlightStyle = .regular
        let scroll = NSScrollView(); scroll.documentView = constraintsTable; scroll.hasVerticalScroller = true; scroll.borderType = .bezelBorder
        place(scroll, in: list, 7, 42, 274, 290)
        place(label("Значение выбранного расстояния / угла", size: 10, tint: .secondaryLabelColor), in: list, 8, 347, 273, 22)
        place(dimensionField, in: list, 8, 374, 272, 27); dimensionField.isEnabled = false
        place(ActionButton("Изменить размер") { [weak self] in self?.updateDimension() }, in: list, 6, 413, 177, 32)
        place(ActionButton("Снять") { [weak self] in self?.removeConstraint() }, in: list, 187, 413, 95, 32)
        let note = NSTextField(wrappingLabelWithString: "Выберите связь в списке. Расстояние и угол можно изменить в поле ниже списка.")
        note.font = .systemFont(ofSize: 11); note.textColor = .secondaryLabelColor; place(note, in: list, 9, 461, 270, 50)

        place(label("ДОБАВИТЬ ОГРАНИЧЕНИЕ", size: 10, tint: .secondaryLabelColor), in: add, 8, 17, 272, 20)
        kind.addItems(withTitles: ConstraintKind.allCases.map(\.title)); kind.target = self; kind.action = #selector(kindChanged); place(kind, in: add, 6, 45, 277, 30)
        place(firstLabel, in: add, 9, 91, 265, 22); place(first, in: add, 6, 117, 277, 30)
        place(secondLabel, in: add, 9, 163, 265, 22); place(second, in: add, 6, 189, 277, 30)
        place(valueLabel, in: add, 9, 237, 273, 24); place(valueField, in: add, 9, 264, 271, 28)
        place(ActionButton("+  Применить ограничение") { [weak self] in self?.addConstraint() }, in: add, 6, 313, 277, 36)
        let hint = NSTextField(wrappingLabelWithString: "⌘ + клик добавляет объекты к выбору. Угол измеряется между направлениями отрезков A→B, от 0 до 180°. Точка может лежать за пределами отрезка.")
        hint.font = .systemFont(ofSize: 11); hint.textColor = .secondaryLabelColor; place(hint, in: add, 10, 371, 268, 110)
        place(label("ВЫБРАННЫЕ ОБЪЕКТЫ", size: 10, tint: .secondaryLabelColor), in: object, 9, 18, 270, 20)
        objectTitle.font = .systemFont(ofSize: 13); place(objectTitle, in: object, 10, 54, 267, 80)
        place(label("X, мм", size: 11, tint: .secondaryLabelColor), in: object, 11, 155, 125, 22)
        place(label("Y, мм", size: 11, tint: .secondaryLabelColor), in: object, 153, 155, 125, 22)
        place(xField, in: object, 11, 183, 125, 28); place(yField, in: object, 153, 183, 125, 28)
        place(ActionButton("Задать координаты") { [weak self] in self?.setCoordinates() }, in: object, 9, 235, 270, 34)
    }
    private func layout() {
        let w = root.bounds.width, h = root.bounds.height, headerH = 64.0, footH = 30.0, railW = 174.0, rightW = 330.0, bodyH = h - headerH - footH
        header.frame = NSRect(x: 0, y: 0, width: w, height: headerH); rail.frame = NSRect(x: 0, y: headerH, width: railW, height: bodyH)
        canvas.frame = NSRect(x: railW, y: headerH, width: w - railW - rightW, height: bodyH)
        inspectorScroll.frame = NSRect(x: w - rightW, y: headerH, width: rightW, height: bodyH)
        inspector.frame = NSRect(x: 0, y: 0, width: rightW - 2, height: max(bodyH, 820))
        status.frame = NSRect(x: 16, y: h - 23, width: max(100, w - 310), height: 20); position.frame = NSRect(x: w - 290, y: h - 23, width: 275, height: 20)
        header.subviews.first { $0.identifier?.rawValue == "fit" }?.frame = NSRect(x: w - 267, y: 16, width: 106, height: 30)
        header.subviews.first { $0.identifier?.rawValue == "save" }?.frame = NSRect(x: w - 151, y: 16, width: 134, height: 30)
        let footer = rail.subviews.first { $0.identifier?.rawValue == "foot" }
        footer?.isHidden = bodyH < 700; footer?.frame = NSRect(x: 17, y: bodyH - 74, width: 150, height: 61)
        canvas.needsDisplay = true
    }
    func refresh() {
        guard !refreshing else { return }; refreshing = true; defer { refreshing = false }
        let s = document.sketch, r = document.result
        window.title = "VariSketch — \(s.name)"; window.isDocumentEdited = dirty
        solveTitle.stringValue = s.points.isEmpty ? "●  Пустой эскиз" : r.freedom == 0 ? "●  Полностью определён" : "●  Свободных параметров: \(r.freedom)"
        solveDetail.stringValue = String(format: "Невязка %.1e · ранг %d/%d\n%d ит. / %.1f мс%@", r.maxError, r.rank, r.variables, r.iterations, r.milliseconds, r.redundant > 0 ? " · зависимых: \(r.redundant)" : "")
        stats.stringValue = "\(s.points.count) точек · \(s.segments.count) отрезков · \(s.constraints.count) связей"
        undoButton.isEnabled = document.canUndo; redoButton.isEnabled = document.canRedo
        selectButton.state = canvas.tool == .select ? .on : .off; pointButton.state = canvas.tool == .point ? .on : .off; lineButton.state = canvas.tool == .segment ? .on : .off
        constraintsTable.reloadData()
        if let row = s.constraints.firstIndex(where: { $0.id == activeConstraint }) { constraintsTable.selectRowIndexes(IndexSet(integer: row), byExtendingSelection: false) }
        else { activeConstraint = 0; constraintsTable.deselectAll(nil); dimensionField.isEnabled = false; dimensionField.stringValue = "—" }
        refreshObject(); populateReferences(); canvas.needsDisplay = true
    }
    private func refreshObject() {
        let s = document.sketch
        if canvas.selectedPoints.count == 1 && canvas.selectedLines.isEmpty {
            let p = s.point(canvas.selectedPoints[0]); objectTitle.stringValue = "Точка P\(p.id)"
            xField.stringValue = format(p.x); yField.stringValue = format(p.y); xField.isEnabled = true; yField.isEnabled = true
        } else {
            let names = canvas.selectedPoints.map { "P\($0)" } + canvas.selectedLines.map { "L\($0)" }
            objectTitle.stringValue = names.isEmpty ? "Выберите объекты на холсте.\n⌘ + клик — несколько объектов." : names.joined(separator: ", ")
            if canvas.selectedLines.count == 1 { objectTitle.stringValue += "\nДлина: \(format(s.length(s.line(canvas.selectedLines[0])))) мм" }
            xField.stringValue = ""; yField.stringValue = ""; xField.isEnabled = false; yField.isEnabled = false
        }
    }
    private func populateReferences() {
        let k = ConstraintKind(rawValue: max(0, kind.indexOfSelectedItem))!, s = document.sketch
        let oldA = first.selectedItem?.tag ?? 0, oldB = second.selectedItem?.tag ?? 0
        func fill(_ pop: NSPopUpButton, points: Bool) {
            pop.removeAllItems()
            let choices = points ? s.points.map { ($0.id, "P\($0.id)") } : s.segments.map { ($0.id, $0.title) }
            for (id, title) in choices { pop.addItem(withTitle: title); pop.lastItem!.tag = id }
        }
        fill(first, points: k.firstIsPoint); fill(second, points: k.secondIsPoint)
        let selectionA = k.firstIsPoint ? canvas.selectedPoints : canvas.selectedLines
        let selectionB = k.secondIsPoint ? canvas.selectedPoints : canvas.selectedLines
        let aid = selectionA.first ?? oldA
        if !first.selectItem(withTag: aid) && first.numberOfItems > 0 { first.selectItem(at: 0) }
        let bid = k == .pointOnLine ? (selectionB.first ?? oldB) : selectionB.count > 1 ? selectionB[1] : oldB
        if !second.selectItem(withTag: bid) || (k != .pointOnLine && second.selectedItem?.tag == first.selectedItem?.tag) {
            if let item = second.itemArray.first(where: { k == .pointOnLine || $0.tag != first.selectedItem?.tag }) { second.select(item) }
            else { second.select(nil) }
        }
        firstLabel.stringValue = k.firstIsPoint ? "Точка A" : "Отрезок A"
        secondLabel.stringValue = k.secondIsPoint ? "Точка B" : k == .pointOnLine ? "Прямая через концы отрезка" : "Отрезок B"
        second.isHidden = !k.hasSecond; secondLabel.isHidden = !k.hasSecond
        valueField.isHidden = !k.hasValue; valueLabel.isHidden = !k.hasValue
        valueLabel.stringValue = k == .angle ? "Угол между направлениями, 0…180°" : "Расстояние, мм"
    }
    func numberOfRows(in tableView: NSTableView) -> Int { document.sketch.constraints.count }
    func tableView(_ tableView: NSTableView, viewFor tableColumn: NSTableColumn?, row: Int) -> NSView? {
        let cell = NSTableCellView(); let text = NSTextField(labelWithString: document.sketch.constraints[row].title)
        text.font = .systemFont(ofSize: 11); text.lineBreakMode = .byTruncatingTail; text.toolTip = text.stringValue; text.frame = NSRect(x: 6, y: 7, width: 260, height: 22)
        text.autoresizingMask = [.width]; cell.textField = text; cell.addSubview(text); return cell
    }
    func tableViewSelectionDidChange(_ notification: Notification) {
        guard !refreshing else { return }; let row = constraintsTable.selectedRow
        guard document.sketch.constraints.indices.contains(row) else { activeConstraint = 0; return }
        let c = document.sketch.constraints[row]; activeConstraint = c.id; kind.selectItem(at: c.kind.rawValue)
        canvas.clearSelection(); canvas.selectedPoints = document.sketch.points.filter { c.usesPoint($0.id) }.map(\.id)
        canvas.selectedLines = document.sketch.segments.filter { c.usesLine($0.id) }.map(\.id)
        valueField.stringValue = format(c.value); dimensionField.isEnabled = c.kind.hasValue; dimensionField.stringValue = c.kind.hasValue ? format(c.value) : "—"
        populateReferences(); refreshObject(); canvas.needsDisplay = true
    }
    func notify(_ text: String, error: Bool = false) { status.stringValue = text; status.textColor = error ? color(0xB85345) : .secondaryLabelColor; status.toolTip = text }
    func setTool(_ tool: DrawTool) { canvas.tool = tool; refresh(); window.makeFirstResponder(canvas) }
    @objc private func toggleSnap(_ sender: NSButton) { canvas.snap = sender.state == .on }
    @objc func selectTab(_ sender: NSSegmentedControl) { tabs.selectTabViewItem(at: max(0, sender.selectedSegment)) }
    @objc private func kindChanged() { populateReferences(); if kind.indexOfSelectedItem == ConstraintKind.angle.rawValue { valueField.stringValue = "45" } }
    func addConstraint() {
        let k = ConstraintKind(rawValue: kind.indexOfSelectedItem)!
        guard let a = first.selectedItem?.tag, !k.hasSecond || second.selectedItem != nil else { notify("Сначала создайте и выберите нужные объекты.", error: true); return }
        do { let v = k.hasValue ? try number(valueField.stringValue) : 0; let b = second.selectedItem?.tag ?? 0
            if canvas.edit({ $0.addConstraint(k, a, b, v) }) { notify("Ограничение добавлено, геометрия пересчитана") }
        } catch { notify(error.localizedDescription, error: true) }
    }
    func quick(_ kind: ConstraintKind) {
        let selected = kind == .fixed ? canvas.selectedPoints : canvas.selectedLines
        guard selected.count == 1 else { notify(kind == .fixed ? "Выберите одну точку." : "Выберите один отрезок.", error: true); return }
        canvas.edit { $0.addConstraint(kind, selected[0]) }
    }
    func updateDimension() {
        guard let index = document.sketch.constraints.firstIndex(where: { $0.id == activeConstraint }), document.sketch.constraints[index].kind.hasValue else {
            notify("Выберите расстояние или угол в списке.", error: true); return
        }
        do { let value = try number(dimensionField.stringValue); canvas.edit { $0.constraints[index].value = value } }
        catch { notify(error.localizedDescription, error: true) }
    }
    func removeConstraint() {
        guard activeConstraint > 0 else { notify("Выберите ограничение в списке.", error: true); return }
        let id = activeConstraint; canvas.edit { $0.constraints.removeAll { $0.id == id } }
    }
    func setCoordinates() {
        guard canvas.selectedPoints.count == 1 && canvas.selectedLines.isEmpty else { notify("Выберите одну точку.", error: true); return }
        do {
            let x = try number(xField.stringValue), y = try number(yField.stringValue)
            guard abs(x) <= 1e6 && abs(y) <= 1e6 else { throw SketchError.invalid("Координаты: в пределах ±1 000 000 мм.") }
            let before = document.sketch; try document.previewMove(canvas.selectedPoints[0], x, y); document.commitMove(before); dirty = true; refresh(); notify("Координаты пересчитаны")
        } catch { notify(error.localizedDescription, error: true) }
    }
    @objc func undo() { guard document.canUndo else { return }; document.undoAction(); canvas.clearSelection(); dirty = true; refresh(); notify("Действие отменено") }
    @objc func redo() { guard document.canRedo else { return }; document.redoAction(); canvas.clearSelection(); dirty = true; refresh(); notify("Действие повторено") }
    func confirmSave() -> Bool {
        guard dirty else { return true }
        let alert = NSAlert(); alert.messageText = "Сохранить изменения в эскизе?"; alert.addButton(withTitle: "Сохранить"); alert.addButton(withTitle: "Не сохранять"); alert.addButton(withTitle: "Отмена")
        switch alert.runModal() { case .alertFirstButtonReturn: return save(); case .alertSecondButtonReturn: return true; default: return false }
    }
    private func replace(_ sketch: Sketch, url: URL? = nil) throws {
        try document.replace(sketch); fileURL = url; dirty = false; activeConstraint = 0; canvas.cancelPending(); canvas.clearSelection(); refresh(); canvas.fit()
    }
    @objc func newSketch() { guard confirmSave() else { return }; try! replace(Sketch()) }
    func loadDemo() { guard confirmSave() else { return }; try! replace(.rectangle()) }
    @objc func openSketch() {
        guard confirmSave() else { return }; let panel = NSOpenPanel(); panel.allowsMultipleSelection = false; panel.canChooseDirectories = false
        panel.allowedContentTypes = [.init(filenameExtension: "vsketch") ?? .json, .json]
        if let resources = Bundle.main.resourceURL { panel.directoryURL = resources.appendingPathComponent("examples") }
        if panel.runModal() == .OK, let url = panel.url { open(url, confirm: false) }
    }
    func open(_ url: URL, confirm: Bool = true) {
        if confirm && !confirmSave() { return }
        do { try replace(Sketch.load(url), url: url); notify("Открыт \(url.lastPathComponent)") }
        catch { notify("Не удалось открыть: \(error.localizedDescription)", error: true) }
    }
    @discardableResult func save(as saveAs: Bool = false) -> Bool {
        var url = fileURL
        if saveAs || url == nil {
            let panel = NSSavePanel(); panel.allowedContentTypes = [.init(filenameExtension: "vsketch") ?? .json]; panel.canCreateDirectories = true
            panel.nameFieldStringValue = fileURL?.lastPathComponent ?? "Sketch.vsketch"
            guard panel.runModal() == .OK, let target = panel.url else { return false }; url = target
        }
        do { try document.sketch.save(url!); fileURL = url; dirty = false; refresh(); notify("Сохранено: \(url!.lastPathComponent)"); return true }
        catch { notify("Ошибка сохранения: \(error.localizedDescription)", error: true); return false }
    }
    @objc private func saveCommand() { save() }
    @objc private func saveAsCommand() { save(as: true) }
    @objc private func fitCommand() { canvas.fit() }
    @objc private func deleteCommand() { canvas.deleteSelection() }
    func windowShouldClose(_ sender: NSWindow) -> Bool { confirmSave() }
    func windowWillClose(_ notification: Notification) { dirty = false }
    @objc func showHelp() {
        let alert = NSAlert(); alert.messageText = "VariSketch · управление"
        alert.informativeText = "V — выбор; T — точка; L — отрезок из двух кликов.\n⌘/Shift + клик — несколько объектов. Delete — удалить.\nПеретащите точку для изменения геометрии.\nКолесо/щипок — масштаб; трекпад — сдвиг.\nПравая/средняя кнопка или Option + перетаскивание — сдвиг.\nF — вписать; Esc — отменить построение/движение.\n\n«Добавить»: тип и объекты → Применить.\n«Связи»: выбор → размер/снятие. «Объект»: координаты.\nУгол 0…180° между направлениями отрезков A→B.\nТочка на прямой может лежать за пределами отрезка.\nФиксация сохраняет текущие координаты.\n\n⌘S — сохранить, ⌘O — открыть, ⌘N — новый.\n⌘Z — отменить, ⇧⌘Z — повторить.\nЕдиницы — мм; десятичная точка или запятая.\nПри неудаче решателя сохраняется последний корректный эскиз."
        alert.runModal()
    }
    private func setupMenu() {
        let main = NSMenu()
        func submenu(_ title: String) -> NSMenu { let item = NSMenuItem(); main.addItem(item); let menu = NSMenu(title: title); item.submenu = menu; return menu }
        func action(_ menu: NSMenu, _ title: String, _ selector: Selector, _ key: String = "", shift: Bool = false, target: AnyObject? = nil) {
            let item = NSMenuItem(title: title, action: selector, keyEquivalent: key); item.target = target ?? self; if shift { item.keyEquivalentModifierMask = [.command, .shift] }; menu.addItem(item)
        }
        let app = submenu("VariSketch"); action(app, "О VariSketch", #selector(NSApplication.orderFrontStandardAboutPanel(_:)), target: NSApp)
        app.addItem(.separator()); action(app, "Завершить VariSketch", #selector(NSApplication.terminate(_:)), "q", target: NSApp)
        let file = submenu("Файл"); action(file, "Новый эскиз", #selector(newSketch), "n"); action(file, "Открыть…", #selector(openSketch), "o")
        action(file, "Сохранить", #selector(saveCommand), "s"); action(file, "Сохранить как…", #selector(saveAsCommand), "s", shift: true)
        let edit = submenu("Правка"); action(edit, "Отменить", #selector(undo), "z"); action(edit, "Повторить", #selector(redo), "z", shift: true)
        edit.addItem(.separator())
        for (title, selector, key) in [("Вырезать", #selector(NSText.cut(_:)), "x"), ("Копировать", #selector(NSText.copy(_:)), "c"), ("Вставить", #selector(NSText.paste(_:)), "v"), ("Выбрать всё", #selector(NSText.selectAll(_:)), "a")] {
            edit.addItem(withTitle: title, action: selector, keyEquivalent: key)
        }
        action(edit, "Удалить геометрию", #selector(deleteCommand))
        let view = submenu("Вид"); action(view, "Вписать эскиз", #selector(fitCommand))
        let help = submenu("Справка"); action(help, "Управление", #selector(showHelp)); NSApp.mainMenu = main
    }
}

final class AppDelegate: NSObject, NSApplicationDelegate {
    var controller: MainController?
    var pendingURL: URL?
    func applicationDidFinishLaunching(_ notification: Notification) {
        let controller = MainController(); self.controller = controller; controller.show(); NSApp.activate(ignoringOtherApps: true)
        if let url = pendingURL { controller.open(url, confirm: false) }
        else if let path = CommandLine.arguments.dropFirst().first, !path.hasPrefix("--") { controller.open(URL(fileURLWithPath: path), confirm: false) }
        if let index = CommandLine.arguments.firstIndex(of: "--smoke-test"), index + 1 < CommandLine.arguments.count {
            let directory = CommandLine.arguments[index + 1]
            DispatchQueue.main.asyncAfter(deadline: .now() + 1) { self.smokeTest(directory) }
        }
    }
    func application(_ sender: NSApplication, openFile filename: String) -> Bool {
        let url = URL(fileURLWithPath: filename)
        if let controller = controller { controller.open(url) } else { pendingURL = url }; return true
    }
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }
    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply { controller?.confirmSave() == false ? .terminateCancel : .terminateNow }
    private func smokeTest(_ directory: String) {
        do {
            guard let c = controller else { throw SketchError.invalid("No window") }
            c.window.setContentSize(NSSize(width: 1400, height: 900)); c.root.layoutSubtreeIfNeeded(); c.canvas.fit()
            let dir = URL(fileURLWithPath: directory); try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
            func click(_ x: Double, _ y: Double) throws {
                let location = c.canvas.convert(c.canvas.screen(x, y), to: nil)
                guard let down = NSEvent.mouseEvent(with: .leftMouseDown, location: location, modifierFlags: [], timestamp: 0, windowNumber: c.window.windowNumber, context: nil, eventNumber: 1, clickCount: 1, pressure: 1),
                      let up = NSEvent.mouseEvent(with: .leftMouseUp, location: location, modifierFlags: [], timestamp: 0, windowNumber: c.window.windowNumber, context: nil, eventNumber: 2, clickCount: 1, pressure: 0) else { throw SketchError.invalid("Mouse event failed") }
                c.canvas.mouseDown(with: down); c.canvas.mouseUp(with: up)
            }
            c.setTool(.point); try click(40, 40)
            guard c.document.sketch.points.count == 6 else { throw SketchError.invalid("Point tool failed") }
            c.setTool(.segment); try click(40, 40); try click(80, 40)
            guard c.document.sketch.points.count == 7 && c.document.sketch.segments.count == 5 else { throw SketchError.invalid("Segment tool or endpoint reuse failed") }
            c.quick(.horizontal)
            guard c.document.sketch.constraints.count == 9 else { throw SketchError.invalid("Quick horizontal failed") }
            c.activeConstraint = c.document.sketch.constraints.last!.id; c.removeConstraint()
            guard c.document.sketch.constraints.count == 8 else { throw SketchError.invalid("Constraint removal failed") }
            try c.document.replace(.rectangle()); c.canvas.clearSelection(); c.setTool(.select)
            let initial = c.document.sketch; try c.document.previewMove(5, 90, 80); c.document.commitMove(initial)
            guard abs(c.document.sketch.point(5).x - 90) < 1e-5 else { throw SketchError.invalid("Constrained drag failed") }
            c.document.undoAction(); c.refresh()
            let row = c.document.sketch.constraints.firstIndex { $0.id == 6 }!
            c.constraintsTable.selectRowIndexes(IndexSet(integer: row), byExtendingSelection: false)
            c.tableViewSelectionDidChange(Notification(name: NSTableView.selectionDidChangeNotification))
            c.dimensionField.stringValue = "150"; c.updateDimension()
            guard abs(c.document.sketch.point(2).x - 150) < 1e-5 else { throw SketchError.invalid("Dimension UI failed") }
            c.undo(); c.dirty = false; c.canvas.clearSelection(); c.activeConstraint = 0; c.refresh(); c.canvas.fit()
            func snapshot(_ name: String) throws {
                c.root.layoutSubtreeIfNeeded(); c.root.display()
                guard let bitmap = c.root.bitmapImageRepForCachingDisplay(in: c.root.bounds) else { throw SketchError.invalid("No bitmap") }
                c.root.cacheDisplay(in: c.root.bounds, to: bitmap)
                guard let png = bitmap.representation(using: .png, properties: [:]) else { throw SketchError.invalid("PNG failed") }
                try png.write(to: dir.appendingPathComponent(name))
            }
            c.notify("Готово. P5 перемещается вдоль верхней стороны. Размеры изменяются во вкладке «Связи».")
            try snapshot("macOS-preview.png")
            c.tabSelector.selectedSegment = 1; c.selectTab(c.tabSelector); try snapshot("macOS-add-constraint.png")
            c.canvas.selectedPoints = [5]; c.refresh(); c.tabSelector.selectedSegment = 2; c.selectTab(c.tabSelector); try snapshot("macOS-point-properties.png")
            c.tabSelector.selectedSegment = 0; c.selectTab(c.tabSelector)
            try c.document.sketch.save(dir.appendingPathComponent("roundtrip.vsketch"))
            try "PASS native AppKit window, mouse point/segment creation, endpoint reuse, horizontal constraint, removal, constrained drag, undo, table selection, dimension editing, JSON and canvas rendering\n".write(to: dir.appendingPathComponent("ui-smoke.txt"), atomically: true, encoding: .utf8)
            print("PASS native macOS UI smoke test"); fflush(stdout); exit(0)
        } catch { fputs("UI smoke test failed: \(error.localizedDescription)\n", stderr); exit(1) }
    }
}

@main struct VariSketchMacApp {
    static func main() {
        let application = NSApplication.shared; application.setActivationPolicy(.regular)
        let delegate = AppDelegate(); application.delegate = delegate
        withExtendedLifetime(delegate) { application.run() }
    }
}
