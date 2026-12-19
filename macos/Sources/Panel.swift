import AppKit
import ApplicationServices

// Draws the glass panel (screen map or Customize view) and handles its mouse input.
// Coordinates are the panel's own, flipped. Screen and window rects are top-left global.
final class MapPainter {
    struct Mon { var bounds: CGRect; var visible: CGRect; var primary: Bool }
    struct Item { var el: AXUIElement?; var title: String; var frame: CGRect; var icon: NSImage?; var mon: Int }
    struct Zone { var rect: CGRect; var id: String; var act: () -> Void }

    static let width: CGFloat = 620
    static let radius: CGFloat = 22

    var customize = false
    var trusted = true
    var mons: [Mon] = []
    var items: [Item] = []      // front-most first
    var zones: [Zone] = []
    var backdrop: (() -> Void)?  // offscreen renders draw their own blurred backdrop

    var mapRect = CGRect.zero
    var monRects: [CGRect] = []
    var tileRects: [CGRect] = []

    var press: Int?
    var pressZone: String?
    var hotZone: String?
    var pressPt = CGPoint.zero
    var mousePt = CGPoint.zero
    var dragging = false
    var hoverItem: Int?
    var hoverMon: Int?
    private var dry = false

    var onSwap: ((Int, Int) -> Void)?
    var onMove: ((Int, Int) -> Void)?
    var onFocus: ((Int) -> Void)?
    var onUndo: (() -> Void)?
    var onCustomize: ((Bool) -> Void)?
    var onChanged: (() -> Void)?
    var onGrant: (() -> Void)?
    var onRecord: ((String) -> Void)?
    var recording: String?                 // "back" or "last" while a new shortcut is being typed
    var keyOk: (String) -> Bool = { _ in true }
    var redraw: (() -> Void)?
    var loginEnabled: () -> Bool = { false }
    var setLogin: (Bool) -> Void = { _ in }

    // MARK: data

    func union() -> CGRect { mons.reduce(CGRect.null) { $0.union($1.bounds) } }

    func monitorOf(_ f: CGRect) -> Int {
        var best = mons.firstIndex { $0.primary } ?? 0, area: CGFloat = 0
        for (i, m) in mons.enumerated() {
            let r = m.bounds.intersection(f)
            if !r.isNull && r.width * r.height > area { area = r.width * r.height; best = i }
        }
        return best
    }

    func assignMonitors() {
        for i in items.indices { items[i].mon = monitorOf(items[i].frame) }
    }

    static let demoApps: [(String, String, NSColor, CGRect)] = [
        ("Browser — Reading list", "B", rgb(64, 136, 255), CGRect(x: 0, y: 0, width: 2560, height: 1440)),
        ("Chat", "A", rgb(28, 196, 140), CGRect(x: 2560, y: -240, width: 1080, height: 960)),
        ("Code — swappr", "C", rgb(146, 98, 255), CGRect(x: -1920, y: 180, width: 1400, height: 1080)),
        ("Notes", "N", rgb(247, 166, 30), CGRect(x: -520, y: 180, width: 520, height: 1080)),
        ("Music", "M", rgb(246, 70, 110), CGRect(x: 2560, y: 720, width: 1080, height: 960)),
    ]

    static func demoIcon(_ glyph: String, _ c: NSColor) -> NSImage {
        NSImage(size: CGSize(width: 64, height: 64), flipped: true) { r in
            Art.gradient(Art.round(r, 15), Look.mix(c, .white, 0.15), Look.mix(c, .black, 0.12), 90)
            Art.text(glyph, Fonts.ui(34, .semibold), Look.onAccent(c), r, .center)
            return true
        }
    }

    func loadDemo() {
        trusted = true
        let m: [CGRect] = [CGRect(x: -1920, y: 180, width: 1920, height: 1080),
                           CGRect(x: 0, y: 0, width: 2560, height: 1440),
                           CGRect(x: 2560, y: -240, width: 1080, height: 1920)]
        mons = m.enumerated().map { Mon(bounds: $1, visible: $1, primary: $0 == 1) }
        items = Self.demoApps.map { Item(el: nil, title: $0.0, frame: $0.3, icon: Self.demoIcon($0.1, $0.2), mon: 0) }
        assignMonitors()
        layoutMap()
    }

