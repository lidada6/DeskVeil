// DeskVeil Launcher · 渲染层
const $ = (id) => document.getElementById(id);

let state = null;
let config = null;
let currentCat = 'desktop';
let query = '';
let selected = -1;
let visibleItems = [];

/* ---------- 初始化 ---------- */
async function boot() {
  config = await dv.getConfig();
  applyConfig();
  state = await dv.getState();
  if (state && state.categories && state.categories.length) currentCat = state.categories[0].id;
  render();
  dv.onState((s) => { state = s; render(); });
  dv.onConfig((c) => { config = c; applyConfig(); });
  dv.onBackdrop((d) => applyBackdrop(d));
  dv.getBackdrop().then((d) => { if (d) applyBackdrop(d); });
}

function applyBackdrop(d) {
  if (!d || !d.url) return;
  const root = document.documentElement.style;
  root.setProperty('--bd', 'url("' + d.url + '")');
  root.setProperty('--bd-w', (d.screenW || innerWidth) + 'px');
  root.setProperty('--bd-h', (d.screenH || innerHeight) + 'px');
  root.setProperty('--bd-x', -(d.x || 0) + 'px');
  root.setProperty('--bd-y', -(d.y || 0) + 'px');
  document.body.classList.add('has-backdrop');
}

function applyConfig() {
  document.body.classList.toggle('theme-dark', config.theme !== 'light');
  document.body.classList.toggle('theme-light', config.theme === 'light');
  document.documentElement.style.setProperty('--alpha', (config.opacity ?? 0.72).toString());
  document.documentElement.style.setProperty('--icon', (config.iconSize ?? 84) + 'px');
  $('lblIcon').textContent = (config.iconSize ?? 84) + ' px';
  $('lblAlpha').textContent = Math.round((config.opacity ?? 0.72) * 100) + '%';
  $('rngIcon').value = config.iconSize ?? 84;
  $('rngAlpha').value = Math.round((config.opacity ?? 0.72) * 100);
  $('switchAuto').classList.toggle('on', !!config.autoStart);
  document.querySelectorAll('#themeSeg button').forEach((b) => {
    b.classList.toggle('on', b.dataset.theme === (config.theme || 'dark'));
  });
}

/* ---------- 渲染 ---------- */
function render() {
  if (!state) return;
  renderCats();
  renderGrid();
  renderStatus();
}

function renderCats() {
  const box = $('cats');
  box.innerHTML = '';
  state.categories.forEach((c) => {
    const btn = document.createElement('button');
    btn.className = 'cat' + (c.id === currentCat && !query ? ' on' : '');
    btn.innerHTML =
      '<span class="cat-dot"></span>' +
      '<span class="cat-name"></span>' +
      '<span class="cat-num"></span>';
    btn.querySelector('.cat-name').textContent = c.name;
    btn.querySelector('.cat-num').textContent = c.items.length;
    btn.onclick = () => {
      currentCat = c.id;
      query = '';
      $('search').value = '';
      selected = -1;
      render();
    };
    btn.oncontextmenu = (e) => {
      e.preventDefault();
      if (c.id === 'desktop') return toast('「桌面」分类跟随真实桌面，不能删除');
      showMenu(e.clientX, e.clientY, [
        { label: '重命名分类', onClick: () => renameCat(c) },
        { label: '删除分类', danger: true, onClick: () => delCat(c) }
      ]);
    };
    box.appendChild(btn);
  });
}

function renderGrid() {
  const grid = $('grid');
  grid.innerHTML = '';

  const cat = state.categories.find((c) => c.id === currentCat) || state.categories[0];
  let items;
  if (query) {
    const q = query.toLowerCase();
    items = [];
    state.categories.forEach((c) => c.items.forEach((i) => {
      const hay = (i.name + ' ' + i.target).toLowerCase();
      if (hay.includes(q)) items.push(i);
    }));
    $('catTitle').textContent = '搜索结果';
    $('catCount').textContent = items.length + ' 项';
  } else {
    items = cat ? cat.items : [];
    $('catTitle').textContent = cat ? cat.name : '';
    $('catCount').textContent = items.length + ' 项';
  }
  visibleItems = items;

  items.forEach((item, idx) => {
    const tile = document.createElement('button');
    tile.className = 'tile' + (item.missing ? ' missing' : '') + (idx === selected ? ' on' : '');
    const img = document.createElement('img');
    img.src = item.iconUrl || '';
    img.draggable = false;
    const name = document.createElement('span');
    name.className = 'name';
    name.textContent = item.name;
    tile.appendChild(img);
    tile.appendChild(name);
    tile.onclick = () => { selected = idx; renderGrid(); };
    tile.ondblclick = () => open(item);
    tile.oncontextmenu = (e) => { e.preventDefault(); selected = idx; renderGrid(); tileMenu(e, item); };
    grid.appendChild(tile);
  });

  $('empty').hidden = items.length > 0;
}

