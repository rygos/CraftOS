import CryptoKit
import Foundation
import LocalAuthentication
import Security

enum DeviceError: Error { case unavailable }

struct OfflineRequest {
  let name: String
  let create: Bool
  let proof: Data?
  let firstSlot: String?
  let firstRecord: Data?

  init(_ args: [String: Any]) throws {
    func id(_ item: Any) throws -> String {
      guard let text = item as? String, let value = UUID(uuidString: text),
            value.uuidString.lowercased() == text, text != "00000000-0000-0000-0000-000000000000"
      else { throw DeviceError.unavailable }
      return text
    }
    guard let ids = args["profile"] as? [String], ids.count == 5,
          let create = args["create"] as? Bool else { throw DeviceError.unavailable }
    self.create = create
    let profile = try ids.map(id).joined(separator: "/")
    name = SHA256.hash(data: Data(profile.utf8)).map { String(format: "%02x", $0) }.joined()
    if let challenge = args["challenge"] as? [Any] {
      guard challenge.count == 3, let revision = challenge[2] as? Int64, revision >= 0,
            !create || revision == 0 else { throw DeviceError.unavailable }
      let session = try id(challenge[0])
      let request = try id(challenge[1])
      if args["firstOrigin"] != nil {
        guard create, revision == 0, let origin = args["firstOrigin"] as? String,
              origin.utf8.count == 64,
              origin.utf8.allSatisfy({ (48...57).contains($0) || (97...102).contains($0) })
        else { throw DeviceError.unavailable }
        let prefix = "CraftOS first v1\n\(origin)\n"
        let owner = prefix + ids.dropLast().joined(separator: "/")
        firstSlot = SHA256.hash(data: Data(owner.utf8)).map { String(format: "%02x", $0) }.joined()
        firstRecord = Data("\(prefix)\(profile)\n\(session)/\(request)/0".utf8)
      } else {
        firstSlot = nil
        firstRecord = nil
      }
      proof = Data("CraftOS offline v1\n\(profile)\n\(session)/\(request)/\(revision)".utf8)
    } else {
      guard !create, args["challenge"] == nil, args["firstOrigin"] == nil
      else { throw DeviceError.unavailable }
      firstSlot = nil
      firstRecord = nil
      proof = nil
    }
  }
}

// Pure fixed-domain input and clock guard only. No MethodChannel receiver,
// key lookup, grant issuance, signing, or database authorization in this type.
// The protected capture adapter supplies the verified local sample;
// this parser alone is NOT evidence of a current server grant.
struct OfflineAttendanceRequest {
  private static let maxRevision: Int64 = 9_007_199_254_740_991
  private static let maxBudget: Int64 = 2_592_000_000_000 // 720 hours, microseconds
  private static let fields: Set<String> = [
    "profile", "session", "revision", "digest", "witness",
    "boot", "observedUtc", "observedUptime", "remaining"
  ]

  let profile: [String]
  let session: String
  let currentRevision: Int64
  let operationDigest: String
  private let expectedWitness: Data
  private let expectedBoot: String
  private let observedUtc: Int64
  private let observedUptime: Int64
  private let remaining: Int64

  private static func id(_ value: Any?) throws -> String {
    guard let text = value as? String, text.utf8.count == 36,
          let uuid = UUID(uuidString: text), uuid.uuidString.lowercased() == text,
          text != "00000000-0000-0000-0000-000000000000"
    else { throw DeviceError.unavailable }
    return text
  }

  private static func integer(_ value: Any?) throws -> Int64 {
    // This pure parser consumes normalized native Swift integers, not raw
    // Flutter/NSNumber values. The bridge checks the actual codec
    // integer type (including CFBoolean/float rejection) before normalization.
    // Avoid Swift's permissive NSNumber numeric casts in the parser itself.
    guard let raw = value else { throw DeviceError.unavailable }
    if type(of: raw) == Int64.self, let exact = raw as? Int64 { return exact }
    if type(of: raw) == Int32.self, let exact = raw as? Int32 { return Int64(exact) }
    if type(of: raw) == Int.self, let exact = raw as? Int,
       let converted = Int64(exactly: exact) { return converted }
    throw DeviceError.unavailable
  }

  private static func boot(_ value: Any?) throws -> String {
    guard let text = value as? String, text.hasPrefix("ios/"),
          let process = UUID(uuidString: String(text.dropFirst(4))),
          "ios/" + process.uuidString == text,
          process.uuidString != "00000000-0000-0000-0000-000000000000"
    else { throw DeviceError.unavailable }
    return text
  }