    func demoDrag(from a: Int, to b: Int) {
        layoutMap()
        press = a; dragging = true; hoverItem = b; hoverMon = nil
        pressPt = CGPoint(x: tileRects[a].midX, y: tileRects[a].midY)
        mousePt = CGPoint(x: tileRects[b].midX + 34, y: tileRects[b].midY - 8)
    }

    // MARK: size and layout

    var mapAreaHeight: CGFloat {
        let u = union()
        guard !u.isNull, u.width > 0, u.height > 0 else { return 160 }
        let s = min((Self.width - 48) / u.width, 240 / u.height)
        return max(120, u.height * s)
    }

    var size: CGSize {
        if customize { return CGSize(width: Self.width, height: customizeLayout(dry: true)) }
        if !trusted { return CGSize(width: Self.width, height: 250) }
        return CGSize(width: Self.width, height: 64 + 18 + mapAreaHeight + 18 + 40)
    }

    func layoutMap() {
        let u = union()
        guard !u.isNull, u.width > 0, u.height > 0 else { mapRect = .zero; monRects = []; tileRects = []; return }
        let areaW = Self.width - 48
        let s = min(areaW / u.width, 240 / u.height)
        let w = u.width * s, h = u.height * s
        let ox = 24 + (areaW - w) / 2, oy = 64 + 18 + (mapAreaHeight - h) / 2
        func map(_ r: CGRect) -> CGRect {
            CGRect(x: ox + (r.minX - u.minX) * s, y: oy + (r.minY - u.minY) * s, width: r.width * s, height: r.height * s)
        }
        mapRect = CGRect(x: ox, y: oy, width: w, height: h)
        monRects = mons.map { map($0.bounds).insetBy(dx: 4, dy: 4) }
        tileRects = items.map { it in
            let m = monRects[it.mon].insetBy(dx: 3, dy: 3)
            let r = map(it.frame).insetBy(dx: 3, dy: 3).intersection(m)
            return r.isNull ? CGRect(x: m.midX, y: m.midY, width: 0, height: 0) : r
        }
    }

    // MARK: painting

    func paint(_ b: CGRect) {
        let th = Look.cur, acc = Look.acc
        zones.removeAll()
        let shape = Art.round(b, Self.radius)
        NSGraphicsContext.saveGraphicsState()
        shape.addClip()
        if let bd = backdrop {
            bd()
            th.base.withAlphaComponent(th.glass).setFill()
        } else {
            th.tint.setFill()
        }
        shape.fill()
        if th.aurora {
            let p1 = CGPoint(x: b.minX + b.width * 0.18, y: b.minY + 8)
            NSGradient(colors: [acc.withAlphaComponent(0.42), acc.withAlphaComponent(0)])?
                .draw(fromCenter: p1, radius: 0, toCenter: p1, radius: b.width * 0.6, options: [])
            let p2 = CGPoint(x: b.maxX - b.width * 0.1, y: b.maxY)
            NSGradient(colors: [rgb(60, 200, 255, 0.22), rgb(60, 200, 255, 0)])?
                .draw(fromCenter: p2, radius: 0, toCenter: p2, radius: b.width * 0.5, options: [])
        }
        NSGradient(colors: [white(th.dark ? 0.10 : 0.35), white(0)])?
            .draw(in: CGRect(x: b.minX, y: b.minY, width: b.width, height: 80), angle: 90)
        NSGraphicsContext.restoreGraphicsState()
        Art.stroke(b, Self.radius, th.stroke, 1)
        if customize { _ = customizeLayout(dry: false) } else { paintMap(b) }
    }

    private func zone(_ r: CGRect, _ id: String, _ act: @escaping () -> Void) {
        zones.append(Zone(rect: r, id: id, act: act))
    }

    private func button(_ r: CGRect, _ id: String, _ sym: String, _ act: @escaping () -> Void) {
        zone(r, id, act)
        if dry { return }
        if hotZone == id { Art.fill(r, 9, Look.cur.tileHot) }
        Art.symbol(sym, r, Look.cur.text, 17, .medium)
    }

