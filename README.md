<p align="center">
  <img src="assets/banner.png" alt="Untypo — Type freely. Stay focused. ghbdtn → привет" width="100%">
</p>

<p align="center">
  <a href="https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Portable-0.7.0-preview.10-x64.zip">Portable</a> &nbsp;·&nbsp;
  <a href="https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Browser-0.7.0-preview.10.zip">Chrome / Edge</a> &nbsp;·&nbsp;
  <a href="#installation"><img src="assets/windows.svg" height="32" alt="Windows x64"></a>&nbsp;
  <a href="https://github.com/Eleassteam/Untypo/releases/tag/v0.7.0-preview.10"><img src="assets/tag.svg" height="32" alt="v0.7.0-preview.10"></a>&nbsp;
  <a href="LICENSE"><img src="assets/license.svg" height="32" alt="MIT"></a>
</p>

<p align="center">
  <a href="https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Setup-0.7.0-preview.10-x64.exe"><img src="assets/download-en.svg" alt="Download for Windows" width="328"></a>
</p>

<p align="center">
  <a href="https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Portable-0.7.0-preview.10-x64.zip">Portable</a> &nbsp;·&nbsp;
  <a href="https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Browser-0.7.0-preview.10.zip">Chrome / Edge</a> &nbsp;·&nbsp;
  <a href="#installation">Installation</a> &nbsp;·&nbsp;
  <a href="https://github.com/Eleassteam/Untypo/releases/tag/v0.7.0-preview.10">Release notes</a> &nbsp;·&nbsp;
  <a href="README.ru.md">Русский</a>
</p>

## What Untypo does

<p><img src="assets/examples-en.svg" width="100%" alt="Layout correction and typo correction. ghbdtn → привет, teh → the"></p>

Untypo fixes keyboard layout mistakes and typos in English and Russian as you type on Windows. It checks words locally. Start in the draft, then enable the apps you use.

![The real draft correcting ghbdtn, севодня, руддщ and informtion](assets/typing-en.gif)

## New in Preview.10

| Personal suggestions | Topic dictionaries |
| :--- | :--- |
| ![Teaching a letter swap](docs/screenshots/en/settings-profile-en.png) | ![Choosing topics and adding a word list](docs/screenshots/en/settings-topics-en.png) |
| Often swap the same two letters? Turn on learning in **Dictionary**. Similar fixes move up in suggestions. Automatic edits stay the same. | Keep terms like `NuGet` and `embeddings` as typed. Mix Gaming, Development, AI and Internet, or share a custom word list as JSON. |

If a word stays unchanged, open [**Apps → Why was it skipped?**](docs/screenshots/en/diagnostic-en.png). It shows the last check for that app without recording your message.

[Release notes](RELEASE_NOTES.md) · [Test results and limits (RU)](docs/QA-preview.10.md) · [Changelog](CHANGELOG.md)

## A quick tour

![Untypo draft with a writing area, Edit menu and Undo](docs/screenshots/en/draft-en.png)

| Find a command | Choose where to type |
| :--- | :--- |
| [![Command palette](docs/screenshots/en/menu-en.png)](docs/screenshots/en/menu-en.png) | [![Apps settings](docs/screenshots/en/settings-chats-en.png)](docs/screenshots/en/settings-chats-en.png) |

[Dictionary](docs/screenshots/en/settings-dictionary-en.png) · [Capsule](docs/screenshots/en/capsule-en.png) · [Pockets](docs/screenshots/en/pockets-en.png) · [All screenshots](docs/screenshots/en)

## Where it works

| Editor | How to enable it |
| :--- | :--- |
| Untypo draft | Ready on first launch. |
| Telegram Desktop and Discord | Turn on either app in **Settings → Apps**. |
| Native Windows text fields | Under **Input**, grant access to selected processes, such as `notepad`. Standard Edit and RichEdit fields support in-place changes. |
| Browsers | Under **Apps**, enable browser editors across sites. For individual sites use the [Chrome / Edge extension](https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Browser-0.7.0-preview.10.zip) instead. |
| Codex | Enable **Codex / ChatGPT** under **Apps**. The switch covers both process names. |
| Other editors | Enable **Other editors** under **Apps**. The editor must expose compatible Windows text or accessibility controls. |

