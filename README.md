# ZapretPanel 2.1 Beta 1

Панель для Windows 10 и 11 x64 · .NET Framework 4.8

**[Скачать исправленную сборку 2.1.0.2 для Windows](https://github.com/Alexandr57Orl/ZapretPanel/releases/download/v2.1.0-beta.1/ZapretPanel-v2.1.0-beta.1-fix1-Windows-x64.zip)** · [Релиз и SHA-256](https://github.com/Alexandr57Orl/ZapretPanel/releases/tag/v2.1.0-beta.1) · [Инструкция](ZapretPanel-src/README.txt)

| Главная · пример проверки сервисов | Настройки · выбор ядра и YouTube WS |
|:---:|:---:|
| [![Главная панель с демонстрационными значениями времени ответа](docs/screenshots/preview.png)](docs/screenshots/preview.png) | [![Настройки ZapretPanel с выбором ядра и режима YouTube WS](docs/screenshots/preferences.png)](docs/screenshots/preferences.png) |

*Нажмите на снимок, чтобы увеличить. Результаты проверки приведены для примера.*

## Обновления

- На главной снова видно время проверки DNS и HTTPS в миллисекундах.
- При HTTP 403 панель предлагает открыть сайт в браузере. Сам по себе этот ответ не доказывает сбой DNS.
- В **Настройки → Доступность сервисов** можно задать четыре домена, включить показ выбранного AI-сервиса и автопроверку после смены режима.
- Во время проверки можно переключать режимы.

## Преимущества

- Два ядра в одной панели. У zapret2 есть 24 профиля, у zapret — 22. История сравнений хранится отдельно.
- AI DNS для выбранных сайтов, управление Happ и Telegram, замеры задержки в играх.
- Диагностика подключения и проверка целостности 68 файлов.

## Как работать

1. Закройте старую панель через «Выход» в трее. Распакуйте **fix1** целиком в новую папку и запустите **ZapretPanel.exe**. Сборка без цифровой подписи.
2. Выберите профиль и включите **Zapret** на главной. Если Windows запросит повышение прав, подтвердите перезапуск и повторите действие.
3. Нажмите **Проверить**. После включения AI DNS может понадобиться перезапуск браузера.

По умолчанию работает zapret2. Чтобы сменить ядро, остановите Zapret и откройте **Настройки → Ядро Zapret → Применить**.

## Благодарность

- [Flowseal 2.0.0](https://github.com/Flowseal/zapret-discord-youtube/releases/tag/2.0.0) и [1.10.4](https://github.com/Flowseal/zapret-discord-youtube/releases/tag/1.10.4) — основа комплекта, профили и списки.
- bol-van — ядра [zapret2](https://github.com/bol-van/zapret2) и [zapret](https://github.com/bol-van/zapret).
- [Flowseal/TgWsProxy](https://github.com/Flowseal/tg-ws-proxy/releases/tag/v1.12.0) — прокси для Telegram.
- [slow-ball/zapret-macos](https://github.com/slow-ball/zapret-macos) — идея выбора DNS для нейросетей.