function renderStatus() {
  const hidden = !!state.iconsHidden;
  $('statusText').textContent = hidden ? '桌面图标：已隐藏' : '桌面图标：显示中';
  $('dot').classList.toggle('hidden-state', hidden);
  $('switch').classList.toggle('on', hidden);
}

/* ---------- 动作 ---------- */
async function open(item) {
  if (!item) return;
  const res = await dv.launch(item.target, item.args);
  if (res && res.ok === false) toast('打不开：' + (res.error || '未知错误'));
  else { await flush(); }
}

async function flush() {
  // 打开后把窗口收起来，避免挡着新程序
  setTimeout(() => dv.hide(), 260);
}

async function toggleIcons() {
  state = await dv.toggleIcons();
  render();
  toast(state.iconsHidden ? '桌面图标已隐藏' : '桌面图标已显示');
}

function tileMenu(e, item) {
  const cat = state.categories.find((c) => c.items.includes(item));
  const others = state.categories.filter((c) => c !== cat);
  const entries = [
    { label: '打开', onClick: () => open(item) },
    { label: '打开所在位置', onClick: () => dv.reveal(item.target) },
    { label: '重命名', onClick: () => renameItem(item) }
  ];
  if (others.length) entries.push({ label: '移到分类', sub: others, onClick: null, isMove: true, item });
  entries.push({ label: '从分类移除', danger: true, onClick: () => removeItem(item) });
  showMenu(e.clientX, e.clientY, entries);
}

async function removeItem(item) {
  state = await dv.removeItem(item.id);
  render();
  toast('已移除');
}

async function renameItem(item) {
  const name = await promptText('重命名', item.name);
  if (!name) return;
  state = await dv.renameItem(item.id, name);
  render();
}

async function renameCat(cat) {
  const name = await promptText('重命名分类', cat.name);
  if (!name) return;
  state = await dv.renameCat(cat.id, name);
  render();
}

async function delCat(cat) {
  state = await dv.delCat(cat.id);
  if (!state.categories.find((c) => c.id === currentCat)) currentCat = state.categories[0].id;
  render();
  toast('分类已删除');
}

async function addFiles() {
  const files = await dv.pickFiles();
  if (files.length) await addPaths(files);
}

async function addFolder() {
  const dirs = await dv.pickFolder();
  if (dirs.length) await addPaths(dirs);
}

async function addPaths(paths) {
  state = await dv.addPaths(currentCat, paths);
  render();
  toast('已添加 ' + paths.length + ' 项');
}

/* ---------- 简易输入框（避免用 prompt 在 Electron 里被禁用） ---------- */
function promptText(title, initial) {
  return new Promise((resolve) => {
    const box = document.createElement('div');
    box.className = 'ctxmenu';
    box.style.cssText = 'position:fixed;left:50%;top:34%;transform:translate(-50%,0);min-width:300px;padding:16px;';
    box.innerHTML = '<div style="font-size:13px;margin-bottom:10px;opacity:.8"></div>';
    box.firstChild.textContent = title;
    const input = document.createElement('input');
    input.value = initial || '';
    input.style.cssText = 'width:100%;height:34px;border-radius:9px;border:1px solid var(--stroke-strong);background:var(--input);color:var(--text);padding:0 10px;font-family:inherit;font-size:13px;outline:none;';
    const row = document.createElement('div');
    row.style.cssText = 'display:flex;gap:8px;justify-content:flex-end;margin-top:12px;';
    const ok = document.createElement('button');
    ok.textContent = '确定';
    ok.className = 'pill-btn';
    const cancel = document.createElement('button');
    cancel.textContent = '取消';
    cancel.className = 'pill-btn';
    row.appendChild(cancel);
    row.appendChild(ok);
    box.appendChild(input);
    box.appendChild(row);
    document.body.appendChild(box);
    input.focus();
    input.select();
    const done = (v) => { box.remove(); resolve(v); };
    ok.onclick = () => done(input.value.trim());
    cancel.onclick = () => done(null);
    input.onkeydown = (e) => {
      if (e.key === 'Enter') done(input.value.trim());
      if (e.key === 'Escape') done(null);
    };
  });
}

