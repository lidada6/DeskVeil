// DeskVeil Launcher · 主进程
const { app, BrowserWindow, ipcMain, globalShortcut, Tray, Menu, shell, screen, desktopCapturer } = require('electron');
const path = require('path');
const fs = require('fs');
const { execFile, spawn } = require('child_process');

const CORE = app.isPackaged
  ? path.join(process.resourcesPath, 'core', 'DeskVeilCore.exe')
  : path.join(__dirname, 'core', 'DeskVeilCore.exe');

const CFG_DIR = path.join(app.getPath('appData'), 'DeskVeilLauncher');
const CFG_FILE = path.join(CFG_DIR, 'ui.json');
const BACKDROP = path.join(CFG_DIR, 'backdrop.jpg');
const LOG_FILE = path.join(app.getPath('temp'), 'deskveil-main.log');

function log(...args) {
  try { fs.appendFileSync(LOG_FILE, new Date().toISOString() + '  ' + args.join(' ') + '\n'); } catch { }
}

let win = null;
let tray = null;
let guard = null;
let quitting = false;

const defaultConfig = {
  iconSize: 84,
  opacity: 0.72,
  theme: 'dark',
  autoStart: false,
  startHidden: false
};
let config = Object.assign({}, defaultConfig);

function loadConfig() {
  try {
    const raw = fs.readFileSync(CFG_FILE, 'utf8');
    config = Object.assign({}, defaultConfig, JSON.parse(raw));
  } catch {
    config = Object.assign({}, defaultConfig);
  }
}

function saveConfig() {
  try {
    fs.mkdirSync(CFG_DIR, { recursive: true });
    fs.writeFileSync(CFG_FILE, JSON.stringify(config, null, 2), 'utf8');
  } catch (e) { /* ignore */ }
}

function runCore(args) {
  return new Promise((resolve) => {
    execFile(CORE, args, { encoding: 'utf8', windowsHide: true, maxBuffer: 1024 * 1024 * 32 }, (err, stdout) => {
      if (err && !stdout) return resolve({ ok: false, error: err.message });
      try {
        resolve(JSON.parse(stdout.trim().split('\n').pop()));
      } catch (e) {
        resolve({ ok: false, error: 'core output parse failed' });
      }
    });
  });
}

function toFileUrl(p) {
  if (!p) return '';
  return 'file:///' + p.replace(/\\/g, '/').split('/').map(encodeURIComponent).join('/');
}

function decorate(state) {
  if (!state || !state.categories) return state;
  state.categories.forEach((c) => {
    c.items.forEach((i) => { i.iconUrl = toFileUrl(i.icon); });
  });
  return state;
}

function createWindow() {
  win = new BrowserWindow({
    width: 1060,
    height: 700,
    minWidth: 900,
    minHeight: 580,
    show: false,
    frame: false,
    transparent: true,
    backgroundColor: '#00000000',
    roundedCorners: false,
    hasShadow: true,
    resizable: true,
    skipTaskbar: false,
    title: 'DeskVeil Launcher',
    icon: path.join(__dirname, 'assets', 'icon.ico'),
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
      spellcheck: false
    }
  });

  win.loadFile(path.join(__dirname, 'renderer', 'index.html'));

  win.webContents.on('did-finish-load', () => log('did-finish-load'));
  win.webContents.on('did-fail-load', (e, code, desc) => log('did-fail-load', code, desc));
  win.webContents.on('console-message', (e, level, message, line, source) => log('console:', level, message, '@', line));
  win.webContents.on('render-process-gone', (e, d) => log('render-gone', JSON.stringify(d)));

  win.once('ready-to-show', async () => {
    log('ready-to-show, argv=' + JSON.stringify(process.argv), 'startHidden=' + config.startHidden);
    await grabBackdrop();
    const shotArg = process.argv.find((a) => a.startsWith('--shot='));
    const execArg = process.argv.find((a) => a.startsWith('--exec='));
    if (shotArg) {
      const out = shotArg.slice(7);
      win.show();
      setTimeout(async () => {
        if (execArg && !app.isPackaged) {
          try {
            const code = fs.readFileSync(execArg.slice(7), 'utf8');
            await win.webContents.executeJavaScript(code);
            await new Promise((r) => setTimeout(r, 700));
          } catch (err) { log('exec error ' + err.message); }
        }
        try {
          const img = await win.webContents.capturePage();
          fs.writeFileSync(out, img.toPNG());
          log('shotsaved ' + out);
        } catch (err) { log('shot error ' + err.message); }
        quitting = true;
        app.quit();
      }, 2600);
    } else if (!process.argv.includes('--min') && !config.startHidden) {
      win.show();
      log('win.show called');
    }
  });

  win.on('moved', () => {
    try {
      const display = screen.getDisplayMatching(win.getBounds());
      pushBackdrop(display);
    } catch { }
  });

  win.on('close', (e) => {
    if (!quitting) {
      e.preventDefault();
      win.hide();
    }
  });

  win.on('closed', () => { win = null; });
}

