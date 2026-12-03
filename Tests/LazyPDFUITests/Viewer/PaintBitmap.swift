#if canImport(SwiftUI)
#if os(macOS)
import AppKit

// A view drawn at one pixel per point whatever the screen or session, unlike cacheDisplay, which follows the backing scale.
@MainActor
func paintedBitmap(_ view: NSView, in area: NSRect) -> NSBitmapImageRep? {
    guard let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: Int(area.width), pixelsHigh: Int(area.height),
                                     bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                                     colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0),
          let context = NSGraphicsContext(bitmapImageRep: rep) else { return nil }
    rep.size = area.size
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = context
    NSColor.white.setFill()
    NSRect(origin: .zero, size: area.size).fill()
    view.displayIgnoringOpacity(area, in: context)
    NSGraphicsContext.restoreGraphicsState()
    return rep
}
#endif
#endif
