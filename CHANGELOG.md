# Changelog

## [0.9.0](https://github.com/Eleassteam/Untypo/releases/tag/v0.9.0)

- Review the entire message or a selection locally. Preview individual corrections, then apply or copy the result.
- Improve repairs for repeated letters, transpositions and misplaced spaces. Leave expressive vowels alone in short words.
- Offer automatic correction for confirmed personal letter swaps as a separate opt-in. Expand four topic dictionaries.
- Sample active editors more frequently during typing. Recheck the destination before applying a change.
- Bundle .NET 8 for Windows x64. Redesign Setup and support in-place Portable updates with a backup.
- Update the Chromium extension to 0.3.0 with site-specific learning and message review.
- Copy donation addresses by coin and network in Settings → Tools → About.

## [0.7.0-preview.10](https://github.com/Eleassteam/Untypo/releases/tag/v0.7.0-preview.10)

- Learn edit patterns from confirmed suggestions, with opt-in storage and reset. Add four topic dictionaries and one shareable custom dictionary.
- Use preceding words for short slips, fix isolated alphabet mix-ups and defer ambiguous punctuation. Test complete messages before packaging.
- Keep undo through early typing, improve selection review in supported ProseMirror controls, explain skipped edits and retry failed local cleanup.
- Preview Russian transliteration in the draft. Update Chromium extension to 0.2.8.

## 0.7.0-preview.9 · local

- Verify external results before offering undo or learning. Skip unseen whole-word inserts in external native controls.
- Improve ending swaps, adjacent keys, mixed layout, joined words, slang, English contractions and bilingual grammar suggestions.
- Add a selection review, session history, optional Windows-protected draft and pocket recovery, a local LanguageTool setup test and an editable issue preview.
- Add a per-user installer with verified updates and rollback. Keep the portable ZIP. Signal browser ownership between extension 0.2.7 and the Windows adapter.
- See [QA and remaining limitations](docs/QA-preview.9.md).

## [0.7.0-preview.8](https://github.com/Eleassteam/Untypo/releases/tag/v0.7.0-preview.8)

- Added cautious, balanced and aggressive modes per app and site, separate Codex access and first-run setup.
- Compared competing spelling candidates, protected more technical vocabulary and kept grammar suggestions optional.
- Added correction receipts, tail-preserving undo and explicit exception saving. Personal dictionaries require opt-in when exporting.
- Added dependency checks, local issue reports, English and Russian extension controls, shared message tests and desktop/browser parity checks.

[Release notes](RELEASE_NOTES.md) · [Описание на русском](RELEASE_NOTES.ru.md) · [QA](docs/QA-preview.8.md)

## [0.6.0-alpha](https://github.com/Eleassteam/Untypo/releases/tag/v0.6.0-alpha) — First Public Alpha

- Added English and Russian desktop resources with Windows language detection and live switching.
- Redesigned the draft around the text area, with a compact Edit menu, quick undo and a character counter.
- Added opt-in browser and other-app editor support alongside Telegram Desktop and Discord.
- Reduced unwanted spelling guesses on short words and names. Added dictionary-only spelling in the Windows app and browser extension 0.2.2.
- Packaged the portable Windows app and extension with English and Russian notes and separate dictionary attributions.

[Release notes](RELEASE_NOTES.md) · [Описание на русском](RELEASE_NOTES.ru.md)

## [0.5.1] — 2026-12-27

### Изменено
- Переключатели в настройках переведены на единый WPF-компонент `SwitchFace` (42 × 22): пружинное движение 340 мс, сохранение позиции и скорости при развороте на полпути, растяжение при нажатии, переход черты в галочку, учёт системного отключения анимаций.
- Расширены тесты панели: развороты, нажатие, клавиатура, уход со вкладки, обе границы анимации, проверка галочки на нативном размере; добавлен программный рендер превью.

## [0.5.0] — 2026-12-27

### Добавлено
- Опциональная смена раскладки RU/EN после автоматического исправления («Настройки → Ввод → Переключать раскладку после исправления»); по умолчанию выключена, в том числе с `--chats`. В чатах запрос `WM_INPUTLANGCHANGEREQUEST` отправляется только после подтверждения результата в том же поле.
- Неактивная плашка при запуске на ~1,6 с и сообщение «Уже в трее» при повторном запуске; плашка не забирает фокус и пропускает клики.
- Плавные переключатели в панели настроек.

## [0.4.0] — 2026-12-27

### Добавлено
- Автоисправление при вводе в Telegram Desktop и Discord без буфера и без горизонтальной смены окон: UI Automation читает черновик, `SendInput` вносит только изменённую часть слова. Включается на вкладке «Чаты» или ключом `--chats`.
- Ручная правка «Для чата» из буфера с проверкой результата и копированием обратно по команде.

## [0.3.0] — 2026-12-27

### Добавлено
- Тихий запуск в трее, графитовая панель настроек, значок `untypo.ico`.
- Офлайн-предпросмотр правки чата и проверка типов полей мессенджеров.

### Изменено
- Замена прежнего окна настроек на панель в стиле командной палитры.

## [0.2.1] — 2026-12-27

### Исправлено
- Отложенная обработка неоднозначных клавиш раскладки (`cgfcb,j`, `hf,jnf.`, `xnj,`); выбор целого слова при совпадении вариантов.
- Проверка размеров промежуточных замен до записи, учёт CRLF, остановка при внешнем изменении поля; `Ctrl + Alt + Z` не вызывает обычную отмену при отсутствии автозамены.
- Временные исключения после двух отмен сохраняются при смене настроек; правка результата в капсуле сохраняется при Esc и таймауте.

## [0.2.0] — 2026-12-26

### Добавлено
- Базовая версия: правила автозамены и раскладки (`rules.json`), общее распознавание опечаток по лексикону `lexicon.json.gz` с Bloom-фильтрами защиты, паритет движков C# и JS, стандартные поля Win32 Edit/RichEdit, отмена, редактура колесом и жестами, карманы, версии, капсула, опциональная локальная модель Ollama, расширение Manifest V3 для Chrome и Edge.
