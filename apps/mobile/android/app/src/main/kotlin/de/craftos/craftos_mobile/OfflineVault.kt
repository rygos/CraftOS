package de.craftos.craftos_mobile

import android.content.Context
import android.os.Build
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.system.Os
import android.system.OsConstants
import java.io.File
import java.io.FileOutputStream
import java.security.KeyPairGenerator
import java.security.KeyStore
import java.security.MessageDigest
import java.security.PrivateKey
import java.security.SecureRandom
import java.security.Signature
import java.security.spec.ECGenParameterSpec
import java.util.UUID
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

private const val STORE = "AndroidKeyStore"
private const val CIPHER = "AES/GCM/NoPadding"

// The key aliases and the authenticated ciphertext include the full profile.
// No caller-supplied file name, alias or arbitrary message reaches the keystore.
internal class OfflineRequest(args: Map<*, *>) {
    private fun id(value: Any?): String {
        require(value is String && value.length == 36)
        val uuid = UUID.fromString(value)
        require(value == uuid.toString() && uuid != UUID(0, 0))
        return value
    }

    private val profile = (args["profile"] as List<*>).also { require(it.size == 5) }
        .joinToString("/") { id(it) }
    val binding = profile.toByteArray()
    val name = MessageDigest.getInstance("SHA-256").digest(binding)
        .joinToString("") { "%02x".format(it) }
    val create = args["create"] as Boolean
    val proof: ByteArray?
    val firstSlot: String?
    val firstRecord: ByteArray?

    init {
        val challenge = args["challenge"] as List<*>?
        if (challenge == null) {
            require(!create && !args.containsKey("firstOrigin"))
            firstSlot = null
            firstRecord = null
            proof = null
        } else {
            require(challenge.size == 3)
            val session = id(challenge[0])
            val request = id(challenge[1])
            val revision = challenge[2]
            require(revision is Int || revision is Long)
            val version = (revision as Number).toLong()
            require(version >= 0 && (!create || version == 0L))
            if (args.containsKey("firstOrigin")) {
                val origin = args["firstOrigin"] as String
                require(create && version == 0L && origin.matches(Regex("[0-9a-f]{64}")))
                val owner = "CraftOS first v1\n$origin\n" + profile.substringBeforeLast('/')
                firstSlot = MessageDigest.getInstance("SHA-256").digest(owner.toByteArray())
                    .joinToString("") { "%02x".format(it) }
                firstRecord = "CraftOS first v1\n$origin\n$profile\n$session/$request/0".toByteArray()
            } else {
                firstSlot = null
                firstRecord = null
            }
            proof = "CraftOS offline v1\n$profile\n$session/$request/$version".toByteArray()
        }
    }
}

internal class OfflineVault(context: Context, private val request: OfflineRequest) {
    private val name = "craftos.offline." + request.name
    private val signing = "$name.proof"
    // The platform may address the same sandbox via a user-specific alias.
    // Resolve only the trusted app root. Never follow an alias inside it.
    private val storage = context.noBackupFilesDir.let { root ->
        val sandbox = context.dataDir.canonicalFile
        val expected = File(sandbox, root.name)
        check(root.parentFile?.canonicalFile == sandbox && root.isDirectory)
        check(expected == root.canonicalFile)
        expected
    }
    private val directory = File(storage, name)
    private val wrapped = File(directory, "sealed")
    private val keys = KeyStore.getInstance(STORE).apply { load(null) }

    // The UI always asks explicitly. The short platform window covers only the
    // subsequent unwrap/sign operations. No key or confirmation is cached here.
    @Suppress("DEPRECATION")
    private fun parameters(alias: String, purpose: Int): KeyGenParameterSpec.Builder {
        val builder = KeyGenParameterSpec.Builder(alias, purpose)
            .setUserAuthenticationRequired(true)
        if (Build.VERSION.SDK_INT >= 30) {
            builder.setUserAuthenticationParameters(15, KeyProperties.AUTH_DEVICE_CREDENTIAL)
        } else {
            builder.setUserAuthenticationValidityDurationSeconds(15)
        }
        return builder
    }

