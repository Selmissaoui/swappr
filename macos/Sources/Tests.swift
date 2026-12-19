import AppKit
import CoreImage

// Offscreen drawing into a flipped context, the same way the views draw.
enum Render {
    static func image(_ size: CGSize, scale: CGFloat = 1, _ draw: () -> Void) -> CGImage {
        let w = max(1, Int(size.width * scale)), h = max(1, Int(size.height * scale))
        let ctx = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0,
                            space: CGColorSpace(name: CGColorSpace.sRGB)!,
                            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
        ctx.scaleBy(x: scale, y: scale)
        ctx.translateBy(x: 0, y: size.height)
        ctx.scaleBy(x: 1, y: -1)
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(cgContext: ctx, flipped: true)
        draw()
        NSGraphicsContext.restoreGraphicsState()
        return ctx.makeImage()!
    }

    static func draw(_ img: CGImage, in r: CGRect) {
        NSImage(cgImage: img, size: r.size).draw(in: r, from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
    }

    static func blur(_ img: CGImage, _ sigma: CGFloat, saturation: CGFloat = 1.5) -> CGImage {
        let src = CIImage(cgImage: img)
        let out = src.clampedToExtent()
            .applyingGaussianBlur(sigma: Double(sigma))
            .applyingFilter("CIColorControls", parameters: [kCIInputSaturationKey: saturation])
            .cropped(to: src.extent)
        return CIContext(options: nil).createCGImage(out, from: src.extent) ?? img
    }

    static func save(_ img: CGImage, _ path: String) {
        let rep = NSBitmapImageRep(cgImage: img)
        if let data = rep.representation(using: .png, properties: [:]) {
            try? data.write(to: URL(fileURLWithPath: path))
        }
    }

    static func inkPixels(_ img: CGImage) -> Int {
        let w = img.width, h = img.height
        var data = [UInt8](repeating: 0, count: w * h * 4)
        data.withUnsafeMutableBytes { buf in
            if let ctx = CGContext(data: buf.baseAddress, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4,
                                   space: CGColorSpace(name: CGColorSpace.sRGB)!,
                                   bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) {
                ctx.draw(img, in: CGRect(x: 0, y: 0, width: w, height: h))
            }
        }
        var n = 0
        for i in stride(from: 3, to: data.count, by: 4) where data[i] > 40 { n += 1 }
        return n
    }
}

enum SelfTest {
    static var lines: [String] = []
    static var fails = 0

    static func check(_ ok: Bool, _ what: String) {
        lines.append((ok ? "  PASS " : "  FAIL ") + what)
        if !ok { fails += 1 }
    }

    static func center(_ r: CGRect) -> CGPoint { CGPoint(x: r.midX, y: r.midY) }

