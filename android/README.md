# Open Imperial Conquest for Android

The v0.15.0 Android edition packages the published IC2.Web Blazor client and shared engine. It opens on the campaign picker with the full public catalog, including the two desktop Classical openings. **Watch Strategist demo** starts the existing read-only demo. All of these can start on a fresh install in airplane mode.

## Install the test APK

1. Download **android-test-apk-and-unsigned-aab** from the verified Android workflow run. Unzip it and copy **OpenImperialConquest-0.15.0-test.apk** to the device. [Android build artifact](https://github.com/diegoami/imperial_conquest_2/actions/runs/52510548919/artifacts/18140461736)
2. Open the APK in Files. If Android prompts, allow installs from that particular app and complete the install. Alternatively, with USB debugging enabled, run `adb install -r OpenImperialConquest-0.15.0-test.apk`.
3. Turn on airplane mode and turn Wi-Fi off, then open Open Imperial Conquest. Select **Italy, 500 BC**, **Rome**, and **Begin**. Tap an army to select it. Tap a destination to preview it, then tap it again to issue the move. Pinch to zoom and drag two fingers to pan. **Dock** opens the command sheet. Use **End turn** to play the other nations' turns.
4. **Menu** exposes three named save slots, **Export save**, **Import save file** and **Recover last safe state**. File transfers use Android's Files picker. Use a location under **Downloads** or **Documents** to make the file available offline.

Requires Android 8.0 (API 26) or later and an active Android System WebView or Chrome WebView provider at version 120 or later. The build targets API 35. Update the WebView provider before travelling offline if the app displays an update message. The emulator evidence below identifies the provider and OS version exercised.

## Saves and controls

- Android writes native engine saves to app-private storage as atomic file replacements. The single safe checkpoint per campaign advances after completed campaign orders and turns. **Continue** opens the newest save. **Recover last safe state** opens the latest campaign checkpoint, including when a newer named slot was saved in a battle. The in-game recovery control uses the current campaign's checkpoint.
- Backgrounding pauses the WebView and presentation clock. Returning to the live process resumes the current board. After process death, recover the last completed campaign checkpoint or open a named battle save where the rules allow mid-battle saves. An interrupted battle without a named save can be replayed from the last campaign checkpoint. The engine's save schema and battle save restrictions apply.
- Saves survive upgrades with the same application ID, signing certificate and a permitted version code. Android removes private saves when uninstalling or clearing app data. Export important slots before installing a build from a different signer.
- The system Back action closes an open save panel, report, command dock or surrender confirmation first. On the campaign map it can open the save menu. At the campaign picker it returns to Android. Rotate the device for a wider map. The native window reserves status bar, navigation bar, display cutout and keyboard space.
- **Map turn playback** controls map turn presentation. **Shot pause** and **Attack pause** control tactical presentation independently. The Strategist has its own **Turn delay** and **Battle speed** in the demo panel. These settings affect presentation timing.

The Android controls wrap the approved web War Room layout and touch flow. The private original-game manual's chapters 2, 3 and 7 describe map selection, the End turn prompt and separate battle delays. Mobile uses the web brief's approved second-tap commit, immediate End turn and sidebar/bottom-sheet layout. Android Back, window insets and Files integration are platform controls. [Web brief](../docs/design/web-brief.md) · [Annotated screen flow](../docs/design/web/08-annotated-screen-flow.svg) · [Narrow and touch mockup](../docs/design/web/07-narrow-and-touch.svg)

## Build and sign

Install JDK 17, .NET SDK 10.0.405, Node 22, Python 3 and the Android SDK. Set `ANDROID_HOME` to the SDK and add its platform-tools to PATH.

```sh
sdkmanager 'platform-tools' 'platforms;android-35' 'build-tools;35.0.0'
android/build.sh assembleDebug bundleRelease
python3 android/check-package.py android/app/build/outputs/apk/debug/app-debug.apk rendered/android-web/wwwroot
python3 android/check-package.py android/app/build/outputs/bundle/release/app-release.aab rendered/android-web/wwwroot
```

The Gradle wrapper verifies Gradle 8.11.1 against its pinned distribution checksum. The build publishes into a fresh output directory, runs the existing web payload audit and packages the uncompressed publish entries. The APK gets the local Android debug certificate. CI builds the lower-version upgrade fixture and its replacement on the same runner so both use the same test certificate. CI artifacts from separate runs can use different debug certificates. Android's release AAB is unsigned and has no WebView debugging enabled.

Use a release or upload key from outside the repository. Increment `ic2VersionCode` for subsequent release builds, then sign the AAB on your release machine with `jarsigner` or the existing release signing infrastructure. Set `IC2_ANDROID_KEYSTORE` to the private keystore path and `IC2_ANDROID_KEY_ALIAS` to the alias.

```sh
android/build.sh bundleRelease -Pic2VersionCode=15001
jarsigner -keystore "$IC2_ANDROID_KEYSTORE" \
  -signedjar OpenImperialConquest-signed.aab \
  android/app/build/outputs/bundle/release/app-release.aab "$IC2_ANDROID_KEY_ALIAS"
jarsigner -verify OpenImperialConquest-signed.aab
```

The AAB is for bundle tooling. Use the test APK for direct installation. The Android workflow builds packages and runs emulator checks.

## Embedded client and asset provenance

AndroidX WebViewAssetLoader serves the installed web assets at `https://appassets.androidplatform.net/assets/`. The origin remains stable across upgrades. The app has no Internet permission and the WebView blocks network loads, external navigation, file and content URL access, and popups. Android's system picker hands off user-selected save documents. The native save message listener is scoped to the local game origin and its top-level frame.

The Android package audit requires a byte-for-byte match to the public browser publish, excluding its redundant HTTP-compressed copies. This includes the published campaign inputs, authored battle art and sound, and OFL-licensed Cinzel and Source Sans 3. The Android launcher reuses the project's desktop shield icon. The two desktop Classical openings and the verified Strategist demos use the existing Classical world records approved for the public game in #2163. Those JSON and terrain records were parsed from the original game data. The package excludes the original data file and other original binaries, media, personal saves and decompiler output. [Public campaign decision](https://github.com/diegoami/imperial_conquest_2/issues/2163) · [Web publish audit](../scripts/check-web-publish.mjs) · [Authored pack manifest](../assets/packs/authored/manifest.json) · [Font licence](../web/IC2.Web/wwwroot/fonts/OFL.txt)

## Verification

The Android workflow uploads the APK, unsigned AAB and checksums as one artifact, and emulator measurements and screenshots as a second artifact. The smoke ships synthetic test state generated from the authored Italy opening only to the emulator's sandbox. That state stays outside the package and repository. To run the same checks from a local emulator:

```sh
android/build.sh assembleDebug
cp android/app/build/outputs/apk/debug/app-debug.apk rendered/android-test.apk
android/gradlew -p android assembleDebug -Pic2VersionCode=14999
npm install --prefix rendered/android-tests --no-package-lock playwright@1.56.1
node android/check-emulator.mjs rendered/android-tests \
  android/app/build/outputs/apk/debug/app-debug.apk rendered/android-test.apk rendered/android-evidence
```

The smoke resets this app's data on the selected emulator. The phone preset uses a 360 dp display. The tablet preset changes the emulator's display to 800 dp. Frame measurements sample ten zoom redraws, and launcher timings include the Android Activity start and WebView/WASM startup.

| Environment | Observed |
| --- | --- |
| Android 15 (API 35), x86-64 Pixel 2 AVD, WebView 124.0.6367.219 | The first AssetLoader proof reached the chooser in 8.6 s in airplane mode, compiled the bundled runtime via streaming WASM, served the expected MIME types and reached Italy's first autosave in 12.6 s. [Proof run](https://github.com/diegoami/imperial_conquest_2/actions/runs/52390551819) |
| Same emulator, 360 dp phone preset | The full smoke reached the offline chooser in 10.8 s and Italy's interactive map and first save in 11.6 s after Begin. Ten zoom samples had a 50 ms median and an 83 ms maximum frame interval. Back, pinch, pan, landscape rotation, force-stop, APK upgrade and a byte-for-byte Android Files round trip passed. The tactical test placed a unit, backgrounded the battle, reloaded a named tactical save, played a half-round, and recovered the last safe campaign state. [Full Android run](https://github.com/diegoami/imperial_conquest_2/actions/runs/52397655107) |
| Same emulator, 800 dp tablet preset | Desktop Classical Faithful opened in 6.4 s. Ten zoom samples had a 33 ms median and a 150 ms maximum frame interval. The Strategist advanced offline and accepted independent battle and turn speeds. All 20 public openings started offline, and all 68 campaign inputs returned HTTP 200 from the local origin. |

Both presets ran on the same virtual hardware. The phone samples used Italy, and the tablet samples used the larger Classical map. These measurements describe the emulator workloads. [Display captures and metrics for `75474469`](../artifacts/android/v0.15.0)

Physical-device checks remain for an older phone and a tablet. Measure cold start, time to the first interactive Classical map, pan/zoom smoothness, memory and thermal behaviour during extended demo playback, cutouts, gesture and three-button Back, rotation in tactical combat, file picker behaviour and killing the process during combat. Repeat an upgrade signed by the intended release certificate on a device with existing saves.