    private func header(_ b: CGRect, back: Bool) {
        let th = Look.cur, acc = Look.acc
        if back {
            button(CGRect(x: 14, y: 16, width: 32, height: 32), "back", "chevron.left") { [weak self] in self?.onCustomize?(false) }
            if !dry { Art.text("Customize", Fonts.ui(17, .semibold), th.text, CGRect(x: 52, y: 16, width: 300, height: 32), .left) }
        } else {
            let gear = CGRect(x: b.width - 52, y: 16, width: 32, height: 32)
            button(gear, "gear", "slider.horizontal.3") { [weak self] in self?.onCustomize?(true) }
            button(gear.offsetBy(dx: -40, dy: 0), "undo", "arrow.uturn.backward") { [weak self] in self?.onUndo?() }
            if !dry {
                let ir = CGRect(x: 20, y: 18, width: 28, height: 28)
                Art.gradient(Art.round(ir, 8), Look.mix(acc, .white, 0.15), Look.mix(acc, .black, 0.12), 90)
                Art.symbol("arrow.left.arrow.right", ir, Look.onAccent(acc), 12, .bold)
                Art.text("Swappr", Fonts.ui(17, .semibold), th.text, CGRect(x: 60, y: 16, width: 200, height: 32), .left)
            }
        }
        if !dry {
            th.line.setFill()
            CGRect(x: 20, y: 62, width: b.width - 40, height: 1).fill(using: .sourceOver)
        }
    }

    private func paintMap(_ b: CGRect) {
        let th = Look.cur, acc = Look.acc
        header(b, back: false)
        if !trusted {
            Art.symbol("lock.shield", CGRect(x: 0, y: 80, width: b.width, height: 44), th.sub, 26)
            Art.text("Swappr needs Accessibility access to see and move your windows.", Fonts.ui(14), th.text,
                     CGRect(x: 30, y: 130, width: b.width - 60, height: 22), .center)
            let br = CGRect(x: b.midX - 130, y: 174, width: 260, height: 38)
            zone(br, "grant") { [weak self] in self?.onGrant?() }
            Art.fill(br, 19, hotZone == "grant" ? Look.mix(acc, .white, 0.12) : acc)
            Art.text("Open Accessibility settings", Fonts.ui(14, .semibold), Look.onAccent(acc), br, .center)
            return
        }
        layoutMap()
        let fromMon = press.map { items[$0].mon }
        for (i, r) in monRects.enumerated() {
            let hot = dragging && hoverItem == nil && hoverMon == i && fromMon != i
            Art.fill(r, 10, hot ? acc.withAlphaComponent(0.22) : (th.dark ? black(0.16) : white(0.3)))
            Art.stroke(r, 10, hot ? acc : th.line, hot ? 1.5 : 1)
        }
        for i in items.indices.reversed() {
            let r = tileRects[i]
            if r.width < 2 || r.height < 2 { continue }
            if dragging && press == i {
                let p = Art.round(r.insetBy(dx: 1, dy: 1), 8)
                p.setLineDash([5, 4], count: 2, phase: 0)
                p.lineWidth = 1.4
                th.sub.withAlphaComponent(0.8).setStroke()
                p.stroke()
                continue
            }
            let covering = ((i + 1)..<items.count).contains { tileRects[$0].intersects(r) }
            tile(i, r, hot: dragging && hoverItem == i, solid: covering)
        }
        if dragging, let p = press {
            let src = tileRects[p]
            let w = max(96, min(src.width, 132)), h = max(80, min(src.height, 118))
            let fr = CGRect(x: mousePt.x - w / 2, y: mousePt.y - h / 2, width: w, height: h)
            NSGraphicsContext.saveGraphicsState()
            let sh = NSShadow()
            sh.shadowColor = black(0.4); sh.shadowBlurRadius = 18; sh.shadowOffset = NSSize(width: 0, height: -6)
            sh.set()
            Art.fill(fr, 9, Look.mix(th.base, th.dark ? .white : .black, 0.06))
            NSGraphicsContext.restoreGraphicsState()
            tile(p, fr, hot: false, solid: true, lifted: true)
        }
        let hint: String
        if dragging, let p = press {
            if hoverItem != nil { hint = "Drop to swap" }
            else if let m = hoverMon, m != items[p].mon { hint = "Drop to move here" }
            else { hint = "Drag onto a window or a screen" }
        } else if items.isEmpty {
            hint = "No windows to show"
        } else {
            hint = "Drag onto a window to swap  ·  onto a screen to move  ·  click to focus"
        }
        Art.text(hint, Fonts.ui(12.5), th.sub, CGRect(x: 20, y: b.height - 42, width: b.width - 40, height: 26), .center)
    }

