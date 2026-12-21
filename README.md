# ZapretPanel 2.1 Beta 2

Панель для Windows 10 и 11 x64 · .NET Framework 4.8

**[Скачать для Windows x64](https://github.com/Alexandr57Orl/ZapretPanel/releases/download/v2.1.0-beta.2/ZapretPanel-v2.1.0-beta.2-Windows-x64.zip)** · [SHA-256](https://github.com/Alexandr57Orl/ZapretPanel/releases/download/v2.1.0-beta.2/SHA256SUMS.txt) · [Релиз](https://github.com/Alexandr57Orl/ZapretPanel/releases/tag/v2.1.0-beta.2) · [Инструкция](ZapretPanel-src/README.txt)

ZapretPanel помогает выбрать профиль для текущей сети, проверить доступность сервисов и переключиться между Zapret и Happ. В панели также есть AI DNS, управление локальным прокси для Telegram Desktop, мониторинг сети и игровые замеры.

| Ручной выбор | Автоподбор при запуске |
|:---:|:---:|
| [![Главная с выбранным профилем и рекомендацией для сети](docs/screenshots/preview.png)](docs/screenshots/preview.png) | [![Подсказка с пятью профилями и причинами выбора](docs/screenshots/auto.png)](docs/screenshots/auto.png) |
| **Профили и возврат предыдущего выбора** | **Сравнение профилей за 48 часов** |
| [![Список профилей с избранным](docs/screenshots/profiles.png)](docs/screenshots/profiles.png) | [![Рейтинг и режимы сравнения](docs/screenshots/ranking.png)](docs/screenshots/ranking.png) |

Нажмите на снимок, чтобы увеличить. Результаты проверок на снимках приведены для примера.

## Первый запуск и обновление

1. Закройте предыдущую версию через «Выход» в трее. Скачайте ZIP для Windows x64 и распакуйте его целиком в новую папку с правом записи. Архивы GitHub **Source code** содержат только исходники.
2. Сборка без цифровой подписи. Для сверки с SHA-256 выполните в папке загрузки `Get-FileHash .\ZapretPanel-v2.1.0-beta.2-Windows-x64.zip` и сравните результат с [контрольной суммой](https://github.com/Alexandr57Orl/ZapretPanel/releases/download/v2.1.0-beta.2/SHA256SUMS.txt).
3. Запустите **ZapretPanel.exe**. На главной выберите **Вручную** или **Автоподбор** и нажмите **Zapret**. Если Windows запросит повышение прав, подтвердите перезапуск и повторите действие.

## Как выбрать профиль

В ручном режиме нажмите **Изменить**. Панель запомнит выбранный профиль сразу и применит его при следующем запуске Zapret. Рекомендация для текущей сети показана рядом.

При автоподборе откройте **Как выбираем?**. Подсказка покажет до пяти профилей в порядке проверки. В начале списка будет лидер этой сети за последние 48 часов, затем ручной профиль, остальные лидеры, избранное и другие профили по порядку. Без подходящей истории первым будет ручной профиль.

Панель остановится на первом профиле, с которым ответят и Discord, и YouTube. Проверка отправляет прямые HTTPS-запросы без системного прокси. Она не проверяет голосовую связь или воспроизведение видео. При активном Happ автоподбор недоступен. При отключении VPN трафик может идти напрямую.

Для самостоятельного сравнения откройте **Профили → Сравнить профили**. Доступны быстрый тест, полный тест и повторная проверка успешных профилей.

## Два ядра

По умолчанию используется zapret2 1.0.7 с 24 профилями. Для перехода на zapret с 22 профилями остановите Zapret и откройте **Настройки → Ядро Zapret → Применить**. Выбор профиля и история сравнений хранятся отдельно для каждого ядра.

[Настройки](docs/screenshots/preferences.png) · [AI DNS](docs/screenshots/ai.png) · [Мониторинг](docs/screenshots/monitor.png) · [Игры](docs/screenshots/game.png) · [Диагностика](docs/screenshots/health.png)

## Сборка и тестирование

Распакуйте полный комплект релиза. Если используете код из Git, замените в комплекте папку `ZapretPanel-src` исходниками той же версии. В PowerShell из корня комплекта выполните

```powershell
.\ZapretPanel-src\build.cmd
.\ZapretPanel-src\build.cmd test
.\ZapretPanel-src\CheckPanel.exe --test (Get-Location).Path
.\ZapretPanel-src\CheckPanel.exe --smoke (Get-Location).Path
.\utils\ZapretTests\tests\Smoke.ps1
```

Основная сборка создаёт `ZapretPanel.exe` в корне комплекта. Подробности о проверке компонентов есть в [инструкции](ZapretPanel-src/README.txt).

[История изменений](CHANGELOG.md)

## Благодарность

- [Flowseal 2.0.0](https://github.com/Flowseal/zapret-discord-youtube/releases/tag/2.0.0) и [1.10.4](https://github.com/Flowseal/zapret-discord-youtube/releases/tag/1.10.4) — основа комплекта, профили и списки.
- bol-van — ядра [zapret2](https://github.com/bol-van/zapret2) и [zapret](https://github.com/bol-van/zapret).
- [Flowseal/TgWsProxy](https://github.com/Flowseal/tg-ws-proxy/releases/tag/v1.12.0) — прокси для Telegram.
- [slow-ball/zapret-macos](https://github.com/slow-ball/zapret-macos) — идея выбора DNS для нейросетей.
