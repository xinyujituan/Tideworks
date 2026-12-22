package org.tideworks.community;

import android.app.Activity;
import android.app.Dialog;
import android.graphics.Color;
import android.graphics.drawable.ColorDrawable;
import android.text.InputFilter;
import android.text.InputType;
import android.view.Gravity;
import android.view.KeyEvent;
import android.view.View;
import android.view.Window;
import android.view.WindowManager;
import android.view.inputmethod.EditorInfo;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;

/** One editor per tap. No key forwarding or incremental writes to Unity. */
public final class CredentialEdit {
    private final Activity host;
    private Dialog dialog;
    private String result;
    // Written on the UI thread after result, read on Unity's thread.
    private volatile int state; // 0 editing, 1 cancelled, 2 accepted, 3 IME submit, -1 unavailable

    public CredentialEdit(Activity activity, String initial, boolean password, int limit) {
        host = activity;
        host.runOnUiThread(() -> {
            if (host.isFinishing() || host.isDestroyed()) { state = 1; return; }
            try {
                show(initial, password, limit);
            } catch (RuntimeException unavailable) {
                if (dialog != null && dialog.isShowing()) dialog.dismiss();
                state = -1;
            }
        });
    }

    public int status() { return state; }
    public String value() { return result; }
    public void close() {
        host.runOnUiThread(() -> { if (dialog != null) dialog.dismiss(); });
    }

    private void show(String initial, boolean password, int limit) {
        dialog = new Dialog(host, android.R.style.Theme_Material_Dialog_NoActionBar);
        Window window = dialog.getWindow();
        window.setBackgroundDrawable(new ColorDrawable(Color.rgb(12, 32, 44)));
        window.setGravity(Gravity.TOP | Gravity.CENTER_HORIZONTAL);
        window.setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_STATE_ALWAYS_VISIBLE
                | WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
        if (password) window.addFlags(WindowManager.LayoutParams.FLAG_SECURE);

        LinearLayout row = new LinearLayout(dialog.getContext());
        int pad = Math.round(12 * host.getResources().getDisplayMetrics().density);
        row.setPadding(pad, pad / 2, pad, pad / 2);
        row.setGravity(Gravity.CENTER_VERTICAL);
        TextView title = new TextView(row.getContext());
        title.setText(password ? "密码" : "账号");
        title.setTextColor(Color.WHITE);
        title.setPadding(0, 0, pad, 0);
        row.addView(title);

        EditText input = new EditText(row.getContext());
        input.setSingleLine(true);
        input.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS
                | (password ? InputType.TYPE_TEXT_VARIATION_PASSWORD : InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD));
        input.setImeOptions(EditorInfo.IME_FLAG_NO_EXTRACT_UI | EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING
                | (password ? EditorInfo.IME_ACTION_DONE : EditorInfo.IME_ACTION_NEXT | EditorInfo.IME_FLAG_FORCE_ASCII));
        input.setSaveEnabled(false);
        input.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        input.setFilters(new InputFilter[]{ new InputFilter.LengthFilter(limit) });
        input.setText(initial);
        input.setSelection(input.length());
        input.setTextColor(Color.WHITE);
        title.setLabelFor(View.generateViewId());
        input.setId(title.getLabelFor());
        row.addView(input, new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1));

        Button cancel = new Button(row.getContext());
        cancel.setText("取消");
        cancel.setOnClickListener(v -> dialog.dismiss());
        row.addView(cancel);
        Button ok = new Button(row.getContext());
        ok.setText("完成");
        ok.setTextColor(Color.rgb(255, 193, 82));
        ok.setOnClickListener(v -> accept(input, 2));
        row.addView(ok);
        input.setOnEditorActionListener((v, action, key) -> {
            if (key != null && key.getKeyCode() != KeyEvent.KEYCODE_ENTER) return false;
            if (key == null || (key.getAction() == KeyEvent.ACTION_DOWN && key.getRepeatCount() == 0))
                accept(input, 3);
            return true;
        });
        dialog.setOnDismissListener(d -> { if (state == 0) state = 1; });
        dialog.setContentView(row);
        input.requestFocus();
        dialog.show();
        window.setLayout(WindowManager.LayoutParams.MATCH_PARENT, WindowManager.LayoutParams.WRAP_CONTENT);
    }

    private void accept(EditText input, int action) {
        if (state != 0 || !dialog.isShowing()) return;
        result = input.getText().toString();
        state = action;
        dialog.dismiss();
    }
}
