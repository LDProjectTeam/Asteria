(() => {
  const dictionary = {
    "Остановить анимацию фона": ["Pause background animation","Зупинити анімацію тла"],
    "Включить анимацию фона": ["Play background animation","Увімкнути анімацію тла"],
    "Не указана в проекте": ["Not specified in the project","Не вказана в проєкті"],
    "Установщик не подписан цифровым сертификатом. Windows может показать предупреждение об издателе.": ["The installer is not digitally signed. Windows may show a publisher warning.","Інсталятор не підписаний цифровим сертифікатом. Windows може показати попередження про видавця."],
    "Скачать Asteria": ["Download Asteria","Завантажити Asteria"],
    "Не удалось загрузить список сборок. Проверь подключение и обнови страницу.": ["Could not load the release list. Check your connection and refresh the page.","Не вдалося завантажити список збірок. Перевір підключення та онови сторінку."],
    "Не удалось загрузить сведения о файле. Попробуй обновить страницу.": ["Could not load file information. Try refreshing the page.","Не вдалося завантажити інформацію про файл. Спробуй оновити сторінку."],
    "Путь скопирован": ["Path copied","Шлях скопійовано"],
    "Скопируй путь вручную: %APPDATA%\\Asteria": ["Copy the path manually: %APPDATA%\\Asteria","Скопіюй шлях вручну: %APPDATA%\\Asteria"],
    "Выберите вариант загрузки": ["Choose a download option","Виберіть варіант завантаження"],
    "Установщик (EXE)": ["Installer (EXE)","Інсталятор (EXE)"],
    "Обычная установка в профиль пользователя": ["Standard per-user installation","Звичайне встановлення в профіль користувача"],
    "Рекомендуется": ["Recommended","Рекомендовано"],
    "MSI-пакет": ["MSI package","MSI-пакет"],
    "Установка через Windows Installer": ["Install via Windows Installer","Встановлення через Windows Installer"],
    "Портативная версия (ZIP)": ["Portable build (ZIP)","Портативна збірка (ZIP)"],
    "Распаковать и запустить Asteria.exe": ["Extract and run Asteria.exe","Розпакувати та запустити Asteria.exe"],
    "Мигратор профиля": ["Profile migration","Перенесення профілю"],
    "Перенос профиля и библиотеки": ["Migrate profile and library","Перенесення профілю та бібліотеки"],
    "Контрольные суммы SHA-256": ["SHA-256 checksums","Контрольні суми SHA-256"],
    "Для Windows 10 build 18362+ и Windows 11 · x64": ["For Windows 10 build 18362+ and Windows 11 · x64","Для Windows 10 build 18362+ і Windows 11 · x64"],
    "Закрыть": ["Close","Закрити"],
    "Загрузка вариантов…": ["Loading download options…","Завантаження варіантів…"],
    "Не удалось загрузить список файлов. Откройте страницу релизов.": ["Could not load the file list. Open the releases page.","Не вдалося завантажити список файлів. Відкрийте сторінку релізів."],
    "Открыть релизы на GitHub": ["Open releases on GitHub","Відкрити релізи на GitHub"],
    "Всего сборок": ["Total builds","Усього збірок"]
  };
  const params = new URLSearchParams(location.search);
  const pathLang = /(?:^|\/)en(?:\/|$)/.test(location.pathname)
    ? 'en'
    : /(?:^|\/)(?:uk|ua)(?:\/|$)/.test(location.pathname)
      ? 'ua'
      : null;
  const requested = params.get('lang');

  // Keep old ?lang= links working by sending visitors to the static language page.
  if (!pathLang && (requested === 'en' || requested === 'ua' || requested === 'uk')) {
    const page = location.pathname.split('/').pop() || '';
    const directory = requested === 'en' ? 'en/' : 'uk/';
    const target = `${directory}${page === '' || page === 'index.html' ? '' : page}${location.hash}`;
    location.replace(new URL(target, location.href).href);
    return;
  }

  const lang = pathLang || (requested === 'en' ? 'en' : requested === 'ua' || requested === 'uk' ? 'ua' : 'ru');
  const index = lang === 'en' ? 0 : lang === 'ua' ? 1 : -1;
  const translate = (text) => index < 0 ? text : (dictionary[text.trim()]?.[index] ?? text);

  // Static RU, EN and UK pages already contain their own localized content and metadata.
  // This dictionary is used only for strings created at runtime by script.js.
  window.AsteriaLocale = { lang, translate };
})();
