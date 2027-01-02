package io.github.diegoami.openimperialconquest;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.content.pm.ApplicationInfo;
import android.content.pm.PackageInfo;
import android.graphics.Color;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.view.WindowInsets;
import android.webkit.RenderProcessGoneDetail;
import android.webkit.ValueCallback;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;
import android.widget.TextView;
import android.window.OnBackInvokedDispatcher;
import androidx.webkit.JavaScriptReplyProxy;
import androidx.webkit.WebViewAssetLoader;
import androidx.webkit.WebViewCompat;
import androidx.webkit.WebViewFeature;
import java.io.ByteArrayInputStream;
import java.io.File;
import java.io.IOException;
import java.io.OutputStream;
import java.util.Collections;
import java.util.HashMap;
import java.util.Map;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.regex.Pattern;
import org.json.JSONException;
import org.json.JSONObject;

public final class GameActivity extends Activity {
    private static final String HOST = WebViewAssetLoader.DEFAULT_DOMAIN;
    private static final String ORIGIN = "https://" + HOST;
    private static final String PREFIX = "/assets/";
    private static final String ENTRY = PREFIX + "index.html";
    private static final Pattern ASSET_PATH = Pattern.compile("[a-zA-Z0-9_-][a-zA-Z0-9_.-]*(/[a-zA-Z0-9_-][a-zA-Z0-9_.-]*)*");
    private static final Pattern EXPORT_NAME = Pattern.compile("[a-z0-9-]{1,120}\\.json");
    private static final int OPEN_SAVE = 1;
    private static final int EXPORT_SAVE = 2;

    private final ExecutorService io = Executors.newSingleThreadExecutor();
    private FrameLayout content;
    private WebView game;
    private GameSaves saves;
    private ValueCallback<Uri[]> openFile;
    private PendingExport export;

    private record PendingExport(int id, byte[] bytes, JavaScriptReplyProxy reply) {}

    @Override
    public void onCreate(Bundle state) {
        super.onCreate(state);
        if (!supportedWebView()) {
            TextView message = new TextView(this);
            message.setPadding(32, 32, 32, 32);
            message.setText("Open Imperial Conquest requires Android System WebView 120 or newer. "
                + "Update Android System WebView or the active Chrome WebView provider, then reopen the game.");
            setContentView(message);
            return;
        }
        saves = new GameSaves(new File(getFilesDir(), "campaign-saves"));
        content = new FrameLayout(this);
        content.setBackgroundColor(Color.rgb(20, 17, 13));
        if (Build.VERSION.SDK_INT >= 30) {
            getWindow().setDecorFitsSystemWindows(false);
            getWindow().setStatusBarColor(Color.TRANSPARENT);
            getWindow().setNavigationBarColor(Color.TRANSPARENT);
            content.setOnApplyWindowInsetsListener((view, insets) -> {
                var safe = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout()
                    | WindowInsets.Type.ime());
                view.setPadding(safe.left, safe.top, safe.right, safe.bottom);
                return WindowInsets.CONSUMED;
            });
        }
        game = new WebView(this);
        game.setBackgroundColor(Color.rgb(20, 17, 13));
        game.setOverScrollMode(WebView.OVER_SCROLL_NEVER);
        content.addView(game);
        setContentView(content);
        WebSettings settings = game.getSettings();
        settings.setJavaScriptEnabled(true);
        settings.setDomStorageEnabled(true);
        settings.setAllowFileAccess(false);
        settings.setAllowContentAccess(false);
        settings.setBlockNetworkLoads(true);
        settings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        settings.setSupportMultipleWindows(false);
        settings.setJavaScriptCanOpenWindowsAutomatically(false);
        if ((getApplicationInfo().flags & ApplicationInfo.FLAG_DEBUGGABLE) != 0) {
            WebView.setWebContentsDebuggingEnabled(true);
        }

        WebViewAssetLoader loader = new WebViewAssetLoader.Builder()
            .addPathHandler(PREFIX, this::openAsset)
            .build();
        WebViewCompat.addWebMessageListener(game, "ic2Android", Collections.singleton(ORIGIN),
            (view, message, source, mainFrame, reply) -> {
                if (mainFrame && isLocal(source) && isGamePage(view.getUrl())) {
                    receive(message.getData(), reply);
                }
            });
        game.setWebViewClient(new WebViewClient() {
            @Override
            public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                Uri url = request.getUrl();
                return !request.isForMainFrame() || !isGamePage(url);
            }

            @Override
            public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest request) {
                if (isLocal(request.getUrl()) && "GET".equals(request.getMethod())) {
                    WebResourceResponse response = loader.shouldInterceptRequest(request.getUrl());
                    if (response != null) {
                        return response;
                    }
                }
                return rejected(403, "Forbidden");
            }

