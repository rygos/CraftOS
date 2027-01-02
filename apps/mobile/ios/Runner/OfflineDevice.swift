import Darwin
import Flutter
import LocalAuthentication
import UIKit

final class OfflineDevice {
  // Continuous time includes sleep. A later process cannot prove the same boot
  // on all supported iOS versions. Its different marker forces online reauth.
  private static let process = UUID().uuidString
  private var busy = false
  private final class First {
    let record: Data
    let vault: OfflineVault
    init(_ request: OfflineRequest, _ record: Data) {
      self.record = record
      vault = OfflineVault(request)
    }
  }
  private var pending: First?
  private var confirmed: First?
  private var pause: NSObjectProtocol?

  init() {
    pause = NotificationCenter.default.addObserver(
      forName: UIApplication.willResignActiveNotification, object: nil, queue: .main
    ) { [weak self] _ in self?.clearConfirmed() }
  }

  private func clearConfirmed() {
    confirmed?.vault.discardFirst()
    confirmed = nil
  }

  deinit {
    if let pause { NotificationCenter.default.removeObserver(pause) }
    pending?.vault.discardFirst()
    clearConfirmed()
  }
  private static let continuityQueue = DispatchQueue(label: "de.craftos.offline.continuity")

  static func uptime(ticks: UInt64, numerator: UInt32, denominator: UInt32) throws -> Int64 {
    guard numerator > 0, denominator > 0 else { throw DeviceError.unavailable }
    let product = ticks.multipliedFullWidth(by: UInt64(numerator))
    let divisor = UInt64(denominator) * 1000
    guard product.high < divisor,
          let elapsed = Int64(exactly: divisor.dividingFullWidth(product).quotient)
    else { throw DeviceError.unavailable }
    return elapsed
  }

  static func sample() throws -> [String: Any] {
    var basis = mach_timebase_info_data_t()
    guard mach_timebase_info(&basis) == KERN_SUCCESS else { throw DeviceError.unavailable }
    let elapsed = try uptime(ticks: mach_continuous_time(), numerator: basis.numer, denominator: basis.denom)
    return ["boot": "ios/" + process, "uptime": elapsed,
            "utc": Int64(Date().timeIntervalSince1970 * 1_000_000)]
  }

  private var ready: Bool {
    UIApplication.shared.isProtectedDataAvailable &&
      LAContext().canEvaluatePolicy(.deviceOwnerAuthentication, error: nil)
  }

  // Use typed signed-64 arrays, not NSNumber, whose original numeric
  // encoding Foundation need not preserve. Flutter's StandardMessageCodec
  // typed arrays use native endianness; copy the exact eight bytes into an
  // aligned Int64 value. No scalar, bool, float, or different typed array.
  static func attendanceInput(_ raw: Any?) throws -> OfflineAttendanceRequest {
    let byteType = FlutterStandardTypedData(bytes: Data()).type
    let signedType = FlutterStandardTypedData(int64: Data()).type
    guard var args = raw as? [String: Any],
          let witness = args["witness"] as? FlutterStandardTypedData,
          witness.type == byteType, witness.elementSize == 1, witness.elementCount == 32
    else { throw DeviceError.unavailable }
    args["witness"] = Data(Array(witness.data))
    for field in ["revision", "observedUtc", "observedUptime", "remaining"] {
      guard let typed = args[field] as? FlutterStandardTypedData,
            typed.type == signedType, typed.elementSize == 8,
            typed.elementCount == 1, typed.data.count == 8
      else { throw DeviceError.unavailable }
      var integer: Int64 = 0
      _ = withUnsafeMutableBytes(of: &integer) { typed.data.copyBytes(to: $0) }
      args[field] = integer
    }
    return try OfflineAttendanceRequest(args)
  }

  private static func attendanceClock(_ request: OfflineAttendanceRequest) throws {
    let current = try sample()
    guard let boot = current["boot"] as? String,
          let utc = current["utc"] as? Int64,
          let uptime = current["uptime"] as? Int64,
          request.validAt(boot: boot, utc: utc, uptime: uptime)
    else { throw DeviceError.unavailable }
  }

  private static func attendanceWitness(_ request: OfflineAttendanceRequest, profile: OfflineRequest) throws {
    let witness = try continuityQueue.sync { try OfflineContinuity(profile).read() }
    guard request.witnessMatches(witness) else { throw DeviceError.unavailable }
    try attendanceClock(request)
  }

