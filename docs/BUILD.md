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

The package target writes a framework-dependent desktop folder and an unpacked extension under `artifacts/0.7.0-preview.10/`, plus `Untypo-Portable-0.7.0-preview.10-x64.zip` and `Untypo-Browser-0.7.0-preview.10.zip`. Always package from a clean build directory. The extension has its own manifest version. You can also load `browser/` directly in Chromium developer mode.

For a local release check, extract both ZIPs into new folders. Confirm that `ru/Untypo.Localization.resources.dll` is present on Windows and `manifest.json` is at the root of the browser archive. Both should contain LICENSE, NOTICE and THIRD_PARTY_NOTICES.md. Compare the files with the build folders and record hashes with `Get-FileHash -Algorithm SHA256 artifacts\0.7.0-preview.10\*.zip`.

## Visual checks

```powershell
dotnet run -c Release --project tests/Desktop -- --shots artifacts/screenshots
python -m http.server 8082 --bind 127.0.0.1 --directory tests/browser
```

Open [the local browser fixture](http://127.0.0.1:8082/manual.html) in a test profile. Check permission grant and removal, correction, undo and ignored fields. Stop the server with Ctrl+C.

The [workflow](../.github/workflows/windows.yml) runs only when manually dispatched. It builds and tests with read-only repository access. It does not publish artifacts or releases.

## Preview.10 installer

Run `dotnet msbuild package.proj -t:TestSetup` on Windows x64. The SDK compiler targets the Windows .NET Framework for Setup. It embeds the portable ZIP and SHA-256. TestSetup runs in a temporary directory. Optional SetupTestArgs accepts a path to the published Preview.8 portable ZIP or the original local Preview.9 portable ZIP. Both digests are pinned in tests/Setup/SetupTests.cs. Add --online to test GitHub digest verification explicitly.

## Preview.10 quality checks

Run `node tests/browser/sequential.cjs browser typed.jsonl` followed by `dotnet run -c Release --project tests/Rules -- --parity typed.jsonl`. The sequential test counts exact final messages and untouched controls. Run `node tests/browser/quality.cjs browser quality.jsonl --gate` with the default mode and seed. CI runs these checks before packaging.
