# Artifacts

What we produce (builds, installers, screenshots and recordings of **our own** game, review output,
reports) must stay reachable from the cloud. Use `scripts/publish-artifact.sh <file>`.

| Size / kind | Where | Why |
| --- | --- | --- |
| Under ~5 MB: screenshots, reports, review output, small fixtures we authored | `artifacts/` in the repo | One clone has everything |
| Release builds (zip, installer) | The tag's GitHub Release (`release.yml` attaches them) | Versioned, downloadable |
| Large or bulky: recordings, big test captures | `ic2drive:IC2/artifacts`, set in [artifact-storage.conf](../scripts/artifact-storage.conf) | Keeps the repo small; the user downloads from Drive |

**Drive setup:** Use `rclone config` to authorize the Google Drive remote named `ic2drive` in each
environment that publishes to Drive. The repository supplies the destination. Keep the rclone
credentials outside the checkout.

Set `IC2_DRIVE_REMOTE` only to override the destination. Automatic publishing uses a GitHub Release
if rclone or the configured remote is missing, or if the override is empty.

**Still excluded:** the original game's files (`.exe`, `.dat`, `.hlp`, WAVS), its saves, and recordings or
screenshots of the *original* game. They are someone else's copyrighted material, and a private repo
or release does not change that. Evidence made from them stays in the originals folder and the
`imp_conquest_fixtures` releases already in use ([operating-guide §1.2](operating-guide.md)); the
older rule "no save, screenshot, recording or game file enters either repository" applies to
that material only. `.gitignore`'s `*.zip`/`*.exe` lines do not apply to `artifacts/`.

## Original game files in the cloud

A cloud session has no copy of the original game. `scripts/fetch-assets.sh` pulls it from the user's **private** Drive
folder (`IC2_DRIVE_ASSETS`, an rclone path such as `gdrive:IC2/original`) into `~/ic2-original`, outside the repository,
and writes the git-ignored `assets.local.ini`. The files live only in that Drive folder and the temporary session; they
are never committed, released or put in `artifacts/`. The save corpus comes separately from the private
`ic2-test-fixtures` repository (`IC2_FIXTURES_DIR`). `scripts/cloud-setup.sh` does both when the variables are set.