    static func run(dir: String) -> Int32 {
        Settings.persist = false
        lines = ["Swappr macOS self-test"]

        lines.append("settings:")
        for (s, e) in [(1, 46), (2, 64), (3, 84)] {
            Settings.badgeSize = s
            check(Settings.badgePoints == CGFloat(e), "badge size \(s) is \(e) pt")
        }
        Settings.badgeSize = 0
        check(!DragWatcher.enabled, "badge Off turns the drag badges off")
        Settings.badgeSize = 3
        check(DragWatcher.enabled, "badge Large turns them on")

        lines.append("shortcuts:")
        check(Shortcut.defaultBack.name == "⌃⌥S" && Shortcut.defaultLast.name == "⌃⌥X", "defaults are ⌃⌥S and ⌃⌥X")
        let k = Shortcut(code: 123, mods: 0x1300, label: "←")
        check(Shortcut.parse(k.stored) == k, "a shortcut survives the settings")
        check(Shortcut.parse("junk") == nil && Shortcut.parse(Shortcut.none.stored)?.off == true, "broken or off settings read back safely")
        check(Shortcut.decide(keyCode: 53, flags: [], chars: nil).0 == 0, "Esc cancels")
        check(Shortcut.decide(keyCode: 51, flags: [], chars: nil).0 == 2, "Delete turns the shortcut off")
        check(Shortcut.decide(keyCode: 0, flags: [.shift], chars: "a").0 == -1, "⇧A alone is refused")
        let f5 = Shortcut.decide(keyCode: 96, flags: [], chars: nil)
        check(f5.0 == 1 && f5.1.name == "F5", "F5 alone is fine")
        let ck = Shortcut.decide(keyCode: 40, flags: [.control, .option], chars: "k")
        check(ck.0 == 1 && ck.1.name == "⌃⌥K", "⌃⌥K is recorded as ⌃⌥K (\(ck.1.name))")
        let hk = Hotkey()
        hk.install()
        check(hk.register(9, Shortcut(code: 111, mods: 0x1A00, label: "F12")), "a global shortcut can be registered")
        hk.unregister(9)

        lines.append("geometry:")
        let r = CGRect(x: 10, y: 20, width: 300, height: 200)
        check(Geo.flip(Geo.flip(r, 900), 900) == r, "coordinate flip round-trips")
        check(Geo.flip(r, 900) == CGRect(x: 10, y: 680, width: 300, height: 200), "coordinate flip lands right")

        lines.append("lips:")
        for st in LipArt.styles {
            for (t, open) in [(CGFloat(0), false), (CGFloat(1), false), (CGFloat(1), true)] {
                let img = Render.image(CGSize(width: 60, height: 140)) {
                    LipArt.draw(st, right: false, edge: 0, cy: 70, k: 1, t: t, open: open, theme: Look.cur, accent: Look.acc)
                }
                check(Render.inkPixels(img) > 20, "lip \(st) draws (hover \(t), open \(open))")
            }
        }
        let badge = Render.image(CGSize(width: 130, height: 130)) {
            BadgeArt.draw(center: CGPoint(x: 65, y: 65), size: 84, hot: true, accent: Look.acc)
        }
        check(Render.inkPixels(badge) > 4000, "swap badge draws")

        lines.append("screen map:")
        let p = MapPainter()
        p.loadDemo()
        let ms = p.size
        _ = Render.image(ms) { p.paint(CGRect(origin: .zero, size: ms)) }
        check(p.zones.count == 2, "header has undo and customize buttons (\(p.zones.count))")
        check(p.items.count == 5 && p.tileRects.count == 5, "map shows all 5 windows")
        check(p.tileRects.allSatisfy { p.mapRect.insetBy(dx: -1, dy: -1).contains($0) && $0.width > 8 && $0.height > 8 },
              "every window tile sits inside the map")
        let mons = p.items.map { $0.mon }
        check(mons == [1, 2, 0, 0, 2], "windows land on the right screens \(mons)")
        check(!p.tileRects[2].intersects(p.tileRects[3]), "side-by-side windows don't overlap")

        let chat = 1, browser = 0, code = 2
        var swapped: (Int, Int)?
        var moved: (Int, Int)?
        var focused: Int?
        p.onSwap = { swapped = ($0, $1) }
        p.onMove = { moved = ($0, $1) }
        p.onFocus = { focused = $0 }
        let c = center(p.tileRects[chat]), bc = center(p.tileRects[browser])
        p.down(c); p.drag(CGPoint(x: c.x + 10, y: c.y)); p.drag(bc)
        check(p.dragging && p.hoverItem == browser, "dragging Chat over Browser targets Browser")
        p.up(bc)
        check(swapped?.0 == chat && swapped?.1 == browser, "dropping Chat on Browser swaps them")
        let rim = CGPoint(x: p.monRects[1].minX + 1.5, y: p.monRects[1].minY + 1.5)
        let cc = center(p.tileRects[code])
        p.down(cc); p.drag(CGPoint(x: cc.x + 12, y: cc.y)); p.drag(rim)
        check(p.hoverItem == nil && p.hoverMon == 1, "dragging Code onto the main screen targets that screen")
        p.up(rim)
        check(moved?.0 == code && moved?.1 == 1, "dropping on a screen moves the window there")
        p.down(bc); p.up(bc)
        check(focused == browser, "a click focuses the window")

        lines.append("customize:")
        p.customize = true
        let cs = p.size
        _ = Render.image(cs) { p.paint(CGRect(origin: .zero, size: cs)) }
        let expected = 1 + Look.themes.count + Look.accents.count + LipArt.styles.count + 3 + 2 + 4 + 2 + 1
        check(p.zones.count == expected, "every option is clickable (\(p.zones.count)/\(expected))")
        check(cs.height > 500 && cs.height < 840, "panel height is sensible (\(Int(cs.height)))")
        var changed = 0
        p.onChanged = { changed += 1 }
        func click(_ id: String) {
            guard let z = p.zones.first(where: { $0.id == id }) else { check(false, "zone \(id) exists"); return }
            p.down(center(z.rect)); p.up(center(z.rect))
        }
        click("badge:0")
        check(Settings.badgeSize == 0, "clicking Off turns the badge off")
        click("badge:1")
        check(Settings.badgeSize == 1, "clicking Small makes it small")
        click("theme:Frost")
        check(Settings.theme == "Frost", "clicking a theme picks it")
        click("lip:Dot")
        check(Settings.lipStyle == "Dot", "clicking a lip style picks it")
        click("side:1")
        check(Settings.rightSide, "clicking Right moves the lip")
        var rec: String?
        p.onRecord = { rec = $0 }
        click("key:last")
        check(rec == "last", "clicking a shortcut starts setting it")
        check(changed == 5, "each change is applied (\(changed))")
        var back = false
        p.onCustomize = { back = !$0 }
        click("back")
        check(back, "the back button returns to the map")

        lines.append("live windows:")
        Settings.badgeSize = 3
        if AX.trusted { live() } else { lines.append("  SKIP real window swaps (no Accessibility access here)") }

        lines.append(fails == 0 ? "ALL PASS" : "\(fails) FAILED")
        let text = lines.joined(separator: "\n") + "\n"
        print(text, terminator: "")
        try? FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
        try? text.write(toFile: (dir as NSString).appendingPathComponent("selftest.log"), atomically: true, encoding: .utf8)
        return fails == 0 ? 0 : 1
    }
}

// A plain window in its own process, for the live tests. Spec: "x,y,w,h,title", top-left coordinates.
enum TestWindow {
    static var window: NSWindow?

