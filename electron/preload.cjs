const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('electronAPI', {
  showWindow: () => ipcRenderer.send('show-window'),
  hideWindow: () => ipcRenderer.send('hide-window'),
  spotifyPlayPause: () => ipcRenderer.send('spotify-play-pause'),
  spotifyNext: () => ipcRenderer.send('spotify-next'),
  spotifyPrevious: () => ipcRenderer.send('spotify-previous')
});