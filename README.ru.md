<p align="center">
  <img src="assets/banner.png" alt="Untypo — Type freely. Stay focused. ghbdtn → привет" width="100%">
</p>

<p align="center">
  <a href="https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Portable-0.7.0-preview.10-x64.zip">Portable</a> &nbsp;·&nbsp;
  <a href="https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Browser-0.7.0-preview.10.zip">Chrome / Edge</a> &nbsp;·&nbsp;
  <a href="#установка"><img src="assets/windows.svg" height="32" alt="Windows x64"></a>&nbsp;
  <a href="https://github.com/Eleassteam/Untypo/releases/tag/v0.7.0-preview.10"><img src="assets/tag.svg" height="32" alt="v0.7.0-preview.10"></a>&nbsp;
  <a href="LICENSE"><img src="assets/license.svg" height="32" alt="MIT"></a>
</p>

<p align="center">
  <a href="https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Setup-0.7.0-preview.10-x64.exe"><img src="assets/download-ru.svg" alt="Скачать для Windows" width="328"></a>
</p>

<p align="center">
  <a href="https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Portable-0.7.0-preview.10-x64.zip">Portable</a> &nbsp;·&nbsp;
  <a href="https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Browser-0.7.0-preview.10.zip">Chrome / Edge</a> &nbsp;·&nbsp;
  <a href="#установка">Установка</a> &nbsp;·&nbsp;
  <a href="RELEASE_NOTES.ru.md">Что нового</a> &nbsp;·&nbsp;
  <a href="README.md">English</a>
</p>

## Что умеет Untypo

<p><img src="assets/examples-ru.svg" width="100%" alt="Раскладка и опечатки. ghbdtn → привет, севодня → сегодня"></p>

Untypo исправляет раскладку и опечатки при наборе на русском и английском в Windows. Проверка работает локально. Начните с черновика, затем включите нужные приложения в настройках.

![В черновике исправляются ghbdtn, севодня, руддщ и informtion](assets/typing-ru.gif)

## Что нового в Preview.10

| Личные подсказки | Тематические словари |
| :--- | :--- |
| ![Пример перестановки букв](docs/screenshots/ru/settings-profile-ru.png) | ![Выбор тем и своего списка слов](docs/screenshots/ru/settings-topics-ru.png) |
| Часто меняете местами одни и те же буквы? Включите обучение в разделе **Словарь**. Похожие исправления поднимутся в подсказках. Автозамена останется прежней. | Включите «Разработка» и попробуйте `после мержа севодня`. Untypo сохранит `мержа` и исправит `севодня`. В теме «Интернет» защищены `редита` и `редиты`. |

Если слово осталось без правки, откройте [**Приложения → Почему пропущено?**](docs/screenshots/ru/diagnostic-ru.png). Здесь виден результат последней проверки в выбранном приложении. Текст сообщения в журнал не попадает.

[Все изменения](RELEASE_NOTES.ru.md) · [Список тем](docs/TOPICS.ru.md) · [Результаты тестов и ограничения](docs/QA-preview.10.md)

## Как это выглядит

![Черновик Untypo с меню «Правка» и кнопкой отмены](docs/screenshots/ru/draft-ru.png)

| Поиск команд | Выбор приложений |
| :--- | :--- |
| [![Панель команд](docs/screenshots/ru/menu-ru.png)](docs/screenshots/ru/menu-ru.png) | [![Приложения в настройках](docs/screenshots/ru/settings-chats-ru.png)](docs/screenshots/ru/settings-chats-ru.png) |

[Словарь](docs/screenshots/ru/settings-dictionary-ru.png) · [Капсула](docs/screenshots/ru/capsule-ru.png) · [Карманы](docs/screenshots/ru/pockets-ru.png) · [Все скриншоты](docs/screenshots/ru)

## Где работает

| Где вы пишете | Как включить |
| :--- | :--- |
| Черновик Untypo | Готов после первого запуска. |
| Telegram Desktop и Discord | Включите нужный мессенджер в **Настройки → Приложения**. |
| Стандартные поля Windows | На вкладке **Ввод** разрешите доступ к нужным процессам, например `notepad`. В полях Edit и RichEdit правка выполняется на месте. |
| Браузеры | На вкладке **Приложения** включите редакторы на сайтах. Для отдельных сайтов выберите [расширение Chrome / Edge](https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Browser-0.7.0-preview.10.zip). |
| Codex | Включите **Codex / ChatGPT** в разделе **Приложения**. Переключатель охватывает оба имени процесса. |
| Другие редакторы | Включите **Остальные редакторы** на вкладке **Приложения**. Редактор должен предоставлять совместимое поле Windows или доступ к нему через UI Automation. |

Начните с тех программ, в которых вам нужна правка. Переключатель браузеров охватывает совместимые поля **на всех сайтах** в распознанных браузерах. При использовании расширения оставьте его выключенным. Если редактор скрывает курсор или отклоняет изменения, скопируйте текст и выберите **Исправить из буфера** в трее.

