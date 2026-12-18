import AppKit

// Settings live in UserDefaults. `persist = false` keeps tests and renders from touching them.
enum Settings {
    static var persist = true
    private static var loading = false
    private static let d = UserDefaults.standard

    static var lipY: Double = 0.35 { didSet { save() } }
    static var theme = "Glass" { didSet { save() } }
    static var accent = 0 { didSet { save() } }
    static var lipStyle = "Island" { didSet { save() } }
    static var lipSize = 1 { didSet { save() } }       // 0 small, 1 medium, 2 large
    static var rightSide = false { didSet { save() } }
    static var badgeSize = 3 { didSet { save() } }     // 0 off (swap only from the map), 1 small, 2 medium, 3 large

    static var badgePoints: CGFloat { badgeSize == 1 ? 46 : (badgeSize == 2 ? 64 : 84) }

    static func load() {
        loading = true
        defer { loading = false }
        if let v = d.object(forKey: "lipY") as? Double { lipY = min(1, max(0, v)) }
        if let v = d.string(forKey: "theme") { theme = v }
        if let v = d.object(forKey: "accent") as? Int { accent = v }
        if let v = d.string(forKey: "lip") { lipStyle = v }
        if let v = d.object(forKey: "size") as? Int { lipSize = min(2, max(0, v)) }
        if let v = d.object(forKey: "right") as? Bool { rightSide = v }
        if let v = d.object(forKey: "badge") as? Int { badgeSize = min(3, max(0, v)) }
    }

    static func save() {
        guard persist && !loading else { return }
        d.set(lipY, forKey: "lipY")
        d.set(theme, forKey: "theme")
        d.set(accent, forKey: "accent")
        d.set(lipStyle, forKey: "lip")
        d.set(lipSize, forKey: "size")
        d.set(rightSide, forKey: "right")
        d.set(badgeSize, forKey: "badge")
    }
}

func rgb(_ r: Int, _ g: Int, _ b: Int, _ a: CGFloat = 1) -> NSColor {
    NSColor(srgbRed: CGFloat(r) / 255, green: CGFloat(g) / 255, blue: CGFloat(b) / 255, alpha: a)
}

func white(_ a: CGFloat) -> NSColor { NSColor(srgbRed: 1, green: 1, blue: 1, alpha: a) }
func black(_ a: CGFloat) -> NSColor { NSColor(srgbRed: 0, green: 0, blue: 0, alpha: a) }

struct Theme {
    let name: String
    let dark: Bool
    let tint: NSColor      // laid over the system blur
    let base: NSColor      // stands in for the blur in offscreen renders
    let text: NSColor
    let sub: NSColor
    let tile: NSColor
    let tileHot: NSColor
    let line: NSColor
    let stroke: NSColor
    let swatch: NSColor
    var aurora = false
    var glass: CGFloat = 0.5   // how strongly `base` covers the blurred backdrop in offscreen renders
}

enum Look {
    static let themes: [Theme] = [
        Theme(name: "Glass", dark: true, tint: rgb(18, 18, 26, 0.28), base: rgb(44, 44, 56), text: rgb(246, 246, 250), sub: rgb(170, 174, 190),
              tile: white(0.12), tileHot: white(0.22), line: white(0.16), stroke: white(0.3), swatch: rgb(70, 74, 92)),
        Theme(name: "Frost", dark: false, tint: rgb(250, 250, 253, 0.35), base: rgb(232, 233, 240), text: rgb(20, 20, 28), sub: rgb(92, 96, 112),
              tile: white(0.45), tileHot: white(0.75), line: black(0.13), stroke: white(0.6), swatch: rgb(238, 240, 246)),
        Theme(name: "Midnight", dark: true, tint: rgb(10, 16, 40, 0.55), base: rgb(22, 30, 62), text: rgb(236, 240, 255), sub: rgb(140, 154, 196),
              tile: rgb(140, 170, 255, 0.13), tileHot: rgb(140, 170, 255, 0.24), line: rgb(150, 180, 255, 0.2), stroke: rgb(150, 180, 255, 0.26), swatch: rgb(24, 36, 82), glass: 0.62),
        Theme(name: "Obsidian", dark: true, tint: rgb(10, 10, 12, 0.9), base: rgb(12, 12, 14), text: rgb(240, 240, 242), sub: rgb(140, 140, 150),
              tile: white(0.09), tileHot: white(0.17), line: white(0.12), stroke: white(0.17), swatch: rgb(10, 10, 12), glass: 0.92),
        Theme(name: "Aurora", dark: true, tint: rgb(16, 14, 28, 0.3), base: rgb(40, 34, 60), text: rgb(246, 246, 250), sub: rgb(176, 176, 196),
              tile: white(0.12), tileHot: white(0.22), line: white(0.17), stroke: white(0.32), swatch: rgb(120, 84, 214), aurora: true),
    ]