    static func run(_ spec: String) -> Never {
        let parts = spec.split(separator: ",", maxSplits: 4).map(String.init)
        let n = parts.prefix(4).compactMap { Double($0) }
        guard n.count == 4, parts.count == 5 else { exit(2) }
        let app = NSApplication.shared
        app.setActivationPolicy(.regular)
        let w = NSWindow(contentRect: CGRect(x: 0, y: 0, width: 300, height: 200),
                         styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        w.title = parts[4]
        w.setFrame(Geo.toNS(CGRect(x: n[0], y: n[1], width: n[2], height: n[3])), display: true)
        w.makeKeyAndOrderFront(nil)
        window = w
        app.activate(ignoringOtherApps: true)
        app.run()
        exit(0)
    }
}

extension SelfTest {
    static func pump(_ secs: Double) {
        let end = Date().addingTimeInterval(secs)
        while Date() < end {
            if let e = NSApp.nextEvent(matching: .any, until: Date().addingTimeInterval(0.01), inMode: .default, dequeue: true) {
                NSApp.sendEvent(e)
            }
        }
    }

    static func near(_ r: CGRect?, _ e: CGRect, _ tol: CGFloat = 3) -> Bool {
        guard let r = r else { return false }
        return abs(r.minX - e.minX) <= tol && abs(r.minY - e.minY) <= tol && abs(r.width - e.width) <= tol && abs(r.height - e.height) <= tol
    }

    static func show(_ r: CGRect?) -> String {
        guard let r = r else { return "nil" }
        return "(\(Int(r.minX)),\(Int(r.minY)) \(Int(r.width))x\(Int(r.height)))"
    }

    static func post(_ type: CGEventType, _ p: CGPoint) {
        CGEvent(mouseEventSource: nil, mouseType: type, mouseCursorPosition: p, mouseButton: .left)?.post(tap: .cghidEventTap)
    }

    static func spawn(_ r: CGRect, _ title: String) -> Process? {
        guard let exe = Bundle.main.executablePath else { return nil }
        let p = Process()
        p.executableURL = URL(fileURLWithPath: exe)
        p.arguments = ["--testwindow", "\(Int(r.minX)),\(Int(r.minY)),\(Int(r.width)),\(Int(r.height)),\(title)"]
        do { try p.run() } catch { return nil }
        return p
    }

