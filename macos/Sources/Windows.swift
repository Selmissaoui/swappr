import AppKit
import ApplicationServices

// Global coordinates: AppKit (NSScreen, NSWindow) counts y up from the bottom of the main screen,
// the Accessibility API and CGWindowList count y down from its top. "Top" rects use the latter.
enum Geo {
    static var primaryHeight: CGFloat { NSScreen.screens.first?.frame.height ?? 0 }

    static func flip(_ r: CGRect, _ h: CGFloat) -> CGRect {
        CGRect(x: r.minX, y: h - r.maxY, width: r.width, height: r.height)
    }

    static func toTop(_ r: CGRect) -> CGRect { flip(r, primaryHeight) }
    static func toNS(_ r: CGRect) -> CGRect { flip(r, primaryHeight) }

    static func mouseTop() -> CGPoint {
        let p = NSEvent.mouseLocation
        return CGPoint(x: p.x, y: primaryHeight - p.y)
    }
}

struct WinInfo {
    let el: AXUIElement
    let pid: pid_t
    let title: String
    let frame: CGRect   // top-left coordinates
    let icon: NSImage?
}

enum AX {
    static var trusted: Bool { AXIsProcessTrusted() }

    static func prompt() {
        let key = kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String
        _ = AXIsProcessTrustedWithOptions([key: true] as CFDictionary)
    }

    static func openSettings() {
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility") {
            NSWorkspace.shared.open(url)
        }
    }

    static func attr(_ el: AXUIElement, _ name: String) -> CFTypeRef? {
        var v: CFTypeRef?
        return AXUIElementCopyAttributeValue(el, name as CFString, &v) == .success ? v : nil
    }

    static func pid(_ el: AXUIElement) -> pid_t {
        var p: pid_t = 0
        AXUIElementGetPid(el, &p)
        return p
    }

    static func frame(_ el: AXUIElement) -> CGRect? {
        guard let pv = attr(el, kAXPositionAttribute), let sv = attr(el, kAXSizeAttribute),
              CFGetTypeID(pv) == AXValueGetTypeID(), CFGetTypeID(sv) == AXValueGetTypeID() else { return nil }
        var p = CGPoint.zero, s = CGSize.zero
        AXValueGetValue(pv as! AXValue, .cgPoint, &p)
        AXValueGetValue(sv as! AXValue, .cgSize, &s)
        return CGRect(origin: p, size: s)
    }

    static func setFrame(_ el: AXUIElement, _ r: CGRect) {
        // Apps with "enhanced UI" on animate every change and fight the move: switch it off meanwhile.
        let app = AXUIElementCreateApplication(pid(el))
        let enhanced = (attr(app, "AXEnhancedUserInterface") as? Bool) ?? false
        if enhanced { AXUIElementSetAttributeValue(app, "AXEnhancedUserInterface" as CFString, kCFBooleanFalse) }
        var p = r.origin, s = r.size
        // Position, size, position again: a window moved onto a smaller screen is clamped until it shrinks.
        if let v = AXValueCreate(.cgPoint, &p) { AXUIElementSetAttributeValue(el, kAXPositionAttribute as CFString, v) }
        if let v = AXValueCreate(.cgSize, &s) { AXUIElementSetAttributeValue(el, kAXSizeAttribute as CFString, v) }
        if let v = AXValueCreate(.cgPoint, &p) { AXUIElementSetAttributeValue(el, kAXPositionAttribute as CFString, v) }
        if enhanced { AXUIElementSetAttributeValue(app, "AXEnhancedUserInterface" as CFString, kCFBooleanTrue) }
    }

    static func raise(_ el: AXUIElement) {
        AXUIElementPerformAction(el, kAXRaiseAction as CFString)
    }

    static func focus(_ el: AXUIElement) {
        NSRunningApplication(processIdentifier: pid(el))?.activate(options: [.activateIgnoringOtherApps])
        AXUIElementSetAttributeValue(el, kAXMainAttribute as CFString, kCFBooleanTrue)
        raise(el)
    }

    // The two windows trade places. a = the dragged window, aFrame = where it was before the drag.
    @discardableResult
    static func swap(_ a: AXUIElement, _ aFrame: CGRect, _ b: AXUIElement) -> Bool {
        if CFEqual(a, b) { return false }
        guard let bFrame = frame(b) else { return false }
        setFrame(b, aFrame)
        setFrame(a, bFrame)
        raise(b)
        raise(a)
        return true
    }

    // The window under a point (top-left coordinates).
    static func windowAt(_ p: CGPoint) -> AXUIElement? {
        let sys = AXUIElementCreateSystemWide()
        var hit: AXUIElement?
        guard AXUIElementCopyElementAtPosition(sys, Float(p.x), Float(p.y), &hit) == .success, let e = hit else { return nil }
        if (attr(e, kAXRoleAttribute) as? String) == (kAXWindowRole as String) { return e }
        if let w = attr(e, kAXWindowAttribute), CFGetTypeID(w) == AXUIElementGetTypeID() { return (w as! AXUIElement) }
        return nil
    }

    private static func axWindows(_ pid: pid_t) -> [(AXUIElement, CGRect)] {
        let app = AXUIElementCreateApplication(pid)
        AXUIElementSetMessagingTimeout(app, 0.25)
        guard let arr = attr(app, kAXWindowsAttribute) as? [AXUIElement] else { return [] }
        return arr.compactMap { el in
            if (attr(el, kAXMinimizedAttribute) as? Bool) == true { return nil }
            guard let f = frame(el) else { return nil }
            return (el, f)
        }
    }

    private static func near(_ a: CGRect, _ b: CGRect) -> Bool {
        abs(a.minX - b.minX) <= 2 && abs(a.minY - b.minY) <= 2 && abs(a.width - b.width) <= 2 && abs(a.height - b.height) <= 2
    }

    // Normal app windows on screen, front-most first. CGWindowList gives the order; the Accessibility
    // API gives the handles that can be moved, matched by app and frame.
    static func windows() -> [WinInfo] {
        guard trusted,
              let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]]
        else { return [] }
        let me = getpid()
        var cache: [pid_t: [(AXUIElement, CGRect)]] = [:]
        var out: [WinInfo] = []
        for w in list {
            guard (w[kCGWindowLayer as String] as? NSNumber)?.intValue == 0,
                  let pidNum = w[kCGWindowOwnerPID as String] as? NSNumber,
                  let bd = w[kCGWindowBounds as String] as? NSDictionary,
                  let b = CGRect(dictionaryRepresentation: bd as CFDictionary),
                  b.width >= 160, b.height >= 120 else { continue }
            let pid = pidNum.int32Value
            if pid == me { continue }
            if let a = w[kCGWindowAlpha as String] as? NSNumber, a.doubleValue <= 0.01 { continue }
            if cache[pid] == nil { cache[pid] = axWindows(pid) }
            guard var cands = cache[pid], let i = cands.firstIndex(where: { near($0.1, b) }) else { continue }
            let el = cands[i].0
            cands.remove(at: i)
            cache[pid] = cands
            let app = NSRunningApplication(processIdentifier: pid)
            var title = (attr(el, kAXTitleAttribute) as? String) ?? ""
            if title.isEmpty { title = app?.localizedName ?? "Window" }
            out.append(WinInfo(el: el, pid: pid, title: title, frame: b, icon: app?.icon))
        }
        return out
    }
}
