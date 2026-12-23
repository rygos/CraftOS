package de.craftos.craftos_mobile

import android.app.Activity
import android.app.KeyguardManager
import android.os.SystemClock
import android.provider.Settings
import io.flutter.plugin.common.MethodCall
import io.flutter.plugin.common.MethodChannel
import java.util.concurrent.Executors

// One foreground confirmation per operation. This device boundary never grants
// offline access by itself. The server and the encrypted grant must agree.
internal class OfflineDevice(private val activity: Activity) : MethodChannel.MethodCallHandler {
    private val lock get() = checkNotNull(activity.getSystemService(KeyguardManager::class.java))
    private val worker = Executors.newSingleThreadExecutor()
    private val continuityWorker = Executors.newSingleThreadExecutor()
    private val confirmation = 0x43A0
    private var pending: Pair<OfflineRequest, MethodChannel.Result>? = null
    private var attendancePending: Pair<OfflineAttendanceRequest, MethodChannel.Result>? = null
    private var busy = false
    private var closed = false

    private fun available() = try {
        !closed && !activity.isFinishing && !activity.isDestroyed && lock.isDeviceSecure && !lock.isDeviceLocked
    } catch (_: Exception) {
        false
    }

    private fun sample(): Map<String, Any> {
        val count = Settings.Global.getInt(activity.contentResolver, Settings.Global.BOOT_COUNT)
        val elapsed = SystemClock.elapsedRealtimeNanos() / 1000
        check(count > 0 && elapsed >= 0)
        return mapOf("boot" to "android/$count", "uptime" to elapsed,
            "utc" to System.currentTimeMillis() * 1000)
    }

    private fun attendanceProfile(request: OfflineAttendanceRequest) =
        OfflineRequest(mapOf("profile" to request.profile, "create" to false))

    private fun attendanceClock(request: OfflineAttendanceRequest) {
        val current = sample()
        check(request.validAt(current["boot"] as String,
            current["utc"] as Long, current["uptime"] as Long))
    }

    private fun attendanceWitness(request: OfflineAttendanceRequest) {
        val actual = OfflineContinuity(activity.applicationContext, attendanceProfile(request)).read()
        check(request.witnessMatches(actual))
        attendanceClock(request)
    }

    @Suppress("DEPRECATION")
    private fun startAttendance(request: OfflineAttendanceRequest, result: MethodChannel.Result) {
        check(available() && !busy && pending == null && attendancePending == null)
        attendanceClock(request)
        busy = true
        worker.execute {
            val verified = try { attendanceWitness(request); true } catch (_: Exception) { false }
            activity.runOnUiThread {
                busy = false
                try {
                    check(verified && available())
                    attendanceClock(request)
                    val intent = checkNotNull(lock.createConfirmDeviceCredentialIntent(
                        "CraftOS", "Gerätecode für die Zeitzustellung bestätigen"))
                    attendancePending = Pair(request, result)
                    activity.startActivityForResult(intent, confirmation)
                } catch (_: Exception) {
                    attendancePending = null
                    result.error("unavailable", null, null)
                }
            }
        }
    }

    @Suppress("DEPRECATION")
    override fun onMethodCall(call: MethodCall, result: MethodChannel.Result) {
        if (call.method in setOf("continuity", "rotateContinuity", "invalidateContinuity")) {
            continuityWorker.execute {
                val value = try {
                    val request = OfflineRequest(call.arguments as Map<*, *>)
                    check(!request.create && request.proof == null)
                    val witness = OfflineContinuity(activity.applicationContext, request)
                    when (call.method) {
                        "continuity" -> witness.read()
                        "rotateContinuity" -> witness.rotate()
                        else -> check(witness.invalidate()).let { true }
                    }
                } catch (_: Exception) { null }
                activity.runOnUiThread {
                    if (value == null) result.error("unavailable", null, null)
                    else result.success(value)
                }
            }
            return
        }
        if (call.method == "signAttendanceDelivery") {
            try {
                startAttendance(OfflineAttendanceRequest.fromWire(call.arguments as Map<*, *>), result)
            } catch (_: Exception) { result.error("unavailable", null, null) }
            return
        }
        if (call.method != "access" && call.method != "clock") return result.notImplemented()
        try {
            check(available())
            val current = sample()
            if (call.method == "clock") return result.success(current)
            check(!busy && pending == null && attendancePending == null)
            val request = OfflineRequest(call.arguments as Map<*, *>)
            val intent = checkNotNull(lock.createConfirmDeviceCredentialIntent(
                "CraftOS", "Gerätecode für das Offline-Profil bestätigen"))
            pending = Pair(request, result)
            activity.startActivityForResult(intent, confirmation)
        } catch (_: Exception) {
            if (pending?.second === result) pending = null
            result.error("unavailable", null, null)
        }
    }

    fun confirmed(code: Int, outcome: Int): Boolean {
        if (code != confirmation) return false
        val attendance = attendancePending
        if (attendance != null) {
            attendancePending = null
            val (request, result) = attendance
            if (outcome != Activity.RESULT_OK || !available()) {
                result.error("unavailable", null, null)
                return true
            }
            busy = true
            worker.execute {
                val proof = try {
                    attendanceWitness(request)
                    val material = OfflineVault(activity.applicationContext, attendanceProfile(request))
                        .signAttendance(request)
                    attendanceWitness(request)
                    material
                } catch (_: Exception) { null }
                activity.runOnUiThread {
                    busy = false
                    try {
                        check(proof != null && available())
                        attendanceClock(request)
                        result.success(proof)
                    } catch (_: Exception) { result.error("unavailable", null, null) }
                }
            }
            return true
        }
        val (request, result) = pending ?: return true
        pending = null
        if (outcome != Activity.RESULT_OK || !available()) {
            result.error("unavailable", null, null)
            return true
        }
        busy = true
        worker.execute {
            val material = try {
                OfflineVault(activity.applicationContext, request).open()
            } catch (_: Exception) {
                null
            }
            activity.runOnUiThread {
                busy = false
                try {
                    if (material == null || !available()) result.error("unavailable", null, null)
                    else result.success(material)
                } finally {
                    (material?.get("key") as? ByteArray)?.fill(0)
                }
            }
        }
        return true
    }

    fun close() {
        closed = true
        pending = null
        attendancePending = null
        worker.shutdown()
        continuityWorker.shutdown()
    }
}
