import Foundation
import Testing
@testable import SoloCore

/// Starting, asking and stopping. What the listener says is tested in Python.
@Suite struct HintServiceTests {
    private func listener(_ stage: inout Stage) throws {
        let file = try stage.script("hints.py", """
        import os, signal, sys
        out = open("hint events", "a", buffering=1)
        out.write("start " + " ".join(sys.argv[1:]) + "\\n")
        print('{"hints": null}', flush=True)
        for line in sys.stdin:
            out.write(line)
            if line.strip() == "/exit": sys.exit()
        out.write("closed\\n")
        """)
        stage.config.hintCommand = [python, file]
    }
    private func events(_ s: Stage) -> String { text(s.dir.appending(path: "hint events")) }

    @Test func aSoloRunHasAListenerThatStopsFirst() async throws {
        var stage = try Stage()
        stage.config.serverCommand = try stage.server()
        try listener(&stage)
        let s = MacServices(config: stage.config)
        try await s.startServer(stage.dir.appending(path: "AP_1.zip"))
        #expect(await eventually { events(stage) == "start --name=Agent47\n" })
        #expect(await s.askHint(5))
        #expect(await eventually { events(stage).hasSuffix("/hint 5\n") })
        #expect(await eventually { text(s.hintLog(shared: false)).contains("hints") })
        try await s.stopPart(.server)
        #expect(events(stage) == "start --name=Agent47\n/hint 5\n/exit\n")
        #expect(await !s.askHint(5))
    }

    @MainActor @Test func aSharedRunAsksThroughItsRoom() async throws {
        var stage = try Stage()
        try listener(&stage)
        let relay = try stage.script("relay.py", """
        import socket, sys
        s = socket.create_server(("127.0.0.1", \(stage.port)))
        print('{"room": "connected"}', flush=True)
        for line in sys.stdin:
            open("relay events", "a").write(line)
            if line.strip() == "/exit": sys.exit()
        """)
        stage.config.relayCommand = [python, relay]
        let store = GameStore(root: stage.dir.appending(path: "Games"), support: stage.dir.appending(path: "S"), helper: FakeHelper())
        let g = try store.join(robinsRoom, kind: .balatro), s = MacServices(config: stage.config)
        try await s.startServer(g, popups: false)
        #expect(await s.askHint(7))
        #expect(await eventually { text(stage.dir.appending(path: "relay events")) == "/hint 7\n" })
        #expect(events(stage) == "")
        #expect(s.hintLog(shared: true) == s.log(for: .server))
        try await s.stopPart(.server)
    }

    @Test func aListenerThatStoppedIsNoticed() async throws {
        var stage = try Stage()
        stage.config.serverCommand = try stage.server()
        stage.config.hintCommand = [python, try stage.script("hints.py", """
        import sys
        for line in sys.stdin: sys.exit(1)
        """)]
        let s = MacServices(config: stage.config)
        try await s.startServer(stage.dir.appending(path: "AP_1.zip"))
        #expect(await s.hearsHints())
        _ = await s.askHint(5)  // it breaks
        #expect(await eventually { await !s.hearsHints() })
        #expect(await s.isAlive(.server))
        await s.restartHints()
        #expect(await s.hearsHints())
        try await s.stopPart(.server)
        #expect(await !s.hearsHints())
    }

    @Test func aBrokenListenerDoesntStopTheGame() async throws {
        var stage = try Stage()
        stage.config.serverCommand = try stage.server()
        stage.config.hintCommand = ["/nowhere"]
        let s = MacServices(config: stage.config)
        try await s.startServer(stage.dir.appending(path: "AP_1.zip"))
        #expect(await s.isAlive(.server))
        #expect(await !s.askHint(5))
        await s.restartHints()
        #expect(await s.isAlive(.server))
        try await s.stopPart(.server)
    }

    @Test func aStoppedListenerCanBeStartedAgain() async throws {
        var stage = try Stage()
        stage.config.serverCommand = try stage.server()
        try listener(&stage)
        let s = MacServices(config: stage.config)
        try await s.startServer(stage.dir.appending(path: "AP_1.zip"))
        #expect(await eventually { events(stage) == "start --name=Agent47\n" })
        await s.restartHints()
        #expect(await eventually { events(stage) == "start --name=Agent47\n/exit\nstart --name=Agent47\n" })
        #expect(await s.askHint(5))
        try await s.stopPart(.server)
    }
}
