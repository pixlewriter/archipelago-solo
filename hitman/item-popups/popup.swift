// Shows small popups above other windows, including full-screen games.
// Reads one popup per line on stdin: title <TAB> subtitle. Never takes focus or clicks.
import AppKit

func makeView(_ title: String, _ sub: String) -> NSView {
    let w: CGFloat = 420, h: CGFloat = 74
    let v = NSView(frame: NSRect(x: 0, y: 0, width: w, height: h))
    v.wantsLayer = true
    v.layer!.backgroundColor = NSColor(white: 0.07, alpha: 0.94).cgColor
    v.layer!.cornerRadius = 6
    v.layer!.masksToBounds = true
    let bar = NSView(frame: NSRect(x: 0, y: 0, width: 6, height: h))
    bar.wantsLayer = true
    bar.layer!.backgroundColor = NSColor(red: 0.85, green: 0.1, blue: 0.13, alpha: 1).cgColor
    v.addSubview(bar)
    func label(_ s: String, _ size: CGFloat, _ weight: NSFont.Weight, _ c: NSColor, _ y: CGFloat, _ lh: CGFloat) {
        let l = NSTextField(labelWithString: s)
        l.font = .systemFont(ofSize: size, weight: weight)
        l.textColor = c
        l.lineBreakMode = .byTruncatingTail
        l.frame = NSRect(x: 22, y: y, width: w - 38, height: lh)
        v.addSubview(l)
    }
    label(title, 18, .bold, .white, 36, 25)
    label(sub, 13, .regular, NSColor(white: 0.75, alpha: 1), 14, 18)
    return v
}

let app = NSApplication.shared
app.setActivationPolicy(.accessory)
let args = CommandLine.arguments
if args.count == 5, args[1] == "--snapshot" {
    let v = makeView(args[3], args[4])
    let rep = v.bitmapImageRepForCachingDisplay(in: v.bounds)!
    v.cacheDisplay(in: v.bounds, to: rep)
    try! rep.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: args[2]))
    exit(0)
}
let maxAlpha = CGFloat(Double(ProcessInfo.processInfo.environment["POPUP_ALPHA"] ?? "1") ?? 1)

final class Popups {
    var queue: [(String, String)] = []
    var busy = false, closing = false
    var panel: NSPanel?
    func add(_ t: String, _ s: String) { queue.append((t, s)); next() }
    func finish() { closing = true; if !busy { exit(0) } }
    func next() {
        guard !busy else { return }
        if queue.isEmpty { if closing { exit(0) }; return }
        busy = true
        let (t, s) = queue.removeFirst()
        let v = makeView(t, s)
        let p = NSPanel(contentRect: v.frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        p.isOpaque = false
        p.backgroundColor = .clear
        p.level = .screenSaver
        p.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        p.ignoresMouseEvents = true
        p.hidesOnDeactivate = false
        p.isReleasedWhenClosed = false
        p.contentView = v
        if let f = (NSScreen.main ?? NSScreen.screens.first)?.frame {
            p.setFrameOrigin(NSPoint(x: f.midX - v.frame.width / 2, y: f.maxY - v.frame.height - 60))
        }
        p.alphaValue = 0
        p.orderFrontRegardless()
        panel = p
        NSAnimationContext.runAnimationGroup { $0.duration = 0.2; p.animator().alphaValue = maxAlpha }
        // Shorter when several are waiting, so bursts don't lag behind.
        DispatchQueue.main.asyncAfter(deadline: .now() + (queue.count > 2 ? 1.5 : 4)) {
            NSAnimationContext.runAnimationGroup({ $0.duration = 0.25; p.animator().alphaValue = 0 }, completionHandler: {
                p.orderOut(nil); self.panel = nil; self.busy = false; self.next()
            })
        }
    }
}
let popups = Popups()
Thread.detachNewThread {
    while let line = readLine() {
        let parts = line.split(separator: "\t", maxSplits: 1, omittingEmptySubsequences: false).map(String.init)
        DispatchQueue.main.async { popups.add(parts[0], parts.count > 1 ? parts[1] : "") }
    }
    DispatchQueue.main.async { popups.finish() }
}
app.run()