/* ---------- 右键菜单 ---------- */
function showMenu(x, y, entries) {
  const menu = $('ctxmenu');
  menu.innerHTML = '';
  entries.forEach((entry) => {
    if (entry.isMove) {
      entry.sub.forEach((c) => {
        const b = document.createElement('button');
        b.textContent = '→ ' + c.name;
        b.onclick = async () => {
          hideMenu();
          const owner = state.categories.find((cc) => cc.items.includes(entry.item));
          if (owner) state = await dv.moveItem(entry.item.id, c.id);
          render();
        };
        menu.appendChild(b);
      });
      const hr = document.createElement('hr');
      menu.appendChild(hr);
      return;
    }
    const b = document.createElement('button');
    b.textContent = entry.label;
    if (entry.danger) b.className = 'danger';
    b.onclick = () => { hideMenu(); entry.onClick && entry.onClick(); };
    menu.appendChild(b);
  });
  menu.hidden = false;
  const rect = menu.getBoundingClientRect();
  menu.style.left = Math.min(x, window.innerWidth - rect.width - 12) + 'px';
  menu.style.top = Math.min(y, window.innerHeight - rect.height - 12) + 'px';
}

function hideMenu() { $('ctxmenu').hidden = true; }

/* ---------- 提示 ---------- */
let toastTimer = null;
function toast(msg) {
  const el = $('toast');
  el.textContent = msg;
  el.classList.add('show');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => el.classList.remove('show'), 1600);
}

/* ---------- 事件绑定 ---------- */
$('btnMin').onclick = () => dv.min();
$('btnClose').onclick = () => dv.hide();
$('switch').onclick = toggleIcons;
$('btnAdd').onclick = (e) => {
  const r = e.currentTarget.getBoundingClientRect();
  showMenu(r.left - 90, r.bottom + 8, [
    { label: '添加文件…', onClick: addFiles },
    { label: '添加文件夹…', onClick: addFolder }
  ]);
};
$('btnAddCat').onclick = async () => {
  const name = await promptText('新建分类', '新分类');
  if (!name) return;
  state = await dv.addCat(name);
  currentCat = state.categories[state.categories.length - 1].id;
  render();
};
$('btnRescan').onclick = async () => {
  state = await dv.rescan();
  render();
  toast('已重新扫描桌面');
};
$('btnSettings').onclick = () => $('drawer').classList.toggle('open');
$('btnDrawerClose').onclick = () => $('drawer').classList.remove('open');

$('rngIcon').oninput = (e) => {
  config.iconSize = Number(e.target.value);
  applyConfig();
  dv.setConfig({ iconSize: config.iconSize });
};
$('rngAlpha').oninput = (e) => {
  config.opacity = Number(e.target.value) / 100;
  applyConfig();
  dv.setConfig({ opacity: config.opacity });
};
document.querySelectorAll('#themeSeg button').forEach((b) => {
  b.onclick = () => {
    config.theme = b.dataset.theme;
    applyConfig();
    dv.setConfig({ theme: config.theme });
  };
});
$('switchAuto').onclick = () => {
  config.autoStart = !config.autoStart;
  applyConfig();
  dv.setConfig({ autoStart: config.autoStart });
  toast(config.autoStart ? '已设置开机自启' : '已取消开机自启');
};

const searchInput = $('search');
searchInput.oninput = (e) => {
  query = e.target.value.trim();
  selected = -1;
  render();
};

document.addEventListener('click', (e) => {
  if (!$('ctxmenu').contains(e.target)) hideMenu();
});

document.addEventListener('keydown', (e) => {
  if (e.key === 'Escape') {
    if (!$('ctxmenu').hidden) return hideMenu();
    if (query) { query = ''; searchInput.value = ''; render(); return; }
    dv.hide();
    return;
  }
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
    e.preventDefault();
    searchInput.focus();
    searchInput.select();
    return;
  }
  if (!visibleItems.length) return;
  if (e.key === 'ArrowRight' || e.key === 'ArrowDown' || e.key === 'Tab') {
    e.preventDefault();
    selected = Math.min(visibleItems.length - 1, selected + 1);
    renderGrid();
    scrollSelectedIntoView();
  } else if (e.key === 'ArrowLeft' || e.key === 'ArrowUp') {
    e.preventDefault();
    selected = Math.max(0, selected - 1);
    renderGrid();
    scrollSelectedIntoView();
  } else if (e.key === 'Enter') {
    e.preventDefault();
    if (selected >= 0) open(visibleItems[selected]);
    else if (visibleItems[0]) open(visibleItems[0]);
  }
});

function scrollSelectedIntoView() {
  const tiles = document.querySelectorAll('.tile');
  const t = tiles[selected];
  if (t) t.scrollIntoView({ block: 'nearest' });
}

/* 拖文件进窗口 */
document.addEventListener('dragover', (e) => { e.preventDefault(); });
document.addEventListener('drop', async (e) => {
  e.preventDefault();
  const files = Array.from(e.dataTransfer.files || []).map((f) => f.path).filter(Boolean);
  if (files.length) await addPaths(files);
});

boot();
