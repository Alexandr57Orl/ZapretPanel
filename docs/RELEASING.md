# Выпуск релиза

Чек-лист для публикации новой версии ZapretPanel на GitHub. Он помогает не забыть ассеты, контрольные суммы и описание.

## 1. Подготовка версии

- Укажите версию в `ZapretPanel-src/BuildInfo.cs`. Автообновление сверяет `AssemblyInformationalVersion` с тегом: у тега `v2.1.0-beta.4` в EXE должна быть версия `v2.1.0-beta.4`.
- В обоих README обновите значок release, ссылку на тег, ZIP и SHA-256. В адресе значка Shields.io дефис внутри версии удваивается. После публикации проверьте версию на самом значке на странице GitHub.
- Обновите верхний раздел `CHANGELOG.md`: что нового, установка, ограничения.
- Для бета-версии используйте тег вида `v2.1.0-beta.4` и отметьте релиз как **Pre-release** на GitHub. Обычный релиз — тег `v2.1.0`.
- Если менялись компоненты, профили или списки, обновите `ZapretPanel-src/components.sha256` и проверьте происхождение файлов.

## 2. Сборка и проверка

В корне полного комплекта:

```powershell
.\ZapretPanel-src\build.cmd
.\ZapretPanel-src\build.cmd test
.\ZapretPanel-src\CheckPanel.exe --test (Get-Location).Path
.\ZapretPanel-src\CheckPanel.exe --smoke (Get-Location).Path
.\utils\ZapretTests\tests\Smoke.ps1
.\ZapretPanel-src\lint.ps1
```

Проверьте, что в комплект входят актуальные `ZapretPanel.exe`, `utils\TelegramPanel.exe`, ядра, списки и профили.

## 3. Архив и SHA-256

- Имя архива: `ZapretPanel-<tag>-Windows-x64.zip`, например `ZapretPanel-v2.1.0-beta.4-Windows-x64.zip`.
- Внутри архива должна быть одна корневая папка `ZapretPanel/`, в которой лежат `ZapretPanel.exe`, `bin/`, `lists/`, `utils/`, `zapret2/` и остальные файлы комплекта.
- Обязательные файлы для автообновления и проверки: `ZapretPanel/ZapretPanel.exe`, `ZapretPanel/bin/winws.exe`, `ZapretPanel/bin/WinDivert64.sys`, `ZapretPanel/zapret2/bin/winws2.exe`, `ZapretPanel/zapret2/bin/WinDivert64.sys`, `ZapretPanel/utils/TelegramPanel.exe`.
- Посчитайте SHA-256 архива и запишите в `SHA256SUMS.txt` в формате:

```text
<hash>  ZapretPanel-<tag>-Windows-x64.zip
```

Пример команды:

```powershell
(Get-FileHash .\ZapretPanel-v2.1.0-beta.4-Windows-x64.zip -Algorithm SHA256).Hash.ToLower() + '  ZapretPanel-v2.1.0-beta.4-Windows-x64.zip' | Set-Content .\SHA256SUMS.txt -Encoding ascii
```

## 4. Публикация на GitHub

1. Создайте релиз с нужным тегом.
2. Для бета-версии включите **Set as a pre-release**.
3. Прикрепите ZIP и `SHA256SUMS.txt`. Имена должны точно совпадать с ожидаемыми: автообновление ищет `ZapretPanel-<tag>-Windows-x64.zip` и сверяет SHA-256 с digest ассета на GitHub.
4. Вставьте описание релиза из `CHANGELOG.md` и добавьте ссылку на контрольную сумму.
5. После публикации workflow `.github/workflows/verify-release.yml` проверит наличие ассетов, совпадение SHA-256 и обязательные файлы внутри ZIP. Если проверка не прошла, исправьте ассеты до анонса релиза.

## Шаблон описания релиза

```markdown
## Что нового

- ...

## Установка

Скачайте **ZapretPanel-<tag>-Windows-x64.zip**, сверьте SHA-256 с **SHA256SUMS.txt**, распакуйте архив целиком в новую папку и запустите **ZapretPanel.exe**.

Windows 10 и 11 x64, .NET Framework 4.8. Предварительная сборка без цифровой подписи.

## Контрольная сумма

SHA-256: `<hash>`
```

## Что учитывать

- Если состав компонентов не изменился, автообновление может заменить только `ZapretPanel.exe`. Если `components.sha256` изменился, пользователю нужен полный ZIP.
- Не переименовывайте ассеты после публикации: старые версии панели ищут ассет по точному имени.
- Автоматическая сборка полного ZIP в GitHub Actions пока не выполняется: сторонние бинарные компоненты не хранятся в публичном репозитории. Workflow проверяет уже опубликованный релиз.
- Пакеты `winget` и `Scoop` стоит добавлять после стабильного релиза, когда будет понятна схема версий и обновлений.
