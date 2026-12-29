<p align="center">
  <img src="assets/banner.png" alt="Untypo — Type freely. Stay focused. ghbdtn → привет" width="100%">
</p>

<p align="center">
  <a href="#installation"><img src="assets/windows.svg" height="32" alt="Windows x64"></a>&nbsp;
  <a href="https://github.com/Eleassteam/Untypo/releases/tag/v0.9.0"><img src="assets/tag.svg" height="32" alt="v0.9.0"></a>&nbsp;
  <a href="LICENSE"><img src="assets/license.svg" height="32" alt="MIT"></a>
</p>

<p align="center">
  <a href="https://github.com/Eleassteam/Untypo/releases/download/v0.9.0/Untypo-Setup-0.9.0-x64.exe"><img src="assets/download-en.svg" alt="Download for Windows" width="328"></a>
</p>

<p align="center">
  <a href="https://github.com/Eleassteam/Untypo/releases/download/v0.9.0/Untypo-Portable-0.9.0-x64.zip">Portable</a> &nbsp;·&nbsp;
  <a href="https://github.com/Eleassteam/Untypo/releases/download/v0.9.0/Untypo-Browser-0.9.0.zip">Chrome / Edge</a> &nbsp;·&nbsp;
  <a href="#installation">Installation</a> &nbsp;·&nbsp;
  <a href="https://github.com/Eleassteam/Untypo/releases/tag/v0.9.0">What’s new</a> &nbsp;·&nbsp;
  <a href="#verify-your-download">Verify your download</a> &nbsp;·&nbsp;
  <a href="#support-untypo">Support</a> &nbsp;·&nbsp;
  <a href="README.ru.md">Русский</a>
</p>

## What Untypo does

<p><img src="assets/examples-en.svg" width="100%" alt="Layout correction and typo correction. ghbdtn → привет, teh → the"></p>

Untypo fixes keyboard layout mistakes and typos in English and Russian as you type on Windows. It checks words locally. Start in the draft, then enable the apps you use.

![The real draft correcting ghbdtn, севодня, руддщ and informtion](assets/typing-en.gif)

## What’s new in 0.9.0

**Review before sending.** See suggested edits for your whole message or a selection, then choose which ones to apply.

On an [independent test of 650 synthetic messages](docs/QA-0.9.0.md), autocorrect fixed **581 messages** in full, up from 434 in Preview.10. It left all 405 clean messages unchanged.

- **Windows Setup** now includes .NET 8 and can update a Portable copy in place with a backup.
- **Chrome and Edge** users can review a message with `Alt + Shift + G` in extension 0.3.0. Learning stays separate for each site.

### Try message review

Type `I think that teh meeting is tomorow.Please check.` and press **Ctrl + Alt + G**. Choose the edits to keep, then press **Ctrl + Enter** to confirm or **Esc** to cancel. Untypo never sends the message.

![Choose edits and preview the result](docs/screenshots/en/review-en.png)

Apply the changes in the draft or standard Windows text fields. In complex editors, copy the result and paste it yourself. [First launch](docs/screenshots/en/welcome-en.png)

| Personal suggestions | Topic dictionaries |
| :--- | :--- |
| ![Teaching a letter swap](docs/screenshots/en/settings-profile-en.png) | ![Choosing topics and adding a word list](docs/screenshots/en/settings-topics-en.png) |
| Often swap the same two letters? Turn on learning in **Dictionary**. Similar fixes move up in suggestions. Automatic correction of recurring swaps has its own switch. | Keep terms like `NuGet` and `embeddings` as typed. Mix Gaming, Development, AI and Internet, or share a custom word list as JSON. |

If a word stays unchanged, open [**Apps → Why was it skipped?**](docs/screenshots/en/diagnostic-en.png). It shows the last check for that app without recording your message.

