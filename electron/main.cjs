const { app, BrowserWindow, screen, ipcMain, globalShortcut } = require('electron');
const path = require('path');
const { exec } = require('child_process');

const isDev = !app.isPackaged;

let mainWindow = null;

function createWindow() {
  const { width: screenWidth } = screen.getPrimaryDisplay().workAreaSize;
  
  mainWindow = new BrowserWindow({
    width: 400,
    height: 200,
    x: Math.floor((screenWidth / 2) - 200), 
    y: 20, 
    transparent: true,
    frame: false,
    alwaysOnTop: true,
    resizable: false,
    hasShadow: false, 
    skipTaskbar: true,
    webPreferences: {
      preload: path.join(__dirname, 'preload.cjs'),
      nodeIntegration: true,
      contextIsolation: true,
      webSecurity: false, 
      allowRunningInsecureContent: true,
      experimentalFeatures: true
    }
  });

  mainWindow.webContents.session.webRequest.onHeadersReceived((details, callback) => {
    callback({
      responseHeaders: {
        ...details.responseHeaders,
        'Access-Control-Allow-Origin': ['*'],
        'Access-Control-Allow-Methods': ['GET, POST, PUT, DELETE, OPTIONS'],
        'Access-Control-Allow-Headers': ['Content-Type, Authorization']
      }
    });
  });

  if (isDev) {
    mainWindow.loadURL('http://localhost:5173');
  } else {
    mainWindow.loadFile(path.join(__dirname, '../dist/index.html'));
  }

  return mainWindow;
}

const { execFile } = require('child_process');
const controllerPath = path.join(__dirname, 'bin/SpotifyController.exe');

function runSpotifyController(args) {
  return new Promise((resolve, reject) => {
    execFile(controllerPath, args, (error, stdout, stderr) => {
      if (error) {
        reject(error);
        return;
      }
      resolve(stdout.trim());
    });
  });
}

ipcMain.on('show-window', () => {
  if (mainWindow) {
    mainWindow.show();
  }
});

ipcMain.on('hide-window', () => {
  if (mainWindow) {
    mainWindow.hide();
  }
});

ipcMain.on('spotify-play-pause', () => {
  runSpotifyController(['playpause']).catch(err => console.error('Error running playpause:', err));
});

ipcMain.on('spotify-next', () => {
  runSpotifyController(['next']).catch(err => console.error('Error running next:', err));
});

ipcMain.on('spotify-previous', () => {
  runSpotifyController(['prev']).catch(err => console.error('Error running prev:', err));
});

ipcMain.on('spotify-seek', (event, seconds) => {
  runSpotifyController(['seek', seconds.toString()]).catch(err => console.error('Error running seek:', err));
});

ipcMain.handle('get-spotify-status', async () => {
  try {
    const output = await runSpotifyController(['status']);
    return JSON.parse(output);
  } catch (err) {
    return { status: 'error', message: err.message };
  }
});

ipcMain.on('set-ignore-mouse-events', (event, ignore, options) => {
  if (mainWindow) {
    mainWindow.setIgnoreMouseEvents(ignore, options);
  }
});

app.whenReady().then(() => {
  createWindow();
  
  if (process.platform === 'win32') {
    app.setLoginItemSettings({
      openAtLogin: true,
      openAsHidden: true,
      path: app.getPath('exe')
    });
  }
});

app.on('window-all-closed', () => {
  if (process.platform !== 'darwin') app.quit();
});