import Foundation
import Testing
@testable import Runner

struct RunnerTests {
  @Test func appIdentity() {
    #expect(Bundle.main.bundleIdentifier == "de.craftos.craftosMobile")
    #expect(Bundle.main.object(forInfoDictionaryKey: "CFBundleDisplayName") as? String == "CraftOS")
  }

  @Test func continuousTime() async throws {
    let before = try OfflineDevice.sample()
    try await Task.sleep(nanoseconds: 10_000_000)
    let after = try OfflineDevice.sample()
    let first = try #require(before["uptime"] as? Int64)
    let second = try #require(after["uptime"] as? Int64)
    #expect(second > first)
    #expect(before["boot"] as? String == after["boot"] as? String)
    #expect(try OfflineDevice.uptime(ticks: 24_000, numerator: 125, denominator: 3) == 1000)
    #expect(throws: DeviceError.self) {
      try OfflineDevice.uptime(ticks: 1, numerator: 1, denominator: 0)
    }
    #expect(throws: DeviceError.self) {
      try OfflineDevice.uptime(ticks: .max, numerator: .max, denominator: 1)
    }
  }

  @Test func backupExclusion() throws {
    let fs = FileManager.default
    let dir = fs.temporaryDirectory.appendingPathComponent(UUID().uuidString, isDirectory: true)
    try fs.createDirectory(at: dir, withIntermediateDirectories: false)
    defer { try? fs.removeItem(at: dir) }
    let file = dir.appendingPathComponent("empty")
    try Data().write(to: file)
    for item in [dir, file] {
      try OfflineVault.excludeFromBackup(item)
      #expect(try item.resourceValues(forKeys: [.isExcludedFromBackupKey]).isExcludedFromBackup == true)
    }
  }

  @Test func scopedRequest() throws {
    let ids = (1...7).map { "00000000-0000-0000-0000-00000000000" + String($0) }
    let profile = Array(ids.prefix(5))
    let challenge: [Any] = [ids[5], ids[6], Int64(0)]
    let request = try OfflineRequest(["profile": profile, "create": true, "challenge": challenge])
    let source = "CraftOS offline v1\n" + profile.joined(separator: "/") + "\n" + ids[5] + "/" + ids[6] + "/0"
    #expect(request.proof == Data(source.utf8))
    for index in 0..<5 {
      var changed = profile
      changed[index] = ids[6]
      let other = try OfflineRequest(["profile": changed, "create": false])
      #expect(request.name != other.name)
    }
    #expect(throws: DeviceError.self) {
      try OfflineRequest(["profile": profile, "create": true])
    }
  }

  @Test func continuityWitness() throws {
    let ids = (0..<6).map { _ in UUID().uuidString.lowercased() }
    let first = try OfflineRequest(["profile": Array(ids.prefix(5)), "create": false])
    let other = try OfflineRequest(["profile": Array(ids.dropFirst()), "create": false])
    let own = OfflineContinuity(first)
    let foreign = OfflineContinuity(other)
    defer { try? own.invalidate(); try? foreign.invalidate() }
    try own.invalidate()
    try foreign.invalidate()
    #expect(throws: DeviceError.self) { _ = try own.read() }
    let before = try own.rotate()
    let second = try foreign.rotate()
    #expect(before.count == 32)
    #expect(before != second)
    #expect(try own.read() == before)
    try own.invalidate()
    #expect(throws: DeviceError.self) { _ = try own.read() }
    #expect(try foreign.read() == second)
    #expect(try own.rotate() != before)
  }

  #if targetEnvironment(simulator)
  @Test func unsecuredDevice() {
    // Fresh simulator without a passcode-backed enclave. Never substitute
    // software keys or fall through to an unprotected local profile.
    let ids = (0..<7).map { _ in UUID().uuidString.lowercased() }
    let challenge: [Any] = [ids[5], ids[6], Int64(0)]
    let parameters: [String: Any] = [
      "profile": Array(ids.prefix(5)), "create": true, "challenge": challenge
    ]
    #expect(throws: DeviceError.self) {
      _ = try OfflineVault(OfflineRequest(parameters)).open()
    }
  }
  #endif
}