  init(_ args: [String: Any]) throws {
    guard Set(args.keys) == Self.fields,
          let ids = args["profile"] as? [String], ids.count == 5,
          let digest = args["digest"] as? String, digest.utf8.count == 64,
          digest.utf8.allSatisfy({ ($0 >= 48 && $0 <= 57) || ($0 >= 65 && $0 <= 70) }),
          let witness = args["witness"] as? Data, witness.count == 32
    else { throw DeviceError.unavailable }
    // Key-selection context (tenant/company/user/membership/device).
    // The signed operation digest already commits this same scope.
    profile = try ids.map { try Self.id($0) }
    session = try Self.id(args["session"])
    currentRevision = try Self.integer(args["revision"])
    operationDigest = digest
    // Force independent storage even for a borrowed/external Data buffer.
    expectedWitness = Data(Array(witness))
    expectedBoot = try Self.boot(args["boot"])
    observedUtc = try Self.integer(args["observedUtc"])
    observedUptime = try Self.integer(args["observedUptime"])
    remaining = try Self.integer(args["remaining"])
    guard (1...Self.maxRevision).contains(currentRevision),
          observedUtc >= 0, observedUptime >= 0,
          (1...Self.maxBudget).contains(remaining)
    else { throw DeviceError.unavailable }
  }

  // This is the one fixed domain, never an arbitrary message or caller
  // selected signing operation. All interpolated values are ASCII.
  var canonicalBytes: Data {
    Data("CraftOS mobile own-attendance delivery v1\n\(session)/\(currentRevision)\n\(operationDigest)".utf8)
  }

  // The actual sample will come from OfflineDevice.sample(), not a Dart
  // caller. Both native clocks must be nondecreasing. Exact expiry denies.
  func validAt(boot: String, utc: Int64, uptime: Int64) -> Bool {
    guard boot == expectedBoot, utc >= observedUtc, uptime >= observedUptime
    else { return false }
    // Both differences are nonnegative and cannot overflow Int64.
    return max(utc - observedUtc, uptime - observedUptime) < remaining
  }

  func witnessMatches(_ actual: Data) -> Bool {
    guard actual.count == 32 else { return false }
    var difference: UInt8 = 0
    for (a, b) in zip(expectedWitness, actual) { difference |= a ^ b }
    return difference == 0
  }
}

struct OfflineVault {
  private let request: OfflineRequest
  private let context = LAContext()
  private let service = "de.craftos.craftosMobile.offline"
  private var tag: Data { Data("\(service).\(request.name)".utf8) }

  init(_ request: OfflineRequest) {
    self.request = request
    context.localizedReason = "Gerätecode für das Offline-Profil bestätigen"
  }

  // Evaluate the same passcode ACL before adding any item. Keep this
  // context private to this one immutable request, never a general unlock.
  func confirmFirst(_ reply: @escaping (Bool) -> Void) throws {
    guard request.firstRecord != nil,
          let access = SecAccessControlCreateWithFlags(
            nil, kSecAttrAccessibleWhenPasscodeSetThisDeviceOnly, .devicePasscode, nil)
    else { throw DeviceError.unavailable }
    context.evaluateAccessControl(access, operation: .useItem,
      localizedReason: "Gerätecode für die eigene Erstregistrierung bestätigen") { ok, _ in
      reply(ok)
    }
  }

  func discardFirst() { context.invalidate() }

  func openConfirmedFirst() throws -> (URL, [String: Data]) {
    guard request.firstRecord != nil else { throw DeviceError.unavailable }
    // A second UI prompt would invalidate the reselected company.
    context.interactionNotAllowed = true
    return try open()
  }

  // Application Support is durable. Cache and temporary directories may be purged.
  static func protect(_ url: URL) throws {
    let item = url
    guard try item.resourceValues(forKeys: [.isSymbolicLinkKey]).isSymbolicLink != true
    else { throw DeviceError.unavailable }
    try FileManager.default.setAttributes([.protectionKey: FileProtectionType.complete],
                                          ofItemAtPath: item.path)
    try excludeFromBackup(item)
    let attributes = try FileManager.default.attributesOfItem(atPath: item.path)
    guard attributes[.protectionKey] as? FileProtectionType == .complete
    else { throw DeviceError.unavailable }
  }

