# Security and privacy in Untypo 0.9.0

[Русский](docs/SECURITY.ru.md) · [Source at 167b7b7](https://github.com/Eleassteam/Untypo/tree/v0.9.0) · [Check the installer](README.md#verify-your-download)

## Release files

[GitHub Actions](https://github.com/Eleassteam/Untypo/actions/workflows/downloads.yml) downloads all four release files without credentials. The [offline verifier](scripts/verify-0.9.0.py) checks SHA-256, finds the exact Portable ZIP in Setup and compares every extension file with the tagged source. It never launches the downloaded programs. To repeat this locally, put all four assets in one folder and run `python scripts/verify-0.9.0.py PATH_TO_FOLDER` from the root of `main` with Python 3.9 or later.

**Limits.** Both Windows executables are unsigned. This repository hosts both the hashes and the code. The script checks commit metadata inside the app. It cannot establish how the Windows binary was built. These results do not constitute an independent audit or a malware scan.

## Tests you can inspect

[Windows and browser tests](https://github.com/Eleassteam/Untypo/actions/runs/52463792340) run separately from file verification. The [first run](https://github.com/Eleassteam/Untypo/actions/runs/52462583843) expected Russian tray text on an English Windows host. The [second run](https://github.com/Eleassteam/Untypo/actions/runs/52463328768) exposed a Windows Script Host limitation when creating a shortcut in a folder with characters outside the system code page. [The updated test suite](https://github.com/Eleassteam/Untypo/compare/v0.9.0...55218e0fcc8cb1f5c81726aebf24b07b51594b1a) checks both languages and uses a shortcut path supported by the host code page. Portable tests still exercise Cyrillic paths. The application code is unchanged.

If Windows cannot create a shortcut because of characters in your profile path, extract [Portable](https://github.com/Eleassteam/Untypo/releases/download/v0.9.0/Untypo-Portable-0.9.0-x64.zip) to a separate folder.

| Scenario | Tested behavior |
| --- | --- |
| [Windows password field](https://github.com/Eleassteam/Untypo/blob/v0.9.0/tests/Desktop/HiddenFields.cs#L72-L80) | Reject a selection from a recognized password field or a different process. |
| [Browser password and one-time code](https://github.com/Eleassteam/Untypo/blob/v0.9.0/tests/browser/fields.test.cjs#L5-L19) | Check sensitive field metadata before reading the value. |
| [Site access revoked](https://github.com/Eleassteam/Untypo/blob/v0.9.0/tests/browser/content.test.cjs#L298-L310) | Do not apply edits on a disabled site. |
| [Clipboard changed](https://github.com/Eleassteam/Untypo/blob/v0.9.0/tests/Desktop/Program.cs#L110-L118) | A shortcut leaves newer text alone. Explicit copy can replace it. |
| [Invalid update](https://github.com/Eleassteam/Untypo/blob/v0.9.0/tests/Setup/SetupTests.cs#L72-L84) | Reject a bad hash, version mismatch or path outside the target directory. |

A local Gitleaks 8.30.1 scan found no matching secrets in the 0.9.0 source snapshot. It did not cover Git history. To repeat it, run `gitleaks dir . --redact=100` in a clean copy of the tag.

## What Untypo can access

- **Typing.** Start with the draft. When enabled, autocorrect reads the focused field in permitted apps. Desktop browser access spans sites. Use the [extension](https://github.com/Eleassteam/Untypo/blob/v0.9.0/browser/manifest.json) for per-site control. Pause Untypo before entering secrets in ordinary text fields.
- **Local data.** [Settings](https://github.com/Eleassteam/Untypo/blob/v0.9.0/src/Desktop/Preferences.cs#L80-L81), exceptions and snippets are plain text in `%LOCALAPPDATA%\untypo\settings.json`. Saving [drafts and pockets](https://github.com/Eleassteam/Untypo/blob/v0.9.0/src/Desktop/Recovery.cs) to disk is opt-in and uses Windows DPAPI for the current user. [Recent changes](https://github.com/Eleassteam/Untypo/blob/v0.9.0/src/Desktop/RecentChanges.cs#L6-L15) keeps up to 20 short word pairs in memory by default. Windows manages clipboard history. Uninstall preserves settings.
- **Network and optional tools.** Layout and typo correction work offline. [Update checks](https://github.com/Eleassteam/Untypo/blob/v0.9.0/src/Setup/Feed.cs#L65-L79) contact GitHub. If configured, [Ollama commands](https://github.com/Eleassteam/Untypo/blob/v0.9.0/src/Writing/Writer.cs#L23-L31) pass the text and instructions to `127.0.0.1:11434`. [LanguageTool](https://github.com/Eleassteam/Untypo/blob/v0.9.0/src/Desktop/LanguageReview.cs#L70-L101) runs a local Java process. Only enable tools you trust with your text.
- **Donations.** The [support window](https://github.com/Eleassteam/Untypo/blob/v0.9.0/src/Desktop/DonationWindow.xaml.cs#L56-L70) copies a selected address to the clipboard. It does not connect to wallets or send payments.

## Private reporting

Use **Security → Report a vulnerability** if available on GitHub. Include the version, affected input surface, minimum steps with invented text, expected boundary and impact. If the private form is unavailable, open an issue asking for a private reporting channel without describing the vulnerability. Never publish real messages, clipboard contents, credentials or personal settings.