    private func tile(_ i: Int, _ r: CGRect, hot: Bool, solid: Bool, lifted: Bool = false) {
        let th = Look.cur, acc = Look.acc
        if solid && !lifted { Art.fill(r, 8, Look.mix(th.base, th.dark ? .black : .white, 0.15)) }
        let fill = hot ? acc.withAlphaComponent(0.35) : (lifted || hotZone == "tile:\(i)" ? th.tileHot : th.tile)
        Art.fill(r, 8, fill)
        Art.stroke(r, 8, hot || lifted ? acc : th.stroke.withAlphaComponent(0.55), hot || lifted ? 1.5 : 1)
        let it = items[i]
        let isz = max(8, min(26, r.height - 12, r.width - 12))
        let showTitle = r.height >= 56 && r.width >= 64
        let iy = showTitle ? r.midY - isz / 2 - 10 : r.midY - isz / 2
        let ir = CGRect(x: r.midX - isz / 2, y: iy, width: isz, height: isz)
        if let icon = it.icon {
            icon.draw(in: ir, from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
        }
        if showTitle {
            Art.text(it.title, Fonts.ui(12.5), th.text, CGRect(x: r.minX + 6, y: iy + isz + 4, width: r.width - 12, height: 18), .center)
        }
    }

    // Builds the Customize view's zones; draws it unless dry. Returns the height it needs.
    func customizeLayout(dry d: Bool) -> CGFloat {
        let keep = zones
        dry = d
        defer { dry = false; if d { zones = keep } }
        let th = Look.cur, acc = Look.acc
        let W = Self.width, x: CGFloat = 20, w = W - 40
        header(CGRect(x: 0, y: 0, width: W, height: 0), back: true)

        func label(_ s: String, _ y: CGFloat, _ at: CGFloat? = nil) -> CGFloat {
            let lx = at ?? x
            if !dry {
                let attrs: [NSAttributedString.Key: Any] = [.font: Fonts.ui(11, .semibold), .foregroundColor: th.sub, .kern: 0.8]
                (s as NSString).draw(at: CGPoint(x: lx, y: y), withAttributes: attrs)
            }
            return y + 22
        }

        func segments(_ r: CGRect, _ labels: [String], _ sel: Int, _ id: String, _ set: @escaping (Int) -> Void) {
            if !dry { Art.fill(r, r.height / 2, th.tile) }
            let sw = r.width / CGFloat(labels.count)
            for (i, s) in labels.enumerated() {
                let sr = CGRect(x: r.minX + CGFloat(i) * sw, y: r.minY, width: sw, height: r.height).insetBy(dx: 3, dy: 3)
                let zid = "\(id):\(i)"
                zone(sr, zid) { [weak self] in set(i); self?.onChanged?() }
                if dry { continue }
                if i == sel { Art.fill(sr, sr.height / 2, acc) }
                else if hotZone == zid { Art.fill(sr, sr.height / 2, th.tileHot) }
                Art.text(s, Fonts.ui(13.5, i == sel ? .semibold : .regular), i == sel ? Look.onAccent(acc) : th.text, sr, .center)
            }
        }

        var y: CGFloat = 80
        y = label("THEME", y)
        var cx = x
        for t in Look.themes {
            let cw = Art.textWidth(t.name, Fonts.ui(14)) + 46
            let r = CGRect(x: cx, y: y, width: cw, height: 34)
            let id = "theme:\(t.name)"
            zone(r, id) { [weak self] in Settings.theme = t.name; self?.onChanged?() }
            if !dry {
                let sel = t.name == Settings.theme
                Art.fill(r, 17, sel || hotZone == id ? th.tileHot : th.tile)
                if sel { Art.stroke(r, 17, acc, 1.5) }
                let dr = CGRect(x: r.minX + 14, y: r.midY - 6, width: 12, height: 12)
                t.swatch.setFill(); NSBezierPath(ovalIn: dr).fill()
                let ring = NSBezierPath(ovalIn: dr); ring.lineWidth = 1
                (th.dark ? white(0.35) : black(0.2)).setStroke(); ring.stroke()
                Art.text(t.name, Fonts.ui(14), th.text, CGRect(x: r.minX + 33, y: r.minY, width: cw - 40, height: 34), .left)
            }
            cx += cw + 10
        }
        y += 34 + 22

        y = label("ACCENT", y)
        for (i, c) in Look.accents.enumerated() {
            let r = CGRect(x: x + 4 + CGFloat(i) * 50, y: y + 2, width: 32, height: 32)
            zone(r.insetBy(dx: -5, dy: -5), "acc:\(i)") { [weak self] in Settings.accent = i; self?.onChanged?() }
            if dry { continue }
            if i == Settings.accent {
                let ring = NSBezierPath(ovalIn: r.insetBy(dx: -4.5, dy: -4.5)); ring.lineWidth = 2
                th.text.setStroke(); ring.stroke()
            }
            let disc = NSBezierPath(ovalIn: r)
            Art.gradient(disc, Look.mix(c, .white, 0.2), Look.mix(c, .black, 0.1), 90)
            disc.lineWidth = 1
            (th.dark ? white(0.25) : black(0.18)).setStroke(); disc.stroke()
            white(0.35).setFill()
            NSBezierPath(ovalIn: CGRect(x: r.minX + 8, y: r.minY + 5, width: 11, height: 7)).fill()
        }
        y += 36 + 22

        y = label("LIP", y)
        let n = CGFloat(LipArt.styles.count), gap: CGFloat = 10, tw = (w - gap * (n - 1)) / n
        for (i, st) in LipArt.styles.enumerated() {
            let r = CGRect(x: x + CGFloat(i) * (tw + gap), y: y, width: tw, height: 108)
            let id = "lip:\(st)"
            zone(r, id) { [weak self] in Settings.lipStyle = st; self?.onChanged?() }
            if dry { continue }
            let sel = st == Settings.lipStyle
            Art.fill(r, 12, sel || hotZone == id ? th.tileHot : th.tile)
            Art.stroke(r, 12, sel ? acc : th.line, sel ? 1.5 : 1)
            let inner = CGRect(x: r.minX + 8, y: r.minY + 8, width: r.width - 16, height: 68)
            Art.fill(inner, 7, th.dark ? black(0.25) : black(0.07))
            NSGraphicsContext.saveGraphicsState()
            Art.round(inner, 7).addClip()
            LipArt.draw(st, right: false, edge: inner.minX, cy: inner.midY, k: 0.62, t: 1, open: false, theme: th, accent: acc)
            NSGraphicsContext.restoreGraphicsState()
            Art.text(st, Fonts.ui(13), sel ? th.text : th.sub, CGRect(x: r.minX, y: r.maxY - 30, width: r.width, height: 24), .center)
        }
        y += 108 + 22

        let half = (w - 20) / 2
        _ = label("SIZE", y)
        y = label("SIDE", y, x + half + 20)
        segments(CGRect(x: x, y: y, width: half, height: 36), ["Small", "Medium", "Large"], Settings.lipSize, "size") { Settings.lipSize = $0 }
        segments(CGRect(x: x + half + 20, y: y, width: half, height: 36), ["Left", "Right"], Settings.rightSide ? 1 : 0, "side") { Settings.rightSide = $0 == 1 }
        y += 36 + 22

        y = label("SWAP BADGE ON WINDOWS WHILE DRAGGING", y)
        segments(CGRect(x: x, y: y, width: w, height: 36), ["Off", "Small", "Medium", "Large"], Settings.badgeSize, "badge") { Settings.badgeSize = $0 }
        y += 36 + 18

        y = label("SHORTCUTS", y)
        func shortcutRow(_ text: String, _ which: String, _ sc: Shortcut) {
            let row = CGRect(x: x, y: y, width: w, height: 34)
            let field = CGRect(x: row.maxX - 200, y: row.minY + 1, width: 200, height: 32)
            let id = "key:\(which)"
            zone(field, id) { [weak self] in self?.onRecord?(which) }
            y += 34 + 8
            if dry { return }
            Art.text(text, Fonts.ui(14), th.text, row, .left)
            if recording == which {
                Art.fill(field, 9, acc.withAlphaComponent(th.dark ? 0.24 : 0.18))
                Art.stroke(field, 9, acc, 1.5)
                Art.text("Press keys…", Fonts.ui(13), th.text, field, .center)
                return
            }
            if hotZone == id { Art.fill(field, 9, th.tile) }
            if sc.off {
                Art.text("Off  ·  click to set  ", Fonts.ui(12.5), th.sub, field, .right)
                return
            }
            let ok = keyOk(which)
            let warn = rgb(240, 110, 90)
            var cx = field.maxX - 4
            let ch = field.height - 8
            for part in sc.parts.reversed() {
                let tw = max(ch, Art.textWidth(part, Fonts.ui(13, .medium)) + 12)
                let cap = CGRect(x: cx - tw, y: field.minY + 4, width: tw, height: ch)
                Art.fill(cap.offsetBy(dx: 0, dy: 1.5), 6, th.dark ? black(0.35) : black(0.14))
                Art.fill(cap, 6, th.dark ? th.tileHot : white(0.92))
                Art.stroke(cap, 6, ok ? th.line : warn, ok ? 1 : 1.4)
                Art.text(part, Fonts.ui(13, .medium), th.text, cap, .center)
                cx -= tw + 4
            }
            if !ok { Art.text("in use", Fonts.ui(12.5), warn, CGRect(x: cx - 70, y: field.minY, width: 64, height: field.height), .right) }
        }
        shortcutRow("Swap the last two windows", "last", Settings.keyLast)
        shortcutRow("Swap back", "back", Settings.keyBack)
        y += 6

        let row = CGRect(x: x, y: y, width: w, height: 32)
        let on = loginEnabled()
        let sw = CGRect(x: row.maxX - 48, y: row.midY - 14, width: 48, height: 28)
        zone(sw.insetBy(dx: -6, dy: -4), "login") { [weak self] in self?.setLogin(!on); self?.onChanged?() }
        if !dry {
            Art.text("Open at login", Fonts.ui(14), th.text, row, .left)
            Art.fill(sw, 14, on ? acc : (th.dark ? white(0.16) : black(0.12)))
            let kd: CGFloat = 22
            let kr = CGRect(x: on ? sw.maxX - kd - 3 : sw.minX + 3, y: sw.midY - kd / 2, width: kd, height: kd)
            NSGraphicsContext.saveGraphicsState()
            let sh = NSShadow(); sh.shadowColor = black(0.25); sh.shadowBlurRadius = 3; sh.shadowOffset = NSSize(width: 0, height: -1); sh.set()
            NSColor.white.setFill(); NSBezierPath(ovalIn: kr).fill()
            NSGraphicsContext.restoreGraphicsState()
        }
        y += 32 + 14

        if !dry {
            Art.text(recording != nil ? "Press the new shortcut  ·  Esc cancels  ·  Delete turns it off"
                                      : "Saved as you go  ·  right-click the lip to come back here", Fonts.ui(12.5), th.sub,
                     CGRect(x: x, y: y, width: w, height: 24), .center)
        }
        y += 24 + 16
        return y
    }

    // MARK: input

    func itemAt(_ p: CGPoint, except: Int? = nil) -> Int? {
        items.indices.first { $0 != except && $0 < tileRects.count && tileRects[$0].contains(p) }
    }

    func monAt(_ p: CGPoint) -> Int? { monRects.indices.first { monRects[$0].contains(p) } }
    func zoneAt(_ p: CGPoint) -> Zone? { zones.last { $0.rect.contains(p) } }

    func down(_ p: CGPoint) {
        pressPt = p; mousePt = p; dragging = false; press = nil; pressZone = nil
        if let z = zoneAt(p) { pressZone = z.id; return }
        if !customize && trusted { press = itemAt(p) }
    }

    func drag(_ p: CGPoint) {
        mousePt = p
        guard let i = press else { return }
        if !dragging && hypot(p.x - pressPt.x, p.y - pressPt.y) > 4 { dragging = true }
        if dragging {
            hoverItem = itemAt(p, except: i)
            hoverMon = hoverItem == nil ? monAt(p) : nil
            redraw?()
        }
    }

    func up(_ p: CGPoint) {
        let zid = pressZone, i = press, wasDragging = dragging, hi = hoverItem, hm = hoverMon
        press = nil; dragging = false; hoverItem = nil; hoverMon = nil; pressZone = nil
        defer { redraw?() }
        if let id = zid {
            if let z = zoneAt(p), z.id == id { z.act() }
            return
        }
        guard let i = i else { return }
        if wasDragging {
            if let j = hi { onSwap?(i, j) }
            else if let m = hm, m != items[i].mon { onMove?(i, m) }
        } else {
            onFocus?(i)
        }
    }

    func move(_ p: CGPoint) {
        var id = zoneAt(p)?.id
        if id == nil && !customize && trusted, let i = itemAt(p) { id = "tile:\(i)" }
        if id != hotZone { hotZone = id; redraw?() }
    }
}

// The glass panel window: a system blur under a view the painter draws.
final class PanelWindow: NSPanel {
    var painter = MapPainter()
    let effect = NSVisualEffectView()
    let view = DrawView()

