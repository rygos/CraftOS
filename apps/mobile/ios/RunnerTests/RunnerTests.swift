import Flutter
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

  // Pure request/clock tests only, independent of Keychain or enclave.
  private func attendanceArguments() -> [String: Any] {
    [
      "profile": (1...5).map { "00000000-0000-0000-0000-00000000000" + String($0) },
      "session": "00000000-0000-0000-0000-000000000006",
      "revision": Int64(7), "digest": String(repeating: "A", count: 64),
      "witness": Data((0..<32).map { UInt8($0) }),
      "boot": "ios/AAAAAAAA-AAAA-AAAA-AAAA-AAAAAAAAAAAA",
      "observedUtc": Int64(1000), "observedUptime": Int64(500), "remaining": Int64(100)
    ]
  }

  @Test func attendanceFixedDomainAndClock() throws {
    var args = attendanceArguments()
    let request = try OfflineAttendanceRequest(args)
    let session = try #require(args["session"] as? String)
    let digest = try #require(args["digest"] as? String)
    let boot = try #require(args["boot"] as? String)
    let originalWitness = try #require(args["witness"] as? Data)
    let profile = try #require(args["profile"] as? [String])
    let expected = Data("CraftOS mobile own-attendance delivery v1\n\(session)/7\n\(digest)".utf8)
    #expect(request.canonicalBytes == expected)
    #expect(request.currentRevision == 7)
    #expect(request.profile == profile)
    var changed = profile
    changed[0] = session
    args["profile"] = changed
    args["witness"] = Data(repeating: 0, count: 32)
    #expect(request.profile == profile)
    #expect(request.witnessMatches(originalWitness))
    #expect(!request.witnessMatches(Data(repeating: 0, count: 32)))
    #expect(!request.witnessMatches(Data(repeating: 0, count: 31)))
    var copied = request.canonicalBytes
    let copiedCount = copied.count
    copied.resetBytes(in: 0..<copiedCount)
    #expect(request.canonicalBytes == expected)
    #expect(request.validAt(boot: boot, utc: 1000, uptime: 500))
    #expect(request.validAt(boot: boot, utc: 1099, uptime: 500))
    #expect(request.validAt(boot: boot, utc: 1000, uptime: 599))
    #expect(!request.validAt(boot: boot, utc: 1100, uptime: 500))
    #expect(!request.validAt(boot: boot, utc: 1000, uptime: 600))
    #expect(!request.validAt(boot: boot, utc: 999, uptime: 599))
    #expect(!request.validAt(boot: boot, utc: 1099, uptime: 499))
    #expect(!request.validAt(boot: "ios/BBBBBBBB-BBBB-BBBB-BBBB-BBBBBBBBBBBB", utc: 1000, uptime: 500))
    #expect(!request.validAt(boot: boot, utc: .max, uptime: .max))
  }

  @Test func attendanceWitnessOwnsBytesFromExternalBuffer() throws {
    // Foundation Data can refer to externally owned memory. The parsed
    // request must preserve its own witness even if that storage changes.
    let storage = UnsafeMutablePointer<UInt8>.allocate(capacity: 32)
    for index in 0..<32 {
      storage.advanced(by: index).initialize(to: UInt8(index))
    }
    defer {
      storage.deinitialize(count: 32)
      storage.deallocate()
    }
    let borrowed = Data(bytesNoCopy: UnsafeMutableRawPointer(storage),
                        count: 32, deallocator: .none)
    let original = Data((0..<32).map { UInt8($0) })
    var args = attendanceArguments()
    args["witness"] = borrowed
    let request = try OfflineAttendanceRequest(args)
    #expect(request.witnessMatches(original))
    storage[0] = 255
    // Positive control that this synthetic buffer really was borrowed.
    #expect(borrowed[0] == 255)
    #expect(request.witnessMatches(original))
    #expect(!request.witnessMatches(borrowed))
  }

  @Test func attendanceStrictParser() throws {
    let args = attendanceArguments()
    func reject(_ field: String, _ value: Any) {
      var changed = args
      changed[field] = value
      #expect(throws: DeviceError.self) { _ = try OfflineAttendanceRequest(changed) }
    }
    for field in args.keys {
      var missing = args
      missing.removeValue(forKey: field)
      #expect(throws: DeviceError.self) { _ = try OfflineAttendanceRequest(missing) }
    }
    for field in ["message", "bytes", "domain", "challenge", "create", "key", "access", "alias"] {
      reject(field, true)
    }
    let profile = try #require(args["profile"] as? [String])
    reject("profile", Array(profile.dropLast()))
    reject("profile", profile + [profile[0]])
    reject("profile", Array(repeating: "AAAAAAAA-AAAA-AAAA-AAAA-AAAAAAAAAAAA", count: 5))
    reject("profile", Array(repeating: "00000000-0000-0000-0000-000000000000", count: 5))
    reject("session", "00000000-0000-0000-0000-000000000000")
    reject("session", "AAAAAAAA-AAAA-AAAA-AAAA-AAAAAAAAAAAA")
    reject("session", "1-1-1-1-1")
    let invalidRevisions: [Any] = [
      Int64(0), Int64(-1), Int64(9_007_199_254_740_992), Int64.max,
      UInt64.max, true, Double(7), "7", NSNumber(value: 7),
      NSNumber(value: true), NSNumber(value: 7.0)
    ]
    for revision in invalidRevisions { reject("revision", revision) }
    var maximum = args
    maximum["revision"] = Int64(9_007_199_254_740_991)
    let maximumRequest = try OfflineAttendanceRequest(maximum)
    #expect(maximumRequest.currentRevision == 9_007_199_254_740_991)
    var integral = args
    integral["revision"] = Int32(7)
    let integralRequest = try OfflineAttendanceRequest(integral)
    let baselineRequest = try OfflineAttendanceRequest(args)
    #expect(integralRequest.canonicalBytes == baselineRequest.canonicalBytes)
    let digest = try #require(args["digest"] as? String)
    for invalid in [String(repeating: "a", count: 64), String(repeating: "G", count: 64),
                    digest + "\n", String(repeating: "Ａ", count: 64), ""] {
      reject("digest", invalid)
    }
    reject("witness", Data(count: 31))
    reject("witness", Data(count: 33))
    reject("witness", Array(repeating: UInt8(0), count: 32))
    for boot in ["ios/00000000-0000-0000-0000-000000000000",
                 "ios/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa", "ios/42", "android/42", ""] {
      reject("boot", boot)
    }
    reject("observedUtc", Int64(-1))
    reject("observedUptime", Int64(-1))
    reject("observedUtc", Double(1000))
    reject("observedUptime", true)
    reject("remaining", Int64(0))
    reject("remaining", Int64(-1))
    reject("remaining", Int64(2_592_000_000_001))
    var budget = args
    budget["remaining"] = Int64(2_592_000_000_000)
    let maximumBudget = try OfflineAttendanceRequest(budget)
    let boot = try #require(args["boot"] as? String)
    #expect(maximumBudget.validAt(boot: boot, utc: 1000, uptime: 500))
  }

  @Test func attendanceCodecTypedInput() throws {
    var args = attendanceArguments()
    let witness = try #require(args["witness"] as? Data)
    args["witness"] = FlutterStandardTypedData(bytes: witness)
    func signed(_ value: Int64) -> FlutterStandardTypedData {
      var copy = value
      return FlutterStandardTypedData(int64: withUnsafeBytes(of: &copy) { Data($0) })
    }
    let numericFields = ["revision", "observedUtc", "observedUptime", "remaining"]
    for field in numericFields {
      args[field] = signed(try #require(args[field] as? Int64))
    }
    // Round trip the actual Flutter codec, not manually inferred Swift casts.
    let codec = FlutterStandardMessageCodec.sharedInstance()
    func decoded(_ args: [String: Any]) -> Any? {
      codec.decode(codec.encode(args))
    }
    let request = try OfflineDevice.attendanceInput(decoded(args))
    let pure = try OfflineAttendanceRequest(attendanceArguments())
    #expect(request.canonicalBytes == pure.canonicalBytes)
    #expect(request.witnessMatches(witness))
    let invalidValues: [Any] = [
      true, Int64(7), Double(7), Double(7.25), "7", [Int64(7)],
      FlutterStandardTypedData(bytes: Data(count: 8)),
      FlutterStandardTypedData(int32: Data(count: 8)),
      FlutterStandardTypedData(float64: Data(count: 8)),
      FlutterStandardTypedData(int64: Data()),
      FlutterStandardTypedData(int64: Data(count: 16))
    ]
    for field in numericFields {
      for value in invalidValues {
        var invalid = args
        invalid[field] = value
        #expect(throws: DeviceError.self) {
          _ = try OfflineDevice.attendanceInput(decoded(invalid))
        }
      }
    }
    var typedWords = args
    typedWords["witness"] = FlutterStandardTypedData(int32: witness)
    #expect(throws: DeviceError.self) {
      _ = try OfflineDevice.attendanceInput(decoded(typedWords))
    }
    var extra = args
    extra["alias"] = "not-allowed"
    #expect(throws: DeviceError.self) {
      _ = try OfflineDevice.attendanceInput(decoded(extra))
    }
    var maximum = args
    maximum["revision"] = signed(9_007_199_254_740_991)
    let maximumRequest = try OfflineDevice.attendanceInput(decoded(maximum))
    #expect(maximumRequest.currentRevision == 9_007_199_254_740_991)
    maximum["revision"] = signed(Int64.max)
    #expect(throws: DeviceError.self) {
      _ = try OfflineDevice.attendanceInput(decoded(maximum))
    }
  }

  @Test func attendanceMissingProfileNeverCreates() throws {
    var args = attendanceArguments()
    args["profile"] = (0..<5).map { _ in UUID().uuidString.lowercased() }
    let request = try OfflineAttendanceRequest(args)
    let profile = try OfflineRequest(["profile": request.profile, "create": false])
    #expect(throws: (any Error).self) {
      _ = try OfflineVault(profile).signAttendance(request)
    }
    #expect(throws: DeviceError.self) { _ = try OfflineContinuity(profile).read() }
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
