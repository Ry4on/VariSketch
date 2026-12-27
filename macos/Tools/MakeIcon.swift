import AppKit
import Foundation

let destination = URL(fileURLWithPath: CommandLine.arguments[1])
try FileManager.default.createDirectory(at: destination, withIntermediateDirectories: true)
for size in [16, 32, 128, 256, 512] {
    for factor in [1, 2] {
        let pixels = size * factor
        let representation = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: pixels, pixelsHigh: pixels, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
        NSGraphicsContext.saveGraphicsState(); NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: representation)
        let edge = CGFloat(pixels), inset = edge * 0.06
        NSColor(calibratedRed: 0.07, green: 0.13, blue: 0.21, alpha: 1).setFill()
        NSBezierPath(roundedRect: NSRect(x: inset, y: inset, width: edge - inset * 2, height: edge - inset * 2), xRadius: edge * 0.2, yRadius: edge * 0.2).fill()
        let a = NSPoint(x: edge * 0.25, y: edge * 0.30), b = NSPoint(x: edge * 0.75, y: edge * 0.30), c = NSPoint(x: edge * 0.68, y: edge * 0.74)
        let path = NSBezierPath(); path.move(to: b); path.line(to: a); path.line(to: c); path.lineWidth = edge * 0.065; path.lineCapStyle = .round
        NSColor(calibratedRed: 0.12, green: 0.80, blue: 0.65, alpha: 1).setStroke(); path.stroke()
        NSColor.white.setFill(); for p in [a, b, c] { NSBezierPath(ovalIn: NSRect(x: p.x - edge * 0.04, y: p.y - edge * 0.04, width: edge * 0.08, height: edge * 0.08)).fill() }
        NSGraphicsContext.restoreGraphicsState()
        let suffix = factor == 2 ? "@2x" : ""
        try representation.representation(using: .png, properties: [:])!.write(to: destination.appendingPathComponent("icon_\(size)x\(size)\(suffix).png"))
    }
}