    convenience init(painter p: MapPainter) {
        self.init(contentRect: CGRect(origin: .zero, size: p.size), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        painter = p
        isOpaque = false
        backgroundColor = .clear
        hasShadow = true
        level = .statusBar
        isFloatingPanel = true
        hidesOnDeactivate = false
        becomesKeyOnlyIfNeeded = true
        acceptsMouseMovedEvents = true
        collectionBehavior = [.canJoinAllSpaces, .transient, .ignoresCycle, .fullScreenNone]
        let root = NSView(frame: CGRect(origin: .zero, size: p.size))
        effect.frame = root.bounds
        effect.autoresizingMask = [.width, .height]
        effect.blendingMode = .behindWindow
        effect.state = .active
        view.frame = root.bounds
        view.autoresizingMask = [.width, .height]
        root.addSubview(effect)
        root.addSubview(view)
        contentView = root
        view.drawer = { [weak self] b in self?.painter.paint(b) }
        view.onDown = { [weak self] pt in self?.painter.down(pt) }
        view.onDrag = { [weak self] pt in self?.painter.drag(pt) }
        view.onUp = { [weak self] pt in self?.painter.up(pt) }
        view.onMove = { [weak self] pt in self?.painter.move(pt) }
        p.redraw = { [weak self] in self?.view.needsDisplay = true }
        relook()
    }

    var allowKey = false   // true only while a shortcut is being typed
    override var canBecomeKey: Bool { allowKey }
    override var canBecomeMain: Bool { false }

    func relook() {
        let th = Look.cur
        effect.material = th.dark ? .hudWindow : .popover
        effect.appearance = NSAppearance(named: th.dark ? .darkAqua : .aqua)
        effect.maskImage = Art.mask(painter.size, MapPainter.radius)
        view.needsDisplay = true
        invalidateShadow()
    }
}

// The handle on the edge of the main screen.
final class LipWindow: NSPanel {
    let view = DrawView()
    var t: CGFloat = 0
    var target: CGFloat = 0
    var open = false { didSet { view.needsDisplay = true } }
    var anim: Timer?
    var downY: CGFloat?
    var startY: CGFloat = 0
    var moved = false
    var onClick: (() -> Void)?
    var onRight: (() -> Void)?
    var onMoved: (() -> Void)?