    // Two real windows in helper processes, moved through the same code the app uses.
    static func live() {
        NSApp.setActivationPolicy(.accessory)
        NSApp.finishLaunching()
        guard let scr = NSScreen.screens.first else { check(false, "a screen is attached"); return }
        let vis = Geo.toTop(scr.visibleFrame)
        lines.append("  INFO main screen \(Int(scr.frame.width))x\(Int(scr.frame.height)), \(NSScreen.screens.count) screen(s)")
        let aRect = CGRect(x: vis.minX + 30, y: vis.minY + 30, width: 400, height: 280)
        let bRect = CGRect(x: vis.minX + 470, y: vis.minY + 60, width: 440, height: 340)
        let pa = spawn(aRect, "Swappr test A"), pb = spawn(bRect, "Swappr test B")
        defer { pa?.terminate(); pb?.terminate() }
        check(pa != nil && pb != nil, "helper windows start")

        var a: WinInfo?, b: WinInfo?
        let until = Date().addingTimeInterval(12)
        while Date() < until && (a == nil || b == nil) {
            pump(0.3)
            let ws = AX.windows()
            a = ws.first { $0.title == "Swappr test A" }
            b = ws.first { $0.title == "Swappr test B" }
        }
        check(a != nil && b != nil, "both test windows show up in the window list")
        guard let wa = a, let wb = b else { return }
        check(near(wa.frame, aRect) && near(wb.frame, bRect), "their frames read back right \(show(wa.frame)) \(show(wb.frame))")

        let sw = Swapper()
        sw.swap(wa.el, aRect, wb.el); pump(0.4)
        check(near(AX.frame(wa.el), bRect) && near(AX.frame(wb.el), aRect),
              "swap trades the two windows \(show(AX.frame(wa.el))) \(show(AX.frame(wb.el)))")
        sw.swapBack(); pump(0.4)
        check(near(AX.frame(wa.el), aRect) && near(AX.frame(wb.el), bRect), "Swap back puts them back")
        sw.swapBack(); pump(0.4)
        check(near(AX.frame(wa.el), bRect) && near(AX.frame(wb.el), aRect), "Swap back again swaps them once more")
        sw.swapBack(); pump(0.4)

        sw.move(wa.el, aRect, to: vis); pump(0.4)
        check(near(AX.frame(wa.el), vis, 4), "moving to a screen fills it \(show(AX.frame(wa.el))) vs \(show(vis))")
        sw.swapBack(); pump(0.4)
        check(near(AX.frame(wa.el), aRect), "Swap back after a move restores the window")

        // A real title-bar drag, with synthetic mouse events, onto the badge over window B.
        let watcher = DragWatcher()
        var got: (AXUIElement, CGRect, AXUIElement)?
        watcher.onSwap = { got = ($0, $1, $2) }
        watcher.start()
        defer { watcher.stop() }
        AX.raise(wa.el); pump(0.3)
        let start = CGPoint(x: aRect.midX, y: aRect.minY + 12)
        let end = CGPoint(x: bRect.midX, y: bRect.midY)
        post(.mouseMoved, start); pump(0.15)
        post(.leftMouseDown, start); pump(0.2)
        for i in 1...30 {
            let t = CGFloat(i) / 30
            post(.leftMouseDragged, CGPoint(x: start.x + (end.x - start.x) * t, y: start.y + (end.y - start.y) * t))
            pump(0.03)
        }
        pump(0.4)
        post(.leftMouseDragged, CGPoint(x: end.x + 1, y: end.y + 1)); pump(0.1)
        post(.leftMouseDragged, end); pump(0.2)
        check(watcher.badgeCount >= 1, "dragging a window shows a badge over the other one (\(watcher.badgeCount))")
        post(.leftMouseUp, end); pump(0.6)
        check(got != nil && CFEqual(got!.2, wb.el), "dropping on the badge asks to swap with that window")
        if let g = got {
            sw.swap(g.0, g.1, g.2); pump(0.4)
            check(near(AX.frame(wb.el), aRect) && near(AX.frame(wa.el), bRect),
                  "after the drop the windows have traded places \(show(AX.frame(wa.el))) \(show(AX.frame(wb.el)))")
        }

        Settings.badgeSize = 0
        got = nil
        let s2 = CGPoint(x: bRect.midX, y: bRect.minY + 12), e2 = CGPoint(x: aRect.midX, y: aRect.midY)
        post(.mouseMoved, s2); pump(0.1)
        post(.leftMouseDown, s2); pump(0.2)
        for i in 1...20 {
            let t = CGFloat(i) / 20
            post(.leftMouseDragged, CGPoint(x: s2.x + (e2.x - s2.x) * t, y: s2.y + (e2.y - s2.y) * t))
            pump(0.03)
        }
        pump(0.3)
        check(watcher.badgeCount == 0, "with the badge Off no badge appears")
        post(.leftMouseUp, e2); pump(0.4)
        check(got == nil, "and dropping swaps nothing")
        Settings.badgeSize = 3

        // Swap the last two windows: focus A, then B, and the shortcut swaps B with A.
        let tracker = FocusTracker()
        AX.focus(wa.el); pump(0.6); tracker.poll()
        AX.focus(wb.el); pump(0.6); tracker.poll()
        let fa = AX.frame(wa.el), fb = AX.frame(wb.el)
        let pair = tracker.lastTwo(AX.windows())
        check(pair != nil && CFEqual(pair!.0, wb.el) && CFEqual(pair!.1, wa.el), "the focused window comes first, the one before it second")
        if let pr = pair, let f0 = AX.frame(pr.0), CFEqual(pr.0, wb.el) {
            sw.swap(pr.0, f0, pr.1); pump(0.4)
            check(near(AX.frame(wa.el), fb ?? .zero) && near(AX.frame(wb.el), fa ?? .zero), "the last two windows trade places")
            tracker.poll()
            if let again = tracker.lastTwo(AX.windows()), let g0 = AX.frame(again.0) {
                sw.swap(again.0, g0, again.1); pump(0.4)
            }
            check(near(AX.frame(wa.el), fa ?? .zero) && near(AX.frame(wb.el), fb ?? .zero), "pressing it again puts them back")
        }

        // Setting a shortcut: the panel takes key focus and catches a real ⌃⌥K.
        Settings.theme = "Glass"
        let painter = MapPainter()
        painter.loadDemo()
        painter.customize = true
        let pw = PanelWindow(painter: painter)
        let vf = scr.visibleFrame
        pw.setFrameOrigin(CGPoint(x: vf.maxX - pw.frame.width - 20, y: vf.minY + 20))
        pw.orderFrontRegardless()
        pump(0.3)
        let recorder = KeyRecorder()
        var result = -1
        var recorded = Shortcut.none
        recorder.start(in: pw) { result = $0; recorded = $1 }
        pump(0.3)
        lines.append("  INFO panel is key while recording: \(pw.isKeyWindow)")
        let src = CGEventSource(stateID: .hidSystemState)
        for down in [true, false] {
            let e = CGEvent(keyboardEventSource: src, virtualKey: 40, keyDown: down)
            e?.flags = [.maskControl, .maskAlternate]
            e?.post(tap: .cghidEventTap)
            pump(0.2)
        }
        pump(0.4)
        check(result == 1 && recorded.name == "⌃⌥K", "pressing ⌃⌥K while setting a shortcut records it (\(result), \(recorded.name), via \(recorder.caughtBy))")
        check(!recorder.active && !pw.allowKey, "the recorder lets go afterwards")
        recorder.stop()
        pw.orderOut(nil)
    }
}

// Renders the README images from a made-up desktop, so no real window ends up in them.
enum Shots {
    static let mint = rgb(28, 196, 140), azure = rgb(64, 136, 255), violet = rgb(146, 98, 255)
    static let amber = rgb(247, 166, 30), rose = rgb(246, 70, 110)

