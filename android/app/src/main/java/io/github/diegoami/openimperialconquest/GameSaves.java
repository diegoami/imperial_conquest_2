package io.github.diegoami.openimperialconquest;

import android.util.AtomicFile;
import java.io.File;
import java.io.FileNotFoundException;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.Arrays;
import java.util.HashMap;
import java.util.Map;
import java.util.regex.Pattern;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/** Save slots in app-private storage. All operations run on the same IO executor. */
final class GameSaves {
    static final int MAX_SAVE_BYTES = 16 * 1024 * 1024;
    private static final Pattern CAMPAIGN = Pattern.compile("[a-z0-9][a-z0-9-]{0,79}");
    private final File directory;
    private final Map<String, JSONObject> summaries = new HashMap<>();

    GameSaves(File directory) {
        this.directory = directory;
    }

    private static String slotName(String campaign, int slot) {
        if (!CAMPAIGN.matcher(campaign).matches() || slot < 0 || slot > 3) {
            throw new IllegalArgumentException("Invalid save slot.");
        }
        return campaign + "." + slot + ".json";
    }

    private JSONObject readSlot(String name) throws IOException, JSONException {
        AtomicFile file = new AtomicFile(new File(directory, name));
        byte[] bytes = file.readFully();
        return new JSONObject(new String(bytes, StandardCharsets.UTF_8));
    }

    JSONObject read(String campaign, int slot) throws IOException, JSONException {
        try {
            return readSlot(slotName(campaign, slot));
        } catch (FileNotFoundException missing) {
            return null;
        }
    }

    JSONArray list(JSONArray campaigns) throws JSONException {
        JSONArray entries = new JSONArray();
        for (int i = 0; i < campaigns.length(); i++) {
            for (int slot = 0; slot <= 3; slot++) {
                String name = slotName(campaigns.getString(i), slot);
                JSONObject metadata = summaries.get(name);
                if (!summaries.containsKey(name)) {
                    try {
                        metadata = metadata(readSlot(name));
                        summaries.put(name, metadata);
                    } catch (FileNotFoundException missing) {
                        summaries.put(name, null);
                    } catch (IOException | JSONException unreadable) {
                        continue;
                    }
                }
                if (metadata != null) {
                    entries.put(metadata);
                }
            }
        }
        return entries;
    }

    void put(JSONObject entry) throws IOException, JSONException {
        JSONObject summary = entry.getJSONObject("summary");
        String name = slotName(summary.getString("campaign"), summary.getInt("slot"));
        validateSize(entry.getString("text"));
        entry.put("savedAt", System.currentTimeMillis());
        JSONObject metadata = metadata(entry);
        byte[] bytes = entry.toString().getBytes(StandardCharsets.UTF_8);
        AtomicFile file = new AtomicFile(new File(directory, name));
        FileOutputStream stream = file.startWrite();
        try {
            stream.write(bytes);
            stream.getFD().sync();
        } catch (IOException error) {
            file.failWrite(stream);
            throw error;
        }
        file.finishWrite(stream);
        // AtomicFile logs commit failures internally. Confirm the committed slot before reporting success.
        summaries.remove(name);
        if (!Arrays.equals(bytes, file.readFully())) {
            throw new IOException("Could not verify the committed save.");
        }
        summaries.put(name, metadata);
    }

    private static JSONObject metadata(JSONObject entry) throws JSONException {
        return new JSONObject()
            .put("summary", entry.getJSONObject("summary"))
            .put("savedAt", entry.getLong("savedAt"));
    }

    static byte[] validateSize(String text) {
        byte[] bytes = text.getBytes(StandardCharsets.UTF_8);
        if (bytes.length == 0 || bytes.length > MAX_SAVE_BYTES) {
            throw new IllegalArgumentException("The save exceeds the supported size.");
        }
        return bytes;
    }
}
