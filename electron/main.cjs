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
      nodeIntegration: true,
      contextIsolation: false,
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

// Fungsi untuk mengirim media keys ke Spotify (Windows)
function sendSpotifyCommand(command) {
  if (process.platform === 'win32') {
    const powershellCommand = `
      Add-Type -TypeDefinition @"
      using System;
      using System.Runtime.InteropServices;
      public class MediaKeys {
        [DllImport("user32.dll")]
        public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, int dwExtraInfo);
        
        public static void SendPlayPause() {
          keybd_event(0xB3, 0, 0, 0); // VK_MEDIA_PLAY_PAUSE
          keybd_event(0xB3, 0, 2, 0);
        }
        
        public static void SendNext() {
          keybd_event(0xB0, 0, 0, 0); // VK_MEDIA_NEXT_TRACK
          keybd_event(0xB0, 0, 2, 0);
        }
        
        public static void SendPrevious() {
          keybd_event(0xB1, 0, 0, 0); // VK_MEDIA_PREV_TRACK
          keybd_event(0xB1, 0, 2, 0);
        }
      }
"@
      [MediaKeys]::Send${command}()
    `;
    
    exec(`powershell -Command "${powershellCommand.replace(/\n/g, ' ')}"`, (error) => {
      if (error) console.error('Error sending Spotify command:', error);
    });
  }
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
  sendSpotifyCommand('PlayPause');
});

ipcMain.on('spotify-next', () => {
  sendSpotifyCommand('Next');
});

ipcMain.on('spotify-previous', () => {
  sendSpotifyCommand('Previous');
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