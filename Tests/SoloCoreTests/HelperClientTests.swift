import Foundation
import Testing
@testable import SoloCore

struct HelperClientTests {
    @Test func talksToTheRealHelper() async throws {
        let helper = realHelper()
        let d = try await helper.describe(.hitman)
        #expect(d.levels.count == 22)
        #expect(d.defaults["goal_amount"] == .int(10))
        #expect(d.defaults["random_targets"] == .bool(true))
        #expect(try await helper.validate(d.defaults, game: .hitman).isEmpty)
        #expect(try await helper.validate(d.defaults.merging(["goal_amount": .int(21)]) { $1 }, game: .hitman)
            == [Problem(section: "Goal", message: "You need 21 missions to win, but only 20 are included.")])
    }

    @Test func createsAGameAndReadsItsSpoilerLog() async throws {
        let helper = realHelper()
        let base = try temporaryFolder()
        let store = await GameStore(root: base.appending(path: "Games"), support: base.appending(path: "S"), helper: helper)
        let g = try await store.create(name: "Real", kind: .hitman, settings: helper.describe(.hitman).defaults)
        #expect(try await helper.progress(of: g.gameFile, game: .hitman).needed == 10)
        #expect(try await store.spoilerLog(for: g).contains("Goal Amount:                     10"))
    }

    @Test func reportsHelperErrors() async throws {
        await #expect(throws: DamagedGame.self) { try await realHelper().progress(of: URL(filePath: "/nowhere/AP_1.zip"), game: .hitman) }
    }

    @Test func helperRecoversAfterCrash() async throws {
        let helper = realHelper()
        let defaults = try await helper.describe(.hitman).defaults
        kill(try #require(await helper.processID), SIGKILL)
        try await Task.sleep(for: .milliseconds(300))
        #expect(try await helper.validate(defaults, game: .hitman).isEmpty)
    }

    @Test func requestInFlightFailsWhenHelperDies() async throws {
        let helper = realHelper()
        let answer = Task { try await helper.describe(.hitman) }
        while await helper.processID == nil { try await Task.sleep(for: .milliseconds(5)) }
        kill(try #require(await helper.processID), SIGKILL)
        await #expect(throws: SoloError.self) { _ = try await answer.value }
    }

    /// The helper lives inside the app, and extra files there break the app's signature.
    @Test func leavesNoFilesBesideTheHelper() async throws {
        let folder = try temporaryFolder(), script = folder.appending(path: "h.py")
        try "VALUE = 1".write(to: folder.appending(path: "part.py"), atomically: true, encoding: .utf8)
        try "import part".write(to: script, atomically: true, encoding: .utf8)
        let python = FileManager.default.homeDirectoryForCurrentUser.appending(path: "Archipelago/venv/bin/python")
        _ = try? await HelperClient(python: python, script: script).describe(.hitman)
        #expect(try FileManager.default.contentsOfDirectory(atPath: folder.path).sorted() == ["h.py", "part.py"])
    }

    @Test func steamsSettingsDontReachTheHelper() async throws {
        setenv("SOLO_FROM_STEAM", "1", 1)
        defer { unsetenv("SOLO_FROM_STEAM") }
        let script = try temporaryFolder().appending(path: "h.py")
        try """
        import json, os, sys
        for line in sys.stdin:
            print(json.dumps({"id": json.loads(line)["id"], "ok": True,
                              "result": {"problems": [{"section": "missions", "message": os.environ.get("SOLO_FROM_STEAM", "clean")}]}}), flush=True)
        """.write(to: script, atomically: true, encoding: .utf8)
        let h = HelperClient(python: home.appending(path: "Archipelago/venv/bin/python"), script: script)
        #expect(try await h.validate([:], game: .hitman).map(\.message) == ["clean"])
    }

    /// Waiting for a helper's answer must not use up the threads everything else runs on.
    @Test func manyIdleHelpersLeaveRoomForOtherWork() async throws {
        let folder = try temporaryFolder()
        defer { try? FileManager.default.removeItem(at: folder) }
        let script = folder.appending(path: "quick.py")
        try """
        import json, sys
        for line in sys.stdin:
            print(json.dumps({"id": json.loads(line)["id"], "ok": True, "result": {"problems": []}}), flush=True)
        """.write(to: script, atomically: true, encoding: .utf8)
        var helpers: [HelperClient] = []
        for _ in 0..<(ProcessInfo.processInfo.activeProcessorCount * 2) {
            let h = HelperClient(python: home.appending(path: "Archipelago/venv/bin/python"), script: script)
            #expect(try await h.validate([:], game: .shapez) == [])
            helpers.append(h)
        }
        #expect(helpers.count > ProcessInfo.processInfo.activeProcessorCount)
    }
}