    static let accentNames = ["Coral", "Azure", "Violet", "Mint", "Amber", "Rose", "Pearl"]
    static let accents: [NSColor] = [
        rgb(232, 96, 82), rgb(64, 136, 255), rgb(146, 98, 255), rgb(28, 196, 140),
        rgb(247, 166, 30), rgb(246, 70, 110), rgb(228, 232, 240),
    ]

    static var cur: Theme { themes.first { $0.name == Settings.theme } ?? themes[0] }
    static var acc: NSColor { accents[accents.indices.contains(Settings.accent) ? Settings.accent : 0] }
    static var sizeFactor: CGFloat { Settings.lipSize == 0 ? 0.8 : (Settings.lipSize == 2 ? 1.3 : 1) }

    static func onAccent(_ c: NSColor) -> NSColor {
        let s = c.usingColorSpace(.sRGB) ?? c
        let l = 0.299 * s.redComponent + 0.587 * s.greenComponent + 0.114 * s.blueComponent
        return l > 0.66 ? rgb(22, 22, 28) : .white
    }

    static func mix(_ a: NSColor, _ b: NSColor, _ t: CGFloat) -> NSColor {
        a.blended(withFraction: max(0, min(1, t)), of: b) ?? a
    }
}

// Drawing helpers. Every view that uses them is flipped (y grows downward).
enum Art {
    static func round(_ r: CGRect, _ rad: CGFloat) -> NSBezierPath {
        let rr = max(0, min(rad, min(r.width, r.height) / 2))
        return NSBezierPath(roundedRect: r, xRadius: rr, yRadius: rr)
    }

    static func fill(_ r: CGRect, _ rad: CGFloat, _ c: NSColor) {
        c.setFill()
        round(r, rad).fill()
    }

    static func stroke(_ r: CGRect, _ rad: CGFloat, _ c: NSColor, _ w: CGFloat) {
        c.setStroke()
        let p = round(r.insetBy(dx: w / 2, dy: w / 2), rad)
        p.lineWidth = w
        p.stroke()
    }

    static func text(_ s: String, _ f: NSFont, _ c: NSColor, _ r: CGRect, _ align: NSTextAlignment) {
        let ps = NSMutableParagraphStyle()
        ps.alignment = align
        ps.lineBreakMode = .byTruncatingTail
        let attrs: [NSAttributedString.Key: Any] = [.font: f, .foregroundColor: c, .paragraphStyle: ps]
        let h = ceil(f.ascender - f.descender + f.leading)
        (s as NSString).draw(with: CGRect(x: r.minX, y: r.midY - h / 2, width: r.width, height: h),
                             options: [.usesLineFragmentOrigin, .truncatesLastVisibleLine], attributes: attrs)
    }

    static func textWidth(_ s: String, _ f: NSFont) -> CGFloat {
        ceil((s as NSString).size(withAttributes: [.font: f]).width)
    }

