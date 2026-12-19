import AppKit
import ApplicationServices
import Carbon
import ServiceManagement

enum Login {
    static var enabled: Bool { SMAppService.mainApp.status == .enabled }

    static func set(_ on: Bool) {
        do {
            if on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() }
        } catch {
            NSLog("Swappr: could not change Open at login: \(error.localizedDescription)")
        }
    }
}

// Global shortcuts through Carbon: they need no permission. Ids: 1 swap back, 2 swap the last two windows.
final class Hotkey {
    static var action: ((UInt32) -> Void)?
    private var refs: [UInt32: EventHotKeyRef] = [:]
    private var handler: EventHandlerRef?

    func install() {
        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, event, _ -> OSStatus in
            var hk = EventHotKeyID()
            GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil,
                              MemoryLayout<EventHotKeyID>.size, nil, &hk)
            let id = hk.id
            DispatchQueue.main.async { Hotkey.action?(id) }
            return noErr
        }, 1, &spec, nil, &handler)
    }

    // True when the shortcut is registered, or off.
    @discardableResult
    func register(_ id: UInt32, _ s: Shortcut) -> Bool {
        unregister(id)
        if s.off { return true }
        var ref: EventHotKeyRef?
        let hk = EventHotKeyID(signature: OSType(0x5357_5052), id: id)
        let st = RegisterEventHotKey(UInt32(s.code), UInt32(s.mods), hk, GetApplicationEventTarget(), 0, &ref)
        guard st == noErr, let r = ref else { return false }
        refs[id] = r
        return true
    }

    func unregister(_ id: UInt32) {
        if let r = refs.removeValue(forKey: id) { UnregisterEventHotKey(r) }
    }
}

// The windows the user focused, most recent first.
final class FocusTracker {
    private var recent: [AXUIElement] = []
    private var timer: Timer?

    func start() {
        timer = Timer.scheduledTimer(withTimeInterval: 0.3, repeats: true) { [weak self] _ in self?.poll() }
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didActivateApplicationNotification, object: nil, queue: .main) { [weak self] _ in
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.05) { self?.poll() }
        }
    }

    func poll() {
        guard AX.trusted, let app = NSWorkspace.shared.frontmostApplication, app.processIdentifier != getpid() else { return }
        let ax = AXUIElementCreateApplication(app.processIdentifier)
        AXUIElementSetMessagingTimeout(ax, 0.2)
        guard let v = AX.attr(ax, kAXFocusedWindowAttribute), CFGetTypeID(v) == AXUIElementGetTypeID() else { return }
        note(v as! AXUIElement)
    }

    func note(_ w: AXUIElement) {
        if let i = recent.firstIndex(where: { CFEqual($0, w) }) {
            if i == 0 { return }
            recent.remove(at: i)
        }
        recent.insert(w, at: 0)
        if recent.count > 12 { recent.removeLast() }
    }

    // The focused window and the one used before it. Windows never seen focused fill in by stacking order.
    func lastTwo(_ windows: [WinInfo]) -> (AXUIElement, AXUIElement)? {
        var pick = recent.filter { r in windows.contains { CFEqual($0.el, r) } }
        for w in windows where !pick.contains(where: { CFEqual($0, w.el) }) { pick.append(w.el) }
        return pick.count >= 2 ? (pick[0], pick[1]) : nil
    }
}

// Catches the next key combination, for setting a shortcut. The panel takes key focus meanwhile;
// a global monitor backs it up. Result: 0 cancelled, 1 set, 2 turned off.
final class KeyRecorder {
    private var local: Any?
    private var global: Any?
    private var done: ((Int, Shortcut) -> Void)?
    private weak var window: PanelWindow?
    private(set) var caughtBy = ""
    var active: Bool { done != nil }

