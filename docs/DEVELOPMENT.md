# Developer guide

| Area | Start here | What to check |
| --- | --- | --- |
| Corrections | [C# rules](../src/Rules), [browser engine](../browser/engine.js) | Exact pairs, personal replacements, layout recovery, frequency guesses and exceptions |
| Windows | [Workbench](../src/Desktop/Workbench.cs), [draft controls](../src/Desktop/DraftSurface.cs), [preferences](../src/Desktop/Preferences.cs) | Tray lifecycle, language changes, keyboard focus, pause and undo |
| External editors | [NativeField](../src/Desktop/NativeField.cs), [ChatReader](../src/Desktop/ChatReader.cs), [ChatMonitor](../src/Desktop/ChatMonitor.cs) | Opt-in scope, password protection, stable identity and caret, read timeout, stale results |
| Writing | [Writing](../src/Writing) | Local transformations and optional Ollama requests |
| Languages | [Localization](../src/Localization) | Match resource keys and format placeholders. English is neutral. |
| Extension | [Browser](../browser) | Manifest V3, optional host grants, content script and origin-specific settings |

## Reproduce a bad replacement

Record the original word, delimiter, keyboard layout and expected caret using synthetic text. Add the example to [recognition cases](../tests/fixtures/recognition_cases.json) or [caret cases](../tests/fixtures/caret_cases.json). Test both engines. A name like `редита` should stay intact even if inserting a prefix would produce a common word. Confirm that a known misspelling still changes and can be undone.

## Dictionary data

Normal builds use the checked-in `browser/lexicon.json.gz`. The extension decompresses it locally. Windows embeds it in the rules assembly. To rebuild intentionally, use a separate Python environment with `wordfreq==3.1.1` and run `python scripts/build-lexicon.py --cache .lexicon-cache`. The builder fetches pinned dictionary files and verifies SHA-256. Review the resulting data, [notices](../THIRD_PARTY_NOTICES.md) and both test suites together.

[Build, test and package](BUILD.md) · [Contribute](../CONTRIBUTING.md)
