const icons = {
  check:'<path d="m20 6-11 11-5-5"/>', play:'<path d="m7 4 14 8-14 8Z"/>',
  bug:'<rect x="7" y="7" width="10" height="13" rx="5"/><path d="m8 2 2 3m4 0 2-3M12 20V11M2 12h5m10 0h5M3 5l4 4m10 0 4-4M3 19l4-4m10 0 4 4"/>',
  folder:'<path d="M2 18V6a2 2 0 0 1 2-2h4l2 2h10a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2Z"/>',
  save:'<path d="M19 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h10l6 6v10a2 2 0 0 1-2 2ZM7 3v6h10M7 21v-8h10v8"/>',
  code:'<path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8ZM14 2v6h6m-10 4-2 2 2 2m4-4 2 2-2 2"/>',
  terminal:'<path d="m5 7 5 5-5 5m8 0h6"/>', warning:'<path d="M10.3 3.9 2.7 18A2 2 0 0 0 4.5 21h15a2 2 0 0 0 1.8-3l-7.6-14.1a2 2 0 0 0-3.4 0ZM12 9v4m0 4h.01"/>',
  trash:'<path d="M3 6h18M8 6V4h8v2m3 0-1 14H6L5 6m5 4v6m4-6v6"/>',
  scan:'<path d="M4 7V4h3m10 0h3v3m0 10v3h-3M7 20H4v-3m4-5h8m-4-4v8"/>',
  continue:'<path d="m4 5 9 7-9 7Zm11 0 7 7-7 7"/>',
  step:'<path d="m4 5 10 7-10 7Zm14 0v14"/>', stop:'<rect x="5" y="5" width="14" height="14" rx="2"/>'
};
const icon = name => `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${icons[name]}</svg>`;
const $ = id => document.getElementById(id);
const editor = $('source'), highlight = $('highlight'), gutter = $('line-numbers');
const key = 'kside.draft.v1';
const samples = {
  'fibonacci.ks': `// Fibonacci sequence
def fib(n) {
    if n < 2 {
        return n
    }
    return fib(n - 1) + fib(n - 2)
}

var input = 6
var answer = fib(input)
print(answer)
answer
`,
  'closures.ks': `// The function keeps its own lexical environment.
def counter(start) {
    var value = start
    return func() {
        value += 1
        return value
    }
}

var next = counter(40)
print(next(), next())
`,
  'gcd.ks': `// Euclid's algorithm
def gcd(a, b) {
    while b != 0 {
        var remainder = a % b
        a = b
        b = remainder
    }
    return a
}

print(gcd(1071, 462))
`,
  'collections.ks': `var stats = {
    'passed': [1, 1, 1],
    'failed': [],
}

print(len(stats['passed']), len(stats['failed']))
`
};

let name, pane = 'bytecode', session = null, snapshot = null, inspection = null, problem = null;
let busy = false, revision = 0, inspectionId = 0, timer;
const breaks = new Set();
const esc = text => String(text ?? '').replace(/[&<>"']/g, ch => ({
  '&':'&amp;', '<':'&lt;', '>':'&gt;', '"':'&quot;', "'":'&#39;'
})[ch]);
const table = (columns, rows) => `<table class="listing"><thead><tr>${columns.map(x => '<th scope="col">' + esc(x) + '</th>').join('')}</tr></thead><tbody>${rows.join('')}</tbody></table>`;
const empty = text => '<p class="placeholder">' + esc(text) + '</p>';
const row = (cells, line = 0, column = 1, active = false, operation = -1) => {
  const location = line ? ` data-line="${line}" data-column="${column || 1}"` : '';
  return '<tr' + location + (active ? ' class="now"' : '') + '>' + cells.map((cell, i) =>
    (i === operation ? '<td class="op">' : '<td>') + esc(cell) + '</td>').join('') + '</tr>';
};

async function request(path, data) {
  const response = await fetch('/api/' + path, {
    method:'POST', headers:{'Content-Type':'application/json','X-KsIDE':'local'}, body:JSON.stringify(data)
  });
  if (!response.ok) throw new Error(`Request failed (${response.status}).`);
  return response.json();
}

function status(message, fail = false) {
  $('status').lastElementChild.textContent = message;
  $('status').classList.toggle('fault', fail);
}

function scrollEditor() {
  highlight.scrollTop = editor.scrollTop;
  highlight.scrollLeft = editor.scrollLeft;
  gutter.style.transform = `translateY(${-editor.scrollTop}px)`;
}

