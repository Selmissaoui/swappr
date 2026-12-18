import AppKit

let args = CommandLine.arguments
_ = NSApplication.shared

func argAfter(_ flag: String) -> String? {
    guard let i = args.firstIndex(of: flag) else { return nil }
    return i + 1 < args.count && !args[i + 1].hasPrefix("--") ? args[i + 1] : FileManager.default.currentDirectoryPath
}

if let i = args.firstIndex(of: "--testwindow"), i + 1 < args.count {
    TestWindow.run(args[i + 1])
}
if let dir = argAfter("--selftest") {
    exit(SelfTest.run(dir: dir))
}
if let dir = argAfter("--screenshots") {
    Shots.run(dir: dir)
    exit(0)
}

let delegate = AppDelegate()
NSApplication.shared.delegate = delegate
NSApplication.shared.setActivationPolicy(.accessory)
NSApplication.shared.run()
