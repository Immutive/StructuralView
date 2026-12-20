(() => {
  const $ = selector => document.querySelector(selector);
  const {lang, dataset: {base, search}} = document.documentElement;
  const t = (en, ja) => lang === 'ja' ? ja : en;
  const menu = $('#menu');
  function toggleMenu(open) {
    menu.setAttribute('aria-expanded', open);
    $('#primary').classList.toggle('open', open);
    if (open) $('#primary a').focus();
  }
  document.addEventListener('focusin', event => {
    if (!event.target.closest('#primary, #menu')) toggleMenu(false);
  });
  document.addEventListener('click', event => {
    if (!event.target.closest('#primary, #menu')) toggleMenu(false);
  });
  window.addEventListener('hashchange', () => {
    $('#locale-switch').hash = location.hash;
  });
  menu.onclick = () => toggleMenu(menu.getAttribute('aria-expanded') !== 'true');
  const sidebar = $('.sidebar details');
  if (sidebar && matchMedia('(max-width: 820px)').matches) sidebar.open = false;
  $('#locale-switch').href += location.search + location.hash;
  document.querySelectorAll('.prose pre, .model pre').forEach(pre => {
    const wrapper = document.createElement('div');
    wrapper.className = 'copyable';
    const button = document.createElement('button');
    button.textContent = t('Copy','コピー');
    button.onclick = () => copy(pre.textContent, button);
    pre.replaceWith(wrapper);
    wrapper.append(pre,button);
  });

  async function copy(value, button) {
    const original = button.innerHTML;
    try {
      await navigator.clipboard.writeText(value);
      button.textContent = t('Copied','コピー済み');
    } catch {
      const range = document.createRange();
      range.selectNodeContents(button.closest('.editor')?.querySelector('#code') || button.previousElementSibling);
      getSelection().removeAllRanges();
      getSelection().addRange(range);
      button.textContent = t('Ctrl/Cmd+C','Ctrl/Cmd+C');
    }
    button.disabled = true;
    setTimeout(() => { button.innerHTML = original; button.disabled = false; }, 1600);
  }
  if ($('#copy')) $('#copy').onclick = () => copy($('#code').textContent, $('#copy'));

  const dialog = $('#search');
  const input = $('#search-input');
  const status = dialog.querySelector('p');
  const list = $('#search-results');
  const opener = $('#search-open');
  const normalize = value => value.normalize('NFKC').toLowerCase();
  let index;
  async function openSearch() {
    if (dialog.open) return;
    toggleMenu(false);
    dialog.showModal();
    input.focus();
    input.select();
    if (!index) {
      status.textContent = t('Loading…','読み込み中…');
      try {
        const response = await fetch(base + 'search.' + lang + '.json?rev=' + search);
        if (!response.ok) throw Error(response.status);
        index = (await response.json()).map(row => ({
          ...row, name: normalize(row.title), content: normalize(row.text)
        }));
      } catch {
        status.textContent = t('Search unavailable. Reopen to retry.', '検索を開き直してください。');
        return;
      }
    }
    showMatches();
  }
  function showMatches() {
    if (!index) return;
    const query = normalize(input.value.trim());
    const terms = query.split(/\s+/);
    const matches = [];
    for (const row of index) {
      if (!query && row.url.includes('#')) continue;
      if (terms.every(term => row.name.includes(term) || row.content.includes(term))) {
        const score = row.name === query ? 0 : row.name.startsWith(query) ? 1 :
          row.name.includes(query) ? 2 : row.url.includes('api/') ? 4 : 3;
        matches.push({row, score});
      }
    }
    status.textContent = !query ? t('Browse this version', 'この版のページ') :
      !matches.length ? t('No matches in this version','この版に該当する項目はありません') :
      t('Results', '検索結果') + ' · ' + matches.length;
    list.replaceChildren();
    for (const {row} of matches.sort((a,b) => a.score-b.score).slice(0,40)) {
      const li = document.createElement('li');
      const a = document.createElement('a');
      const meta = document.createElement('small');
      a.href = base + row.url;
      a.textContent = row.title;
      meta.textContent = row.page === row.title ? row.text.slice(0,100) : row.page;
      a.append(meta);
      a.onclick = () => dialog.close();
      li.append(a);
      list.append(li);
    }
    list.scrollTop = 0;
  }
  opener.onclick = openSearch;
  dialog.querySelector('button').onclick = () => dialog.close();
  dialog.onclose = () => opener.focus({preventScroll:true});
  input.oninput = showMatches;
  document.addEventListener('keydown', event => {
    if (event.key === 'Escape') {
      if (menu.getAttribute('aria-expanded') === 'true') menu.focus();
      toggleMenu(false);
      if (dialog.open) { event.preventDefault(); dialog.close(); }
      return;
    }
    if (dialog.open) {
      if (event.key === 'Enter' && event.target === input) list.querySelector('a')?.click();
      if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
        event.preventDefault();
        const item = event.target.closest('li');
        const next = event.key === 'ArrowDown' ?
          (item ? item.nextElementSibling : list.firstElementChild) : item?.previousElementSibling;
        (next?.querySelector('a') || input).focus();
      }
      return;
    }
    if ((event.key === '/' && !event.target.closest('select,input,textarea')) ||
        (event.key === 'k' && (event.metaKey || event.ctrlKey))) {
      event.preventDefault();
      openSearch();
    }
  });
})();
