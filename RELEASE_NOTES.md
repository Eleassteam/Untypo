# Untypo v0.6.0-alpha — First Public Alpha

Type in Russian or English on Windows. Untypo fixes common spelling and keyboard layout mistakes when you finish a word. Try `ghbdtn` or `teh` followed by a space in **Open draft**.

## What's in this build

- The redesigned draft puts Fix, Edit and Undo next to the text. The command palette, draft, capsule and settings support English and Russian. Windows selects the initial language, with English as fallback.
- Turn on Telegram Desktop, Discord, browser editors or other compatible apps individually by category in **Settings → Apps**. Other apps include compatible AI chat editors. Access outside the draft is off by default.
- Conservative spelling rules leave more uncommon names alone. For instance, `редита` stays intact. **Dictionary → Only fix typos listed in the dictionary** disables spelling guesses while keeping explicit rules and layout corrections.
- Review clipboard text, save selections to Pockets or enable draft versions for the session. Global Ctrl + Alt shortcuts are optional. Undo the most recent automatic edit with **Ctrl + Alt + Z** before moving the caret.

## Choose a package

**Windows x64** · Install the [Windows x64 .NET 8 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/8.0). Extract `Untypo-Portable-0.6.0-alpha-x64.zip` into a new folder, keep all its files together and run `untypo.exe`. Open the tray icon. This is an unsigned portable pre-release. There is no installer.

**Chrome or Edge** · The independent extension (manifest version 0.2.2, Russian popup) runs without the desktop app. Extract `Untypo-Browser-0.6.0-alpha.zip`, enable Developer mode on the extensions page, select **Load unpacked** and choose the folder containing `manifest.json`. Grant access on a trusted site, then reload. Use **Alt + Shift + Z** to undo. Keep desktop browser access off to avoid duplicate corrections.

Compare `Get-FileHash .\Untypo-Portable-0.6.0-alpha-x64.zip -Algorithm SHA256` in PowerShell with `SHA256SUMS.txt`. For the extension substitute its filename. A checksum verifies file contents, not the publisher.

## Limits and data

Spelling can still misread unusual words. Use Exceptions to keep them. Editors can refuse input or layout changes. Accessibility-based correction requires a readable, writable editor with the caret at the end of up to 4,096 characters. Try **Fix from clipboard** if needed.

Rules run locally. Automatic correction reads the active eligible field. Browser access from Windows spans sites. Sensitive fields may look like ordinary text, so pause before entering secrets. Settings, snippets and exceptions are plain text in `%LOCALAPPDATA%\untypo\settings.json`. Pockets and versions last for the session. The extension stores settings in the browser. Optional Ollama actions send text and instructions to the local service at `127.0.0.1:11434`.

## Update or remove

Save any text you want to keep before exiting via the tray. To update, extract a fresh copy and run it. Settings are reused. To uninstall, exit and remove the extracted folder. Remove the settings file separately only if you want to forget preferences. To update the extension, replace its extracted files, reload it in the extensions manager and refresh tabs. To uninstall, remove it there and delete the extracted copy.

[Report a bug](https://github.com/Eleassteam/Untypo/issues/new/choose) with versions, a synthetic example and the expected result. Keep private text out of reports. For security issues follow the [security policy](https://github.com/Eleassteam/Untypo/security/policy). The code uses MIT. See the bundled NOTICE and THIRD_PARTY_NOTICES.md for data licenses.