            @Override
            public boolean onRenderProcessGone(WebView view, RenderProcessGoneDetail detail) {
                removeGame();
                new AlertDialog.Builder(GameActivity.this)
                    .setMessage("The game view closed. Reopen the game to recover your last safe state.")
                    .setPositiveButton("Reopen game", (dialog, button) -> recreate())
                    .setNegativeButton("Exit", (dialog, button) -> finish())
                    .setCancelable(false)
                    .show();
                return true;
            }
        });
        game.setWebChromeClient(new WebChromeClient() {
            @Override
            public boolean onShowFileChooser(WebView view, ValueCallback<Uri[]> callback,
                                             FileChooserParams params) {
                if (isGamePage(view.getUrl()) && openFile == null) {
                    openFile = callback;
                    Intent picker = documentPicker(Intent.ACTION_OPEN_DOCUMENT, "*/*");
                    try {
                        startActivityForResult(picker, OPEN_SAVE);
                    } catch (ActivityNotFoundException unavailable) {
                        openFile = null;
                        callback.onReceiveValue(null);
                    }
                } else {
                    callback.onReceiveValue(null);
                }
                return true;
            }
        });
        if (Build.VERSION.SDK_INT >= 33) {
            getOnBackInvokedDispatcher().registerOnBackInvokedCallback(
                OnBackInvokedDispatcher.PRIORITY_DEFAULT, this::navigateBack);
        }
        game.loadUrl(ORIGIN + PREFIX + "?play=1");
    }

    private boolean supportedWebView() {
        PackageInfo provider = WebViewCompat.getCurrentWebViewPackage(this);
        if (provider == null || provider.versionName == null) {
            return false;
        }
        try {
            return Integer.parseInt(provider.versionName.split("\\.", 2)[0]) >= 120
                && WebViewFeature.isFeatureSupported(WebViewFeature.WEB_MESSAGE_LISTENER);
        } catch (NumberFormatException unknownVersion) {
            return false;
        }
    }

    private static boolean isGamePage(String url) {
        if (url == null) {
            return false;
        }
        return isGamePage(Uri.parse(url));
    }

    private static boolean isGamePage(Uri page) {
        return isLocal(page) && (ENTRY.equals(page.getEncodedPath()) || PREFIX.equals(page.getEncodedPath()));
    }

    private static boolean isLocal(Uri url) {
        return "https".equals(url.getScheme()) && HOST.equals(url.getEncodedAuthority());
    }

    private WebResourceResponse openAsset(String path) {
        if (path.isEmpty()) {
            path = "index.html";
        }
        if (!ASSET_PATH.matcher(path).matches()) {
            return rejected(403, "Forbidden");
        }
        String extension = path.substring(path.lastIndexOf('.') + 1);
        String mime = switch (extension) {
            case "html" -> "text/html";
            case "js" -> "text/javascript";
            case "css" -> "text/css";
            case "json" -> "application/json";
            case "wasm" -> "application/wasm";
            case "dat" -> "application/octet-stream";
            case "b64", "txt" -> "text/plain";
            case "bmp" -> "image/bmp";
            case "wav" -> "audio/wav";
            case "ttf" -> "font/ttf";
            default -> null;
        };
        if (mime == null) {
            return rejected(404, "Not Found");
        }
        String charset = mime.startsWith("text/") || "json".equals(extension) ? "UTF-8" : null;
        try {
            Map<String, String> headers = new HashMap<>();
            headers.put("Cache-Control", "no-store");
            headers.put("X-Content-Type-Options", "nosniff");
            return new WebResourceResponse(mime, charset, 200, "OK", headers, getAssets().open("wwwroot/" + path));
        } catch (IOException missing) {
            return rejected(404, "Not Found");
        }
    }

    private static WebResourceResponse rejected(int status, String reason) {
        return new WebResourceResponse("text/plain", "UTF-8", status, reason,
            Collections.singletonMap("Cache-Control", "no-store"), new ByteArrayInputStream(new byte[0]));
    }

    private static Intent documentPicker(String action, String mime) {
        return new Intent(action).addCategory(Intent.CATEGORY_OPENABLE).setType(mime)
            .putExtra(Intent.EXTRA_LOCAL_ONLY, true);
    }

    private void receive(String data, JavaScriptReplyProxy reply) {
        try {
            JSONObject request = new JSONObject(data);
            int id = request.getInt("id");
            String action = request.getString("action");
            if (action.equals("export")) {
                try {
                    startExport(request, id, reply);
                } catch (ActivityNotFoundException | IllegalArgumentException error) {
                    respond(id, reply, null, error.getMessage());
                }
                return;
            }
            io.execute(() -> {
                try {
                    Object value = switch (action) {
                        case "read" -> saves.read(request.getString("campaign"), request.getInt("slot"));
                        case "list" -> saves.list(request.getJSONArray("campaigns"));
                        case "put" -> {
                            saves.put(request.getJSONObject("entry"));
                            yield true;
                        }
                        default -> throw new IllegalArgumentException("Invalid Android game request.");
                    };
                    runOnUiThread(() -> respond(id, reply, value, null));
                } catch (IOException | JSONException | IllegalArgumentException error) {
                    runOnUiThread(() -> respond(id, reply, null, "Could not access the device's campaign saves."));
                }
            });
        } catch (JSONException malformed) {
            // Only the bundled game sends bridge messages. Ignore messages without a usable request ID.
        }
    }

    private void startExport(JSONObject request, int id, JavaScriptReplyProxy reply) throws JSONException {
        if (export != null) {
            throw new IllegalArgumentException("Finish the current export first.");
        }
        String name = request.getString("name");
        if (!EXPORT_NAME.matcher(name).matches()) {
            throw new IllegalArgumentException("Invalid save file name.");
        }
        export = new PendingExport(id, GameSaves.validateSize(request.getString("text")), reply);
        try {
            startActivityForResult(documentPicker(Intent.ACTION_CREATE_DOCUMENT, "application/json")
                .putExtra(Intent.EXTRA_TITLE, name), EXPORT_SAVE);
        } catch (ActivityNotFoundException unavailable) {
            export = null;
            throw new IllegalArgumentException("Android's Files picker is unavailable.", unavailable);
        }
    }

    private void respond(int id, JavaScriptReplyProxy reply, Object value, String error) {
        if (game == null) {
            return;
        }
        try {
            reply.postMessage(new JSONObject().put("id", id).put("value", value == null ? JSONObject.NULL : value)
                .put("error", error).toString());
        } catch (JSONException unrepresentable) {
            throw new IllegalStateException(unrepresentable);
        }
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        Uri uri = resultCode == RESULT_OK && data != null ? data.getData() : null;
        if (uri != null && !"content".equals(uri.getScheme())) {
            uri = null;
        }
        if (requestCode == OPEN_SAVE && openFile != null) {
            ValueCallback<Uri[]> callback = openFile;
            openFile = null;
            callback.onReceiveValue(uri == null ? null : new Uri[] { uri });
        } else if (requestCode == EXPORT_SAVE && export != null) {
            PendingExport pending = export;
            export = null;
            if (uri == null) {
                respond(pending.id(), pending.reply(), false, null);
            } else {
                Uri destination = uri;
                io.execute(() -> writeExport(pending, destination));
            }
        }
    }

    private void writeExport(PendingExport pending, Uri destination) {
        try (OutputStream output = getContentResolver().openOutputStream(destination, "wt")) {
            if (output == null) {
                throw new IOException("No writable file.");
            }
            output.write(pending.bytes());
        } catch (IOException | SecurityException error) {
            runOnUiThread(() -> respond(pending.id(), pending.reply(), null, "Could not write the selected file."));
            return;
        }
        runOnUiThread(() -> respond(pending.id(), pending.reply(), true, null));
    }

    @Override
    protected void onPause() {
        if (game != null) {
            game.evaluateJavascript("window.ic2?.setForeground(false)", null);
            game.onPause();
            game.pauseTimers();
        }
        super.onPause();
    }

    @Override
    protected void onResume() {
        super.onResume();
        if (game != null) {
            game.resumeTimers();
            game.onResume();
            game.evaluateJavascript("window.ic2?.setForeground(true)", null);
        }
    }

    @Override
    public void onBackPressed() {
        navigateBack();
    }

    private void navigateBack() {
        if (game == null) {
            finish();
            return;
        }
        game.evaluateJavascript("window.ic2?.androidBack() ?? false", handled -> {
            if (!"true".equals(handled)) {
                moveTaskToBack(true);
            }
        });
    }

    private void removeGame() {
        if (game != null) {
            openFile = null;
            export = null;
            content.removeView(game);
            game.destroy();
            game = null;
        }
    }

    @Override
    protected void onDestroy() {
        removeGame();
        io.shutdown();
        super.onDestroy();
    }
}