let lastBackdrop = null;

function pushBackdrop(display) {
  if (!win || win.isDestroyed() || !lastBackdrop) return;
  const b = win.getBounds();
  const s = display.scaleFactor || 1;
  lastBackdrop = {
    url: toFileUrl(BACKDROP) + '?v=' + Date.now(),
    screenW: Math.round(display.bounds.width * s),
    screenH: Math.round(display.bounds.height * s),
    x: Math.round((b.x - display.bounds.x) * s),
    y: Math.round((b.y - display.bounds.y) * s),
    scale: s
  };
  win.webContents.send('backdrop:set', lastBackdrop);
}

function wallpaperPath() {
  try {
    const out = require('child_process').execSync('reg query "HKCU\\Control Panel\\Desktop" /v WallPaper', { encoding: 'utf8', windowsHide: true });
    const m = out.match(/WallPaper\s+REG_SZ\s+(.+)/);
    return m ? m[1].trim() : '';
  } catch { return ''; }
}

function useWallpaperBackdrop(display) {
  const wp = wallpaperPath();
  if (!wp || !fs.existsSync(wp)) return false;
  const s = display.scaleFactor || 1;
  lastBackdrop = {
    url: toFileUrl(wp),
    screenW: Math.round(display.bounds.width * s),
    screenH: Math.round(display.bounds.height * s),
    x: 0, y: 0, scale: s
  };
  const b = win.getBounds();
  lastBackdrop.x = Math.round((b.x - display.bounds.x) * s);
  lastBackdrop.y = Math.round((b.y - display.bounds.y) * s);
  if (win && !win.isDestroyed()) win.webContents.send('backdrop:set', lastBackdrop);
  log('backdrop = wallpaper ' + wp);
  return true;
}

async function grabBackdrop(force) {
  if (!win || win.isDestroyed()) return;
  if (!force && win.isVisible()) return;
  const b0 = win.getBounds();
  const display0 = screen.getDisplayMatching(b0);
  if (process.env.DESKVEIL_BACKDROP === 'wallpaper') {
    if (useWallpaperBackdrop(display0)) return;
  }
  try {
    const b = win.getBounds();
    const display = screen.getDisplayMatching(b);
    const s = display.scaleFactor || 1;
    const sources = await desktopCapturer.getSources({
      types: ['screen'],
      thumbnailSize: {
        width: Math.round(display.bounds.width * s),
        height: Math.round(display.bounds.height * s)
      },
      fetchWindowIcons: false
    });
    if (!sources.length) return;
    const src = sources.find((x) => String(x.display_id) === String(display.id)) || sources[0];
    fs.mkdirSync(CFG_DIR, { recursive: true });
    fs.writeFileSync(BACKDROP, src.thumbnail.toJPEG(88));
    lastBackdrop = { url: toFileUrl(BACKDROP) };
    pushBackdrop(display);
    log('backdrop grabbed ' + display.bounds.width + 'x' + display.bounds.height + ' scale=' + s);
  } catch (e) {
    log('backdrop error ' + e.message);
    useWallpaperBackdrop(display0);
  }
}

function applyGlass() {
  if (!win || win.isDestroyed()) return;
  try {
    const buf = win.getNativeWindowHandle();
    const hwnd = buf.length >= 8 ? buf.readBigUInt64LE(0).toString() : buf.readUInt32LE(0).toString();
    const a = Math.round(Math.min(0.86, Math.max(0.3, config.opacity ?? 0.72)) * 255).toString(16).padStart(2, '0');
    const tint = a + '1A1814';
    runCore(['acrylic', hwnd, tint, 'acrylic']);
    log('glass applied hwnd=' + hwnd + ' tint=' + tint);
  } catch (e) { log('glass error ' + e.message); }
}

async function showWindow() {
  if (!win) return createWindow();
  if (win.isMinimized()) win.restore();
  if (!win.isVisible()) await grabBackdrop();
  win.show();
  win.focus();
}

function toggleWindow() {
  if (win && win.isVisible() && win.isFocused()) win.hide();
  else showWindow();
}

async function syncIconsState() {
  const state = decorate(await runCore(['state']));
  if (win && !win.isDestroyed()) win.webContents.send('state:changed', state);
  updateTray(state);
  return state;
}

async function toggleIcons() {
  await runCore(['icons', 'toggle']);
  return syncIconsState();
}

function buildTray() {
  const ico = path.join(__dirname, 'assets', 'icon.ico');
  tray = new Tray(fs.existsSync(ico) ? ico : path.join(__dirname, 'assets', 'icon.png'));
  tray.setToolTip('DeskVeil Launcher');
  tray.on('click', () => toggleWindow());
  refreshTrayMenu();
}

