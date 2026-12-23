package de.craftos.craftos_mobile

import android.content.Context
import android.os.Build
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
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

    init {
        val challenge = args["challenge"] as List<*>?
        if (challenge == null) {
            require(!create)
            proof = null
        } else {
            require(challenge.size == 3)
            val session = id(challenge[0])
            val request = id(challenge[1])
            val revision = challenge[2]
            require(revision is Int || revision is Long)
            val version = (revision as Number).toLong()
            require(version >= 0 && (!create || version == 0L))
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

    fun open(): Map<String, Any> {
        if (request.create) provision()
        // Never replace a missing key or a partially written profile.
        check(keys.containsAlias(signing))
        check(directory.isDirectory && directory.canonicalFile == directory)
        check(wrapped.isFile && wrapped.canonicalFile == wrapped && wrapped.length() == 60L)
        val result = mutableMapOf<String, Any>("directory" to directory.path)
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