function renderGutter() {
  gutter.innerHTML = editor.value.split('\n').map((_, i) => {
    const line = i + 1;
    const classes = [breaks.has(line) ? 'breakpoint' : '', snapshot?.line === line ? 'active' : '', problem?.line === line ? 'problem' : ''].join(' ');
    return `<button data-break="${line}" class="${classes}" aria-pressed="${breaks.has(line)}" aria-label="Breakpoint at line ${line}" title="Toggle breakpoint">${line}</button>`;
  }).join('');
  scrollEditor();
}

function renderSource() {
  const lex = /\/\*[\s\S]*?(?:\*\/|$)|\/\/[^\n]*|"(?:\\.|[^"\\\n])*"?|'(?:\\.|[^'\\\n])*'?|\b(?:def|var|return|if|else|other|while|for|foreach|in|break|continue|match|when|default|func|class|try|catch|using|throw|assert|true|false|null|and|or|not)\b|\b(?:0[xob][\da-fA-F]+|\d+(?:\.\d+)?)\b|\b[A-Za-z_]\w*(?=\()/g;
  let html = '', offset = 0;
  for (const match of editor.value.matchAll(lex)) {
    const text = match[0];
    const color = text.startsWith('/') ? 'comment' : /^['"]/.test(text) ? 'str' : /^\d/.test(text) ? 'num'
      : editor.value[match.index + text.length] === '(' && !/^(if|while|for|foreach|func)$/.test(text) ? 'fn' : 'kw';
    html += esc(editor.value.slice(offset, match.index)) + `<span class="${color}">${esc(text)}</span>`;
    offset = match.index + text.length;
  }
  highlight.firstElementChild.innerHTML = html + esc(editor.value.slice(offset)) + '\n';
  renderGutter();
}

function cursor() {
  const prefix = editor.value.slice(0, editor.selectionStart).split('\n');
  $('cursor').textContent = `Ln ${prefix.length}, Col ${prefix.at(-1).length + 1}`;
}

function jump(line, column) {
  const lines = editor.value.split('\n');
  if (line < 1 || line > lines.length) return;
  const start = lines.slice(0, line - 1).reduce((total, text) => total + text.length + 1, 0);
  const offset = start + Math.min(lines[line - 1].length, Math.max(0, (column || 1) - 1));
  editor.focus({preventScroll:true});
  editor.setSelectionRange(offset, offset);
  if ((line - 1) * 23 < editor.scrollTop || line * 23 > editor.scrollTop + editor.clientHeight - 25)
    editor.scrollTop = Math.max(0, (line - 4) * 23);
  cursor();
}

function renderProblems() {
  $('problem-count').textContent = problem ? '1' : '0';
  $('problems').innerHTML = problem ?
    `<button data-line="${problem.line || 0}" data-column="${problem.column || 1}">${esc(problem.code)} · ${problem.line || '–'}:${problem.column || '–'} · ${esc(problem.message)}</button>` : 'No problems.';
  renderGutter();
}

function renderInspector() {
  const target = $('inspection');
  if (pane === 'vm') {
    const section = (title, cols, rows, fallback) =>
      '<section class="vm-section"><h3 class="vm-title">' + title + '</h3>' + (rows.length ? table(cols, rows) : empty(fallback)) + '</section>';
    target.innerHTML = snapshot ?
      section(`Call stack · ${snapshot.steps} instructions`, ['Frame','IP','Line'], snapshot.frames.map(f => row([f.name,f.offset,f.line], f.line)), 'No active frames.') +
      section('Operands', ['Slot','Value'], snapshot.stack.map((v,i) => row([i,v])), 'Empty stack.') +
      section('Bindings', ['Name','Value','Scope'], snapshot.bindings.map(v => row([v.name,v.value,v.scope])), 'No local bindings.') +
      (snapshot.finished ? section('Result',['Value'],[row([snapshot.result])],'') : '') : empty('No debug session.');
    return;
  }
  if (!inspection) { target.innerHTML = empty('Checking source…'); return; }
  if (pane === 'tokens') {
    const rows = inspection.tokens.map(t => row([t.line + ':' + t.column,t.kind,t.text],t.line,t.column));
    target.innerHTML = rows.length ? table(['Line','Kind','Text'],rows) : empty('No tokens.');
  } else if (pane === 'ast') {
    const rows = inspection.syntax.map(n => row([n.line || '', '│ '.repeat(Math.min(n.depth, 12)) + n.kind,n.text],n.line,n.column));
    target.innerHTML = rows.length ? table(['Line','Node','Value'],rows) : empty('No syntax tree.');
  } else {
    let chunk = -1;
    const frame = snapshot?.frames[0];
    const rows = inspection.bytecode.map(item => {
      let label = '';
      if (item.chunk !== chunk) {
        chunk = item.chunk;
        label = `<tr class="chunk"><td colspan="4">${esc(item.function)} &nbsp;#${chunk}</td></tr>`;
      }
      return label + row([String(item.offset).padStart(3,'0'),item.operation,item.operand,item.line || ''], item.line, 1,
        frame?.chunk === item.chunk && frame.offset === item.offset, 1);
    });
    target.innerHTML = rows.length ? table(['IP','Instruction','Operand','Line'],rows)
      : empty(inspection.problem?.message || 'No instructions.');
    const active = target.querySelector('tr.now');
    if (active && (active.offsetTop < target.scrollTop + 30 || active.offsetTop > target.scrollTop + target.clientHeight - 35))
      target.scrollTop = Math.max(0, active.offsetTop - 70);
  }
}

