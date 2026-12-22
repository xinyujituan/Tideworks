package org.tideworks.community;

import android.app.Activity;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.AtomicFile;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.security.Key;
import java.security.KeyStore;
import java.util.Arrays;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

/** Application-private device credentials. Never handles a login password.
 * Only two fixed slots are used. AAD includes the purpose and lobby origin.
 * Errors return to the sign-in UI without revealing secrets to the log. */
public final class SessionBox {
    private SessionBox() { }
    private static final String PROVIDER = "AndroidKeyStore";
    private static final String ALIAS = "org.tideworks.community.device.v1";
    private static final int MAX = 8192;
    private static final int IV = 12;
    private static final int TAG_BITS = 128;

    private static AtomicFile slot(Activity activity, int index) throws IOException {
        if (activity == null || (index != 0 && index != 1)) throw new IOException();
        File root = activity.getApplicationContext().getNoBackupFilesDir();
        if (root == null || !root.isDirectory()) throw new IOException();
        return new AtomicFile(new File(root, index == 0 ? "starport.session" : "starport.practice"));
    }

    private static SecretKey key(boolean create) throws Exception {
        KeyStore keys = KeyStore.getInstance(PROVIDER);
        keys.load(null);
        Key stored = keys.getKey(ALIAS, null);
        if (stored instanceof SecretKey) return (SecretKey)stored;
        if (stored != null || !create) return null;
        KeyGenerator g = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, PROVIDER);
        KeyGenParameterSpec spec = new KeyGenParameterSpec.Builder(ALIAS,
                KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
                .setKeySize(256)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setRandomizedEncryptionRequired(true).build();
        g.init(spec);
        return g.generateKey();
    }

    private static void scope(Cipher cipher, int index, byte[] binding) {
        cipher.updateAAD(new byte[]{1,(byte)index});
        cipher.updateAAD(binding);
    }

    public static synchronized boolean write(Activity activity, int index, byte[] binding, byte[] value) {
        try {
            if (binding == null || binding.length == 0 || binding.length > 4096 ||
                    value == null || value.length == 0 || value.length > MAX) return false;
            AtomicFile f = slot(activity,index);
            SecretKey secret = key(true);
            if (secret == null) return false;
            Cipher c = Cipher.getInstance("AES/GCM/NoPadding");
            // The provider chooses a fresh random nonce at each encryption.
            c.init(Cipher.ENCRYPT_MODE, secret);
            scope(c,index,binding);
            byte[] nonce = c.getIV();
            byte[] ciphertext = c.doFinal(value);
            if (nonce == null || nonce.length != IV || ciphertext.length != value.length+TAG_BITS/8) return false;
            FileOutputStream stream = f.startWrite();
            try {
                stream.write(1); stream.write(nonce); stream.write(ciphertext);
                stream.flush(); stream.getFD().sync();
                f.finishWrite(stream);
            } catch (Exception failed) {
                f.failWrite(stream);
                return false;
            }
            return true;
        } catch (Exception closed) { return false; }
        finally {
            if (binding != null) Arrays.fill(binding,(byte)0);
            if (value != null) Arrays.fill(value,(byte)0);
        }
    }

    public static synchronized byte[] read(Activity activity, int index, byte[] binding) {
        try {
            if (binding == null || binding.length == 0 || binding.length > 4096) return null;
            AtomicFile f = slot(activity,index);
            int prefix = 1+IV, overhead = prefix+TAG_BITS/8;
            byte[] file = new byte[MAX+overhead];
            int count = 0;
            try (java.io.FileInputStream in = f.openRead()) {
                while (count < file.length) {
                    int n = in.read(file, count, file.length-count);
                    if (n < 0) break;
                    if (n == 0) return null;
                    count += n;
                }
                if (in.read() != -1) return null;
            }
            if (count <= overhead || file[0] != 1) return null;
            SecretKey secret = key(false);
            if (secret == null) return null;
            Cipher c = Cipher.getInstance("AES/GCM/NoPadding");
            c.init(Cipher.DECRYPT_MODE, secret, new GCMParameterSpec(TAG_BITS,file,1,IV));
            scope(c,index,binding);
            return c.doFinal(file,prefix,count-prefix);
        } catch (Exception closed) { return null; }
        finally { if (binding != null) Arrays.fill(binding,(byte)0); }
    }

    public static synchronized boolean remove(Activity activity, int index) {
        try {
            AtomicFile f = slot(activity,index);
            f.delete();
            return !f.getBaseFile().exists();
        } catch (Exception unavailable) { return false; }
    }
}
