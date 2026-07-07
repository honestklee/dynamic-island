const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('electronAPI', {
  showWindow: () => ipcRenderer.send('show-window'),
  hideWindow: () => ipcRenderer.send('hide-window'),
  spotifyPlayPause: () => ipcRenderer.send('spotify-play-pause'),
  spotifyNext: () => ipcRenderer.send('spotify-next'),
  spotifyPrevious: () => ipcRenderer.send('spotify-previous'),
  spotifySeek: (seconds) => ipcRenderer.send('spotify-seek', seconds),
  getSpotifyStatus: () => ipcRenderer.invoke('get-spotify-status'),
  setIgnoreMouseEvents: (ignore, options) => ipcRenderer.send('set-ignore-mouse-events', ignore, options)
});