    static func create() -> LipWindow {
        let w = LipWindow(contentRect: CGRect(x: 0, y: 0, width: 40, height: 100), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        w.setup()
        return w
    }

    private func setup() {
        isOpaque = false
        backgroundColor = .clear
        hasShadow = false
        level = .statusBar
        isFloatingPanel = true
        hidesOnDeactivate = false
        becomesKeyOnlyIfNeeded = true
        collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle, .fullScreenNone]
        contentView = view
        view.drawer = { [weak self] b in self?.paint(b) }
        view.onHover = { [weak self] inside in self?.animate(to: inside ? 1 : 0) }
        view.onDown = { [weak self] _ in self?.down() }
        view.onDrag = { [weak self] _ in self?.dragged() }
        view.onUp = { [weak self] _ in self?.up() }
        view.onRight = { [weak self] _ in self?.onRight?() }
    }

    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }

    func paint(_ b: CGRect) {
        NSColor.clear.set()
        b.fill(using: .copy)
        black(0.004).setFill()   // nearly invisible, so the whole strip takes clicks
        b.fill(using: .sourceOver)
        let right = Settings.rightSide
        LipArt.draw(Settings.lipStyle, right: right, edge: right ? b.width : 0, cy: b.midY, k: Look.sizeFactor,
                    t: t, open: open, theme: Look.cur, accent: Look.acc)
    }