  func handle(_ call: FlutterMethodCall, result: @escaping FlutterResult) {
    let unavailable = FlutterError(code: "unavailable", message: nil, details: nil)
    switch call.method {
    case "clock":
      guard ready, let sample = try? Self.sample() else { return result(unavailable) }
      result(sample)
    case "continuity", "rotateContinuity", "invalidateContinuity":
      guard let parameters = call.arguments as? [String: Any],
            let request = try? OfflineRequest(parameters),
            !request.create, request.proof == nil else { return result(unavailable) }
      Self.continuityQueue.async {
        let response: Any
        do {
          let witness = OfflineContinuity(request)
          if call.method == "invalidateContinuity" {
            try witness.invalidate()
            response = true
          } else {
            let bytes = try (call.method == "continuity" ? witness.read() : witness.rotate())
            response = FlutterStandardTypedData(bytes: bytes)
          }
        } catch { response = unavailable }
        DispatchQueue.main.async { result(response) }
      }
    case "signAttendanceDelivery":
      guard !busy, ready,
            let request = try? Self.attendanceInput(call.arguments),
            (try? Self.attendanceClock(request)) != nil,
            let profile = try? OfflineRequest(["profile": request.profile, "create": false])
      else { return result(unavailable) }
      busy = true
      DispatchQueue.global(qos: .userInitiated).async {
        let proof: [String: Data]?
        do {
          try Self.attendanceWitness(request, profile: profile)
          // Fresh SecureEnclave context: the existing passcode-gated
          // signing operation may prompt. Never hold the continuity queue
          // across this OS prompt; current revocation can invalidate it.
          let signed = try OfflineVault(profile).signAttendance(request)
          try Self.attendanceWitness(request, profile: profile)
          proof = signed
        } catch { proof = nil }
        DispatchQueue.main.async {
          self.busy = false
          guard let proof = proof, self.ready,
                (try? Self.attendanceClock(request)) != nil
          else { return result(unavailable) }
          result(proof.mapValues { FlutterStandardTypedData(bytes: $0) })
        }
      }
    case "discardFirst":
      guard let parameters = call.arguments as? [String: Any],
            let request = try? OfflineRequest(parameters),
            let record = request.firstRecord else { return result(unavailable) }
      if pending?.record == record {
        pending?.vault.discardFirst()
        pending = nil
      }
      if confirmed?.record == record { clearConfirmed() }
      result(nil)
    case "confirmFirst":
      guard !busy, ready, UIApplication.shared.applicationState == .active,
            let parameters = call.arguments as? [String: Any],
            let request = try? OfflineRequest(parameters),
            let record = request.firstRecord else { return result(unavailable) }
      clearConfirmed()
      let first = First(request, record)
      pending = first
      busy = true
      do {
        try first.vault.confirmFirst { ok in
          DispatchQueue.main.async {
            self.busy = false
            let current = self.pending === first
            self.pending = nil
            guard current, ok, self.ready else {
              first.vault.discardFirst()
              return result(unavailable)
            }
            self.confirmed = first
            result(true)
          }
        }
      } catch {
        busy = false
        pending = nil
        first.vault.discardFirst()
        result(unavailable)
      }
    case "access":
      guard !busy, ready, (try? Self.sample()) != nil,
            let parameters = call.arguments as? [String: Any],
            let request = try? OfflineRequest(parameters) else { return result(unavailable) }
      let first: First?
      if let record = request.firstRecord {
        guard let match = confirmed, match.record == record,
              UIApplication.shared.applicationState == .active else {
          clearConfirmed()
          return result(unavailable)
        }
        first = match
        confirmed = nil
      } else {
        clearConfirmed()
        first = nil
      }
      busy = true
      DispatchQueue.global(qos: .userInitiated).async {
        let material: (URL, [String: Data])?
        if let first {
          material = try? first.vault.openConfirmedFirst()
        } else {
          material = try? OfflineVault(request).open()
        }
        DispatchQueue.main.async {
          self.busy = false
          guard let (dir, bytes) = material, self.ready else { return result(unavailable) }
          var response: [String: Any] = ["directory": dir.path]
          for (name, value) in bytes { response[name] = FlutterStandardTypedData(bytes: value) }
          result(response)
        }
      }
    default:
      result(FlutterMethodNotImplemented)
    }
  }
}
