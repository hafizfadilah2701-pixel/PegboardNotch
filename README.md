# Pegboard Notch

Floating notch ringan untuk Windows (native WinForms, ~26–41 MB RAM, 0% CPU saat idle).

## Fitur
- **Bento Control Center, Wi-Fi/Bluetooth Interaktif & Volume per Aplikasi**: klik kartu **Wi-Fi** atau **Bluetooth** untuk langsung membuka sub-tampilan di dalam notch (toggle ON/OFF radio, sambung/putus jaringan Wi-Fi tersimpan, sambung/putus perangkat TWS/Bluetooth *paired* + baterai `%`), tombol cepat **Kunci / Sleep / Timer**, kontrol media universal (`⏮ ⏯ ⏭`), slider penuh **Brightness & Volume** (klik ikon untuk Mute), serta **Per-App Volume Mixer**.
- **Matikan Otomatis**: preset cepat (15m / 30m / 1j / 2j), input durasi menit atau jam tertentu, hitung mundur besar, dan tombol **Matikan Sekarang** dengan konfirmasi.
- **Tugas**: checklist cepat (klik untuk mencentang dengan efek coret).
- **Catatan**: catatan cepat yang tersimpan otomatis saat mengetik.
- **Titip File**: drag & drop file/folder masuk maupun **seret keluar** ke Explorer/browser/chat, tampil lengkap dengan ikon tipe file asli (Word, PDF, Folder, dll.), buka, atau salin file (`Ctrl+V`).
- **Clipboard History**: otomatis menyimpan 15 teks terakhir yang di-copy (`Ctrl+C`), tinggal klik itemnya untuk menyalin ulang.
- **Volume, Brightness & Bluetooth HUD**: memunculkan animasi bar mini di notch saat volume/brightness laptop berubah, serta notifikasi perangkat Bluetooth/TWS baru tersambung beserta persentase baterai (jika dilaporkan ke Windows).
- **Network Speed Monitor**: menampilkan kecepatan download/upload real-time (`↓ / ↑`) di pinggir notch (bisa dimatikan lewat **⚙ Atur**).
- **Mode Screenshot**: otomatis muncul saat kamu ambil screenshot (`Win+Shift+S` / `PrtSc`), bisa ganti nama, pilih folder preset, `Enter` untuk simpan, `Ctrl+C` untuk salin gambar, `Esc` untuk buang.
- **Tema & Maskot**: 6 tema pegboard (*Industrial, Retro, Pink Sakura, Ungu Lavender, Peach Pastel, Hijau Matcha*) dan 3 maskot pixel-art (*Kaliko, Kucing Hitam, Robot*) lewat menu **⚙ Atur**.
- **Standby Garis Tipis, Pin & Floating Island**: otomatis mengecil jadi garis tipis saat idle, aktifkan **Pin** agar notch tetap tampil, dan pilih bentuk **Notch Klasik** atau **Floating Island** lewat menu **⚙ Atur**.

## Cara Pakai (Langsung Jalan)
1. Download / clone folder ini.
2. Klik dua kali **`Buka-Notch.bat`** (otomatis membuat shortcut di Desktop) atau langsung jalankan **`PegboardNotch.exe`**.

> **Agar otomatis nyala saat laptop dinyalakan:**  
> Tekan `Win + R`, ketik `shell:startup`, lalu copy-paste shortcut `Pegboard Notch` ke folder tersebut.

## Build dari Source (Opsional)
Jalankan di PowerShell (memakai `csc.exe` bawaan Windows .NET Framework 4):
```powershell
powershell -ExecutionPolicy Bypass -File .\Build-dan-Uji.ps1
```
