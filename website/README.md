# Asteria website

Независимый статический сайт лаунчера. Он использует только HTML, CSS, JavaScript и PowerShell для подготовки выпуска; backend и сторонние JavaScript-пакеты не нужны. Функции и сведения на страницах сверены с `src/Asteria.App`, `src/Asteria.Core`, `installer/Asteria.iss` и существующими файлами сборок.

## Сборка со ссылками на GitHub

Для предпросмотра опубликованной версии выполни из корня проекта

```powershell
powershell -ExecutionPolicy Bypass -File .\website\Build-Website.ps1 -UsePublishedRelease
```

Скрипт пересоздаёт `website/dist`, копирует снимок данных GitHub Releases из `website/releases.json` и запускает проверки сайта. Локальные установщики не нужны. После правок исходников повтори сборку перед просмотром `dist`.

## Локальный запуск

Из корня репозитория выполни:

```powershell
powershell -ExecutionPolicy Bypass -File .\website\Serve-Website.ps1
```

Открой `http://127.0.0.1:8080/`. Скрипт обслуживает исходные файлы сайта, а после production-сборки автоматически переключится на папку `dist`.

## Сборка с локальными установщиками

```powershell
powershell -ExecutionPolicy Bypass -File .\website\Build-Website.ps1
```

Скрипт сверяет версии в `.csproj` и установочном скрипте и создаёт `dist/releases.json` по файлам в `artifacts`. В сборку попадут текущий EXE и доступные MSI, ZIP, мигратор и контрольные суммы. Исходный `website/releases.json` сохраняет ссылки на GitHub. В `dist` также попадают `robots.txt`, `sitemap.xml`, статические версии `en/` и `uk/` и социальные изображения. Загрузи **содержимое** `website/dist` на любой статический веб-хостинг. При выкладке новой версии повтори сборку и замени прежнее содержимое сайта.

После сборки проверь её скриптом:

```powershell
powershell -ExecutionPolicy Bypass -File .\website\Test-Website.ps1 -SiteRoot .\website\dist
```

Сборка ссылается на локальный `artifacts/installer/Asteria-Setup-<версия>-win-x64.exe`. Если файла текущей версии нет или версии проекта и установщика не совпадают, сборка завершится ошибкой.

## GitHub Pages

Сайт опубликован по адресу https://ldprojectteam.github.io/Asteria/. Публикацией управляет workflow `.github/workflows/pages.yml`: он берёт файлы из `website` (включая статические языковые каталоги `en/` и `uk/`), подставляет в `releases.json` ссылку на установщик из последнего GitHub Release и выкладывает результат на Pages. Новый релиз с файлом `Asteria-Setup-<версия>-win-x64.exe` запускает публикацию автоматически.

## SEO и языковые версии

- Русская версия находится в корне сайта, английская — в `en/`, украинская — в `uk/`.
- На каждой странице есть уникальные `title`, `description`, canonical, `hreflang`, Open Graph, Twitter Card и JSON-LD.
- `sitemap.xml` и `robots.txt` публикуются вместе с сайтом.
- `Test-Website.ps1` проверяет метаданные, canonical, JSON-LD, sitemap, robots.txt и локальные ссылки.
- Workflow подставляет теги верификации из repository variables `GOOGLE_SITE_VERIFICATION` и `BING_SITE_VERIFICATION`, если они заданы.
- После публикации workflow проверяет доступность URL и отправляет страницы в IndexNow.

Подробные шаги для Search Console, Bing Webmaster Tools и IndexNow: [docs/SEO.md](../docs/SEO.md).

## Данные и интерфейс

- В исходниках лежит снимок метаданных опубликованных сборок. Для его обновления сверь имена, размеры и ссылки файлов с GitHub Releases. Сценарий GitHub Pages обновляет сведения о последнем релизе в копии для публикации.
- Окно скачивания показывает файлы, указанные в манифесте. Если манифест недоступен, посетитель может перейти к релизам на GitHub. Установщик не подписан цифровым сертификатом.
- Скриншоты в галерее взяты из `docs/screenshots`. Переключать экраны можно кнопками, стрелками клавиатуры и свайпом. Увеличенный просмотр закрывается клавишей Escape.
- Поиск в разделе помощи работает по вопросам и ответам на выбранном языке. Страницы статические, в `locales.js` находятся переводы строк, которые создаёт JavaScript.
- Кнопка паузы в правой части пейзажа останавливает анимацию фона. Выбор сохраняется в браузере для всех языков. При системной настройке сокращения движения эффекты отключаются.

## Фоновая иллюстрация

Изображение `assets/horizon.webp` создано встроенным инструментом imagegen и сохранено в WebP.

<details>
<summary>Промпт для иллюстрации</summary>

A premium cinematic sci-fi adventure game key art environment as a full-bleed panoramic website background. Very wide landscape 2.2:1 composition, high detail matte painting, rich painterly texture. Enormous sense of scale. A starry deep ink navy almost black sky, a few fine diagonal shooting stars. In the upper RIGHT quadrant at 80% across and 32% down a single enormous shadowed rocky planet with a delicate brilliant warm peach-lit crescent rim and faint texture on the dark globe, diameter about 29% of image height. Wisps of luminous coral red, burnt orange and dusty pink clouds lit by the last sunset sweep up the sides, revealing layers of jagged distant mountains fading into warm red mist along the lower half. Almost black silhouetted craggy rocky cliffs frame the bottom corners. On the far LEFT at 13% of image width a single tiny heroic solitary explorer seen from behind in a windblown crimson cape stands on a high dark rock promontory looking across the valley, tiny figure only 10% of image height, feet at 62% of image height, outlined against the brighter red sky. Moody, elegant, high contrast, beautifully art directed. The middle 44% of the frame must be quiet dark uncluttered negative space of midnight navy sky fading to muted plum until the low horizon at 65% height, for white lettering to be added later. Top edge nearly black, bottom edge nearly black. No typography or words, no logos, no graphics, no interface, no border, no watermark.

</details>

## Атрибуция

Визуальная редактура выполнена с использованием подхода Unslop by Damir Sokolovsky, лицензия CC BY 4.0: https://x.com/heydamir
