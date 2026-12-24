import AppKit
import SoloCore
import SwiftUI

@MainActor final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    let model: AppModel
    private var window: NSWindow!

    init(model: AppModel) { self.model = model }

    func applicationDidFinishLaunching(_ n: Notification) {
        NSApp.mainMenu = menu()
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 900, height: 660),
                          styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        window.title = "HITMAN solo archipelago"
        window.appearance = NSAppearance(named: .darkAqua)
        window.contentMinSize = NSSize(width: 820, height: 600)
        window.contentView = NSHostingView(rootView: RootView(model: model))
        window.isReleasedWhenClosed = false
        window.delegate = self
        window.center()
        window.setFrameAutosaveName("main")
        window.makeKeyAndOrderFront(nil)
        NSApp.activate()
        Task { await model.begin() }
        Demo.takePicturesIfAsked(model: model, window: window)
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ app: NSApplication) -> Bool { true }

    func windowShouldClose(_ sender: NSWindow) -> Bool {
        guard model.isPlaying else { return true }
        NSApp.terminate(nil)  // asks the question below
        return false
    }

    func applicationShouldTerminate(_ app: NSApplication) -> NSApplication.TerminateReply {
        guard model.isPlaying else { return .terminateNow }
        let ask = NSAlert()
        guard model.sequence.phase == .playing else {
            ask.messageText = "Your game is still starting or saving."
            ask.informativeText = "Try again in a moment."
            ask.runModal()
            return .terminateCancel
        }
        ask.messageText = "Save and stop your game?"
        ask.informativeText = "HITMAN needs this app to be open while you play."
        ask.addButton(withTitle: "Save and Stop")
        ask.addButton(withTitle: "Keep Playing")
        guard ask.runModal() == .alertFirstButtonReturn else { return .terminateCancel }
        Task { app.reply(toApplicationShouldTerminate: await model.saveAndStop() == .stopped) }
        return .terminateLater
    }

    private func menu() -> NSMenu {
        func submenu(_ title: String, _ items: [(String, Selector, String)]) -> NSMenuItem {
            let item = NSMenuItem(), m = NSMenu(title: title)
            for (t, action, key) in items { m.addItem(withTitle: t, action: action, keyEquivalent: key) }
            item.submenu = m
            return item
        }
        let main = NSMenu()
        main.addItem(submenu("HITMAN solo archipelago", [
            ("Hide", #selector(NSApplication.hide(_:)), "h"), ("Quit HITMAN solo archipelago", #selector(NSApplication.terminate(_:)), "q")]))
        main.addItem(submenu("Edit", [
            ("Undo", Selector(("undo:")), "z"), ("Cut", #selector(NSText.cut(_:)), "x"), ("Copy", #selector(NSText.copy(_:)), "c"),
            ("Paste", #selector(NSText.paste(_:)), "v"), ("Select All", #selector(NSText.selectAll(_:)), "a")]))
        main.addItem(submenu("Window", [
            ("Minimize", #selector(NSWindow.performMiniaturize(_:)), "m"), ("Close", #selector(NSWindow.performClose(_:)), "w")]))
        return main
    }
}

// Steam starts a new copy each time. If one is already open, show that one instead.
if !Demo.isOn, let id = Bundle.main.bundleIdentifier,
   let other = NSRunningApplication.runningApplications(withBundleIdentifier: id).first(where: { $0.processIdentifier != getpid() }) {
    other.activate()
    exit(0)
}

let app = NSApplication.shared
app.setActivationPolicy(.regular)
let delegate = AppDelegate(model: Demo.isOn ? Demo.model() : .live())
app.delegate = delegate
app.run()
