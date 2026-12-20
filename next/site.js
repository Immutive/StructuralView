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
  const noTerms = new Set();
  let index, loading;
  async function openSearch() {
    if (dialog.open) return;
    toggleMenu(false);
    dialog.showModal();
    input.focus();
    input.select();
    if (loading) return;
    if (!index) {
      loading = true;
      status.textContent = t('Loading…','読み込み中…');
      try {
        const response = await fetch(base + 'search.' + lang + '.json?rev=' + search);
        if (!response.ok) throw Error(response.status);
        index = (await response.json()).map(prepare);
      } catch {
        status.textContent = t('Search unavailable. Reopen to retry.', '検索を開き直してください。');
        return;
      } finally {
        loading = false;
      }
    }
    showMatches();
  }
  function prepare(row) {
    const path = row.url.replace(/^ja\//, '');
    const name = normalize(row.title);
    const group = normalize(row.page);
    const api = /^api\/[^#]/.test(path) && path !== 'api/coverage/';
    // Keep the full overload searchable as well as Type.Member and Member.
    const qualified = api ? name.split('(')[0].replace(/<[^>]+>/g, '') : '';
    const member = qualified.split('.').pop();
    const content = normalize(row.text);
    const terms = row.terms ? new Set(row.terms.split(' ')) : noTerms;
    const related = row.related ? new Set(row.related.split(' ')) : noTerms;
    return {...row, path, name, group, api, qualified, member, terms, related, content};
  }

  function relevance(row, query, words, intent) {
    if (!query) return row.path.includes('#') ? null : 0;
    const {name, qualified, member, group, terms, related} = row;
    if (row.api && (query === name || query === qualified)) return 0;
    if (row.path === query + '/') return 0;
    if (row.api) {
      if (query === member || query === qualified + '()' || query === member + '()') return 1;
      if (words.length === 2 && words.includes(group) && (words.includes(member) || words.includes(qualified))) return 1;
    }
    if (name === query) return 2;
    const topical = w => terms.has(w) || related.has(w) || group === w;
    if (intent.every(topical)) return intent.some(w => terms.has(w)) ? 2 : 3;
    if (!words.every(w => topical(w) || name.includes(w) || qualified.includes(w) || row.content.includes(w))) return null;
    if (words.some(w => terms.has(w))) return 4;
    if (name.startsWith(query) || member.startsWith(query)) return 5;
    if (name.includes(query)) return 6;
    if (row.path.startsWith('examples/')) return 7;
    return row.api ? 9 : 8;
  }

  function preview(row) {
    const lines = row.text.split('\n');
    const summary = (row.api ? lines[0] : lines[1] || lines[0]).trim()
      .replace(/\s+/g, ' ').replace(/ +([.,、。])/g, '$1');
    const limit = t(112, 68);
    const end = Math.max(summary.lastIndexOf('。', limit), summary.lastIndexOf('. ', limit));
    let hint = summary;
    if (summary.length > limit) {
      hint = end >= 10 ? summary.slice(0, end + 1) : summary.slice(0, limit) + '…';
    }
    return !hint || hint === row.title ? row.page : row.page + ' · ' + hint;
  }

  function showMatches() {
    if (!index) return;
    const query = normalize(input.value.trim());
    const words = query.split(/\s+/);
    // Match e.g. 変更を取り消す only when every part is a topic of this
    // entry. Preserve the literal query for API, heading and prose matches.
    const intent = lang === 'ja' ? query.split(/[\sをの]+/) : words;
    const matches = [];
    for (const row of index) {
      const score = relevance(row, query, words, intent);
      if (score !== null) matches.push({row, score});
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
      meta.textContent = preview(row);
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