    private fun provision() {
        check(!keys.containsAlias(name) && !keys.containsAlias(signing) && directory.mkdir())
        val aes = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, STORE)
        aes.init(parameters(name, KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT)
            .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
            .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
            .setKeySize(256).build())
        val cipher = Cipher.getInstance(CIPHER)
        cipher.init(Cipher.ENCRYPT_MODE, aes.generateKey())
        cipher.updateAAD(request.binding)
        val secret = ByteArray(32)
        val ciphertext = try {
            SecureRandom().nextBytes(secret)
            cipher.doFinal(secret)
        } finally {
            secret.fill(0)
        }
        check(cipher.iv.size == 12 && ciphertext.size == 48)
        val signer = KeyPairGenerator.getInstance(KeyProperties.KEY_ALGORITHM_EC, STORE)
        signer.initialize(parameters(signing, KeyProperties.PURPOSE_SIGN)
            .setAlgorithmParameterSpec(ECGenParameterSpec("secp256r1"))
            .setDigests(KeyProperties.DIGEST_SHA256).build())
        signer.generateKeyPair()
        check(wrapped.createNewFile())
        FileOutputStream(wrapped).use {
            it.write(cipher.iv)
            it.write(ciphertext)
            it.fd.sync()
        }
    }

    // Typed attendance signs only the existing profile proof key. No AES
    // unwrap, key export, provisioning, or generic message enters this path.
    fun signAttendance(attendance: OfflineAttendanceRequest): Map<String, Any> {
        check(!request.create && request.proof == null)
        check(request.binding.contentEquals(attendance.profile.joinToString("/").toByteArray()))
        check(directory.isDirectory && directory.canonicalFile == directory)
        check(wrapped.isFile && wrapped.canonicalFile == wrapped && wrapped.length() == 60L)
        val privateKey = keys.getKey(signing, null) as PrivateKey
        val signer = Signature.getInstance("SHA256withECDSA")
        signer.initSign(privateKey)
        signer.update(attendance.canonicalBytes())
        val signature = signer.sign()
        val publicKey = keys.getCertificate(signing).publicKey.encoded
        check(publicKey.size == 91 && signature.size in 8..72)
        return mapOf("publicKey" to publicKey, "signature" to signature)
    }

    private fun syncDirectory(root: File) {
        check(root.canonicalFile == root)
        val before = Os.lstat(root.path)
        check(OsConstants.S_ISDIR(before.st_mode))
        val fd = Os.open(root.path, OsConstants.O_RDONLY, 0)
        try {
            val actual = Os.fstat(fd)
            val after = Os.lstat(root.path)
            check(OsConstants.S_ISDIR(actual.st_mode) &&
                OsConstants.S_ISDIR(after.st_mode) &&
                before.st_dev == actual.st_dev && before.st_ino == actual.st_ino &&
                after.st_dev == actual.st_dev && after.st_ino == actual.st_ino &&
                root.canonicalFile == root)
            Os.fsync(fd)
        } finally {
            Os.close(fd)
        }
    }

    // One app-private slot per server and personal scope. Even an incomplete
    // or unreadable slot blocks another attempt. No key lookup by directory row.
    private fun sealFirst(slot: File, record: ByteArray): ByteArray {
        val key = keys.getKey(name, null) as SecretKey
        val domain = slot.name.toByteArray()
        val enc = Cipher.getInstance(CIPHER)
        enc.init(Cipher.ENCRYPT_MODE, key)
        enc.updateAAD(domain)
        val encryptedRecord = enc.doFinal(record)
        check(enc.iv.size == 12 && encryptedRecord.size == record.size + 16)
        val file = File(slot, "attempt")
        check(file.createNewFile() && file.canonicalFile == file)
        FileOutputStream(file).use {
            it.write(enc.iv)
            it.write(encryptedRecord)
            it.fd.sync()
        }
        syncDirectory(slot)
        check(file.isFile && file.canonicalFile == file && file.length() == 12L + encryptedRecord.size)
        val stored = file.readBytes()
        val dec = Cipher.getInstance(CIPHER)
        dec.init(Cipher.DECRYPT_MODE, key, GCMParameterSpec(128, stored, 0, 12))
        dec.updateAAD(domain)
        val verified = dec.doFinal(stored, 12, stored.size - 12)
        check(MessageDigest.isEqual(verified, record))
        return MessageDigest.getInstance("SHA-256").digest(verified)
    }

    fun open(): Map<String, Any> {
        val slot = request.firstSlot?.let {
            val dir = File(storage, "craftos.first.$it")
            check(dir.mkdir() && dir.canonicalFile == dir)
            syncDirectory(storage)
            dir
        }
        if (request.create) provision()
        // Never replace a missing key or a partially written profile.
        check(keys.containsAlias(signing))
        check(directory.isDirectory && directory.canonicalFile == directory)
        check(wrapped.isFile && wrapped.canonicalFile == wrapped && wrapped.length() == 60L)
        val result = mutableMapOf<String, Any>("directory" to directory.path)
        if (slot != null) result["firstBinding"] = sealFirst(slot, checkNotNull(request.firstRecord))
        request.proof?.let {
            val signer = Signature.getInstance("SHA256withECDSA")
            signer.initSign(keys.getKey(signing, null) as PrivateKey)
            signer.update(it)
            result["signature"] = signer.sign()
            result["publicKey"] = keys.getCertificate(signing).publicKey.encoded
        }
        val envelope = wrapped.readBytes()
        val cipher = Cipher.getInstance(CIPHER)
        cipher.init(Cipher.DECRYPT_MODE, keys.getKey(name, null) as SecretKey,
            GCMParameterSpec(128, envelope, 0, 12))
        cipher.updateAAD(request.binding)
        result["key"] = cipher.doFinal(envelope, 12, 48)
        return result
    }
}

