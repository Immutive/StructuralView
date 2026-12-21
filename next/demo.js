// The introduction selects a recorded C# case. Only the open-ended Playground needs .NET at runtime.
(() => {
  const $ = selector => document.querySelector(selector);
  const all = selector => [...document.querySelectorAll(selector)];
  const {lang} = document.documentElement;
  const t = (en, ja) => lang === 'ja' ? ja : en;
  const {initial, source} = JSON.parse($('#sample-data').textContent);
  const home = document.body.classList.contains('home');
  const model = $('.demo');
  const status = $('#run-status');
  const code = $('#code');
  const result = $('#result');
  const modelNote = $('#file-note').textContent;
  const query = new URLSearchParams(location.search);
  const defaultFile = home ? 'model' : 'compare';
  const defaultView = 'diff';
  let runner, pending = 0, view = defaultView, file = defaultFile, data = initial;
  let initialized = false;
  let lastEdit = 'set';
  let saved = null, savedMs = null;
  const pair = $('#pair');
  const ms = $('#ms');
  const attempts = $('#attempts');
  const seconds = $('#seconds');
  const tabs = all('[data-view]');
  const files = all('[data-file]');
  const scope = () => $('input[name=scope]:checked').value;

  function options() {
    if (home) return {scope:scope(), keepB:$('#keep-b').checked};
    return {
      lang, saved, savedMs, scope:scope(), pair:pair?.value || 'live-a', compact:$('#compact').checked,
      reversed:!!$('#reversed')?.checked, ms:ms.dataset.override && ms.validity.valid ? ms.valueAsNumber : null
    };
  }

  function syncLinks(replace = true) {
    const state = options();
    const params = new URLSearchParams();
    if (state.scope !== 'both') params.set('scope',state.scope);
    if (state.pair && state.pair !== 'live-a') params.set('pair',state.pair);
    if (!home && saved) params.set('saved',saved);
    if (!home && savedMs) params.set('savedMs',savedMs);
    if (state.ms) params.set('ms',state.ms);
    for (const key of ['compact','reversed','keepB']) if (state[key]) params.set(key,'1');
    if (view !== defaultView) params.set('tab',view);
    if (file !== defaultFile || (home && state.scope !== 'both')) params.set('file',file);
    const url = new URL(location.href);
    url.search = params;
    if (url.href !== location.href) {
      if (replace) history.replaceState(null,'',url);
      else history.pushState(null,'',url);
    }
    $('#locale-switch').search = params;
    if (home && file !== 'model') $('#locale-switch').hash = 'demo';
  }

  function markField(field) {
    all('[data-field]').forEach(el => el.classList.toggle('linked', el.dataset.field === field));
  }

  function showCode() {
    const state = options();
    const chunks = [];
    let note = '';
    files.forEach(b => b.setAttribute('aria-pressed',b.dataset.file === file));
    $('#copy').hidden = false;
    if (home) {
      const selection = {both:'basicBoth', a:'basicA', b:'basicB'}[state.scope];
      if (file === 'inputs') chunks.push('basicBefore', state.keepB ? 'basicKeep' : 'basicAfter');
      else chunks.push(file === 'model' ? 'basicModel' : selection);
      if (file === 'model') note = modelNote;
      if (file === 'inputs') note = state.keepB
        ? t('Reuse B from the original list.', 'B は元の一覧の 2 番目の要素を使います。')
        : t('Both before and after have type Data.', 'before と after はどちらも Data 型です。');
      if (file === 'compare') note = state.scope === 'both'
        ? t('Compare all fields of every item.', 'すべての要素の全項目を比較します。')
        : t(`Follow StructureFields to the X coordinate of ${state.scope.toUpperCase()}.`,
            `StructureFields で ${state.scope.toUpperCase()} の X 座標を指定します。`);
    } else if (file === 'model') {
      chunks.push('model');
      note = t('The attribute on Service generates StructureSchema and StructureFields. Route.Id is the key.',
               'Service の属性から StructureSchema と StructureFields が生成されます。照合のキーは Route.Id です。');
    } else if (file === 'inputs') {
      chunks.push('inputs');
      if (state.pair === 'other') chunks.push('otherInput');
      if (state.pair === 'same') chunks.push('sameInput');
      // Use the values returned by C#, including any saved revision B.
      const pay = data?.rows.find(row => row.id === 'pay');
      if (['a-b','live-b'].includes(state.pair)) {
        if (!pay && !saved) {
          // The built-in B revision exists only in C#. Never substitute A's retry limit.
          code.replaceChildren();
          $('#copy').hidden = true;
          $('#file-note').hidden = false;
          $('#file-note').textContent = t('Revision B will appear after C# runs.', '訂正版 B の値は C# の実行後に表示します。');
          return;
        }
        source.attemptsValue = element('span', `var attempts = ${pay?.tries ?? saved};\nvar savedMs = ${savedMs ?? 2000};`).innerHTML;
        chunks.push('attemptsValue','historyB',state.pair==='live-b' ? 'liveB' : 'proposalB');
      }
      if (representable(state.ms)) {
        source.timeoutValue = element('span', `var timeout = ${state.ms};`).innerHTML;
        chunks.push('timeoutValue','timeoutInput');
      }
      if (state.reversed) chunks.push('reverse');
      note = t('Initial snapshots and selected input transformations. See Tree for current values.', '初期データと選択した変換です。現在の入力値はツリーで確認できます。');
    } else if (file === 'manual') {
      chunks.push('manual');
      note = t('Plain C# checks just two fields on /pay. Each input needs one pay route. Results come from StructuralView.',
               '自前の例は /pay の 2 項目専用です。各入力に pay が 1 つ必要です。結果欄は StructuralView の比較です。');
    } else if (view === 'edit') {
      chunks.push('begin');
      if (lastEdit === 'seconds') chunks.push('timeoutUnits','timeoutEntry');
      else chunks.push('edit');
      if (['reject','save'].includes(lastEdit)) chunks.push('save');
      else if (['undo','redo'].includes(lastEdit)) chunks.push(lastEdit);
      note = t('Save is an application callback. Edit history lives in this session.', '保存処理はアプリが用意します。編集履歴はこのセッション内だけです。');
    } else {
      note = t('Generated members · StructureFields / StructureSchema',
               '属性から自動生成　StructureFields / StructureSchema');
      chunks.push(state.scope);
      if (state.compact || ['raw','report'].includes(view)) {
        chunks.push('style',state.compact ? 'compact' : 'display');
      }
      if (view === 'report') chunks.push('output');
      if (view === 'raw') chunks.push('change');
    }
    const lines = chunks.map(k => source[k]).filter(Boolean).join(home ? '\n' : '\n\n').split('\n');
    const activeFields = home ? (file === 'model' ? initial.fields.map(x => x.name) : ['A','B']) :
      ['TimeoutMs','MaxAttempts'];
    const previous = code.dataset.source === file ? all('#code > .line').map(line => line.textContent) : [];
    code.dataset.source = file;
    code.closest('pre').scrollTop = 0;
    code.replaceChildren();
    lines.forEach((html, i) => {
      const line = document.createElement('span');
      line.className = 'line';
      line.dataset.line = i + 1;
      // Highlighted C# and escaped integer declarations only.
      line.innerHTML = html;
      if (previous.length && line.textContent && !previous.includes(line.textContent))
        line.classList.add('updated');
      for (const el of line.querySelectorAll('span')) {
        const field = activeFields.find(name => name === el.textContent || '"' + name + '"' === el.textContent);
        if (field) {
          el.dataset.field = field;
          el.tabIndex = 0;
          el.setAttribute('role','button');
          el.onmouseenter = el.onfocus = el.onclick = () => markField(el.dataset.field);
          el.onkeydown = event => {
            if (['Enter',' '].includes(event.key)) {
              event.preventDefault();
              markField(el.dataset.field);
            }
          };
          el.onmouseleave = el.onblur = () => markField('');
        }
      }
      if (i) code.append('\n');
      code.append(line);
    });
    const caption = $('#file-note');
    caption.hidden = !note;
    caption.textContent = note;
  }

  function element(name, text, className) {
    const node = document.createElement(name);
    if (text != null) node.textContent = text;
    if (className) node.className = className;
    return node;
  }

  function diffRow(change, showRoute) {
    const tr = element('tr');
    const name = element('th');
    const field = home ? change.id : change.field;
    const button = element(home ? 'span' : 'button', field === 'MaxAttempts' ? 'Retry.MaxAttempts' : field);
    if (showRoute && change.route) {
      name.append(element('small',data.rows.find(x => x.id === change.route)?.path));
    }
    if (change.path) button.title = change.path;
    tr.dataset.field = field;
    button.onfocus = tr.onmouseenter = () => markField(field);
    button.onblur = tr.onmouseleave = () => markField('');
    button.onclick = () => {
      markField(field);
      if (!home) $('#explain').textContent = change.path + ' · ' + change.kind;
    };
    name.append(button);
    tr.append(name);
    if (change.kind === 'Reordered' || field === 'Routes') {
      const cell = element('td',t('Reordered','順序変更'));
      cell.colSpan = 3;
      tr.append(cell);
    } else {
      for (const [side, tag] of [['before','del'],['after','ins']]) {
        const cell = element('td');
        const unit = field === 'TimeoutMs' ? ' ms' : '';
        cell.append(element(tag, (change[side+'Text'] ?? change[side]) + unit));
        if (side === 'after') tr.append(element('td','→'));
        tr.append(cell);
      }
    }
    return tr;
  }

  function showDiff(state) {
    const whole = state.scope === 'all';
    $('.crumbs').replaceChildren();
    const path = home ? ['Items', state.scope === 'both' ? t('All items','一覧全体') : 'Id = ' + state.scope.toUpperCase(), 'Position.X'] :
      whole ? ['checkout','Routes'] : ['checkout','Routes','/pay (ID: pay)','Policy'];
    path.forEach((name,i) => {
      if (i) $('.crumbs').append(element('i','›'));
      $('.crumbs').append(element(i===2 ? 'b':'span', name));
    });
    const body = $('.diff-table tbody');
    const previousRows = [...body.rows].map(row => row.textContent);
    body.replaceChildren();
    const visible = home ? data.changes : data.changes.filter(c => c.visible);
    if (!home) {
      for (const row of data.rows) {
        for (const field of ['TimeoutMs','MaxAttempts']) {
          const change = visible.find(c => c.route === row.id && c.field === field);
          if (change) body.append(diffRow(change,whole));
        }
      }
    }
    for (const change of visible.filter(c => !c.route)) body.append(diffRow(change,whole));
    if (!visible.length) {
      const row = body.insertRow();
      const cell = row.insertCell();
      cell.colSpan = 4;
      cell.textContent = home ? t('No changes to B. Choose All items to see A.', 'B に変更はありません。「一覧全体」で A の変更を確認できます。') :
        data.hidden ? t('All selected changes are hidden','選択範囲の変更はすべて非表示です') :
        t('No changes in scope','比較範囲内の変更は 0 件です');
    }
    if (state.scope === 'time') {
      const cell = body.insertRow().insertCell();
      cell.colSpan = 4;
      cell.textContent = t('Retry.MaxAttempts is out of scope','Retry.MaxAttempts は比較対象外です');
    }
    if (result.dataset.state !== 'snapshot') {
      for (const row of body.rows) {
        if (!previousRows.includes(row.textContent)) row.classList.add('new-value');
      }
    }
    if (home) return;
    const [from,to] = {'live-a':['r42','A'],'live-b':['r42','B'],'a-b':['A','B'],
      'same':['r42','r42'],'other':['r42','/status']}[state.pair];
    $('#before').textContent = t('Before','変更前') + ' · ' + from;
    const preview = state.ms != null || state.reversed;
    $('#after').textContent = (preview ? t('Preview','試算') : t('After','変更後')) + ' · ' + to;
  }

  function showStep() {
    const state = options();
    const comparing = file === 'compare';
    all('[data-step]').forEach(el => el.hidden = el.dataset.step !== file);
    $('.scope').hidden = !comparing;
    $('#keep-b').closest('label').hidden = file === 'model';
    $('#next-step').hidden = comparing;
    if (file !== 'model') {
      // Each case contains the two original inputs and its own StructureComparison projection.
      data = initial.cases[state.scope][Number(state.keepB)];
      if (comparing) {
        showCounts();
        showDiff(state);
      } else {
        const tables = all('.points tbody');
        [data.beforeRows, data.rows].forEach((rows, index) => {
          tables[index].replaceChildren(...rows.map(item => {
            const tr = element('tr');
            tr.dataset.field = item.id;
            tr.append(element('th', item.id), element('td', item.position.x), element('td', item.position.y));
            return tr;
          }));
        });
      }
    }
    showCode();
    syncLinks();
  }

  function showTree(state) {
    const tree = $('#tree-pane');
    tree.replaceChildren(element('b', t('Input snapshots','入力スナップショット') + ' · checkout / Routes'));
    const grid = element('div',null,'trees');
    for (const [label,rows] of [[$('#before').textContent,data.beforeRows],[$('#after').textContent,data.rows]]) {
      const column = element('div');
      column.append(element('strong',label));
      for (const row of rows) {
        const node = element('details');
        node.open = true;
        node.dataset.id = row.id;
        node.append(element('summary',row.path + ' · ' + row.id));
        for (const [field,value] of [['TimeoutMs',row.time],['MaxAttempts',row.tries]]) {
          const change = data.changes.find(c => c.route===row.id && c.field===field);
          const line = element('div',field + '  ' + value, change ? 'different' : '');
          line.dataset.field = field;
          node.append(line);
        }
        column.append(node);
      }
      grid.append(column);
    }
    tree.append(grid,element('small', t('Input values include fields outside the comparison and hidden from the diff.',
      '入力値には比較対象外と差分で非表示の項目も含みます。')));
    if (state.reversed) {
      const moves = data.beforeRows.map((row,i) => {
        const next = data.rows.findIndex(after => after.id === row.id);
        return row.id + ' ' + (i+1) + ' → ' + (next+1);
      });
      tree.append(element('p',t('Same ID, new position','同じ ID の移動先') + ' · ' + moves.join(' / ')));
    }
  }

  function showEdit() {
    const edit = data.edit;
    const message = $('#edit-status');
    message.dataset.status = edit.status;
    const error = {
      Inexact:t('Enter whole milliseconds, for example 2.25 seconds.', 'ミリ秒で整数になる秒数を入力してください。例 2.25 秒'),
      Format:t('Enter seconds using a decimal point.', '秒数は小数点を使って入力してください。'),
      Overflow:t('The number of seconds is too large.', '秒数が入力可能な範囲を超えています。')
    }[edit.inputError];
    message.textContent = error || edit.message || ({
      rejected:t('Save rejected. The draft is intact. Retry with Save as B.', '保存を拒否しました。下書きを保持しています。B として再保存できます。'),
      saved:t('B saved in memory. Select Changes to compare it with production.', 'B をメモリに保存しました。「変更点」で本番と比較できます。'),
      ready:t('Try 2.25 seconds, then compare the saved milliseconds.', '2.25 秒を入力し、保存したミリ秒の値と比較できます。')
    })[edit.status];
    attempts.setAttribute('aria-invalid', edit.draft < 1 || edit.draft > 5);
    seconds.setAttribute('aria-invalid', !!error || edit.draftMs < 1 || edit.draftMs > 600000);
    if (document.activeElement !== seconds) seconds.value = edit.seconds;
    $('#draft-ms').textContent = edit.draftMs;
    $('#saved-ms').textContent = edit.savedMs;
    if (document.activeElement !== attempts) attempts.value = edit.draft;
    $('#undo').disabled = !edit.canUndo;
    $('#redo').disabled = !edit.canRedo;
    $('#saved').textContent = edit.saved;
    $('#calls').textContent = edit.calls;
    $('#dirty').textContent = edit.dirty ? t('Unsaved draft','未保存') : t('No pending edits','未保存分なし');
  }

  function showCounts() {
    $('#count').textContent = data.count;
    $('#count').nextElementSibling.textContent = t(data.count===1 ? 'change':'changes','件の変更');
    $('#total').textContent = data.total;
  }

  function render(updateCode = true) {
    const state = options();
    if (updateCode) showCode();
    const help = view === 'edit' ? (lastEdit === 'reject' ? 'save' : lastEdit) :
      ['raw','report'].includes(view) ? view : state.compact ? 'compact' :
      state.scope === 'all' ? 'compare' : 'select';
    all('[data-help]').forEach(link => link.hidden = link.dataset.help !== help);
    const guide = view === 'edit' ? 'editing' : state.compact || state.scope === 'time' ? 'display' : 'examples';
    all('[data-guide]').forEach(link => link.hidden = link.dataset.guide !== guide);

    const mode = result.dataset.state;
    const editing = view === 'edit' && ['ready','editing','invalid-draft'].includes(mode);
    $('#recording').hidden = mode !== 'snapshot';
    for (const button of tabs) {
      const active = view === button.dataset.view;
      button.setAttribute('aria-pressed', active);
      $('#' + button.dataset.view + '-pane').hidden = !active || (view === 'edit' ? !editing : !data);
    }
    $('#pending-pane').hidden = editing || (view !== 'edit' && !!data);
    $('#pending-note').textContent = status.textContent;
    status.classList.toggle('sr', !data);
    $('#retry').hidden = mode !== 'failed';
    $('#explain').hidden = !data;
    $('#change-label').hidden = $('#result .summary').hidden = !data;
    if (editing) {
      $('#edit-summary').hidden = mode !== 'ready';
      if (!data) {
        $('#edit-status').textContent = status.textContent;
        delete $('#edit-status').dataset.status;
      }
    }
    if (!data) {
      $('#explain').textContent = '';
      $('#count').textContent = $('#hidden').textContent = $('#total').textContent = '';
      $('#export').removeAttribute('href');
      return;
    }
    showCounts();
    showDiff(state);
    if (view === 'tree') showTree(state);
    $('#hidden').textContent = data.hidden;
    if (editing) showEdit();
    if (document.activeElement !== ms) ms.value = data.rows.find(r => r.id==='pay').time;
    $('#raw').textContent = JSON.stringify({type:data.type, changes:data.changes}, null, 2);
    $('#report').textContent = data.report;
    $('#export').href = 'data:text/markdown;charset=utf-8,' + encodeURIComponent(data.report);
    $('#explain').textContent =
      (state.scope==='all' ? t('Comparing the entire service.', 'サービス全体を比較しています。') :
        state.scope==='time' ? t('Comparing /pay timeout only. Retries are out of scope.', '/pay の時間だけを比較し、試行回数は比較対象外です。') :
        t('Comparing two fields on /pay. Check all routes before making a decision.', '/pay の 2 項目だけを比較しています。判断前にサービス全体を確認してください。')) +
      (state.compact ? t(' Hiding values preserves the comparison.',' 非表示にしても元の差分は残ります。') : '') +
      (state.reversed ? t(' The pay route moved from position 1 to 2.',' pay は 1 番目から 2 番目に移動しました。') : '');
  }

  function representable(value) {
    return Number.isInteger(value) && value >= -2147483648 && value <= 2147483647;
  }

  function phase(mode, message, output = null) {
    data = output;
    result.dataset.state = mode;
    result.setAttribute('aria-busy', ['loading','snapshot','editing'].includes(mode));
    status.textContent = message;
    // The code changed with the request. Preserve its highlighted lines when results arrive.
    render(mode !== 'ready' || (file === 'inputs' && !code.textContent));
  }

  async function execute(action = 'compare', replace = false) {
    const token = ++pending;
    const request = {...options(), action};
    syncLinks(replace);
    if (action === 'seconds') request.seconds = seconds.value;
    if (action === 'set') {
      request.attempts = attempts.valueAsNumber;
      if (!representable(request.attempts)) {
        phase('invalid-draft', t('Enter a whole number from 1 to 5.', '1〜5 の整数を入力してください。'));
        return;
      }
    }
    if (!ms.validity.valid) {
      phase('invalid', t('Enter a whole number from 1 to 600000 ms.', '1〜600000 ms の整数を入力してください。'));
      return;
    }
    // Only the first unmodified r42 → A comparison has a matching build-time recording.
    if (token === 1 && view === 'diff' && request.pair === 'live-a' && request.scope === 'both' &&
        !request.compact && !request.reversed && request.ms === null && !saved) {
      phase('snapshot', t('Recorded C# result · Loading WebAssembly…', 'C# 実行記録 · WebAssembly を読み込み中…'), initial);
    } else if (action === 'set' || action === 'seconds') {
      phase('editing', t('Validating the draft…', '下書きを検証中…'));
    } else {
      phase('loading', initialized ? t('Running C# locally…','ブラウザーで C# を実行中…') :
        t('Loading WebAssembly…','WebAssembly を読み込み中…'));
    }
    // Keep the save and its refreshed comparison together. Only C# knows whether B was accepted.
    const locked = action === 'save' ? all('.controls input, #pair, .scope input, #reset') : [];
    locked.forEach(control => control.disabled = true);
    try {
      const {run} = await (runner ??= import(new URL(model.dataset.runtime, document.baseURI)));
      if (token !== pending && action === 'compare') return;
      let next = await run(request);
      initialized = true;
      if (token !== pending) return;
      if (action === 'save' && next.edit.status === 'saved') {
        restore(new URLSearchParams({pair:'live-b', saved:next.edit.saved, savedMs:next.edit.savedMs, tab:view, file}));
        lastEdit = 'save';
        syncLinks(false);
        render();
        next = await run(options());
        if (token !== pending) return;
      }
      phase('ready', t('C# running locally · WebAssembly','ブラウザーで C# を実行 · WebAssembly'), next);
    } catch (error) {
      if (token !== pending) return;
      phase('failed', t('C# execution failed. Reload to retry.', 'C# の実行に失敗しました。再読み込みして再試行してください。'));
      console.error(error);
    } finally {
      locked.forEach(control => control.disabled = false);
    }
  }

  function selectCode(query) {
    for (const box of all('input[name=scope]')) box.checked = box.value === query.get('scope');
    if (!$('input[name=scope]:checked')) $('input[value=both]').checked = true;
    file = files.some(b => b.dataset.file === query.get('file')) ? query.get('file') : defaultFile;
  }

  if (home) {
    selectCode(query);
    if (!files.some(b => b.dataset.file === query.get('file')) &&
        (scope() !== 'both' || query.get('tab') === 'diff')) file = 'compare';
    $('#keep-b').checked = query.get('keepB') === '1';
    all('.demo input').forEach(control => control.onchange = showStep);
    files.forEach(button => button.onclick = () => {
      file = button.dataset.file;
      showStep();
      const bounds = model.getBoundingClientRect();
      if (bounds.top < $('header').offsetHeight || bounds.bottom > innerHeight) model.scrollIntoView();
    });
    $('#next-step').onclick = () => {
      const next = file === 'model' ? $('[data-file=inputs]') : $('[data-file=compare]');
      next.click();
      next.focus({preventScroll:true});
    };
    showStep();
    return;
  }

  function setTimeoutInput(value) {
    ms.value = value ?? '';
    if (ms.validity.valid) {
      ms.dataset.override = '1';
    } else {
      delete ms.dataset.override;
      const rows = ['same','other'].includes(pair.value) ? initial.beforeRows : initial.rows;
      ms.value = rows.find(row => row.id === 'pay').time;
    }
  }

  function restore(query) {
    selectCode(query);
    view = tabs.some(b => b.dataset.view === query.get('tab')) ? query.get('tab') : defaultView;
    pair.value = query.get('pair');
    if (!pair.value) pair.value = 'live-a';
    setTimeoutInput(query.get('ms'));
    $('#reversed').checked = query.get('reversed') === '1';
    $('#compact').checked = query.get('compact') === '1';
    const value = Number(query.get('saved'));
    saved = attempts && Number.isInteger(value) && value >= 1 && value <= 5 ? value : null;
    const timeout = Number(query.get('savedMs'));
    savedMs = saved && Number.isInteger(timeout) && timeout >= 1 && timeout <= 600000 ? timeout : null;
  }

  tabs.forEach(b => b.onclick = () => {
    view = b.dataset.view;
    syncLinks(false);
    if (result.dataset.state === 'invalid-draft') execute();
    else if (view === 'edit' && result.dataset.state === 'snapshot')
      phase('loading', t('Loading WebAssembly…','WebAssembly を読み込み中…'));
    else render();
  });
  files.forEach(b => b.onclick = () => {
    file = b.dataset.file;
    showCode();
    syncLinks(false);
  });
  all('.demo input:not([type=number]):not(#seconds), #pair').forEach(control => control.onchange = () => {
    if (control === pair) setTimeoutInput();
    execute();
  });
  // A single history entry for all keystrokes in the same timeout edit.
  let typing = false;
  ms.oninput = () => {
    ms.dataset.override = '1';
    const previous = location.search;
    execute('compare', typing);
    typing ||= previous !== location.search;
  };
  ms.onblur = () => { typing = false; };
  $('#retry').onclick = () => location.reload();
  $('#reset').onclick = () => {
    restore(new URLSearchParams());
    lastEdit = 'set';
    execute('reset');
  };
  if (attempts) {
    seconds.oninput = () => {
      lastEdit = 'seconds';
      execute('seconds');
    };
    attempts.oninput = () => {
      lastEdit = 'set';
      attempts.removeAttribute('aria-invalid');
      execute('set');
    };
    for (const action of ['undo','redo','reject','save']) {
      $('#' + action).onclick = () => {
        if (!representable(attempts.valueAsNumber)) return attempts.reportValidity();
        lastEdit = action;
        execute(action);
      };
    }
  }
  window.addEventListener('popstate', () => {
    const previous = saved, previousMs = savedMs;
    restore(new URLSearchParams(location.search));
    typing = false;
    // Saved B seeds a new C# session only at startup. Never replay a save callback.
    if (saved !== previous || savedMs !== previousMs || $('#reset').disabled) {
      ++pending;
      phase('loading', t('Restoring the saved revision…','保存した版を復元中…'));
      location.reload();
      return;
    }
    execute('compare', true);
  });
  restore(query);
  execute('compare', true);
  $('.controls').hidden = $('.workspace').hidden = false;
})();
