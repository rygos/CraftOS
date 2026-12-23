package de.craftos.craftos_mobile

import java.nio.charset.StandardCharsets

// Isolated pure JVM parser probe, not a platform keystore/device proof.
// Compile this and OfflineAttendanceRequest.kt together in the pinned QA
// toolchain; no Android runtime or test dependency is needed.
fun main() {
    val profile = (1..5).map { "00000000-0000-0000-0000-00000000000$it" }.toMutableList()
    val session = "00000000-0000-0000-0000-000000000006"
    val digest = "A".repeat(64)
    val witness = ByteArray(32) { it.toByte() }
    val args = mutableMapOf<String, Any>(
        "profile" to profile, "session" to session, "revision" to 7,
        "digest" to digest, "witness" to witness, "boot" to "android/42",
        "observedUtc" to 1000L, "observedUptime" to 500L, "remaining" to 100L
    )
    val request = OfflineAttendanceRequest(args)
    val expected = "CraftOS mobile own-attendance delivery v1\n$session/7\n$digest"
        .toByteArray(StandardCharsets.US_ASCII)
    check(request.canonicalBytes().contentEquals(expected))
    check(request.currentRevision == 7L)
    check(request.profile.first() == profile.first())
    val original = witness.copyOf()
    profile[0] = session
    witness.fill(0)
    check(request.profile.first() != session)
    check(request.witnessMatches(original))
    check(!request.witnessMatches(witness))
    check(!request.witnessMatches(ByteArray(31)))
    val output = request.canonicalBytes()
    output.fill(0)
    check(request.canonicalBytes().contentEquals(expected))
    // Restore mutable fixture, not the already-created immutable request.
    profile[0] = "00000000-0000-0000-0000-000000000001"
    original.copyInto(witness)

    val wire = args + mapOf(
        "revision" to longArrayOf(7L), "observedUtc" to longArrayOf(1000L),
        "observedUptime" to longArrayOf(500L), "remaining" to longArrayOf(100L)
    )
    val fromWire = OfflineAttendanceRequest.fromWire(wire)
    check(fromWire.canonicalBytes().contentEquals(expected))
    for (field in listOf("revision", "observedUtc", "observedUptime", "remaining")) {
        for (invalid in listOf(7, 7L, true, 7.0, "7", listOf(7L), byteArrayOf(7),
            intArrayOf(7), doubleArrayOf(7.0), longArrayOf(), longArrayOf(7, 8))) {
            try {
                OfflineAttendanceRequest.fromWire(wire + (field to invalid))
                error("Expected wire type rejection")
            } catch (_: IllegalArgumentException) {}
        }
    }
    (wire["revision"] as LongArray)[0] = 9
    check(fromWire.currentRevision == 7L)

    fun denied(change: Map<String, Any?>) {
        try {
            OfflineAttendanceRequest(args + change)
            error("Expected typed parser rejection")
        } catch (_: IllegalArgumentException) {
            // Expected: no generic fallback.
        }
    }
    fun deniedMissing(name: String) {
        try {
            OfflineAttendanceRequest(args - name)
            error("Expected missing field rejection")
        } catch (_: IllegalArgumentException) {}
    }
    for (field in args.keys) deniedMissing(field)
    for (field in listOf("message", "bytes", "domain", "challenge", "create", "key", "access", "alias")) {
        denied(mapOf(field to true))
    }
    denied(mapOf("profile" to profile.dropLast(1)))
    denied(mapOf("profile" to profile + session))
    denied(mapOf("profile" to profile.map { it.replaceFirst("0000", "FFFF") }))
    denied(mapOf("profile" to profile.map { "00000000-0000-0000-0000-000000000000" }))
    denied(mapOf("session" to "00000000-0000-0000-0000-000000000000"))
    denied(mapOf("session" to "AAAAAAAA-AAAA-AAAA-AAAA-AAAAAAAAAAAA"))
    denied(mapOf("session" to "1-1-1-1-1"))
    for (revision in listOf(0, -1, 9_007_199_254_740_992L, Long.MAX_VALUE, true, 7.0, "7")) {
        denied(mapOf("revision" to revision))
    }
    check(OfflineAttendanceRequest(args + ("revision" to 9_007_199_254_740_991L)).currentRevision == 9_007_199_254_740_991L)
    check(OfflineAttendanceRequest(args + ("revision" to 7L)).canonicalBytes().contentEquals(expected))
    for (invalid in listOf("a".repeat(64), "G".repeat(64), digest + "\n", "Ａ".repeat(64), "")) {
        denied(mapOf("digest" to invalid))
    }
    denied(mapOf("witness" to ByteArray(31)))
    denied(mapOf("witness" to ByteArray(33)))
    denied(mapOf("witness" to original.toList()))
    for (boot in listOf("android/0", "android/042", "android/+42", "android/-1", "ios/42", "")) {
        denied(mapOf("boot" to boot))
    }
    denied(mapOf("observedUtc" to -1L))
    denied(mapOf("observedUptime" to -1L))
    denied(mapOf("observedUtc" to 1000.0))
    denied(mapOf("observedUptime" to true))
    denied(mapOf("remaining" to 0L))
    denied(mapOf("remaining" to -1L))
    denied(mapOf("remaining" to 2_592_000_000_001L))
    check(OfflineAttendanceRequest(args + ("remaining" to 2_592_000_000_000L)).validAt("android/42", 1000, 500))
    check(request.validAt("android/42", 1000, 500))
    check(request.validAt("android/42", 1099, 500))
    check(request.validAt("android/42", 1000, 599))
    check(!request.validAt("android/42", 1100, 500))
    check(!request.validAt("android/42", 1000, 600))
    check(!request.validAt("android/42", 999, 599))
    check(!request.validAt("android/42", 1099, 499))
    check(!request.validAt("android/43", 1000, 500))
    check(!request.validAt("android/42", Long.MAX_VALUE, Long.MAX_VALUE))
    println("Typed attendance fixed domain, parser, witness and exact clock budget checks passed")
}
