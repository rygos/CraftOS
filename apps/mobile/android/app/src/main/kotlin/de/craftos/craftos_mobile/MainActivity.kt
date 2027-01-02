package de.craftos.craftos_mobile

import android.content.Intent
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel

class MainActivity : FlutterActivity() {
    private val device by lazy { OfflineDevice(this) }

    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "de.craftos/offline-device/v1")
            .setMethodCallHandler(device)
    }

    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        if (!device.confirmed(requestCode, resultCode)) super.onActivityResult(requestCode, resultCode, data)
    }

    override fun onPause() {
        device.paused()
        super.onPause()
    }

    override fun onDestroy() {
        device.close()
        super.onDestroy()
    }
}