    static func wallpaper(_ size: CGSize, _ blobs: [(CGFloat, CGFloat, CGFloat, NSColor)], base: NSColor) -> CGImage {
        let raw = Render.image(size) {
            base.setFill()
            CGRect(origin: .zero, size: size).fill()
            for (x, y, r, c) in blobs {
                let p = CGPoint(x: x * size.width, y: y * size.height)
                NSGradient(colors: [c, c.withAlphaComponent(0)])?
                    .draw(fromCenter: p, radius: 0, toCenter: p, radius: r * size.width, options: [])
            }
        }
        return Render.blur(raw, size.width * 0.03, saturation: 1.15)
    }

    static func sunset(_ s: CGSize) -> CGImage {
        wallpaper(s, [(0.1, 0.05, 0.5, rgb(30, 30, 90)), (0.75, 0.25, 0.6, rgb(255, 110, 70)),
                      (0.3, 0.9, 0.5, rgb(255, 120, 80)), (0.95, 0.95, 0.4, rgb(120, 40, 90))], base: rgb(40, 24, 60))
    }

    static func aurora(_ s: CGSize) -> CGImage {
        wallpaper(s, [(0.12, 0.1, 0.35, rgb(230, 70, 110)), (0.55, 0.0, 0.4, rgb(80, 120, 255)),
                      (0.9, 0.5, 0.35, rgb(255, 150, 40)), (0.35, 0.95, 0.4, rgb(30, 200, 150)),
                      (0.75, 0.95, 0.3, rgb(140, 70, 230))], base: rgb(22, 18, 40))
    }

