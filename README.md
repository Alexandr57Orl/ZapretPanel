# ZapretPanel

[Русский](README.md) | [English](README.en.md)

[![Release](https://img.shields.io/github/v/release/KromskoyCode/ZapretPanel?include_prereleases&label=release)](https://github.com/KromskoyCode/ZapretPanel/releases)
[![Downloads](https://img.shields.io/github/downloads/KromskoyCode/ZapretPanel/total?label=downloads)](https://github.com/KromskoyCode/ZapretPanel/releases)
[![Stars](https://img.shields.io/github/stars/KromskoyCode/ZapretPanel?label=stars)](https://github.com/KromskoyCode/ZapretPanel/stargazers)
[![CI](https://github.com/KromskoyCode/ZapretPanel/actions/workflows/ci.yml/badge.svg)](https://github.com/KromskoyCode/ZapretPanel/actions/workflows/ci.yml)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-0078D6)
![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4)

Выберите профиль Zapret, проверьте доступность Discord и YouTube и переключайтесь между Zapret и Happ в одном окне.

**[Скачать ZapretPanel 2.1 Beta 7 для Windows x64](https://github.com/KromskoyCode/ZapretPanel/releases/download/v2.1.0-beta.7/ZapretPanel-v2.1.0-beta.7-Windows-x64.zip)** · [Проверить SHA-256](https://github.com/KromskoyCode/ZapretPanel/releases/download/v2.1.0-beta.7/SHA256SUMS.txt)

Windows 10 и 11 x64 · .NET Framework 4.8 · Бета-версия без цифровой подписи

**Содержание:** [Как начать](#как-начать) · [Почему ZapretPanel](#почему-zapretpanel) · [Что нового](#что-нового) · [Скриншоты](#скриншоты) · [FAQ](#частые-вопросы) · [Участие](#участие) · [Благодарности](#благодарности)

[![Обзор за 29 секунд — проверка сервисов, поиск профиля и смена темы](docs/screenshots/tour.gif)](https://github.com/KromskoyCode/ZapretPanel/releases/download/v2.1.0-beta.5/ZapretPanel-v2.1.0-beta.5-demo.html)

**[Скачать интерактивное демо](https://github.com/KromskoyCode/ZapretPanel/releases/download/v2.1.0-beta.5/ZapretPanel-v2.1.0-beta.5-demo.html)** и открыть HTML в браузере. Попробуйте найти профиль ALT1, переключить тему и свернуть меню. Демо работает офлайн на примерах и не меняет настройки компьютера.

## Как начать

1. Распакуйте весь ZIP в новую папку и откройте **ZapretPanel.exe**.
2. На главной выберите **Автоподбор** и нажмите **Zapret**. Если нужный профиль уже известен, выберите **Вручную**.
3. Нажмите **Проверить**, чтобы узнать, какие сервисы отвечают.

Автоподбор доступен при выключенном Happ. Проверки идут напрямую, без системного прокси.

> [!IMPORTANT]
> Сборка не имеет цифровой подписи, поэтому Windows SmartScreen может показать предупреждение. Скачивайте архив только со страницы [Releases](https://github.com/KromskoyCode/ZapretPanel/releases) и сверяйте SHA-256 с `SHA256SUMS.txt`.

## Почему ZapretPanel

| Обычно | С ZapretPanel |
| --- | --- |
| Профили перебираются вручную запуском BAT-файлов | **Автоподбор** проверяет до пяти профилей и оставляет первый, с которым ответят Discord и YouTube |
| Непонятно, работает ли выбранный профиль | Кнопка **«Проверить»** показывает доступность Discord, YouTube, ChatGPT и Telegram |
| Zapret и Happ приходится переключать отдельно | Оба режима и переключение между ними — в одном окне и в трее |
| Результаты тестов теряются | История сравнений за 48 часов, избранное, свои названия профилей и рейтинг |

## Что нового

**В Beta 7 появился раздел «Настройки → Автозапуск».** Выберите, что произойдёт при входе в Windows.

- Оставьте панель в трее, запустите Zapret или восстановите последнее подключение Zapret или Happ из панели.
- Подключайтесь сразу или дайте сети 5, 10 или 30 секунд на запуск.
- Для запуска Zapret подтвердите запрос Windows на права администратора. По умолчанию автозапуск выключен.

![Настройки автозапуска с задержкой подключения 10 секунд](docs/screenshots/startup.png)

**Как перейти на Beta 7.** Скачайте полный ZIP вручную. Старые версии проверяют обновления по прежнему адресу GitHub. Если автозапуск включён, отключите его в старой копии перед переносом и включите в новой. [Подробнее об автозапуске](docs/guide.md#автозапуск).

## Скриншоты

| Главная | Светлая тема |
| --- | --- |
| ![Главная страница с оценкой качества связи](docs/screenshots/preview.png) | ![Светлая тема](docs/screenshots/light.png) |

| Профили | Настройки |
| --- | --- |
| ![Профили](docs/screenshots/profiles.png) | ![Настройки](docs/screenshots/preferences.png) |

Другие экраны: [AI DNS](docs/screenshots/ai.png) · [Мониторинг](docs/screenshots/monitor.png) · [Игры](docs/screenshots/game.png) · [Диагностика](docs/screenshots/health.png) · [Сравнение профилей](docs/screenshots/ranking.png) · [Автоподбор](docs/screenshots/auto.png)

## Частые вопросы

<details>
<summary>Windows SmartScreen или антивирус ругается. Это нормально?</summary>

Сборка не подписана цифровым сертификатом, поэтому SmartScreen предупреждает о неизвестном издателе. Скачивайте ZIP только со страницы [Releases](https://github.com/KromskoyCode/ZapretPanel/releases), сверяйте SHA-256 с `SHA256SUMS.txt`. Если не доверяете готовой сборке, соберите панель из исходников по [руководству](docs/guide.md).
</details>

<details>
<summary>Нужен ли Happ?</summary>

Нет. Для работы достаточно выбрать профиль и нажать карточку Zapret. Happ поддерживается как дополнительный режим, если вы им пользуетесь.
</details>

<details>
<summary>Почему нет цифровой подписи?</summary>

Это бета-версия, которая собирается локально. Автообновление сверяет SHA-256 архива с GitHub, версию EXE и список компонентов, но не заменяет проверку источника и контрольной суммы.
</details>

<details>
<summary>Почему сайты открываются, хотя панель показывает потери?</summary>

Панель учитывает последние десять проверок связи с 1.1.1.1. Ответы на такие запросы могут блокироваться даже при работающем интернете. Нажмите **Проверить**, чтобы узнать, отвечают ли сами сервисы.
</details>

<details>
<summary>Где исходники и как собрать панель?</summary>

Исходники лежат в `ZapretPanel-src`. Команды сборки и проверки описаны в [руководстве](docs/guide.md#сборка-и-тестирование), а требования к pull request — в [CONTRIBUTING.md](CONTRIBUTING.md).
</details>

## Участие

Идеи, сообщения об ошибках и pull request приветствуются.

- [CONTRIBUTING.md](CONTRIBUTING.md) — как собрать проект и что проверить перед отправкой изменений.
- [ROADMAP.md](ROADMAP.md) — ближайшие планы и идеи.
- [SECURITY.md](SECURITY.md) — как приватно сообщить об уязвимости.
- [docs/guide.md](docs/guide.md) — как выбрать профиль и настроить панель.
- [CHANGELOG.md](CHANGELOG.md) — все изменения.

## Благодарности

Спасибо авторам проектов, на которых основана ZapretPanel.

- [Flowseal 2.0.0](https://github.com/Flowseal/zapret-discord-youtube/releases/tag/2.0.0) и [1.10.4](https://github.com/Flowseal/zapret-discord-youtube/releases/tag/1.10.4) — основа комплекта, профили и списки.
- bol-van — ядра [zapret2](https://github.com/bol-van/zapret2) и [zapret](https://github.com/bol-van/zapret).
- [Flowseal/TgWsProxy](https://github.com/Flowseal/tg-ws-proxy/releases/tag/v1.12.0) — прокси для Telegram.
- [slow-ball/zapret-macos](https://github.com/slow-ball/zapret-macos) — идея выбора DNS для нейросетей.
