// Shows a small list in the top right corner, above other windows including full-screen games.
// Reads one JSON object per line on stdin: {"title": "...", "items": ["..."]}. No items hides it.
// Control-Option-L hides or shows it. Never takes focus or clicks.
import AppKit
import Carbon.HIToolbox

struct Content: Decodable { var title: String; var items: [String] }

func makeView(_ c: Content, maxHeight: CGFloat) -> NSView {
    let row: CGFloat = 17, pad: CGFloat = 12, head: CGFloat = 40, foot: CGFloat = 20
    let rows = max(5, min(28, Int((maxHeight - head - foot) / row)))
    let columns = (c.items.count + rows - 1) / rows
    let used = min(rows, c.items.count)
    let font = NSFont.systemFont(ofSize: 12, weight: .medium)
    func wide(_ s: String, _ f: NSFont) -> CGFloat { ceil((s as NSString).size(withAttributes: [.font: f]).width) + 6 }
    let widths = (0..<columns).map { n in
        min(210, c.items[(n * rows)..<min((n + 1) * rows, c.items.count)].map { wide($0, font) }.max() ?? 0) + 10
    }
    let titleFont = NSFont.systemFont(ofSize: 13, weight: .bold), hint = "Control-Option-L to hide"
    let small = NSFont.systemFont(ofSize: 10)
    let title = "\(c.title): \(c.items.count) left"
    let w = max(widths.reduce(0, +), wide(title, titleFont), wide(hint, small)) + pad * 2 + 4
    let h = head + CGFloat(used) * row + foot
    let v = NSView(frame: NSRect(x: 0, y: 0, width: w, height: h))
    v.wantsLayer = true
    v.layer!.backgroundColor = NSColor(white: 0.05, alpha: 0.62).cgColor
    v.layer!.cornerRadius = 6
    v.layer!.masksToBounds = true
    let bar = NSView(frame: NSRect(x: 0, y: h - 3, width: w, height: 3))
    bar.wantsLayer = true
    bar.layer!.backgroundColor = NSColor(red: 0.85, green: 0.1, blue: 0.13, alpha: 1).cgColor
    v.addSubview(bar)
    func label(_ s: String, _ f: NSFont, _ color: NSColor, _ r: NSRect) {
        let l = NSTextField(labelWithString: s)
        l.font = f; l.textColor = color; l.lineBreakMode = .byTruncatingTail; l.frame = r
        v.addSubview(l)
    }
    label(title, titleFont, .white, NSRect(x: pad, y: h - 32, width: w - pad * 2, height: 18))
    var x = pad
    for n in 0..<columns {
        for (i, s) in c.items[(n * rows)..<min((n + 1) * rows, c.items.count)].enumerated() {
            label(s, font, NSColor(white: 0.95, alpha: 1),
                  NSRect(x: x, y: h - head - CGFloat(i + 1) * row, width: widths[n] - 6, height: row))
        }
        x += widths[n]
    }
    label(hint, small, NSColor(white: 0.7, alpha: 1), NSRect(x: pad, y: 4, width: w - pad * 2, height: 14))
    return v
}

let app = NSApplication.shared
app.setActivationPolicy(.accessory)
let args = CommandLine.arguments
if args.count == 4, args[1] == "--snapshot" {
    let v = makeView(try! JSONDecoder().decode(Content.self, from: Data(args[3].utf8)), maxHeight: 700)
    let rep = v.bitmapImageRepForCachingDisplay(in: v.bounds)!
    v.cacheDisplay(in: v.bounds, to: rep)
    try! rep.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: args[2]))
    exit(0)
}

final class List {
    var content = Content(title: "", items: [])
    var hidden = false
    let panel: NSPanel
    init() {
        panel = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.level = .screenSaver
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        panel.ignoresMouseEvents = true
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
    }
    func draw() {
        guard !hidden, !content.items.isEmpty, let f = (NSScreen.main ?? NSScreen.screens.first)?.frame else {
            return panel.orderOut(nil)
        }
        let v = makeView(content, maxHeight: f.height * 0.65)
        panel.setFrame(NSRect(x: f.maxX - v.frame.width - 16, y: f.maxY - v.frame.height - 44,
                              width: v.frame.width, height: v.frame.height), display: false)
        panel.contentView = v
        panel.orderFrontRegardless()
    }
}
let list = List()

var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
InstallEventHandler(GetApplicationEventTarget(), { _, _, _ in
    list.hidden.toggle(); list.draw()
    return noErr
}, 1, &spec, nil, nil)
var hotKey: EventHotKeyRef?
let registered = RegisterEventHotKey(UInt32(kVK_ANSI_L), UInt32(controlKey | optionKey),
                                     EventHotKeyID(signature: 0x484C5354, id: 1), GetApplicationEventTarget(), 0, &hotKey)
if registered != noErr { fputs("Control-Option-L is already used by another app\n", stderr) }

Thread.detachNewThread {
    while let line = readLine() {
        guard let c = try? JSONDecoder().decode(Content.self, from: Data(line.utf8)) else { continue }
        DispatchQueue.main.async { list.content = c; list.draw() }
    }
    exit(0)
}
app.run()
