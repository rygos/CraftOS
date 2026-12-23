package de.craftos.craftos_mobile

import java.nio.charset.StandardCharsets
import java.security.MessageDigest
import java.util.Collections
import java.util.UUID

// Pure fixed-domain input and clock guard only. No MethodChannel receiver,
// key lookup, grant issuance, signing, or database authorization in this type.
// The protected capture adapter supplies the verified local sample;
// this parser alone is NOT evidence of a current server grant.
internal class OfflineAttendanceRequest(args: Map<*, *>) {
    companion object {
        private val fields = setOf(
            "profile", "session", "revision", "digest", "witness",
            "boot", "observedUtc", "observedUptime", "remaining"
        )
        private val digestPattern = Regex("[0-9A-F]{64}")
        private const val MAX_REVISION = 9_007_199_254_740_991L
        private const val MAX_BUDGET = 2_592_000_000_000L // 720 hours, microseconds

        // Flutter Int64List decodes as long[]. Exact one-element typed
        // arrays avoid all numeric coercion at the platform boundary.
        fun fromWire(args: Map<*, *>): OfflineAttendanceRequest {
            require(args.keys == fields)
            val normalized = args.toMutableMap<Any?, Any?>()
            for (field in listOf("revision", "observedUtc", "observedUptime", "remaining")) {
                val typed = args[field] as? LongArray ?: throw IllegalArgumentException()
                require(typed.size == 1)
                normalized[field] = typed[0]
            }
            return OfflineAttendanceRequest(normalized)
        }

        private fun id(value: Any?): String {
            require(value is String && value.length == 36)
            val uuid = UUID.fromString(value)
            require(value == uuid.toString() && uuid != UUID(0, 0))
            return value
        }

        private fun integer(value: Any?): Long {
            require(value is Int || value is Long)
            return (value as Number).toLong()
        }

        private fun boot(value: Any?): String {
            require(value is String && value.startsWith("android/"))
            val count = value.removePrefix("android/").toIntOrNull()
            require(count != null && count > 0 && value == "android/$count")
            return value
        }
    }

    val profile: List<String>
    val session: String
    val currentRevision: Long
    val operationDigest: String
    private val expectedWitness: ByteArray
    private val expectedBoot: String
    private val observedUtc: Long
    private val observedUptime: Long
    private val remaining: Long

    init {
        require(args.keys == fields)
        val ids = args["profile"] as? List<*> ?: throw IllegalArgumentException()
        require(ids.size == 5)
        // Key-selection context (tenant/company/user/membership/device).
        // The signed operation digest already commits this same scope.
        profile = Collections.unmodifiableList(ArrayList(ids.map { id(it) }))
        session = id(args["session"])
        currentRevision = integer(args["revision"])
        require(currentRevision in 1L..MAX_REVISION)
        operationDigest = args["digest"] as? String ?: throw IllegalArgumentException()
        require(operationDigest.length == 64 && digestPattern.matches(operationDigest))
        val witness = args["witness"] as? ByteArray ?: throw IllegalArgumentException()
        require(witness.size == 32)
        expectedWitness = witness.copyOf()
        expectedBoot = boot(args["boot"])
        observedUtc = integer(args["observedUtc"])
        observedUptime = integer(args["observedUptime"])
        remaining = integer(args["remaining"])
        require(observedUtc >= 0 && observedUptime >= 0 && remaining in 1L..MAX_BUDGET)
    }

    // Never accept raw bytes, caller-supplied domain, arbitrary message,
    // a key alias, or an enrollment challenge as an alternate input.
    fun canonicalBytes(): ByteArray =
        "CraftOS mobile own-attendance delivery v1\n$session/$currentRevision\n$operationDigest"
            .toByteArray(StandardCharsets.US_ASCII)

    // The existing native clock supplies the *actual* sample at each
    // boundary. Neither clock can move backward or extend the budget.
    // No deadline is inferred from wall time, and exact expiry is denial.
    fun validAt(boot: String, utc: Long, uptime: Long): Boolean {
        if (boot != expectedBoot || utc < observedUtc || uptime < observedUptime) return false
        // Both observations are nonnegative and ordered, so subtraction
        // cannot overflow even at Long.MAX_VALUE.
        return maxOf(utc - observedUtc, uptime - observedUptime) < remaining
    }

    fun witnessMatches(actual: ByteArray): Boolean =
        actual.size == 32 && MessageDigest.isEqual(expectedWitness, actual)
}
