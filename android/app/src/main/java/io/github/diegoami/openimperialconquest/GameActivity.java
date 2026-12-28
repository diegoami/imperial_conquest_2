package io.github.diegoami.openimperialconquest;

import android.app.Activity;
import android.content.pm.ApplicationInfo;
import android.net.Uri;
import android.os.Bundle;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import androidx.webkit.WebViewAssetLoader;
import java.io.ByteArrayInputStream;
import java.io.IOException;
import java.util.Collections;
import java.util.HashMap;
import java.util.Map;
import java.util.regex.Pattern;

public final class GameActivity extends Activity {
    private static final String HOST = WebViewAssetLoader.DEFAULT_DOMAIN;
    private static final String PREFIX = "/assets/";
    private static final String ENTRY = PREFIX + "index.html";
    private static final Pattern ASSET_PATH = Pattern.compile("[a-zA-Z0-9_-][a-zA-Z0-9_.-]*(/[a-zA-Z0-9_-][a-zA-Z0-9_.-]*)*");

    private WebView game;

    @Override
    public void onCreate(Bundle state) {
        super.onCreate(state);
        game = new WebView(this);
        setContentView(game);
        WebSettings settings = game.getSettings();
        settings.setJavaScriptEnabled(true);
        settings.setDomStorageEnabled(true);
        settings.setAllowFileAccess(false);
        settings.setAllowContentAccess(false);
        settings.setBlockNetworkLoads(true);
        settings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        settings.setSupportMultipleWindows(false);
        if ((getApplicationInfo().flags & ApplicationInfo.FLAG_DEBUGGABLE) != 0) {
            WebView.setWebContentsDebuggingEnabled(true);
        }

        WebViewAssetLoader loader = new WebViewAssetLoader.Builder()
            .addPathHandler(PREFIX, this::openAsset)
            .build();
        game.setWebViewClient(new WebViewClient() {
            @Override
            public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                Uri url = request.getUrl();
                return !request.isForMainFrame() || !isLocal(url) || !ENTRY.equals(url.getEncodedPath());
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
        });
        game.loadUrl("https://" + HOST + ENTRY + "?play=1");
    }

    private static boolean isLocal(Uri url) {
        return "https".equals(url.getScheme()) && HOST.equals(url.getEncodedAuthority());
    }

    private WebResourceResponse openAsset(String path) {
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

    @Override
    protected void onDestroy() {
        game.destroy();
        super.onDestroy();
    }
}
