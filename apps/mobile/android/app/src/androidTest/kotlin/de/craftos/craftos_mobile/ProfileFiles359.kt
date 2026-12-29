package de.craftos.craftos_mobile

import android.app.Activity
import android.app.Instrumentation
import android.content.Context
import android.content.ContextWrapper
import android.content.pm.ApplicationInfo
import android.os.Build
import android.os.Bundle
import android.system.ErrnoException
import android.system.Os
import android.system.OsConstants
import android.system.StructStat
import java.io.File
import java.util.UUID

class ProfileFiles359 : Instrumentation() {
    override fun onCreate(arguments: Bundle?) {
        super.onCreate(arguments)
        if (arguments?.getString("disposable") == "359") start()
        else finish(Activity.RESULT_CANCELED, Bundle())
    }

    override fun onStart() {
        val ok = runCatching { probe(targetContext) }.isSuccess
        finish(if (ok) Activity.RESULT_OK else Activity.RESULT_CANCELED,
            Bundle().apply { putString("profile359", if (ok) "PASS" else "FAIL") })
    }

    private fun probe(app: Context) {
        check(Build.HARDWARE in setOf("ranchu", "goldfish") && !app.isDeviceProtectedStorage)
        check(app.applicationInfo.flags and ApplicationInfo.FLAG_DEBUGGABLE != 0)
        check(app.packageName == "de.craftos.craftos_mobile" && app.applicationInfo.uid == android.os.Process.myUid())
        check(app.dataDir.path == app.applicationInfo.dataDir)
        val ids = List(5) { UUID.randomUUID().toString() }
        fun request(profile: List<String>) = OfflineRequest(mapOf("profile" to profile, "create" to false))
        val own = request(ids)
        val root = File(app.dataDir, "no_backup")
        val dir = File(root, "craftos.offline." + own.name)
        fun matches() = OfflineProfileFiles.matches(app, own)
        val other = request(ids.reversed())
        val sibling = File(root, "craftos.offline." + other.name)
        val aliases = File(root, UUID.randomUUID().toString())
        val alias = File(aliases, "copy")
        val envelope = File(dir, "sealed")
        val db = File(dir, "offline.db")
        val fixture = Fixture(app.dataDir)
        try {
            check(root.canonicalFile == File(app.dataDir.canonicalFile, "no_backup"))
            val before = fixture.find(root)
            check(!matches() && fixture.find(root) == before)
            if (before == null) fixture.mkdir(root) else fixture.anchor(root, before)
            check(!matches() && fixture.find(dir) == null)
            fixture.mkdir(aliases)
            fixture.mkdir(dir)
            fixture.chmod(dir, 0x1c0)
            check(!matches() && dir.list()?.isEmpty() == true)
            fixture.file(envelope, ByteArray(60))
            check(!matches() && fixture.find(db) == null)
            val sample = byteArrayOf(1, 2, 3)
            fixture.file(db, sample)
            check(matches())
            for (create in listOf(false, true)) {
                val signing = OfflineRequest(mapOf("profile" to ids, "create" to create,
                    "challenge" to listOf(ids[0], ids[1], 0)))
                check(!OfflineProfileFiles.matches(app, signing))
            }
            check(!OfflineProfileFiles.matches(app.createDeviceProtectedStorageContext(), own))
            val deviceStorage = object : ContextWrapper(app) {
                override fun isDeviceProtectedStorage() = true
            }
            check(!OfflineProfileFiles.matches(deviceStorage, own))
            check(!OfflineProfileFiles.matches(app, other))
            fixture.symlink(dir, sibling)
            check(!OfflineProfileFiles.matches(app, other))
            fixture.drop(sibling)
            val unexpected = object : ContextWrapper(app) {
                override fun getDataDir() = root
            }
            check(!OfflineProfileFiles.matches(unexpected, own))
            val foreign = object : ContextWrapper(app) {
                override fun getApplicationInfo() = ApplicationInfo(app.applicationInfo).apply { uid = -1 }
            }
            check(!OfflineProfileFiles.matches(foreign, own))
            fixture.chmod(db, 0x1a4)
            check(!matches() && Os.lstat(db.path).st_mode and 0xfff == 0x1a4)
            fixture.chmod(db, 0x180)
            for (suffix in listOf("-wal", "-shm", "-journal", ".extra")) {
                val file = File(dir, "offline.db$suffix")
                fixture.file(file, byteArrayOf())
                check(!matches())
                fixture.drop(file)
            }
            for (file in listOf(db, envelope)) {
                fixture.link(file, alias)
                check(!matches())
                fixture.drop(alias)
            }
            check(matches())
            fixture.link(db, alias)
            fixture.drop(db)
            fixture.symlink(alias, db)
            check(!matches())
            fixture.verify(alias)
            check(alias.readBytes().contentEquals(sample))
        } finally {
            fixture.cleanup()
        }
    }