    func start(in w: PanelWindow, _ onDone: @escaping (Int, Shortcut) -> Void) {
        stop()
        done = onDone
        window = w
        w.allowKey = true
        w.makeKey()
        local = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] e in
            (self?.handle(e, "panel") ?? false) ? nil : e
        }
        global = NSEvent.addGlobalMonitorForEvents(matching: .keyDown) { [weak self] e in
            _ = self?.handle(e, "global")
        }
    }

    @discardableResult
    func handle(_ e: NSEvent, _ via: String) -> Bool {
        guard let d = done else { return false }
        let (r, s) = Shortcut.decide(keyCode: Int(e.keyCode), flags: e.modifierFlags, chars: e.charactersIgnoringModifiers)
        if r < 0 { return true }   // not usable on its own: swallow it and keep waiting
        caughtBy = via
        stop()
        d(r, s)
        return true
    }

    func stop() {
        if let l = local { NSEvent.removeMonitor(l) }
        if let g = global { NSEvent.removeMonitor(g) }
        local = nil
        global = nil
        done = nil
        window?.allowKey = false
        window = nil
    }
}

// Watches for a window being dragged by its title bar and shows a badge over every other window.
// Dropping the window on a badge swaps the two.
final class DragWatcher {
    var onSwap: ((AXUIElement, CGRect, AXUIElement) -> Void)?
    private var monitors: [Any] = []
    private var el: AXUIElement?
    private var startFrame = CGRect.zero
    private var active = false
    private var lastCheck: CFTimeInterval = 0
    private var badges: [BadgeWindow] = []

    static var enabled: Bool { Settings.badgeSize > 0 }

    func start() {
        if let m = NSEvent.addGlobalMonitorForEvents(matching: .leftMouseDown, handler: { [weak self] _ in self?.down() }) { monitors.append(m) }
        if let m = NSEvent.addGlobalMonitorForEvents(matching: .leftMouseDragged, handler: { [weak self] _ in self?.dragged() }) { monitors.append(m) }
        if let m = NSEvent.addGlobalMonitorForEvents(matching: .leftMouseUp, handler: { [weak self] _ in self?.up() }) { monitors.append(m) }
    }

    private func down() {
        close()
        el = nil
        active = false
        guard Self.enabled, AX.trusted else { return }
        let p = Geo.mouseTop()
        guard let w = AX.windowAt(p), AX.pid(w) != getpid(), let f = AX.frame(w) else { return }
        el = w
        startFrame = f
        lastCheck = 0
    }

    private func dragged() {
        guard let w = el else { return }
        if active { updateHot(); return }
        let now = CACurrentMediaTime()
        if now - lastCheck < 0.05 { return }
        lastCheck = now
        guard let f = AX.frame(w) else { return }
        if abs(f.width - startFrame.width) > 1 || abs(f.height - startFrame.height) > 1 { el = nil; return }  // a resize
        if abs(f.minX - startFrame.minX) > 6 || abs(f.minY - startFrame.minY) > 6 {
            active = true
            open(except: w)
            updateHot()
        }
    }

    private func up() {
        guard let w = el else { return }
        let target = badges.first { $0.hot }?.target
        let from = startFrame
        close()
        el = nil
        active = false
        if let t = target {
            // Let the window server finish the drag before moving the windows.
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.06) { [weak self] in self?.onSwap?(w, from, t) }
        }
    }

    private func open(except w: AXUIElement) {
        let h = Geo.primaryHeight
        for info in AX.windows() where !CFEqual(info.el, w) {
            let b = BadgeWindow(center: CGPoint(x: info.frame.midX, y: h - info.frame.midY), size: Settings.badgePoints)
            b.target = info.el
            b.orderFrontRegardless()
            badges.append(b)
        }
    }

    private func updateHot() {
        let p = NSEvent.mouseLocation
        var found = false
        for b in badges {
            let hit = !found && b.contains(p)
            b.hot = hit
            if hit { found = true }
        }
    }

    private func close() {
        badges.forEach { $0.orderOut(nil) }
        badges.removeAll()
    }

    var badgeCount: Int { badges.count }

    func stop() {
        monitors.forEach { NSEvent.removeMonitor($0) }
        monitors.removeAll()
        close()
    }
}

