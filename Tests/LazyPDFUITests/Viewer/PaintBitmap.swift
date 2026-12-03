#if canImport(SwiftUI)
#if os(macOS)
import AppKit

// A view drawn at one pixel per point (only the dirty rectangle of it, if given) whatever the screen or session, unlike cacheDisplay, which follows the backing scale.
@MainActor
func paintedBitmap(_ view: NSView, in area: NSRect, dirty: NSRect? = nil) -> NSBitmapImageRep? {
    guard let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: Int(area.width), pixelsHigh: Int(area.height),
                                     bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                                     colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0),
          let base = NSGraphicsContext(bitmapImageRep: rep) else { return nil }
    rep.size = area.size
    // Top-left origin like the view's own flipped coordinates, so a dirty rectangle lands where it says.
    base.cgContext.translateBy(x: 0, y: area.height)
    base.cgContext.scaleBy(x: 1, y: -1)
    let context = NSGraphicsContext(cgContext: base.cgContext, flipped: true)
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = context
    NSColor.white.setFill()
    NSRect(origin: .zero, size: area.size).fill()
    view.displayIgnoringOpacity(dirty ?? area, in: context)
    NSGraphicsContext.restoreGraphicsState()
    return rep
}
#endif
#endif