    static func macWindow(_ r: CGRect, _ title: String, _ color: NSColor, dark: Bool) {
        NSGraphicsContext.saveGraphicsState()
        let sh = NSShadow()
        sh.shadowColor = black(0.45); sh.shadowBlurRadius = 30; sh.shadowOffset = NSSize(width: 0, height: -12)
        sh.set()
        Art.fill(r, 12, dark ? rgb(30, 30, 35) : rgb(248, 248, 250))
        NSGraphicsContext.restoreGraphicsState()
        let bar = CGRect(x: r.minX, y: r.minY, width: r.width, height: 40)
        NSGraphicsContext.saveGraphicsState()
        Art.round(r, 12).addClip()
        (dark ? rgb(42, 42, 48) : rgb(236, 236, 240)).setFill()
        bar.fill(using: .sourceOver)
        let hero = CGRect(x: r.minX + 26, y: r.minY + 64, width: r.width - 52, height: min(180, r.height * 0.24))
        Art.gradient(Art.round(hero, 9), Look.mix(color, .white, 0.15), Look.mix(color, .black, 0.12), 0)
        let widths: [CGFloat] = [0.82, 0.9, 0.7, 0.88, 0.6, 0.93, 0.76, 0.85, 0.66, 0.9, 0.72, 0.8]
        var y = hero.maxY + 28, i = 0
        while y < r.maxY - 30 {
            Art.fill(CGRect(x: r.minX + 26, y: y, width: (r.width - 52) * widths[i % widths.count], height: 9), 4.5,
                     dark ? white(0.13) : black(0.09))
            y += 22; i += 1
        }
        NSGraphicsContext.restoreGraphicsState()
        Art.stroke(r, 12, dark ? white(0.12) : black(0.1), 1)
        let lights = [rgb(255, 95, 87), rgb(254, 188, 46), rgb(40, 200, 64)]
        for (k, c) in lights.enumerated() {
            c.setFill()
            NSBezierPath(ovalIn: CGRect(x: r.minX + 16 + CGFloat(k) * 20, y: bar.midY - 6, width: 12, height: 12)).fill()
        }
        Art.text(title, Fonts.ui(13, .semibold), dark ? rgb(200, 200, 210) : rgb(70, 70, 80), bar, .center)
    }

    static func menuBar(_ w: CGFloat) {
        black(0.24).setFill()
        CGRect(x: 0, y: 0, width: w, height: 28).fill(using: .sourceOver)
        Art.symbol("arrow.left.arrow.right", CGRect(x: w - 150, y: 0, width: 28, height: 28), .white, 12, .bold)
        Art.symbol("wifi", CGRect(x: w - 118, y: 0, width: 28, height: 28), .white, 13, .semibold)
        Art.text("9:41", Fonts.ui(13, .semibold), .white, CGRect(x: w - 90, y: 0, width: 72, height: 28), .right)
    }

    // Draws a desk, returns it sharp and blurred (the blurred copy is the glass backdrop).
    static func desk(_ size: CGSize, wall: CGImage, menu: Bool = true, _ content: () -> Void) -> (CGImage, CGImage) {
        let sharp = Render.image(size) {
            Render.draw(wall, in: CGRect(origin: .zero, size: size))
            if menu { menuBar(size.width) }
            content()
        }
        return (sharp, Render.blur(sharp, 22, saturation: 1.6))
    }

    static func putPanel(_ p: MapPainter, at o: CGPoint, scale s: CGFloat = 1, blurred: CGImage, desk: CGSize) {
        guard let ctx = NSGraphicsContext.current?.cgContext else { return }
        let size = p.size
        NSGraphicsContext.saveGraphicsState()
        let sh = NSShadow()
        sh.shadowColor = black(0.45); sh.shadowBlurRadius = 36 * s; sh.shadowOffset = NSSize(width: 0, height: -14 * s)
        sh.set()
        Art.fill(CGRect(x: o.x, y: o.y, width: size.width * s, height: size.height * s), MapPainter.radius * s, black(0.35))
        NSGraphicsContext.restoreGraphicsState()
        ctx.saveGState()
        ctx.translateBy(x: o.x, y: o.y)
        ctx.scaleBy(x: s, y: s)
        p.backdrop = { Render.draw(blurred, in: CGRect(x: -o.x / s, y: -o.y / s, width: desk.width / s, height: desk.height / s)) }
        p.paint(CGRect(origin: .zero, size: size))
        ctx.restoreGState()
    }