[Release notes](RELEASE_NOTES.md) · [Test results and limits (RU)](docs/QA-0.9.0.md) · [Changelog](CHANGELOG.md)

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
| Browsers | Under **Apps**, enable browser editors across sites. For individual sites use the [Chrome / Edge extension](browser/README.md) instead. |
| Codex | Enable **Codex / ChatGPT** under **Apps**. The switch covers both process names. |
| Other editors | Enable **Other editors** under **Apps**. The editor must expose compatible Windows text or accessibility controls. |

Start with the narrowest access you need. The browser switch covers compatible editors on **all sites** in recognized browsers. Keep it off when using the extension. Some custom editors reject changes or hide the caret. Use **Fix from clipboard** in the tray to review text manually.

## Installation

1. Quit the previous version from the tray. The Windows x64 build of 0.9.0 includes .NET 8. To upgrade from Preview.10, run the new Setup manually.
2. The application and installer are **unsigned**. For a packaged build, compare the SHA-256 with [SHA256SUMS.txt](https://github.com/Eleassteam/Untypo/releases/download/v0.9.0/SHA256SUMS.txt).
3. Run Setup, or extract Portable into a fresh folder and run `untypo.exe`. Click the tray icon and choose **Open draft**.

<p align="center"><img src="docs/screenshots/en/setup-en.png" width="480" alt="Untypo 0.9.0 Setup for Windows"></p>

**Updating with Setup 0.9.0** · For an older installed copy, choose **Update to 0.9.0**. If you only use Portable, choose **Update** below the install button and select `untypo.exe` in the extracted folder. Check the path and version before confirming. Setup keeps a backup inside the Portable folder next to the app.

**Browser only** · Extract the separate extension archive. Open `chrome://extensions` or `edge://extensions`, enable Developer mode, choose **Load unpacked** and select the folder containing `manifest.json`. Open the extension on a trusted site, choose **Enable on this site** and grant access. Reload the tab. Choose English or Russian in the popup. Settings are separate from Windows.

If Windows cannot create a shortcut because of characters in your profile path, extract [Portable](https://github.com/Eleassteam/Untypo/releases/download/v0.9.0/Untypo-Portable-0.9.0-x64.zip) to a separate folder.

## Try it

Type `ghbdtn` followed by a space. You should see `привет`. With global shortcuts enabled, press **Ctrl + Alt + Z** to restore the original. Now try `teh` and a space. If you regularly use a word that looks like a typo, add it to **Settings → Dictionary → Exceptions**.

| Shortcut | Action |
| :--- | :--- |
| `F7` | Check grammar in the draft |
| `Ctrl + Alt + G` | Review the selection or the whole message |
| `Ctrl + E` | Open the draft's Edit menu |
| `Ctrl + Alt + Space` | Open the capsule for a selection or a new passage |
| `Ctrl + Alt + B` | Review clipboard text |
| `Ctrl + Alt + Z` | Undo the latest automatic edit in the same field, even after a few more letters |
| `Ctrl + Alt + J` | Save a selection to Pockets |
| `Ctrl + Alt + P` | Pause or resume |
| `Ctrl + Enter` / `Ctrl + Shift + Enter` | Process text / apply or copy the result in the capsule |
| `Alt + Shift + G` | Review a message in the 0.3.0 browser extension |
| `Alt + Shift + Z` | Undo in the separate browser extension |

Enable **Settings → Input → Global Ctrl + Alt shortcuts** to use these commands outside the draft. Another application may already own a shortcut.

## Verify your download

[Release file checks](https://github.com/Eleassteam/Untypo/actions/workflows/downloads.yml) · [Windows and browser tests](https://github.com/Eleassteam/Untypo/actions/runs/52463792340) · [What Untypo can access](SECURITY.md)

Before opening **Setup 0.9.0 x64**, run this in PowerShell from your downloads folder.

```powershell
(Get-FileHash .\Untypo-Setup-0.9.0-x64.exe -Algorithm SHA256).Hash -eq '3c75336e06e2ba873f1a7c0ef8a0d2188ab35c8166e6d9097b2ce8c52ccca2a3'
```

`True` means the file matches the published SHA-256 for 0.9.0. If you see `False`, don't run it. [Hashes for Portable and the extension](https://github.com/Eleassteam/Untypo/releases/download/v0.9.0/SHA256SUMS.txt).

**The installer and app are unsigned.** A matching hash checks file integrity. It cannot establish that the software is free of malware.

## Privacy and limits

- The desktop app periodically reads the active eligible field when automatic correction is enabled. Identified password fields are skipped. Ordinary fields can contain sensitive data too. Pause Untypo before entering secrets.
- Preferences, exceptions, snippets and style instructions live in plain text in `%LOCALAPPDATA%\untypo\settings.json`. Saving drafts and pockets to disk is opt-in. The personal model stores error counts and letters only. Clipboard actions use the Windows clipboard and its history settings. The extension remembers site settings in local browser storage.
- Spelling and layout correction work offline. Optional model commands send the selected text and instructions to a configured local Ollama server at `127.0.0.1:11434`. Use a server and model you trust.
- An uncommon name can still resemble a typo. Dictionary-only mode leaves explicit replacements and layout correction on. Layout switching requires an installed layout and the target application can decline the request.
- The accessibility adapter requires a collapsed caret at the end of a draft of up to 4,096 characters. Standard Windows fields have a separate 65,536-character limit. Fast edits or a focus change can cancel a replacement.

Live typing in Codex, Telegram, Discord and Edge is still unverified in this build. Review your text before sending.

## Build and contribute

On Windows x64 with the .NET 8 SDK, run `dotnet msbuild package.proj -t:Package` from the repository root. The output goes to `artifacts/0.9.0/`. The lexicon is included.

[Build and tests](docs/BUILD.md) · [Developer guide](docs/DEVELOPMENT.md) · [Contributing](CONTRIBUTING.md) · [Report a bug](https://github.com/Eleassteam/Untypo/issues/new/choose) · [Security](SECURITY.md) · [Changelog](CHANGELOG.md)

## Support Untypo

Untypo is free. To support development, choose a coin and network, copy the address from its code block, and check it in your wallet. USDT has separate addresses for TRON and TON.

<details>
<summary><strong>Show donation addresses</strong> · USDT, BTC, ETH, SOL, BNB, USDC, TRX, LTC</summary>

**USDT** · TRON (TRC20)

```text
TUvrR9EFXuMLXDifhzg4jp6RhFv7a41SKN
```

**USDT** · The Open Network (TON)

```text
UQA4jVhdtefVvOvsfxUn1CE1BV5rzrQgexcMD9q4FHkPPYSY
```

**BTC** · Bitcoin (BTC)

```text
bc1qn9c755k8ywj35ml2yh23v3dmxqhwr0d02zflp8
```

**ETH** · Ethereum (ERC20)

```text
0xD5584CD127949D52d850205FFD5079D0EdB3A5Dd
```

**SOL** · Solana (SOL)

```text
E23sV5A9Y4VaE1jyEHoY9VkVvjaQ9bNA7f2qZGLb7yUR
```

**BNB** · BNB Smart Chain (BEP20)

```text
0xD5584CD127949D52d850205FFD5079D0EdB3A5Dd
```

**USDC** · Ethereum (ERC20)

```text
0xD5584CD127949D52d850205FFD5079D0EdB3A5Dd
```

**TRX** · TRON (TRC20)

```text
TUvrR9EFXuMLXDifhzg4jp6RhFv7a41SKN
```

**LTC** · Litecoin (LTC)

```text
ltc1qfvyy7kedan94ta36zsrdq9e4lv5r6cn9ffnnps
```

</details>

In the app, open **Settings → Tools → About → Donation addresses**. Select a row to copy the address.

You can also star the project on GitHub or [report a correction that went wrong](https://github.com/Eleassteam/Untypo/issues/new/choose). A short, fictional example and the result you expected help us reproduce the problem.

## License

Untypo code is [MIT licensed](LICENSE). The adapted frequency lexicon is distributed under CC BY-SA 4.0 with additional dictionary notices. See [NOTICE](NOTICE) and [third-party credits](THIRD_PARTY_NOTICES.md).
