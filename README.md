# ZapretPanel

[Русский](README.md) | [English](README.en.md)

[![Release v2.1.0-beta.11](https://img.shields.io/badge/release-v2.1.0--beta.11-orange)](https://github.com/KromskoyCode/ZapretPanel/releases/tag/v2.1.0-beta.11)
[![Downloads](https://img.shields.io/github/downloads/KromskoyCode/ZapretPanel/total?label=downloads)](https://github.com/KromskoyCode/ZapretPanel/releases)
[![Stars](https://img.shields.io/github/stars/KromskoyCode/ZapretPanel?style=flat&label=stars&logo=github)](https://github.com/KromskoyCode/ZapretPanel/stargazers)
[![CI](https://github.com/KromskoyCode/ZapretPanel/actions/workflows/ci.yml/badge.svg)](https://github.com/KromskoyCode/ZapretPanel/actions/workflows/ci.yml)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-0078D6)
![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4)

**Подберите профиль Zapret для Discord и YouTube.** Проверяйте четыре сервиса одним нажатием и переключайтесь между Zapret и Happ в одном окне.

**[Скачать ZapretPanel 2.1 Beta 11 для Windows x64](https://github.com/KromskoyCode/ZapretPanel/releases/download/v2.1.0-beta.11/ZapretPanel-v2.1.0-beta.11-Windows-x64.zip)** · [Проверить SHA-256](https://github.com/KromskoyCode/ZapretPanel/releases/download/v2.1.0-beta.11/SHA256SUMS.txt)

Windows 10 и 11 x64 · .NET Framework 4.8 · Бета-версия без цифровой подписи

[![Обзор за 17 секунд — автоподбор, проверка сервисов, Умная связь и проверка скорости](docs/screenshots/tour.gif)](#скриншоты)

*Beta 10 · 17 секунд · Данные для примера*

**Содержание:** [Как начать](#как-начать) · [Почему ZapretPanel](#почему-zapretpanel) · [Что нового](#что-нового) · [Скриншоты](#скриншоты) · [FAQ](#частые-вопросы) · [Участие](#участие) · [Благодарности](#благодарности)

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

**Beta 11 · Быстрее и легче.** Фоновые проверки расходуют меньше временной памяти. При повторном открытии AI DNS в памяти больше не накапливаются скрытые окна. [Подробнее о релизе](https://github.com/KromskoyCode/ZapretPanel/releases/tag/v2.1.0-beta.11).

**Состояние сети и проверка скорости.** Откройте **Состояние сети → Обзор** и нажмите **Проверить скорость**. Панель измерит скорость скачивания и отправки, задержку и её колебания. Один тест расходует около 11 МБ. Cloudflare видит IP подключения. Последние 10 результатов хранятся на компьютере. [Как работает проверка](docs/guide.md#проверка-скорости).

На вкладке **Подробно** собраны графики задержки и трафика. На главной переключатель «Вручную» и «Автоподбор» теперь учитывает цвет акцента в обеих темах.

**Умная связь.** Если Discord или YouTube перестанет отвечать, панель предложит сменить профиль или подберёт замену автоматически. Разовый сбой не прервёт сеанс.

На главной выберите **Автоподбор**, запустите **Zapret** и откройте **Умная связь**. Функция выключена по умолчанию. [Как работают проверки и возврат профиля](docs/guide.md#умная-связь).

<img src="docs/screenshots/smart-link.png" width="378" alt="Умная связь — выбор режима восстановления">

В Beta 7–9 запустите панель без прав администратора. В **Настройки → Обновления** включите автоматическую установку и учёт бета-версий, нажмите **Проверить** и перезапустите панель после установки. Для более ранних версий скачайте полный ZIP.

## Скриншоты

Нажмите на скриншот, чтобы рассмотреть детали. Показатели приведены для примера.

| Проверка сервисов | Светлая тема |
| --- | --- |
| ![Проверка сервисов](docs/screenshots/preview.png) | ![Светлая тема](docs/screenshots/light.png) |

| Состояние сети и проверка скорости | Задержка и трафик |
| --- | --- |
| ![Проверка скорости](docs/screenshots/speed.png) | ![Задержка и трафик](docs/screenshots/monitor.png) |

| Автозапуск с Windows | Оформление |
| --- | --- |
| ![Автозапуск с Windows](docs/screenshots/startup.png) | ![Оформление](docs/screenshots/preferences.png) |

Другие экраны: [История проверок профиля](docs/screenshots/profiles.png) · [AI DNS](docs/screenshots/ai.png) · [Игры](docs/screenshots/game.png) · [Диагностика](docs/screenshots/health.png) · [Сравнение профилей](docs/screenshots/ranking.png) · [Автоподбор](docs/screenshots/auto.png)

[Скачать интерактивное демо Beta 5](https://github.com/KromskoyCode/ZapretPanel/releases/download/v2.1.0-beta.5/ZapretPanel-v2.1.0-beta.5-demo.html). Откройте HTML в браузере и попробуйте поиск профилей и смену темы. Демо работает офлайн и не меняет настройки компьютера.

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