Start with the narrowest access you need. The browser switch covers compatible editors on **all sites** in recognized browsers. Keep it off when using the extension. Some custom editors reject changes or hide the caret. Use **Fix from clipboard** in the tray to review text manually.

## Installation

1. On Windows x64, install the [**.NET 8 Desktop Runtime** for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) if missing.
2. Quit the previous version from the tray. Download [Setup](https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Setup-0.7.0-preview.10-x64.exe) or [Portable](https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Portable-0.7.0-preview.10-x64.zip). Both are **unsigned**. Compare the file's SHA-256 with [the checksums](https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/SHA256SUMS.txt) before opening it.
3. Run Setup, or extract Portable into a fresh folder and run `untypo.exe`. Click the tray icon and choose **Open draft**.

**Browser only** · Extract the separate extension archive. Open `chrome://extensions` or `edge://extensions`, enable Developer mode, choose **Load unpacked** and select the folder containing `manifest.json`. Open the extension on a trusted site, choose **Enable on this site** and grant access. Reload the tab. Choose English or Russian in the popup. Settings are separate from Windows.

## Try it

Type `ghbdtn` followed by a space. You should see `привет`. With global shortcuts enabled, press **Ctrl + Alt + Z** to restore the original. Now try `teh` and a space. If you regularly use a word that looks like a typo, add it to **Settings → Dictionary → Exceptions**.

| Shortcut | Action |
| :--- | :--- |
| `F7` | Check grammar in the draft |
| `Ctrl + Alt + G` | Check selected text |
| `Ctrl + E` | Open the draft's Edit menu |
| `Ctrl + Alt + Space` | Open the capsule for a selection or a new passage |
| `Ctrl + Alt + B` | Review clipboard text |
| `Ctrl + Alt + Z` | Undo the latest automatic edit in the same field, even after a few more letters |
| `Ctrl + Alt + J` | Save a selection to Pockets |
| `Ctrl + Alt + P` | Pause or resume |
| `Ctrl + Enter` / `Ctrl + Shift + Enter` | Process text / apply or copy the result in the capsule |
| `Alt + Shift + Z` | Undo in the separate browser extension |

Enable **Settings → Input → Global Ctrl + Alt shortcuts** to use these commands outside the draft. Another application may already own a shortcut.

## Privacy and limits

- The desktop app periodically reads the active eligible field when automatic correction is enabled. Identified password fields are skipped. Ordinary fields can contain sensitive data too. Pause Untypo before entering secrets.
- Preferences, exceptions, snippets and style instructions live in plain text in `%LOCALAPPDATA%\untypo\settings.json`. Saving drafts and pockets to disk is opt-in. The personal model stores error counts and letters only. Clipboard actions use the Windows clipboard and its history settings. The extension remembers site settings in local browser storage.
- Spelling and layout correction work offline. Optional model commands send the selected text and instructions to a configured local Ollama server at `127.0.0.1:11434`. Use a server and model you trust.
- An uncommon name can still resemble a typo. Dictionary-only mode leaves explicit replacements and layout correction on. Layout switching requires an installed layout and the target application can decline the request.
- The accessibility adapter requires a collapsed caret at the end of a draft of up to 4,096 characters. Standard Windows fields have a separate 65,536-character limit. Fast edits or a focus change can cancel a replacement.

Live typing in Codex, Telegram, Discord and Edge is still unverified in this build. Review your text before sending.

## Build and contribute

On Windows x64 with the .NET 8 SDK, run `dotnet msbuild package.proj -t:Package` from the repository root. The output goes to `artifacts/0.7.0-preview.10/`. The lexicon is included.

[Build and tests](docs/BUILD.md) · [Developer guide](docs/DEVELOPMENT.md) · [Contributing](CONTRIBUTING.md) · [Report a bug](https://github.com/Eleassteam/Untypo/issues/new/choose) · [Security](SECURITY.md) · [Changelog](CHANGELOG.md)

## License

Untypo code is [MIT licensed](LICENSE). The adapted frequency lexicon is distributed under CC BY-SA 4.0 with additional dictionary notices. See [NOTICE](NOTICE) and [third-party credits](THIRD_PARTY_NOTICES.md).