    private data class Id(val device: Long, val inode: Long, val type: Int)
    private class Fixture(private val base: File) {
        private val known = mutableMapOf<File, Id>()
        private val owned = linkedSetOf<File>()

        private fun id(s: StructStat): Id {
            check(s.st_uid == android.os.Process.myUid() && s.st_ino != 0L)
            return Id(s.st_dev, s.st_ino, s.st_mode and OsConstants.S_IFMT)
        }

        fun find(f: File): Id? = try { id(Os.lstat(f.path)) } catch (e: ErrnoException) {
            if (e.errno != OsConstants.ENOENT) throw e
            null
        }

        init { anchor(base, checkNotNull(find(base))) }

        fun anchor(f: File, expected: Id) {
            check(expected.type == OsConstants.S_IFDIR && find(f) == expected)
            known[f] = expected
        }

        fun verify(f: File): Id {
            if (f != base) check(verify(checkNotNull(f.parentFile)).type == OsConstants.S_IFDIR)
            return known.getValue(f).also { check(find(f) == it) }
        }

        private fun create(f: File, type: Int, operation: () -> Id) {
            check(f !in known && verify(checkNotNull(f.parentFile)).type == OsConstants.S_IFDIR)
            val created = operation() // EEXIST never transfers ownership.
            check(created.type == type && find(f) == created)
            known[f] = created
            owned.add(f)
        }

        fun mkdir(f: File) = create(f, OsConstants.S_IFDIR) {
            Os.mkdir(f.path, 0x1c0)
            checkNotNull(find(f))
        }

        fun file(f: File, bytes: ByteArray) {
            val flags = OsConstants.O_WRONLY or OsConstants.O_CREAT or OsConstants.O_EXCL or OsConstants.O_NOFOLLOW
            check(verify(checkNotNull(f.parentFile)).type == OsConstants.S_IFDIR)
            val fd = Os.open(f.path, flags, 0x180)
            try {
                create(f, OsConstants.S_IFREG) { id(Os.fstat(fd)) }
                if (bytes.isNotEmpty()) check(Os.write(fd, bytes, 0, bytes.size) == bytes.size)
            } finally { Os.close(fd) }
        }

        fun chmod(f: File, mode: Int) {
            check(f in owned && verify(f).type in setOf(OsConstants.S_IFREG, OsConstants.S_IFDIR))
            Os.chmod(f.path, mode)
        }

        fun link(source: File, f: File) = create(f, OsConstants.S_IFREG) {
            val expected = verify(source)
            check(source in owned && expected.type == OsConstants.S_IFREG)
            Os.link(source.path, f.path)
            expected
        }

        fun symlink(source: File, f: File) = create(f, OsConstants.S_IFLNK) {
            check(source in owned)
            verify(source)
            Os.symlink(source.path, f.path)
            checkNotNull(find(f))
        }

        fun drop(f: File) {
            check(f in owned)
            val expected = verify(f)
            if (expected.type == OsConstants.S_IFDIR) check(f.list()?.isEmpty() == true)
            check(verify(f) == expected)
            Os.remove(f.path)
            owned.remove(f)
            known.remove(f)
            check(find(f) == null)
        }

        fun cleanup() {
            var failed = false
            for (f in owned.toList().asReversed()) {
                try { drop(f) } catch (_: Exception) { failed = true }
            }
            check(!failed && owned.isEmpty())
            for (anchor in known.keys) verify(anchor)
        }
    }
}
