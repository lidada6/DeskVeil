const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('dv', {
  getState: () => ipcRenderer.invoke('state:get'),
  rescan: () => ipcRenderer.invoke('state:rescan'),
  toggleIcons: () => ipcRenderer.invoke('icons:toggle'),
  setIcons: (hide) => ipcRenderer.invoke('icons:set', hide),
  launch: (target, args) => ipcRenderer.invoke('item:launch', target, args),
  reveal: (target) => ipcRenderer.invoke('item:reveal', target),
  removeItem: (id) => ipcRenderer.invoke('item:remove', id),
  renameItem: (id, name) => ipcRenderer.invoke('item:rename', id, name),
  moveItem: (id, catId) => ipcRenderer.invoke('item:move', id, catId),
  addCat: (name) => ipcRenderer.invoke('cat:add', name),
  renameCat: (id, name) => ipcRenderer.invoke('cat:rename', id, name),
  delCat: (id) => ipcRenderer.invoke('cat:del', id),
  addPaths: (catId, paths) => ipcRenderer.invoke('add:paths', catId, paths),
  pickFiles: () => ipcRenderer.invoke('dlg:files'),
  pickFolder: () => ipcRenderer.invoke('dlg:folder'),
  openExternal: (url) => ipcRenderer.invoke('open:external', url),
  getConfig: () => ipcRenderer.invoke('config:get'),
  getBackdrop: () => ipcRenderer.invoke('backdrop:get'),
  setConfig: (patch) => ipcRenderer.invoke('config:set', patch),
  min: () => ipcRenderer.invoke('win:min'),
  hide: () => ipcRenderer.invoke('win:hide'),
  quit: () => ipcRenderer.invoke('win:quit'),
  onState: (cb) => ipcRenderer.on('state:changed', (e, s) => cb(s)),
  onBackdrop: (cb) => ipcRenderer.on('backdrop:set', (e, d) => cb(d)),
  onConfig: (cb) => ipcRenderer.on('config:changed', (e, c) => cb(c))
});