// Swaps and moves windows, and remembers how to put the last change back.
final class Swapper {
    private var undo: [(AXUIElement, CGRect)] = []
    var canUndo: Bool { !undo.isEmpty }

    func swap(_ a: AXUIElement, _ af: CGRect, _ b: AXUIElement) {
        guard let bf = AX.frame(b) else { return }
        undo = [(a, af), (b, bf)]
        AX.swap(a, af, b)
    }

    func move(_ a: AXUIElement, _ af: CGRect, to r: CGRect) {
        undo = [(a, af)]
        AX.setFrame(a, r)
        AX.raise(a)
    }

    // Puts the last change back. Calling it again redoes it.
    @discardableResult
    func swapBack() -> Bool {
        guard !undo.isEmpty else { return false }
        let now = undo.compactMap { el, _ in AX.frame(el).map { (el, $0) } }
        for (el, f) in undo { AX.setFrame(el, f) }
        for (el, _) in undo.reversed() { AX.raise(el) }
        undo = now
        return true
    }
}

final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    var status: NSStatusItem?
    let lip = LipWindow.create()
    var panel: PanelWindow?
    let watcher = DragWatcher()
    let hotkey = Hotkey()
    let tracker = FocusTracker()
    let recorder = KeyRecorder()
    var backOk = true
    var lastOk = true
    var timer: Timer?
    var clicks: Any?
    let swapper = Swapper()

    func applicationDidFinishLaunching(_ n: Notification) {
        Settings.load()
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        item.button?.image = Art.menuIcon
        let menu = NSMenu()
        menu.autoenablesItems = false
        menu.delegate = self
        item.menu = menu
        status = item

        lip.onClick = { [weak self] in self?.togglePanel() }
        lip.onRight = { [weak self] in self?.openPanel(customize: true) }
        lip.onMoved = { [weak self] in self?.placePanel() }
        lip.relayout()
        lip.orderFrontRegardless()

        watcher.onSwap = { [weak self] a, af, b in self?.swap(a, af, b) }
        watcher.start()
        Hotkey.action = { [weak self] id in if id == 1 { self?.swapBack() } else { self?.swapLastTwo() } }
        hotkey.install()
        registerKeys()
        tracker.start()

        if !AX.trusted { AX.prompt() }
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in self?.everySecond() }
        NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { [weak self] _ in
            self?.lip.relayout()
            self?.placePanel()
        }
        clicks = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] _ in self?.closePanel() }
    }

    // MARK: menu

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        func add(_ title: String, _ sel: Selector, _ key: String = "") -> NSMenuItem {
            let it = NSMenuItem(title: title, action: sel, keyEquivalent: key)
            it.target = self
            menu.addItem(it)
            return it
        }
        if !AX.trusted {
            _ = add("Allow Accessibility access…", #selector(grantAction))
            menu.addItem(.separator())
        }
        _ = add("Show screen map", #selector(mapAction))
        _ = add("Customize…", #selector(customizeAction))
        func show(_ it: NSMenuItem, _ s: Shortcut, _ ok: Bool) {
            guard ok, !s.off, s.label.count == 1 else { return }
            it.keyEquivalent = s.label.lowercased()
            var m: NSEvent.ModifierFlags = []
            if s.mods & 0x1000 != 0 { m.insert(.control) }
            if s.mods & 0x800 != 0 { m.insert(.option) }
            if s.mods & 0x200 != 0 { m.insert(.shift) }
            if s.mods & 0x100 != 0 { m.insert(.command) }
            it.keyEquivalentModifierMask = m
        }
        let last = add("Swap last two windows", #selector(swapLastAction))
        show(last, Settings.keyLast, lastOk)
        let back = add("Swap back", #selector(swapBackAction))
        show(back, Settings.keyBack, backOk)
        back.isEnabled = swapper.canUndo
        menu.addItem(.separator())
        let login = add("Open at login", #selector(loginAction))
        login.state = Login.enabled ? .on : .off
        menu.addItem(.separator())
        _ = add("Quit Swappr", #selector(quitAction), "q")
    }

    @objc func grantAction() { AX.prompt(); AX.openSettings() }
    @objc func mapAction() { openPanel(customize: false) }
    @objc func customizeAction() { openPanel(customize: true) }
    @objc func swapBackAction() { swapBack() }
    @objc func swapLastAction() { swapLastTwo() }
    @objc func loginAction() { Login.set(!Login.enabled); refreshPanel() }
    @objc func quitAction() { NSApp.terminate(nil) }

    // MARK: panel

    func openPanel(customize: Bool) {
        if panel == nil {
            let p = MapPainter()
            p.loginEnabled = { Login.enabled }
            p.setLogin = { Login.set($0) }
            p.onSwap = { [weak self] i, j in self?.mapSwap(i, j) }
            p.onMove = { [weak self] i, m in self?.mapMove(i, m) }
            p.onFocus = { [weak self] i in self?.mapFocus(i) }
            p.onUndo = { [weak self] in self?.swapBack() }
            p.onCustomize = { [weak self] on in
                self?.panel?.painter.customize = on
                self?.refreshPanel()
            }
            p.onChanged = { [weak self] in self?.applySettings() }
            p.onGrant = { AX.prompt(); AX.openSettings() }
            p.onRecord = { [weak self] which in self?.startRecording(which) }
            p.keyOk = { [weak self] which in (which == "back" ? self?.backOk : self?.lastOk) ?? true }
            panel = PanelWindow(painter: p)
        }
        guard let pw = panel else { return }
        pw.painter.customize = customize
        loadLive(pw.painter)
        pw.relook()
        placePanel()
        if !pw.isVisible {
            pw.alphaValue = 0
            pw.orderFrontRegardless()
            NSAnimationContext.runAnimationGroup { c in
                c.duration = 0.14
                pw.animator().alphaValue = 1
            }
        }
        lip.open = true
    }

    func closePanel() {
        guard let pw = panel, pw.isVisible, !pw.painter.dragging else { return }
        stopRecording()
        pw.orderOut(nil)
        lip.open = false
    }

    func togglePanel() {
        if panel?.isVisible == true { closePanel() } else { openPanel(customize: false) }
    }

    func refreshPanel() {
        guard let pw = panel, pw.isVisible else { return }
        if !pw.painter.customize { loadLive(pw.painter) }
        pw.relook()
        placePanel()
    }

    func placePanel() {
        guard let pw = panel, let scr = NSScreen.screens.first else { return }
        let s = pw.painter.size
        let vf = scr.visibleFrame
        let lf = lip.frame
        let x = Settings.rightSide ? lf.minX - 10 - s.width : lf.maxX + 10
        let y = min(vf.maxY - 8 - s.height, max(vf.minY + 8, lf.midY - s.height / 2))
        let r = CGRect(x: x, y: y, width: s.width, height: s.height)
        if pw.frame.size != r.size {
            pw.setFrame(r, display: true)
            pw.relook()
        } else if pw.frame.origin != r.origin {
            pw.setFrameOrigin(r.origin)
        }
    }

    func applySettings() {
        lip.relayout()
        refreshPanel()
    }

    func loadLive(_ p: MapPainter) {
        p.trusted = AX.trusted
        let h = Geo.primaryHeight
        p.mons = NSScreen.screens.enumerated().map { i, s in
            MapPainter.Mon(bounds: Geo.flip(s.frame, h), visible: Geo.flip(s.visibleFrame, h), primary: i == 0)
        }
        p.items = AX.windows().map { MapPainter.Item(el: $0.el, title: $0.title, frame: $0.frame, icon: $0.icon, mon: 0) }
        p.assignMonitors()
    }

    private func later(_ f: @escaping () -> Void) {
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.25, execute: f)
    }

    func mapSwap(_ i: Int, _ j: Int) {
        guard let p = panel?.painter, i < p.items.count, j < p.items.count,
              let a = p.items[i].el, let b = p.items[j].el else { return }
        swap(a, p.items[i].frame, b)
        later { [weak self] in self?.refreshPanel() }
    }

    func mapMove(_ i: Int, _ m: Int) {
        guard let p = panel?.painter, i < p.items.count, m < p.mons.count, let a = p.items[i].el else { return }
        swapper.move(a, p.items[i].frame, to: p.mons[m].visible)
        later { [weak self] in self?.refreshPanel() }
    }

    func mapFocus(_ i: Int) {
        guard let p = panel?.painter, i < p.items.count, let a = p.items[i].el else { return }
        AX.focus(a)
        later { [weak self] in self?.refreshPanel() }
    }

    // MARK: swapping

    func swap(_ a: AXUIElement, _ af: CGRect, _ b: AXUIElement) {
        swapper.swap(a, af, b)
    }

    // Swaps the focused window with the one used before it. Pressing it again puts them back.
    func swapLastTwo() {
        tracker.poll()
        guard let pair = tracker.lastTwo(AX.windows()), let af = AX.frame(pair.0) else { NSSound.beep(); return }
        swap(pair.0, af, pair.1)
        later { [weak self] in self?.refreshPanel() }
    }

    // MARK: shortcuts

    func registerKeys() {
        backOk = hotkey.register(1, Settings.keyBack)
        lastOk = hotkey.register(2, Settings.keyLast)
    }

    func startRecording(_ which: String) {
        guard let pw = panel else { return }
        stopRecording()
        hotkey.unregister(1)   // so the current combination can be typed again
        hotkey.unregister(2)
        pw.painter.recording = which
        recorder.start(in: pw) { [weak self] result, sc in
            if result == 1 {
                if which == "back" {
                    Settings.keyBack = sc
                    if sc.same(Settings.keyLast) { Settings.keyLast = .none }
                } else {
                    Settings.keyLast = sc
                    if sc.same(Settings.keyBack) { Settings.keyBack = .none }
                }
            } else if result == 2 {
                if which == "back" { Settings.keyBack = .none } else { Settings.keyLast = .none }
            }
            self?.stopRecording()
        }
        pw.view.needsDisplay = true
    }

    func stopRecording() {
        guard let pw = panel, pw.painter.recording != nil else { return }
        recorder.stop()
        pw.painter.recording = nil
        registerKeys()
        pw.view.needsDisplay = true
    }

    func swapBack() {
        if !swapper.swapBack() { NSSound.beep(); return }
        later { [weak self] in self?.refreshPanel() }
    }

    // MARK: housekeeping

    func everySecond() {
        if let pw = panel, pw.isVisible, !pw.painter.customize, !pw.painter.dragging { refreshPanel() }
        let hide = fullScreenOnMain()
        if hide && lip.isVisible { lip.orderOut(nil); closePanel() }
        else if !hide && !lip.isVisible { lip.orderFrontRegardless() }
    }

    // True when the front app covers the whole main screen (a game or a video).
    func fullScreenOnMain() -> Bool {
        guard let scr = NSScreen.screens.first, let front = NSWorkspace.shared.frontmostApplication,
              front.processIdentifier != getpid(),
              let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]]
        else { return false }
        let main = Geo.toTop(scr.frame)
        for w in list {
            guard (w[kCGWindowOwnerPID as String] as? NSNumber)?.int32Value == front.processIdentifier,
                  (w[kCGWindowLayer as String] as? NSNumber)?.intValue == 0,
                  let bd = w[kCGWindowBounds as String] as? NSDictionary,
                  let b = CGRect(dictionaryRepresentation: bd as CFDictionary) else { continue }
            if b.contains(main) { return true }
        }
        return false
    }
}
