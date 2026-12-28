# Yuta Dynamic Island

![Platform](https://img.shields.io/badge/platform-Windows-0078D4?logo=windows&logoColor=white)
![.NET](https://img.shields.io/badge/.NET-9.0-512BD4?logo=dotnet&logoColor=white)
![WPF](https://img.shields.io/badge/UI-WPF-512BD4)
![License](https://img.shields.io/badge/license-MIT-green)

**Yuta Dynamic Island** adalah aplikasi desktop Windows yang menampilkan informasi media aktif dalam tampilan capsule modern di bagian atas layar. Aplikasi mendukung pemantauan lagu yang sedang diputar, album artwork, progress pemutaran, synchronized lyrics, kontrol media, dan mode click-through.

Project ini menggunakan Windows Presentation Foundation (WPF) dengan Windows Runtime media APIs untuk berintegrasi dengan pemutar media yang mendukung Windows System Media Transport Controls (SMTC).

## Fitur

- Tampilan **Dynamic Island** yang berada di atas area kerja Windows
- Mode compact dan expanded
- Deteksi otomatis lagu, artis, album, dan album artwork
- Sinkronisasi progress pemutaran secara real-time
- Teks **LRC/synchronized lyrics** dari LRCLIB
- In-memory cache untuk cover artwork dan lyrics
- Kontrol previous, play/pause, dan next
- Equalizer animation saat media sedang diputar
- System tray menu untuk:
  - Menampilkan atau menyembunyikan Island
  - Mengubah tampilan compact/expanded
  - Mengaktifkan click-through mode
  - Membersihkan cache
  - Menutup aplikasi
- Jendela dapat dipindahkan dengan drag
- Dukungan high-DPI melalui manifest dan per-monitor DPI awareness

## Prasyarat

Pastikan perangkat memenuhi persyaratan berikut:

- Windows 10 build **19041** atau Windows 11
- [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)
- Visual Studio 2022 dengan workload:
  - **.NET desktop development**
- Akses internet untuk mengambil synchronized lyrics

## Memulai

### Kloning Repository

```powershell
git clone https://github.com/honestklee/dynamic-island.git
cd dynamic-island
```

### Menjalankan dengan .NET CLI

```powershell
dotnet restore
dotnet run --project .\YutaDynamicIsland\YutaDynamicIsland.csproj
```

### Menjalankan dengan Visual Studio

1. Buka `YutaDynamicIsland\YutaDynamicIsland.csproj` atau buat solusi Visual Studio yang merujuk project tersebut.
2. Pilih configuration **Debug**.
3. Tekan `F5` atau pilih **Start Debugging**.

## Build

### Debug Build

```powershell
dotnet build .\YutaDynamicIsland\YutaDynamicIsland.csproj
```

### Release Build

```powershell
dotnet build .\YutaDynamicIsland\YutaDynamicIsland.csproj --configuration Release
```

Output Release akan tersedia di:

```text
YutaDynamicIsland\bin\Release\net9.0-windows10.0.19041.0\
```

### Publish Aplikasi Mandiri

Untuk arsitektur x64:

```powershell
dotnet publish .\YutaDynamicIsland\YutaDynamicIsland.csproj `
  --configuration Release `
  --runtime win-x64 `
  --self-contained true `
  --output .\publish\
```

Untuk build yang menggunakan shared .NET runtime:

```powershell
dotnet publish .\YutaDynamicIsland\YutaDynamicIsland.csproj `
  --configuration Release `
  --runtime win-x64 `
  --self-contained false `
  --output .\publish\
```

Pastikan pengguna menjalankan versi x64 yang sesuai dan memiliki .NET 9 Desktop Runtime jika menggunakan publish non-self-contained.

## Cara Penggunaan

1. Jalankan `YutaDynamicIsland.exe`.
2. Buka aplikasi media yang mendukung SMTC, seperti Spotify atau aplikasi Windows media lainnya.
3. Island akan otomatis menampilkan track, artwork, playback progress, dan lyrics.
4. Klik island untuk mengubah tampilan compact atau expanded.
5. Drag island untuk memindahkan posisi pada layar.
6. Gunakan icon aplikasi di system tray untuk:
   - Hide atau Show island
   - Expand atau Collapse
   - Mengaktifkan Click-Through Mode
   - Membersihkan cache lyrics dan cover
   - Keluar dari aplikasi

Pada expanded mode, tersedia tombol previous, play/pause, dan next.

## Dependencies

Project saat ini menggunakan API dan library bawaan platform:

- **.NET 9**
- **WPF**
- **Windows Forms** untuk `NotifyIcon` dan system tray menu
- **Windows Runtime SMTC APIs**
- **LRCLIB API** untuk pencarian dan sinkronisasi lyrics

Project tidak memerlukan API key untuk penggunaan lyrics saat ini.

## Struktur Project

```text
YutaDynamicIsland/
├── App.xaml                 # Entry point aplikasi WPF
├── MainWindow.xaml          # Tampilan compact dan expanded
├── MainWindow.xaml.cs       # Interaksi UI dan orchestration
├── app.manifest             # DPI awareness manifest
├── Interop/
│   └── Win32Native.cs       # Overlay style dan Win32 hit-testing
├── Services/
│   ├── LrcParser.cs         # Parser synchronized lyrics
│   ├── LruCache.cs          # LRU cache in-memory
│   ├── LyricsClient.cs      # HTTP client untuk LRCLIB
│   ├── SmtcMediaService.cs  # Integrasi Windows SMTC
│   ├── TimelineSyncEngine.cs  # Sinkronisasi progress dan lyrics
│   └── TrayIconService.cs   # System tray dan context menu
└── UI/
    └── CapsuleCompositor.cs # Animasi ukuran dan radius capsule
```

## Pemecahan Masalah

### Media tidak terdeteksi

- Pastikan pemutar media sedang memutar lagu dan mendukung Windows SMTC.
- Coba hentikan dan lanjutkan pemutaran setelah aplikasi dijalankan.
- Tutup dan jalankan ulang aplikasi.

### Lyrics tidak muncul

- Lyrics membutuhkan metadata yang cukup akurat untuk pencarian LRCLIB.
- Pastikan perangkat memiliki koneksi internet.
- Jika lagu tidak tersedia di LRCLIB, aplikasi akan menampilkan status bahwa synchronized lyrics tidak tersedia.

### Klik tidak dapat diterima

- Periksa apakah **Click-Through Mode** aktif melalui menu system tray.
- Nonaktifkan click-through untuk mengembalikan interaksi mouse.

### Jendela tidak terlihat

- Gunakan icon Yuta Dynamic Island di system tray.
- Pilih **Show Island** pada menu tray.

## Kontribusi

Kontribusi sangat diterima.

1. Fork repository
2. Buat branch fitur:

   ```powershell
   git checkout -b feature/nama-fitur
   ```

3. Commit perubahan
4. Push ke branch
5. Buat Pull Request

Gunakan perubahan yang kecil dan terarah, sertakan langkah reproduksi serta hasil pengujian untuk bug fix.

## Lisensi

Project ini dilisensikan di bawah [MIT License](LICENSE).

Copyright (c) 2026 Ryu Aditya