    static func pill(_ text: String, center c: CGPoint) {
        let f = Fonts.ui(15, .semibold)
        let w = Art.textWidth(text, f) + 34
        let r = CGRect(x: c.x - w / 2, y: c.y - 16, width: w, height: 32)
        Art.fill(r, 16, black(0.55))
        Art.stroke(r, 16, white(0.18), 1)
        Art.text(text, f, .white, r, .center)
    }

    static func cursor(at p: CGPoint) {
        let img = NSCursor.arrow.image
        let hs = NSCursor.arrow.hotSpot
        img.draw(in: CGRect(x: p.x - hs.x, y: p.y - hs.y, width: img.size.width, height: img.size.height),
                 from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
    }

    static func set(_ theme: String, _ accent: Int, lip: String = "Island") {
        Settings.theme = theme
        Settings.accent = accent
        Settings.lipStyle = lip
    }

    static func hero(_ dir: String) {
        set("Glass", 0)
        let size = CGSize(width: 1600, height: 900)
        let (sharp, blurred) = desk(size, wall: sunset(size)) {
            macWindow(CGRect(x: 250, y: 50, width: 420, height: 330), "Chat", mint, dark: false)
            macWindow(CGRect(x: 880, y: 80, width: 640, height: 760), "Browser — Reading list", azure, dark: false)
            macWindow(CGRect(x: 500, y: 560, width: 520, height: 300), "Code — swappr", violet, dark: true)
        }
        let p = MapPainter()
        p.loadDemo()
        let img = Render.image(size) {
            Render.draw(sharp, in: CGRect(origin: .zero, size: size))
            LipArt.draw("Island", right: false, edge: 0, cy: 470, k: 1.15, t: 1, open: true, theme: Look.cur, accent: Look.acc)
            putPanel(p, at: CGPoint(x: 48, y: 300), blurred: blurred, desk: size)
        }
        Render.save(img, dir + "/hero.png")
    }

    static func themes(_ dir: String) {
        let size = CGSize(width: 1840, height: 790)
        let (sharp, blurred) = desk(size, wall: aurora(size), menu: false) {
            macWindow(CGRect(x: 500, y: 20, width: 420, height: 320), "Music", rose, dark: true)
            macWindow(CGRect(x: 1120, y: 300, width: 480, height: 460), "Chat", mint, dark: true)
            macWindow(CGRect(x: 380, y: 360, width: 560, height: 400), "Notes", amber, dark: false)
        }
        let p = MapPainter()
        p.loadDemo()
        let s: CGFloat = 0.92
        let w = MapPainter.width * s, h = p.size.height * s
        let picks: [(String, Int, CGPoint)] = [
            ("Glass", 0, CGPoint(x: 30, y: 30)), ("Frost", 1, CGPoint(x: 610, y: 30)), ("Midnight", 2, CGPoint(x: 1190, y: 30)),
            ("Obsidian", 3, CGPoint(x: 320, y: 410)), ("Aurora", 5, CGPoint(x: 900, y: 410)),
        ]
        let img = Render.image(size) {
            Render.draw(sharp, in: CGRect(origin: .zero, size: size))
            for (th, acc, o) in picks {
                set(th, acc)
                putPanel(p, at: o, scale: s, blurred: blurred, desk: size)
                pill("\(th)  ·  \(Look.accentNames[acc])", center: CGPoint(x: o.x + w / 2, y: o.y + h + 4))
            }
        }
        Render.save(img, dir + "/themes.png")
    }

    static func customize(_ dir: String) {
        let p = MapPainter()
        p.loadDemo()
        p.customize = true
        set("Glass", 0)
        let ph = p.size.height
        let size = CGSize(width: 1400, height: ph + 90)
        let (sharp, blurred) = desk(size, wall: sunset(size), menu: false) {
            macWindow(CGRect(x: -40, y: 10, width: 520, height: 520), "Code — swappr", violet, dark: true)
            macWindow(CGRect(x: 610, y: 250, width: 200, height: 300), "Chat", mint, dark: false)
        }
        let img = Render.image(size) {
            Render.draw(sharp, in: CGRect(origin: .zero, size: size))
            set("Glass", 0)
            putPanel(p, at: CGPoint(x: 40, y: 40), blurred: blurred, desk: size)
            set("Frost", 1, lip: "Tab")
            Settings.badgeSize = 2
            putPanel(p, at: CGPoint(x: 740, y: 40), blurred: blurred, desk: size)
            Settings.badgeSize = 3
        }
        Render.save(img, dir + "/customize.png")
    }

    static func lips(_ dir: String) {
        let size = CGSize(width: 1716, height: 402)
        let wall = aurora(size)
        let cell = CGSize(width: 96, height: 300)
        let accents = [0, 1, 2, 3, 4]
        let img = Render.image(size) {
            Render.draw(wall, in: CGRect(origin: .zero, size: size))
            black(0.25).setFill()
            CGRect(origin: .zero, size: size).fill(using: .sourceOver)
            for (gi, st) in LipArt.styles.enumerated() {
                Settings.accent = accents[gi]
                let gx = 30 + CGFloat(gi) * 338
                Art.text(st, Fonts.ui(16, .semibold), .white, CGRect(x: gx, y: 10, width: cell.width * 3 + 16, height: 30), .center)
                for (k, state) in ["idle", "hover", "open"].enumerated() {
                    let r = CGRect(x: gx + CGFloat(k) * (cell.width + 8), y: 46, width: cell.width, height: cell.height)
                    Art.fill(r, 12, black(0.28))
                    Art.stroke(r, 12, white(0.12), 1)
                    NSGraphicsContext.saveGraphicsState()
                    Art.round(r, 12).addClip()
                    LipArt.draw(st, right: false, edge: r.minX, cy: r.midY, k: 1.5, t: k == 0 ? 0 : 1, open: k == 2,
                                theme: Look.themes[0], accent: Look.acc)
                    NSGraphicsContext.restoreGraphicsState()
                    Art.text(state, Fonts.ui(13), white(0.75), CGRect(x: r.minX, y: r.maxY + 6, width: r.width, height: 22), .center)
                }
            }
        }
        Settings.accent = 0
        Render.save(img, dir + "/lips.png")
    }

    static func badge(_ dir: String) {
        set("Glass", 0)
        let size = CGSize(width: 1400, height: 760)
        let (sharp, _) = desk(size, wall: aurora(size)) {
            macWindow(CGRect(x: 140, y: 70, width: 820, height: 620), "Browser — Reading list", azure, dark: false)
            macWindow(CGRect(x: 1010, y: 120, width: 340, height: 520), "Music", rose, dark: true)
            macWindow(CGRect(x: 400, y: 360, width: 500, height: 380), "Chat", mint, dark: true)
        }
        let img = Render.image(size) {
            Render.draw(sharp, in: CGRect(origin: .zero, size: size))
            BadgeArt.draw(center: CGPoint(x: 1180, y: 380), size: 84, hot: false, accent: Look.acc)
            BadgeArt.draw(center: CGPoint(x: 550, y: 380), size: 84, hot: true, accent: Look.acc)
            cursor(at: CGPoint(x: 560, y: 392))
        }
        Render.save(img, dir + "/badge.png")
    }

    static func mapDrag(_ dir: String) {
        set("Glass", 2)
        let p = MapPainter()
        p.loadDemo()
        p.demoDrag(from: 1, to: 0)
        let ps = p.size
        let size = CGSize(width: ps.width + 120, height: ps.height + 110)
        let (sharp, blurred) = desk(size, wall: aurora(size), menu: false) {
            macWindow(CGRect(x: 150, y: -10, width: 400, height: 200), "Music", rose, dark: true)
            macWindow(CGRect(x: -60, y: 260, width: 340, height: 300), "Notes", amber, dark: false)
        }
        let img = Render.image(size) {
            Render.draw(sharp, in: CGRect(origin: .zero, size: size))
            putPanel(p, at: CGPoint(x: 60, y: 50), blurred: blurred, desk: size)
            cursor(at: CGPoint(x: 60 + p.mousePt.x, y: 50 + p.mousePt.y))
        }
        Render.save(img, dir + "/map-drag.png")
    }

    static func run(dir: String) {
        Settings.persist = false
        try? FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
        hero(dir)
        themes(dir)
        customize(dir)
        lips(dir)
        badge(dir)
        mapDrag(dir)
        print("Saved screenshots to \(dir)")
    }
}