function show(id, inspector) {
  const tabs = $(inspector ? 'inspect-tabs' : 'console-tabs').querySelectorAll('[data-pane]');
  for (const tab of tabs) tab.setAttribute('aria-pressed', tab.dataset.pane === id);
  if (inspector) {
    pane = id;
    $('inspection').scrollTop = 0;
    renderInspector();
  } else for (const node of ['output','problems','input']) $(node).hidden = node !== id;
}

function controls(waiting) {
  busy = waiting;
  for (const id of ['run','debug','check','engine','open']) $(id).disabled = busy;
  for (const id of ['step','continue','stop']) $(id).disabled = busy || !session;
}

async function inspect(explicit = false) {
  const id = ++inspectionId, version = revision;
  $('inspect-state').textContent = 'Checking';
  try {
    const report = await request('inspect', {source:editor.value});
    if (id !== inspectionId || version !== revision) return;
    inspection = report;
    problem = report.problem;
    $('inspect-state').textContent = problem ? (problem.code === 'KS3001' ? 'AST only' : 'Source error') : `${report.bytecode.length} instructions`;
    if (explicit) {
      status(problem ? problem.code : 'Syntax checked', Boolean(problem));
      if (problem) show('problems', false);
    }
    renderProblems();
    renderInspector();
  } catch (error) {
    if (id !== inspectionId) return;
    $('inspect-state').textContent = 'Unavailable';
    status(error.message, true);
  }
}

async function stop(quiet = false) {
  const previous = session;
  session = snapshot = null;
  renderInspector();
  renderGutter();
  if (!busy) controls(false);
  if (previous) {
    try { await request('debug',{action:'stop',session:previous}); }
    catch (error) { if (!quiet) status(error.message, true); return; }
  }
  if (!quiet) status('Debugging stopped');
}

function changed() {
  revision++;
  if (session || snapshot) void stop(true);
  const count = editor.value.split('\n').length;
  for (const line of breaks) if (line > count) breaks.delete(line);
  problem = null;
  renderSource();
  renderProblems();
  cursor();
  try {
    localStorage.setItem(key, JSON.stringify({name,source:editor.value}));
    $('saved-state').textContent = 'Saved locally';
  } catch { $('saved-state').textContent = 'Unsaved'; }
  clearTimeout(timer);
  timer = setTimeout(inspect, 270);
}

function openBuffer(filename, source) {
  if (busy) return;
  if (source.length > editor.maxLength) { status('File exceeds 24,000 characters', true); return; }
  name = filename;
  breaks.clear();
  editor.value = source;
  editor.scrollTop = editor.scrollLeft = 0;
  editor.setSelectionRange(0,0);
  $('output').textContent = '';
  for (const id of ['workspace-file','file-tab']) $(id).innerHTML = icon('code') + '<span>' + esc(name) + '</span>';
  changed();
}