  static func excludeFromBackup(_ url: URL) throws {
    var item = url
    var values = URLResourceValues()
    values.isExcludedFromBackup = true
    try item.setResourceValues(values)
    item.removeAllCachedResourceValues()
    guard try item.resourceValues(forKeys: [.isExcludedFromBackupKey]).isExcludedFromBackup == true
    else { throw DeviceError.unavailable }
  }

  private func directory() throws -> URL {
    let fs = FileManager.default
    let root = try fs.url(for: .applicationSupportDirectory, in: .userDomainMask,
                          appropriateFor: nil, create: request.create)
    let dir = root.appendingPathComponent("Offline-" + request.name, isDirectory: true)
    if request.create {
      try fs.createDirectory(at: dir, withIntermediateDirectories: false,
                             attributes: [.protectionKey: FileProtectionType.complete])
    }
    guard try dir.resourceValues(forKeys: [.isDirectoryKey]).isDirectory == true
    else { throw DeviceError.unavailable }
    try Self.protect(dir)
    for item in try fs.contentsOfDirectory(at: dir, includingPropertiesForKeys: nil) {
      try Self.protect(item)
    }
    return dir
  }

  private var item: [CFString: Any] {
    [kSecClass: kSecClassGenericPassword, kSecAttrService: service,
     kSecAttrAccount: request.name, kSecAttrSynchronizable: false]
  }

  private func provision() throws {
    let level = kSecAttrAccessibleWhenPasscodeSetThisDeviceOnly
    guard let access = SecAccessControlCreateWithFlags(nil, level, .devicePasscode, nil),
          let signing = SecAccessControlCreateWithFlags(nil, level, [.devicePasscode, .privateKeyUsage], nil)
    else { throw DeviceError.unavailable }
    var secret = Data(count: 32)
    defer { secret.resetBytes(in: 0..<32) }
    let status = secret.withUnsafeMutableBytes {
      SecRandomCopyBytes(kSecRandomDefault, $0.count, $0.baseAddress!)
    }
    guard status == errSecSuccess else { throw DeviceError.unavailable }
    var entry = item
    entry[kSecAttrAccessControl] = access
    entry[kSecValueData] = secret
    guard SecItemAdd(entry as CFDictionary, nil) == errSecSuccess
    else { throw DeviceError.unavailable }

    let attributes: [CFString: Any] = [
      kSecAttrKeyType: kSecAttrKeyTypeECSECPrimeRandom, kSecAttrKeySizeInBits: 256,
      kSecAttrTokenID: kSecAttrTokenIDSecureEnclave,
      kSecPrivateKeyAttrs: [kSecAttrIsPermanent: true, kSecAttrApplicationTag: tag,
                            kSecAttrAccessControl: signing] as [CFString: Any]
    ]
    guard SecKeyCreateRandomKey(attributes as CFDictionary, nil) != nil
    else { throw DeviceError.unavailable }
  }

  private func sign(_ message: Data) throws -> [String: Data] {
    let query: [CFString: Any] = [
      kSecClass: kSecClassKey, kSecAttrKeyType: kSecAttrKeyTypeECSECPrimeRandom,
      kSecAttrKeyClass: kSecAttrKeyClassPrivate, kSecAttrApplicationTag: tag,
      kSecAttrTokenID: kSecAttrTokenIDSecureEnclave, kSecReturnRef: true,
      kSecUseAuthenticationContext: context
    ]
    var result: CFTypeRef?
    guard SecItemCopyMatching(query as CFDictionary, &result) == errSecSuccess,
          let ref = result, CFGetTypeID(ref) == SecKeyGetTypeID()
    else { throw DeviceError.unavailable }
    let key = ref as! SecKey
    guard let pub = SecKeyCopyPublicKey(key),
          let point = SecKeyCopyExternalRepresentation(pub, nil) as Data?,
          let signature = SecKeyCreateSignature(key, .ecdsaSignatureMessageX962SHA256,
                                                 message as CFData, nil) as Data?
    else { throw DeviceError.unavailable }
    let publicKey = try P256.Signing.PublicKey(x963Representation: point)
    return ["publicKey": publicKey.derRepresentation, "signature": signature]
  }

