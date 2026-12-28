# Untypo 0.7.0-preview.10

Pre-release for Windows x64. Requires .NET 8 Desktop Runtime x64. Quit the older copy from the tray before running Setup or extracting Portable into a fresh folder. Both builds are unsigned.

## Try it

- Enable your apps. Type `I wnat to test it` or `мне ндо идти`. Balanced mode checks short words in context and can repair an isolated letter from a different alphabet.
- Try `teh.org` or `ghbdtn.ru`. Edits on a period or colon wait for another separator to protect domains, ports and filenames. A sentence ending with a period may need a trailing space.
- In **Dictionary → Topic dictionaries**, combine Gaming, Development, AI and Internet. Add a named word list or import and export a JSON dictionary. Explicit personal replacements take precedence over topic terms.
- In **Dictionary → Personal suggestions**, enable learning. Accept spelling suggestions or add single-error examples. Try three examples of `проврею → проверю`, save settings and type `размре `. Look for `размер` as a suggestion. Enable hints and turn dictionary-only mode off.
- Open **Apps → Why was it skipped?** to see the last check for an app this session. Press Ctrl + Alt + Z to undo a compatible edit in the same field when global shortcuts are enabled.
- In the draft, select `privet kak dela` and choose **Transliterate to Russian** from the editing menu. Review the result before inserting it. An empty selection uses the entire draft. Some words may remain in Latin script.

## Privacy and limitations

Learning is opt-in. It records local counts by edit type and one or two letters, without saving words or messages in the model. It influences suggestions only. Save settings to apply a reset. Custom dictionaries, snippets and exceptions contain the words themselves and use plain local storage. Keep secrets out of them. Draft and pocket persistence are separate opt-ins. If deletion fails, release the file lock, clear saved data again and save the settings.

Chromium extension 0.2.8 has separate settings per site. To update an unpacked copy, keep its folder, reload it from the extensions page, then refresh open tabs. Open the popup on the site if needed. Leave Windows browser handling off when using the extension.

Use synthetic text during testing. Live typing in Codex, Telegram, Discord and Edge has not been confirmed for this build. Switching focus during system SendInput remains a risk. Review text before sending.
