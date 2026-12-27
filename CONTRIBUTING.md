# Contributing to Untypo

English and Russian are both welcome. [Open an issue](https://github.com/Eleassteam/Untypo/issues/new/choose) with a small invented example. Include the app version, keyboard layout, caret position, delimiter and expected result. If an edit was unwanted, the original word is particularly useful.

1. Create a focused branch from `main`. Follow the [build guide](docs/BUILD.md).
2. For a correction change, add a positive example and an example that should be left alone to a [shared fixture](tests/fixtures). Exercise the C# and JavaScript engines.
3. For UI changes, check keyboard navigation and both desktop languages. Use synthetic text in screenshots. For input adapters, check focus loss, protected fields, undo and pause.
4. Explain what you tested and what remains unverified. Keep generated binaries and local settings out of the patch. Include source, license and transformation details for any new data.

See the [developer guide](docs/DEVELOPMENT.md). Report vulnerabilities through [SECURITY.md](SECURITY.md).