  // Attendance uses only the existing SecureEnclave signing reference,
  // with a fresh authentication context. No generic password lookup, AES
  // material, key generation, key export or arbitrary message is involved.
  func signAttendance(_ attendance: OfflineAttendanceRequest) throws -> [String: Data] {
    defer { context.invalidate() }
    let expected = try OfflineRequest(["profile": attendance.profile, "create": false])
    guard !request.create, request.proof == nil, request.name == expected.name,
          context.canEvaluatePolicy(.deviceOwnerAuthentication, error: nil)
    else { throw DeviceError.unavailable }
    _ = try directory()
    let proof = try sign(attendance.canonicalBytes)
    guard proof["publicKey"]?.count == 91,
          let signature = proof["signature"], (8...72).contains(signature.count)
    else { throw DeviceError.unavailable }
    return proof
  }

  // Add only. A duplicate, unavailable or invalid item never authorizes a
  // replacement. This namespace cannot retrieve a grant or a device key.
  private func sealFirst(_ slot: String, _ record: Data) throws -> Data {
    let item: [CFString: Any] = [
      kSecClass: kSecClassGenericPassword,
      kSecAttrService: service + ".first.v1",
      kSecAttrAccount: slot, kSecAttrSynchronizable: false
    ]
    guard let access = SecAccessControlCreateWithFlags(
      nil, kSecAttrAccessibleWhenPasscodeSetThisDeviceOnly, .devicePasscode, nil)
    else { throw DeviceError.unavailable }
    var entry = item
    entry[kSecAttrAccessControl] = access
    entry[kSecValueData] = record
    guard SecItemAdd(entry as CFDictionary, nil) == errSecSuccess
    else { throw DeviceError.unavailable }
    var query = item
    query[kSecReturnData] = true
    query[kSecUseAuthenticationContext] = context
    var result: CFTypeRef?
    guard SecItemCopyMatching(query as CFDictionary, &result) == errSecSuccess,
          let verified = result as? Data, verified == record
    else { throw DeviceError.unavailable }
    return Data(SHA256.hash(data: verified))
  }

  func open() throws -> (URL, [String: Data]) {
    defer { context.invalidate() }
    guard context.canEvaluatePolicy(.deviceOwnerAuthentication, error: nil)
    else { throw DeviceError.unavailable }
    var firstBinding: Data?
    if let slot = request.firstSlot, let record = request.firstRecord {
      firstBinding = try sealFirst(slot, record)
    }
    let dir = try directory()
    if request.create { try provision() }
    var query = item
    query[kSecReturnData] = true
    query[kSecUseAuthenticationContext] = context
    var result: CFTypeRef?
    guard SecItemCopyMatching(query as CFDictionary, &result) == errSecSuccess,
          let secret = result as? Data, secret.count == 32
    else { throw DeviceError.unavailable }
    var data = try request.proof.map(sign) ?? [:]
    if let firstBinding { data["firstBinding"] = firstBinding }
    data["key"] = secret
    return (dir, data)
  }
}

// Separate, non-synchronizable local continuity witness. The data/signing
// keys remain passcode-protected. This opaque witness is accessible after
// first unlock, even when the passcode prompt or complete-protection files
// are unavailable, and cannot migrate in a backup.
struct OfflineContinuity {
  private let request: OfflineRequest
  init(_ request: OfflineRequest) { self.request = request }

  private var query: [CFString: Any] {
    [kSecClass: kSecClassGenericPassword,
     kSecAttrService: "de.craftos.craftosMobile.offline.continuity",
     kSecAttrAccount: request.name, kSecAttrSynchronizable: false]
  }

  func invalidate() throws {
    let status = SecItemDelete(query as CFDictionary)
    guard status == errSecSuccess || status == errSecItemNotFound
    else { throw DeviceError.unavailable }
  }

  func read() throws -> Data {
    var entry = query
    entry[kSecReturnData] = true
    var value: CFTypeRef?
    guard SecItemCopyMatching(entry as CFDictionary, &value) == errSecSuccess,
          let data = value as? Data, data.count == 32
    else { throw DeviceError.unavailable }
    return data
  }

  func rotate() throws -> Data {
    // Deletion precedes generation; an interrupted rotation cannot leave a
    // previous valid witness. No SQLCipher or device signing key is changed.
    try invalidate()
    var bytes = Data(count: 32)
    let status = bytes.withUnsafeMutableBytes {
      SecRandomCopyBytes(kSecRandomDefault, $0.count, $0.baseAddress!)
    }
    guard status == errSecSuccess else { throw DeviceError.unavailable }
    var entry = query
    entry[kSecAttrAccessible] = kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly
    entry[kSecValueData] = bytes
    guard SecItemAdd(entry as CFDictionary, nil) == errSecSuccess
    else { throw DeviceError.unavailable }
    return try read()
  }
}