    static func symbol(_ name: String, _ r: CGRect, _ c: NSColor, _ pt: CGFloat, _ weight: NSFont.Weight = .semibold) {
        guard let img = NSImage(systemSymbolName: name, accessibilityDescription: nil) else { return }
        let cfg = NSImage.SymbolConfiguration(pointSize: pt, weight: weight).applying(NSImage.SymbolConfiguration(paletteColors: [c]))
        guard let i = img.withSymbolConfiguration(cfg) else { return }
        let s = i.size
        i.draw(in: CGRect(x: r.midX - s.width / 2, y: r.midY - s.height / 2, width: s.width, height: s.height),
               from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
    }

    static func gradient(_ path: NSBezierPath, _ a: NSColor, _ b: NSColor, _ angle: CGFloat) {
        NSGradient(starting: a, ending: b)?.draw(in: path, angle: angle)
    }

    // A rounded-rect mask for NSVisualEffectView.
    static func mask(_ size: CGSize, _ radius: CGFloat) -> NSImage {
        let img = NSImage(size: size, flipped: false) { r in
            NSColor.black.setFill()
            NSBezierPath(roundedRect: r, xRadius: radius, yRadius: radius).fill()
            return true
        }
        img.capInsets = NSEdgeInsets(top: radius, left: radius, bottom: radius, right: radius)
        img.resizingMode = .stretch
        return img
    }

    static let menuIcon: NSImage = {
        let img = NSImage(systemSymbolName: "arrow.left.arrow.right", accessibilityDescription: "Swappr") ?? NSImage()
        img.isTemplate = true
        return img
    }()
}

enum Fonts {
    static func ui(_ size: CGFloat, _ weight: NSFont.Weight = .regular) -> NSFont {
        NSFont.systemFont(ofSize: size, weight: weight)
    }
}

// A flipped view that draws and handles the mouse through closures.
class DrawView: NSView {
    var drawer: ((CGRect) -> Void)?
    var onDown: ((CGPoint) -> Void)?
    var onDrag: ((CGPoint) -> Void)?
    var onUp: ((CGPoint) -> Void)?
    var onMove: ((CGPoint) -> Void)?
    var onRight: ((CGPoint) -> Void)?
    var onHover: ((Bool) -> Void)?

    override var isFlipped: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func draw(_ dirtyRect: NSRect) { drawer?(bounds) }

    private func pt(_ e: NSEvent) -> CGPoint { convert(e.locationInWindow, from: nil) }
    override func mouseDown(with e: NSEvent) { onDown?(pt(e)) }
    override func mouseDragged(with e: NSEvent) { onDrag?(pt(e)) }
    override func mouseUp(with e: NSEvent) { onUp?(pt(e)) }
    override func mouseMoved(with e: NSEvent) { onMove?(pt(e)) }
    override func rightMouseDown(with e: NSEvent) { onRight?(pt(e)) }
    override func mouseEntered(with e: NSEvent) { onHover?(true) }
    override func mouseExited(with e: NSEvent) { onHover?(false); onMove?(CGPoint(x: -999, y: -999)) }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        trackingAreas.forEach { removeTrackingArea($0) }
        addTrackingArea(NSTrackingArea(rect: bounds, options: [.mouseEnteredAndExited, .mouseMoved, .activeAlways, .inVisibleRect], owner: self, userInfo: nil))
    }
}

// Lip shapes. edge = the screen edge x, cy = centre y, k = scale, t = 0 idle .. 1 hovered.
enum LipArt {
    static let styles = ["Island", "Pill", "Tab", "Dot", "Line"]

    static func maxSize(_ st: String, _ k: CGFloat) -> CGSize {
        switch st {
        case "Island": return CGSize(width: 28 * k, height: 90 * k)
        case "Dot": return CGSize(width: 22 * k, height: 24 * k)
        case "Tab": return CGSize(width: 18 * k, height: 56 * k)
        case "Line": return CGSize(width: 8 * k, height: 100 * k)
        default: return CGSize(width: 11 * k, height: 72 * k)
        }
    }

    private static func l(_ a: CGFloat, _ b: CGFloat, _ t: CGFloat) -> CGFloat { a + (b - a) * t }

