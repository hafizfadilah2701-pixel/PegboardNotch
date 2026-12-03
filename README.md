# Pegboard Notch

Floating notch ringan untuk Windows (native WinForms, ~26–41 MB RAM, 0% CPU saat idle).

## Fitur
- **Matikan Otomatis**: preset cepat (15m / 30m / 1j / 2j), input durasi menit atau jam tertentu, hitung mundur besar, dan tombol **Matikan Sekarang** dengan konfirmasi.
- **Tugas**: checklist cepat (klik untuk mencentang dengan efek coret).
- **Catatan**: catatan cepat yang tersimpan otomatis saat mengetik.
- **Titip File**: drag & drop file/folder masuk maupun **seret keluar** ke Explorer/browser/chat, tampil lengkap dengan ikon tipe file asli (Word, PDF, Folder, dll.), buka, atau salin file (`Ctrl+V`).
- **Mode Screenshot**: otomatis muncul saat kamu ambil screenshot (`Win+Shift+S` / `PrtSc`), bisa ganti nama, pilih folder preset, `Enter` untuk simpan, `Ctrl+C` untuk salin gambar, `Esc` untuk buang.
- **Tema & Maskot**: 6 tema pegboard (*Industrial, Retro, Pink Sakura, Ungu Lavender, Peach Pastel, Hijau Matcha*) dan 3 maskot pixel-art (*Kaliko, Kucing Hitam, Robot*) lewat menu **⚙ Atur**.
- **Standby Garis Tipis & Pin**: otomatis mengecil jadi garis tipis saat idle; aktifkan **Pin** jika ingin notch tetap tampil (tidak menutup ke garis tipis).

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
