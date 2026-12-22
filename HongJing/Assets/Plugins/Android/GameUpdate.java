package org.tideworks.community;

import android.app.Activity;
import android.app.PendingIntent;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageInfo;
import android.content.pm.PackageInstaller;
import android.content.pm.PackageManager;
import android.net.Uri;
import android.os.Build;
import android.os.SystemClock;
import android.provider.Settings;
import java.io.File;
import java.io.FileInputStream;
import java.io.OutputStream;
import java.util.Arrays;
import com.unity3d.player.UnityPlayer;

// Only install a verified, newer version of this app, from the private cache.
public final class GameUpdate extends BroadcastReceiver {
    private static final String RESULT = "org.tideworks.community.INSTALL_RESULT";
    private static volatile int state;
    private static volatile boolean away;
    private static volatile long since;
    private static File pending;
    private static String version;
    private static int code;
    private static SharedPreferences prefs(Context c) {
        return c.getSharedPreferences("TideUpdate", Context.MODE_PRIVATE);
    }

    @SuppressWarnings("deprecation")
    public static int versionCode() throws Exception {
        Activity a = UnityPlayer.currentActivity;
        int current = a.getPackageManager().getPackageInfo(a.getPackageName(), 0).versionCode;
        SharedPreferences data = prefs(a);
        if (current == data.getInt("target", -1)) {
            String name = data.getString("cache", "");
            if (name.matches("tide-[0-9a-f]{64}\\.download")) new File(a.getCacheDir(), name).delete();
            data.edit().clear().apply();
        }
        return current;
    }
    public static String privateCache() {
        return UnityPlayer.currentActivity.getCacheDir().getAbsolutePath();
    }
    private static boolean allowed(Activity a) {
        return Build.VERSION.SDK_INT < 26 || a.getPackageManager().canRequestPackageInstalls();
    }

    public static void install(String path, String name, int build) {
        final Activity a = UnityPlayer.currentActivity;
        pending = new File(path);
        version = name;
        code = build;
        since = SystemClock.elapsedRealtime();
        if (allowed(a)) { start(a); return; }
        state = 1;
        away = false;
        a.runOnUiThread(() -> {
            try {
                a.startActivity(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                    Uri.parse("package:" + a.getPackageName())));
            } catch (RuntimeException e) { state = -3; }
        });
    }

    public static int poll(boolean focused) {
        if (state == 1) {
            if (!focused) away = true;
            else if (allowed(UnityPlayer.currentActivity)) start(UnityPlayer.currentActivity);
            else if (away || SystemClock.elapsedRealtime()-since > 5000) state = -3;
        } else if (state == 2 && focused && SystemClock.elapsedRealtime()-since > 180000) state = -1;
        return state;
    }

    private static void start(Activity a) {
        state = 2;
        since = SystemClock.elapsedRealtime();
        Context context = a.getApplicationContext();
        final File file = pending;
        final String name = version;
        final int build = code;
        new Thread(() -> writeSession(context, file, name, build), "TideInstall").start();
    }

    @SuppressWarnings("deprecation")
    private static void writeSession(Context c, File file, String name, int build) {
        PackageManager pm = c.getPackageManager();
        PackageInstaller installer = pm.getPackageInstaller();
        int id = -1;
        try {
            PackageInfo current = pm.getPackageInfo(c.getPackageName(), PackageManager.GET_SIGNATURES);
            PackageInfo next = pm.getPackageArchiveInfo(file.getAbsolutePath(), PackageManager.GET_SIGNATURES);
            if (!file.getCanonicalFile().getParentFile().equals(c.getCacheDir().getCanonicalFile()) ||
                next == null || !c.getPackageName().equals(next.packageName) ||
                !name.equals(next.versionName) || build != next.versionCode || build <= current.versionCode ||
                current.signatures == null || current.signatures.length == 0 ||
                !Arrays.equals(current.signatures, next.signatures)) { state = -2; return; }
            PackageInstaller.SessionParams p = new PackageInstaller.SessionParams(
                PackageInstaller.SessionParams.MODE_FULL_INSTALL);
            p.setAppPackageName(c.getPackageName());
            p.setSize(file.length());
            if (Build.VERSION.SDK_INT >= 31)
                p.setRequireUserAction(PackageInstaller.SessionParams.USER_ACTION_NOT_REQUIRED);
            id = installer.createSession(p);
            try (PackageInstaller.Session session = installer.openSession(id)) {
                try (FileInputStream in = new FileInputStream(file);
                     OutputStream out = session.openWrite("base.apk", 0, file.length())) {
                    byte[] buf = new byte[131072];
                    for (int n; (n = in.read(buf)) > 0;) out.write(buf, 0, n);
                    session.fsync(out);
                }
                Intent result = new Intent(c, GameUpdate.class).setAction(RESULT);
                int flags = PendingIntent.FLAG_UPDATE_CURRENT;
                if (Build.VERSION.SDK_INT >= 31) flags |= PendingIntent.FLAG_MUTABLE;
                PendingIntent callback = PendingIntent.getBroadcast(c, id, result, flags);
                if (!prefs(c).edit().putInt("target", build).putInt("session", id)
                    .putString("cache", file.getName()).commit()) throw new java.io.IOException();
                session.commit(callback.getIntentSender());
            }
        } catch (Exception e) {
            if (id >= 0) try { installer.abandonSession(id); } catch (Exception ignored) {}
            state = file.getParentFile().getUsableSpace() < file.length() ? -4 : -1;
        }
    }

    @SuppressWarnings("deprecation")
    @Override public void onReceive(Context c, Intent result) {
        if (!RESULT.equals(result.getAction()) ||
            result.getIntExtra(PackageInstaller.EXTRA_SESSION_ID, -1) != prefs(c).getInt("session", -2)) return;
        int status = result.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE);
        if (status == PackageInstaller.STATUS_PENDING_USER_ACTION) {
            Intent confirm = result.getParcelableExtra(Intent.EXTRA_INTENT);
            try { c.startActivity(confirm.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)); }
            catch (RuntimeException e) { state = -1; }
        } else if (status == PackageInstaller.STATUS_SUCCESS) {
            state = 3;
            // Some Android versions allow returning to the game immediately.
            // Others require the player to reopen the newly installed app.
            Intent launch = c.getPackageManager().getLaunchIntentForPackage(c.getPackageName());
            if (launch != null) try { c.startActivity(launch.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)); }
            catch (RuntimeException ignored) {}
        } else state = status == PackageInstaller.STATUS_FAILURE_STORAGE ? -4 : -1;
    }
}
