package de.craftos.craftos_mobile

import android.content.Context
import android.os.Build
import android.os.Process
import android.system.Os
import android.system.OsConstants
import java.io.File

// Test target only. Two observations cannot bind a subsequent open.
internal object OfflineProfileFiles {
    private data class Entry(val device: Long, val inode: Long, val size: Long, val mode: Int)

    private fun observe(context: Context, request: OfflineRequest): List<Entry> {
        val app = context.applicationInfo
        val uid = Process.myUid()
        check(app.uid == uid && context.packageName == "de.craftos.craftos_mobile")
        val data = context.dataDir
        check(data.path == app.dataDir)
        val legacy = "/data/data/" + context.packageName
        val primary = "/data/user/0/" + context.packageName
        check(data.path == legacy || data.path == primary ||
            data.parent?.matches(Regex("/data/user/[1-9][0-9]*")) == true && data.name == context.packageName)
        val root = data.canonicalFile
        check(root == data || data.path in setOf(legacy, primary) && root.path in setOf(legacy, primary))

        fun entry(file: File, directory: Boolean, privateMode: Int? = null): Entry {
            val s = Os.lstat(file.path)
            check(s.st_uid == uid && s.st_ino != 0L && s.st_mode and OsConstants.S_IWOTH == 0)
            if (directory) check(OsConstants.S_ISDIR(s.st_mode))
            else check(OsConstants.S_ISREG(s.st_mode) && s.st_nlink == 1L && s.st_size > 0)
            if (privateMode != null) check(s.st_mode and 0xfff == privateMode)
            return Entry(s.st_dev, s.st_ino, s.st_size, s.st_mode)
        }
        val sandbox = entry(data, true)
        check(entry(root, true) == sandbox)
        val base = File(root, "no_backup")
        val backup = entry(base, true)
        val dir = File(base, "craftos.offline." + request.name)
        val folder = entry(dir, true, 0x1c0) // 0700
        check(dir.list()?.sorted() == listOf("offline.db", "sealed"))
        val envelope = entry(File(dir, "sealed"), false, 0x180) // 0600
        val db = entry(File(dir, "offline.db"), false, 0x180)
        val entries = listOf(sandbox, backup, folder, envelope, db)
        check(envelope.size == 60L && entries.all { it.device == sandbox.device })
        check(entries.map { it.inode }.distinct().size == entries.size)
        return entries
    }

    fun matches(context: Context, request: OfflineRequest): Boolean = try {
        Build.VERSION.SDK_INT >= 24 && !context.isDeviceProtectedStorage &&
            !request.create && request.proof == null && observe(context, request) == observe(context, request)
    } catch (_: Exception) {
        false
    }
}