// A deliberately separate continuity witness, not the SQLCipher or signing
// key. No user-authentication flag: known denial must be recorded before any
// device-credential prompt, even when the data key is temporarily inaccessible.
// Both a KeyStore entry and a device-protected no-backup nonce must exist.
// Invalidating either is sufficient; a partial replacement fails closed.
internal class OfflineContinuity(private val context: Context, private val request: OfflineRequest) {
    companion object { private val serial = Any() }
    private val alias = "craftos.offline.continuity." + request.name
    private fun keys() = KeyStore.getInstance(STORE).apply { load(null) }

    private fun root(): File {
        check(Build.VERSION.SDK_INT >= 24)
        val protected = context.createDeviceProtectedStorageContext()
        check(protected.isDeviceProtectedStorage)
        val base = protected.noBackupFilesDir
        val sandbox = protected.dataDir.canonicalFile
        val expected = File(sandbox, base.name)
        check(base.isDirectory && base.canonicalFile == expected)
        val root = File(expected, "offline-continuity")
        if (!root.exists()) check(root.mkdir())
        check(root.isDirectory && root.canonicalFile == root)
        return root
    }

    private fun nonce(root: File) = File(root, request.name)
    private fun syncDirectory(root: File) {
        // O_DIRECTORY is not a public Android SDK constant. Validate the
        // canonical private path without following a final symlink, then
        // verify the actual open descriptor refers to that same directory.
        check(root.canonicalFile == root)
        val before = android.system.Os.lstat(root.path)
        check(android.system.OsConstants.S_ISDIR(before.st_mode))
        val fd = android.system.Os.open(root.path, android.system.OsConstants.O_RDONLY, 0)
        try {
            val actual = android.system.Os.fstat(fd)
            val after = android.system.Os.lstat(root.path)
            check(android.system.OsConstants.S_ISDIR(actual.st_mode) &&
                android.system.OsConstants.S_ISDIR(after.st_mode) &&
                before.st_dev == actual.st_dev && before.st_ino == actual.st_ino &&
                after.st_dev == actual.st_dev && after.st_ino == actual.st_ino &&
                root.canonicalFile == root)
            android.system.Os.fsync(fd)
        } finally {
            android.system.Os.close(fd)
        }
    }

    private fun invalidateKey(): Boolean = try {
        val keys = keys()
        if (keys.containsAlias(alias)) keys.deleteEntry(alias)
        !keys.containsAlias(alias)
    } catch (_: Exception) { false }

    private fun invalidateNonce(): Boolean = try {
        val root = root()
        val file = nonce(root)
        check(file.canonicalFile == file)
        if (file.exists()) check(file.delete())
        syncDirectory(root)
        !file.exists()
    } catch (_: Exception) { false }

    fun invalidate(): Boolean = synchronized(serial) {
        val key = invalidateKey()
        val nonce = invalidateNonce()
        key || nonce
    }

    private fun readLocked(): ByteArray {
        val file = nonce(root())
        check(file.isFile && file.canonicalFile == file && file.length() == 32L)
        val mac = javax.crypto.Mac.getInstance("HmacSHA256")
        mac.init(keys().getKey(alias, null) as SecretKey)
        mac.update("CraftOS continuity v1".toByteArray())
        mac.update(request.binding)
        return mac.doFinal(file.readBytes())
    }

    fun read(): ByteArray = synchronized(serial) { readLocked() }

    fun rotate(): ByteArray = synchronized(serial) {
        // Never create a new witness until both previous components are
        // invalidated. An interruption leaves at least one missing component.
        val key = invalidateKey()
        val oldNonce = invalidateNonce()
        check(key && oldNonce)
        val root = root()
        val file = nonce(root)
        val bytes = ByteArray(32).also { SecureRandom().nextBytes(it) }
        check(file.createNewFile())
        FileOutputStream(file).use { it.write(bytes); it.fd.sync() }
        syncDirectory(root)
        val generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_HMAC_SHA256, STORE)
        generator.init(KeyGenParameterSpec.Builder(alias, KeyProperties.PURPOSE_SIGN)
            .setDigests(KeyProperties.DIGEST_SHA256)
            .setUserAuthenticationRequired(false).build())
        generator.generateKey()
        readLocked()
    }
}
