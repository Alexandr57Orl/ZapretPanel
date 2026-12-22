# Продвижение ZapretPanel

Памятка для владельца репозитория: что заполнить в GitHub и где рассказать о проекте. Не все пункты можно сделать файлами в репозитории — часть настроек меняется в веб-интерфейсе GitHub.

## 1. Оформление репозитория на GitHub

Откройте репозиторий → блок **About** → шестерёнка.

**Description:**

```text
Панель управления Zapret для Windows: автоподбор профилей, проверка Discord и YouTube, переключение Zapret и Happ.
```

**Website:** выберите один вариант — свежий релиз `https://github.com/Alexandr57Orl/ZapretPanel/releases/latest` или руководство `https://github.com/Alexandr57Orl/ZapretPanel/blob/main/docs/guide.md`.

**Topics (скопировать списком в поле Topics):**

```text
zapret
zapret-panel
zapret-discord-youtube
flowseal
dpi-bypass
deep-packet-inspection
censorship-circumvention
discord
youtube
telegram
bypass
windows
windows-10
windows-11
wpf
csharp
dotnet
net-framework-4-8
winws
zapret2
```

То же через GitHub CLI:

```powershell
gh repo edit Alexandr57Orl/ZapretPanel `
  --description "Панель управления Zapret для Windows: автоподбор профилей, проверка Discord и YouTube, переключение Zapret и Happ." `
  --homepage "https://github.com/Alexandr57Orl/ZapretPanel/releases/latest" `
  --add-topic zapret,zapret-panel,zapret-discord-youtube,flowseal,dpi-bypass,deep-packet-inspection,censorship-circumvention,discord,youtube,telegram,bypass,windows,windows-10,windows-11,wpf,csharp,dotnet,net-framework-4-8,winws,zapret2
```

Проверьте, что в разделе **Releases** у беты стоит отметка Pre-release, а у стабильных версий — нет. Заполните описание у каждого релиза по шаблону из [RELEASING.md](RELEASING.md).

## 2. Закреплённые Issues для активности

Создайте два Issue и закрепите их вверху списка Issues (Pin issue):

1. **«Дорожная карта ZapretPanel»** — ссылка на [ROADMAP.md](../ROADMAP.md), краткий список планов, метка `roadmap` или `enhancement`.
2. **«Нужна помощь сообщества / help wanted»** — задачи, где нужны тесты на разных сетях и Windows, профили, переводы, проверка обновлений. Метка `help wanted`.

Реагируйте на новые Issue и PR в течение нескольких дней. Закрывайте решённые вопросы и переносите идеи в ROADMAP.

## 3. Что уже есть в репозитории

- `README.md` и `README.en.md` с бейджами, преимуществами, скриншотами и FAQ.
- Шаблоны Issue и PR в `.github/`.
- `CONTRIBUTING.md`, `SECURITY.md`, `ROADMAP.md`, `docs/RELEASING.md`.
- CI workflow `.github/workflows/ci.yml`: сборка и проверка стиля на каждый push/PR.
- Workflow `.github/workflows/verify-release.yml`: проверка ассетов, SHA-256 и состава ZIP после публикации релиза.

## 4. Демо-GIF

Сейчас в README только статичные скриншоты. Короткое демо сильно повышает конверсию в скачивание.

Что записать (10–15 секунд):

1. Главная с выбранным профилем.
2. Переключение на «Автоподбор» и запуск Zapret.
3. Нажатие «Проверить» с ответами сервисов.
4. Сворачивание меню или смена темы.
5. Конечный кадр с логотипом и ссылкой на Releases.

Инструменты: ScreenToGif, ShareX или OBS + конвертация в GIF. Сохраните файл как `docs/screenshots/demo.gif` и вставьте в начало `README.md`:

```markdown
![Демо ZapretPanel](docs/screenshots/demo.gif)
```

Не записывайте на видео реальные IP-адреса, имена Wi-Fi и пути с личным именем пользователя.

## 5. Внешние площадки

### Habr / VC.ru

Формат статьи: «Как перестать перебирать профили Zapret» — боль, скриншоты, короткая инструкция, честный рассказ об ограничениях, ссылка на GitHub. В конце — призыв ставить звезду и присылать отзывы в Issues.

План статьи:

- Проблема: много BAT-профилей, непонятно, какой работает.
- Решение: автоподбор, проверка сервисов, история сравнений.
- Как пользоваться: 3 шага.
- Безопасность: сборка без подписи, SHA-256, исходники.
- Планы и ссылка на ROADMAP.

### Telegram и профильные чаты

Короткий пост с одним скриншотом или GIF, ссылкой на релиз и GitHub. Учитывайте правила конкретного чата: не спамьте в несколько чатов одним сообщением и не публикуйте ссылки там, где они запрещены.

Пример:

```text
Сделал ZapretPanel для Windows — окно, которое проверяет профили Zapret, подбирает рабочую сеть и переключает Zapret/Happ.

Автоподбор, проверка Discord/YouTube, история сравнений, тёмная и светлая темы. Бета, сборка без подписи, SHA-256 в релизе.

Репозиторий: https://github.com/Alexandr57Orl/ZapretPanel
```

### 4PDA, Reddit и тематические подборки

- На 4PDA создайте тему с описанием, скриншотами, требованиями и FAQ про SmartScreen.
- В Reddit (r/ru, профильные сабреддиты) пишите по-английски или по-русски в зависимости от сообщества, без навязчивых повторов.
- Добавьте проект в awesome-списки по обходу блокировок и Windows-утилитам через pull request.
- Выпустите короткое видео на YouTube Shorts / TikTok с демонстрацией автоподбора.

## 6. Регулярность

- Небольшие релизы и понятный CHANGELOG лучше одного большого обновления раз в год.
- Отвечайте на Issues и принимайте посильные PR — активность влияет на доверие и видимость в поиске GitHub.
- После каждого релиза проверяйте, что workflow проверки релиза зелёный, а ссылки в README ведут на актуальные файлы.
