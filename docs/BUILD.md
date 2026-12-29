# Build on Windows x64

Install the [.NET 8 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) and Node.js 22 or later. Use a fresh working copy. The tests are executable projects. Run each command from the repository root and check its exit code.

```powershell
dotnet build src/Desktop -c Release
dotnet run -c Release --project tests/Rules
dotnet run -c Release --project tests/Writing
dotnet run -c Release --project tests/Desktop
node --test tests/browser/*.test.cjs
dotnet msbuild package.proj -t:Package
```

Start from a clean build directory. The package target writes an unpacked desktop app and extension under `artifacts/0.9.0/`, plus `Untypo-Setup-0.9.0-x64.exe`, `Untypo-Portable-0.9.0-x64.zip` and `Untypo-Browser-0.9.0.zip`. The extension has its own manifest version. You can also load `browser/` directly in Chromium developer mode.

The standalone win-x64 executable bundles the .NET 8 runtime, WPF, Windows Forms and Russian resources. Native libraries extract to the .NET bundle cache on first launch. Rebuild with a serviced SDK to update the bundled runtime. Setup itself uses the .NET Framework supplied with Windows.

For a release check, extract both ZIPs into new folders. Confirm that `manifest.json` is at the root of the browser archive. Both archives should contain LICENSE, NOTICE and THIRD_PARTY_NOTICES.md. The desktop ZIP also includes the runtime packs' licenses and third-party notices. Compare the files with the build folders and record hashes with `Get-FileHash -Algorithm SHA256 artifacts\0.9.0\Untypo-*`.

## Visual checks

```powershell
dotnet run -c Release --project tests/Desktop -- --shots artifacts/screenshots
python -m http.server 8082 --bind 127.0.0.1 --directory tests/browser
```

Open [the local browser fixture](http://127.0.0.1:8082/manual.html) in a test profile. Check permission grant and removal, correction, undo and ignored fields. Stop the server with Ctrl+C.

The [workflow](../.github/workflows/windows.yml) runs only when manually dispatched. It builds and tests with read-only repository access. It does not publish artifacts or releases.

## Installer and upgrades

Run `dotnet msbuild package.proj -t:TestSetup` on Windows x64. Setup embeds the portable ZIP and its SHA-256 digest. TestSetup uses temporary installation and Start menu folders. It runs the packaged app with `--self-test` and a temporary native library cache. This exercises WPF, Windows Forms, localization and correction without opening the tray. Also test on a clean Windows machine without a global .NET 8 installation before release.

Use `-p:SetupTestArgs=--shots` to render both languages, hover states, and confirmation screens in the package directory. These images can include temporary folder names. With an older Portable ZIP, the same tests cover the upgrade prompt, backup, and recovery from a locked file. Pass the original unversioned 0.9.0 Setup executable as a second file argument to `Setup.Tests.exe` to verify that updating the launcher preserves both the active build and rollback slot.

To test upgrading a published Preview.10 archive offline, put the original ZIP in the current folder. The SDK's runtime packs and single-file tooling must already be in the NuGet cache.

```powershell
$old = (Resolve-Path .\Untypo-Portable-0.7.0-preview.10-x64.zip).Path
dotnet msbuild package.proj -t:TestSetup -p:RestoreSources="$HOME\.nuget\packages" -p:NuGetAudit=false "-p:SetupTestArgs=%22$old%22"
```

Preview.8 and local Preview.9 archives are also supported. Tests pin all three SHA-256 digests in `tests/Setup/SetupTests.cs`. The optional `--online` test explicitly contacts GitHub to verify the published digest.

To upgrade an installed Preview.10, quit Untypo and run the new Setup executable. The old downloader has a 24 MiB limit and cannot read the standalone package format. Setup updates the launcher and keeps the previous build for rollback. Returning to a preview requires the system .NET 8 Desktop Runtime x64. Personal data stays outside managed build folders. Stable installations skip both preview tags and releases marked as prereleases on GitHub.

## Quality checks

Run `node tests/browser/sequential.cjs browser typed.jsonl` followed by `dotnet run -c Release --project tests/Rules -- --parity typed.jsonl`. The sequential test counts exact final messages and untouched controls. Run `node tests/browser/quality.cjs browser quality.jsonl --gate` with the default mode and seed. CI runs these checks before packaging.

## Whole-message regressions in 0.9.0

The pinned fixtures in `tests/fixtures` contain synthetic text. In balanced mode, each 650-message regression requires at least 580 exact results and zero edits across the corresponding 405 clean controls. The runner also checks each fixture digest. Run these commands from the source root.

```powershell
node tests/browser/blind90.cjs browser "$env:TEMP/untypo-unseen.jsonl" --unseen --gate
dotnet run -c Release --project tests/Rules -- --parity "$env:TEMP/untypo-unseen.jsonl"
node tests/browser/blind90.cjs browser "$env:TEMP/untypo-check.jsonl" --check --gate
dotnet run -c Release --project tests/Rules -- --parity "$env:TEMP/untypo-check.jsonl"
node tests/browser/blind90.cjs browser "$env:TEMP/untypo-validation.jsonl" --validation --gate
dotnet run -c Release --project tests/Rules -- --parity "$env:TEMP/untypo-validation.jsonl"
node tests/browser/preserve90.cjs browser
dotnet run -c Release --project tests/Desktop -- --score-review tests/fixtures/check90.txt
```

The last command simulates selecting every manual suggestion. It is scored separately from typing. The embedded lexicon already includes exact spelling matches. To regenerate only these indexes from the pinned dictionary sources without changing frequency ranks, run `python scripts/build-lexicon.py --refresh-forms --cache <folder>`. The script downloads missing source files and verifies the pinned hashes.