## Установка

1. Для Windows x64 понадобится [**.NET 8 Desktop Runtime** для Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0). Установите его, если он отсутствует.
2. Закройте прежнюю версию через трей. [Скачайте установщик](https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Setup-0.7.0-preview.10-x64.exe) или [Portable](https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/Untypo-Portable-0.7.0-preview.10-x64.zip). Обе сборки **без цифровой подписи**. Перед запуском сверьте SHA-256 с [контрольными суммами](https://github.com/Eleassteam/Untypo/releases/download/v0.7.0-preview.10/SHA256SUMS.txt).
3. Запустите Setup или распакуйте Portable в новую папку и запустите `untypo.exe`. В трее выберите **Открыть черновик**.

**Только браузер** · Распакуйте отдельный архив расширения. Откройте `chrome://extensions` или `edge://extensions`, включите режим разработчика и нажмите **Загрузить распакованное расширение**. Выберите папку с `manifest.json`. На доверенном сайте нажмите значок расширения, выберите **Включить на этом сайте**, разрешите доступ и обновите вкладку. У расширения отдельные настройки и меню на русском и английском.

## Быстрый старт

Наберите `ghbdtn` и пробел. Появится `привет`. Если включены глобальные сочетания, нажмите **Ctrl + Alt + Z**, чтобы вернуть исходное слово. Теперь попробуйте `севодня` с пробелом. Если Untypo меняет нужное слово, добавьте его в **Настройки → Словарь → Исключения**.

| Сочетание | Действие |
| :--- | :--- |
| `F7` | Проверить грамматику в черновике |
| `Ctrl + Alt + G` | Проверить выделенный текст |
| `Ctrl + E` | Открыть меню «Правка» в черновике |
| `Ctrl + Alt + Пробел` | Открыть капсулу для выделения или нового текста |
| `Ctrl + Alt + B` | Проверить текст из буфера |
| `Ctrl + Alt + Z` | Отменить правку в том же поле, даже если уже набрано несколько букв |
| `Ctrl + Alt + J` | Сохранить выделение в карман |
| `Ctrl + Alt + P` | Приостановить или возобновить работу |
| `Ctrl + Enter` / `Ctrl + Shift + Enter` | Обработать текст / вставить или скопировать результат в капсуле |
| `Alt + Shift + Z` | Отменить правку в отдельном расширении браузера |

Для работы вне черновика включите **Настройки → Ввод → Глобальные сочетания Ctrl + Alt**. Другая программа может уже использовать нужное сочетание.

## Данные и ограничения

- При включённой автозамене Untypo периодически читает активное разрешённое поле. Распознанные поля пароля пропускаются. Перед вводом секретов в обычные поля ставьте программу на паузу.
- Настройки, исключения, команды и пожелания к стилю хранятся открытым текстом в `%LOCALAPPDATA%\untypo\settings.json`. Сохранение черновика и карманов на диске включается отдельно. Для личных подсказок сохраняются только счётчики ошибок и буквы. Для копирования используется системный буфер с его настройками истории. Расширение сохраняет настройки сайтов локально в браузере.
- Для опечаток и раскладки сеть не нужна. Если подключить Ollama, команды обработки моделью передадут текст и инструкции локальному серверу `127.0.0.1:11434`. Используйте доверенные сервер и модель.
- Иногда редкое имя похоже на опечатку. В режиме «Опечатки только по словарю» продолжают работать явные замены и исправление раскладки. Чтобы переключить язык ввода, нужная раскладка должна быть установлена. Приложение может отклонить запрос.
- При работе через UI Automation курсор должен стоять в конце текста до 4 096 символов, без выделения. В стандартных полях Windows лимит составляет 65 536 символов. Быстрый ввод или смена фокуса могут отменить замену.

В этой версии ввод в реальных чатах Codex, Telegram, Discord и в Edge пока не проверен. Перед отправкой просмотрите результат.

## Сборка и участие

В Windows x64 с .NET 8 SDK выполните `dotnet msbuild package.proj -t:Package` из корня репозитория. Результат появится в `artifacts/0.7.0-preview.10/`. Словарь уже входит в проект.

[Сборка и тесты](docs/BUILD.md) · [Код проекта](docs/DEVELOPMENT.md) · [Участие](CONTRIBUTING.md) · [Сообщить об ошибке](https://github.com/Eleassteam/Untypo/issues/new/choose) · [Безопасность](SECURITY.md) · [История версий](CHANGELOG.md)

## Лицензия

Код Untypo доступен по [лицензии MIT](LICENSE). Для производного частотного словаря действуют CC BY-SA 4.0 и условия исходных словарей. Подробности приведены в [NOTICE](NOTICE) и [уведомлениях об авторстве](THIRD_PARTY_NOTICES.md).
