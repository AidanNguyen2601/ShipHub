package vn.congty.shiphub

import android.Manifest
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Intent
import android.content.pm.PackageManager
import android.media.AudioAttributes
import android.media.RingtoneManager
import android.net.Uri
import android.os.Build
import android.provider.Settings
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel

/** Chuông và thông báo của app. setup.ps1 chép tệp này vào thư mục android. */
class MainActivity : FlutterActivity() {
    private var channel: MethodChannel? = null
    private var first: Map<String, String>? = null
    private val manager get() = getSystemService(NotificationManager::class.java)

    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        if (Build.VERSION.SDK_INT >= 26) {
            val offer = NotificationChannel(OFFER, "Đơn mới", NotificationManager.IMPORTANCE_HIGH).apply {
                description = "Chuông mời nhận đơn"
                enableVibration(true)
                vibrationPattern = longArrayOf(0, 500, 300, 500, 300, 500)
                lockscreenVisibility = Notification.VISIBILITY_PUBLIC
                setSound(RingtoneManager.getDefaultUri(RingtoneManager.TYPE_RINGTONE), AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_NOTIFICATION_RINGTONE).setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build())
            }
            val news = NotificationChannel(NEWS, "Tin về đơn và ví", NotificationManager.IMPORTANCE_HIGH)
            manager.createNotificationChannels(listOf(offer, news))
        }
        first = read(intent)
        channel = MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "shiphub/alert").apply {
            setMethodCallHandler { call, result ->
                when (call.method) {
                    "first" -> { result.success(first); first = null }
                    "ask" -> { ask(); result.success(null) }
                    "allowed" -> result.success(manager.areNotificationsEnabled())
                    "show" -> { show(call.argument("tag") ?: "n", call.argument("title") ?: "", call.argument("body") ?: "", call.argument("seconds") ?: 0, call.argument<Map<String, String>>("data") ?: emptyMap()); result.success(null) }
                    "cancel" -> { manager.cancel(call.arguments as String, 0); result.success(null) }
                    "settings" -> { settings(); result.success(null) }
                    else -> result.notImplemented()
                }
            }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        read(intent)?.let { channel?.invokeMethod("open", it) }
    }

    private fun read(i: Intent?): Map<String, String>? {
        val keys = i?.getStringArrayExtra(KEYS) ?: return null
        return keys.associateWith { i.getStringExtra("shiphub.$it") ?: "" }
    }

    private fun ask() {
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS), 92)
    }

    /** seconds lớn hơn 0 là lời mời nhận đơn: chuông lặp lại, tự tắt khi hết giờ. */
    private fun show(tag: String, title: String, body: String, seconds: Int, data: Map<String, String>) {
        val open = Intent(this, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP).putExtra(KEYS, data.keys.toTypedArray())
        data.forEach { (k, v) -> open.putExtra("shiphub.$k", v) }
        val tap = PendingIntent.getActivity(this, tag.hashCode(), open, PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE)
        val offer = seconds > 0
        @Suppress("DEPRECATION")
        val b = if (Build.VERSION.SDK_INT >= 26) Notification.Builder(this, if (offer) OFFER else NEWS) else Notification.Builder(this).setPriority(Notification.PRIORITY_MAX).setDefaults(Notification.DEFAULT_ALL)
        b.setSmallIcon(R.drawable.ic_thongbao).setColor(0xFFC2185B.toInt()).setContentTitle(title).setContentText(body).setStyle(Notification.BigTextStyle().bigText(body)).setContentIntent(tap).setAutoCancel(true)
        if (offer) {
            b.setCategory(Notification.CATEGORY_CALL).setVisibility(Notification.VISIBILITY_PUBLIC)
            if (Build.VERSION.SDK_INT >= 26) b.setTimeoutAfter(seconds * 1000L)
        }
        val n = b.build()
        if (offer) n.flags = n.flags or Notification.FLAG_INSISTENT
        manager.notify(tag, 0, n)
    }

    /** Trang cài đặt của app: bật thông báo, cho chạy nền không giới hạn pin. */
    private fun settings() = startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", packageName, null)))

    private companion object {
        const val OFFER = "don_moi"
        const val NEWS = "tin"
        const val KEYS = "shiphub.keys"
    }
}