    func relayout() {
        guard let scr = NSScreen.screens.first else { return }
        let m = LipArt.maxSize(Settings.lipStyle, Look.sizeFactor)
        let w = ceil(m.width + 10), h = ceil(m.height + 24)
        let vf = scr.visibleFrame
        let cy = min(vf.maxY - h / 2, max(vf.minY + h / 2, vf.maxY - CGFloat(Settings.lipY) * vf.height))
        let x = Settings.rightSide ? scr.frame.maxX - w : scr.frame.minX
        setFrame(CGRect(x: x, y: cy - h / 2, width: w, height: h), display: true)
        view.needsDisplay = true
    }

    func animate(to v: CGFloat) {
        target = v
        if anim != nil { return }
        anim = Timer.scheduledTimer(withTimeInterval: 1.0 / 60, repeats: true) { [weak self] tm in
            guard let s = self else { tm.invalidate(); return }
            let d = s.target - s.t
            if abs(d) < 0.02 { s.t = s.target; tm.invalidate(); s.anim = nil } else { s.t += d * 0.22 }
            s.view.needsDisplay = true
        }
    }

    private func down() { downY = NSEvent.mouseLocation.y; startY = frame.minY; moved = false }

    private func dragged() {
        guard let d = downY, let scr = NSScreen.screens.first else { return }
        let dy = NSEvent.mouseLocation.y - d
        if !moved && abs(dy) < 3 { return }
        moved = true
        let vf = scr.visibleFrame
        let y = min(vf.maxY - frame.height, max(vf.minY, startY + dy))
        setFrameOrigin(CGPoint(x: frame.minX, y: y))
        onMoved?()
    }

