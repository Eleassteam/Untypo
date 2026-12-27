# Security policy

This project is in alpha. Please check the latest pre-release with synthetic text. Older builds have no separate maintenance branch.

## Private reporting

Use **Security → Report a vulnerability** if available on GitHub. Include the version, affected input surface, minimum steps with invented text, expected boundary and impact. If the private form is unavailable, open an issue asking for a private reporting channel without describing the vulnerability. Never publish real messages, clipboard contents, credentials or personal settings.

## Using the alpha

- Download from [project releases](https://github.com/Eleassteam/Untypo/releases) and compare SHA-256 before opening. The Windows executable is unsigned.
- Start with the draft. Grant the smallest scope you need. A normal text field may contain a secret even when the app skips fields marked as passwords.
- Desktop browser access spans sites. Use the extension for individual sites. A website sees what you type there.
- Settings and custom text are stored locally in plain text. Clipboard history is managed by Windows. Optional model actions use a local Ollama endpoint.

If a field receives an unexpected edit, pause Untypo from the tray. Reproduce with dummy text after removing access to sensitive applications.
