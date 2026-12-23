package de.craftos.craftos_mobile

import io.flutter.plugin.common.StandardMessageCodec

// Isolated QA entrypoint using the actual pinned Flutter Android codec.
// The existing pure JVM probe remains independent of Flutter.
internal object OfflineAttendanceCodecProbe {
    @JvmStatic fun main(arguments: Array<String>) {
        check(arguments.isEmpty())
        val wire = mapOf(
            "profile" to (1..5).map { "00000000-0000-0000-0000-00000000000$it" },
            "session" to "00000000-0000-0000-0000-000000000006",
            "revision" to longArrayOf(7), "digest" to "A".repeat(64),
            "witness" to ByteArray(32) { it.toByte() }, "boot" to "android/42",
            "observedUtc" to longArrayOf(1000), "observedUptime" to longArrayOf(500),
            "remaining" to longArrayOf(100)
        )
        fun decoded(value: Map<String, Any>): Map<*, *> {
            val codec = StandardMessageCodec.INSTANCE
            val encoded = checkNotNull(codec.encodeMessage(value))
            encoded.flip()
            return codec.decodeMessage(encoded) as Map<*, *>
        }
        val request = OfflineAttendanceRequest.fromWire(decoded(wire))
        check(request.currentRevision == 7L)
        check(request.operationDigest == "A".repeat(64))
        check(request.validAt("android/42", 1099, 500))
        check(!request.validAt("android/42", 1100, 500))
        check(request.witnessMatches(ByteArray(32) { it.toByte() }))
        for (field in listOf("revision", "observedUtc", "observedUptime", "remaining")) {
            for (invalid in listOf(7, 7L, true, 7.0, "7", listOf(7L), byteArrayOf(7),
                intArrayOf(7), doubleArrayOf(7.0), longArrayOf(), longArrayOf(7, 8))) {
                try {
                    OfflineAttendanceRequest.fromWire(decoded(wire + (field to invalid)))
                    error("Expected codec type rejection")
                } catch (_: IllegalArgumentException) {}
            }
        }
        check(OfflineAttendanceRequest.fromWire(decoded(wire +
            ("revision" to longArrayOf(9_007_199_254_740_991L)))).currentRevision == 9_007_199_254_740_991L)
        println("Actual Flutter Android codec signed-64 typed attendance input checks passed")
    }
}