    static func draw(_ st: String, right: Bool, edge: CGFloat, cy: CGFloat, k: CGFloat, t: CGFloat, open: Bool, theme th: Theme, accent acc: NSColor) {
        let dir: CGFloat = right ? -1 : 1
        let on = Look.onAccent(acc)
        let glassFill = th.dark ? rgb(28, 28, 38, 0.86) : rgb(250, 250, 253, 0.9)
        let glassLine = th.dark ? white(0.28) : black(0.16)
        let lit = max(t, open ? 1 : 0)

        switch st {
        case "Island":
            let w = l(15, 22, t) * k, h = l(60, 86, t) * k, gap = l(3, 4, t) * k
            let r = CGRect(x: right ? edge - gap - w : edge + gap, y: cy - h / 2, width: w, height: h)
            if lit > 0.01 {
                Art.stroke(r.insetBy(dx: -2.5 * k, dy: -2.5 * k), w / 2 + 2.5 * k, acc.withAlphaComponent((open ? 0.67 : 0.28) * lit), 1.5 * k)
            }
            let p = Art.round(r, w / 2)
            Art.gradient(p, rgb(22, 22, 28), rgb(4, 4, 6), 0)
            white(0.18).setStroke()
            p.lineWidth = 1
            p.stroke()
            let dd = 4.6 * k
            acc.withAlphaComponent(l(0.6, 1, lit)).setFill()
            NSBezierPath(ovalIn: CGRect(x: r.midX - dd / 2, y: r.minY + w / 2 - dd / 2 + 1.5 * k, width: dd, height: dd)).fill()
            if t > 0.05 && w >= 14 {
                Art.symbol("arrow.left.arrow.right", CGRect(x: r.minX, y: cy + 5 * k - w / 2, width: w, height: w), white(0.92 * t), w * 0.42, .bold)
            }
        case "Dot":
            let d = l(10, 15, t) * k, gap = 5 * k
            let cx = edge + dir * (gap + d / 2)
            for i in stride(from: 3, through: 1, by: -1) {
                let gd = d + CGFloat(i) * 4.5 * k * (0.5 + t * 0.5)
                acc.withAlphaComponent((0.04 + 0.09 * t) / CGFloat(i)).setFill()
                NSBezierPath(ovalIn: CGRect(x: cx - gd / 2, y: cy - gd / 2, width: gd, height: gd)).fill()
            }
            acc.setFill()
            NSBezierPath(ovalIn: CGRect(x: cx - d / 2, y: cy - d / 2, width: d, height: d)).fill()
            white(0.35).setFill()
            NSBezierPath(ovalIn: CGRect(x: cx - d * 0.28, y: cy - d * 0.38, width: d * 0.42, height: d * 0.3)).fill()
            if open {
                let od = d + 6 * k
                let ring = NSBezierPath(ovalIn: CGRect(x: cx - od / 2, y: cy - od / 2, width: od, height: od))
                (th.dark ? white(0.86) : rgb(30, 30, 40, 0.86)).setStroke()
                ring.lineWidth = 1.4 * k
                ring.stroke()
            }
        case "Tab":
            let w = l(12, 16, t) * k, h = l(44, 54, t) * k, rad = 8 * k
            let r = right ? CGRect(x: edge - w, y: cy - h / 2, width: w + rad, height: h)
                          : CGRect(x: edge - rad, y: cy - h / 2, width: w + rad, height: h)
            Art.fill(r, rad, open ? acc : glassFill)
            Art.stroke(r, rad, open ? white(0.35) : glassLine, 1)
            let cx = edge + dir * w / 2
            let pointLeft = right != open
            let c = open ? on : Look.mix(th.dark ? rgb(170, 170, 185) : rgb(110, 110, 125), acc, t)
            Art.symbol(pointLeft ? "chevron.left" : "chevron.right", CGRect(x: cx - 7 * k, y: cy - 7 * k, width: 14 * k, height: 14 * k), c, 9 * k, .bold)
        case "Line":
            let w = l(3, 4.5, t) * k, h = l(80, 98, t) * k
            let r = CGRect(x: edge - w, y: cy - h / 2, width: w * 2, height: h)
            if lit > 0.01 {
                let gl = r.insetBy(dx: -3.5 * k, dy: -3 * k)
                Art.fill(gl, gl.width / 2, acc.withAlphaComponent(0.27 * lit))
            }
            Art.fill(r, w, acc.withAlphaComponent(l(0.75, 1, t)))
        default: // Pill
            let w = l(5, 9, t) * k, h = l(56, 70, t) * k
            let r = CGRect(x: edge - w, y: cy - h / 2, width: w * 2, height: h)
            Art.fill(r, w, open ? acc : glassFill)
            Art.stroke(r, w, open ? white(0.35) : glassLine, 1)
            if t > 0.05 {
                let x = edge + dir * w / 2
                let p = NSBezierPath()
                p.move(to: CGPoint(x: x, y: cy - h * 0.16))
                p.line(to: CGPoint(x: x, y: cy + h * 0.16))
                p.lineWidth = max(1.5, 2 * k)
                p.lineCapStyle = .round
                (open ? on : acc).withAlphaComponent(t).setStroke()
                p.stroke()
            }
        }
    }
}
