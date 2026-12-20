(() => {
  const locale = window.AsteriaLocale || { lang: 'ru', translate: (value) => value };
  const t = locale.translate;
  const intlLocale = locale.lang === 'en' ? 'en-US' : locale.lang === 'ua' ? 'uk-UA' : 'ru-RU';
  const menuButton = document.querySelector('.menu-toggle');
  const navigation = document.querySelector('.main-nav');
  const siteBase = new URL(document.documentElement.dataset.siteBase || './', location.href);
  let releaseData = null;
  let loadingReleases = true;
  let downloadDialog = null;
  let downloadReturnFocus = null;

  // Keep the page stationary when a dialog hides a non-overlay scrollbar.
  if (innerWidth > document.documentElement.clientWidth) document.documentElement.style.scrollbarGutter = 'stable';

  if (menuButton && navigation) {
    const closeMenu = () => {
      navigation.classList.remove('open');
      menuButton.setAttribute('aria-expanded', 'false');
    };

    const dismissMenu = (event) => {
      if (!navigation.contains(event.target) && !menuButton.contains(event.target)) closeMenu();
    };
    document.addEventListener('click', dismissMenu);
    document.addEventListener('focusin', dismissMenu);
    menuButton.addEventListener('click', () => {
      const isOpen = navigation.classList.toggle('open');
      menuButton.setAttribute('aria-expanded', String(isOpen));
    });
    navigation.querySelectorAll('a').forEach((link) => link.addEventListener('click', closeMenu));
    document.addEventListener('keydown', (event) => {
      if (event.key === 'Escape' && navigation.classList.contains('open')) {
        closeMenu();
        menuButton.focus();
      }
    });
  }

  document.querySelectorAll('.language-control').forEach((picker) => {
    const trigger = picker.querySelector('[data-language-trigger]');
    const menu = picker.querySelector('.language-menu');
    const options = [...picker.querySelectorAll('[data-language-option]')];
    const currentLabel = picker.querySelector('[data-language-current]');
    if (!trigger || !menu || options.length === 0) return;

    const chooseLabel = locale.lang === 'en' ? 'Choose language' : locale.lang === 'ua' ? 'Вибрати мову' : 'Выбрать язык';
    const getSelected = () => {
      const checked = options.find((option) => option.getAttribute('aria-checked') === 'true');
      if (checked) return checked.dataset.languageOption;
      return document.documentElement.lang === 'en' ? 'en' : document.documentElement.lang === 'uk' ? 'ua' : 'ru';
    };
    const syncSelection = () => {
      const selected = getSelected();
      const selectedOption = options.find((option) => option.dataset.languageOption === selected);
      if (currentLabel) currentLabel.textContent = selected === 'ua' ? 'UA' : selected.toUpperCase();
      trigger.setAttribute('aria-label', `${chooseLabel}: ${selectedOption?.querySelector('span')?.textContent || selected.toUpperCase()} (${selected === 'ua' ? 'UA' : selected.toUpperCase()})`);
      options.forEach((option) => option.setAttribute('aria-checked', String(option.dataset.languageOption === selected)));
    };
    const closeMenu = (restoreFocus = false) => {
      menu.hidden = true;
      trigger.setAttribute('aria-expanded', 'false');
      if (restoreFocus) trigger.focus();
    };
    const openMenu = () => {
      menu.hidden = false;
      trigger.setAttribute('aria-expanded', 'true');
      options.find((option) => option.dataset.languageOption === getSelected())?.focus();
    };

    picker.addEventListener('focusout', (event) => {
      if (!picker.contains(event.relatedTarget)) closeMenu();
    });
    syncSelection();
    trigger.addEventListener('click', () => {
      if (menu.hidden) openMenu();
      else closeMenu();
    });
    options.forEach((option) => option.addEventListener('click', (event) => {
      if (option.getAttribute('aria-checked') === 'true') event.preventDefault();
      closeMenu();
    }));
    menu.addEventListener('keydown', (event) => {
      const currentIndex = options.indexOf(document.activeElement);
      let nextIndex = currentIndex;
      if (event.key === 'ArrowDown') nextIndex = (currentIndex + 1) % options.length;
      else if (event.key === 'ArrowUp') nextIndex = (currentIndex - 1 + options.length) % options.length;
      else if (event.key === 'Home') nextIndex = 0;
      else if (event.key === 'End') nextIndex = options.length - 1;
      else if (event.key === 'Escape') {
        event.preventDefault();
        closeMenu(true);
        return;
      } else return;
      event.preventDefault();
      options[nextIndex].focus();
    });
    document.addEventListener('click', (event) => {
      if (!picker.contains(event.target)) closeMenu();
    });
  });

  const downloadIcons = {
    installer: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3v11m0 0 4-4m-4 4-4-4M5 20h14"/></svg>',
    msi: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 7.5 12 3l8 4.5v9L12 21l-8-4.5v-9Z"/><path d="m4 7.5 8 4.5 8-4.5M12 12v9"/></svg>',
    portable: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M7 3h10v18H7z"/><path d="M12 3v4M12 10v3M12 16v2"/></svg>',
    migrator: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 7h13m0 0-3-3m3 3-3 3M20 17H7m0 0 3-3m-3 3 3 3"/></svg>',
    arrow: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 5v14m0 0 6-6m-6 6-6-6"/></svg>'
  };

  const safeDownloadUrl = (value) => {
    if (!value) return null;
    try {
      const resolved = new URL(value, siteBase);
      return resolved.protocol === 'http:' || resolved.protocol === 'https:' ? resolved.href : null;
    } catch {
      return null;
    }
  };

  const getDownloads = (current) => {
    const downloads = { ...current.downloads };
    if (!downloads.installer && current.installer && current.filename && current.installer.endsWith('.exe')) {
      downloads.installer = { url: current.installer, filename: current.filename, sizeBytes: current.sizeBytes };
    }
    return downloads;
  };

  const ensureDownloadDialog = () => {
    if (downloadDialog) return downloadDialog;

    const root = document.createElement('div');
    root.className = 'download-dialog';
    root.hidden = true;
    root.innerHTML = `
      <div class="download-dialog-backdrop" data-download-dismiss></div>
      <section class="download-dialog-panel" role="dialog" aria-modal="true" aria-labelledby="download-dialog-title" tabindex="-1">
        <header class="download-dialog-head">
          <div><p class="eyebrow" data-download-eyebrow></p><h2 id="download-dialog-title"></h2></div>
          <button class="download-dialog-close" type="button" data-download-dismiss aria-label="">
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 6l12 12M18 6 6 18"/></svg>
          </button>
        </header>
        <p class="download-dialog-lede" data-download-lede></p>
        <div class="download-options" aria-live="polite" data-download-options></div>
        <p class="download-dialog-footnote" data-download-footnote></p>
        <a class="download-checksum" data-download-checksum hidden></a>
      </section>`;
    document.body.append(root);

    const panel = root.querySelector('.download-dialog-panel');
    const closeButton = root.querySelector('.download-dialog-close');
    closeButton.setAttribute('aria-label', t('Закрыть'));
    root.querySelector('[data-download-eyebrow]').textContent = t('Выберите вариант загрузки');
    root.querySelector('[data-download-lede]').textContent = t('Установщик не подписан цифровым сертификатом. Windows может показать предупреждение об издателе.');
    root.querySelector('[data-download-footnote]').textContent = t('Для Windows 10 build 18362+ и Windows 11 · x64');

    root.addEventListener('click', (event) => {
      if (event.target instanceof Element && event.target.closest('[data-download-dismiss]'))
        closeDownloadDialog();
    });

    document.addEventListener('keydown', (event) => {
      if (root.hidden) return;
      if (event.key === 'Escape') {
        event.preventDefault();
        closeDownloadDialog();
        return;
      }
      if (event.key !== 'Tab') return;
      const focusable = [...panel.querySelectorAll('a[href], button:not([disabled])')]
        .filter((element) => !element.hidden && element.getClientRects().length > 0);
      if (focusable.length === 0) return;
      const first = focusable[0];
      const last = focusable[focusable.length - 1];
      if (document.activeElement === panel) {
        event.preventDefault();
        (event.shiftKey ? last : first).focus();
      } else if (event.shiftKey && document.activeElement === first) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault();
        first.focus();
      }
    });

    downloadDialog = {
      root,
      panel,
      title: root.querySelector('#download-dialog-title'),
      options: root.querySelector('[data-download-options]'),
      checksum: root.querySelector('[data-download-checksum]')
    };
    return downloadDialog;
  };

  const renderDownloadOptions = () => {
    const dialog = ensureDownloadDialog();
    dialog.title.textContent = [t('Скачать Asteria'), releaseData?.current.version].filter(Boolean).join(' ');
    dialog.options.replaceChildren();
    dialog.checksum.hidden = true;

    if (!releaseData) {
      const message = document.createElement('p');
      if (loadingReleases) {
        message.className = 'download-options-loading';
        message.textContent = t('Загрузка вариантов…');
      } else {
        message.className = 'download-options-error';
        message.append(`${t('Не удалось загрузить список файлов. Откройте страницу релизов.')} `);
        const fallback = document.createElement('a');
        fallback.href = 'https://github.com/LDProjectTeam/Asteria/releases/latest';
        fallback.target = '_blank';
        fallback.rel = 'noopener';
        fallback.textContent = t('Открыть релизы на GitHub');
        message.append(fallback);
      }
      dialog.options.append(message);
      return;
    }

    const downloads = getDownloads(releaseData.current);
    const specs = [
      { key: 'installer', title: 'Установщик (EXE)', note: 'Обычная установка в профиль пользователя', badge: 'Рекомендуется' },
      { key: 'msi', title: 'MSI-пакет', note: 'Установка через Windows Installer' },
      { key: 'portable', title: 'Портативная версия (ZIP)', note: 'Распаковать и запустить Asteria.exe' },
      { key: 'migrator', title: 'Мигратор профиля', note: 'Перенос профиля и библиотеки' }
    ];

    specs.forEach((spec) => {
      const item = downloads[spec.key];
      const url = safeDownloadUrl(item?.url);
      if (!url) return;

      const link = document.createElement('a');
      link.className = `download-option${spec.key === 'installer' ? ' is-primary' : ''}`;
      link.href = url;
      if (item.filename) link.setAttribute('download', item.filename);

      const icon = document.createElement('span');
      icon.className = 'download-option-icon';
      icon.innerHTML = downloadIcons[spec.key];

      const body = document.createElement('span');
      body.className = 'download-option-body';

      const title = document.createElement('span');
      title.className = 'download-option-title';
      title.append(document.createTextNode(t(spec.title)));
      if (spec.badge) {
        const badge = document.createElement('span');
        badge.className = 'download-option-badge';
        badge.textContent = t(spec.badge);
        title.append(badge);
      }

      const note = document.createElement('span');
      note.className = 'download-option-note';
      note.textContent = t(spec.note);

      const file = document.createElement('span');
      file.className = 'download-option-file';
      file.textContent = item.filename || '';

      body.append(title, note, file);

      const size = document.createElement('span');
      size.className = 'download-option-size';
      size.textContent = formatSize(item.sizeBytes);

      const arrow = document.createElement('span');
      arrow.className = 'download-option-arrow';
      arrow.innerHTML = downloadIcons.arrow;

      link.append(icon, body, size, arrow);
      link.addEventListener('click', () => window.setTimeout(closeDownloadDialog, 40));
      dialog.options.append(link);
    });

    const checksumUrl = safeDownloadUrl(downloads.checksums?.url);
    if (checksumUrl) {
      dialog.checksum.href = checksumUrl;
      dialog.checksum.textContent = `${t('Контрольные суммы SHA-256')} · ${downloads.checksums.filename || 'SHA256SUMS.txt'}`;
      dialog.checksum.hidden = false;
    }
  };

  const openDownloadDialog = (trigger) => {
    const dialog = ensureDownloadDialog();
    downloadReturnFocus = trigger || document.activeElement;
    renderDownloadOptions();
    dialog.root.hidden = false;
    document.body.classList.add('download-dialog-open');
    window.requestAnimationFrame(() => dialog.panel.focus());
  };

  const closeDownloadDialog = () => {
    if (!downloadDialog || downloadDialog.root.hidden) return;
    downloadDialog.root.hidden = true;
    document.body.classList.remove('download-dialog-open');
    if (downloadReturnFocus && typeof downloadReturnFocus.focus === 'function')
      downloadReturnFocus.focus();
  };

  const wireDownloadTriggers = () => {
    document.querySelectorAll('[data-download], [data-installer]').forEach((trigger) => {
      trigger.addEventListener('click', (event) => {
        if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey)
          return;
        event.preventDefault();
        openDownloadDialog(trigger);
      });
    });
  };

  const formatSize = (bytes) => {
    const value = Number(bytes);
    return Number.isFinite(value) && value > 0 ? `${(value / (1024 * 1024)).toFixed(1)} MiB` : '';
  };

  const formatFileTime = (value) => {
    const date = new Date(value);
    if (Number.isNaN(date.getTime())) return '—';
    const formatted = new Intl.DateTimeFormat(intlLocale, {
      day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', timeZone: 'UTC'
    }).format(date);
    return `${formatted} UTC`;
  };

  const loadReleaseData = async () => {
    const controller = new AbortController();
    const timeout = window.setTimeout(() => controller.abort(), 10000);
    try {
      const response = await fetch(new URL('releases.json', siteBase), { cache: 'no-cache', signal: controller.signal });
      if (!response.ok) throw new Error('Release data unavailable');
      return await response.json();
    } finally {
      window.clearTimeout(timeout);
    }
  };

  loadReleaseData().then((data) => {
    const current = data?.current;
    if (!current?.version) throw new Error('Missing release version');
    const downloads = getDownloads(current);
    const formats = { installer: 'EXE', msi: 'MSI', portable: 'Portable ZIP', migrator: t('Мигратор профиля') };
    const available = Object.keys(formats).filter((key) => safeDownloadUrl(downloads[key]?.url));
    if (!available.length) throw new Error('No release files');
    releaseData = data;
    document.querySelectorAll('[data-version]').forEach((element) => {
      element.textContent = current.version;
    });
    const hint = document.querySelector('.download-options-hint');
    if (hint) {
      hint.textContent = available.map((key) => formats[key]).join(' · ');
      hint.hidden = false;
    }
    const installerUrl = safeDownloadUrl(downloads.installer?.url);
    if (installerUrl) {
      document.querySelectorAll('[data-download], [data-installer]').forEach((link) => {
        link.href = installerUrl;
      });
    }

    document.querySelectorAll('[data-size]').forEach((element) => {
      element.textContent = formatSize(current.sizeBytes);
    });
    document.querySelectorAll('[data-file-date]').forEach((element) => {
      element.textContent = formatFileTime(current.fileModifiedUtc);
    });
    document.querySelectorAll('[data-release-date]').forEach((element) => {
      element.textContent = current.releaseDate ? formatFileTime(current.releaseDate) : t('Не указана в проекте');
    });
    document.querySelectorAll('[data-filename]').forEach((element) => {
      element.textContent = current.filename;
    });

    const history = document.querySelector('[data-history]');
    if (!history) return;
    history.replaceChildren();

    (data.history || []).forEach((entry) => {
      const row = document.createElement('tr');
      row.className = entry.version === current.version ? 'history-row current' : 'history-row';

      const versionCell = document.createElement('td');
      const version = document.createElement('strong');
      version.textContent = entry.version;
      const releaseUrl = safeDownloadUrl(entry.releaseUrl);
      if (releaseUrl) {
        const link = document.createElement('a');
        link.href = releaseUrl;
        link.append(version);
        versionCell.append(link);
      } else {
        versionCell.append(version);
      }
      const filenameCell = document.createElement('td');
      filenameCell.textContent = entry.filename;
      const fileTimeCell = document.createElement('td');
      fileTimeCell.textContent = formatFileTime(entry.fileModifiedUtc);
      const sizeCell = document.createElement('td');
      sizeCell.textContent = formatSize(entry.sizeBytes);
      row.append(versionCell, filenameCell, fileTimeCell, sizeCell);
      history.append(row);
    });

    const count = document.querySelector('[data-history-count]');
    if (count) count.textContent = t('Всего сборок') + ' · ' + new Intl.NumberFormat(intlLocale).format(data.historyCount);
  }).catch(() => {
    releaseData = null;
    const history = document.querySelector('[data-history]');
    if (history) {
      const row = document.createElement('tr');
      const cell = document.createElement('td');
      cell.colSpan = 4;
      const message = document.createElement('p');
      message.className = 'history-empty';
      message.textContent = t('Не удалось загрузить список сборок. Проверь подключение и обнови страницу.');
      cell.append(message);
      row.append(cell);
      history.replaceChildren(row);
    }
    const status = document.querySelector('[data-download-status]');
    if (status) status.textContent = t('Не удалось загрузить сведения о файле. Попробуй обновить страницу.');
  }).finally(() => {
    loadingReleases = false;
    if (downloadDialog && !downloadDialog.root.hidden) renderDownloadOptions();
  });

  const copyButton = document.querySelector('[data-copy-path]');
  if (copyButton) {
    copyButton.addEventListener('click', async () => {
      const status = document.querySelector('[data-copy-status]');
      try {
        await navigator.clipboard.writeText('%APPDATA%\\Asteria');
        status.textContent = t('Путь скопирован');
      } catch {
        status.textContent = t('Скопируй путь вручную: %APPDATA%\\Asteria');
      }
    });
  }

  wireDownloadTriggers();

  const motion = matchMedia('(prefers-reduced-motion: no-preference)');
  const hero = document.querySelector('.hero');
  if (hero) {
    const sky = document.createElement('div');
    sky.className = 'sky';
    sky.setAttribute('aria-hidden', 'true');
    const stars = document.createElement('div');
    stars.className = 'stars';
    sky.append(stars);
    const compact = matchMedia('(max-width: 760px)').matches;
    const particle = (layer, type, x, y, seconds) => {
      const dot = document.createElement('i');
      dot.className = type;
      dot.style.left = x + '%';
      dot.style.top = y + '%';
      dot.style.animationDuration = seconds + 's';
      dot.style.animationDelay = -Math.random() * seconds + 's';
      layer.append(dot);
    };
    // The small stars share one static layer. Only the brighter flares twinkle.
    for (let i = 0; i < (compact ? 24 : 48); i++) {
      particle(stars, i % 8 ? 'star' : 'star flare', Math.random() * 100, Math.random() * 54, 3 + Math.random() * 4);
    }
    for (let i = 0; i < (compact ? 3 : 6); i++) {
      const edge = Math.random() * 25;
      particle(sky, 'ember', i % 2 ? edge : 100 - edge, 70 + Math.random() * 24, 4 + Math.random() * 5);
    }
    for (let i = 0; i < 3; i++) sky.append(document.createElement('b'));
    hero.prepend(sky);

    const toggle = document.createElement('button');
    toggle.type = 'button';
    toggle.className = 'sky-toggle';
    toggle.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true"><path/></svg>';
    hero.querySelector('.hero-copy').append(toggle);
    const setPaused = (paused) => {
      hero.classList.toggle('paused', paused);
      toggle.title = paused ? t('Включить анимацию фона') : t('Остановить анимацию фона');
      toggle.setAttribute('aria-label', toggle.title);
      toggle.querySelector('path').setAttribute('d', paused ? 'M7 4v16l12-8z' : 'M8 5v14M16 5v14');
    };
    let paused = false;
    try { paused = localStorage.getItem('asteria.skyPaused') === 'true'; } catch {}
    setPaused(paused);
    toggle.addEventListener('click', () => {
      paused = !paused;
      setPaused(paused);
      try { localStorage.setItem('asteria.skyPaused', String(paused)); } catch {}
    });
    // Ease toward the latest pointer position at the screen's refresh rate.
    let x = 0, y = 0, targetX = 0, targetY = 0;
    let lastTime = 0;
    const moveStars = (time) => {
      const weight = 1 - Math.exp(-Math.max(0, Math.min(50, time - lastTime)) / 135);
      lastTime = 0;
      if (paused || !motion.matches || hero.classList.contains('offscreen')) return;
      x += (targetX - x) * weight;
      y += (targetY - y) * weight;
      stars.style.transform = `translate3d(${x}px, ${y}px, 0)`;
      if (Math.abs(targetX - x) + Math.abs(targetY - y) > .08) {
        lastTime = time;
        requestAnimationFrame(moveStars);
      }
    };
    hero.addEventListener('pointermove', (event) => {
      if (paused || !motion.matches || event.pointerType !== 'mouse') return;
      targetX = (event.clientX / innerWidth - .5) * 20;
      targetY = (event.clientY / innerHeight - .5) * 12;
      if (!lastTime) {
        lastTime = performance.now();
        requestAnimationFrame(moveStars);
      }
    });
    if ('IntersectionObserver' in window) {
      new IntersectionObserver(([entry]) => {
        hero.classList.toggle('offscreen', !entry.isIntersecting);
      }).observe(sky);
    }
  }

  if ('IntersectionObserver' in window) {
    const reveal = new IntersectionObserver((entries) => {
      for (const entry of entries) {
        if (!entry.isIntersecting) continue;
        if (entry.boundingClientRect.top > 0) entry.target.classList.add('revealed');
        reveal.unobserve(entry.target);
      }
    }, { rootMargin: '0px 0px 60px' });
    document.querySelectorAll('.feature-card, .faq-lead, .faq-preview .faq-list, .install-list li, .download-cta-inner')
      .forEach((item) => reveal.observe(item));
  }

  const gallery = document.querySelector('.hero-preview');
  if (gallery) {
    const frame = gallery.querySelector('.preview-frame');
    const preview = frame.querySelector('img');
    const slides = [...gallery.querySelectorAll('[data-slide]')];
    const viewer = document.createElement('dialog');
    viewer.className = 'viewer';
    viewer.setAttribute('aria-label', gallery.getAttribute('aria-label'));
    viewer.innerHTML = `
      <img alt="">
      <div>
        <span aria-live="polite"></span>
        <button type="button" autofocus><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 6l12 12M18 6 6 18"/></svg></button>
      </div>`;
    const enlarged = viewer.querySelector('img');
    const caption = viewer.querySelector('span');
    const close = viewer.querySelector('button');
    close.setAttribute('aria-label', t('Закрыть'));
    caption.before(gallery.querySelector('[data-step="-1"]').cloneNode(true));
    caption.after(gallery.querySelector('[data-step="1"]').cloneNode(true));
    document.body.append(viewer);

    // Keep the previous screenshot visible until the replacement has decoded.
    const swapImage = async (image, url, animate) => {
      if (image.src === url) return;
      image.parentElement.querySelector('.outgoing')?.remove();
      if (!animate || !motion.matches || !image.naturalWidth) {
        image.src = url;
        return;
      }
      const previous = image.cloneNode();
      previous.className = 'outgoing';
      previous.setAttribute('aria-hidden', 'true');
      image.after(previous);
      image.src = url;
      try {
        await image.decode();
        if (!previous.isConnected || !motion.matches) return;
        await previous.animate({ opacity: [1, 0] }, { duration: 240, easing: 'ease-in-out' }).finished;
      } catch {
        // A second click can interrupt decoding or cancel a running fade.
      } finally {
        previous.remove();
      }
    };

    let active = 0;
    const showSlide = (index) => {
      active = (index + slides.length) % slides.length;
      const slide = slides[active];
      slides.forEach((tab) => tab.setAttribute('aria-pressed', String(tab === slide)));
      frame.href = slide.dataset.slide;
      swapImage(preview, frame.href, !viewer.open);
      swapImage(enlarged, frame.href, viewer.open);
      preview.alt = enlarged.alt = `Asteria — ${slide.textContent}`;
      caption.textContent = slide.textContent;
    };

    slides.forEach((tab, index) => tab.addEventListener('click', () => showSlide(index)));
    for (const surface of [gallery, viewer]) {
      surface.querySelectorAll('[data-step]').forEach((button) => {
        button.addEventListener('click', () => showSlide(active + Number(button.dataset.step)));
      });
      surface.addEventListener('keydown', (event) => {
        if (!['ArrowLeft', 'ArrowRight'].includes(event.key)) return;
        event.preventDefault();
        showSlide(active + (event.key === 'ArrowLeft' ? -1 : 1));
        if (slides.includes(event.target)) slides[active].focus();
      });
      let start;
      surface.addEventListener('touchstart', ({ touches }) => {
        start = touches.length === 1 ? touches[0] : null;
      }, { passive: true });
      surface.addEventListener('touchend', ({ changedTouches }) => {
        if (!start) return;
        const dx = changedTouches[0].clientX - start.clientX;
        const dy = changedTouches[0].clientY - start.clientY;
        if (Math.abs(dx) > Math.max(45, Math.abs(dy) * 1.5)) showSlide(active + (dx < 0 ? 1 : -1));
        start = null;
      }, { passive: true });
    }
    frame.addEventListener('click', (event) => {
      if (!viewer.showModal || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
      event.preventDefault();
      showSlide(active);
      viewer.showModal();
    });
    viewer.addEventListener('click', (event) => {
      if (event.target === viewer || event.target === enlarged || close.contains(event.target)) viewer.close();
    });
    gallery.querySelector('figcaption').hidden = false;
  }

  const search = document.querySelector('.faq-search input');
  if (search) {
    const questions = [...document.querySelectorAll('.support-faq details')];
    const empty = document.querySelector('.faq-empty');
    const initiallyOpen = questions.filter((question) => question.open);
    search.parentElement.hidden = false;
    search.addEventListener('input', () => {
      const words = search.value.toLocaleLowerCase(intlLocale).trim().split(/\s+/).filter(Boolean);
      for (const question of questions) {
        const content = question.textContent.toLocaleLowerCase(intlLocale);
        question.hidden = !words.every((word) => content.includes(word));
        question.open = words.length ? !question.hidden : initiallyOpen.includes(question);
      }
      empty.hidden = questions.some((question) => !question.hidden);
    });
  }
})();
