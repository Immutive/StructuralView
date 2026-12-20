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
  let lastEdit = 'set';
  let saved = Number(query.get('saved'));
  if (!Number.isInteger(saved) || saved < 1 || saved > 5) saved = null;
  const pair = $('#pair');
  const ms = $('#ms');
  const attempts = $('#attempts');
  const tabs = all('[data-view]');
  const files = all('[data-file]');
  const scope = () => $('input[name=scope]:checked').value;

  function options() {
    if (home) return {scope:scope(), keepB:$('#keep-b').checked};
    return {
      lang, saved, scope:scope(), pair:pair?.value || 'live-a', compact:$('#compact').checked,
      reversed:!!$('#reversed')?.checked, ms:ms && ms.dataset.override ? ms.valueAsNumber : null
    };
  }

  function syncLinks() {
    const state = options();
    const params = new URLSearchParams();
    if (state.scope !== 'both') params.set('scope',state.scope);
    if (state.pair && state.pair !== 'live-a') params.set('pair',state.pair);
    if (!home && saved) params.set('saved',saved);
    if (state.ms) params.set('ms',state.ms);
    for (const key of ['compact','reversed','keepB']) if (state[key]) params.set(key,'1');
    if (view !== defaultView) params.set('tab',view);
    if (file !== defaultFile || (home && state.scope !== 'both')) params.set('file',file);
    const url = new URL(location.href);
    url.search = params;
    if (url.href !== location.href) history.replaceState(null,'',url);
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
      const pay = data.rows.find(row => row.id === 'pay');
      if (['a-b','live-b'].includes(state.pair)) {
        source.attemptsValue = element('span', `var attempts = ${pay.tries};`).innerHTML;
        chunks.push('attemptsValue','historyB',state.pair==='live-b' ? 'liveB' : 'proposalB');
      }
      if (representable(state.ms)) {
        source.timeoutValue = element('span', `var timeout = ${pay.time};`).innerHTML;
        chunks.push('timeoutValue','timeoutInput');
      }
      if (state.reversed) chunks.push('reverse');
      note = t('Initial snapshots and selected input transformations. See Tree for current values.', '初期データと選択した変換です。現在の入力値はツリーで確認できます。');
    } else if (file === 'manual') {
      chunks.push('manual');
      note = t('Plain C# counts two fields on /pay only. Both inputs must contain exactly one pay route.',
               '自前の例は /pay の 2 項目の件数専用です。両方の入力に pay が 1 つずつ必要です。');
    } else if (view === 'edit') {
      chunks.push('begin','edit');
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
    files.forEach(b => b.setAttribute('aria-pressed',b.dataset.file === file));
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
    message.textContent = edit.message || ({
      rejected:t('Save rejected. The draft is intact. Retry with Save as B.', '保存を拒否しました。下書きを保持しています。B として再保存できます。'),
      saved:t('B saved in memory. Changes now compares both fields in r42 and B, in original order without filters.', 'B をメモリに保存しました。「変更点」は本番 r42 と B の 2 項目を、元の順序ですべて表示します。'),
      ready:t('Enter a value from 1 to 5.', '1〜5 の値を入力してください。')
    })[edit.status];
    attempts.setAttribute('aria-invalid', !edit.valid);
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

  function render() {
    const state = options();
    showCode();
    for (const button of tabs) {
      const active = view === button.dataset.view;
      button.setAttribute('aria-pressed', active);
      $('#' + button.dataset.view + '-pane').hidden = !active;
    }
    showCounts();
    showDiff(state);
    if (view === 'tree') showTree(state);
    $('#hidden').textContent = data.hidden;
    if (data.edit.enabled) showEdit();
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
    syncLinks();
  }

  function representable(value) {
    return Number.isInteger(value) && value >= -2147483648 && value <= 2147483647;
  }

  async function execute(action = 'compare') {
    const token = ++pending;
    result.dataset.state = 'loading';
    result.setAttribute('aria-busy','true');
    status.textContent = t('Running C# locally…','ブラウザーで C# を実行中…');
    const request = {...options(), action, attempts:representable(attempts?.valueAsNumber) ? attempts.valueAsNumber : data.edit.draft};
    try {
      const runtime = await (runner ??= import(new URL(model.dataset.runtime, document.baseURI)));
      const {run} = runtime;
      let next = await run(request);
      if (token !== pending) return;
      if (action === 'save' && next.edit.status === 'saved') {
        saved = next.edit.saved;
        pair.value = 'live-b';
        delete ms.dataset.override;
        $('#compact').checked = $('#reversed').checked = false;
        $('input[value=both]').checked = true;
        next = await run(options());
        if (token !== pending) return;
      }
      data = next;
      render();
      result.dataset.state = 'ready';
      status.textContent = t('C# running locally · WebAssembly','ブラウザーで C# を実行 · WebAssembly');
    } catch (error) {
      if (token !== pending) return;
      result.dataset.state = 'failed';
      status.textContent = t('Execution failed. Showing the previous result. Reload to retry.',
                             '実行失敗。前回の結果を表示中です。再読み込みしてください。');
      console.error(error);
    } finally {
      if (token === pending) result.setAttribute('aria-busy','false');
    }
  }

  for (const box of all('input[name=scope]')) box.checked = box.value === query.get('scope');
  if (!$('input[name=scope]:checked')) $('input[value=both]').checked = true;
  if (files.some(b => b.dataset.file === query.get('file'))) file = query.get('file');
  else if (home && (scope() !== 'both' || query.get('tab') === 'diff')) file = 'compare';

  if (home) {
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

  function selectView(next) {
    view = next;
    render();
  }
  tabs.forEach(b => b.onclick = () => selectView(b.dataset.view));
  files.forEach(b => b.onclick = () => {
    file = b.dataset.file;
    showCode();
    syncLinks();
  });
  all('.demo input:not([type=number]), #pair').forEach(control => control.onchange = () => {
    if (control === pair) delete ms.dataset.override;
    execute();
  });
  ms.onchange = () => {
    if (!ms.reportValidity()) { ms.value = data.rows.find(r => r.id==='pay').time; return; }
    ms.dataset.override = '1';
    execute();
  };
  $('#reset').onclick = () => {
    all('.controls input[type=checkbox]').forEach(box => box.checked=false);
    $('input[value=both]').checked = true;
    pair.value = 'live-a';
    delete ms.dataset.override;
    lastEdit = 'set';
    saved = null;
    view = 'diff';
    file = 'compare';
    execute('reset');
  };
  if (attempts) {
    attempts.onchange = () => {
      if (!representable(attempts.valueAsNumber)) return attempts.reportValidity();
      lastEdit = 'set';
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
  if ([...pair.options].some(option => option.value===query.get('pair'))) pair.value = query.get('pair');
  if (query.has('ms')) {
    ms.value = query.get('ms');
    if (ms.validity.valid) ms.dataset.override = '1';
  }
  $('#reversed').checked = query.get('reversed')==='1';
  $('#compact').checked = query.get('compact')==='1';
  if (tabs.some(b => b.dataset.view===query.get('tab'))) view=query.get('tab');
  execute();
})();