async function execute(action) {
  if (busy) return;
  const version = revision;
  controls(true);
  if (action === 'run' || action === 'start') await stop(true);
  clearTimeout(timer);
  inspectionId++;
  status(action === 'start' ? 'Starting VM' : 'Executing');
  const started = performance.now();
  try {
    const reply = await request(action === 'run' ? 'run' : 'debug', {
      source:editor.value, input:$('input').value, engine:$('engine').value, session, action, breakpoints:[...breaks]
    });
    if (revision !== version) {
      if (reply.session) void request('debug',{action:'stop',session:reply.session}).catch(() => {});
      return;
    }
    session = reply.session;
    snapshot = reply.snapshot;
    $('output').textContent = reply.output ?? '';
    problem = reply.problem;
    renderProblems();
    if (action === 'start' && snapshot) show('vm', true);
    else renderInspector();
    if (problem) {
      show('problems',false);
      status(`${problem.code} · ${problem.line ? 'Line ' + problem.line : 'Execution failed'}`,true);
    } else if (session) {
      status(`Paused · Line ${snapshot.line} · ${snapshot.steps} instructions`);
    } else {
      show('output',false);
      const result = reply.result === null ? '' : ' · ' + reply.result.slice(0, 26);
      status(`Completed · ${Math.round(performance.now() - started)} ms${result}`);
    }
  } catch (error) {
    session = null;
    status(error.message,true);
  } finally { controls(false); }
}

function download() {
  const url = URL.createObjectURL(new Blob([editor.value], {type:'text/plain;charset=utf-8'}));
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.download = name;
  anchor.click();
  setTimeout(() => URL.revokeObjectURL(url),1000);
}

for (const node of document.querySelectorAll('button[data-icon],h2[data-icon]'))
  node.insertAdjacentHTML('afterbegin',icon(node.dataset.icon));
$('open').onclick = () => $('file-picker').click();
$('file-picker').onchange = async ({target}) => {
  const file = target.files[0];
  if (file) openBuffer(file.name, await file.text());
  target.value = '';
};
$('save').onclick = download;
$('check').onclick = () => { clearTimeout(timer); void inspect(true); };
$('run').onclick = () => execute('run');
$('debug').onclick = async () => {
  $('engine').value = 'vm';
  await inspect();
  await execute('start');
};
$('continue').onclick = () => execute('continue');
$('step').onclick = () => execute('step');
$('stop').onclick = () => stop();
$('clear').onclick = () => { $('output').textContent = ''; };
$('examples').innerHTML = Object.keys(samples).map(label =>
  `<button class="file" data-example="${label}">${icon('code')}${label}</button>`).join('');
$('examples').onclick = event => {
  const example = event.target.closest('[data-example]')?.dataset.example;
  if (example) openBuffer(example,samples[example]);
};
for (const [id, isInspector] of [['console-tabs',false],['inspect-tabs',true]])
  $(id).onclick = event => { const item = event.target.closest('[data-pane]'); if (item) show(item.dataset.pane,isInspector); };
for (const id of ['inspection','problems'])
  $(id).onclick = event => { const item = event.target.closest('[data-line]'); if (item) jump(+item.dataset.line,+item.dataset.column); };
gutter.onclick = event => {
  const line = Number(event.target.closest('button')?.dataset.break);
  if (!line) return;
  if (breaks.has(line)) breaks.delete(line); else breaks.add(line);
  renderGutter();
  gutter.querySelector(`[data-break="${line}"]`)?.focus({preventScroll:true});
};
editor.addEventListener('input',changed);
editor.addEventListener('scroll',scrollEditor);
editor.addEventListener('keydown', event => {
  if (event.key !== 'Enter' || event.ctrlKey || event.metaKey || event.altKey) return;
  const start = editor.selectionStart;
  const line = editor.value.slice(0,start).split('\n').at(-1);
  const indent = line.match(/^\s*/)[0];
  const deeper = line.trimEnd().endsWith('{') ? '    ' : '';
  if (!indent && !deeper) return;
  const insertion = '\n' + indent + deeper;
  if (editor.value.length - (editor.selectionEnd - start) + insertion.length > editor.maxLength) return;
  event.preventDefault();
  editor.setRangeText(insertion,start,editor.selectionEnd,'end');
  changed();
});
for (const event of ['keyup','click','select']) editor.addEventListener(event,cursor);
document.addEventListener('keydown', event => {
  if ((event.ctrlKey || event.metaKey) && event.key === 'Enter') { event.preventDefault(); void execute('run'); }
  else if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') { event.preventDefault(); download(); }
  else if (event.key === 'F10' && session) { event.preventDefault(); void execute('step'); }
});

let draft;
try { draft = JSON.parse(localStorage.getItem(key)); } catch { }
openBuffer(typeof draft?.name === 'string' ? draft.name : 'fibonacci.ks',
  typeof draft?.source === 'string' && draft.source.length <= editor.maxLength ? draft.source : samples['fibonacci.ks']);