function refreshTrayMenu() {
  if (!tray) return;
  tray.setContextMenu(Menu.buildFromTemplate([
    { label: '打开启动器', click: () => showWindow() },
    { type: 'separator' },
    { label: '切换桌面图标', click: async () => { await toggleIcons(); } },
    { type: 'separator' },
    {
      label: '开机自动启动',
      type: 'checkbox',
      checked: config.autoStart,
      click: (item) => {
        config.autoStart = item.checked;
        applyAutoStart();
        saveConfig();
        if (win) win.webContents.send('config:changed', config);
      }
    },
    { type: 'separator' },
    { label: '退出', click: () => { quitting = true; app.quit(); } }
  ]));
}

function updateTray(state) {
  if (tray && state) {
    tray.setToolTip(state.iconsHidden ? 'DeskVeil · 桌面图标已隐藏' : 'DeskVeil · 桌面图标显示中');
  }
}

function applyAutoStart() {
  if (!app.isPackaged) return; // 开发模式下不写注册表，避免污染
  app.setLoginItemSettings({
    openAtLogin: config.autoStart,
    path: process.execPath,
    args: ['--min']
  });
}

function startGuard() {
  try {
    guard = spawn(CORE, ['guard'], { windowsHide: true, stdio: 'ignore' });
    guard.on('exit', () => { guard = null; });
  } catch { }
}

app.requestSingleInstanceLock();

app.whenReady().then(() => {
  loadConfig();
  createWindow();
  buildTray();
  startGuard();
  applyAutoStart();

  globalShortcut.register('Control+Alt+D', () => { toggleIcons(); });
  globalShortcut.register('Control+Alt+Space', () => { toggleWindow(); });

  ipcMain.handle('state:get', async () => decorate(await runCore(['state'])));
  ipcMain.handle('state:rescan', async () => decorate(await runCore(['rescan'])));
  ipcMain.handle('icons:toggle', async () => toggleIcons());
  ipcMain.handle('icons:set', async (e, hide) => {
    await runCore(['icons', hide ? 'hide' : 'show']);
    return syncIconsState();
  });
  ipcMain.handle('item:launch', async (e, target, args) => {
    const res = await runCore(args ? ['launch', target, args] : ['launch', target]);
    return res;
  });
  ipcMain.handle('item:reveal', async (e, target) => { await runCore(['reveal', target]); });
  ipcMain.handle('item:remove', async (e, id) => decorate(await runCore(['remove', id])));
  ipcMain.handle('item:rename', async (e, id, name) => decorate(await runCore(['rename', id, name])));
  ipcMain.handle('item:move', async (e, id, catId) => decorate(await runCore(['move', id, catId])));
  ipcMain.handle('cat:add', async (e, name) => decorate(await runCore(['catadd', name])));
  ipcMain.handle('cat:rename', async (e, id, name) => decorate(await runCore(['catrename', id, name])));
  ipcMain.handle('cat:del', async (e, id) => decorate(await runCore(['catdel', id])));
  ipcMain.handle('add:paths', async (e, catId, paths) => {
    for (const p of paths) await runCore(['add', catId, p]);
    return decorate(await runCore(['state']));
  });
  ipcMain.handle('open:external', async (e, url) => { shell.openExternal(url); });

  ipcMain.handle('config:get', () => config);
  ipcMain.handle('backdrop:get', () => lastBackdrop);
  ipcMain.handle('config:set', (e, patch) => {
    config = Object.assign({}, config, patch);
    saveConfig();
    if ('autoStart' in patch) { applyAutoStart(); refreshTrayMenu(); }
    if ('opacity' in patch) setTimeout(applyGlass, 60);
    return config;
  });
  ipcMain.handle('win:min', () => { if (win) win.minimize(); });
  ipcMain.handle('win:hide', () => { if (win) win.hide(); });
  ipcMain.handle('win:quit', () => { quitting = true; app.quit(); });
  ipcMain.handle('dlg:files', async () => {
    const { dialog } = require('electron');
    const r = await dialog.showOpenDialog(win, { properties: ['openFile', 'multiSelections'], title: '选择要加入的文件' });
    return r.canceled ? [] : r.filePaths;
  });
  ipcMain.handle('dlg:folder', async () => {
    const { dialog } = require('electron');
    const r = await dialog.showOpenDialog(win, { properties: ['openDirectory'], title: '选择要加入的文件夹' });
    return r.canceled ? [] : r.filePaths;
  });
});

app.on('second-instance', () => showWindow());
app.on('window-all-closed', () => { /* 常驻托盘 */ });
app.on('before-quit', () => {
  quitting = true;
  globalShortcut.unregisterAll();
  if (guard) { try { guard.kill(); } catch { } }
});
