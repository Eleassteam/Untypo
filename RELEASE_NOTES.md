# Untypo 0.7.0-preview.8 for Windows

Public pre-release. Save any text from the previous session, exit the old version via the tray and run the new untypo.exe. Both versions use the same settings. To roll back, exit the preview and start the previous executable.

Codex and Discord now handle different Windows accessibility offsets for the same visible insertion point. Firefox uses IAccessible2 to check editable multiline fields. Single-line Firefox fields are skipped.

Corrected Firefox accessibility calls. To test, type “teh” by hand and press Space. Pasting a complete word can skip detection.

## New in Preview 8

- Choose **Cautious** for more suggestions, **Balanced** for everyday typing or **Aggressive** for more short-word corrections. Set a default and override it under **Settings → Apps**. Access remains opt-in. Codex and ChatGPT share a switch.
- Automatic changes stop when there is strong competing evidence. Common technical words and command lines have additional protection. The rules cannot identify every code or sensitive field.
- Click a correction to undo it. A short continuation is preserved if the same field, text and caret are verified. In UI Automation editors the safe tail is at most ten simple characters including the separator and retained letters. After two undos you can choose to keep a word permanently.
- **Settings → Tools** detects Java and LanguageTool, exports settings and creates a local issue report from a built-in example. Backups exclude permissions, drafts and private entries by default. Personal rules, exceptions and snippets are optional and stored as plain text. Imported changes take effect after Save.
- In Chrome or Edge, choose the popup language and a mode per site. Use the desktop browser switch or the extension separately.

## Fast typing

The corrector handles a nearby key and a second, accidental keystroke in the same word. Russian corrections include less frequent verb forms and contextual fixes like “не вск” → “не все”. The uppercase abbreviation “ВСК” stays intact. Word order suggestions require confirmation.

## Typing corrections

Try “ifnormatin” → “information”, “ghbdnt” → “привет” or “какдела” → “как дела”. The corrector can recover a missing letter and a transposition in one word. Ambiguous spellings may produce a clickable suggestion. Personal replacements take priority over protected slang and technical terms.

## Codex and other Windows apps

Enable **Codex / ChatGPT** under Settings → Apps. Browsers, Telegram and Discord have separate switches. Enable suggestions under Dictionary and make sure autocorrect is on and running.

Type “teh” and a space for automatic correction. Type “I has” and a space to try a suggestion. Click the card to accept, use the close button to skip or wait eight seconds. Tab stays with the active app. With global shortcuts enabled, Ctrl + Alt + Z undoes the last edit before further typing.

Supported inputs include native Windows text fields and compatible editable controls such as ProseMirror. An accessible caret is required. Changing the text or caret invalidates the suggestion. F7 remains available in the Untypo draft.

## Suggestions and grammar

Type “I has” followed by a space in the draft or extension. Press **Tab** to accept the suggestion or **Esc** to dismiss it. You can disable these hints separately.

Press **F7** in the draft to review the selection or up to 12,000 characters of text. **Ctrl + Right** skips one suggestion. **Esc** stops the review. Only actionable suggestions appear. Review mixed-language passages separately as the checker picks the dominant language.

The ZIP includes basic rules. For deeper checks extract [LanguageTool 6.5](https://languagetool.org/download/LanguageTool-6.5.zip) beside untypo.exe, keeping the `LanguageTool-6.5` folder. Set JAVA_HOME if Java is undetected. F7 passes the text to a local Java process and falls back to basic rules if unavailable.

Manually replace the same word twice in the draft, ending each edit with a space. Confirm the proposed mapping to save it. After repeated undo you can save a permanent exception. Manage both in Settings → Dictionary.

## What to test

- Leave dictionary-only mode off for contextual fixes. Type “как дила”, “иду дамой” and “с дамой” with a trailing space. Expect “как дела”, “иду домой” and “с дамой”.
- Try two swapped pairs in “infromatoin” or a swap and a repeated key in “пирветт”. Russian verb corrections now include a missing final soft sign in “успеваеш”.
- Two successful Ctrl + Alt + Z reversals of the same correction in compatible external editors protect that word until the desktop app exits. Enable global shortcuts for use outside the draft. The extension has its own session exceptions.
- This build recognizes specific contexts and a subset of double typos. Editor compatibility varies. Test with synthetic text only.

## Choose a package

**Windows x64** · Install the [Windows x64 .NET 8 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/8.0). Extract `Untypo-Portable-0.7.0-preview.8-x64.zip` into a new folder, keep all its files together and run `untypo.exe`. Open the tray icon. This is an unsigned portable pre-release. There is no installer.

**Chrome or Edge** · The independent extension (manifest version 0.2.6-preview.8, English and Russian popup) runs without the desktop app. Extract `Untypo-Browser-0.7.0-preview.8.zip`, enable Developer mode on the extensions page, select **Load unpacked** and choose the folder containing `manifest.json`. Grant access on a trusted site, then reload. Use **Alt + Shift + Z** to undo. Keep desktop browser access off to avoid duplicate corrections.

Compare `Get-FileHash .\Untypo-Portable-0.7.0-preview.8-x64.zip -Algorithm SHA256` in PowerShell with `SHA256SUMS.txt`. For the extension substitute its filename. A checksum verifies file contents, not the publisher.

## Limits and data

Spelling can still misread unusual words. Use Exceptions to keep them. Editors can refuse input or layout changes. Accessibility-based correction requires a readable, writable editor with no selection and up to 4,096 characters. Telegram and Discord still require a caret at the end. Try **Fix from clipboard** if needed.

Rules run locally. Automatic correction reads the active eligible field. Browser access from Windows spans sites. Sensitive fields may look like ordinary text, so pause before entering secrets. Settings, snippets and exceptions are plain text in `%LOCALAPPDATA%\untypo\settings.json`. Pockets and versions last for the session. The extension stores settings in the browser. Optional Ollama actions send text and instructions to the local service at `127.0.0.1:11434`.

## Update or remove

Save any text you want to keep before exiting via the tray. To update, extract a fresh copy and run it. Settings are reused. To uninstall, exit and remove the extracted folder. Remove the settings file separately only if you want to forget preferences. To update the extension, replace its extracted files, reload it in the extensions manager and refresh tabs. To uninstall, remove it there and delete the extracted copy.

[Report a bug](https://github.com/Eleassteam/Untypo/issues/new/choose) with versions, a synthetic example and the expected result. Keep private text out of reports. For security issues follow the [security policy](https://github.com/Eleassteam/Untypo/security/policy). The code uses MIT. See the bundled NOTICE and THIRD_PARTY_NOTICES.md for data licenses.
