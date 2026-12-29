# Untypo 0.9.0 for Windows x64

## What’s new since Preview.10

- **Message review.** Press **Ctrl + Alt + G** to preview edits for a whole message and choose what to change before sending.
- **Typing.** Untypo handles more missing letters, transpositions and mistakes across multiple words. On an independent synthetic test, it fully corrected 581 of 650 messages, up from 434 in Preview.10. All 405 clean messages stayed unchanged.
- **Personal suggestions.** You can opt in to automatic correction of recurring letter swaps. All four topic dictionaries have grown.
- **Windows Setup.** The new installer includes .NET 8. If you only use Portable, choose **Update** and select `untypo.exe`. Setup keeps the previous version beside the app.
- **Browser extension 0.3.0.** Review a message with **Alt + Shift + G**. Each site has its own learning profile.
- **Support Untypo.** Open **Settings → Tools → About** to view donation addresses and copy one by coin and network.

## Install or upgrade

Quit Untypo from the tray. Run `Untypo-Setup-0.9.0-x64.exe` or extract the Portable archive into a fresh folder and run `untypo.exe`. Both include the .NET desktop runtime. To upgrade from Preview.10, run the new Setup directly. The older updater has a smaller download limit. Setup can roll back an upgraded installation.

Windows builds are unsigned. Verify the SHA-256 of your download against the supplied `SHA256SUMS.txt`.

## Review a whole message

Type `I has a plan. Let's meet at teh office,can you join?` in the draft. Open **Edit → Review message** or press **Ctrl + Alt + G**. The command checks your selection or the entire message if nothing is selected. Outside the draft, enable global shortcuts under **Input** and allow the app.

Choose individual edits or select all. Review the preview, then press **Ctrl + Enter** to confirm or **Esc** to cancel. Supported Windows controls allow direct changes. Complex editors offer explicit copying. Paste the result yourself. Nothing is sent automatically. The draft and compatible fields support up to 12,000 characters. Some external controls only expose selections up to 6,000 characters. Try the draft if a field is unavailable. RichEdit may keep partial changes after a focus switch. Check the text before retrying. Optional local LanguageTool integration adds grammar suggestions.

## Everyday typing

- More context for short words, repeated letters, swapped keys and word boundaries. The engine verifies uncommon spellings against an exact dictionary and checks days and months after date cues. During active typing, Untypo samples supported fields more often. Whole words that arrive in one snapshot may be treated as pasted text and skipped.
- **Dictionary → Personal suggestions** has separate switches for learning and automatic swaps. After six confirmations of the same letter swap, the profile can promote a matching suggestion in lowercase words of at least six letters. Cautious and dictionary-only modes disable this behavior. The model keeps local letter and edit counts. Save settings after a reset.
- Expanded Gaming, Development, AI and Internet dictionaries. Personal replacements and exceptions are stored as plain text. Keep sensitive information out of them.

## Chrome and Edge

Extract Browser, open `chrome://extensions` or `edge://extensions`, enable Developer mode and load the folder with `manifest.json`. Enable trusted sites individually. Leave browser handling off in the Windows app.

Clear the selection first. Extension 0.3.0 uses **Alt + Shift + G** for full-message review in standard fields and simple editable blocks up to 6,000 characters. **Alt + Shift + Z** undoes a single automatic correction. Learning is local to each site.

## Limits

Use synthetic text for testing. Pause automatic correction before entering secrets. Untypo reads the active eligible field while enabled. A name can resemble a typo, an editor can refuse changes and system input may race with focus changes. End-to-end live typing in Telegram, Discord, Codex and Edge remains unconfirmed for this build.