    private func up() {
        defer { downY = nil }
        if moved, let scr = NSScreen.screens.first {
            let vf = scr.visibleFrame
            Settings.lipY = Double((vf.maxY - frame.midY) / vf.height)
        } else {
            onClick?()
        }
    }
}

enum BadgeArt {
    static func draw(center c: CGPoint, size: CGFloat, hot: Bool, accent acc: NSColor) {
        let d = hot ? size * 1.1 : size
        let r = CGRect(x: c.x - d / 2, y: c.y - d / 2, width: d, height: d)
        NSGraphicsContext.saveGraphicsState()
        let sh = NSShadow()
        sh.shadowColor = black(0.38); sh.shadowBlurRadius = d * 0.16; sh.shadowOffset = NSSize(width: 0, height: -d * 0.05)
        sh.set()
        acc.setFill()
        NSBezierPath(ovalIn: r).fill()
        NSGraphicsContext.restoreGraphicsState()
        Art.gradient(NSBezierPath(ovalIn: r), Look.mix(acc, .white, hot ? 0.24 : 0.12), Look.mix(acc, .black, 0.1), 90)
        let ring = NSBezierPath(ovalIn: r.insetBy(dx: d * 0.06, dy: d * 0.06))
        ring.lineWidth = max(1.5, d * 0.025)
        white(hot ? 0.9 : 0.6).setStroke()
        ring.stroke()
        Art.symbol("arrow.left.arrow.right", r, Look.onAccent(acc), d * 0.34, .bold)
    }
}

// The round drop target shown over a window while another window is dragged.
final class BadgeWindow: NSPanel {
    let view = DrawView()
    var size: CGFloat = 84
    var center = CGPoint.zero   // AppKit global coordinates
    var target: AXUIElement?
    var hot = false { didSet { if hot != oldValue { view.needsDisplay = true } } }

    convenience init(center c: CGPoint, size s: CGFloat) {
        let box = ceil(s * 1.5)
        self.init(contentRect: CGRect(x: c.x - box / 2, y: c.y - box / 2, width: box, height: box),
                  styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        size = s
        center = c
        isOpaque = false
        backgroundColor = .clear
        hasShadow = false
        ignoresMouseEvents = true
        level = .statusBar
        hidesOnDeactivate = false
        collectionBehavior = [.canJoinAllSpaces, .transient, .ignoresCycle]
        contentView = view
        view.drawer = { [weak self] b in
            guard let me = self else { return }
            NSColor.clear.set()
            b.fill(using: .copy)
            BadgeArt.draw(center: CGPoint(x: b.midX, y: b.midY), size: me.size, hot: me.hot, accent: Look.acc)
        }
    }

    func contains(_ p: CGPoint) -> Bool { hypot(p.x - center.x, p.y - center.y) <= size * 0.62 }
}
